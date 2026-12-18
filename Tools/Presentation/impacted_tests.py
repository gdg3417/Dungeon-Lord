#!/usr/bin/env python3
"""Select the existing tests that reference a changed behavior, reason code or contract.

This is a read-only selection aid for the impacted stage of the two-tier policy
(Docs/testing/qualification-supervisor.md, "Two-tier regression and soak qualification").
It reads the git diff and the repository sources. It never runs Unity and writes nothing.

What it does, in order:
1. Lists the changed files and extracts the identifiers a change touches: types and members
   declared on changed lines, the member named in a hunk header, stable code strings
   (dotted lowercase ids such as reason codes and schema ids), the stem of every changed
   source file, and the manifest ids of changed soak-dependency paths.
2. Finds every test source that references an identifier, following helpers declared inside
   test sources transitively. A test method is selected when its body, or a helper it calls in
   the same file, references an identifier. The selection works at method level.
3. Resolves methods to full case names through a discovery inventory when one is given.
4. Splits the names into stages that keep the Unity command line under the Windows limit, or
   falls back to fixture-level selection for a name that cannot fit.
5. Reports Soak cases that the change touches without selecting them, plus the soak
   dependency intersection per case.

An empty soak dependency intersection is necessary but not sufficient for reusing a soak
result. Independent review records the applicability decision. A selection from this tool is
an aid. Independent review decides whether it is sufficient.
"""
import argparse
import fnmatch
import json
import os
import re
import subprocess
import sys

import qualification_tiers as tiers

IDENTIFIER = re.compile(r"\b[A-Za-z_][A-Za-z0-9_]{3,}\b")
CODE_STRING = re.compile(r'"([a-z][a-z0-9_-]*(?:\.[a-z0-9_-]+)+)"')
DECLARATION = re.compile(
    r"\b(?:class|struct|enum|interface|record|delegate)\s+([A-Za-z_]\w+)"
    r"|\b([A-Za-z_]\w+)\s*\([^;{]*\)\s*(?:\{|=>|where\b|$)"
    r"|\b(?:const|static|readonly|public|internal|private|protected)\b[^=;(]*?\b([A-Za-z_]\w+)\s*(?:=|;|\{|=>)")
ATTRIBUTE = re.compile(r"\[\s*(?:Test|UnityTest|TestCase|TestCaseSource|Theory)\b")
METHOD = re.compile(r"(?:public|internal|private|protected)?\s*(?:static\s+)?(?:async\s+)?[\w<>\[\],.?]+\s+([A-Za-z_]\w*)\s*\(")
NOISE = {
    "public", "private", "internal", "protected", "static", "readonly", "const", "class", "struct", "void",
    "return", "string", "bool", "true", "false", "null", "this", "base", "new", "var", "using", "namespace",
    "else", "foreach", "while", "switch", "case", "break", "continue", "throw", "catch", "finally", "override",
    "virtual", "abstract", "sealed", "partial", "Assert", "That", "Is", "Does", "Has", "Throws", "IsTrue",
    "IsFalse", "AreEqual", "Test", "TestCase", "Category", "Timeout", "UNITY_EDITOR", "endif", "region",
    "endregion", "System", "UnityEngine", "UnityEditor", "NUnit", "Framework", "Collections", "Generic",
    "Linq", "Text", "Json", "List", "Dictionary", "Count", "Length", "Equals", "ToString", "Name", "Value",
}
TEST_PATH = re.compile(r"(^|/)(Tests?|Editor/[^/]+/Tests|EditMode|PlayMode)(/|\.cs$)|Tests?\.cs$|/Tests?[ /]")
SOURCE_SUFFIXES = (".cs", ".json", ".asmdef", ".asmref")
# Only these locations hold behavior that a Unity test can exercise. Documents, tooling and policy
# files change the repository but do not select Unity tests.
BEHAVIOR_PREFIXES = ("Assets/", "Packages/", "ProjectSettings/")
# A name that appears in more than this many test sources says nothing about which tests a change touches.
GENERIC_SOURCE_LIMIT = 30


def run_git(repository, *arguments):
    result = subprocess.run(["git", "-C", repository, *arguments], capture_output=True, text=True,
                            encoding="utf-8", errors="replace", check=False)
    tiers.require(result.returncode == 0, "git %s failed: %s" % (" ".join(arguments[:2]), result.stderr.strip()[:300]))
    return result.stdout


def parse_diff(text):
    """Yield (path, hunk_context, changed_lines) from `git diff -U0` output.

    A rename yields the new path with its changed lines and the old path with none, so a pure rename
    (which has no ---/+++ lines) still reports both ends.
    """
    path, old, context, lines, out = None, None, "", [], []

    def flush():
        if path:
            out.append((path, context, lines))
        if old and old != path:
            out.append((old, "", []))

    for line in text.splitlines():
        if line.startswith("diff --git "):
            flush()
            path, old, context, lines = None, None, "", []
        elif line.startswith("rename from "):
            old = line[len("rename from "):]
        elif line.startswith("rename to "):
            path = line[len("rename to "):]
        elif line.startswith("+++ b/"):
            path = line[6:]
        elif line.startswith("--- a/") and path is None:
            path = line[6:]
        elif line.startswith("@@"):
            tail = line.split("@@")[-1].strip()
            if tail:
                lines.append(tail)
        elif line[:1] in "+-" and not line.startswith(("+++", "---")):
            lines.append(line[1:])
    flush()
    return out


def declared_names(line):
    names = []
    for match in DECLARATION.finditer(line):
        names += [group for group in match.groups() if group]
    # Locals, parameters and private fields are lower case; the contract a test can name is not.
    return [name for name in names if len(name) > 3 and name not in NOISE and name[0].isupper()]


def identifiers_for_change(diff_entries, manifest, changed_paths):
    """Return {identifier: reason}."""
    found = {}
    for path, _context, lines in diff_entries:
        if not path.startswith(BEHAVIOR_PREFIXES) or path.endswith(".meta"):
            continue
        stem = os.path.splitext(os.path.basename(path))[0]
        if path.endswith(".cs") and not TEST_PATH.search(path):
            found.setdefault(stem.split(".")[0], "changed source file " + path)
        for line in lines:
            for code in CODE_STRING.findall(line):
                found.setdefault(code, "stable code string on a changed line of " + path)
            if path.endswith(".cs"):
                for name in declared_names(line):
                    found.setdefault(name, "declared on a changed line of " + path)
    behavior = {path for path in changed_paths if path.startswith(BEHAVIOR_PREFIXES) and not path.endswith(".meta")}
    for entry in manifest.get("cases", []):
        if set(entry.get("paths", [])) & behavior:
            for identifier in entry.get("identifiers", []):
                found.setdefault(identifier, "manifest identifier of a changed dependency path")
    return found


def glob_regex(pattern):
    parts, index = [], 0
    while index < len(pattern):
        if pattern.startswith("**/", index):
            parts.append("(?:.*/)?")
            index += 3
        elif pattern.startswith("**", index):
            parts.append(".*")
            index += 2
        elif pattern[index] == "*":
            parts.append("[^/]*")
            index += 1
        elif pattern[index] == "?":
            parts.append("[^/]")
            index += 1
        else:
            parts.append(re.escape(pattern[index]))
            index += 1
    return re.compile("^" + "".join(parts) + "$")


def matches_any(path, patterns):
    return any(glob_regex(pattern).match(path) for pattern in patterns)


def soak_intersection(manifest, changed_paths):
    """Per-case dependency intersection. Necessary, not sufficient, for reusing a soak result."""
    common = manifest.get("common", {})
    common_patterns = []
    for assembly in common.get("assemblies", {}).values():
        includes, excludes = assembly.get("include", []), assembly.get("exclude", [])
        common_patterns.append((includes, excludes))
    flat = list(common.get("assembly_definitions", [])) + list(common.get("paths", [])) \
        + list(common.get("configuration_files", []))
    common_hits = sorted({
        path for path in changed_paths
        if matches_any(path, flat) or any(matches_any(path, inc) and not matches_any(path, exc)
                                           for inc, exc in common_patterns)})
    report = []
    for entry in manifest.get("cases", []):
        own = sorted(path for path in changed_paths if matches_any(path, entry.get("paths", [])))
        report.append({"case": entry["case"], "edit_mode_names": entry.get("edit_mode_names", []),
                       "intersection": sorted(set(common_hits) | set(own)), "own_path_hits": own})
    return {"common_hits": common_hits, "cases": report,
            "note": "An empty intersection is necessary, not sufficient. Independent review records applicability."}


def is_test_source(path):
    return path.endswith(".cs") and bool(TEST_PATH.search(path.replace("\\", "/")))


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    return re.sub(r"//[^\n]*", " ", text)


def brace_block(text, start):
    """Return the text of the {...} block that begins at or after start, or ''."""
    index = text.find("{", start)
    if index < 0:
        return ""
    depth = 0
    for position in range(index, len(text)):
        if text[position] == "{":
            depth += 1
        elif text[position] == "}":
            depth -= 1
            if depth == 0:
                return text[index:position + 1]
    return text[index:]


ACCESS = r"(?:public|internal|private|protected)"
MODIFIERS = r"(?:static|async|override|virtual|abstract|sealed|extern|unsafe|partial|readonly|new)"
TYPE = r"[A-Za-z_][\w.]*(?:<[^()\n;{}=]*>)?(?:\[[, ]*\])*\??"
DECLARATION_START = re.compile(
    r"(?m)^[ \t]*((?:\[[^\]\n]*\][ \t]*(?:\r?\n[ \t]*)?)*)"
    r"((?:(?:" + ACCESS + "|" + MODIFIERS + r")[ \t]+)*)"
    r"(?:(" + TYPE + r")[ \t]+)?([A-Za-z_]\w*)[ \t]*\(")
NOT_METHODS = {"if", "for", "while", "switch", "using", "lock", "catch", "foreach", "fixed", "return", "new",
               "await", "throw", "yield", "case", "else", "typeof", "nameof", "sizeof", "default", "checked"}


def skip_literal(text, index):
    """Index just past a string or character literal that starts at text[index]."""
    quote = text[index]
    index += 1
    while index < len(text) and text[index] != quote:
        index += 2 if text[index] == "\\" else 1
    return index + 1


def scan_to(text, start, stops):
    """Index of the first character in `stops` at bracket depth 0, from `start`, or -1."""
    depth = 0
    index = start
    while index < len(text):
        char = text[index]
        if char in "\"'":
            index = skip_literal(text, index)
            continue
        if depth == 0 and char in stops:
            return index
        if char in "([{":
            depth += 1
        elif char in ")]}":
            depth -= 1
            if depth < 0:
                return -1
        index += 1
    return -1


def declaration_body(text, after_paren):
    """The body of a method whose parameter list opens just before after_paren, or None.

    Returns None for a call or a declaration without a body (abstract, interface or extern). An expression
    body is the expression itself, up to its terminating semicolon.
    """
    close = scan_to(text, after_paren, ")")
    if close < 0:
        return None
    rest = re.compile(r"\s*(?:where\b[^{;=]*|:[^{;]*?\([^{;]*\)\s*)?(\{|=>|;)").match(text, close + 1)
    if rest is None:
        return None
    if rest.group(1) == "{":
        return brace_block(text, rest.start(1))
    if rest.group(1) == "=>":
        end = scan_to(text, rest.end(1), ";")
        return text[rest.end(1):end if end >= 0 else len(text)]
    return None


def methods_in(text):
    """Return [(name, is_test, body)] for the methods declared in a source file.

    Handles block and expression bodies, constructors, and helpers without an access modifier (where a
    block or expression body must follow the parameter list, which keeps calls out).
    """
    text = strip_comments(text)
    found = []
    for match in DECLARATION_START.finditer(text):
        attributes, modifiers, return_type, name = match.groups()
        words = modifiers.split()
        if name in NOT_METHODS or (return_type or "") in NOT_METHODS or words == ["new"]:
            continue
        if not words and not return_type:
            continue
        body = declaration_body(text, match.end())
        if body is None:
            continue
        previous = text[max(0, match.start() - 400):match.start()]
        is_test = bool(ATTRIBUTE.search(attributes) or ATTRIBUTE.search(previous.splitlines()[-1] if previous.splitlines() else ""))
        found.append((name, is_test, body))
    return found


def token_pattern(tokens):
    ordered = sorted(tokens, key=len, reverse=True)
    return re.compile(r"(?<![A-Za-z0-9_])(?:" + "|".join(re.escape(token) for token in ordered) + r")(?![A-Za-z0-9_])")


def generic_identifiers(sources, identifiers, limit=GENERIC_SOURCE_LIMIT):
    """Names that appear in more than `limit` test sources: too common to select by."""
    generic = {}
    for name in identifiers:
        pattern = token_pattern([name])
        count = sum(1 for text in sources.values() if pattern.search(text))
        if count > limit:
            generic[name] = count
    return generic


def select_methods(sources, identifiers):
    """Return {path: sorted test method names that reference an identifier, directly or through helpers}."""
    selected = {}
    for path, text in sources.items():
        methods = methods_in(text)
        tokens = set(identifiers)
        marked, changed = set(), True
        while changed:
            changed = False
            pattern = token_pattern(tokens) if tokens else None
            for name, is_test, body in methods:
                if name in marked:
                    continue
                if name in tokens or (pattern is not None and pattern.search(body)):
                    marked.add(name)
                    changed = True
                    if not is_test:
                        tokens.add(name)
        tests = sorted(name for name, is_test, _ in methods if is_test and name in marked)
        if tests:
            selected[path] = tests
    return selected


def helper_closure(sources, identifiers, depth):
    """Add the types and members declared by helper files that reference an identifier."""
    identifiers = dict(identifiers)
    for _ in range(depth):
        added = False
        pattern = token_pattern(identifiers) if identifiers else None
        for path, text in sources.items():
            if methods_in(text) and any(is_test for _, is_test, _ in methods_in(text)):
                continue
            if pattern is not None and pattern.search(text):
                for name in re.findall(r"\b(?:class|struct|enum|interface)\s+([A-Za-z_]\w{3,})", text):
                    if name not in identifiers and name not in NOISE:
                        identifiers[name] = "helper type declared in " + path
                        added = True
        if not added:
            break
    return identifiers


def inventory_cases(inventory, platform="EditMode"):
    """The cases of a discovery inventory: a Cases array, or the supervisor inventory's per-platform lists."""
    inventory = inventory or {}
    return inventory.get("Cases") or inventory.get(platform) or []


def resolve_cases(selection, inventory, platform="EditMode"):
    """Map selected method names to the full case names a discovery inventory records."""
    names, unresolved = set(), []
    methods = {method for tests in selection.values() for method in tests}
    index = {}
    for case in inventory_cases(inventory, platform):
        full = case.get("Name") or case.get("FullName")
        if not full:
            continue
        method = re.sub(r"\(.*$", "", full).rsplit(".", 1)[-1]
        index.setdefault(method, []).append(case)
    for method in sorted(methods):
        cases = index.get(method)
        if not cases:
            unresolved.append(method)
            continue
        names.update(case.get("Name") or case.get("FullName") for case in cases)
    return names, unresolved


def plan_stages(names, platform, base_command, fixtures_by_name):
    """Stage groups under the command line limit, or fixture-level stages for oversized names."""
    try:
        return [{"selection": "names", "cases": group} for group in tiers.split_impacted(names, base_command)]
    except ValueError:
        fixtures = sorted({fixtures_by_name[name] for name in names if name in fixtures_by_name})
        return [{"selection": "fixtures", "fixtures": fixtures,
                 "reason": "a case name alone exceeds the command line limit"}]


def gather_sources(repository, paths_filter=is_test_source):
    sources = {}
    listing = run_git(repository, "ls-files", "-z", "--", "*.cs").split("\0")
    for path in listing:
        if path and paths_filter(path):
            try:
                with open(os.path.join(repository, path), encoding="utf-8-sig", errors="replace") as handle:
                    sources[path] = handle.read()
            except OSError:
                continue
    return sources


def analyze(repository, base, head, inventory=None, manifest=None, platform="EditMode", depth=2,
            base_command=None, include_soak=False):
    diff = run_git(repository, "diff", "-U0", "--no-color", base, head) if head else \
        run_git(repository, "diff", "-U0", "--no-color", base)
    entries = parse_diff(diff)
    changed_paths = sorted({path for path, _, _ in entries})
    manifest = manifest or {}
    identifiers = identifiers_for_change(entries, manifest, changed_paths)
    sources = gather_sources(repository)
    identifiers = helper_closure(sources, identifiers, depth)
    generic = generic_identifiers(sources, identifiers)
    identifiers = {name: reason for name, reason in identifiers.items() if name not in generic}
    selection = select_methods(sources, identifiers)
    names, unresolved = resolve_cases(selection, inventory, platform)
    soak_names = set()
    case_by_name = {}
    for case in inventory_cases(inventory, platform):
        full = case.get("Name") or case.get("FullName")
        case_by_name[full] = case
        if tiers.SOAK in (case.get("Categories") or []):
            soak_names.add(full)
    for entry in manifest.get("cases", []):
        soak_names.update(entry.get("edit_mode_names", []))
        soak_names.update(entry.get("play_mode_names_excluded", []))
    selected = sorted(name for name in names if include_soak or name not in soak_names)
    touched_soak = sorted(name for name in names if name in soak_names)
    command = base_command or ["Unity.exe", "-batchmode", "-projectPath", repository, "-runTests",
                               "-testPlatform", platform, "-testResults", "results.xml", "-logFile", "run.log"]
    fixtures = {name: re.sub(r"\(.*$", "", name).rsplit(".", 1)[0] for name in selected}
    return {
        "schema": 1,
        "base": base, "head": head or "working tree",
        "changed_paths": changed_paths,
        "identifiers": {key: identifiers[key] for key in sorted(identifiers)},
        "generic_identifiers_not_used": {key: generic[key] for key in sorted(generic)},
        "test_sources": {path: selection[path] for path in sorted(selection)},
        "unresolved_methods": unresolved,
        "selected_cases": selected,
        "soak_cases_touched_not_selected": touched_soak,
        "stages": plan_stages(selected, platform, command, fixtures) if selected else [],
        "soak": soak_intersection(manifest, changed_paths) if manifest else None,
        "note": "A selection aid. Independent review decides sufficiency and soak applicability.",
    }


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--repository", default=".")
    parser.add_argument("--base", required=True, help="Base ref or commit to diff against")
    parser.add_argument("--head", default=None, help="Head ref; default is the working tree")
    parser.add_argument("--inventory", help="Discovery inventory JSON with a Cases array")
    parser.add_argument("--manifest", default=None, help="soak-dependencies.json (default: the repository copy)")
    parser.add_argument("--platform", default="EditMode", choices=tiers.PLATFORMS)
    parser.add_argument("--depth", type=int, default=2, help="Helper-file closure depth")
    parser.add_argument("--include-soak", action="store_true", help="Select soak cases too (normally reported only)")
    parser.add_argument("--output", help="Write the JSON report here instead of stdout")
    args = parser.parse_args(argv)
    repository = os.path.abspath(args.repository)
    manifest_path = args.manifest or os.path.join(repository, "Docs", "testing", "soak-dependencies.json")
    manifest = {}
    if os.path.exists(manifest_path):
        with open(manifest_path, encoding="utf-8") as handle:
            manifest = json.load(handle)
    inventory = None
    if args.inventory:
        with open(args.inventory, encoding="utf-8-sig") as handle:
            inventory = json.load(handle)
    report = analyze(repository, args.base, args.head, inventory, manifest, args.platform, args.depth,
                     include_soak=args.include_soak)
    text = json.dumps(report, indent=2, sort_keys=True)
    if args.output:
        with open(args.output, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    else:
        print(text)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except ValueError as error:
        print("impacted_tests: %s" % error, file=sys.stderr)
        sys.exit(2)
