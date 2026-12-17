"""Keep prior containers by exact reference and loose rollback material by value."""
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

from qualification_inputs import no_redirect
from storage_budget import warn

BASELINE = 'historical-evidence-before.json'
INVENTORY = 'historical-evidence-references.json'
ROLLBACK = 'historical-loose-rollback.zip'
LEGACY = 'historical-evidence-preserved.zip'
ARCHIVE_SUFFIXES = {'.zip', '.7z', '.rar', '.tar', '.gz', '.bz2', '.xz'}


def sha256(stream):
    return hashlib.file_digest(stream, 'sha256').hexdigest()


def identity(path):
    with path.open('rb') as stream:
        return sha256(stream)


def rows(root, out, *, allow_missing=False):
    result = {}
    identities = set()
    for row in json.loads((out / BASELINE).read_bytes()):
        path = Path(row['path'])
        no_redirect(path)
        if (not path.is_absolute() or not path.resolve().is_relative_to(root.resolve())
                or path.is_relative_to(out) or path == root
                or (not allow_missing and not path.is_file())):
            raise ValueError(f'Unsafe or missing historical evidence: {path}')
        relative = path.relative_to(root).as_posix()
        if relative.casefold() in identities:
            raise ValueError(f'Duplicate historical evidence: {relative}')
        identities.add(relative.casefold())
        result[relative] = row['sha256']
    return result


def prepare(root, out, *, incident=False, incident_copies=None):
    """Create no nested archive payloads. Original preservation inventory stays intact."""
    no_redirect(root)
    no_redirect(out)
    no_redirect(out / BASELINE)
    if incident:
        zip_name = 'historical-evidence-after-incident.zip'
        references_name = 'historical-evidence-after-incident-references.json'
    else:
        zip_name, references_name = ROLLBACK, INVENTORY
        if (out / LEGACY).exists():
            raise ValueError('Preserve the original backup. Use a fresh campaign.')
    for name in (zip_name, references_name):
        no_redirect(out / name)
        if (out / name).exists():
            raise ValueError(f'Preservation artifact already exists: {name}')
    expected = rows(root, out, allow_missing=incident)
    references, rollback, changed_archives = {}, {}, {}
    unavailable = []
    for name, digest in expected.items():
        path = root / name
        if incident and not path.exists():
            unavailable.append(name)
            continue
        current = identity(path)
        if not incident and current != digest:
            raise ValueError(f'Historical evidence changed before preservation: {name}')
        if path.suffix.lower() in ARCHIVE_SUFFIXES or zipfile.is_zipfile(path):
            if incident and current != digest:
                copies = incident_copies or {}
                if name not in copies:
                    raise ValueError(f'Changed archive requires an independent exact incident copy: {name}')
                copy = Path(copies[name])
                no_redirect(copy)
                if (not copy.is_absolute() or not copy.is_file() or copy.samefile(path)
                        or copy.resolve().is_relative_to(out.resolve()) or identity(copy) != current):
                    raise ValueError(f'Invalid independent incident copy: {name}')
                changed_archives[name] = dict(path=str(copy), sha256=current, original_sha256=digest)
            else:
                references[name] = current
        else:
            rollback[name] = current
    with zipfile.ZipFile(out / zip_name, 'x', zipfile.ZIP_DEFLATED) as archive:
        for name, digest in rollback.items():
            with (root / name).open('rb') as source, archive.open(name, 'w', force_zip64=True) as dest:
                shutil.copyfileobj(source, dest)
            with archive.open(name) as member:
                if sha256(member) != digest:
                    raise ValueError(f'Rollback input changed during preservation: {name}')
    with (out / references_name).open('x', encoding='utf-8') as stream:
        json.dump(dict(schema=1, baseline_sha256=identity(out / BASELINE), references=references,
                       rollback=rollback, unavailable=unavailable,
                       changed_archives=changed_archives,
                       rollback_sha256=identity(out / zip_name)), stream, indent=2)


def verify(root, out):
    """Validate the compact record and rollback backup before dispatch."""
    warn(out.parent)
    for name in (INVENTORY, ROLLBACK, LEGACY, BASELINE):
        no_redirect(out / name)
    if not (out / INVENTORY).exists() and not (out / ROLLBACK).exists():
        if not zipfile.is_zipfile(out / LEGACY):
            raise ValueError('Historical backup is incomplete')
        # Legacy archive membership varied by adapter. Verify every member the
        # recorded backup actually supplied against the original inventory.
        expected = rows(root, out)
        with zipfile.ZipFile(out / LEGACY) as archive:
            names = archive.namelist()
            if len(names) != len(set(names)) or not set(names) <= expected.keys():
                raise ValueError('Historical legacy rollback membership changed')
            verify_members(archive, names, expected)
        return set()
    proof = json.loads((out / INVENTORY).read_bytes())
    expected = rows(root, out)
    references, rollback = proof['references'], proof['rollback']
    if (proof['schema'] != 1 or proof['baseline_sha256'] != identity(out / BASELINE)
            or references.keys() & rollback.keys() or references | rollback != expected
            or identity(out / ROLLBACK) != proof['rollback_sha256']):
        raise ValueError('Historical preservation inventory or rollback archive changed')
    with zipfile.ZipFile(out / ROLLBACK) as archive:
        if sorted(archive.namelist()) != sorted(rollback):
            raise ValueError('Historical rollback membership changed')
        verify_members(archive, rollback, expected)
    for name, expected_sha in references.items():
        if identity(root / name) != expected_sha:
            raise ValueError(f'Historical archive reference changed: {name}')
    return {root / name for name in references}


def verify_members(archive, names, expected):
    for name in names:
        with archive.open(name) as member:
            if sha256(member) != expected[name]:
                raise ValueError(f'Historical rollback member changed: {name}')
