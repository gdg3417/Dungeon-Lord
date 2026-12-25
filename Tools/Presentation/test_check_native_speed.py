import copy, json, unittest

import check_native_speed as speed

LIMITS = json.loads(speed.LIMITS.read_text(encoding="utf-8"))


def report():
    return {"FramesPerSecond": 59.5, "LongestFrameMs": 90, "LongestActionWaitMs": 800, "OpeningMs": 5000, "ClosingMs": 400,
            "SavedChanges": [{"Building": True, "WaitMs": 500, "LongestFrameMs": 60}, {"Building": False, "WaitMs": 300, "LongestFrameMs": 40}]}


def samples(minutes=1, grows=0.0):
    count = int(minutes * 60) + 1
    return [{"Seconds": float(i), "CpuSeconds": i * 0.4, "WorkingSetMB": 700.0, "PrivateMB": 900.0 + grows * i / 1800} for i in range(count)]


class SpeedLimits(unittest.TestCase):
    def rows(self, changed=None, taken=None, gone=2500, dungeon="typical"):
        values = report()
        values.update(changed or {})
        return {row["Limit"]: row["Passed"] for row in speed.judge(LIMITS, values, taken or samples(), gone, dungeon)}

    def test_good_values_pass(self):
        self.assertTrue(all(self.rows().values()))

    def test_every_limit_can_fail(self):
        for changed in ({"FramesPerSecond": 54}, {"LongestFrameMs": 201}, {"LongestActionWaitMs": 1501}, {"OpeningMs": 10001}, {"ClosingMs": 1501}):
            self.assertEqual(list(self.rows(changed).values()).count(False), 1, changed)
        self.assertEqual(list(self.rows(gone=5001).values()).count(False), 1)
        slow = copy.deepcopy(report()["SavedChanges"])
        slow[0].update(WaitMs=900, LongestFrameMs=151)
        self.assertEqual(list(self.rows({"SavedChanges": slow}).values()).count(False), 2)
        self.assertEqual(list(self.rows({"SavedChanges": slow}, dungeon="full").values()).count(False), 1)
        heavy = [dict(s, WorkingSetMB=1001.0, CpuSeconds=s["Seconds"] * 1.2) for s in samples()]
        self.assertEqual(list(self.rows(taken=heavy).values()).count(False), 2)

    def test_a_missing_value_does_not_pass(self):
        self.assertFalse(self.rows(gone=None)["Program gone after closing, ms"])
        self.assertFalse(self.rows({"SavedChanges": []})["Usual wait after a building change, ms"])

    def test_memory_growth_needs_the_whole_time(self):
        name = "Memory growth in 30 minutes, MB"
        self.assertNotIn(name, self.rows(taken=samples(20)))
        self.assertTrue(self.rows(taken=samples(36, grows=40))[name])
        self.assertFalse(self.rows(taken=samples(36, grows=60))[name])

    def test_growth_during_the_warm_up_does_not_count(self):
        warm = [dict(s, PrivateMB=900.0 if s["Seconds"] >= 300 else 400.0) for s in samples(36)]
        self.assertEqual(speed.growth(warm, LIMITS["MemoryGrowth"]), 0)


if __name__ == "__main__":
    unittest.main()
