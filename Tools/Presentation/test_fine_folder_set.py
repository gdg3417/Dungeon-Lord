"""Tests for the offline folder-set tool. Frames are built here independently of the game; the golden frame is
read from the game's own codec test, so both sides are pinned to the same bytes."""
import base64
import io
import json
from contextlib import redirect_stdout
from pathlib import Path
import re
import struct
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parent))
import fine_folder_set as tool

ROOT = Path(__file__).resolve().parents[2]
GOLDEN_SOURCE = ROOT / "Assets/_Project/Tests/EditMode/FineCodecTests.cs"
WINDOWS = sys.platform == "win32"


def kind_bytes(kind):
    return struct.pack("<i", len(kind)) + kind.encode()


def reference_bytes(kind, data, version=tool.KIND_VERSION):
    return kind_bytes(kind) + struct.pack("<H", version) + bytes.fromhex(tool.sha256(data))


def frame(kind, references=(), payload=b"x", version=tool.KIND_VERSION, codec=1):
    return (b"DLFR" + struct.pack("<H", codec) + kind_bytes(kind) + struct.pack("<Hi", version, len(references)) +
            b"".join(references) + struct.pack("<i", len(payload)) + payload)


def text(value):
    return bytes([len(value)]) + value.encode()


def receipt(document, save_id="a" * 32, sequence=7, tag=tool.TRANSITION_TAG):
    digest = "b" * 64
    result = text(tag) + text(tool.SCHEDULER) + text(tool.EXECUTABLE) + text(save_id) + struct.pack("<q", sequence)
    result += text(digest) + text(digest) + text(tool.sha256(document)) + text(digest) * 4
    result += struct.pack("<qqiqqi", 1, 1, 0, 1, 100, 0)
    return result + (text(digest) * 2 if tag == tool.TRANSITION_TAG else b"")


class Save:
    """A small but complete folder set: a manifest over a template, a primary with one floor page, and a runtime."""

    def __init__(self, folder):
        self.path = Path(folder) / "save.json"
        self.store = Path(folder) / "save.json.fine-records"
        self.store.mkdir()
        (self.store / tool.LOCK).write_bytes(b"")
        self.records = {}
        floor = self.add("fine.record.primary-floor", payload=b"floor")
        runtime_floor = self.add("fine.record.runtime-floor", payload=b"runtime floor")
        page = self.add("fine.record.floor-page", [floor, runtime_floor])
        self.references = [self.add("fine.record.template"), self.add("fine.record.primary", [page]),
                           self.add("fine.record.runtime", [page]), self.add("fine.record.apparatus"),
                           self.add("fine.record.continuity")]
        self.write()

    def add(self, kind, references=(), payload=b"x"):
        data = frame(kind, references, payload)
        name = tool.sha256(data)
        self.records[kind] = name
        (self.store / name).write_bytes(data)
        return reference_bytes(kind, data)

    def document(self, **changes):
        manifest = base64.b64encode(frame(tool.MANIFEST, self.references)).decode()
        owner = {"SpatialRegistration": 24, "SaveId": "a" * 32, "PublicationSequence": 7,
                 "RootPrimary": {"Kind": tool.MANIFEST, "Manifest": manifest}, "Reference": "AA==", "StoreReferences": ""}
        owner.update(changes)
        return json.dumps({"schema": "save_root", "schemaVersion": 24, "primary": {}, tool.OWNER: owner},
                          separators=(",", ":")).encode()

    def write(self, document=None):
        document = self.document() if document is None else document
        self.path.write_bytes(document)
        self.sibling("receipt").write_bytes(receipt(document))

    def sibling(self, name):
        return self.path.with_name(self.path.name + ".fine-input." + name)

    def state(self):
        return {path.relative_to(self.path.parent).as_posix(): path.read_bytes()
                for path in self.path.parent.rglob("*") if path.is_file()}

    def verify(self):
        return tool.FolderSet(self.path).verify()


class FolderSetTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.folder = Path(temporary.name)
        self.save = Save(self.folder)

    def refused(self, fragment):
        before = self.save.state()
        with self.assertRaises(tool.Refused) as caught:
            self.save.verify()
        self.assertIn(fragment, str(caught.exception))
        self.assertEqual(before, self.save.state(), "A refusal changes nothing")

    def test_golden_frame_is_shared_with_the_game(self):
        source = GOLDEN_SOURCE.read_text(encoding="utf-8-sig")
        block = re.search(r"GoldenHex =(.*?);", source, re.S).group(1)
        golden = bytes.fromhex("".join(re.findall(r'"([0-9a-f]+)"', block)))
        self.assertEqual(re.search(r'GoldenSha256 = "([0-9a-f]{64})"', source).group(1), tool.sha256(golden))
        self.assertEqual([("fine.record.history", 1, tool.sha256(b"a"))], tool.read_frame(golden, "fine.test.golden", 8, 1))
        for length in range(len(golden)):
            with self.assertRaises(tool.Refused):
                tool.read_frame(golden[:length], "fine.test.golden", 8, 1)
        with self.assertRaises(tool.Refused):
            tool.read_frame(golden + b"\0", "fine.test.golden", 8, 1)

    def test_format_constants_match_the_game(self):
        scripts = ROOT / "Assets/_Project/Scripts/Gameplay/DungeonSpatial"
        store = (scripts / "FineRecordStore.cs").read_text(encoding="utf-8-sig")
        kinds = set(re.findall(r'const string \w+ = "(fine\.record\.[a-z-]+)"', store))
        self.assertEqual(kinds, set(tool.KINDS))
        self.assertIn(f'"{tool.MANIFEST}"', store)
        bootstrap = (scripts / "FineNativeBootstrap.cs").read_text(encoding="utf-8-sig")
        members = re.search(r"OwnerFields =\s*\{([^}]*)\}", bootstrap).group(1)
        self.assertEqual(tool.OWNER_FIELDS, re.findall(r'"(\w+)"', members))
        receipts = (scripts / "FineAcceptedInputReceipt.cs").read_text(encoding="utf-8-sig")
        registry = (scripts / "CanonicalSaveSchemaVersions.cs").read_text(encoding="utf-8-sig")
        for value, text_ in ((tool.RECEIPT_TAG, receipts), (tool.TRANSITION_TAG, receipts), (tool.SCHEDULER, registry),
                             (tool.EXECUTABLE, registry), (tool.EMPTY_ROOT, bootstrap)):
            self.assertIn(f'"{value}"', text_)

    def test_a_complete_set_verifies_and_writes_nothing(self):
        before = self.save.state()
        report = self.save.verify()
        self.assertEqual("verified", report["status"])
        self.assertEqual(8, len(report["parts"]["records"]))
        self.assertFalse(report["recovery_outstanding"])
        self.assertEqual({}, report["other_files"])
        self.assertEqual(before, self.save.state())

    def test_identity_covers_the_document_receipt_and_records_only(self):
        identity = self.save.verify()["identity"]
        (self.save.store / ("c" * 64)).write_bytes(b"unreachable")
        (self.save.store / ".tmp-7-0").write_bytes(b"partial")
        (self.save.store / "notes.txt").write_bytes(b"unknown")
        report = self.save.verify()
        self.assertEqual(identity, report["identity"])
        self.assertEqual({"temporary": [".tmp-7-0"], "unknown": ["notes.txt"], "unreachable": ["c" * 64]}, report["other_files"])
        self.save.write(self.save.document(Reference="AAE="))
        self.assertNotEqual(identity, self.save.verify()["identity"])

    def test_older_copies_belong_to_the_set_but_not_to_its_identity(self):
        identity = self.save.verify()["identity"]
        source = (ROOT / "Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineRecordStore.cs").read_text(encoding="utf-8-sig")
        for value in (tool.PREVIOUS, tool.PREVIOUS_RECEIPT, tool.OPENED_BACKUP, *tool.BACKUP_NAMES):
            self.assertIn(f'"{value}"', source)
        self.assertEqual({}, self.save.verify()["fallback"])
        name = self.save.path.name
        (self.folder / (name + tool.PREVIOUS)).write_bytes(b"1")
        (self.folder / (name + tool.PREVIOUS_RECEIPT)).write_bytes(b"2")
        backup = self.folder / (name + tool.OPENED_BACKUP)
        backup.mkdir()
        for member in (*tool.BACKUP_NAMES, "a" * 64):
            (backup / member).write_bytes(b"3")
        report = self.save.verify()
        self.assertEqual(identity, report["identity"])
        self.assertEqual(7, len(report["fallback"]))
        (backup / "stranger").write_bytes(b"4")
        self.refused("unknown file")

    def test_copy_takes_the_whole_set_verifies_it_and_never_overwrites(self):
        name = self.save.path.name
        (self.folder / (name + tool.PREVIOUS)).write_bytes(b"1")
        backup = self.folder / (name + tool.OPENED_BACKUP)
        backup.mkdir()
        (backup / "document").write_bytes(b"3")
        (self.folder / "other.json").write_bytes(b"not part of the save")
        before = self.save.state()
        target = self.folder / "evidence" / "copy"
        with redirect_stdout(io.StringIO()) as output:
            self.assertEqual(0, tool.main(["copy", str(self.save.path), str(target)]))
        report = json.loads(output.getvalue())
        copied = {path.relative_to(target).as_posix(): path.read_bytes() for path in target.rglob("*") if path.is_file()}
        self.assertEqual({key: value for key, value in before.items() if key != "other.json" and not key.endswith(tool.LOCK)}, copied)
        self.assertEqual(len(copied), report["copied_files"])
        self.assertEqual(self.save.verify()["identity"], report["identity"])
        self.assertEqual([target / name], tool.native_saves(target))
        with redirect_stdout(io.StringIO()):
            self.assertEqual(1, tool.main(["copy", str(self.save.path), str(target)]), "An existing folder is kept.")
        self.assertEqual(copied, {path.relative_to(target).as_posix(): path.read_bytes() for path in target.rglob("*") if path.is_file()})
        (self.save.store / self.save.records["fine.record.template"]).unlink()
        with redirect_stdout(io.StringIO()):
            self.assertEqual(1, tool.main(["copy", str(self.save.path), str(self.folder / "second")]))
        self.assertFalse((self.folder / "second").exists(), "An incomplete save is not copied.")

    def test_every_missing_or_altered_record_is_refused(self):
        for kind, name in self.save.records.items():
            path = self.save.store / name
            data = path.read_bytes()
            with self.subTest(kind=kind):
                path.unlink()
                self.refused("missing record")
                path.write_bytes(data[:-1])
                self.refused("altered record")
                path.write_bytes(data[:-1] + b"y")
                self.refused("altered record")
                path.write_bytes(data)
        self.save.verify()

    def test_a_document_without_a_receipt_that_pins_it_is_refused(self):
        self.save.path.write_bytes(self.save.document(Reference="AAE="))
        self.refused("no receipt pins this document")
        for wrong in (receipt(self.save.path.read_bytes(), save_id="d" * 32), receipt(self.save.path.read_bytes(), sequence=8)):
            self.save.sibling("receipt").write_bytes(wrong)
            self.refused("no receipt pins this document")
        self.save.sibling("receipt").write_bytes(receipt(self.save.path.read_bytes())[:-1])
        self.refused("receipt: truncated")
        self.save.sibling("receipt").unlink()
        self.refused("no receipt pins this document")

    def test_an_interrupted_publication_verifies_and_is_reported(self):
        self.save.sibling("pending").write_bytes(receipt(b"another document", sequence=8))
        report = self.save.verify()
        self.assertEqual("receipt", report["pinned_by"])
        self.assertTrue(report["recovery_outstanding"])
        self.save.sibling("pending").write_bytes(receipt(self.save.path.read_bytes()))
        self.refused("two receipts")
        self.save.sibling("receipt").write_bytes(receipt(b"the predecessor", sequence=6, tag=tool.RECEIPT_TAG))
        self.assertEqual("pending", self.save.verify()["pinned_by"])
        self.save.sibling("pending").unlink()
        self.save.sibling("prepare").write_bytes(b"part")
        self.save.sibling("receipt").write_bytes(receipt(self.save.path.read_bytes()))
        self.assertTrue(self.save.verify()["recovery_outstanding"])

    def test_unknown_formats_are_refused(self):
        manifest = lambda data: {"Kind": tool.MANIFEST, "Manifest": base64.b64encode(data).decode()}
        cases = {
            "StoreReferences is not empty": {"StoreReferences": "AA=="},
            "unsupported root kind": {"RootPrimary": {"Kind": "fine.root.occupied.v3"}},
            "unknown codec": {"RootPrimary": manifest(frame(tool.MANIFEST, self.save.references, codec=2))},
            "unexpected kind or version": {"RootPrimary": manifest(frame(tool.MANIFEST, self.save.references, version=1))},
            "trailing bytes": {"RootPrimary": manifest(frame(tool.MANIFEST, self.save.references) + b"\0")},
            "unknown record kind": {"RootPrimary": manifest(frame(tool.MANIFEST, [reference_bytes("fine.record.other", b"x")]))},
        }
        for fragment, change in cases.items():
            with self.subTest(fragment):
                self.save.write(self.save.document(**change))
                self.refused(fragment)
        document = json.loads(self.save.document())
        document["schemaVersion"] = 23
        self.save.write(json.dumps(document).encode())
        self.refused("not a native")
        self.save.write(self.save.document().replace(b'"primary":{}', b'"primary":{"a":1,"a":2}'))
        self.refused("duplicate member")

    def test_a_document_without_an_occupied_root_needs_no_records(self):
        for primary in ({"Kind": tool.EMPTY_ROOT, "Primary": {}}, {"dungeonLayout": {}}):
            self.save.write(self.save.document(RootPrimary=primary))
            self.assertEqual([], self.save.verify()["parts"]["records"])

    def test_deletion_tombstone_and_missing_document_are_refused(self):
        tombstone = self.save.path.with_name("save.json.deleting")
        self.save.path.rename(tombstone)
        self.refused("being deleted")
        tombstone.unlink()
        self.refused("the save document is missing")

    def test_store_holding_a_directory_is_refused(self):
        (self.save.store / "folder").mkdir()
        self.refused("not a plain file")

    def test_command_line_reports_refusals(self):
        output = io.StringIO()
        with redirect_stdout(output):
            self.assertEqual(0, tool.main(["identity", str(self.save.path)]))
        self.assertEqual(self.save.verify()["identity"], json.loads(output.getvalue())["identity"])
        self.save.path.unlink()
        output = io.StringIO()
        with redirect_stdout(output):
            self.assertEqual(1, tool.main(["verify", str(self.save.path)]))
        self.assertEqual("refused", json.loads(output.getvalue())["status"])


if __name__ == "__main__":
    unittest.main()
