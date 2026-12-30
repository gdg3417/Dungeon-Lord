"""Which test runs in which group. The lists stand in test_groups.json.

The last group of each mode has no list. It is everything that no other group names, so a new test always belongs to a
group without anybody thinking of it.

  test_groups.py list
  test_groups.py filter <EditMode|PlayMode> <group>        the -testFilter for Unity
  test_groups.py check <inventory.json>                    every test that Unity knows is in exactly one group
  test_groups.py ran <inventory.json> <results.xml> ...    every test of these modes has really run

inventory.json is the complete list from Unity itself (H1F4QualificationInventory).
"""
import json
import re
import sys
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path

LISTS = Path(__file__).with_name("test_groups.json")
MODES = ("EditMode", "PlayMode")
ROOT = "DungeonBuilder"  # Every test stands below this namespace. `check` reports one that does not.


class Groups:
    def __init__(self, data):
        self.groups = {}
        self.left_out = {mode: {} for mode in MODES}
        for group in data["Groups"]:
            key = group["Mode"], group["Name"]
            if group["Mode"] not in MODES or key in self.groups or \
                    sum(name in group for name in ("Tests", "Class", "Rest")) != 1:
                raise ValueError("A group needs a mode, its own name, and either tests, a class or Rest: %s" % (key,))
            self.groups[key] = group
        for mode in MODES:
            if [name for (m, name), group in self.groups.items() if m == mode and group.get("Rest")] != ["rest"]:
                raise ValueError("%s needs exactly one group for everything else, with the name rest" % mode)
        for item in data["LeftOut"]:
            if not item["Reason"].strip():
                raise ValueError("A test is only left out for a reason")
            self.left_out[item["Mode"]].update((test, item["Reason"]) for test in item["Tests"])
        self.split = data["SplitClass"]
        for mode in MODES:
            named = Counter(test for (m, _), group in self.groups.items() if m == mode for test in group.get("Tests", ()))
            named.update(list(self.left_out[mode]))
            twice = sorted(test for test, count in named.items() if count > 1)
            if twice:
                raise ValueError("%s has a test twice: %s" % (mode, ", ".join(twice)))

    def _tests(self, mode, tests):
        return re.escape(self.split[mode]) + r"\.(" + "|".join(map(re.escape, sorted(tests))) + r")(\(|$)"

    def filter(self, mode, name):
        group = self.groups[mode, name]
        if "Tests" in group:
            return "^" + self._tests(mode, group["Tests"])
        if "Class" in group:
            return "^" + re.escape(group["Class"]) + r"\."
        # Unity also compares the filter with namespaces and classes, and runs everything inside one that fits. So the names
        # above a listed test must not fit, and neither may the project and its programs, which stand above all of them.
        above = set()
        for owner in [self.split[mode]] + [item["Class"] for (m, _), item in self.groups.items() if m == mode and "Class" in item]:
            parts = owner.split(".")
            above.update(".".join(parts[:end]) for end in range(1, len(parts) + 1))
        others = ["(" + "|".join(map(re.escape, sorted(above))) + ")$"]
        others += [self.filter(mode, other)[1:] for (m, other), item in self.groups.items() if m == mode and not item.get("Rest")]
        if self.left_out[mode]:
            others.append(self._tests(mode, self.left_out[mode]))
        return "^(?!" + "|".join(others) + ")" + re.escape(ROOT) + r"\."

    def of(self, mode, test):
        found = [name for (m, name) in self.groups if m == mode and re.search(self.filter(mode, name), test)]
        out = self.left_out[mode] and re.search("^" + self._tests(mode, self.left_out[mode]), test)
        return found + (["left out"] if out else [])

    def check(self, inventory):
        """Returns what is wrong. Nothing is wrong when every test is in exactly one group and every name still exists."""
        wrong = []
        for mode in MODES:
            tests = [row["Name"] for row in inventory[mode]]
            for test in tests:
                where = self.of(mode, test)
                if len(where) != 1:
                    wrong.append("%s %s is in %s" % (mode, test, " and ".join(where) or "no group"))
            for (m, name), group in self.groups.items():
                if m == mode and not any(re.search(self.filter(mode, name), test) for test in tests):
                    wrong.append("%s group %s is empty" % (mode, name))
                if m == mode:
                    wrong += self._gone(mode, name, group.get("Tests", ()), tests)
            wrong += self._gone(mode, "left out", self.left_out[mode], tests)
        return wrong

    def _gone(self, mode, name, listed, tests):
        return ["%s group %s names a test that no longer exists: %s" % (mode, name, test) for test in listed
                if not any(re.search("^" + self._tests(mode, [test]), known) for known in tests)]


def load():
    return Groups(json.loads(LISTS.read_text(encoding="utf-8")))


def ran(groups, inventory, results):
    """Which tests have not run, and which last ran without passing. Later files count over earlier ones."""
    last = {}
    for path in results:
        root = ET.parse(path).getroot()
        for row in root.iter("test-case"):
            last[row.get("fullname")] = row.get("result")
    wrong = []
    for mode in MODES:
        for row in inventory[mode]:
            if groups.of(mode, row["Name"]) == ["left out"]:
                continue
            result = last.get(row["Name"])
            if result != "Passed":
                wrong.append("%s %s %s" % (mode, row["Name"], result or "has not run"))
    return wrong


def main(arguments):
    groups = load()
    if arguments[:1] == ["list"]:
        for (mode, name), group in groups.groups.items():
            print("%-9s %-10s about %2d minutes%s" % (mode, name, group["Minutes"], ", needs a free PC" if group.get("FreePc") else ""))
        return 0
    if arguments[:1] == ["filter"] and len(arguments) == 3:
        print(groups.filter(*arguments[1:]))
        return 0
    if arguments[:1] in (["check"], ["ran"]) and len(arguments) >= 2:
        inventory = json.loads(Path(arguments[1]).read_text(encoding="utf-8"))
        wrong = groups.check(inventory) + (ran(groups, inventory, arguments[2:]) if arguments[0] == "ran" else [])
        print("\n".join(wrong) or "%d EditMode and %d PlayMode tests: nothing is missing" % tuple(len(inventory[m]) for m in MODES))
        return 1 if wrong else 0
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
