import copy
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET

from qualification_inputs import INPUT_ROOTS
from qualification_reconciliation import reconcile
from qualification_supervisor import signature


RUNNER = r"C:\Tools\python.exe"
UNITY = r"C:\Tools\Unity.exe"
# The first three are historical forms. They still name the planned stop, which was removed with E6.
SUPERVISOR = {rf"C:\Tools\{name}.py": "c" * 64 for name in (
    "qualification_supervisor", "qualification_inputs", "qualification_windows", "qualification_planned_stop")}
SUPERVISOR_WITH_TIERS = {**SUPERVISOR, r"C:\Tools\qualification_tiers.py": "c" * 64}
SUPERVISOR_WITH_STORAGE = {**SUPERVISOR_WITH_TIERS, **{rf"C:\Tools\{name}.py": "c" * 64
                                                      for name in ("storage_budget", "storage_windows")}}
SUPERVISOR_TODAY = {k: v for k, v in SUPERVISOR_WITH_STORAGE.items() if "planned_stop" not in k}
CASE_NAMES = {"a": "Fixture.Case(1)", "b": "Fixture.Case(2)", "skip": "Fixture.WindowsOnly"}
REVIEW = dict(reviewer="Fixture reviewer", reference="Disposable contract", rationale="Exact fixture evidence")


def campaign_id(label):
    return hashlib.sha256(label.encode()).hexdigest()[:32]


def nunit_payload(rows, day, index):
    counts = {name: sum(result == name for _, result in rows)
              for name in ("Passed", "Failed", "Skipped", "Inconclusive")}
    minute = f"2026-12-{day + 1:02d} 10:{index * 10:02d}"
    root = ET.Element("test-run", {"total": str(len(rows)), "testcasecount": str(len(rows)),
                                  "start-time": f"{minute}:02Z", "end-time": f"{minute}:59Z",
                                  "result": "Failed(Child)" if counts["Failed"] else "Passed",
                                  **{k.lower(): str(v) for k, v in counts.items()}})
    skips = []
    for i, (case, result) in enumerate(rows):
        fullname = CASE_NAMES.get(case, case)
        leaf = ET.SubElement(root, "test-case",
                             dict(id=str(i + 100), result=result, fullname=fullname,
                                  name=fullname.split(".")[-1], classname="Fixture", methodname="Case"))
        if result == "Skipped":
            leaf.set("label", "Ignored")
            skips.append(fullname)
    return ET.tostring(root), dict(discovered=len(rows), passed=counts["Passed"], failed=counts["Failed"],
                                  skipped=counts["Skipped"], skips=skips)


class ReconciliationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        temporary = tempfile.TemporaryDirectory(prefix="qualification-reconciliation-git-")
        cls.addClassCleanup(temporary.cleanup)
        cls.repository = Path(temporary.name)

        def git(*args):
            return subprocess.check_output(["git", *args], cwd=cls.repository, text=True).strip()

        git("init", "-q")
        git("config", "user.name", "Fixture")
        git("config", "user.email", "fixture@example.invalid")
        git("config", "commit.gpgsign", "false")
        git("commit", "-qm", "Original", "--allow-empty")
        cls.prior_sha = git("rev-parse", "HEAD")
        (cls.repository / "changed.txt").write_text("changed", encoding="utf-8")
        git("add", "changed.txt")
        git("commit", "-qm", "Narrow change")
        cls.sha = git("rev-parse", "HEAD")

    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="qualification-reconciliation-")
        self.addCleanup(temporary.cleanup)
        fixture = Path(temporary.name)
        self.project = str(fixture / "project")
        self.root = Path(self.project) / "TestResults/qualification-supervisor"
        self.saves = fixture / "saves"
        self.files = {f"{root}/test": "a" * 64 for root in INPUT_ROOTS}
        self.tools = {path: dict(version="1.0 revision", sha256="b" * 64) for path in (UNITY, RUNNER)}
        self.inventory = [dict(Id=str(index), UniqueName=key, Name=value, State="Runnable", SkipReason="",
                               Categories=["Soak"] if key == "b" else [])
                          for index, (key, value) in enumerate(CASE_NAMES.items())]
        self.full = [("a", "Passed"), ("b", "Passed"), ("skip", "Skipped")]
        self.manifest = dict(schema=1, target=dict(repository="gdg3417/Dungeon-Lord", source=self.sha,
                                                  runtime=self.sha, mode="EditMode", case_count=3),
                             discovery=self.execution("discovery", 0, additional=True),
                             executions=[], adverse=[],
                             expected_skips={"skip": dict(**REVIEW, reason="Known platform behavior", label="Ignored")})

    def ref(self, path):
        return dict(path=path, sha256=hashlib.sha256((self.root / path).read_bytes()).hexdigest())

    def write(self, path, payload):
        file = self.root / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(payload if isinstance(payload, bytes) else json.dumps(payload).encode())
        return self.ref(path)

    def execution(self, product, day, rows=None, claim=(), *, prior=False, source=None, runtime=None,
                  original=None, tools=None, additional=False, tier=None, category=None, platform="EditMode"):
        key = campaign_id(product)
        source = self.sha if source is None else source
        runtime = self.sha if runtime is None else runtime
        discovery = rows is None
        failed = not discovery and any(result == "Failed" for _, result in rows)
        verdict = "FAILED" if failed else "PASSED"
        stage = "inventory" if discovery else "tests"
        prepared = self.files.copy()
        original = prepared if original is None else original
        tools = self.tools if tools is None else tools
        isolation = dict(project=self.project, product=product, save=str(self.saves / product))
        original_ref = self.write(f"{key}/original.json", original)
        preservation = dict(source=source, protected_preserved=True)
        if failed:
            preservation = self.write(f"{key}/recovery.json", dict(
                **preservation, status="RESTORED", verdict_preserved=verdict, lease="verified",
                owned_processes="quiescent", campaign=str(self.root / key),
                before=signature(prepared), after=signature(original), inputs=[]))
        else:
            preservation = self.write(f"{key}/final/preservation.json", dict(
                **preservation, original_input_sha256=signature(original), prepared_input_sha256=signature(prepared),
                product=product, restored=sorted(k for k in original if original[k] != prepared[k])))
        filename = "inventory.json" if discovery else "results.xml"
        report = str(self.root / key / stage / filename)
        invocation = [UNITY, "-batchmode", "-projectPath", self.project,
                      "-logFile", str(self.root / key / stage / "unity.log")]
        empty_counts = dict.fromkeys(("discovered", "passed", "failed", "skipped"))
        counts_by_stage = {}
        if discovery:
            invocation += ["-executeMethod", "DungeonBuilder.M0.EditorTools.H1F4QualificationInventory.Capture",
                           "-h1F4Inventory", report]
            content = dict(Product=product, Project=self.project, UnityVersion="1.0", EditMode=self.inventory)
        else:
            invocation += ["-runTests", "-testPlatform", platform]
            if tier:
                invocation += ["-testCategory", category or {"regular": "!Soak", "soak": "Soak"}[tier]]
            invocation += ["-testResults", report]
            if len(rows) != len(self.inventory) and not tier:
                invocation += ["-testFilter", ";".join(CASE_NAMES.get(case, case) for case, _ in rows)]
            content, counts_by_stage[stage] = nunit_payload(rows, day, 1)
        report_ref = self.write(f"{key}/{stage}/{filename}", content)
        plans, records = [], {}
        stages = [
            ("preflight", "preflight", {"input-inventory.json": prepared}),
            (stage, "report" if discovery else "test", {"invocation.json": invocation, "unity.log": b"log",
                                                        "input-differences.json": {}, filename: content}),
        ]
        if additional:
            extra_xml, counts_by_stage["extra"] = nunit_payload([("a", "Passed")], day, 2)
            extra_dir = self.root / key / "extra"
            extra_invocation = [UNITY, "-batchmode", "-projectPath", self.project,
                                "-runTests", "-testPlatform", "EditMode", "-testFilter", CASE_NAMES["a"],
                                "-testResults", str(extra_dir / "results.xml"),
                                "-logFile", str(extra_dir / "unity.log")]
            stages.append(("extra", "test", {"invocation.json": extra_invocation, "unity.log": b"log",
                                            "input-differences.json": {}, "results.xml": extra_xml}))
        stages.append(("final", "final", {"preservation.json": None}))
        selection = [name for name, _, _ in stages]
        for index, (name, role, artifacts) in enumerate(stages):
            plan = dict(id=name, role=role, depends=[] if index == 0 else ["preflight"],
                        artifacts=sorted(artifacts), command=[RUNNER, name], timeout_seconds=60)
            if name == "final":
                plan["depends"] = selection[:-1]
                plan["after_input_identity"] = signature(original)
            if role == "test":
                counts = counts_by_stage[name]
                plan.update(expected_tests=counts["discovered"], xml="results.xml", allowed_skips=counts["skips"])
                plan["artifacts"].remove("results.xml")
            plans.append(plan)
            if failed and index > 1:
                continue
            code = 2 if failed and name == stage else 0
            time = f"2026-12-{day + 1:02d}T10:{index * 10:02d}:"
            command = [RUNNER, name]
            host = dict(pid=index + 1, created=index + 10, executable=RUNNER)
            process = dict(pid=index + 100, created=index + 1000, executable=RUNNER)
            start = dict(campaign=key, source_sha=source, stage=name, input_identity=signature(prepared),
                         started_utc=time + "00Z", command=command, process=host, job="Local\\fixture",
                         status="RUNNING", exit_code=None, tests=empty_counts)
            child = dict(command=command, process=process, started_utc=time + "01Z")
            artifacts.update({"started.json": start, "child.json": child, "stdout.log": b"",
                              "exit.json": dict(**child, exit_code=code, finished_utc=time + "59Z")})
            hashes = {file: (preservation if data is None else self.write(f"{key}/{name}/{file}", data))["sha256"]
                      for file, data in artifacts.items()}
            row = dict(start, status="FAILED" if code else "PASSED", failure="CHILD_NONZERO" if code else None,
                       child_process=process, host_exit_code=0, exit_code=code, finished_utc=time + "59Z",
                       child_started_utc=child["started_utc"], child_finished_utc=time + "59Z", evidence=hashes,
                       tests=counts_by_stage.get(name, empty_counts))
            records[name] = row
            self.write(f"{key}/{name}/result.json", row)
        campaign = dict(id=key, status=verdict, schema=1, source_sha=source, project=self.project,
                        created_utc=f"2026-12-{day + 1:02d}T09:00:00Z",
                        campaign=str(self.root / key), finished_utc=f"2026-12-{day + 1:02d}T11:00:00Z",
                        selected=selection, selection="fixture", stages=records, inputs=prepared,
                        tools={path: pin["sha256"] for path, pin in tools.items()}, supervisor_tools=SUPERVISOR,
                        plan=dict(purpose="qualification", source_sha=source, stages=plans, tools=tools,
                                  isolation=isolation, approved_substitutions={"product": "Fixture only"},
                                  selections={"fixture": selection}))
        review = dict(**REVIEW, runtime=runtime, invocation_sha256=signature(invocation), generated_changes={})
        if not discovery:
            review.update(assertions="Exact fixture assertions", runtime_dependencies="Reviewed fixture dependencies",
                          configuration="Batch Editor, isolated saves", source_changes={}, runtime_changes={},
                          tools_changes={}, original_changes={}, prepared_changes={}, affected_cases=[])
        return dict(campaign=self.write(f"{key}/campaign.json", campaign), stage=stage, report=report_ref,
                    original_inputs=original_ref, preservation=preservation, review=review,
                    selection=tier or ("all" if discovery or len(rows) == len(self.inventory) else [k for k, _ in rows]),
                    credit="prior" if prior else "fresh", claim=list(claim), aliases=[])

    def assess(self, *runs):
        self.manifest["executions"] = list(runs)
        return reconcile(self.manifest, self.root, self.repository)

    def all_pass(self):
        return self.execution("passing", 1, self.full, CASE_NAMES)

    def mutate_record(self, entry, mutate, extra=None, stage=None):
        ref = entry["campaign"]
        campaign = json.loads((self.root / ref["path"]).read_bytes())
        stage = stage or entry["stage"]
        record = campaign["stages"][stage]
        if extra:
            name, data = extra
            path = f"{campaign['id']}/{entry['stage']}/{name}"
            changed = self.write(path, data)
            record["evidence"][name] = changed["sha256"]
            if name == "results.xml":
                entry["report"] = changed
        mutate(record, campaign)
        self.write(f"{campaign['id']}/{stage}/result.json", record)
        entry["campaign"] = self.write(ref["path"], campaign)

    def recovery(self):
        failed = self.execution("failed", 1, [("a", "Passed"), ("b", "Failed"), ("skip", "Skipped")],
                                ["a", "skip"], prior=True)
        targeted = self.execution("targeted", 2, [("b", "Passed")], ["b"])
        self.manifest["adverse"] = [dict(**REVIEW, campaign=campaign_id("failed"), case="b", result="Failed",
                                         outcome="intermittent", recovery_campaign=campaign_id("targeted"),
                                         risk_assessment="Fixture residual risk for independent acceptance")]
        return failed, targeted

    def test_complete_inventory_and_read_only(self):
        run = self.all_pass()
        before = {p: p.read_bytes() for p in self.root.rglob("*") if p.is_file()}
        matrix = self.assess(run)
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", matrix["status"])
        self.assertEqual("REQUIRED", matrix["independent_gate_acceptance"])
        self.assertEqual(2, matrix["counts"]["fresh_pass"])
        self.assertEqual(1, matrix["counts"]["authorized_expected_skip"])
        self.assertEqual(before, {p: p.read_bytes() for p in self.root.rglob("*") if p.is_file()})

    def test_failed_full_suite_with_targeted_recovery(self):
        failed, targeted = self.recovery()
        matrix = self.assess(failed, targeted)
        self.assertEqual(("FAILED", "COMPLETE_CANDIDATE_COVERAGE"),
                         (matrix["executions"][campaign_id("failed")]["verdict"], matrix["status"]))
        self.assertEqual(1, matrix["counts"]["applicable_prior_pass"])
        self.assertCountEqual(["Failed", "Passed"], [o["result"] for o in matrix["cases"]["b"]["observations"]])

    def test_multiple_focused_runs_and_deterministic_output(self):
        runs = [self.execution(key, 1, [(key, result)], [key], prior=index == 0)
                for index, (key, result) in enumerate(self.full)]
        forward = self.assess(*runs)
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", forward["status"])
        self.assertEqual(json.dumps(forward, sort_keys=True), json.dumps(self.assess(*reversed(runs)), sort_keys=True))

    def alias(self, row, key):
        return dict(**REVIEW, id=row.get("id"), case=key, discovery_name=CASE_NAMES[key],
                    **{field: row.get(field) for field in ("fullname", "name", "classname", "methodname")})

    def test_parameterized_display_collision_and_verified_alias(self):
        run = self.all_pass()
        xml = ET.parse(self.root / run["report"]["path"]).getroot()
        left, right, _ = list(xml)
        right.set("fullname", left.get("fullname"))
        right.set("name", left.get("name"))
        self.mutate_record(run, lambda *_: None, ("results.xml", ET.tostring(xml)))
        with self.assertRaisesRegex(ValueError, "Duplicate mapped case"):
            self.assess(run)
        run["aliases"] = [self.alias(right, "b")]
        result = self.assess(run)
        self.assertEqual("Fixture.Case(2)", result["cases"]["b"]["discovery"]["Name"])
        self.assertEqual("Fixture.Case(1)", result["cases"]["b"]["observations"][0]["fullname"])
        run["aliases"][0]["methodname"] = "Unrelated"
        with self.assertRaisesRegex(ValueError, "Alias does not match"):
            self.assess(run)

    def test_unknown_display_alias_requires_an_exact_reviewed_mapping(self):
        run = self.all_pass()
        xml = ET.parse(self.root / run["report"]["path"]).getroot()
        xml[0].set("fullname", "Fixture.UnityGeneratedAlias(1)")
        self.mutate_record(run, lambda *_: None, ("results.xml", ET.tostring(xml)))
        with self.assertRaisesRegex(ValueError, "Unknown or ambiguous"):
            self.assess(run)
        run["aliases"] = [self.alias(xml[0], "a")]
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", self.assess(run)["status"])

    def test_missing_case_and_duplicate_credit(self):
        first = self.execution("first", 1, [("a", "Passed")], ["a"])
        matrix = self.assess(first)
        self.assertEqual(("INCOMPLETE_ASSESSMENT", 2), (matrix["status"], matrix["counts"]["outstanding"]))
        second = self.execution("second", 2, [("a", "Passed")], ["a"])
        with self.assertRaisesRegex(ValueError, "Duplicate or invalid coverage"):
            self.assess(first, second)
        first["selection"] = ["a", "b"]
        with self.assertRaisesRegex(ValueError, "Missing or unexpected case"):
            self.assess(first)

    def test_unexpected_case_skip_and_inconclusive(self):
        for case, result, error in (("Extra", "Passed", "Unknown or ambiguous"), ("a", "Skipped", "Unexpected"),
                                    ("a", "Inconclusive", "Unresolved NUnit")):
            with self.subTest(result=result):
                run = self.execution("bad", 2, [(case, result)])
                with self.assertRaisesRegex(ValueError, error):
                    self.assess(run)

    def test_malformed_truncated_and_discrepant_xml(self):
        for xml, error in ((b"<test-run", ET.ParseError),
                           (b"<test-run />", ValueError)):
            with self.subTest(xml=xml):
                run = self.all_pass()
                self.mutate_record(run, lambda *_: None, ("results.xml", xml))
                with self.assertRaises(error):
                    self.assess(run)
        run = self.all_pass()
        xml = ET.parse(self.root / run["report"]["path"]).getroot()
        xml.set("passed", "1")
        self.mutate_record(run, lambda *_: None, ("results.xml", ET.tostring(xml)))
        with self.assertRaisesRegex(ValueError, "root/leaf count"):
            self.assess(run)

    def test_missing_adverse_disposition_and_earlier_recovery(self):
        failed, targeted = self.recovery()
        self.manifest["adverse"] = []
        unresolved = self.assess(failed, targeted)
        self.assertEqual("INCOMPLETE_ASSESSMENT", unresolved["status"])
        self.assertEqual("failed", unresolved["cases"]["b"]["disposition"])
        self.assertEqual("Missing explicit adverse-result disposition", unresolved["unresolved_adverse"][0]["reason"])
        failed, _ = self.recovery()
        early = self.execution("targeted", 0, [("b", "Passed")], ["b"])
        with self.assertRaisesRegex(ValueError, "later recovery"):
            self.assess(failed, early)

    def test_missing_completion_and_preservation(self):
        for missing in ("tests/exit.json", "tests/result.json", "final/preservation.json"):
            with self.subTest(missing=missing):
                run = self.all_pass()
                (self.root / campaign_id("passing") / missing).unlink()
                with self.assertRaises((ValueError, FileNotFoundError)):
                    self.assess(run)
        failed, targeted = self.recovery()
        failed["preservation"] = self.write("failed/replacement.json",
                                            {"source": self.sha, "protected_preserved": False})
        with self.assertRaisesRegex(ValueError, "Failed preservation"):
            self.assess(failed, targeted)

    def test_abnormal_exit_or_incomplete_campaign(self):
        run = self.all_pass()
        self.mutate_record(run, lambda record, _: record.update(host_exit_code=1))
        with self.assertRaisesRegex(ValueError, "normal completion"):
            self.assess(run)
        run = self.all_pass()
        self.mutate_record(run, lambda _, campaign: campaign.update(status="INCOMPLETE"))
        with self.assertRaisesRegex(ValueError, "incomplete campaign"):
            self.assess(run)

    def test_complete_supervisor_identity_is_required(self):
        for chain in ({}, dict(list(SUPERVISOR.items())[1:])):
            with self.subTest(chain=chain):
                run = self.all_pass()
                self.mutate_record(run, lambda _, campaign: campaign.update(supervisor_tools=chain))
                with self.assertRaisesRegex(ValueError, "supervisor toolchain identity"):
                    self.assess(run)

    def test_tiers_derive_exact_sets_from_discovery_and_the_exact_invocation(self):
        regular = self.execution("regular", 1, [("a", "Passed"), ("skip", "Skipped")], ["a", "skip"], tier="regular")
        soak = self.execution("soak", 2, [("b", "Passed")], ["b"], tier="soak")
        matrix = self.assess(regular, soak)
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", matrix["status"])
        self.assertEqual(("regular", "soak"), (matrix["executions"][campaign_id("regular")]["selection"],
                                              matrix["executions"][campaign_id("soak")]["selection"]))
        # A regular stage supplies no credit for the soak case, and the soak case is not an unexpected skip.
        self.assertEqual("outstanding", self.assess(regular)["cases"]["b"]["disposition"])

    def test_tier_selection_rejects_wrong_category_filter_platform_and_missing_categories(self):
        for tier, category, platform, message in (
                ("regular", "Soak", "EditMode", "Invocation category differs"),
                ("soak", "!Soak", "EditMode", "Invocation category differs"),
                ("soak", "Soak", "PlayMode", "Wrong NUnit invocation|EditMode only")):
            with self.subTest(tier=tier, category=category, platform=platform):
                rows = [("b", "Passed")] if tier == "soak" else [("a", "Passed"), ("skip", "Skipped")]
                run = self.execution(tier + category + platform, 1, rows, [k for k, _ in rows], tier=tier,
                                     category=category, platform=platform)
                with self.assertRaisesRegex(ValueError, message):
                    self.assess(run)
        run = self.execution("both", 1, [("a", "Passed"), ("skip", "Skipped")], ["a", "skip"], tier="regular")
        self.mutate_record(run, lambda _, campaign: None)
        for row in self.inventory: del row["Categories"]
        self.manifest["discovery"] = self.execution("discovery-b", 0, additional=True)
        with self.assertRaisesRegex(ValueError, "does not record Categories"):
            self.assess(run)

    def test_a_tier_cannot_be_declared_for_a_filtered_report_and_all_stays_unfiltered(self):
        run = self.execution("regular-as-all", 1, [("a", "Passed"), ("skip", "Skipped"), ("b", "Passed")],
                             list(CASE_NAMES), tier="regular")
        run["selection"] = "all"
        with self.assertRaisesRegex(ValueError, "Filtered invocation cannot be declared a full suite"):
            self.assess(run)

    def test_tier_helper_joins_the_complete_supervisor_identity_without_breaking_historical_chains(self):
        run = self.all_pass()
        for entry in (run, self.manifest["discovery"]):
            self.mutate_record(entry, lambda _, campaign: campaign.update(supervisor_tools=SUPERVISOR_WITH_TIERS))
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", self.assess(run)["status"])
        run = self.all_pass()
        partial = {k: v for k, v in SUPERVISOR_WITH_TIERS.items() if "inputs" not in k}
        self.mutate_record(run, lambda _, campaign: campaign.update(supervisor_tools=partial))
        with self.assertRaisesRegex(ValueError, "supervisor toolchain identity"):
            self.assess(run)

    def test_storage_helpers_join_the_complete_supervisor_identity_only_as_a_pair(self):
        run = self.all_pass()
        for entry in (run, self.manifest["discovery"]):
            self.mutate_record(entry, lambda _, campaign: campaign.update(supervisor_tools=SUPERVISOR_WITH_STORAGE))
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", self.assess(run)["status"])
        run = self.all_pass()
        half = {k: v for k, v in SUPERVISOR_WITH_STORAGE.items() if "storage_windows" not in k}
        self.mutate_record(run, lambda _, campaign: campaign.update(supervisor_tools=half))
        with self.assertRaisesRegex(ValueError, "supervisor toolchain identity"):
            self.assess(run)

    def test_records_with_and_without_the_removed_planned_stop_are_complete(self):
        for chain in (SUPERVISOR, SUPERVISOR_WITH_TIERS, SUPERVISOR_WITH_STORAGE, SUPERVISOR_TODAY):
            with self.subTest(files=len(chain)):
                run = self.all_pass()
                for entry in (run, self.manifest["discovery"]):
                    self.mutate_record(entry, lambda _, campaign: campaign.update(supervisor_tools=chain))
                self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", self.assess(run)["status"])
        # Without the planned stop only today's full set counts. The older, shorter sets had it always.
        for missing in SUPERVISOR_TODAY:
            with self.subTest(missing=missing):
                run = self.all_pass()
                partial = {k: v for k, v in SUPERVISOR_TODAY.items() if k != missing}
                self.mutate_record(run, lambda _, campaign: campaign.update(supervisor_tools=partial))
                with self.assertRaisesRegex(ValueError, "supervisor toolchain identity"):
                    self.assess(run)

    def pin_supervisor_module(self, entry, digest):
        """List a supervisor module in the plan's own tool pins as well, with the given digest."""
        module = r"C:\Tools\qualification_supervisor.py"

        def pin(_, campaign):
            campaign["plan"]["tools"][module] = dict(sha256=digest, version="fixture")
            campaign["tools"][module] = digest

        self.mutate_record(entry, pin)

    def test_a_plan_tool_that_overlaps_a_supervisor_module_needs_the_supervisors_digest(self):
        run = self.all_pass()
        self.pin_supervisor_module(run, "d" * 64)
        with self.assertRaisesRegex(ValueError, "Invalid pinned tool identity"):
            self.assess(run)

    def test_a_plan_tool_that_overlaps_a_supervisor_module_with_the_same_digest_is_accepted(self):
        run = self.all_pass()
        for entry in (run, self.manifest["discovery"]):
            self.pin_supervisor_module(entry, "c" * 64)
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", self.assess(run)["status"])

    def test_selected_dependency_order_and_final_coverage(self):
        discovery = self.manifest["discovery"]
        self.mutate_record(discovery, lambda _, campaign: campaign["plan"]["stages"][-1]["depends"].remove("extra"))
        with self.assertRaisesRegex(ValueError, "Final preservation must depend on every"):
            self.assess(self.all_pass())
        discovery = self.execution("discovery", 0, additional=True)
        self.manifest["discovery"] = discovery
        self.mutate_record(discovery, lambda _, campaign: campaign["plan"]["stages"][1]["depends"].append("extra"))
        with self.assertRaisesRegex(ValueError, "Selected dependencies must precede"):
            self.assess(self.all_pass())

    def test_additional_selected_test_requires_terminal_artifacts_and_counts(self):
        for file in ("result.json", "exit.json", "results.xml"):
            with self.subTest(file=file):
                self.manifest["discovery"] = self.execution("discovery", 0, additional=True)
                (self.root / campaign_id("discovery") / "extra" / file).unlink()
                with self.assertRaisesRegex(ValueError, "Missing evidence"):
                    self.assess(self.all_pass())
        discovery = self.execution("discovery", 0, additional=True)
        self.manifest["discovery"] = discovery
        self.mutate_record(discovery, lambda record, _: record["tests"].update(passed=0), stage="extra")
        with self.assertRaisesRegex(ValueError, "Recorded stage counts disagree"):
            self.assess(self.all_pass())

    def test_additional_unsupported_stage_is_rejected(self):
        discovery = self.manifest["discovery"]
        self.mutate_record(discovery, lambda _, campaign: campaign["plan"]["stages"][2].update(role="build"))
        with self.assertRaisesRegex(ValueError, "Unsupported selected stage arrangement"):
            self.assess(self.all_pass())

    def test_hash_mismatch_path_escape_and_redirect(self):
        run = self.all_pass()
        (self.root / run["report"]["path"]).write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "hash mismatch"):
            self.assess(run)
        run = self.all_pass()
        path = run["original_inputs"]["path"]
        for unsafe in ("../outside.json", "passing/../passing/original.json", path + ":alternate"):
            with self.subTest(path=unsafe):
                run["original_inputs"]["path"] = unsafe
                with self.assertRaisesRegex(ValueError, "Unsafe evidence path"):
                    self.assess(run)
        run["original_inputs"]["path"] = "redirect.json"
        link = self.root / "redirect.json"
        try:
            link.symlink_to(self.root / path)
        except OSError:
            # Directory junctions are available without Windows symbolic-link privilege.
            subprocess.run(["cmd", "/d", "/c", "mklink", "/J", str(self.root / "redirect"),
                            str(self.root / campaign_id("passing"))], check=True, capture_output=True)
            run["original_inputs"]["path"] = "redirect/original.json"
        with self.assertRaisesRegex(ValueError, "Symlink forbidden|Reparse point forbidden"):
            self.assess(run)

    def test_tool_input_and_invocation_changes_require_exact_review(self):
        tools = copy.deepcopy(self.tools)
        tools[UNITY]["sha256"] = "c" * 64
        run = self.execution("tool", 1, self.full, CASE_NAMES, tools=tools)
        with self.assertRaisesRegex(ValueError, "Unreviewed or stale tools_changes"):
            self.assess(run)
        original = self.files | {"Assets/test": "e" * 64}
        run = self.execution("input", 1, self.full, CASE_NAMES, original=original)
        with self.assertRaisesRegex(ValueError, "Unreviewed or stale original_changes"):
            self.assess(run)
        run = self.all_pass()
        run["review"]["invocation_sha256"] = "1" * 64
        with self.assertRaisesRegex(ValueError, "Unreviewed invocation change"):
            self.assess(run)

    def test_save_isolation_must_match_backing_product(self):
        run = self.all_pass()
        self.mutate_record(run, lambda _, campaign: campaign["plan"]["isolation"].update(
            save=str(self.saves / "passing" / ".." / "discovery")))
        with self.assertRaisesRegex(ValueError, "local absolute Windows identity"):
            self.assess(run)
        run = self.all_pass()
        self.mutate_record(run, lambda _, campaign: campaign["plan"]["isolation"].update(
            save=str(self.saves / "discovery")))
        with self.assertRaisesRegex(ValueError, "Missing product/save isolation"):
            self.assess(run)

    def test_narrow_prior_source_and_dependencies(self):
        prior = self.execution("prior", 1, self.full, ["a", "skip"], prior=True, source=self.prior_sha)
        fresh = self.execution("fresh", 2, [("b", "Passed")], ["b"])
        with self.assertRaisesRegex(ValueError, "Unreviewed or stale source_changes"):
            self.assess(prior, fresh)
        prior["review"].update(source_changes={"changed.txt": "Only fixture b consumes this file"},
                               affected_cases=["b"])
        incomplete = self.assess(prior)
        self.assertEqual("invalidated", incomplete["cases"]["b"]["disposition"])
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", self.assess(prior, fresh)["status"])
        prior["claim"].append("b")
        with self.assertRaisesRegex(ValueError, "Changed dependency requires fresh"):
            self.assess(prior)

    def test_matching_nonexistent_source_or_runtime_cannot_establish_coverage(self):
        nonexistent = "0" * 40
        for identity in ("source", "runtime"):
            with self.subTest(identity=identity):
                self.manifest["target"].update(source=self.sha, runtime=self.sha)
                self.manifest["target"][identity] = nonexistent
                overrides = {identity: nonexistent}
                self.manifest["discovery"] = self.execution("discovery", 0, **overrides)
                run = self.execution("passing", 1, self.full, CASE_NAMES, **overrides)
                with self.assertRaisesRegex(ValueError, "Git identity is not a commit"):
                    self.assess(run)

    def test_execution_runtime_identity_must_exist(self):
        run = self.execution("passing", 1, self.full, CASE_NAMES, prior=True, runtime="0" * 40)
        with self.assertRaisesRegex(ValueError, "Git identity is not a commit"):
            self.assess(run)

    def test_current_expected_skip_can_replace_invalidated_skip(self):
        prior = self.execution("earlier", 1, self.full, ["a", "b"], prior=True, source=self.prior_sha)
        prior["review"].update(source_changes={"changed.txt": "Changed the platform gate of the skip fixture"},
                               affected_cases=["skip"])
        current_skip = self.execution("current", 2, [("skip", "Skipped")], ["skip"])
        candidate = self.assess(prior, current_skip)
        self.assertEqual("COMPLETE_CANDIDATE_COVERAGE", candidate["status"])
        credited = candidate["cases"]["skip"]
        self.assertEqual(("authorized_expected_skip", "fresh", campaign_id("current")),
                         (credited["disposition"], credited["credit_kind"], credited["credit_campaign"]))
        self.manifest["expected_skips"]["skip"]["label"] = "Different"
        with self.assertRaisesRegex(ValueError, "Unexpected or missing expected skip"):
            self.assess(prior, current_skip)

    def test_prior_expected_skip_cannot_replace_invalidated_skip(self):
        prior = self.execution("earlier", 1, self.full, ["a", "b"], prior=True, source=self.prior_sha)
        prior["review"].update(source_changes={"changed.txt": "Changed the platform gate of the skip fixture"},
                               affected_cases=["skip"])
        prior_skip = self.execution("prior-skip", 2, [("skip", "Skipped")], ["skip"], prior=True)
        assessment = self.assess(prior, prior_skip)
        self.assertEqual("INCOMPLETE_ASSESSMENT", assessment["status"])
        self.assertEqual("invalidated", assessment["cases"]["skip"]["disposition"])
        self.assertEqual("prior", assessment["executions"][campaign_id("prior-skip")]["credit_kind"])

    def test_fresh_expected_skip_cannot_dispose_of_a_failure(self):
        failed = self.execution("earlier", 1, [("a", "Passed"), ("b", "Passed"), ("skip", "Failed")],
                                ["a", "b"], prior=True)
        current_skip = self.execution("current", 2, [("skip", "Skipped")], ["skip"])
        assessment = self.assess(failed, current_skip)
        self.assertEqual("INCOMPLETE_ASSESSMENT", assessment["status"])
        self.assertEqual("failed", assessment["cases"]["skip"]["disposition"])

    def test_cli_exit_behavior(self):
        cli = Path(__file__).with_name("qualification_reconciliation.py")
        passing = self.all_pass()
        for runs, status, code in (([passing], "COMPLETE_CANDIDATE_COVERAGE", 0),
                                   ([], "INCOMPLETE_ASSESSMENT", 1),
                                   ([passing, passing], "INVALID_EVIDENCE", 2)):
            self.manifest["executions"] = runs
            ref = self.write("manifest.json", self.manifest)
            result = subprocess.run([sys.executable, "-B", str(cli), str(self.root / ref["path"]),
                                     "--evidence-root", str(self.root), "--repository", str(self.repository)],
                                    capture_output=True, text=True)
            self.assertEqual(code, result.returncode, result.stderr)
            self.assertEqual(status, json.loads(result.stdout)["status"])
            self.assertTrue(result.stderr)


if __name__ == "__main__":
    unittest.main()
