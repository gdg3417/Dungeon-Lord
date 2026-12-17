"""Owner-authorized, separate historical abandonment and lease release."""
import ctypes
import re

import development_storage as storage
import qualification_supervisor as supervisor
import qualification_windows as win
import storage_windows as windows


def ensure_quiet(campaign, state):
    project = storage.path_at(state['project'])
    windows.assert_quiet(project, campaign, windows.process_snapshot())
    storage.require(state['status'] != 'RUNNING' or state.get('supervisor_process'),
                    'missing-running-supervisor-identity', campaign)
    records = [state, *state['stages'].values()]
    for claim in [campaign / 'launch.claim', *campaign.glob('resume-*.claim')]:
        if claim.exists():
            # A claim without the matching dispatch identity is uncertain.
            records.append(storage.read(claim.with_suffix('.json'))[0])
    for receipt in [campaign / 'launch.json', *campaign.glob('resume-*.json')]:
        if receipt.exists():
            records.append(storage.read(receipt)[0])
    for stage in state['selected']:
        storage.check_id(stage)
        storage.require(any(row['id'] == stage for row in state['plan']['stages']),
                        'unrecognized-stage', stage)
        directory = storage.path_at(campaign / stage)
        if not directory.exists():
            continue
        started, _ = storage.read(directory / 'started.json')
        storage.require(started['campaign'] == state['id'] and started['stage'] == stage,
                        'stage-ownership-uncertain', stage)
        records.append(started)
        for name in ['child.json', 'exit.json', 'result.json', 'stop-intent.json']:
            path = directory / name
            if path.exists():
                records.append(storage.read(path)[0])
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


def abandon(campaign_path, request_path, authorization_path=None):
    campaign = storage.path_at(campaign_path)
    request, sha = storage.read(request_path)
    storage.check_id(request['id'])
    storage.require(request['schema'] == 1 and request['operation'] == 'historical-abandonment'
                    and campaign == storage.path_at(request['campaign'])
                    and all(request.get(key, '').strip() for key in (
                        'reason', 'ownership_review', 'descendant_review', 'restoration_disposition',
                        'material_findings', 'continuing_dependencies')),
                    'incomplete-abandonment-request')
    storage.require(not storage.overlap(campaign, storage.path_at(request_path)) and (
        authorization_path is None or
        not storage.overlap(campaign, storage.path_at(authorization_path))), 'control-record-in-campaign')
    original = campaign / 'campaign.json'
    _, original_sha = storage.read(original)
    storage.require(original_sha == request['campaign_sha256'], 'original-campaign-drift', original)
    campaign, state = supervisor.load(campaign)
    storage.require(state['status'] in {'READY', 'RUNNING', 'INCOMPLETE'}
                    and request['recorded_status'] == state['status'],
                    'unsupported-original-status', state['status'])
    storage.require({'original-campaign', 'quiescence-record'} <= {row['role'] for row in request['retained']}
                    and any(row['role'] == 'original-campaign' and row['sha256'] == original_sha
                            for row in request['retained']), 'missing-required-abandonment-record')
    storage.references(request['retained'], [campaign])
    if authorization_path is None:
        return dict(dry_run=True, manifest_sha256=sha, campaign=str(campaign),
                    recorded_status=state['status'])
    authorization, _ = storage.read(authorization_path)
    storage.authorize(request, sha, authorization, storage.utc())
    marker = storage.path_at(campaign / 'historical-abandonment.json')
    project = storage.path_at(state['project'])
    with supervisor.Lease(project) as lease:
        storage.require(storage.digest(original) == original_sha, 'original-campaign-drift', original)
        reservation, _ = storage.read(lease.base / 'active.json')
        legacy = storage.path_at(lease.legacy_base / 'active.json')
        if legacy.exists():
            row, _ = storage.read(legacy)
            storage.require('campaign' in row and row['campaign'] is None, 'legacy-reservation-held')
        prior = storage.read(marker)[0] if marker.exists() else None
        if prior:
            storage.require(prior['manifest_sha256'] == sha and prior['campaign_sha256'] == original_sha,
                            'abandonment-receipt-conflict')
        released = reservation.get('campaign') is None and reservation.get('previous') == str(campaign)
        storage.require(reservation.get('campaign') == str(campaign) or (prior and released),
                        'reservation-ownership-uncertain')
        if prior and released and prior['status'] == 'ABANDONED':
            return prior
        with windows.existing_lock(storage.path_at(lease.legacy_base / 'execution.lock')):
            ensure_quiet(campaign, state)
            data = dict(request, manifest_sha256=sha, status='RELEASE_PENDING',
                        qualification_credit=False, observed_status='INCOMPLETE',
                        owner=authorization['owner'], authorization=authorization['approval_record'],
                        prepared_utc=supervisor.utc(), source_sha=state['source_sha'])
            supervisor.atomic(marker, data)
            if not released:
                lease.release(campaign)
            data.update(status='ABANDONED', released_utc=supervisor.utc())
            supervisor.atomic(marker, data)
            return data
