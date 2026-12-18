import json
import os
import subprocess
import tempfile
import unittest

import impacted_tests as impacted

RUNTIME = """namespace Game {
public static class Retention {
    public const string Reason = "retention.cap.refused";
    public static int Threshold() { return 48; }
}
}
"""
RUNTIME_CHANGED = RUNTIME.replace("return 48;", "return 49;")
HELPER = """namespace Game.Tests {
public static class Bench {
    public static int Observe() { return Game.Retention.Threshold(); }
}
}
"""
TEST_SOURCE = """namespace Game.Tests {
public class RetentionTests {
    [Test]
    public void DirectlyReferencesTheThreshold() { Assert.AreEqual(48, Game.Retention.Threshold()); }

    [Test]
    public void UsesTheHelper() { Assert.Greater(Bench.Observe(), 0); }

    [Test]
    public void IsUnrelated() { Assert.AreEqual(1, 1); }

    [Test, Category("Soak")]
    public void SoakCaseUsingTheThreshold() { Game.Retention.Threshold(); }
}
}
"""
MANIFEST = {
    "common": {"assemblies": {"Assembly-CSharp": {"include": ["Assets/**/*.cs"], "exclude": ["Assets/**/Editor/**"]}},
               "assembly_definitions": ["Assets/**/*.asmdef"], "paths": ["Packages/manifest.json"],
               "configuration_files": ["Assets/Data/limits.json"]},
    "cases": [{"case": "Game.Tests.RetentionTests.SoakCaseUsingTheThreshold",
               "edit_mode_names": ["Game.EditorTools.Contract.SoakCaseUsingTheThreshold"],
               "play_mode_names_excluded": ["Game.Tests.RetentionTests.SoakCaseUsingTheThreshold"],
               "paths": ["Assets/Data/limits.json"], "identifiers": ["retention.cap.refused"]}],
}
INVENTORY = {"Cases": [
    {"Name": "Game.Tests.RetentionTests.DirectlyReferencesTheThreshold", "Categories": []},
    {"Name": "Game.Tests.RetentionTests.UsesTheHelper", "Categories": []},
    {"Name": "Game.Tests.RetentionTests.IsUnrelated", "Categories": []},
    {"Name": "Game.Tests.RetentionTests.SoakCaseUsingTheThreshold", "Categories": ["Soak"]},
]}


def git(repository, *arguments):
    subprocess.run(["git", "-C", repository, "-c", "user.email=t@t", "-c", "user.name=t", *arguments],
                   check=True, capture_output=True)


class ImpactedTests(unittest.TestCase):
    def repository(self, runtime=RUNTIME):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        root = directory.name
        for path, text in {"Assets/Game/Retention.cs": runtime,
                           "Assets/Tests/EditMode/Bench.cs": HELPER,
                           "Assets/Tests/EditMode/RetentionTests.cs": TEST_SOURCE}.items():
            os.makedirs(os.path.dirname(os.path.join(root, path)), exist_ok=True)
            with open(os.path.join(root, path), "w", encoding="utf-8", newline="\n") as handle:
                handle.write(text)
        git(root, "init", "-q")
        git(root, "add", "-A")
        git(root, "commit", "-q", "-m", "base")
        return root

    def change(self, root, path, text):
        with open(os.path.join(root, path), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

    def test_changed_behavior_selects_direct_and_helper_callers_but_not_unrelated_cases(self):
        root = self.repository()
        self.change(root, "Assets/Game/Retention.cs", RUNTIME_CHANGED)
        report = impacted.analyze(root, "HEAD", None, INVENTORY, MANIFEST)
        self.assertEqual(report["selected_cases"], [
            "Game.Tests.RetentionTests.DirectlyReferencesTheThreshold",
            "Game.Tests.RetentionTests.UsesTheHelper"])
        self.assertNotIn("IsUnrelated", " ".join(report["selected_cases"]))

    def test_soak_cases_are_reported_not_selected_unless_requested(self):
        root = self.repository()
        self.change(root, "Assets/Game/Retention.cs", RUNTIME_CHANGED)
        report = impacted.analyze(root, "HEAD", None, INVENTORY, MANIFEST)
        self.assertEqual(report["soak_cases_touched_not_selected"],
                         ["Game.Tests.RetentionTests.SoakCaseUsingTheThreshold"])
        included = impacted.analyze(root, "HEAD", None, INVENTORY, MANIFEST, include_soak=True)
        self.assertIn("Game.Tests.RetentionTests.SoakCaseUsingTheThreshold", included["selected_cases"])

    def test_stable_code_strings_on_changed_lines_are_identifiers(self):
        root = self.repository()
        self.change(root, "Assets/Game/Retention.cs", RUNTIME.replace("retention.cap.refused", "retention.cap.refused.v2"))
        report = impacted.analyze(root, "HEAD", None, INVENTORY, MANIFEST)
        self.assertIn("retention.cap.refused.v2", report["identifiers"])

    def test_unmatched_methods_are_reported_and_the_command_line_stays_under_the_limit(self):
        root = self.repository()
        self.change(root, "Assets/Game/Retention.cs", RUNTIME_CHANGED)
        report = impacted.analyze(root, "HEAD", None, {"Cases": []}, MANIFEST)
        self.assertEqual(report["selected_cases"], [])
        self.assertEqual(sorted(report["unresolved_methods"]),
                         ["DirectlyReferencesTheThreshold", "SoakCaseUsingTheThreshold", "UsesTheHelper"])

    def test_many_names_split_into_stages_below_the_windows_limit(self):
        names = ["Game.Tests.Fixture%03d.Case%03d_%s" % (i % 40, i, "x" * 60) for i in range(900)]
        base = ["Unity.exe", "-batchmode", "-runTests", "-testPlatform", "EditMode"]
        stages = impacted.plan_stages(names, "EditMode", base, {})
        self.assertGreater(len(stages), 1)
        self.assertEqual(sorted(name for stage in stages for name in stage["cases"]), sorted(names))
        for stage in stages:
            self.assertLessEqual(impacted.tiers.command_line_length([*base, "-testFilter", impacted.tiers.name_filter(stage["cases"])]), 32767)

    def test_one_oversized_name_falls_back_to_fixture_selection(self):
        name = "Game.Tests.Fixture." + "x" * 40000
        stages = impacted.plan_stages([name], "EditMode", ["Unity.exe"], {name: "Game.Tests.Fixture"})
        self.assertEqual(stages[0]["selection"], "fixtures")
        self.assertEqual(stages[0]["fixtures"], ["Game.Tests.Fixture"])

    def test_soak_intersection_reports_assembly_config_and_package_changes(self):
        hits = impacted.soak_intersection(MANIFEST, ["Assets/Game/Retention.cs", "Packages/manifest.json",
                                                      "Assets/Data/limits.json", "Docs/readme.md",
                                                      "Assets/Game/Editor/Tool.cs"])
        self.assertEqual(hits["common_hits"], ["Assets/Data/limits.json", "Assets/Game/Retention.cs", "Packages/manifest.json"])
        self.assertEqual(hits["cases"][0]["own_path_hits"], ["Assets/Data/limits.json"])
        self.assertEqual(impacted.soak_intersection(MANIFEST, ["Docs/readme.md"])["common_hits"], [])

    def test_a_changed_test_method_selects_itself(self):
        root = self.repository()
        self.change(root, "Assets/Tests/EditMode/RetentionTests.cs",
                    TEST_SOURCE.replace("Assert.AreEqual(1, 1)", "Assert.AreEqual(2, 2)")
                    .replace("public void IsUnrelated()", "public void IsUnrelatedChanged()"))
        report = impacted.analyze(root, "HEAD", None,
                                  {"Cases": [{"Name": "Game.Tests.RetentionTests.IsUnrelatedChanged", "Categories": []}]},
                                  MANIFEST)
        self.assertIn("Game.Tests.RetentionTests.IsUnrelatedChanged", report["selected_cases"])

    def test_the_supervisor_inventory_per_platform_lists_are_read(self):
        root = self.repository()
        self.change(root, "Assets/Tests/EditMode/RetentionTests.cs",
                    TEST_SOURCE.replace("Assert.AreEqual(1, 1)", "Assert.AreEqual(2, 2)"))
        case = {"Name": "Game.Tests.RetentionTests.IsUnrelated", "Categories": ["Uncategorized"]}
        report = impacted.analyze(root, "HEAD", None, {"EditMode": [case], "PlayMode": []}, MANIFEST, "EditMode")
        self.assertIn(case["Name"], report["selected_cases"])
        self.assertEqual([], impacted.inventory_cases({"EditMode": [case]}, "PlayMode"))

    def test_a_pure_rename_reports_the_old_and_the_new_path(self):
        text = ("diff --git a/Assets/Game/Old.cs b/Assets/Game/New.cs\nsimilarity index 100%\n"
                "rename from Assets/Game/Old.cs\nrename to Assets/Game/New.cs\n")
        self.assertEqual([("Assets/Game/New.cs", "", []), ("Assets/Game/Old.cs", "", [])], impacted.parse_diff(text))
        edited = text.replace("similarity index 100%", "similarity index 90%") + \
            "--- a/Assets/Game/Old.cs\n+++ b/Assets/Game/New.cs\n@@ -1 +1 @@\n-int Old;\n+int New;\n"
        self.assertEqual([("Assets/Game/New.cs", "", ["int Old;", "int New;"]), ("Assets/Game/Old.cs", "", [])],
                         impacted.parse_diff(edited))

    def test_a_renamed_runtime_file_selects_the_tests_that_use_it(self):
        root = self.repository()
        git(root, "mv", "Assets/Game/Retention.cs", "Assets/Game/Moved.cs")
        git(root, "commit", "-q", "-m", "rename")
        diff = impacted.run_git(root, "diff", "-U0", "--no-color", "HEAD~1", "HEAD")
        self.assertIn("rename from", diff)
        self.assertNotIn("+++ b/", diff)
        self.assertEqual({"Assets/Game/Moved.cs", "Assets/Game/Retention.cs"},
                         {path for path, _, _ in impacted.parse_diff(diff)})
        report = impacted.analyze(root, "HEAD~1", "HEAD", INVENTORY, MANIFEST)
        self.assertEqual(["Assets/Game/Moved.cs", "Assets/Game/Retention.cs"], report["changed_paths"])
        self.assertIn("Game.Tests.RetentionTests.DirectlyReferencesTheThreshold", report["selected_cases"])

    def test_methods_in_reads_expression_bodies_and_helpers_without_an_access_modifier(self):
        text = """class Bench {
    [Test]
    public void Direct() { Marker(); }
    public int Total() => Alpha() + Beta();
    static int Quiet(int value) => value * 2;
    IEnumerable<int> Items() { yield return Gamma(); }
    async Task Wait() { await Delta(); }
    public abstract void Declared();
    private int Next() { return 1; }
    void Helper() { Zeta(); }
    [Test] public void Expression() => Assert.AreEqual(1, Epsilon());
    public Bench(int a) : base(a) { Eta(); }
    void Calls() { Foo(Bar(1)); if (x) { Baz(); } }
}"""
        methods = {name: (is_test, " ".join(body.split())) for name, is_test, body in impacted.methods_in(text)}
        self.assertEqual("Alpha() + Beta()", methods["Total"][1])
        self.assertEqual("value * 2", methods["Quiet"][1])
        self.assertIn("Gamma", methods["Items"][1])
        self.assertIn("Delta", methods["Wait"][1])
        self.assertIn("Zeta", methods["Helper"][1])
        self.assertIn("Eta", methods["Bench"][1])
        self.assertEqual((True, "Assert.AreEqual(1, Epsilon())"), (methods["Expression"][0], methods["Expression"][1]))
        self.assertTrue(methods["Direct"][0])
        # An expression body must not borrow the next method's block; a declaration without a body is skipped.
        self.assertNotIn("Return", methods["Total"][1])
        self.assertNotIn("Declared", methods)
        for call in ("Foo", "Bar", "Baz"):
            self.assertNotIn(call, methods)
        self.assertNotIn("if", methods)

    def test_an_expression_bodied_helper_links_the_test_that_calls_it_to_the_changed_name(self):
        source = """class Probe {
    static int Seen() => Changed.Value();
    static int Other() { return 7; }
    [Test] public void UsesSeen() { Assert.AreEqual(1, Seen()); }
    [Test] public void UsesOther() { Assert.AreEqual(7, Other()); }
}"""
        selected = impacted.select_methods({"Assets/Tests/EditMode/Probe.cs": source}, {"Changed": "test"})
        self.assertEqual({"Assets/Tests/EditMode/Probe.cs": ["UsesSeen"]}, selected)


if __name__ == "__main__":
    unittest.main()
