"""python Tools/Testing/test_test_groups.py"""
import copy
import json
import re
import unittest

import test_groups


def inventory(groups, *extra):
    """A list of tests as Unity would give it: every named test, one of each class, and the extra ones."""
    result = {}
    for mode in test_groups.MODES:
        split = groups.split[mode]
        names = [split + "." + test for (m, _), group in groups.groups.items() if m == mode for test in group.get("Tests", ())]
        names += [split + "." + test for test in groups.left_out[mode]]
        names += [group["Class"] + ".Shows" for (m, _), group in groups.groups.items() if m == mode and "Class" in group]
        result[mode] = [{"Name": name} for name in names + ["DungeonBuilder.OtherTests.Works(1)", *extra]]
    return result


class TestGroupsTests(unittest.TestCase):
    def setUp(self):
        self.data = json.loads(test_groups.LISTS.read_text(encoding="utf-8"))
        self.groups = test_groups.Groups(self.data)

    def test_the_lists_are_sound(self):
        self.assertEqual([], self.groups.check(inventory(self.groups)))

    def test_a_new_test_is_in_the_last_group_by_itself(self):
        for mode in test_groups.MODES:
            self.assertEqual(["rest"], self.groups.of(mode, self.groups.split[mode] + ".ATestThatNobodyListed"))
            self.assertEqual(["rest"], self.groups.of(mode, "DungeonBuilder.New.Tests.Works"))

    def test_the_last_group_never_selects_what_stands_above_a_listed_test(self):
        """Unity runs a whole class when the filter fits its name. That once ran every slow test with the quick ones."""
        for (mode, name), group in self.groups.groups.items():
            owner = self.groups.split[mode] if "Tests" in group else group.get("Class")
            if not owner:
                continue
            parts = owner.split(".")
            names = [".".join(parts[:end]) for end in range(1, len(parts) + 1)]
            names += [owner + "." + test for test in group.get("Tests", ())]
            names += ["monster-classes", "C:/project/Library/ScriptAssemblies/Assembly-CSharp-Editor.dll", ""]
            for above in names:
                self.assertIsNone(re.search(self.groups.filter(mode, "rest"), above), above)

    def test_a_test_outside_the_common_namespace_is_reported(self):
        self.assertTrue(any("no group" in line for line in self.groups.check(inventory(self.groups, "Elsewhere.Tests.Works"))))

    def test_a_name_that_only_starts_the_same_is_another_test(self):
        for (mode, name), group in self.groups.groups.items():
            for test in group.get("Tests", ()):
                self.assertEqual([name], self.groups.of(mode, self.groups.split[mode] + "." + test + "(1,True)"))
                self.assertEqual(["rest"], self.groups.of(mode, self.groups.split[mode] + "." + test + "Twice"))

    def test_a_name_that_is_gone_is_reported(self):
        data = copy.deepcopy(self.data)
        known = inventory(self.groups)
        next(group for group in data["Groups"] if "Tests" in group)["Tests"].append("ThisTestWasRenamed")
        self.assertTrue(any("ThisTestWasRenamed" in line for line in test_groups.Groups(data).check(known)))

    def test_a_test_in_two_groups_is_refused(self):
        data = copy.deepcopy(self.data)
        lists = [group for group in data["Groups"] if "Tests" in group and group["Mode"] == "EditMode"]
        lists[1]["Tests"].append(lists[0]["Tests"][0])
        with self.assertRaises(ValueError):
            test_groups.Groups(data)

    def test_every_filter_fits_on_a_command_line(self):
        for mode, name in self.groups.groups:
            text = self.groups.filter(mode, name)
            re.compile(text)
            self.assertNotIn(";", text)
            self.assertLess(len(text), 30000)


if __name__ == "__main__":
    unittest.main()
