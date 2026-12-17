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
        self.approval = dict(manifest_id='fixture', manifest_sha256='exact-test-manifest', owner='Fixture',
                             approval_record='fixture-only approval',
                             approved_utc=(self.now - dt.timedelta(minutes=1)).isoformat(),
                             expires_utc=(self.now + dt.timedelta(hours=1)).isoformat())
        quiet = patch.object(windows, 'process_snapshot', return_value=[])
        quiet.start()
        self.addCleanup(quiet.stop)

    def git(self, *args):
        return storage.git(self.project, *args)

    def run_retire(self):
        return storage.execute(self.manifest, 'exact-test-manifest', self.approval, self.receipts, self.now)[0]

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

    def test_abandonment_never_claims_qualification_and_is_retryable(self):
        campaign = self.project / 'TestResults' / 'qualification-supervisor' / ('a' * 32)
        campaign.mkdir(parents=True)
        original = campaign / 'campaign.json'
        source = dict(id=campaign.name, project=str(self.project), campaign=str(campaign),
                      status='INCOMPLETE', source_sha=self.entry['head'], stages={}, selected=[])
        raw = json.dumps(source).encode()
        original.write_bytes(raw)
        copy = self.root / 'original-campaign.json'
        copy.write_bytes(raw)
        process_record = self.root / 'process-review.txt'
        process_record.write_bytes(b'fixture with no spawned workload')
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
        self.assertTrue(abandonment.abandon(campaign, request)['dry_run'])
        with patch.object(windows, 'assert_quiet', side_effect=ValueError('live-fixture')):
            with self.assertRaisesRegex(ValueError, 'live-fixture'):
                abandonment.abandon(campaign, request, auth)
        self.assertFalse((campaign / 'historical-abandonment.json').exists())
        result = abandonment.abandon(campaign, request, auth)
        self.assertEqual('ABANDONED', result['status'])
        self.assertFalse(result['qualification_credit'])
        self.assertEqual(raw, original.read_bytes())
        self.assertEqual('INCOMPLETE', supervisor.status(campaign)['status'])
        self.assertEqual(result, abandonment.abandon(campaign, request, auth))


if __name__ == '__main__':
    unittest.main()
