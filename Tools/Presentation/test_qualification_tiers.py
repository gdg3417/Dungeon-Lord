"""Disposable regressions for the two-tier selection helpers. No Unity, no repository mutation."""
import copy
import unittest

import qualification_tiers as t

SHA = "a" * 64


def row(identity, name, categories):
    return dict(Id=str(identity), Name=name, UniqueName=name + "|" + str(identity), State="Runnable", SkipReason="",
                Categories=categories)


def inventory():
    edit = [row(1, "N.Fixture.Quick", []), row(2, "N.Fixture.Slow", ["Soak", "RetentionQualification"]),
            row(3, "N.Fixture.Param(1)", []), row(4, "N.Other.Measure", ["Soak"])]
    play = [row(11, "N.Fixture.Quick", []), row(12, "N.Fixture.Slow", ["Soak", "RetentionQualification"]),
            row(13, "N.Play.Only", [])]
    return dict(EditMode=edit, PlayMode=play)


def stage(tier, platform="EditMode", **overrides):
    value = dict(id="s", role="test", depends=[], command=["C:/u.exe", "-runTests", "-testPlatform", platform],
                 tier=tier, platform=platform, discovery_sha256=SHA, cases_sha256=SHA,
                 category_filter=t.CATEGORY_FILTER[tier])
    if tier == "regular": value["command"] += ["-testCategory", "!Soak"]
    if tier == "soak": value["command"] += ["-testCategory", "Soak"]
    if tier == "impacted": value["command"] += ["-testFilter", "^N\\.Fixture\\.Quick$"]
    value.update(overrides)
    return value


class TierTests(unittest.TestCase):
    def test_partition_is_exact_disjoint_and_covers_discovery(self):
        for platform, regular, soak in (("EditMode", 2, 2), ("PlayMode", 2, 1)):
            parts = t.partition(inventory(), platform)
            self.assertEqual((regular, soak), (len(parts["regular"]), len(parts["soak"])))
            self.assertFalse(set(parts["regular"]) & set(parts["soak"]))
            self.assertEqual(len(inventory()[platform]), regular + soak)

    def test_missing_categories_fail_closed(self):
        data = inventory()
        del data["EditMode"][0]["Categories"]
        with self.assertRaisesRegex(ValueError, "lacks Categories"): t.partition(data, "EditMode")

    def test_soak_is_edit_mode_only_and_counts_are_derived(self):
        fields, cases = t.stage_fields(inventory(), SHA, "EditMode", "soak")
        self.assertEqual((2, "Soak"), (fields["expected_tests"], fields["category_filter"]))
        self.assertEqual(["N.Fixture.Slow", "N.Other.Measure"], cases)
        with self.assertRaisesRegex(ValueError, "EditMode only"): t.stage_fields(inventory(), SHA, "PlayMode", "soak")
        with self.assertRaisesRegex(ValueError, "EditMode only"): t.unity_test_arguments("PlayMode", "soak")
        regular, names = t.stage_fields(inventory(), SHA, "PlayMode", "regular")
        self.assertEqual((2, "!Soak"), (regular["expected_tests"], regular["category_filter"]))
        self.assertNotIn("N.Fixture.Slow", names)

    def test_unity_arguments_never_combine_category_and_filter(self):
        self.assertEqual(["-runTests", "-testPlatform", "PlayMode", "-testCategory", "!Soak"],
                         t.unity_test_arguments("PlayMode", "regular"))
        with self.assertRaisesRegex(ValueError, "names no cases"):
            t.unity_test_arguments("EditMode", "regular", names=["N.Fixture.Quick"])
        arguments = t.unity_test_arguments("EditMode", "impacted", names=["N.Fixture.Param(1)"])
        self.assertNotIn("-testCategory", arguments)
        self.assertEqual("^N\\.Fixture\\.Param\\(1\\)$", arguments[-1])
        with self.assertRaisesRegex(ValueError, "not both"):
            t.unity_test_arguments("EditMode", "impacted", names=["a"], fixtures=["b"])

    def test_impacted_cases_in_discovery_are_returned_sorted(self):
        self.assertEqual(["N.Fixture.Param(1)", "N.Fixture.Quick"],
                         t.tier_cases(inventory(), "EditMode", "impacted", ["N.Fixture.Quick", "N.Fixture.Param(1)"]))

    def test_impacted_cases_must_exist_in_discovery(self):
        with self.assertRaisesRegex(ValueError, "not in discovery"):
            t.tier_cases(inventory(), "EditMode", "impacted", ["N.Missing.Case"])

    def test_impacted_split_keeps_every_command_line_under_the_limit(self):
        names = ["Very.Long.Namespace.Fixture%03d.Method%03d(%d,\"quoted argument\")" % (n % 50, n, n) for n in range(900)]
        base = ["C:/Program Files/Unity/Hub/Editor/6000.3.2f1/Editor/Unity.exe", "-batchmode", "-projectPath", "C:/p",
                "-runTests", "-testPlatform", "EditMode"]
        self.assertGreater(t.command_line_length([*base, "-testFilter", t.name_filter(names)]), t.WINDOWS_COMMAND_LINE_LIMIT)
        groups = t.split_impacted(names, base)
        self.assertGreater(len(groups), 1)
        self.assertEqual(sorted(names), sorted(sum(groups, [])))
        for group in groups:
            self.assertLess(t.command_line_length([*base, "-testFilter", t.name_filter(group)]), t.WINDOWS_COMMAND_LINE_LIMIT)
        with self.assertRaisesRegex(ValueError, "fixture"):
            t.split_impacted(["x" * 40000], base)

    def test_fixture_level_filter_is_anchored_to_the_fixture(self):
        self.assertEqual("^N\\.Fixture\\.", t.fixture_filter(["N.Fixture"]))

    def test_stage_validation_rejects_inconsistent_tiers(self):
        for tier in t.TIERS: t.validate_stage(stage(tier))
        t.validate_stage(dict(id="x", role="test", command=["C:/u.exe", "-runTests"]))  # untiered stages are untouched
        bad = [
            (stage("regular", category_filter="Soak"), "category_filter must be"),
            (stage("regular", command=["C:/u.exe", "-testCategory", "Soak"]), "differs from the declared"),
            (stage("regular", command=["C:/u.exe", "-testCategory", "!Soak", "-testFilter", "x"]), "cannot be combined"),
            (stage("soak", platform="PlayMode"), "EditMode only"),
            (stage("impacted", command=["C:/u.exe", "-testCategory", "!Soak"]), "not -testCategory"),
            (stage("regular", platform="PlayMode", command=["C:/u.exe", "-testPlatform", "EditMode", "-testCategory", "!Soak"]),
             "differs from the declared platform"),
            (stage("regular", role="build"), "only for test stages"),
            (stage("regular", cases_sha256="short"), "hashes"),
            (dict(id="x", role="test", command=["C:/u.exe", "-testCategory", "!Soak"]), "requires a declared tier"),
            (dict(id="x", role="test", command=["C:/u.exe"], category_filter="!Soak"), "requires a declared tier"),
            (stage("regular", command=["C:/u.exe", "-testCategory"]), "valueless"),
        ]
        for value, message in bad:
            with self.subTest(message=message), self.assertRaisesRegex(ValueError, message):
                t.validate_stage(value)

    def test_selection_requires_one_discovery_record_and_disjoint_sets(self):
        regular, soak = stage("regular", cases_sha256="1" * 64), stage("soak", cases_sha256="2" * 64)
        t.validate_selection([regular, soak])
        with self.assertRaisesRegex(ValueError, "same discovery record"):
            t.validate_selection([regular, dict(soak, discovery_sha256="b" * 64)])
        with self.assertRaisesRegex(ValueError, "disjoint"):
            t.validate_selection([regular, dict(soak, cases_sha256="1" * 64)])
        with self.assertRaisesRegex(ValueError, "Duplicate tier"):
            t.validate_selection([regular, copy.deepcopy(regular)])
        other_platform = stage("regular", platform="PlayMode", discovery_sha256="b" * 64)
        t.validate_selection([regular, soak, other_platform])  # platforms are independent

    def test_case_identity_comparison_is_exact_and_detects_a_leaked_soak_case(self):
        parts = t.partition(inventory(), "PlayMode")
        ok = t.compare_case_identities(parts["regular"], list(parts["regular"]))
        self.assertTrue(ok["equal"])
        leaked = t.compare_case_identities(parts["regular"], parts["regular"] + parts["soak"])
        self.assertFalse(leaked["equal"])
        self.assertEqual(["N.Fixture.Slow"], leaked["unexpected"])
        dropped = t.compare_case_identities(parts["regular"], parts["regular"][1:])
        self.assertEqual(1, len(dropped["missing"]))


if __name__ == "__main__":
    unittest.main()
