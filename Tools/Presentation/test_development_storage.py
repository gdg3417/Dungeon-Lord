import datetime as dt
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import development_storage as storage
import qualification_abandonment as abandonment
import qualification_supervisor as supervisor
import storage_windows as windows
import test_fine_folder_set as native


class RetirementTests(unittest.TestCase):
    def setUp(self):
        parent = Path.cwd() / 'TestResults'
        parent.mkdir(exist_ok=True)
        temp = tempfile.TemporaryDirectory(prefix='storage-fixture-', dir=parent)
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.project = self.root / 'project'
        self.project.mkdir()
        self.git('init', '-q')
        (self.project / '.gitignore').write_text('/Library/\n/TestResults/\n', encoding='utf-8')
        (self.project / 'source.txt').write_text('material implementation', encoding='utf-8')
        self.git('add', '.')
        self.git('-c', 'user.name=Fixture', '-c', 'user.email=fixture@example.invalid', 'commit', '-qm', 'fixture')
        self.cache = self.project / 'Library'
        self.cache.mkdir()
        self.payload = self.cache / 'generated.bin'
        self.payload.write_bytes(b'generated fixture')
        self.receipts = self.root / 'receipts'
        self.receipts.mkdir()
        self.now = storage.utc()
        self.entry = dict(id='fixture-cache', path=str(self.cache), project=str(self.project),
                          allowed_root=str(self.root), head=self.git('rev-parse', 'HEAD').strip().decode(),
                          kind='generated', disposition='retire', owner='Fixture',
                          closed_utc=(self.now - dt.timedelta(days=31)).isoformat(), reason='fixture',
                          ownership_release='released fixture', dependency_disposition='fixture only',
                          material_preservation='no material input', retained=[])
        self.manifest = dict(schema=1, id='fixture', status='reviewable', entries=[self.entry])
        self.set_register()
        self.approval = dict(manifest_id='fixture', manifest_sha256='exact-test-manifest', owner='Fixture',
                             approval_record='fixture-only approval',
                             approved_utc=(self.now - dt.timedelta(minutes=1)).isoformat(),
                             expires_utc=(self.now + dt.timedelta(hours=1)).isoformat())
        quiet = patch.object(windows, 'process_snapshot', return_value=[])
        quiet.start()
        self.addCleanup(quiet.stop)

    def git(self, *args):
        return storage.git(self.project, *args)

    def set_register(self, protected=(), retained=()):
        path = self.root / 'dependency-register.json'
        path.write_text(json.dumps(dict(schema=1, protected=protected, retained=retained)))
        self.manifest['dependency_register'] = dict(path=str(path), sha256=storage.digest(path))
        return path

    def run_retire(self):
        return storage.execute(self.manifest, 'exact-test-manifest', self.approval,
                               self.receipts, storage.utc())[0]

    def test_valid_retirement_and_idempotent_receipt(self):
        storage.seal(self.manifest, self.now)
        result = self.run_retire()
        self.assertEqual('removed', result['status'], result)
        self.assertIn('free_bytes_delta', result)
        self.assertFalse(self.cache.exists())
        self.assertEqual(result, self.run_retire())
        self.assertTrue((self.project / 'source.txt').exists())

    def test_cli_dry_run_and_exact_authorization(self):
        sealed = storage.seal(self.manifest, self.now)
        path = self.root / 'sealed.json'
        path.write_text(json.dumps(sealed))
        cli = [os.sys.executable, '-B', str(Path(storage.__file__)), 'retire', str(path)]
        result = subprocess.run(cli, capture_output=True, check=True)
        self.assertTrue(json.loads(result.stdout)['dry_run'])
        self.assertNotEqual(0, subprocess.run(cli + ['--execute'], capture_output=True).returncode)
        self.approval['manifest_sha256'] = 'another-manifest'
        with self.assertRaisesRegex(ValueError, 'authorization-invalid'):
            self.run_retire()
        self.assertTrue(self.payload.exists())

    def test_project_reservation_and_unknown_ownership(self):
        with supervisor.Lease(self.project) as lease:
            lease.claim(self.project / 'old')
        with self.assertRaisesRegex(ValueError, 'active-reservation'):
            storage.seal(self.manifest, self.now)
        self.entry['owner'] = 'unknown'
        with self.assertRaisesRegex(ValueError, 'unverified-closeout'):
            storage.seal(self.manifest, self.now)
        self.assertTrue(self.payload.exists())

    def test_traversal_junction_and_overlap(self):
        with self.assertRaisesRegex(ValueError, 'unsafe-path'):
            storage.path_at(str(self.cache) + '\\..\\source.txt')
        self.manifest['entries'].append(dict(self.entry, id='nested', path=str(self.payload)))
        with self.assertRaisesRegex(ValueError, 'overlapping-target'):
            storage.check_entries(self.manifest, self.now)
        self.manifest['entries'].pop()
        self.assertEqual([self.cache], storage.deduplicate([self.payload, self.cache, self.cache]))
        link = self.cache / 'redirect'
        subprocess.run(['cmd', '/c', 'mklink', '/J', str(link), str(self.receipts)], check=True,
                       capture_output=True)
        try:
            with self.assertRaisesRegex(ValueError, 'redirected-descendant'):
                storage.seal(self.manifest, self.now)
        finally:
            link.rmdir()
        self.assertTrue(self.receipts.exists())

    def test_drift_and_missing_dependency_block_unchanged_target(self):
        dependency = self.root / 'required.json'
        dependency.write_bytes(b'exact')
        self.entry['retained'] = [dict(path=str(dependency), sha256=storage.digest(dependency), role='fixture')]
        storage.seal(self.manifest, self.now)
        dependency.write_bytes(b'altered')
        self.assertIn('dependency-drift', self.run_retire()['reason'])
        dependency.unlink()
        self.assertIn('missing-or-retiring-dependency', self.run_retire()['reason'])
        dependency.write_bytes(b'exact')
        self.payload.write_bytes(b'changed after approval')
        self.assertIn('target-drift', self.run_retire()['reason'])
        self.assertTrue(self.payload.exists())

    def test_archive_receipt_remains_byte_identical(self):
        archive = self.project / 'TestResults' / 'prior.zip'
        archive.parent.mkdir()
        archive.write_bytes(b'archive fixture')
        receipt = self.root / 'original-verdict.json'
        raw = b'{"recorded_status":"FAILED","original_archive":"exact old location"}'
        receipt.write_bytes(raw)
        self.entry.update(path=str(archive), kind='archive')
        with self.assertRaisesRegex(ValueError, 'archive-disposition-not-pinned'):
            storage.seal(self.manifest, self.now)
        self.entry['retained'] = [dict(path=str(receipt), sha256=storage.digest(receipt),
                                       role='original-receipt')]
        storage.seal(self.manifest, self.now)
        result = self.run_retire()
        self.assertEqual('removed', result['status'], result)
        self.assertEqual(raw, receipt.read_bytes())

    def test_partial_failure_and_retry(self):
        second = self.cache / 'second.bin'
        second.write_bytes(b'second')
        storage.seal(self.manifest, self.now)
        original = Path.unlink

        def blocked(path, *args, **kwargs):
            if path.name == second.name:
                raise PermissionError('fixture sharing conflict')
            return original(path, *args, **kwargs)

        with patch.object(Path, 'unlink', blocked):
            result = self.run_retire()
        self.assertEqual('blocked', result['status'])
        receipt = storage.read(Path(result['receipt']))[0]
        staged = Path(receipt['quarantine'])
        self.assertEqual('staged', receipt['status'])
        self.assertFalse((staged / self.payload.name).exists())
        self.assertTrue((staged / second.name).exists())
        self.assertEqual('removed', self.run_retire()['status'])

    def test_evidence_directory_preserves_exact_original_and_abandonment_bytes(self):
        target = self.project / 'TestResults' / 'campaign'
        target.mkdir(parents=True)
        self.entry.update(path=str(target), kind='failure')
        (target / 'obsolete.log').write_bytes(b'diagnostics')
        original = target / 'campaign.json'
        original.write_bytes(b'{"status":"INCOMPLETE"}')
        abandonment_receipt = target / 'historical-abandonment.json'
        abandonment_receipt.write_bytes(b'{"status":"ABANDONED"}')
        for path, role in [(original, 'original-campaign'), (abandonment_receipt, 'abandonment-receipt')]:
            with self.assertRaisesRegex(ValueError, 'unpreserved-campaign-record'):
                storage.seal(self.manifest, self.now)
            copy = self.root / path.name
            copy.write_bytes(path.read_bytes())
            self.entry['retained'].append(dict(path=str(copy), original_path=str(path),
                                               sha256=storage.digest(copy), role=role))
        row = self.entry['retained'][0]
        row['original_path'] = str(self.root / original.name)
        with self.assertRaisesRegex(ValueError, 'unpreserved-campaign-record'):
            storage.seal(self.manifest, self.now)
        row['original_path'] = str(original)
        storage.seal(self.manifest, self.now)
        self.assertEqual('removed', self.run_retire()['status'])
        self.assertEqual(b'{"status":"INCOMPLETE"}', (self.root / original.name).read_bytes())
        self.assertEqual(b'{"status":"ABANDONED"}', (self.root / abandonment_receipt.name).read_bytes())
        self.assertFalse(target.exists())

    def native_save(self, folder='saves'):
        directory = self.cache / folder
        directory.mkdir()
        return native.Save(directory)

    def snapshot_files(self):
        return {str(path): path.read_bytes() for path in self.root.rglob('*')
                if path.is_file() and '.git' not in path.parts}

    def assert_refused(self, reason, target=None):
        if target is not None:
            self.entry['path'] = str(target)
        before = self.snapshot_files()
        with self.assertRaisesRegex(ValueError, reason):
            storage.seal(self.manifest, self.now)
        self.assertEqual(before, self.snapshot_files(), 'A refusal changes nothing')

    def test_native_save_retires_only_as_its_whole_folder_set(self):
        save = self.native_save()
        record = next(path for path in save.store.iterdir() if path.name != native.tool.LOCK)
        # The reserved members of the previous-save fallback cannot be retired alone either.
        reserved = [save.path.with_name(save.path.name + suffix) for suffix in (native.tool.PREVIOUS, native.tool.PREVIOUS_RECEIPT)]
        for path in reserved:
            path.write_bytes(b'1')
        backup = save.path.with_name(save.path.name + native.tool.OPENED_BACKUP)
        backup.mkdir()
        (backup / 'document').write_bytes(b'1')
        for part in (save.path, save.store, save.sibling('receipt'), record, *reserved, backup, backup / 'document'):
            with self.subTest(part=part.name):
                self.assert_refused('part-of-a-native-save', part)
                with self.assertRaisesRegex(ValueError, 'part-of-a-native-save'):
                    storage.check_entries(self.manifest, self.now)
        self.entry['path'] = str(self.cache)
        storage.seal(self.manifest, self.now)
        self.assertEqual('removed', self.run_retire()['status'])
        self.assertFalse(self.cache.exists())

    def test_incomplete_native_set_blocks_its_target(self):
        save = self.native_save()
        document, receipt = save.path.read_bytes(), save.sibling('receipt').read_bytes()
        record = save.store / save.records['fine.record.runtime']
        data = record.read_bytes()
        save.path.unlink()
        self.assert_refused('incomplete-or-unverified-native-save.*document is missing')
        save.path.write_bytes(document)
        save.sibling('receipt').unlink()
        self.assert_refused('incomplete-or-unverified-native-save.*no receipt')
        save.sibling('receipt').write_bytes(receipt)
        record.unlink()
        self.assert_refused('incomplete-or-unverified-native-save.*missing record')
        record.write_bytes(data[:-1])
        self.assert_refused('incomplete-or-unverified-native-save.*altered record')
        record.write_bytes(data)
        save.path.rename(save.path.with_name('save.json.deleting'))
        self.assert_refused('incomplete-or-unverified-native-save.*being deleted')
        save.path.with_name('save.json.deleting').rename(save.path)
        storage.seal(self.manifest, self.now)
        record.unlink()
        self.assertIn('target-drift', self.run_retire()['reason'])
        self.assertTrue(save.path.exists() and save.store.exists())

    def test_owner_save_folder_set_is_always_protected(self):
        self.assert_owner_save_protected('save_primary.json')

    def test_native_owner_save_folder_set_is_always_protected(self):
        settings = json.loads((Path(storage.__file__).parents[2] / 'Assets/_Project/Data/Bootstrap/build_config.json').read_text(encoding='utf-8-sig'))
        self.assertEqual(set(storage.OWNER_SAVES), {settings['save']['fileName'], settings['save']['nativeFileName']})
        self.assert_owner_save_protected('dungeon_save.json')

    def assert_owner_save_protected(self, name):
        save = self.native_save()
        for path in sorted(save.path.parent.iterdir()):
            path.rename(path.with_name(path.name.replace('save.json', name)))
        store = save.path.with_name(name + '.fine-records')
        self.assert_refused('protected-material-path')
        for part in (store, next(store.iterdir()), save.path.with_name(name + '.fine-input.receipt')):
            self.assert_refused('protected-material-path', part)
        self.entry['path'] = str(self.cache)
        for path in save.path.parent.iterdir():
            if path != store:
                path.unlink()
        self.assert_refused('protected-material-path')

    def test_interrupted_native_retirement_resumes_from_its_partial_set(self):
        save = self.native_save()
        storage.seal(self.manifest, self.now)
        original = Path.unlink

        def blocked(path, *args, **kwargs):
            if path.name == save.path.name:
                raise PermissionError('fixture sharing conflict')
            return original(path, *args, **kwargs)

        with patch.object(Path, 'unlink', blocked):
            result = self.run_retire()
        self.assertEqual('blocked', result['status'])
        self.assertEqual('staged', storage.read(Path(result['receipt']))[0]['status'])
        self.assertEqual('removed', self.run_retire()['status'])

    def test_native_dependency_is_pinned_by_its_folder_set_identity(self):
        directory = self.root / 'retained'
        directory.mkdir()
        save = native.Save(directory)
        row = dict(path=str(save.path), role='fixture', sha256=storage.digest(save.path))
        self.entry['retained'] = [row]
        self.assert_refused('native-save-needs-folder-set-identity')
        row['folder_set_identity'] = save.verify()['identity']
        self.assert_refused('ambiguous-dependency-identity')
        del row['sha256']
        for part in (save.store, save.sibling('receipt')):
            with self.assertRaisesRegex(ValueError, 'missing-or-retiring-dependency'):
                storage.references([row], [part])
        storage.seal(self.manifest, self.now)
        record = save.store / save.records['fine.record.template']
        data = record.read_bytes()
        record.unlink()
        self.assertIn('incomplete-or-unverified-native-save', self.run_retire()['reason'])
        record.write_bytes(data)
        document = save.path.read_bytes()
        save.write(save.document(Reference='AAE='))
        self.assertIn('dependency-drift', self.run_retire()['reason'])
        save.write(document)
        self.assertEqual('removed', self.run_retire()['status'])
        self.assertEqual(document, save.path.read_bytes())

    def test_cross_batch_register_protects_survivor_and_rejects_drift(self):
        keep = self.payload
        register = self.set_register(protected=[dict(path=str(keep), reason='needed by another batch')])
        with self.assertRaisesRegex(ValueError, 'protected-by-dependency-register'):
            storage.seal(self.manifest, self.now)
        register = self.set_register(protected=[dict(path=str(self.project), mode='exact-target',
                                                     reason='primary root')])
        storage.seal(self.manifest, self.now)
        register.write_text('{}')
        with self.assertRaisesRegex((ValueError, KeyError), 'schema|dependency-register'):
            self.run_retire()
        self.assertTrue(keep.exists())

    def test_ordinary_cleanup_rejects_registered_and_standalone_project_boundaries(self):
        output = self.project / 'TestResults' / 'output'
        output.mkdir(parents=True)
        copied = output / 'copied-unity'
        (copied / 'ProjectSettings').mkdir(parents=True)
        (copied / 'ProjectSettings/ProjectVersion.txt').write_text('fixture version')
        self.entry.update(path=str(copied), kind='success')
        with self.assertRaisesRegex(ValueError, 'nested-project-boundary'):
            storage.seal(self.manifest, self.now)
        self.entry['path'] = str(output)
        with self.assertRaisesRegex(ValueError, 'nested-project-boundary'):
            storage.seal(self.manifest, self.now)
        copied.rename(self.root / copied.name)
        linked = output / 'linked'
        self.git('worktree', 'add', '-qb', 'fixture-nested', str(linked))
        for target in (linked, output):
            self.entry['path'] = str(target)
            with self.assertRaisesRegex(ValueError, 'nested-registered-worktree'):
                storage.seal(self.manifest, self.now)
        self.git('worktree', 'remove', '--', str(linked))
        (output / 'obsolete.log').write_bytes(b'fixture')
        self.entry['path'] = str(output)
        storage.seal(self.manifest, self.now)
        self.assertEqual('removed', self.run_retire()['status'])
        self.assertTrue((self.root / copied.name).is_dir())

    def test_staged_removal_revalidates_dependency_and_time_then_allows_renewed_retry(self):
        dependency = self.root / 'dependency'
        dependency.write_bytes(b'exact')
        self.entry['retained'] = [dict(path=str(dependency), sha256=storage.digest(dependency), role='prior')]
        storage.seal(self.manifest, self.now)
        rename = Path.rename

        def drift_on_stage(path, dest):
            renamed = rename(path, dest)
            dependency.write_bytes(b'drift')
            return renamed

        with patch.object(Path, 'rename', drift_on_stage):
            result = self.run_retire()
        self.assertIn('dependency-drift', result['reason'])
        receipt = Path(result['receipt'])
        staged = Path(storage.read(receipt)[0]['quarantine'])
        self.assertTrue((staged / self.payload.name).exists())
        dependency.write_bytes(b'exact')
        snapshot = storage.snapshot
        clock = self.now

        def expire_after_inventory(*args):
            nonlocal clock
            value = snapshot(*args)
            clock = self.now + dt.timedelta(hours=2)
            return value

        with patch.object(storage, 'utc', side_effect=lambda: clock), \
                patch.object(storage, 'snapshot', side_effect=expire_after_inventory):
            self.assertIn('authorization-invalid-or-expired', self.run_retire()['reason'])
            self.assertTrue((staged / self.payload.name).exists())
            self.assertEqual('staged', storage.read(receipt)[0]['status'])
        with patch.object(storage, 'utc', return_value=clock):
            with self.assertRaisesRegex(ValueError, 'authorization-invalid-or-expired'):
                self.run_retire()
            self.approval['expires_utc'] = (clock + dt.timedelta(hours=1)).isoformat()
            self.approval['approval_record'] = 'renewed approval for the same manifest'
            self.assertEqual('removed', self.run_retire()['status'])

    def test_worktree_unique_tracked_untracked_ignored_and_committed(self):
        linked = self.root / 'linked'
        self.git('worktree', 'add', '-qb', 'fixture-linked', str(linked))
        ref = 'refs/heads/' + self.git('branch', '--show-current').strip().decode()
        self.entry.update(path=str(linked), project=str(linked), kind='worktree',
                          repository=str(self.project), preserved_ref=ref,
                          preserved_commit=self.entry['head'], reviewed_ignored_scopes=[])
        source = linked / 'source.txt'
        original = source.read_bytes()
        source.write_bytes(b'uncommitted change')
        with self.assertRaisesRegex(ValueError, 'worktree-has-local-material'):
            storage.seal(self.manifest, self.now)
        source.write_bytes(original)
        untracked = linked / 'local.cs'
        untracked.write_bytes(b'untracked implementation')
        with self.assertRaisesRegex(ValueError, 'worktree-has-local-material'):
            storage.seal(self.manifest, self.now)
        untracked.unlink()
        ignored = linked / 'Library'
        ignored.mkdir()
        (ignored / 'manual.cs').write_bytes(b'ignored material')
        with self.assertRaisesRegex(ValueError, 'unreviewed-ignored-material'):
            storage.seal(self.manifest, self.now)
        (ignored / 'manual.cs').unlink()
        ignored.rmdir()
        storage.git(linked, '-c', 'user.name=Fixture', '-c', 'user.email=fixture@example.invalid',
                    'commit', '--allow-empty', '-qm', 'separate local commit')
        self.entry['head'] = storage.git(linked, 'rev-parse', 'HEAD').strip().decode()
        with self.assertRaisesRegex(ValueError, 'git-inspection-failed'):
            storage.seal(self.manifest, self.now)
        self.entry['preserved_ref'] = 'refs/heads/fixture-linked'
        self.entry['preserved_commit'] = self.entry['head']
        storage.seal(self.manifest, self.now)
        result = self.run_retire()
        self.assertEqual('removed', result['status'], result)
        self.assertEqual(self.entry['head'], self.git('rev-parse', 'fixture-linked').strip().decode())

    def linked_fixture(self, ignored=()):
        linked = self.root / 'linked'
        self.git('worktree', 'add', '-qb', 'fixture-linked', str(linked))
        ref = 'refs/heads/' + self.git('branch', '--show-current').strip().decode()
        self.entry.update(path=str(linked), project=str(linked), kind='worktree',
                          repository=str(self.project), preserved_ref=ref,
                          preserved_commit=self.entry['head'], reviewed_ignored_scopes=list(ignored))
        return linked

    def test_worktree_seal_hashes_held_reservation_lock_and_retires(self):
        linked = self.linked_fixture(['TestResults/qualification-supervisor-reservation'])
        with supervisor.Lease(linked) as lease:
            pass
        lock = lease.base / 'execution.lock'
        lock.write_bytes(b'nonempty lock fixture')
        expected = storage.digest(lock)
        with windows.existing_lock(lock):
            with self.assertRaises(OSError):
                storage.seal(self.manifest, self.now)
        storage.seal(self.manifest, self.now)
        relative = lock.relative_to(linked).as_posix()
        self.assertEqual(expected, self.entry['snapshot'][relative]['sha256'])
        self.assertEqual(expected, storage.digest(lock))
        result = self.run_retire()
        self.assertEqual('removed', result['status'], result)
        self.assertFalse(linked.exists())

    def test_worktree_reservation_lock_byte_drift_blocks_retirement(self):
        linked = self.linked_fixture(['TestResults/qualification-supervisor-reservation'])
        with supervisor.Lease(linked) as lease:
            pass
        lock = lease.base / 'execution.lock'
        lock.write_bytes(b'nonempty lock fixture')
        storage.seal(self.manifest, self.now)
        lock.write_bytes(b'changed lock fixture')
        self.assertIn('target-drift', self.run_retire()['reason'])
        self.assertTrue(linked.exists())
        self.assertEqual(b'changed lock fixture', lock.read_bytes())

    def test_worktree_removal_supports_long_windows_path(self):
        linked = self.linked_fixture(['Library'])
        payload = linked / 'Library' / ('a' * 80) / ('b' * 80) / ('c' * 80) / 'generated.bin'
        payload.parent.mkdir(parents=True)
        payload.write_bytes(b'long path fixture')
        self.assertGreater(len(str(payload)), 260)
        storage.seal(self.manifest, self.now)
        result = self.run_retire()
        self.assertEqual('removed', result['status'], result)
        self.assertFalse(linked.exists())

    def run_partial_git_fixture(self, *, drift=False):
        linked = self.linked_fixture(['Library', 'TestResults'])
        library = linked / 'Library'
        library.mkdir()
        payload = library / 'generated.bin'
        payload.write_bytes(b'residual fixture')
        campaign = linked / 'TestResults' / 'historical' / 'campaign.json'
        campaign.parent.mkdir(parents=True)
        original = b'{"status":"INCOMPLETE"}'
        campaign.write_bytes(original)
        retained = self.root / 'original-campaign.json'
        retained.write_bytes(original)
        self.entry['retained'] = [dict(path=str(retained), original_path=str(campaign),
                                      sha256=storage.digest(retained), role='original-campaign')]
        storage.seal(self.manifest, self.now)
        original_git = storage.git
        original_worktrees = storage.worktrees
        unregistered = False

        def partial_git(project, *args, **kwargs):
            nonlocal unregistered
            if args[:2] == ('worktree', 'remove'):
                # Simulate the observed Git failure against disposable fixtures
                # only: Git removed its pointer and some files before failing.
                (linked / '.git').unlink()
                (linked / 'source.txt').unlink()
                unregistered = True
                raise ValueError('git-inspection-failed: fixture partial removal')
            return original_git(project, *args, **kwargs)

        def registered(repo):
            return [row for row in original_worktrees(repo)
                    if not unregistered or Path(row['worktree']) != linked]

        with patch.object(storage, 'git', side_effect=partial_git), \
                patch.object(storage, 'worktrees', side_effect=registered):
            initial = self.run_retire()
            self.assertIn('fixture partial removal', initial['reason'])
            self.assertTrue(payload.exists())
            receipt = Path(initial['receipt'])
            prepared = receipt.read_bytes()
            state = storage.read(receipt)[0]
            self.assertEqual('prepared', state['status'])
            if drift:
                state['original_identity']['inode'] = -1
                storage.save_json(receipt, state)
                self.assertIn('unregistered-worktree-residual-unverified', self.run_retire()['reason'])
                self.assertTrue(payload.exists())
                receipt.write_bytes(prepared)
                payload.write_bytes(b'unapproved changed residual')
                blocked = self.run_retire()
                self.assertIn('worktree-residual-drift', blocked['reason'])
                self.assertEqual(b'unapproved changed residual', payload.read_bytes())
            else:
                expires = self.approval['expires_utc']
                self.approval['expires_utc'] = (storage.utc() - dt.timedelta(seconds=1)).isoformat()
                with self.assertRaisesRegex(ValueError, 'authorization-invalid-or-expired'):
                    self.run_retire()
                self.assertTrue(payload.exists())
                self.approval['expires_utc'] = expires
                retained.write_bytes(b'drift')
                self.assertIn('dependency-drift', self.run_retire()['reason'])
                self.assertTrue(payload.exists())
                retained.write_bytes(original)
                self.assertEqual('removed', self.run_retire()['status'])
                self.assertFalse(linked.exists())
                self.assertEqual(original, retained.read_bytes())

    def test_exact_unregistered_worktree_residual_retry(self):
        self.run_partial_git_fixture()

    def test_unregistered_worktree_residual_drift_is_protected(self):
        self.run_partial_git_fixture(drift=True)

    def test_unregistered_worktree_without_prepared_receipt_is_protected(self):
        linked = self.linked_fixture()
        storage.seal(self.manifest, self.now)
        (linked / '.git').unlink()
        records = [row for row in storage.worktrees(self.project)
                   if Path(row['worktree']) != linked]
        with patch.object(storage, 'worktrees', return_value=records):
            blocked = self.run_retire()
        self.assertEqual('blocked', blocked['status'])
        self.assertTrue((linked / 'source.txt').exists())
        self.assertFalse(Path(blocked['receipt']).exists())

    def test_closeout_classification_and_original_verdict(self):
        original = self.root / 'original.json'
        original.write_bytes(b'{"status":"FAILED"}')
        output = self.root / 'closeout.json'
        self.manifest.update(source=self.entry['head'], owner='Fixture', closeout_basis='failure resolved',
                             verdict='FAILED', closed_utc=self.entry['closed_utc'], retained=[
                                 dict(path=str(original), sha256=storage.digest(original), role='original-verdict')])
        storage.closeout(self.manifest, output, self.now)
        self.assertEqual(b'{"status":"FAILED"}', original.read_bytes())
        self.assertEqual('regenerable', storage.read(output)[0]['entries'][0]['classification_at_closeout'])
        self.entry.update(kind='failure', closed_utc=self.now.isoformat())
        self.assertEqual('retained', storage.classify(self.entry, self.now))

    def abandon_fixture(self):
        campaign = self.project / 'TestResults' / 'qualification-supervisor' / ('a' * 32)
        campaign.mkdir(parents=True)
        original = campaign / 'campaign.json'
        source = dict(id=campaign.name, project=str(self.project), campaign=str(campaign),
                      status='INCOMPLETE', source_sha=self.entry['head'], stages={}, selected=[],
                      host=dict(python='fixture Python host', platform='win32'))
        raw = json.dumps(source).encode()
        original.write_bytes(raw)
        copy = self.root / 'original-campaign.json'
        copy.write_bytes(raw)
        process_record = self.root / 'process-review.json'
        process_record.write_text(json.dumps(dict(schema=1, campaign=str(campaign),
            campaign_sha256=storage.digest(original), process_evidence={},
            descendants_clear=True, descendant_basis='fixture with no spawned workload')))
        with supervisor.Lease(self.project) as lease:
            lease.claim(campaign)
        request = self.root / 'abandonment.json'
        request.write_text(json.dumps(dict(id='fixture', schema=1, operation='historical-abandonment',
            campaign=str(campaign), recorded_status='INCOMPLETE', campaign_sha256=storage.digest(original),
            reason='fixture', ownership_review='verified', descendant_review='verified',
            restoration_disposition='fixture inputs unchanged', material_findings='recorded',
            continuing_dependencies='none', retained=[
                dict(path=str(copy), sha256=storage.digest(copy), role='original-campaign'),
                dict(path=str(process_record), sha256=storage.digest(process_record), role='quiescence-record')])))
        auth = self.root / 'authorization.json'
        self.approval['manifest_sha256'] = storage.digest(request)
        auth.write_text(json.dumps(self.approval))
        return campaign, request, auth, raw

    def test_abandonment_never_claims_qualification_and_is_retryable(self):
        campaign, request, auth, raw = self.abandon_fixture()
        ready = abandonment.abandon(campaign, request)
        self.assertTrue(ready['dry_run'])
        self.assertEqual('ready-for-authorized-release', ready['disposition'], ready)
        with patch.object(windows, 'assert_quiet', side_effect=ValueError('live-fixture')):
            blocked = abandonment.abandon(campaign, request)
            self.assertTrue(blocked['structurally_valid'])
            self.assertEqual('blocked', blocked['disposition'])
            with self.assertRaisesRegex(ValueError, 'live-fixture'):
                abandonment.abandon(campaign, request, auth)
        self.assertFalse((campaign / 'historical-abandonment.json').exists())
        result = abandonment.abandon(campaign, request, auth)
        self.assertEqual('ABANDONED', result['status'])
        self.assertFalse(result['qualification_credit'])
        self.assertEqual(raw, (campaign / 'campaign.json').read_bytes())
        self.assertEqual('INCOMPLETE', supervisor.status(campaign)['status'])
        self.assertEqual(result, abandonment.abandon(campaign, request, auth))

    def test_readiness_reports_legacy_hold_and_unverified_dispatch_without_writes(self):
        campaign, request, _, _ = self.abandon_fixture()
        lease = supervisor.Lease(self.project)
        legacy = lease.legacy_base / 'active.json'
        legacy.parent.mkdir(parents=True)
        legacy.write_text(json.dumps(dict(campaign=str(campaign))))
        (campaign / 'launch.claim').write_text('claim without receipt')
        before = (lease.base / 'active.json').read_bytes()
        report = abandonment.abandon(campaign, request)
        self.assertEqual('matching', report['legacy_reservation'])
        self.assertEqual('matching', report['current_reservation'])
        self.assertEqual('blocked', report['disposition'])
        self.assertTrue(any('missing-dispatch-identity' in row['reason'] for row in report['blockers']))
        self.assertEqual(before, (lease.base / 'active.json').read_bytes())
        self.assertFalse((campaign / 'historical-abandonment.json').exists())

    def test_readiness_checks_recorded_dispatch_even_when_host_visibility_is_blocked(self):
        campaign, request, _, _ = self.abandon_fixture()
        dispatch = campaign / 'launch.json'
        identity = dict(pid=42, created=100, executable='fixture.exe')
        dispatch.write_text(json.dumps(dict(process=identity)))
        with patch.object(windows, 'assert_quiet', side_effect=ValueError('host-unverified')), \
                patch.object(abandonment.win, 'matches', return_value=True) as matches:
            report = abandonment.abandon(campaign, request)
        matches.assert_called_once_with(identity)
        self.assertEqual(storage.digest(dispatch), report['observed_process_evidence']['launch.json'])
        blockers = {item['check'] for item in report['blockers']}
        self.assertEqual({'host-process-visibility', 'recorded-processes-and-jobs',
                          'retained-review'}, blockers)
        self.assertFalse((campaign / 'historical-abandonment.json').exists())

    def test_abandonment_expiry_after_pending_receipt_and_interrupted_release_retry(self):
        campaign, request, auth, _ = self.abandon_fixture()
        marker = campaign / 'historical-abandonment.json'
        atomic = supervisor.atomic
        clock = self.now

        def expire_on_pending(path, data):
            nonlocal clock
            atomic(path, data)
            if path == marker:
                clock = self.now + dt.timedelta(hours=2)

        with patch.object(storage, 'utc', side_effect=lambda: clock), \
                patch.object(supervisor, 'atomic', side_effect=expire_on_pending):
            with self.assertRaisesRegex(ValueError, 'authorization-invalid-or-expired'):
                abandonment.abandon(campaign, request, auth)
        self.assertEqual('RELEASE_PENDING', storage.read(marker)[0]['status'])
        self.assertEqual('matching', abandonment.abandon(campaign, request)['current_reservation'])
        self.approval['expires_utc'] = (clock + dt.timedelta(hours=1)).isoformat()
        auth.write_text(json.dumps(self.approval))

        def interrupt_after_release(path, data):
            if path == marker and data['status'] == 'ABANDONED':
                raise OSError('fixture interrupted final receipt')
            atomic(path, data)

        with patch.object(storage, 'utc', return_value=clock):
            with patch.object(supervisor, 'atomic', side_effect=interrupt_after_release):
                with self.assertRaisesRegex(OSError, 'interrupted final receipt'):
                    abandonment.abandon(campaign, request, auth)
            self.assertEqual('ready-to-finalize', abandonment.abandon(campaign, request)['disposition'])
            self.assertEqual('ABANDONED', abandonment.abandon(campaign, request, auth)['status'])


if __name__ == '__main__':
    unittest.main()
