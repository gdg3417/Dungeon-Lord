"""Owner-authorized, separate historical abandonment and lease release."""
from contextlib import ExitStack
import ctypes
import re
import subprocess

import development_storage as storage
import qualification_supervisor as supervisor
import qualification_windows as win
import storage_windows as windows


CHECK_ERRORS = (ValueError, OSError, KeyError, TypeError, subprocess.SubprocessError)
REVIEW_FIELDS = ('reason', 'ownership_review', 'descendant_review', 'restoration_disposition',
                 'material_findings', 'continuing_dependencies')


def process_records(campaign, state):
    storage.require(state['status'] != 'RUNNING' or state.get('supervisor_process'),
                    'missing-running-supervisor-identity', campaign)
    paths = set()
    for claim in [campaign / 'launch.claim', *sorted(campaign.glob('resume-*.claim'))]:
        if storage.path_at(claim).exists():
            receipt = storage.path_at(claim.with_suffix('.json'))
            storage.require(receipt.is_file(), 'missing-dispatch-identity', receipt)
            paths.update((claim, receipt))
    for receipt in [campaign / 'launch.json', *sorted(campaign.glob('resume-*.json'))]:
        if storage.path_at(receipt).exists():
            paths.add(receipt)
    for stage in state['selected']:
        storage.check_id(stage)
        storage.require(any(row['id'] == stage for row in state['plan']['stages']),
                        'unrecognized-stage', stage)
        directory = storage.path_at(campaign / stage)
        if not directory.exists():
            continue
        started = storage.path_at(directory / 'started.json')
        storage.require(started.is_file(), 'missing-stage-identity', stage)
        paths.add(started)
        for name in ['child.json', 'exit.json', 'result.json', 'stop-intent.json',
                     'player.json', 'planned-stop.json']:
            path = directory / name
            if storage.path_at(path).exists():
                paths.add(path)
    # Campaign host metadata describes the platform. The supervisor process
    # is the only process identity owned directly by the campaign envelope.
    records = [*state['stages'].values()]
    if 'supervisor_process' in state:
        records.append(dict(supervisor_process=state['supervisor_process']))
    inventory = {}
    for path in sorted(paths):
        relative = path.relative_to(campaign).as_posix()
        if path.suffix == '.claim':
            inventory[relative] = storage.digest(path)
            continue
        record, inventory[relative] = storage.read(path)
        if path.name == 'started.json':
            storage.require(record['campaign'] == state['id'] and record['stage'] == path.parent.name,
                            'stage-ownership-uncertain', path)
        if path.parent == campaign:
            storage.require(record.get('process'), 'missing-dispatch-process', path)
        records.append(record)
    return records, inventory


def ensure_recorded_quiet(records):
    for record in records:
        if 'job' in record:
            job = record['job']
            storage.require(re.fullmatch(r'Local\\DLQ-[a-f0-9]{32}', job), 'unknown-job', job)
            # This supplements process inspection and the independently
            # verified descendant record. An absent named job alone is weak.
            handle = win.open_job(0x0004, False, job)
            if handle:
                win.close(handle)
                raise ValueError(f'owned-job-still-present: {job}')
            storage.require(ctypes.get_last_error() == 2, 'cannot-inspect-job', job)
        for key in ('supervisor_process', 'process', 'child_process', 'host', 'player'):
            if key in record:
                identity = record[key]
                storage.require(identity is not None and set(identity) == {'pid', 'created', 'executable'}
                                and isinstance(identity['pid'], int) and identity['pid'] > 0,
                                'unknown-process-identity', key)
                storage.require(not win.matches(identity), 'owned-process-still-live', identity['pid'])


def reservation_status(base, campaign):
    path = storage.path_at(base / 'active.json')
    if not path.exists():
        return 'absent'
    row, _ = storage.read(path)
    if row['campaign'] == str(campaign):
        return 'matching'
    if row['campaign'] is not None:
        return 'other-campaign-held'
    return 'released-matching' if row.get('previous') == str(campaign) else 'clear'


def retained_review(request, campaign, sha, inventory):
    rows = request['retained']
    reviews = [row for row in rows if row['role'] == 'quiescence-record']
    storage.require(len(reviews) == 1 and any(
        row['role'] == 'original-campaign' and row['sha256'] == sha for row in rows),
        'missing-required-abandonment-record')
    storage.references(rows, [campaign])
    review, review_sha = storage.read(reviews[0]['path'])
    storage.require(review_sha == reviews[0]['sha256'] and review['schema'] == 1
                    and review['campaign'] == str(campaign)
                    and review['campaign_sha256'] == sha and review['process_evidence'] == inventory
                    and review['descendants_clear'] is True and review['descendant_basis'].strip(),
                    'quiescence-review-missing-or-stale')


def prior_receipt(marker, sha, original_sha):
    prior = storage.read(marker)[0] if marker.exists() else None
    if prior:
        storage.require(prior['manifest_sha256'] == sha and prior['campaign_sha256'] == original_sha
                        and prior['status'] in {'RELEASE_PENDING', 'ABANDONED'},
                        'abandonment-receipt-conflict')
    return prior


def assess(campaign, request, sha, original_sha, state, lease, marker, locked):
    """Read state even for an incomplete draft, reporting each independent blocker."""
    blockers = []

    def check(label, operation, default=None):
        try:
            return operation()
        except CHECK_ERRORS as error:
            blockers.append(dict(check=label, reason=str(error)))
            return default

    if not locked:
        blockers.append(dict(check='execution-lock', reason='exclusive-existing-lock-not-verified'))
    current = check('current-reservation', lambda: reservation_status(lease.base, campaign), 'unverified')
    legacy = check('legacy-reservation', lambda: reservation_status(lease.legacy_base, campaign), 'unverified')
    prior = check('prior-receipt', lambda: prior_receipt(marker, sha, original_sha))
    if legacy not in {'absent', 'clear', 'released-matching'}:
        blockers.append(dict(check='legacy-reservation', reason='legacy-reservation-held-or-unverified'))
    if not (current == 'matching' and (not prior or prior['status'] == 'RELEASE_PENDING')
            or current == 'released-matching' and prior):
        blockers.append(dict(check='current-reservation', reason='reservation-ownership-uncertain'))
    valid = (all(isinstance(request.get(key), str) and request[key].strip() for key in REVIEW_FIELDS)
             and isinstance(request.get('retained'), list))
    if not valid:
        blockers.append(dict(check='request', reason='incomplete-abandonment-request'))
    if request.get('campaign_sha256') != original_sha or request.get('recorded_status') != state['status']:
        blockers.append(dict(check='original-campaign', reason='original-campaign-drift'))
    check('live-campaign-identity', lambda: storage.require(
        storage.read(campaign / 'campaign.json') == (state, original_sha),
        'original-campaign-drift'))
    if state['status'] not in {'READY', 'RUNNING', 'INCOMPLETE'}:
        blockers.append(dict(check='original-campaign', reason='unsupported-original-status'))
    records, inventory = check('recorded-processes', lambda: process_records(campaign, state),
                               ([], None))
    check('host-process-visibility', lambda: windows.assert_quiet(
        lease.project, campaign, windows.process_snapshot()))
    if inventory is not None:
        check('recorded-processes-and-jobs', lambda: ensure_recorded_quiet(records))
    if inventory is not None:
        check('retained-review', lambda: retained_review(request, campaign, original_sha, inventory))
    disposition = ('already-released' if prior and prior['status'] == 'ABANDONED'
                   else 'ready-to-finalize' if prior and current == 'released-matching'
                   else 'ready-for-authorized-release')
    return dict(structurally_valid=valid, disposition='blocked' if blockers else disposition,
                current_reservation=current, legacy_reservation=legacy,
                observed_process_evidence=inventory, blockers=blockers)


def acquire_existing(stack, lease, *, read_only):
    stack.enter_context(windows.project_lock(lease.project))
    stack.enter_context(windows.existing_lock(storage.path_at(lease.base / 'execution.lock'),
                                               required=True, read_only=read_only))
    stack.enter_context(windows.existing_lock(storage.path_at(lease.legacy_base / 'execution.lock'),
                                               read_only=read_only))


def abandon(campaign_path, request_path, authorization_path=None):
    campaign = storage.path_at(campaign_path)
    request, sha = storage.read(request_path)
    storage.check_id(request['id'])
    storage.require(request['schema'] == 1 and request['operation'] == 'historical-abandonment'
                    and campaign == storage.path_at(request['campaign']), 'invalid-abandonment-request')
    storage.require(not storage.overlap(campaign, storage.path_at(request_path)) and (
        authorization_path is None or
        not storage.overlap(campaign, storage.path_at(authorization_path))), 'control-record-in-campaign')
    original = campaign / 'campaign.json'
    observed_state, original_sha = storage.read(original)
    try:
        campaign, state = supervisor.load(campaign)
    except CHECK_ERRORS as error:
        if authorization_path is not None:
            raise
        report = dict(dry_run=True, manifest_sha256=sha, campaign=str(campaign),
                      structurally_valid=False, disposition='blocked',
                      blockers=[dict(check='campaign-location', reason=str(error))])
        # An older location may still own a binding legacy reservation.
        project = storage.path_at(observed_state['project'])
        if campaign.parent == project / 'Temp/qualification-supervisor':
            lease = supervisor.Lease(project)
            report.update(legacy_reservation=reservation_status(lease.legacy_base, campaign),
                          current_reservation=reservation_status(lease.base, campaign))
        return report
    marker = storage.path_at(campaign / 'historical-abandonment.json')
    lease = supervisor.Lease(storage.path_at(state['project']))
    if authorization_path is None:
        with ExitStack() as stack:
            try:
                acquire_existing(stack, lease, read_only=True)
            except CHECK_ERRORS as error:
                readiness = assess(campaign, request, sha, original_sha, state, lease, marker, False)
                readiness['blockers'][0]['reason'] = str(error)
            else:
                readiness = assess(campaign, request, sha, original_sha, state, lease, marker, True)
        return dict(dry_run=True, manifest_sha256=sha, campaign=str(campaign),
                    recorded_status=state['status'], **readiness)
    authorization, _ = storage.read(authorization_path)
    storage.authorize(request, sha, authorization, storage.utc())

    def revalidate():
        storage.require(storage.digest(original) == original_sha, 'original-campaign-drift', original)
        current = assess(campaign, request, sha, original_sha, state, lease, marker, True)
        storage.require(not current['blockers'], 'abandonment-blocked', current['blockers'])
        storage.authorize(request, sha, authorization, storage.utc())
        return current['disposition']

    with ExitStack() as stack:
        acquire_existing(stack, lease, read_only=False)
        disposition = revalidate()
        if disposition == 'already-released':
            return prior_receipt(marker, sha, original_sha)
        if not marker.exists():
            data = dict(request, manifest_sha256=sha, status='RELEASE_PENDING',
                        qualification_credit=False, observed_status='INCOMPLETE',
                        prepared_utc=supervisor.utc(), source_sha=state['source_sha'])
            supervisor.atomic(marker, data)
        data = prior_receipt(marker, sha, original_sha)
        if disposition == 'ready-for-authorized-release':
            data['release_approval'] = {field: authorization[field] for field in (
                'owner', 'approval_record', 'approved_utc', 'expires_utc')}
            supervisor.atomic(marker, data)
        disposition = revalidate()
        if disposition == 'ready-for-authorized-release':
            lease.release(campaign)
            data['released_utc'] = supervisor.utc()
        data.update(status='ABANDONED', finalized_utc=supervisor.utc(),
                    owner=authorization['owner'], authorization=authorization['approval_record'])
        supervisor.atomic(marker, data)
        return data
