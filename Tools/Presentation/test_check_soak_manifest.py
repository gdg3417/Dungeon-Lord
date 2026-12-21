import json
import os
import tempfile
import unittest

import check_soak_manifest as guard

TEST_FILE = """#if UNITY_EDITOR
using NUnit.Framework;

namespace Game.Tests
{
    public partial class Fixture
    {
        [Test, Category(TestTiers.Soak), Timeout(7200000)]
        public void SoakCaseThatRunsForHours()
        {
            TestTiers.RequireEditModeRunner();
            Assert.Pass();
        }

        [Test, Timeout(1800000)]
        public void ReviewedLongRegularCaseThatIsNotSoak()
        {
            Assert.Pass();
        }

        [Test] public void ShortRegularCase() { Assert.Pass(); }

        sealed class Helper
        {
            [Test] public void NestedMethodBelongsToTheOutermostFixture() { }
        }
    }
}
#endif
"""
CASE = "Game.Tests.Fixture.SoakCaseThatRunsForHours"
REVIEWED = "Game.Tests.Fixture.ReviewedLongRegularCaseThatIsNotSoak"


def manifest():
    return {
        "schema": 1,
        "common": {"assemblies": {"Assembly-CSharp": {"include": ["Assets/**/*.cs"]}},
                   "paths": ["Packages/manifest.json"], "execution_configuration": ["Unity 6000.3.2f1"]},
        "cases": [{"case": CASE, "file": "Assets/_Project/Tests/Fixture.cs",
                   "edit_mode_names": ["Game.EditorTools.Contract.SoakCaseThatRunsForHours"],
                   "requirements": ["R1"], "identifiers": ["SoakCaseThatRunsForHours"], "paths": [],
                   "short_form_counterpart": None, "no_counterpart_reason": "Not selected by the owner."}],
        "reviewed_regular_long_timeouts": [{"case": REVIEWED, "reason": "Measured 143 s."}],
    }


class SoakManifestGuard(unittest.TestCase):
    def repository(self, source=TEST_FILE, data=None, map_text=None):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        root = directory.name
        files = {"Assets/_Project/Tests/Fixture.cs": source, "Packages/manifest.json": "{}",
                 "Docs/testing/soak-dependencies.json": json.dumps(data or manifest())}
        if map_text is not None:
            files["Docs/testing/soak-requirements-map.md"] = map_text
        for path, text in files.items():
            os.makedirs(os.path.dirname(os.path.join(root, path)), exist_ok=True)
            with open(os.path.join(root, path), "w", encoding="utf-8", newline="\n") as handle:
                handle.write(text)
        return root

    def test_a_consistent_repository_passes_and_nested_types_do_not_become_fixtures(self):
        self.assertEqual(guard.check(self.repository()), [])

    def test_a_long_timeout_without_soak_or_a_review_entry_fails(self):
        data = manifest()
        data["reviewed_regular_long_timeouts"] = []
        errors = guard.check(self.repository(data=data))
        self.assertTrue(any("(a)" in error and "ReviewedLongRegularCase" in error for error in errors), errors)

    def test_a_reviewed_entry_that_names_no_long_regular_method_fails(self):
        data = manifest()
        data["reviewed_regular_long_timeouts"].append({"case": "Game.Tests.Fixture.ShortRegularCase", "reason": "x"})
        errors = guard.check(self.repository(data=data))
        self.assertTrue(any("(c)" in error and "ShortRegularCase" in error for error in errors), errors)

    def test_a_soak_method_missing_from_the_manifest_fails(self):
        data = manifest()
        data["cases"] = []
        errors = guard.check(self.repository(data=data))
        self.assertTrue(any("(b)" in error for error in errors), errors)

    def test_a_manifest_case_that_is_not_marked_soak_fails(self):
        source = TEST_FILE.replace("Category(TestTiers.Soak), ", "")
        errors = guard.check(self.repository(source=source))
        self.assertTrue(any("(c)" in error and "SoakCaseThatRunsForHours" in error for error in errors), errors)

    def test_a_soak_method_must_begin_with_the_edit_mode_runner_guard(self):
        source = TEST_FILE.replace("            TestTiers.RequireEditModeRunner();\n", "            var x = 1;\n")
        errors = guard.check(self.repository(source=source))
        self.assertTrue(any("(d)" in error for error in errors), errors)

    def test_a_string_category_does_not_count_as_the_soak_marker(self):
        source = TEST_FILE.replace("Category(TestTiers.Soak)", 'Category("Soak")')
        errors = guard.check(self.repository(source=source))
        self.assertTrue(any("instead of Category(TestTiers.Soak)" in error for error in errors), errors)

    def test_an_entry_without_a_counterpart_or_a_reason_and_a_missing_identifier_fail(self):
        data = manifest()
        data["cases"][0]["no_counterpart_reason"] = ""
        data["cases"][0]["identifiers"] = ["AnIdentifierNoFileHolds"]
        errors = guard.check(self.repository(data=data))
        self.assertTrue(any("short-form regular counterpart" in error for error in errors), errors)
        self.assertTrue(any("(e)" in error and "AnIdentifierNoFileHolds" in error for error in errors), errors)

    def test_discovery_must_list_exactly_the_declared_soak_cases(self):
        root = self.repository()
        good = {"EditMode": [{"Name": "Game.EditorTools.Contract.SoakCaseThatRunsForHours", "Categories": ["Soak"]},
                             {"Name": "Game.Tests.Fixture.ShortRegularCase", "Categories": []}]}
        self.assertEqual(guard.check(root, good), [])
        bad = {"EditMode": [{"Name": "Game.Tests.Fixture.ShortRegularCase", "Categories": ["Soak"]}]}
        errors = guard.check(root, bad)
        self.assertTrue(any("does not declare" in error for error in errors), errors)
        self.assertTrue(any("does not list" in error for error in errors), errors)

    def test_a_requirements_map_may_only_quote_real_test_names(self):
        ok = "A proof is `SoakCaseThatRunsForHoursAndMoreThanThirtyChars` here."
        good = guard.check(self.repository(map_text="Uses `ShortRegularCase`, which is short."))
        self.assertEqual(good, [])
        bad = guard.check(self.repository(map_text=ok))
        self.assertTrue(any("(f)" in error for error in bad), bad)


if __name__ == "__main__":
    unittest.main()
