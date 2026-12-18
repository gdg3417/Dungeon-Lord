"""Static guard (Python, no Unity) for the Soak tier. See Docs/testing/qualification-supervisor.md.

Fails closed when:
  (a) a test method has Timeout(>= 900000 ms) and neither Category(TestTiers.Soak) nor a reviewed entry in
      the manifest's reviewed_regular_long_timeouts (a timeout is an upper bound, not a measured duration);
  (b) a Soak method is absent from Docs/testing/soak-dependencies.json;
  (c) a soak-dependencies.json entry names no Soak method;
  (d) a Soak method does not begin with TestTiers.RequireEditModeRunner();
  (f) every long test name quoted in backticks in Docs/testing/soak-requirements-map.md is a test method;
  (e) an entry is malformed, omits a short-form counterpart or a written reason, declares a path or
      contract identifier that no repository file holds, or omits the always-dependent set.
With --inventory the Soak cases recorded by discovery must equal the manifest's declared runtime names.

Usage: python Tools/Presentation/check_soak_manifest.py [--repository <root>] [--inventory <inventory.json>]
"""
import argparse
import fnmatch
import json
from pathlib import Path
import re
import sys

LONG_TIMEOUT_MS = 900000
MANIFEST = "Docs/testing/soak-dependencies.json"
REQUIREMENTS_MAP = "Docs/testing/soak-requirements-map.md"
MAP_TEST_NAME = re.compile(r"`([A-Z][A-Za-z0-9]{29,})`")
TEST_ROOTS = ("Assets/_Project/Tests", "Assets/_Project/Editor")
ATTRIBUTE = re.compile(r"^\s*\[(?P<body>[^\]]*(?:\][^\]\[]*\[[^\]]*)*)\]\s*$")
TEST_ATTRIBUTE = re.compile(r"\b(Test|TestCase|UnityTest|TestCaseSource)\b")
METHOD = re.compile(r"^\s*(?:public|internal|protected|private)?\s*(?:static\s+)?(?:async\s+)?[\w<>\[\],.?\s]+?\s+(?P<name>\w+)\s*\(")
NAMESPACE = re.compile(r"^\s*namespace\s+([\w.]+)")
TYPE = re.compile(r"^\s*(?:public|internal)?\s*(?:static\s+|sealed\s+|abstract\s+)*(?:partial\s+)?class\s+(\w+)")
REQUIRED_ENTRY_FIELDS = ("case", "file", "edit_mode_names", "requirements", "identifiers", "paths")
REQUIRED_COMMON = ("assemblies", "paths", "execution_configuration")
RUN = "TestTiers.RequireEditModeRunner();"


class Problem(Exception):
    pass


def strip(line):
    return re.sub(r'//.*$', '', line)


LEADING_ATTRIBUTES = re.compile(r"^\s*(?:\[(?:[^\]\"]|\"[^\"]*\")*\]\s*)+")


def test_methods(path):
    """Test methods in one file: declaring name, attributes text, Timeout and whether Soak, first statement."""
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    namespace, klass, found, pending, top = "", "", [], [], None
    for index, raw in enumerate(lines):
        line = strip(raw)
        match = NAMESPACE.match(line)
        if match: namespace = match.group(1)
        match = TYPE.match(line)
        if match:
            # Only the outermost type of the file declares a test's fixture; nested helper types do not.
            indent = len(raw) - len(raw.lstrip())
            top = indent if top is None else min(top, indent)
            if indent == top: klass = match.group(1)
        leading = LEADING_ATTRIBUTES.match(line)
        rest = line[leading.end():] if leading else line
        if leading:
            pending.append(leading.group(0).strip())
        if leading and not rest.strip():
            continue
        if pending:
            method = METHOD.match(rest)
            attributes = " ".join(pending)
            if method and TEST_ATTRIBUTE.search(attributes) and method.group("name") not in ("if", "for", "while", "switch"):
                found.append(dict(name=method.group("name"), klass=klass, namespace=namespace, attributes=attributes,
                                  line=index + 1, body=first_statement(lines, index)))
            pending = []
    return found


def first_statement(lines, start):
    """First statement of the method body that begins on or after the declaration line."""
    text = ""
    for line in lines[start:start + 12]:
        text += strip(line) + "\n"
        brace = text.find("{")
        if brace >= 0:
            rest = text[brace + 1:]
            statement = rest.strip().split(";")[0].strip()
            if statement or ";" in rest:
                return statement + ";"
    return ""


def timeout_ms(attributes):
    match = re.search(r"Timeout\((\d+)\)", attributes)
    return int(match.group(1)) if match else 0


def is_soak(attributes):
    return "Category(TestTiers.Soak)" in attributes


def claims_soak_by_string(attributes):
    return re.search(r'Category\("Soak"\)', attributes) is not None


def repository_files(root):
    # "Docs" and "docs" are distinct directories on Linux and the same one on Windows: list each file once.
    seen, files = set(), []
    for base in ("Assets", "Packages", "ProjectSettings", "Docs", "docs", "Tools"):
        if not (root / base).is_dir():
            continue
        for path in (root / base).rglob("*"):
            relative = path.relative_to(root).as_posix()
            if path.is_file() and relative.lower() not in seen:
                seen.add(relative.lower())
                files.append(relative)
    return files


def glob_has_match(pattern, files):
    expression = re.compile(fnmatch.translate(pattern).replace(".*", ".*"))
    prefix = pattern.split("*")[0]
    return any(name.startswith(prefix) and (fnmatch.fnmatch(name, pattern) or expression.match(name)) for name in files) \
        or any(name == pattern for name in files)


def identifier_present(identifier, root, files):
    for name in files:
        if name.endswith((".cs", ".json", ".csv", ".md")) and not name.lower().startswith("docs/testing/soak-dependencies"):
            try:
                if identifier in (root / name).read_text(encoding="utf-8-sig", errors="ignore"):
                    return True
            except OSError:
                continue
    return False


def check(root, inventory=None):
    root = Path(root)
    errors = []
    manifest_path = root / MANIFEST
    if not manifest_path.is_file():
        return [MANIFEST + " is missing"]
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    if manifest.get("schema") != 1:
        errors.append("Unsupported soak manifest schema")
    common = manifest.get("common", {})
    for field in REQUIRED_COMMON:
        if not common.get(field):
            errors.append("Always-dependent set lacks " + field)
    entries = manifest.get("cases", [])
    by_case = {}
    for entry in entries:
        missing = [f for f in REQUIRED_ENTRY_FIELDS if f not in entry]
        if missing:
            errors.append("Entry %s lacks %s" % (entry.get("case", "?"), ", ".join(missing)))
            continue
        if entry["case"] in by_case:
            errors.append("Duplicate entry " + entry["case"])
        by_case[entry["case"]] = entry
        if not entry.get("short_form_counterpart") and not entry.get("no_counterpart_reason"):
            errors.append("Entry %s needs a short-form regular counterpart or a written reason" % entry["case"])
    reviewed = {}
    for entry in manifest.get("reviewed_regular_long_timeouts", []):
        if not entry.get("case") or not entry.get("reason") or entry["case"] in reviewed:
            errors.append("Malformed or duplicate reviewed_regular_long_timeouts entry: %s" % entry.get("case"))
            continue
        reviewed[entry["case"]] = entry
    tests = []
    for base in TEST_ROOTS:
        for path in sorted((root / base).rglob("*.cs")) if (root / base).is_dir() else []:
            for method in test_methods(path):
                method["file"] = path.relative_to(root).as_posix()
                method["case"] = "%s.%s.%s" % (method["namespace"], method["klass"], method["name"])
                tests.append(method)
    soak_cases = set()
    for method in tests:
        soak = is_soak(method["attributes"])
        if claims_soak_by_string(method["attributes"]) and not soak:
            errors.append("%s uses Category(\"Soak\") instead of Category(TestTiers.Soak)" % method["case"])
        if timeout_ms(method["attributes"]) >= LONG_TIMEOUT_MS and not soak and method["case"] not in reviewed:
            errors.append("(a) %s has Timeout(%d) >= %d and neither Category(TestTiers.Soak) nor a reviewed "
                          "regular long-timeout entry" % (method["case"], timeout_ms(method["attributes"]), LONG_TIMEOUT_MS))
        if soak:
            soak_cases.add(method["case"])
            if method["case"] not in by_case:
                errors.append("(b) Soak method %s is absent from %s" % (method["case"], MANIFEST))
            if method["body"] != RUN:
                errors.append("(d) Soak method %s does not begin with %s" % (method["case"], RUN))
    for case, entry in by_case.items():
        if case not in soak_cases:
            errors.append("(c) %s names no Category(TestTiers.Soak) method" % case)
    long_cases = {m["case"] for m in tests if timeout_ms(m["attributes"]) >= LONG_TIMEOUT_MS and not is_soak(m["attributes"])}
    for case in sorted(set(reviewed) - long_cases):
        errors.append("(c) reviewed regular long-timeout entry %s names no such long-timeout regular method" % case)
    files = repository_files(root)
    for owner, paths in [("common", common.get("paths", []))] + \
            [(case, entry.get("paths", [])) for case, entry in by_case.items()] + \
            [("common", [p for a in common.get("assemblies", {}).values() for p in a.get("include", [])])]:
        for pattern in paths:
            if not glob_has_match(pattern, files):
                errors.append("(e) %s declares a path that matches no file: %s" % (owner, pattern))
    for case, entry in by_case.items():
        if not (root / entry["file"]).is_file():
            errors.append("(e) %s names a missing file %s" % (case, entry["file"]))
        for identifier in entry["identifiers"]:
            if not identifier_present(identifier, root, files):
                errors.append("(e) %s declares an identifier no file holds: %s" % (case, identifier))
    map_path = root / REQUIREMENTS_MAP
    if map_path.is_file():
        known = {method["name"] for method in tests}
        for name in sorted(set(MAP_TEST_NAME.findall(map_path.read_text(encoding="utf-8-sig")))):
            if name not in known:
                errors.append("(f) %s names a test that no test source declares: %s" % (REQUIREMENTS_MAP, name))
    if inventory is not None:
        discovered = {row["Name"] for row in inventory["EditMode"] if "Soak" in row.get("Categories", [])}
        declared = {name for entry in by_case.values() for name in entry["edit_mode_names"]}
        for name in sorted(discovered - declared):
            errors.append("Discovery lists soak case %s that the manifest does not declare" % name)
        for name in sorted(declared - discovered):
            errors.append("Manifest declares soak case %s that discovery does not list" % name)
    return errors


def main(argv=None):
    cli = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    cli.add_argument("--repository", type=Path, default=Path.cwd())
    cli.add_argument("--inventory", type=Path)
    args = cli.parse_args(argv)
    inventory = json.loads(args.inventory.read_text(encoding="utf-8")) if args.inventory else None
    errors = check(args.repository, inventory)
    for error in errors:
        print("SOAK MANIFEST: " + error, file=sys.stderr)
    print(json.dumps(dict(schema=1, status="FAILED" if errors else "PASSED", problems=len(errors)), sort_keys=True))
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
