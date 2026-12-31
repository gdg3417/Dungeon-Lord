"""Read-only candidate coverage for completed Windows Unity Editor campaigns."""

import argparse
from collections import Counter, defaultdict
from datetime import datetime
import hashlib
import json
import math
from pathlib import Path, PurePosixPath, PureWindowsPath
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

from qualification_inputs import INPUT_ROOTS, no_redirect
from qualification_supervisor import inside, signature, sorted_file_names

TIER_FILE = {"qualification_tiers.py"}
STORAGE_FILES = {"storage_budget.py", "storage_windows.py"}
# What a campaign pins today.
SUPERVISOR_FILES = {
    "qualification_supervisor.py", "qualification_inputs.py", "qualification_windows.py",
} | TIER_FILE | STORAGE_FILES
# Campaigns created before the planned stop was removed (E6, 2026-12-31) also pin its file. They exist in four
# complete forms: the original four files, joined later by the tier helper and by the two storage helpers (#287).
HISTORICAL_FILES = (SUPERVISOR_FILES - TIER_FILE - STORAGE_FILES) | {"qualification_planned_stop.py"}
SUPERVISOR_CHAINS = (SUPERVISOR_FILES, HISTORICAL_FILES, HISTORICAL_FILES | TIER_FILE,
                     HISTORICAL_FILES | STORAGE_FILES, HISTORICAL_FILES | TIER_FILE | STORAGE_FILES)
TIER_SELECTIONS = {"regular": "!Soak", "soak": "Soak"}
EMPTY_TEST_COUNTS = dict.fromkeys(("discovered", "passed", "failed", "skipped"))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def text(value):
    require(isinstance(value, str) and bool(value.strip()), "Expected nonempty text")
    return value


def timestamp(value):
    time = datetime.fromisoformat(text(value).replace("Z", "+00:00"))
    require(time.utcoffset() is not None, "Completion timestamp must include a timezone")
    return time


def windows_path(value):
    path = PureWindowsPath(text(value))
    require(path.is_absolute() and not path.drive.startswith("\\")
            and all(part != ".." and not part.endswith((".", " ")) and ":" not in part
                    and not PureWindowsPath(part).is_reserved() for part in path.parts[1:]),
            "Expected a local absolute Windows identity")
    return path


def unique(values):
    items = list(values)
    require(len(set(items)) == len(items), "Duplicate selection or identity")
    return set(items)


def decode(data):
    def object_pairs(pairs):
        unique(key for key, _ in pairs)
        return dict(pairs)

    return json.loads(data, object_pairs_hook=object_pairs)


class Evidence:
    def __init__(self, root):
        self.root = Path(root).absolute()
        no_redirect(self.root)
        require(self.root.is_dir(), "Evidence root must be a directory")
        self.hashes = {}

    def file(self, path):
        parts = path.split("/")
        require(not any(part in ("", ".", "..") or part.endswith((".", " "))
                        or PureWindowsPath(part).is_reserved() for part in parts)
                and not re.search(r'[\\:\x00-\x1f]', path), "Unsafe evidence path: " + path)
        file = inside(self.root, path)
        require(file.is_file(), "Missing evidence: " + path)
        return file

    def read(self, path, sha256):
        file = self.file(path)
        data = file.read_bytes()
        actual = hashlib.sha256(data).hexdigest()
        require(actual == sha256, "Evidence hash mismatch: " + path)
        self.hashes[path] = actual
        return data

    def json(self, ref):
        return decode(self.read(ref["path"], ref["sha256"]))


def inventory_hash(files):
    require(isinstance(files, dict) and {p.split("/")[0] for p in files} == set(INPUT_ROOTS),
            "Expected exact four-root input inventory")
    for path, digest in files.items():
        require(PurePosixPath(path).as_posix() == path and ".." not in path.split("/")
                and "/" in path and not re.search(r"[:\\]", path)
                and re.fullmatch(r"[0-9a-f]{64}", digest), "Invalid input inventory entry: " + path)
    return signature(files)


def stage_json(evidence, directory, record, file):
    return decode(evidence.read(f"{directory}/{file}", record["evidence"][file]))


def verify_stage_artifacts(evidence, directory, record, plan):
    expected = {"stdout.log", "started.json", "child.json", "exit.json", *plan["artifacts"]}
    if "xml" in plan:
        expected.add(plan["xml"])
    require(expected == record["evidence"].keys(), "Missing or unexpected stage evidence entries")
    for name, digest in record["evidence"].items():
        path = f"{directory}/{name}"
        if isinstance(digest, dict):
            require(digest and sorted_file_names(inside(evidence.root, path)) == sorted(digest),
                    "Stage artifact file set changed: " + path)
            for child, child_digest in digest.items():
                evidence.read(f"{path}/{child}", child_digest)
        else:
            evidence.read(path, digest)


def completed_stage(evidence, campaign_dir, campaign, plan, status):
    stage_id = plan["id"]
    record = campaign["stages"][stage_id]
    directory = f"{campaign_dir}/{stage_id}"
    # The sealed campaign contains the entire atomic result. Separately verify its retained copy.
    result_path = evidence.file(directory + "/result.json")
    raw = result_path.read_bytes()
    require(decode(raw) == record, "Stage and campaign records disagree: " + directory)
    evidence.read(directory + "/result.json", hashlib.sha256(raw).hexdigest())
    verdict = record["status"]
    code = record["exit_code"]
    require(verdict == status and record.get("completion") is None
            and type(record["host_exit_code"]) is int and record["host_exit_code"] == 0 and type(code) is int
            and ((verdict == "PASSED" and code == 0 and record["failure"] is None)
                 or (verdict == "FAILED"
                     and (code == 2 and record["failure"] == "CHILD_NONZERO"
                          or code == 0 and record["failure"] == "INVALID_EVIDENCE"
                          and record.get("detail") in ("Failed tests", "Incomplete NUnit test-run")))),
            "Stage has no supported normal completion: " + directory)
    start, child, exit_ = (stage_json(evidence, directory, record, f"{name}.json")
                           for name in ("started", "child", "exit"))
    require(start["status"] == "RUNNING" and start["exit_code"] is None
            and start.get("tests", EMPTY_TEST_COUNTS) == EMPTY_TEST_COUNTS,
            "Invalid retained stage start")
    for field in ("campaign", "stage", "source_sha", "input_identity", "command", "process", "job"):
        require(start[field] == record[field], "Stage start identity mismatch: " + field)
    require(record["campaign"] == campaign["id"] and record["source_sha"] == campaign["source_sha"]
            and record["stage"] == stage_id, "Wrong campaign, stage or source identity")
    for owner in (record["process"], record["child_process"]):
        require(type(owner["pid"]) is int and owner["pid"] > 0
                and type(owner["created"]) is int and owner["created"] > 0
                and text(owner["executable"]), "Missing process identity")
    require(record["process"] != record["child_process"] and text(record["job"])
            and child["command"] == exit_["command"] == record["command"]
            and child["process"] == exit_["process"] == record["child_process"]
            and type(exit_["exit_code"]) is int and exit_["exit_code"] == code
            and child["started_utc"] == exit_["started_utc"] == record["child_started_utc"]
            and exit_["finished_utc"] == record["child_finished_utc"]
            and timestamp(start["started_utc"]) == timestamp(record["started_utc"])
            <= timestamp(child["started_utc"]) <= timestamp(exit_["finished_utc"])
            <= timestamp(record["finished_utc"]) <= timestamp(campaign["finished_utc"]),
            "Missing or mismatched process completion")
    command = list(plan["command"])
    for key, value in dict(project=campaign["project"], campaign=campaign["campaign"],
                           stage=str(evidence.root / directory), id=campaign["id"]).items():
        command = [arg.replace("{" + key + "}", value) for arg in command]
    require(command == record["command"], "Recorded command differs from the pinned stage plan")
    require(windows_path(child["process"]["executable"]) == windows_path(command[0]),
            "Recorded child executable differs from the pinned stage plan")
    verify_stage_artifacts(evidence, directory, record, plan)
    if "xml" not in plan:
        require(record.get("tests", EMPTY_TEST_COUNTS) == EMPTY_TEST_COUNTS,
                "Unexpected test counts in a non-test stage")
    return record


def selected_plans(campaign):
    plan = campaign["plan"]
    stages = plan["stages"]
    by_id = {row["id"]: row for row in stages}
    selection = unique(plan["selections"][campaign["selection"]])
    require(len(by_id) == len(stages) and selection <= by_id.keys()
            and campaign["selected"] == [row["id"] for row in stages if row["id"] in selection]
            and plan["source_sha"] == campaign["source_sha"] and plan["approved_substitutions"],
            "Campaign selection or plan identity mismatch")
    selected = [by_id[key] for key in campaign["selected"]]
    seen = set()
    commands = set()
    for stage in selected:
        key, role = stage["id"], stage["role"]
        depends = unique(stage["depends"])
        command = stage["command"]
        timeout = stage["timeout_seconds"]
        require(re.fullmatch(r"[a-zA-Z0-9_-]+", key) and depends <= seen,
                "Selected dependencies must precede the stage")
        require(role in ("preflight", "report", "test", "final") and "planned_stop" not in stage
                and (("xml" in stage) == (role == "test"))
                and (role != "test" or type(stage["expected_tests"]) is int and stage["expected_tests"] > 0)
                and (role != "report" or stage["artifacts"]),
                "Unsupported selected stage arrangement: " + key)
        require(role not in ("report", "test") or any(by_id[d]["role"] == "preflight" for d in depends),
                "Missing direct preflight dependency: " + key)
        require(isinstance(command, list) and command and all(isinstance(arg, str) for arg in command)
                and tuple(command) not in commands and type(timeout) in (int, float)
                and math.isfinite(timeout) and 0 < timeout < 4294967, "Invalid selected stage command or timeout")
        seen.add(key)
        commands.add(tuple(command))
    require(selected and selected[-1]["role"] == "final"
            and set(selected[-1]["depends"]) == selection - {selected[-1]["id"]},
            "Final preservation must depend on every preceding selected stage")
    return selected


def pinned_tools(campaign, selected):
    tools, supervisor = campaign["plan"]["tools"], campaign["supervisor_tools"]
    chain = [windows_path(path) for path in supervisor]
    require({path.name.lower() for path in chain} in SUPERVISOR_CHAINS and len(chain) in map(len, SUPERVISOR_CHAINS)
            and len({path.parent for path in chain}) == 1
            and all(re.fullmatch(r"[0-9a-f]{64}", digest) for digest in supervisor.values()),
            "Missing or invalid supervisor toolchain identity")
    recorded = campaign["tools"]
    expected = {*tools, *(stage["command"][0] for stage in selected)}
    paths = [windows_path(path) for path in recorded]
    # A plan may also pin a supervisor module, but only with the digest the supervisor itself recorded.
    supervisor_digest = {windows_path(path): digest for path, digest in supervisor.items()}
    require(tools and recorded.keys() == expected and len(paths) == len(set(paths))
            and all(supervisor_digest.get(path, digest) == digest for path, digest in zip(paths, recorded.values()))
            and all(re.fullmatch(r"[0-9a-f]{64}", digest) for digest in recorded.values())
            and all(pin["sha256"] == recorded[path] and text(pin["version"]) for path, pin in tools.items()),
            "Invalid pinned tool identity")
    return {**recorded, **tools, **supervisor}


def review_record(review):
    for field in ("reviewer", "reference", "rationale"):
        text(review[field])
    return review


def stage_bundle(evidence, entry, mode, discovery=False):
    campaign = evidence.json(entry["campaign"])
    directory = str(PurePosixPath(entry["campaign"]["path"]).parent)
    stage = entry["stage"]
    verdict = campaign["status"]
    project = windows_path(campaign["project"])
    campaign_path = windows_path(campaign["campaign"])
    key = campaign["id"]
    require(campaign["schema"] == 1 and campaign["plan"]["purpose"] == "qualification"
            and verdict in ("PASSED", "FAILED") and (not discovery or verdict == "PASSED")
            and re.fullmatch(r"[0-9a-f]{32}", key)
            and PurePosixPath(entry["campaign"]["path"]).name == "campaign.json"
            and campaign_path == project / "TestResults/qualification-supervisor" / key
            and campaign_path == PureWindowsPath(evidence.root / directory), "Unsupported or incomplete campaign")
    selected = selected_plans(campaign)
    tools = pinned_tools(campaign, selected)
    plans = {row["id"]: row for row in selected}
    plan = plans[stage]
    require(plan["role"] == ("report" if discovery else "test"),
            "Unsupported qualification stage")
    preflight, final = selected[0]["id"], selected[-1]["id"]
    require(plans[preflight]["role"] == "preflight"
            and all(row["role"] == "test" or row["id"] == stage for row in selected[1:-1]),
            "Unsupported additional selected stage arrangement")
    finished = selected if verdict == "PASSED" else selected[:campaign["selected"].index(stage) + 1]
    require(campaign["stages"].keys() == {row["id"] for row in finished},
            "Incomplete or inconsistent stage sequence")
    records = {}
    previous_finish = timestamp(campaign["created_utc"])
    for row in finished:
        name = row["id"]
        record = completed_stage(evidence, directory, campaign, row, verdict if name == stage else "PASSED")
        require(previous_finish <= timestamp(record["started_utc"]), "Selected stages completed out of order")
        previous_finish = timestamp(record["finished_utc"])
        records[name] = record
    result = records[stage]
    prepared = stage_json(evidence, f"{directory}/{preflight}", records[preflight], "input-inventory.json")
    prepared_hash = inventory_hash(prepared)
    original = evidence.json(entry["original_inputs"])
    original_hash = inventory_hash(original)
    require(prepared == campaign["inputs"]
            and all(record["input_identity"] == prepared_hash for record in records.values())
            and all(row.get("input_identity", prepared_hash) == prepared_hash
                    and (row["id"] == final or row.get("after_input_identity", prepared_hash) == prepared_hash)
                    for row in selected)
            and plans[final]["after_input_identity"] == original_hash, "Input identity mismatch")

    isolation = campaign["plan"]["isolation"]
    for field in ("project", "product", "save"):
        text(isolation[field])
    isolated_project = windows_path(isolation["project"])
    isolated_save = windows_path(isolation["save"])
    require(isolated_project == windows_path(campaign["project"])
            and isolated_save.name == isolation["product"]
            and not isolated_save.is_relative_to(isolated_project), "Missing product/save isolation")
    restore = evidence.json(entry["preservation"])
    require(restore["source"] == campaign["source_sha"] and restore["protected_preserved"] is True,
            "Failed preservation or source mismatch")
    if verdict == "PASSED":
        terminal = records[final]
        ref = entry["preservation"]
        require(ref["path"] == f"{directory}/{final}/preservation.json"
                and ref["sha256"] == terminal["evidence"]["preservation.json"]
                and restore["original_input_sha256"] == original_hash
                and restore["prepared_input_sha256"] == prepared_hash
                and restore["product"] == isolation["product"]
                and set(restore["restored"]) == differences(original, prepared),
                "Final preservation identity mismatch")
    else:
        require(restore["status"] == "RESTORED" and restore["verdict_preserved"] == verdict
                and restore["lease"] == "verified" and restore["owned_processes"] == "quiescent"
                and PureWindowsPath(restore["campaign"]) == PureWindowsPath(campaign["campaign"])
                and restore["after"] == original_hash and restore["before"] == prepared_hash,
                "Missing exact failed-campaign restoration")
        changes = {PureWindowsPath(row["path"]).relative_to(PureWindowsPath(campaign["project"])).as_posix():
                   (row["original"], row["prepared"]) for row in restore["inputs"]}
        require(len(changes) == len(restore["inputs"]) and changes ==
                {key: (original.get(key), prepared.get(key)) for key in differences(original, prepared)},
                "Restoration does not account for all prepared inputs")

    for name in sorted(records.keys() - {preflight, final, stage}):
        extra_dir, extra_plan, extra = f"{directory}/{name}", plans[name], records[name]
        require(stage_json(evidence, extra_dir, extra, "input-differences.json") == {},
                "Unsupported input changes in an additional selected stage")
        xml = extra_plan["xml"]
        extra_path = f"{extra_dir}/{xml}"
        unity_invocation(evidence, extra_dir, campaign, extra, mode, extra_path)
        verify_nunit(evidence.read(extra_path, extra["evidence"][xml]), extra_plan, extra)

    stage_dir = f"{directory}/{stage}"
    input_changes = stage_json(evidence, stage_dir, result, "input-differences.json")
    for name, row in input_changes.items():
        require(name in prepared and row["prepared"] == prepared[name]
                and re.fullmatch(r"[0-9a-f]{64}", row["generated"])
                and row["generated"] != row["prepared"], "Invalid generated-input difference")
    artifact = entry["report"]
    require(artifact["path"] == f"{stage_dir}/{PurePosixPath(artifact['path']).name}"
            and artifact["sha256"] == result["evidence"][PurePosixPath(artifact["path"]).name],
            "Report is not bound to the recorded stage")
    invocation = unity_invocation(evidence, stage_dir, campaign, result, mode, artifact["path"], discovery)
    require(discovery or plan["xml"] == PurePosixPath(artifact["path"]).name, "Wrong NUnit report")
    return dict(campaign=campaign, result=result, plan=plan, original=original, prepared=prepared,
                tools=tools, invocation=invocation, isolation=isolation, input_changes=input_changes,
                original_hash=original_hash, prepared_hash=prepared_hash,
                report=evidence.read(artifact["path"], artifact["sha256"]))


def unity_invocation(evidence, stage_dir, campaign, result, mode, artifact_path, discovery=False):
    invocation = stage_json(evidence, stage_dir, result, "invocation.json")
    require(isinstance(invocation, list) and invocation
            and all(isinstance(arg, str) for arg in invocation)
            and invocation[0] in campaign["plan"]["tools"]
            and PureWindowsPath(invocation[0]).name.lower() == "unity.exe"
            and result["command"][0] in campaign["tools"], "Unpinned Unity or adapter invocation")
    def option(name):
        require(invocation.count(name) == 1, "Missing or repeated invocation option: " + name)
        return invocation[invocation.index(name) + 1]

    require(invocation.count("-batchmode") == 1 and "-quit" not in invocation
            and PureWindowsPath(option("-projectPath")) == PureWindowsPath(campaign["project"]),
            "Wrong Unity execution configuration")
    log_name = PureWindowsPath(option("-logFile")).name
    require(PureWindowsPath(option("-logFile")) == PureWindowsPath(evidence.root / stage_dir / log_name),
            "Wrong Unity log location")
    require(log_name in result["evidence"], "Missing retained Unity log")
    report_path = PureWindowsPath(evidence.root / artifact_path)
    if discovery:
        require(option("-executeMethod") == "DungeonBuilder.M0.EditorTools.H1F4QualificationInventory.Capture"
                and PureWindowsPath(option("-h1F4Inventory")) == report_path and "-runTests" not in invocation,
                "Wrong discovery invocation")
    else:
        require(invocation.count("-runTests") == 1 and option("-testPlatform") == mode
                and PureWindowsPath(option("-testResults")) == report_path,
                "Wrong NUnit invocation, mode or report")
    return invocation


def differences(left, right):
    return {key for key in left.keys() | right.keys() if left.get(key) != right.get(key)}


def check_differences(actual, review, field):
    decisions = review[field]
    require(set(decisions) == actual, "Unreviewed or stale " + field)
    for decision in decisions.values():
        text(decision)


def verify_commit(repository, sha, verified):
    require(re.fullmatch(r"[0-9a-f]{40}", sha), "Expected exact source or runtime SHA")
    if sha not in verified:
        kind = subprocess.run(["git", "--no-replace-objects", "cat-file", "-t", sha],
                              cwd=repository, capture_output=True, text=True, check=False)
        require(kind.returncode == 0 and kind.stdout.strip() == "commit",
                "Git identity is not a commit in the supplied repository: " + sha)
        verified.add(sha)


def source_differences(repository, old, new, verified):
    verify_commit(repository, old, verified)
    verify_commit(repository, new, verified)
    if old == new:
        return set()
    data = subprocess.check_output(
        ["git", "--no-replace-objects", "diff", "--name-only", "--no-renames", "--no-ext-diff", "-z", old, new, "--"],
        cwd=repository)
    return set(filter(None, data.decode("utf-8").split("\0")))


def verify_nunit(data, plan, record):
    expected = plan["expected_tests"]
    failed = record["status"] == "FAILED"
    root = ET.fromstring(data)
    start, end = (timestamp(root.get(field)) for field in ("start-time", "end-time"))
    leaves = root.findall(".//test-case")
    require(root.tag == "test-run" and expected > 0
            and timestamp(record["child_started_utc"]).replace(microsecond=0) <= start <= end
            <= timestamp(record["child_finished_utc"])
            and int(root.get("total", -1)) == int(root.get("testcasecount", -1)) == len(leaves) == expected
            and len(list(root.iter("test-run"))) == 1, "Incomplete NUnit test-run or wrong root count")
    cases = [dict(id=text(leaf.get("id")), fullname=text(leaf.get("fullname")),
                  name=text(leaf.get("name")), classname=text(leaf.get("classname")),
                  methodname=text(leaf.get("methodname")), result=leaf.get("result"),
                  label=leaf.get("label"), runstate=leaf.get("runstate")) for leaf in leaves]
    unique(case["id"] for case in cases)
    counts = Counter(case["result"] for case in cases)
    require(not counts.keys() - {"Passed", "Skipped", "Failed"}
            and all(int(root.get(key.lower(), -1)) == counts[key]
                    for key in ("Passed", "Failed", "Skipped", "Inconclusive")),
            "Unresolved NUnit case or root/leaf count mismatch")
    require(bool(counts["Failed"]) == failed
            and root.get("result") in (("Failed", "Failed(Child)") if failed else
                                      ("Passed", "Skipped", "Skipped:Ignored") if counts["Skipped"] else ("Passed",)),
            "NUnit verdict does not support the campaign classification")
    skips = [case["fullname"] for case in cases if case["result"] == "Skipped"]
    require(sorted(skips) == sorted(plan.get("allowed_skips", [])), "Unexpected or missing expected skip")
    if "tests" in record:
        published = record["tests"]
        actual = dict(discovered=len(cases), passed=counts["Passed"], failed=counts["Failed"], skipped=len(skips))
        require(all(type(published[field]) is int and published[field] == value
                    for field, value in actual.items())
                and ("skips" not in published or sorted(published["skips"]) == sorted(skips)),
                "Recorded stage counts disagree with NUnit")
    return cases


def match_cases(cases, inventory, explicit):
    names = defaultdict(list)
    for key, case in inventory.items():
        names[case["Name"]].append(key)
    mappings = {}
    for row in explicit:
        execution_id = text(row["id"])
        require(execution_id not in mappings and row["case"] in inventory, "Invalid or duplicate alias")
        review_record(row)
        mappings[execution_id] = row
    matched = {}
    display_counts = Counter(raw["fullname"] for raw in cases)
    for raw in cases:
        row = mappings.pop(raw["id"], None)
        options = names[raw["fullname"]]
        if row:
            require(all(row[field] == raw[field] for field in ("fullname", "name", "classname", "methodname"))
                    and row["discovery_name"] == inventory[row["case"]]["Name"]
                    and (not options or row["case"] in options or display_counts[raw["fullname"]] > 1),
                    "Alias does not match the recorded identity")
            key = row["case"]
        else:
            require(len(options) == 1, "Unknown or ambiguous NUnit identity: " + raw["fullname"])
            key, = options
        require(key not in matched, "Duplicate mapped case: " + key)
        matched[key] = raw
    require(not mappings, "Unused identity mappings")
    return matched


def core_references(entry):
    return {key: entry[key] for key in ("campaign", "report", "original_inputs", "preservation")}


def tier_selection(tier, invocation, inventory):
    """Exact inventory keys of a tier, derived from the recorded discovery and the exact invocation.

    A regular selection needs -testCategory "!Soak" and a soak selection -testCategory "Soak", each
    with no -testFilter and no other filter. The discovery must record Categories for every case.
    """
    require(invocation.count("-testCategory") == 1 and "-testFilter" not in invocation
            and not any(flag in invocation for flag in ("-assemblyNames", "-groupNames")),
            "A tier selection requires exactly -testCategory and no other filter")
    require(invocation[invocation.index("-testCategory") + 1] == TIER_SELECTIONS[tier],
            "Invocation category differs from the declared tier")
    require(tier != "soak" or invocation[invocation.index("-testPlatform") + 1] == "EditMode",
            "The soak tier is EditMode only")
    for case in inventory.values():
        require(isinstance(case.get("Categories"), list) and all(isinstance(item, str) for item in case["Categories"]),
                "Discovery does not record Categories; a tier cannot be derived")
    soak = {key for key, case in inventory.items() if "Soak" in case["Categories"]}
    selected = soak if tier == "soak" else inventory.keys() - soak
    require(selected, "The declared tier selects no discovered case")
    return selected


def reconcile(manifest, evidence_root, repository):
    evidence = Evidence(evidence_root)
    target = manifest["target"]
    mode = target["mode"]
    require(manifest["schema"] == 1 and mode in ("EditMode", "PlayMode")
            and target["repository"] == "gdg3417/Dungeon-Lord",
            "Unsupported target or manifest version")
    verified = set()
    for identity in ("source", "runtime"):
        verify_commit(repository, target[identity], verified)
    discovery = stage_bundle(evidence, manifest["discovery"], mode, discovery=True)
    discovery_review = review_record(manifest["discovery"]["review"])
    require(discovery_review["runtime"] == target["runtime"]
            and discovery_review["invocation_sha256"] == signature(discovery["invocation"]),
            "Unreviewed discovery runtime or invocation")
    check_differences(set(discovery["input_changes"]), discovery_review, "generated_changes")
    data = decode(discovery["report"])
    require(discovery["campaign"]["source_sha"] == target["source"]
            and data["Product"] == discovery["isolation"]["product"]
            and PureWindowsPath(data["Project"]) == PureWindowsPath(discovery["isolation"]["project"])
            and data["UnityVersion"] == discovery["tools"][discovery["invocation"][0]]["version"].split()[0],
            "Discovery does not match the target source or execution")
    items = data[mode]
    unique(text(case["Id"]) for case in items)
    unique(text(case["UniqueName"]) for case in items)
    inventory = {case["UniqueName"]: case for case in items}
    require(len(inventory) == target["case_count"] > 0, "Wrong discovery inventory count")
    for case in items:
        text(case["Name"])
        text(case["State"])
    skips = manifest["expected_skips"]
    require(skips.keys() <= inventory.keys(), "Unknown expected skip")
    for review in skips.values():
        review_record(review)
        text(review["reason"])
        text(review["label"])

    runs, credit, adverse = {}, {}, {}
    observations = defaultdict(list)
    invalidated = set()
    used_saves = {windows_path(discovery["isolation"]["save"])}
    used_products = {discovery["isolation"]["product"].casefold()}
    for entry in manifest["executions"]:
        run = stage_bundle(evidence, entry, mode)
        campaign = run["campaign"]
        key = campaign["id"]
        require(key not in runs and key != discovery["campaign"]["id"], "Duplicate campaign")
        save = windows_path(run["isolation"]["save"])
        product = run["isolation"]["product"].casefold()
        require(product not in used_products
                and all(not (save.is_relative_to(old) or old.is_relative_to(save)) for old in used_saves),
                "Overlapping campaign save isolation")
        used_saves.add(save)
        used_products.add(product)
        source = campaign["source_sha"]
        review = review_record(entry["review"])
        changed = source_differences(repository, source, target["source"], verified)
        check_differences(changed, review, "source_changes")
        runtime_changed = source_differences(repository, review["runtime"], target["runtime"], verified)
        check_differences(runtime_changed, review, "runtime_changes")
        for field in ("assertions", "runtime_dependencies", "configuration"):
            text(review[field])
        require(review["invocation_sha256"] == signature(run["invocation"]),
                "Unreviewed invocation change")
        for field in ("tools", "original", "prepared"):
            check_differences(differences(run[field], discovery[field]), review, field + "_changes")
        check_differences(set(run["input_changes"]), review, "generated_changes")
        affected = unique(review["affected_cases"])
        require(affected <= inventory.keys(), "Unknown affected case")
        prior = entry["credit"] == "prior"
        require(prior or (entry["credit"] == "fresh" and source == target["source"]
                          and review["runtime"] == target["runtime"]
                          and run["original"] == discovery["original"] and not affected
                          and campaign["status"] == "PASSED"), "Fresh credit requires applicable target execution")
        rows = match_cases(verify_nunit(run["report"], run["plan"], run["result"]), inventory, entry["aliases"])
        tiered = isinstance(entry["selection"], str) and entry["selection"] in TIER_SELECTIONS
        require(isinstance(entry["selection"], list) or entry["selection"] == "all" or tiered,
                "Expected a named case list, a complete selection or a recorded tier")
        if tiered:
            selected = tier_selection(entry["selection"], run["invocation"], inventory)
        else:
            selected = inventory.keys() if entry["selection"] == "all" else unique(entry["selection"])
        require(entry["selection"] != "all" or not any(flag in run["invocation"] for flag in
                ("-testFilter", "-testCategory", "-assemblyNames", "-groupNames")),
                "Filtered invocation cannot be declared a full suite")
        require(rows.keys() == selected, "Missing or unexpected case in the recorded selection")
        observed_skips = {case for case, row in rows.items() if row["result"] == "Skipped"}
        require(observed_skips <= skips.keys()
                and all(rows[case]["label"] == skips[case]["label"] for case in observed_skips),
                "Unexpected or missing expected skip")
        chosen = unique(entry["claim"])
        require(chosen <= rows.keys(), "Credit refers to a missing case")
        require(not chosen & affected, "Changed dependency requires fresh execution")
        invalidated.update(affected)
        for case, row in rows.items():
            result = row["result"]
            observations[case].append(dict(campaign=key, **row))
            if result == "Failed" or (case in skips and result != "Skipped"):
                adverse[key, case] = result
            if case in chosen:
                require(case not in credit and result != "Failed"
                        and ((case in skips) == (result == "Skipped")), "Duplicate or invalid coverage credit")
                disposition = ("authorized_expected_skip" if result == "Skipped" else
                               "applicable_prior_pass" if prior else "fresh_pass")
                credit[case] = (disposition, key, entry["credit"])
        runs[key] = dict(source=source, verdict=campaign["status"], stage=entry["stage"],
                         finished_utc=run["result"]["finished_utc"],
                         started_utc=run["result"]["started_utc"], isolation=run["isolation"],
                         original_input=run["original_hash"], restored_input=run["original_hash"],
                         prepared_input=run["prepared_hash"], tools=run["tools"], invocation=run["invocation"],
                         generated_inputs=run["input_changes"],
                         evidence=core_references(entry),
                         credit_kind=entry["credit"],
                         selection=entry["selection"] if entry["selection"] == "all" or tiered else sorted(selected),
                         review=review,
                         aliases=sorted(entry["aliases"], key=lambda row: row["id"]))

    dispositions = {}
    for row in manifest["adverse"]:
        pair = (row["campaign"], row["case"])
        require(pair in adverse and pair not in dispositions, "Unknown or duplicate adverse disposition")
        review_record(row)
        recovery = row["recovery_campaign"]
        outcome = row["outcome"]
        require(row["result"] == adverse[pair] and outcome in ("corrected", "intermittent")
                and credit.get(row["case"]) == ("fresh_pass", recovery, "fresh")
                and timestamp(runs[recovery]["started_utc"]) > timestamp(runs[row["campaign"]]["finished_utc"])
                and (outcome != "corrected" or runs[recovery]["source"] != runs[row["campaign"]]["source"]),
                "Adverse disposition lacks applicable later recovery")
        text(row["risk_assessment"])
        dispositions[pair] = row
    unresolved = {pair[1] for pair in adverse.keys() - dispositions.keys()}

    matrix = {}
    for key, case in sorted(inventory.items()):
        disposition, campaign, credit_kind = credit.get(key, ("outstanding", None, None))
        if key in unresolved:
            disposition, campaign, credit_kind = "failed", None, None
        elif key in invalidated and credit_kind != "fresh":
            disposition, campaign, credit_kind = "invalidated", None, None
        matrix[key] = dict(discovery=case, disposition=disposition, credit_campaign=campaign,
                           credit_kind=credit_kind,
                           observations=sorted(observations[key], key=lambda row: row["campaign"]))
    counts = dict.fromkeys(("applicable_prior_pass", "fresh_pass", "authorized_expected_skip",
                           "outstanding", "failed", "invalidated"), 0)
    counts.update(Counter(row["disposition"] for row in matrix.values()))
    return dict(schema=1, target=target,
                status="INCOMPLETE_ASSESSMENT" if unresolved or counts["outstanding"] or counts["invalidated"]
                else "COMPLETE_CANDIDATE_COVERAGE",
                independent_gate_acceptance="REQUIRED",
                discovery=dict(campaign=discovery["campaign"]["id"], verdict=discovery["campaign"]["status"],
                               stage=manifest["discovery"]["stage"], isolation=discovery["isolation"],
                               original_input=discovery["original_hash"], restored_input=discovery["original_hash"],
                               prepared_input=discovery["prepared_hash"], tools=discovery["tools"],
                               generated_inputs=discovery["input_changes"],
                               evidence=core_references(manifest["discovery"]),
                               invocation=discovery["invocation"], review=discovery_review),
                executions=runs, evidence=evidence.hashes, counts=counts, cases=matrix,
                expected_skips=skips, adverse=[dispositions[pair] for pair in sorted(dispositions)],
                unresolved_adverse=[dict(campaign=key, case=case, result=adverse[key, case],
                                         reason="Missing explicit adverse-result disposition")
                                    for key, case in sorted(adverse.keys() - dispositions.keys())])


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("manifest", type=Path)
    cli.add_argument("--evidence-root", type=Path, required=True)
    cli.add_argument("--repository", type=Path, default=Path.cwd())
    args = cli.parse_args()
    try:
        no_redirect(args.manifest.absolute())
        assessment = reconcile(decode(args.manifest.read_bytes()), args.evidence_root, args.repository)
    except (ValueError, KeyError, IndexError, TypeError, AttributeError, OSError,
            ET.ParseError, subprocess.CalledProcessError) as error:
        print(f"Invalid evidence: {error}", file=sys.stderr)
        print(json.dumps(dict(schema=1, status="INVALID_EVIDENCE", error=str(error)), sort_keys=True))
        return 2
    print(json.dumps(assessment, ensure_ascii=True, sort_keys=True))
    print(assessment["status"] + " | " + " | ".join(
        f"{name.replace('_', ' ')} {count}" for name, count in assessment["counts"].items()), file=sys.stderr)
    return 0 if assessment["status"] == "COMPLETE_CANDIDATE_COVERAGE" else 1


if __name__ == "__main__":
    sys.exit(main())
