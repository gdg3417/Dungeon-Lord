"""Offline tool for a native save's folder set. See the native registry, "Native root format v2".

A native save is one unit: <save>, <save>.fine-input.receipt (plus .fine-input.pending and .fine-input.prepare
when present), <save>.deleting when present, and <save>.fine-records/ with all its contents. The older copies of the
save, <save>.previous with <save>.previous.receipt and <save>.opened-backup/ (timed-save design, 9.1), belong to the
set when present. They are reported, and are not part of the identity, because the save opens without them.

  identity <save>            Verify the set, then print its identity.
  verify <save>              Check that every file the save needs is present and unaltered.
  copy <save> <folder>       Verify the set, copy all of it to a new folder, and verify the copy. For evidence.

No command changes the save. verify is necessary, not sufficient. It reads frame headers and reference tables and hashes every record, and it
checks that a receipt pins the document. It does not decode payloads: only opening the save in the game proves that
the save is fully valid. Exit codes: 0 success, 1 refused, 2 usage.
"""
import argparse
import base64
import binascii
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import struct
import sys

LIMITS = Path(__file__).resolve().parents[2] / "Assets/_Project/Data/Production/Save/fine_store_limits.json"
SCHEMA, OWNER = 24, "fineForeground"
OWNER_FIELDS = ["SpatialRegistration", "SaveId", "PublicationSequence", "RootPrimary", "Reference", "StoreReferences"]
MANIFEST, EMPTY_ROOT = "fine.root.occupied.v4", "fine.root.empty.v2"
MAGIC, CODEC_VERSION, KIND_VERSION, MAXIMUM_KIND_BYTES = b"DLFR", 1, 3, 64
RECEIPT_TAG = "fine.h1.accepted-input.v1"
TRANSITION_TAG = "fine.h1.accepted-input.root-transition.v1"
SCHEDULER, EXECUTABLE, MAXIMUM_RECEIPT_BYTES = "fine.scheduler.exact.v1", "fine.foreground.starter.v5", 1024
# Record kind: (byte limit, reference limit) as functions of the limits file.
KINDS = {
    "fine.record.template": ("MaximumTemplateBytes", lambda l: 0),
    "fine.record.primary": ("MaximumPrimaryBytes", lambda l: l["MaximumHistoryReferences"] + l["MaximumFloorPageReferences"]),
    "fine.record.primary-floor": ("MaximumPrimaryFloorBytes", lambda l: 0),
    "fine.record.primary-history": ("MaximumPrimaryHistoryBytes", lambda l: 0),
    "fine.record.runtime": ("MaximumRuntimeBytes", lambda l: l["MaximumHistoryReferences"] + l["MaximumFloorPageReferences"]),
    "fine.record.runtime-floor": ("MaximumRuntimeFloorBytes", lambda l: 0),
    "fine.record.history": ("MaximumHistoryBytes", lambda l: 0),
    "fine.record.floor-page": ("MaximumFloorPageBytes", lambda l: 2 * l["MaximumFloorPageEntries"]),
    "fine.record.expedition": ("MaximumExpeditionBytes", lambda l: 1),
    "fine.record.apparatus": ("MaximumApparatusBytes", lambda l: 0),
    "fine.record.continuity": ("MaximumContinuityBytes", lambda l: 0),
}
DIGEST = re.compile(r"[0-9a-f]{64}")
DECIMAL = r"(?:0|[1-9][0-9]{0,18})"
TEMPORARY = re.compile(rf"\.tmp-{DECIMAL}-{DECIMAL}")
LOCK = ".session.lock"
PREVIOUS, PREVIOUS_RECEIPT, OPENED_BACKUP = ".previous", ".previous.receipt", ".opened-backup"
BACKUP_NAMES = ("document", "receipt", "document.next", "receipt.next")


class Refused(Exception):
    pass


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode("utf-8")


def load_limits(path=LIMITS):
    return json.loads(Path(path).read_text(encoding="utf-8"))


class Reader:
    """Little-endian reads that refuse to run past the end."""

    def __init__(self, data):
        self.data, self.at = data, 0

    def take(self, count):
        if count < 0 or self.at + count > len(self.data):
            raise Refused("truncated")
        self.at += count
        return self.data[self.at - count:self.at]

    def unpack(self, layout):
        return struct.unpack("<" + layout, self.take(struct.calcsize("<" + layout)))[0]

    def kind(self):
        length = self.unpack("i")
        if not 0 < length <= MAXIMUM_KIND_BYTES:
            raise Refused("bad kind length")
        try:
            return self.take(length).decode("utf-8")
        except UnicodeDecodeError:
            raise Refused("bad kind text")

    def reference(self):
        return self.kind(), self.unpack("H"), self.take(32).hex()

    def text(self):
        """BinaryWriter.Write(string): a 7-bit encoded byte length, then UTF-8. Receipts only."""
        length = shift = 0
        while True:
            value = self.take(1)[0]
            length |= (value & 0x7F) << shift
            if value < 0x80:
                break
            shift += 7
            if shift > 28:
                raise Refused("bad receipt text")
        try:
            return self.take(length).decode("utf-8")
        except UnicodeDecodeError:
            raise Refused("bad receipt text")

    def end(self):
        if self.at != len(self.data):
            raise Refused("trailing bytes")


def read_frame(data, kind, maximum_references, version=KIND_VERSION):
    """Reference table of one frame of the expected kind. The payload is skipped, its length is checked."""
    reader = Reader(data)
    if reader.take(4) != MAGIC or reader.unpack("H") != CODEC_VERSION:
        raise Refused("unknown codec")
    if reader.kind() != kind or reader.unpack("H") != version:
        raise Refused("unexpected kind or version")
    count = reader.unpack("i")
    if not 0 <= count <= maximum_references:
        raise Refused("too many references")
    references = [reader.reference() for _ in range(count)]
    reader.take(reader.unpack("i"))
    reader.end()
    return references


def strict_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise Refused(f"duplicate member {key}")
        result[key] = value
    return result


def decode_base64(text):
    try:
        data = base64.b64decode(text, validate=True)
    except (binascii.Error, ValueError, TypeError):
        raise Refused("bad base64")
    if base64.b64encode(data).decode("ascii") != text:
        raise Refused("noncanonical base64")
    return data


def read_document(data, limits):
    """The save id, publication sequence and record references of one native document."""
    try:
        root = json.loads(data.decode("utf-8"), object_pairs_hook=strict_object)
    except (UnicodeDecodeError, json.JSONDecodeError, RecursionError):
        raise Refused("the document is not valid JSON")
    if not isinstance(root, dict) or list(root) != ["schema", "schemaVersion", "primary", OWNER] or \
            root["schema"] != "save_root" or root["schemaVersion"] != SCHEMA:
        raise Refused("the document is not a native (schema 24) save")
    owner = root[OWNER]
    if not isinstance(owner, dict) or list(owner) != OWNER_FIELDS or owner["SpatialRegistration"] != SCHEMA or \
            not isinstance(owner["RootPrimary"], dict) or type(owner["PublicationSequence"]) is not int or \
            not isinstance(owner["SaveId"], str):
        raise Refused("the document's native members are not of this format")
    if owner["StoreReferences"] != "":
        raise Refused("StoreReferences is not empty: this document needs a newer tool")
    primary = owner["RootPrimary"]
    kind = primary.get("Kind")
    references = []
    if kind == MANIFEST:
        if list(primary) != ["Kind", "Manifest"]:
            raise Refused("bad root manifest member")
        manifest = decode_base64(primary["Manifest"])
        if len(manifest) > limits["MaximumManifestBytes"]:
            raise Refused("the root manifest is over its limit")
        references = read_frame(manifest, MANIFEST, 5 + limits["MaximumExpeditionReferences"])
    elif kind is not None and kind != EMPTY_ROOT:
        raise Refused(f"unsupported root kind {kind}")
    return owner["SaveId"], owner["PublicationSequence"], references


def read_receipt(data):
    if len(data) > MAXIMUM_RECEIPT_BYTES:
        raise Refused("receipt over its limit")
    reader = Reader(data)
    tag = reader.text()
    if tag not in (RECEIPT_TAG, TRANSITION_TAG) or reader.text() != SCHEDULER or reader.text() != EXECUTABLE:
        raise Refused("unknown receipt")
    receipt = {"save_id": reader.text(), "sequence": reader.unpack("q")}
    names = ("predecessor", "previous_receipt", "document", "root", "transcript", "confirmed", "context")
    receipt.update((name, reader.text()) for name in names)
    for layout in "qqiqqi":  # accepted, processed (two parts), closed, wall (two parts)
        reader.unpack(layout)
    if tag == TRANSITION_TAG:
        receipt["prior_root"], receipt["prior_transcript"] = reader.text(), reader.text()
    reader.end()
    return receipt


def redirected(path):
    return os.path.islink(path) or os.path.isjunction(path)


def native_saves(folder):
    """The native saves directly in a folder, also when their document is missing."""
    names = set()
    for path in Path(folder).iterdir():
        match = re.fullmatch(r"(.+)\.(?:fine-records|fine-input\.(?:receipt|pending|prepare)|deleting)", path.name)
        if match:
            names.add(match.group(1))
    return [Path(folder) / name for name in sorted(names)]


class FolderSet:
    def __init__(self, save, limits=None):
        self.save = Path(os.path.abspath(save))
        self.limits = limits or load_limits()
        self.store = self.sibling(".fine-records")

    def sibling(self, suffix):
        return self.save.with_name(self.save.name + suffix)

    def verify(self):
        """Raises Refused at the first problem that makes the set unusable. Writes nothing."""
        tombstone = self.sibling(".deleting")
        if tombstone.exists():
            raise Refused("this save is being deleted: finish the deletion in the game")
        if not self.save.is_file() or redirected(self.save):
            raise Refused("the save document is missing")
        document = self.save.read_bytes()
        save_id, sequence, references = read_document(document, self.limits)
        digest = sha256(document)

        receipts, pinned = {}, []
        for name in ("receipt", "pending"):
            path = self.sibling(".fine-input." + name)
            if not path.exists():
                continue
            data = path.read_bytes()
            try:
                receipt = read_receipt(data)
            except Refused as error:
                raise Refused(f"{name}: {error}")
            receipts[name] = sha256(data)
            if receipt["document"] == digest and receipt["save_id"] == save_id and receipt["sequence"] == sequence:
                pinned.append(name)
        prepare = self.sibling(".fine-input.prepare")
        if prepare.exists():
            receipts["prepare"] = sha256(prepare.read_bytes())  # May be a partial write: identity only.
        if len(pinned) != 1:
            raise Refused("no receipt pins this document" if not pinned else "two receipts pin this document")
        evidence = sorted(path.name for path in self.save.parent.glob(self.save.name.replace("[", "[[]") + ".canonical-write-*"))

        listing = self.listing()
        records = self.closure(references)
        kinds = {}
        for name in listing:
            kind = ("lock" if name == LOCK else "active" if name in records else "unreachable" if DIGEST.fullmatch(name) else
                    "temporary" if TEMPORARY.fullmatch(name) else "unknown")
            kinds.setdefault(kind, []).append(name)
        identity = {"document": digest, "receipts": receipts, "records": sorted(records)}
        return {
            "status": "verified",
            "identity": sha256(canonical(identity)),
            "parts": identity,
            "document_bytes": len(document),
            "record_bytes": sum(records.values()),
            "pinned_by": pinned[0],
            # An interrupted publication. The game's own recovery finishes it at the next open.
            "recovery_outstanding": bool(evidence) or "pending" in receipts or "prepare" in receipts,
            "fallback": self.fallback(),
            "other_files": {kind: names for kind, names in sorted(kinds.items()) if kind not in ("active", "lock")},
            "note": "Files are present and unaltered. Only opening the save in the game proves it is fully valid.",
        }

    def fallback(self):
        """The older copies of the save that are present, by file name and digest."""
        found = {}
        for suffix in (PREVIOUS, PREVIOUS_RECEIPT):
            path = self.sibling(suffix)
            if os.path.lexists(path):
                if redirected(path) or not path.is_file():
                    raise Refused(f"{path.name} is not a plain file")
                found[suffix] = sha256(path.read_bytes())
        backup = self.sibling(OPENED_BACKUP)
        if os.path.lexists(backup):
            if redirected(backup) or not backup.is_dir():
                raise Refused("the backup folder is not a plain directory")
            for path in sorted(backup.iterdir()):
                if redirected(path) or not path.is_file() or path.name not in BACKUP_NAMES and not DIGEST.fullmatch(path.name):
                    raise Refused(f"the backup folder holds an unknown file: {path.name}")
                found[OPENED_BACKUP + "/" + path.name] = sha256(path.read_bytes())
        return found

    def members(self):
        """Every file of the set, relative to its folder. The lock belongs to the running game, not to the save."""
        name = self.save.name
        found = [path for path in self.save.parent.iterdir() if path.is_file() and (path.name in (
            name, *(name + suffix for suffix in (PREVIOUS, PREVIOUS_RECEIPT, ".fine-input.receipt", ".fine-input.pending", ".fine-input.prepare")))
            or path.name.startswith(name + ".canonical-write-"))]
        for folder in (self.store, self.sibling(OPENED_BACKUP)):
            if folder.is_dir():
                found += [path for path in folder.iterdir() if path.name != LOCK]
        return sorted(path.relative_to(self.save.parent) for path in found)

    def copy(self, folder):
        """Copies the whole set to a folder that does not exist yet. Copy only while the game is closed."""
        before, members = self.verify(), self.members()
        folder = Path(os.path.abspath(folder))
        if os.path.lexists(folder):
            raise Refused("the folder for the copy already exists")
        folder.mkdir(parents=True)
        for member in members:
            source, target = self.save.parent / member, folder / member
            if redirected(source) or not source.is_file():
                raise Refused(f"{member} is not a plain file")
            target.parent.mkdir(exist_ok=True)
            shutil.copyfile(source, target)
        after = FolderSet(folder / self.save.name, self.limits).verify()
        if after != before or self.members() != members or self.verify() != before:
            raise Refused("the save changed while it was copied: close the game first")
        return {**after, "copied_files": len(members)}

    def listing(self):
        if not os.path.lexists(self.store):
            return []
        if redirected(self.store) or not self.store.is_dir():
            raise Refused("the record store is not a plain directory")
        names = []
        with os.scandir(self.store) as entries:
            for entry in entries:
                if redirected(entry.path) or not entry.is_file(follow_symlinks=False):
                    raise Refused(f"the record store holds something that is not a plain file: {entry.name}")
                names.append(entry.name)
        if len(names) > self.limits["MaximumStoreFiles"]:
            raise Refused("the record store holds too many files")
        return sorted(names)

    def closure(self, references):
        """Name to size of every record reachable from the references, each hashed and its header checked."""
        seen, sizes, queue = {}, {}, list(references)
        while queue:
            kind, version, name = queue.pop(0)
            if kind not in KINDS or version != KIND_VERSION:
                raise Refused(f"unknown record kind {kind} version {version}")
            if name in seen:
                if seen[name] != kind:
                    raise Refused(f"record {name} is referenced as two kinds")
                continue
            path = self.store / name
            limit, maximum_references = KINDS[kind]
            if not path.is_file() or redirected(path):
                raise Refused(f"missing record {name} ({kind})")
            if path.stat().st_size > self.limits[limit]:
                raise Refused(f"record {name} ({kind}) is over its limit")
            data = path.read_bytes()
            if sha256(data) != name:
                raise Refused(f"altered record {name} ({kind})")
            try:
                queue += read_frame(data, kind, maximum_references(self.limits))
            except Refused as error:
                raise Refused(f"record {name} ({kind}): {error}")
            seen[name], sizes[name] = kind, len(data)
            if len(sizes) > self.limits["MaximumStoreFiles"] or sum(sizes.values()) > self.limits["MaximumClosureBytes"]:
                raise Refused("the record set is over its limit")
        return sizes


def main(arguments=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("identity", "verify"):
        commands.add_parser(name).add_argument("save")
    copy = commands.add_parser("copy")
    copy.add_argument("save")
    copy.add_argument("folder")
    options = parser.parse_args(arguments)
    try:
        folder_set = FolderSet(options.save)
        result = folder_set.copy(options.folder) if options.command == "copy" else folder_set.verify()
        if options.command == "identity":
            result = {"identity": result["identity"], **result["parts"]}
    except (Refused, OSError) as error:
        print(json.dumps({"status": "refused", "reason": str(error)}, indent=2))
        return 1
    print(json.dumps(result, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
