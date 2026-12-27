import json, unittest

import check_native_crashes as crashes


def asked(state="a", following="b", mana=100.0, after=90.0):
    return {"Event": "asked", "Kind": "a room", "State": state, "Next": following, "Mana": mana, "NextMana": after}


def at(event, state, mana, draft=None):
    return {"Event": event, "State": state, "Mana": mana, "Draft": draft}


class Crashes(unittest.TestCase):
    def judged(self, *journal):
        results = crashes.judge(list(journal))
        self.assertEqual(1, len(results))
        return results[0]

    def test_a_change_is_there_or_not_there(self):
        there = self.judged(asked(), at("open", "b", 90.2), at("draft", "b", 90.2, "of another state"))
        self.assertEqual(("there", False, []), (there["Outcome"], there["Reported"], there["Problems"]))
        missing = self.judged(asked(), at("open", "a", 100.1), at("draft", "a", 100.1, "usable"))
        self.assertEqual(("not there", []), (missing["Outcome"], missing["Problems"]))

    def test_every_fault_is_found(self):
        for journal, words in (
                ((asked(), at("open", "c", 90), at("draft", "c", 90, "none")), "neither"),
                ((asked(), at("done", "b", 90), at("open", "a", 100), at("draft", "a", 100, "usable")), "reported as saved"),
                ((asked(), at("open", "b", 100), at("draft", "b", 100, "none")), "mana"),   # Built without paying.
                ((asked(), at("open", "a", 90), at("draft", "a", 90, "usable")), "mana"),   # Paid without building.
                ((asked(), at("open", "b", 80), at("draft", "b", 80, "none")), "mana"),     # Paid twice.
                ((asked(), at("open", "b", 90), at("draft", "b", 90, "usable")), "once more"),
                ((asked(), at("open", "a", 100), at("draft", "a", 100, "none")), "the draft is none"),
                ((asked(), at("open", "a", 100)), "not looked at"),
                ((at("draft", "a", 100, "none"), at("open", "b", 100)), "without a change")):
            with self.subTest(words):
                self.assertIn(words, " ".join(self.judged(*journal)["Problems"]))

    def test_a_line_that_was_cut_off_is_left_out(self):
        text = json.dumps(asked()) + '\n{"Event": "do\n' + json.dumps(at("open", "b", 90)) + '\n{"Event": "dr'
        self.assertEqual(["asked", "open"], [entry["Event"] for entry in crashes.entries(text)])


if __name__ == "__main__":
    unittest.main()
