"""Plan and execute exact, owner-authorized Windows development artifact retirement."""
import argparse
from contextlib import ExitStack
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys

import fine_folder_set as folder_set
import qualification_inputs as inputs
import storage_budget as budget
import storage_windows as windows

PERIODS = dict(success=14, failure=30, build=14, generated=0, worktree=0, archive=0)
PROTECTED = {'active', 'retained', 'protected'}
SAFE_ID = re.compile(r'[A-Za-z0-9][A-Za-z0-9_-]{0,79}')
SHA256 = re.compile(r'[a-f0-9]{64}')
RESULT_ROOTS = {'TestResults', 'Builds', 'Logs', 'Temp'}
RESERVATIONS = ('TestResults/qualification-supervisor-reservation', 'Temp/qualification-supervisor')
# The owner's saves: the one of the game since the native dungeon, and the one of the system before it.
OWNER_SAVES = ('dungeon_save.json', 'save_primary.json')
# The files beside a native save's document that make it one folder set. The rollback and candidate files of an
# interrupted publication (.canonical-write-*) belong to the set too, but older saves also use that name.
NATIVE_MEMBER = re.compile(r'(.+)\.(?:fine-records|fine-input\.(?:receipt|pending|prepare)|deleting|previous(?:\.receipt)?|opened-backup)', re.I)
CAMPAIGN_RECORD_ROLES = {
    'campaign.json': {'original-campaign', 'original-verdict'},
    'historical-abandonment.json': {'abandonment-receipt'},
}


def require(condition, reason, detail=''):
    if not condition:
        raise ValueError(f'{reason}: {detail}')


def check_id(value):
    require(isinstance(value, str) and SAFE_ID.fullmatch(value), 'invalid-id', value)


def utc():
    return dt.datetime.now(dt.timezone.utc)


def timestamp(text):
    value = dt.datetime.fromisoformat(text)
    require(value.utcoffset() is not None, 'missing-timezone', text)
    return value


def path_at(text):
    text = os.fspath(text)
    path = Path(text)
    require(re.fullmatch(r'[A-Za-z]:[\\/].+', text) and path.is_absolute()
            and not re.search(r'(^|[\\/])\.{1,2}([\\/]|$)', text)
            and all(not re.search(r'[<>:"|?*]|[ .]$', part) and not Path(part).is_reserved()
                    for part in path.parts[1:]), 'unsafe-path', text)
    inputs.no_redirect(path)
    require(windows.local_drive(path) and path.resolve().parts[1:] == path.parts[1:],
            'redirected-or-aliased-path', text)
    return path


def within(path, parent):
    return path != parent and path.is_relative_to(parent)


def overlap(left, right):
    return left.is_relative_to(right) or right.is_relative_to(left)


def deduplicate(paths):
    selected = []
    for path in sorted(set(paths), key=lambda item: (len(item.parts), item)):
        if not any(path.is_relative_to(parent) for parent in selected):
            selected.append(path)
    return selected


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def unique_pairs(pairs):
    data = {}
    for key, value in pairs:
        require(key not in data, 'duplicate-json-key', key)
        data[key] = value
    return data


def read(path):
    data = path_at(path).read_bytes()
    return json.loads(data, object_pairs_hook=unique_pairs), hashlib.sha256(data).hexdigest()


def classify(row, now):
    disposition = row['disposition']
    if disposition in PROTECTED:
        return disposition
    kind = row['kind']
    require(kind in PERIODS and disposition == 'retire', 'invalid-disposition', disposition)
    closed = timestamp(row['closed_utc'])
    if now < closed + dt.timedelta(days=PERIODS[kind]):
        return 'retained'
    return {'generated': 'regenerable', 'archive': 'redundant'}.get(kind, 'expired')


def closeout(record, destination, now):
    """Record completed work and its dispositions without authorizing deletion."""
    require(record['schema'] == 1 and record['status'] == 'reviewable', 'invalid-closeout')
    check_id(record['id'])
    require(all(record.get(key, '').strip() for key in ('source', 'owner', 'closeout_basis')),
            'incomplete-closeout')
    require(record['verdict'] in {'PASSED', 'FAILED', 'INCOMPLETE', 'DEVELOPMENT_ONLY'},
            'invalid-original-verdict')
    require(record['verdict'] == 'DEVELOPMENT_ONLY' or any(
        row['role'] == 'original-verdict' for row in record['retained']), 'original-verdict-not-pinned')
    require(timestamp(record['closed_utc']) <= now, 'future-closeout')
    entries = record['entries']
    paths = [path_at(row['path']) for row in entries]
    require(not destination.exists() and not any(overlap(destination, path) for path in paths),
            'unsafe-closeout-output', destination)
    for row in entries:
        check_id(row['id'])
        if 'hold' in row:
            require(all(row['hold'].get(key, '').strip() for key in ('reason', 'owner', 'review_utc')),
                    'invalid-retention-hold', row['id'])
            timestamp(row['hold']['review_utc'])
        row['classification_at_closeout'] = classify(row, now)
    references(record['retained'], [path for row, path in zip(entries, paths)
                                    if row['disposition'] == 'retire'])
    record['recorded_utc'] = now.isoformat()
    with destination.open('x', encoding='utf-8', newline='\n') as stream:
        json.dump(record, stream, indent=2, sort_keys=True)
    return dict(path=str(destination), sha256=digest(destination))


def git(project, *args, allowed=(0,)):
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith('GIT_')}
    env['GIT_OPTIONAL_LOCKS'] = '0'
    result = subprocess.run(['git', '-c', 'core.fsmonitor=false', '-c', 'core.longpaths=true',
                             '-C', str(project), *args],
                            capture_output=True, env=env)
    require(result.returncode in allowed, 'git-inspection-failed', result.stderr.decode(errors='replace'))
    return result.stdout


def worktrees(repo):
    result = []
    for block in git(repo, 'worktree', 'list', '--porcelain', '-z').split(b'\0\0'):
        fields = {}
        for field in filter(None, block.decode().split('\0')):
            key, _, value = field.partition(' ')
            fields[key] = value
        if fields:
            result.append(fields)
    return result


def preserved_worktree(entry):
    repo = path_at(entry['repository'])
    records = worktrees(repo)
    require(records and Path(records[0]['worktree']) == repo, 'require-primary-repository', repo)
    ref = entry['preserved_ref']
    require(ref.startswith(('refs/heads/', 'refs/remotes/', 'refs/tags/')),
            'invalid-preserved-ref', ref)
    require(git(repo, 'rev-parse', '--verify', ref + '^{commit}').decode().strip() == entry['preserved_commit'],
            'preserved-ref-drift', ref)
    git(repo, 'merge-base', '--is-ancestor', entry['head'], entry['preserved_commit'])
    return repo, records


def source_check(entry, project, target, staged=None):
    require(Path(os.fsdecode(git(project, 'rev-parse', '--show-toplevel').strip())) == project,
            'not-project-root', project)
    require(git(project, 'rev-parse', 'HEAD').decode().strip() == entry['head'],
            'source-drift', project)
    if entry['kind'] == 'worktree':
        _, records = preserved_worktree(entry)
        row = next((row for row in records[1:] if Path(row['worktree']) == project), {})
        require(row.get('HEAD') == entry['head'] and not {'locked', 'prunable'} & row.keys(),
                'not-removable-linked-worktree', project)
        require(not git(project, 'status', '--porcelain=v1', '-z', '--untracked-files=all',
                        '--ignore-submodules=none'),
                'worktree-has-local-material', project)
        ignored = git(project, 'ls-files', '--others', '--ignored', '--exclude-standard', '-z')
        scopes = [path_at(project / name) for name in entry['reviewed_ignored_scopes']]
        require(all(within(scope, project) for scope in scopes) and all(
            any((project / os.fsdecode(name)).is_relative_to(scope) for scope in scopes)
            for name in ignored.split(b'\0') if name), 'unreviewed-ignored-material', project)
        require(all(line.startswith(b'H ') for line in git(project, 'ls-files', '-v', '-z').split(b'\0') if line)
                and not any(line.startswith(b'160000 ') for line in git(
                    project, 'ls-files', '--stage', '-z').split(b'\0')),
                'worktree-has-hidden-index-state-or-submodules', project)
    else:
        relative = target.relative_to(project).as_posix()
        require(not any(Path(row['worktree']).is_relative_to(target) for row in worktrees(project)),
                'nested-registered-worktree', target)
        for ancestor in target.parents:
            if ancestor == project:
                break
            require(not project_boundary(ancestor), 'nested-project-boundary', ancestor)
        if entry['kind'] == 'generated':
            require(relative in {'Library', 'Logs', 'obj'}, 'unrecognized-generated-scope', target)
        else:
            parts = Path(relative).parts
            require(len(parts) >= 2 and parts[0] in RESULT_ROOTS
                    and not parts[1].startswith('qualification-supervisor'),
                    'unsafe-output-scope', target)
            if entry['kind'] == 'archive':
                require(target.suffix.lower() in {'.zip', '.7z', '.tar', '.gz'} and (staged or target).is_file(),
                        'invalid-archive', target)
        require(not any(Path(os.fsdecode(name)).is_relative_to(Path(relative))
                        for name in git(project, 'ls-files', '-z').split(b'\0') if name),
                'tracked-target', target)
        ignored_path = relative + '/' if (staged or target).is_dir() else relative
        require(git(project, 'check-ignore', '--', ignored_path, allowed=(0, 1)),
                'target-not-ignored', target)


def inspect(path, *, hash_file=True, locked_stream=None):
    info = path.lstat()
    require(not budget.redirected(info), 'redirected-descendant', path)
    identity = dict(device=info.st_dev, inode=info.st_ino)
    if stat.S_ISDIR(info.st_mode):
        return dict(identity, type='dir')
    require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1, 'aliased-or-nonregular-file', path)
    value = dict(identity, type='file', size=info.st_size, modified=info.st_mtime_ns)
    if hash_file:
        windows.assert_no_named_streams(path)
        if locked_stream is None:
            value['sha256'] = digest(path)
        else:
            # An independent handle cannot read the locked byte on Windows.
            # Hash the same file through the handle that owns the reservation.
            held = os.fstat(locked_stream.fileno())
            require((held.st_dev, held.st_ino, held.st_size, held.st_mtime_ns) ==
                    (info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns),
                    'reservation-lock-identity-changed', path)
            locked_stream.seek(0)
            try:
                value['sha256'] = hashlib.file_digest(locked_stream, 'sha256').hexdigest()
            finally:
                locked_stream.seek(0)
        after = path.lstat()
        require((after.st_ino, after.st_size, after.st_mtime_ns) ==
                (info.st_ino, info.st_size, info.st_mtime_ns), 'changed-during-inventory', path)
    return value


def project_boundary(path, names=None):
    if names is None:
        names = {child.name.casefold() for child in path.iterdir()}
    return ('.git' in names or ('projectsettings' in names and (
        'assets' in names or 'packages' in names or (path / 'ProjectSettings/ProjectVersion.txt').exists()))
        or ({'assets', 'packages'} <= names and (path / 'Packages/manifest.json').exists()))


def owner_save(name):
    name = name.casefold()
    return any(name == save or name.startswith(save + '.') for save in OWNER_SAVES)


def native_documents(directory, names):
    """The documents of the native saves whose receipts, records or tombstone are among these names."""
    return {directory / match.group(1) for match in map(NATIVE_MEMBER.fullmatch, names) if match}


def native_target(target):
    """Refuse a target that is one part of a native save. The save, its receipts and its records retire together."""
    require(not any(owner_save(part) for part in target.parts), 'protected-material-path', target)
    require(not any(NATIVE_MEMBER.fullmatch(part) for part in target.parts), 'part-of-a-native-save', target)
    if target.parent.is_dir():
        siblings = {document.name.casefold() for document in native_documents(target.parent, os.listdir(target.parent))}
        require(target.name.casefold() not in siblings, 'part-of-a-native-save', target)


def native_sets(target, inventory):
    """Every native save inside a target must be complete: its document present and every file verified."""
    directories = {}
    for name in inventory:
        path = target / name
        directories.setdefault(path.parent, []).append(path.name)
    for directory, names in directories.items():
        for document in sorted(native_documents(directory, names)):
            native_identity(document)


def native_identity(document):
    try:
        return folder_set.FolderSet(document).verify()['identity']
    except folder_set.Refused as error:
        raise ValueError(f'incomplete-or-unverified-native-save: {document}: {error}') from error


def snapshot(target, git_worktree=False, locked_files=None):
    items = {}
    locked_files = locked_files or {}
    pending = [target]
    while pending:
        path = pending.pop()
        name = path.relative_to(target).as_posix()
        # Directories are walked without following links. Git administers the
        # sole worktree pointer via its supported remove command.
        require((git_worktree and name == '.git' and path.is_file())
                or '.git' not in (part.casefold() for part in path.relative_to(target).parts),
                'nested-git-metadata', path)
        require(not owner_save(path.name) and
                (git_worktree or 'qualification-supervisor-reservation' not in path.parts),
                'protected-material-path', path)
        item = items[name] = inspect(path, locked_stream=locked_files.get(path))
        if item['type'] == 'dir':
            children = sorted(path.iterdir(), reverse=True)
            names = {child.name.casefold() for child in children}
            require((git_worktree and name == '.') or not project_boundary(path, names),
                    'nested-project-boundary', path)
            pending.extend(children)
    return items


def references(rows, targets=()):
    for row in rows:
        path = path_at(row['path'])
        require(path.is_file() and not any(overlap(path, target) for target in targets),
                'missing-or-retiring-dependency', path)
        is_native = path in native_documents(path.parent, os.listdir(path.parent))
        if 'folder_set_identity' in row:
            # A native save is retained as its whole folder set, not as one file.
            require('sha256' not in row, 'ambiguous-dependency-identity', path)
            require(not any(target.parent == path.parent and target.name.casefold().startswith(path.name.casefold() + '.')
                            for target in targets), 'missing-or-retiring-dependency', path)
            require(SHA256.fullmatch(row['folder_set_identity']) and native_identity(path) == row['folder_set_identity'],
                    'dependency-drift', path)
        else:
            require(not is_native, 'native-save-needs-folder-set-identity', path)
            require(SHA256.fullmatch(row['sha256']) and digest(path) == row['sha256'],
                    'dependency-drift', path)
        require(row.get('role'), 'dependency-role-required', path)


def campaign_records(entry, target, inventory):
    """Bind each exact source record to a reviewed, byte-identical survivor."""
    mapped = {}
    for row in entry['retained']:
        if 'original_path' in row:
            original = path_at(row['original_path'])
            require(original not in mapped, 'duplicate-original-record-mapping', original)
            mapped[original] = row
    for relative, item in inventory.items():
        original = target / relative
        roles = CAMPAIGN_RECORD_ROLES.get(original.name.casefold())
        if item['type'] == 'file' and roles:
            row = mapped.get(original, {})
            require(row.get('role') in roles and row.get('sha256') == item['sha256'],
                    'unpreserved-campaign-record', original)


def registered_dependencies(manifest, targets):
    pin = manifest['dependency_register']
    path = path_at(pin['path'])
    require(not any(overlap(path, target) for target in targets), 'retiring-dependency-register', path)
    register, sha = read(path)
    require(register.get('schema') == 1 and sha == pin['sha256'], 'dependency-register-drift', path)
    for hold in register['protected']:
        protected = path_at(hold['path'])
        mode = hold.get('mode', 'scope')
        require(hold.get('reason') and mode in {'scope', 'exact-target'} and not any(
            protected.is_relative_to(target) or (mode == 'scope' and target.is_relative_to(protected))
            for target in targets),
                'protected-by-dependency-register', protected)
    return [*register['retained'], *manifest.get('retained', [])]


def check_entries(manifest, now):
    require(manifest['schema'] == 1 and manifest['status'] in {'reviewable', 'sealed'},
            'manifest-not-reviewable')
    check_id(manifest['id'])
    require(manifest['entries'], 'empty-manifest')
    ids, scopes = set(), []
    for entry in manifest['entries']:
        check_id(entry['id'])
        require(entry['id'] not in ids, 'duplicate-entry-id', entry['id'])
        ids.add(entry['id'])
        require(classify(entry, now) not in PROTECTED, 'ineligible-disposition', entry['id'])
        target, root, project = (path_at(entry[key]) for key in ('path', 'allowed_root', 'project'))
        is_worktree = entry['kind'] == 'worktree'
        require(within(target, root) and (target == project if is_worktree else within(target, project)),
                'target-outside-scope', target)
        require(not any(part.casefold() == '.git' for part in target.parts)
                and not Path(__file__).is_relative_to(target)
                and not Path.cwd().is_relative_to(target), 'protected-execution-path', target)
        native_target(target)
        require(entry.get('owner', '').strip()
                and entry['owner'].strip().casefold() not in {'unknown', 'uncertain', 'unverified'}
                and all(entry.get(key, '').strip() for key in (
                    'reason', 'ownership_release', 'dependency_disposition', 'material_preservation')),
                'unverified-closeout', target)
        require('hold' not in entry and not any(overlap(target, path) for _, _, path in scopes),
                'held-or-overlapping-target', target)
        if entry['kind'] == 'archive':
            require(any(row['role'] in {'original-receipt', 'evidence-disposition'}
                        for row in entry['retained']), 'archive-disposition-not-pinned', target)
        scopes.append((entry, project, target))
    return scopes


def authorize(manifest, sha, authorization, now):
    require(authorization['manifest_sha256'] == sha and authorization['manifest_id'] == manifest['id']
            and authorization['owner'].strip() and authorization['approval_record'].strip()
            and timestamp(authorization['approved_utc']) <= now < timestamp(authorization['expires_utc']),
            'authorization-invalid-or-expired')


def reservations(project, stack):
    locked_files = {}
    for relative in RESERVATIONS:
        directory = path_at(project / relative)
        lock = path_at(directory / 'execution.lock')
        stream = stack.enter_context(windows.existing_lock(lock))
        if stream is not None:
            locked_files[lock] = stream
    assert_reservations_clear(project)
    return locked_files


def assert_reservations_clear(project):
    for relative in RESERVATIONS:
        active = path_at(project / relative / 'active.json')
        if active.exists():
            row, _ = read(active)
            require('campaign' in row and row['campaign'] is None, 'active-reservation', active)


def save_json(path, value):
    # Same-volume replace, with a flushed, exclusive temporary file.
    import uuid
    temp = path_at(path.with_name(path.name + '.' + uuid.uuid4().hex + '.tmp'))
    with temp.open('x', encoding='utf-8', newline='\n') as stream:
        json.dump(value, stream, indent=2, sort_keys=True)
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(temp, path)


def seal(manifest, now):
    require(manifest['status'] == 'reviewable', 'expected-reviewable-manifest')
    scopes = check_entries(manifest, now)
    targets = [target for _, _, target in scopes]
    references(registered_dependencies(manifest, targets), targets)
    for entry, project, target in scopes:
        references(entry['retained'], targets)
        with ExitStack() as stack:
            stack.enter_context(windows.project_lock(project))
            locked_files = reservations(project, stack)
            windows.assert_quiet(project, target, windows.process_snapshot())
            source_check(entry, project, target)
            entry['snapshot'] = snapshot(target, entry['kind'] == 'worktree', locked_files)
            campaign_records(entry, target, entry['snapshot'])
            native_sets(target, entry['snapshot'])
            entry['logical_bytes'] = sum(item.get('size', 0) for item in entry['snapshot'].values())
    manifest['status'] = 'sealed'
    manifest['sealed_utc'] = now.isoformat()
    return manifest


def execute(manifest, sha, authorization, receipt_dir, now):
    require(manifest['status'] == 'sealed', 'manifest-unsealed')
    authorize(manifest, sha, authorization, now)
    scopes = check_entries(manifest, now)
    targets = [target for _, _, target in scopes]
    registered_dependencies(manifest, targets)
    require(receipt_dir.is_dir() and not any(overlap(receipt_dir, target) for target in targets),
            'unsafe-receipt-directory', receipt_dir)
    results = []
    for entry, project, target in scopes:
        journal = receipt_dir / f'{manifest["id"]}-{entry["id"]}.json'
        try:
            with windows.project_lock(project):
                authorize(manifest, sha, authorization, utc())
                results.append(retire(entry, project, target, manifest, sha, authorization, journal, targets))
        except (KeyError, TypeError, ValueError, OSError, subprocess.SubprocessError) as error:
            result = dict(path=str(target), status='blocked', reason=str(error), receipt=str(journal))
            try:
                result['observed_after'] = budget.capacity(target.parent)
            except OSError:
                pass
            results.append(result)
    return results


def retire(entry, project, target, manifest, sha, authorization, journal, targets):
    journal = path_at(journal)
    existing = journal.exists()
    state = read(journal)[0] if existing else {}
    if existing:
        require(state['sha256'] == sha and state['path'] == str(target)
                and state['status'] in {'prepared', 'staged', 'removed'},
                'receipt-mismatch', journal)
    quarantine = path_at(target.with_name('.dl-retiring-' + journal.stem))
    require(not any(overlap(quarantine, path) for path in targets), 'quarantine-conflict', quarantine)
    require(not overlap(quarantine, journal), 'receipt-conflict', journal)
    if state.get('status') == 'removed':
        require(not target.exists() and not quarantine.exists(), 'recreated-target', target)
        return state
    campaign_records(entry, target, entry['snapshot'])
    deadline = timestamp(authorization['expires_utc'])

    def revalidate(staged=None):
        scopes = targets + [quarantine]
        references(registered_dependencies(manifest, scopes), scopes)
        references(entry['retained'], scopes)
        assert_reservations_clear(project)
        windows.assert_quiet(project, staged or target, windows.process_snapshot())
        authorize(manifest, sha, authorization, utc())

    is_worktree = entry['kind'] == 'worktree'
    with ExitStack() as stack:
        locked_files = reservations(project, stack)
        windows.assert_quiet(project, target, windows.process_snapshot())
        if not existing:
            require(not quarantine.exists(), 'quarantine-already-exists', quarantine)
            source_check(entry, project, target)
            require(snapshot(target, is_worktree, locked_files) == entry['snapshot'], 'target-drift', target)
            native_sets(target, entry['snapshot'])
            state = dict(sha256=sha, path=str(target), id=entry['id'], kind=entry['kind'],
                         quarantine=str(quarantine), reason=entry['reason'], retained=entry['retained'],
                         dependency_disposition=entry['dependency_disposition'],
                         original_identity=entry['snapshot']['.'], owner=authorization['owner'],
                         approval_record=authorization['approval_record'], status='prepared',
                         logical_bytes=entry['logical_bytes'], before=budget.capacity(target.parent),
                         started_utc=utc().isoformat())
            save_json(journal, state)
        if is_worktree:
            if target.exists():
                repo, records = preserved_worktree(entry)
                if any(Path(row['worktree']) == target for row in records):
                    source_check(entry, project, target)
                    require(snapshot(target, True, locked_files) == entry['snapshot'], 'target-drift', target)
                    # Windows cannot remove an open reservation lock. The outer
                    # project mutex continues excluding current supervisors.
                    stack.close()
                    source_check(entry, project, target)
                    revalidate()
                    git(repo, 'worktree', 'remove', '--', str(target))
                else:
                    # Git for Windows may unregister a worktree and then report
                    # a partial filesystem removal. Only a previously prepared
                    # exact retirement can recover that unregistered residual.
                    require(existing and state['status'] == 'prepared' and
                            state.get('kind') == 'worktree' and state.get('id') == entry['id'] and
                            state.get('original_identity') == entry['snapshot']['.'] and
                            state.get('logical_bytes') == entry['logical_bytes'] and
                            state.get('quarantine') == str(quarantine) and not (target / '.git').exists(),
                            'unregistered-worktree-residual-unverified', target)
                    current = snapshot(target, True, locked_files)
                    require(current.get('.') == entry['snapshot']['.'] and all(
                        entry['snapshot'].get(name) == identity for name, identity in current.items()),
                        'worktree-residual-drift', target)
                    state['worktree_recovery'] = 'unregistered-exact-residual'
                    save_json(journal, state)
                    stack.close()

                    def revalidate_residual():
                        revalidate(target)
                        _, current_records = preserved_worktree(entry)
                        require(not (target / '.git').exists() and not any(
                            Path(row['worktree']) == target for row in current_records),
                            'worktree-residual-reassociated', target)

                    remove_staged(target, entry['snapshot'], revalidate_residual, deadline,
                                  git_worktree=True)
            require(not target.exists() and not any(
                Path(row['worktree']) == target for row in worktrees(path_at(entry['repository']))),
                'worktree-removal-incomplete', target)
        else:
            if target.exists():
                require(state['status'] == 'prepared' and not quarantine.exists(), 'retry-conflict', target)
                source_check(entry, project, target)
                require(snapshot(target) == entry['snapshot'], 'target-drift', target)
                revalidate()
                target.rename(quarantine)
            if state['status'] == 'prepared':
                require(snapshot(quarantine) == entry['snapshot'], 'quarantine-drift', quarantine)
                state['status'] = 'staged'
                save_json(journal, state)
            if quarantine.exists():
                source_check(entry, project, target, staged=quarantine)
                remove_staged(quarantine, entry['snapshot'], lambda: revalidate(quarantine), deadline)
        state.update(status='removed', after=budget.capacity(target.parent), finished_utc=utc().isoformat(),
                     completion_owner=authorization['owner'], completion_approval=authorization['approval_record'])
        state['free_bytes_delta'] = state['after']['free_bytes'] - state['before']['free_bytes']
        save_json(journal, state)
        return state


def remove_staged(quarantine, expected, before_removal, deadline, *, git_worktree=False):
    current = snapshot(quarantine, git_worktree)
    require(all(expected.get(name) == identity for name, identity in current.items()),
            'staged-target-drift', quarantine)
    before_removal()
    for name in sorted(current, key=lambda value: (-len(Path(value).parts), value)):
        path = path_at(quarantine / name)
        require(inspect(path, hash_file=False) ==
                {key: value for key, value in current[name].items() if key != 'sha256'},
                'target-changed-before-removal', path)
        require(utc() < deadline, 'authorization-window-closed', path)
        if current[name]['type'] == 'dir':
            path.rmdir()
        else:
            path.unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='action', required=True)
    commands.add_parser('inventory').add_argument('roots', nargs='+')
    tree_command = commands.add_parser('worktrees')
    tree_command.add_argument('repository')
    tree_command.add_argument('--closeout', action='append', default=[])
    commands.add_parser('deduplicate').add_argument('paths', nargs='+')
    for action in ('classify', 'closeout', 'seal', 'retire'):
        command = commands.add_parser(action)
        command.add_argument('manifest')
        if action in ('seal', 'closeout'):
            command.add_argument('output')
        if action == 'retire':
            command.add_argument('--execute', action='store_true')
            command.add_argument('--authorization')
            command.add_argument('--receipts')
    args = parser.parse_args()
    try:
        now = utc()
        if args.action == 'inventory':
            output = budget.inventory(deduplicate(path_at(path) for path in args.roots))
        elif args.action == 'worktrees':
            output = worktrees(path_at(args.repository))
            completed = {}
            for closeout_path in args.closeout:
                record, _ = read(closeout_path)
                for row in record['entries']:
                    if row['kind'] == 'worktree' and classify(row, now) == 'expired':
                        completed[path_at(row['path'])] = row['head']
            for row in output:
                row['completed_for_review'] = ('locked' not in row and 'prunable' not in row
                                               and completed.get(Path(row['worktree'])) == row['HEAD'])
        elif args.action == 'deduplicate':
            output = [str(path) for path in deduplicate(path_at(path) for path in args.paths)]
        else:
            manifest, sha = read(args.manifest)
            if args.action == 'classify':
                output = [dict(id=row['id'], path=row['path'], status=classify(row, now))
                          for row in manifest['entries']]
            elif args.action == 'closeout':
                output = closeout(manifest, path_at(args.output), now)
            elif args.action == 'seal':
                destination = path_at(args.output)
                require(not destination.exists() and not any(
                    overlap(destination, path_at(row['path'])) for row in manifest['entries']),
                    'unsafe-seal-output', destination)
                sealed = seal(manifest, now)
                with destination.open('x', encoding='utf-8', newline='\n') as stream:
                    json.dump(sealed, stream, indent=2, sort_keys=True)
                output = dict(path=str(destination), sha256=digest(destination))
            elif args.execute:
                require(args.authorization and args.receipts, 'authorization-and-receipts-required')
                require(not any(overlap(path_at(file), path_at(row['path'])) for row in manifest['entries']
                                for file in (args.manifest, args.authorization)), 'retiring-control-record')
                output = execute(manifest, sha, read(args.authorization)[0], path_at(args.receipts), now)
            else:
                check_entries(manifest, now)
                output = dict(dry_run=True, manifest_sha256=sha, status=manifest['status'],
                              entries=[dict(path=row['path'], status=classify(row, now),
                                            logical_bytes=row.get('logical_bytes'))
                                       for row in manifest['entries']])
        print(json.dumps(output, indent=2))
        return int(args.action == 'retire' and args.execute and
                   any(row['status'] != 'removed' for row in output))
    except (ValueError, KeyError, OSError, TypeError, subprocess.SubprocessError) as error:
        print(error, file=sys.stderr)
        return 2


if __name__ == '__main__':
    sys.exit(main())
