"""Measures the native Windows preview and compares it with the approved speed limits (native_speed_limits.json).

check_native_speed.py run <exe> <save folder or "new"> <new output folder> --dungeon typical|full [--memory]
check_native_speed.py judge <output folder> --dungeon typical|full

It opens a window. Run it only while nobody uses the PC. The program plays a copy of the dungeon under the names of its speed
check, so the dungeon of the preview stays as it is. With --memory it plays through the warm-up and the time of the growth limit.
"""
import argparse, ctypes, json, os, shutil, statistics, subprocess, sys, time
from pathlib import Path

LIMITS = Path(__file__).with_name("native_speed_limits.json")
SAVE, CHECK = "preview_save.json", "preview_speed_check.json"
REPORT = "preview_speed_check.report.json"
PARTS = ("", ".fine-input.receipt", ".fine-records")


def growth(samples, limit):
    """Private memory after the warm-up and at the end, in MB. None if the run was too short to say."""
    start = samples[0]["Seconds"] + limit["WarmUpMinutes"] * 60
    end = start + limit["Minutes"] * 60
    width = limit["AverageOverSeconds"]
    first = [s["PrivateMB"] for s in samples if start <= s["Seconds"] < start + width]
    last = [s["PrivateMB"] for s in samples if end - width <= s["Seconds"] < end]
    if not first or not last or samples[-1]["Seconds"] < end - width / 2:
        return None
    return statistics.median(last) - statistics.median(first)


def judge(limits, report, samples, gone_ms, dungeon):
    """Every limit with its measured value. A value that is missing does not pass."""
    changes = report.get("SavedChanges") or []
    building = [c["WaitMs"] for c in changes if c["Building"]]
    played = samples[10:-4] or samples
    cpu = [(b["CpuSeconds"] - a["CpuSeconds"]) / (b["Seconds"] - a["Seconds"]) * 100
           for a, b in zip(played, played[1:]) if b["Seconds"] > a["Seconds"]]
    most = lambda name, value, limit: {"Limit": name, "Measured": value, "AtMost": limit, "Passed": value is not None and value <= limit}
    rows = [
        {"Limit": "Frames per second", "Measured": report["FramesPerSecond"], "AtLeast": limits["FramesPerSecondAtLeast"],
         "Passed": report["FramesPerSecond"] >= limits["FramesPerSecondAtLeast"]},
        most("Longest still picture, ms", report["LongestFrameMs"], limits["LongestFrameMs"]),
        most("Longest still picture during a save, ms", max((c["LongestFrameMs"] for c in changes), default=None), limits["LongestFrameDuringSaveMs"]),
        most("Usual wait after a building change, ms", statistics.median(building) if building else None, limits["UsualBuildingWaitMs"][dungeon]),
        most("Longest wait after any change, ms", report["LongestActionWaitMs"], limits["LongestWaitMs"]),
        most("Opening, ms", report["OpeningMs"], limits["OpeningMs"]),
        most("Everything saved after closing, ms", report["ClosingMs"], limits["SavedAfterClosingMs"]),
        most("Program gone after closing, ms", gone_ms, limits["GoneAfterClosingMs"]),
        most("Memory in use, MB", max(s["WorkingSetMB"] for s in samples), limits["WorkingSetMB"]),
        most("Usual load, percent of one core", statistics.median(cpu) if cpu else None, limits["UsualPercentOfOneCore"]),
    ]
    grown = growth(samples, limits["MemoryGrowth"])
    if grown is not None:
        rows.append(most(f"Memory growth in {limits['MemoryGrowth']['Minutes']} minutes, MB", grown, limits["MemoryGrowth"]["MB"]))
    return rows


def sampler(handle):
    from ctypes import wintypes

    class Counters(ctypes.Structure):
        _fields_ = [("cb", wintypes.DWORD), ("faults", wintypes.DWORD)] + [(n, ctypes.c_size_t) for n in (
            "peak", "working", "a", "b", "c", "d", "pagefile", "peakpagefile", "private")]

    kernel, api = ctypes.WinDLL("kernel32"), ctypes.WinDLL("psapi")
    kernel.GetProcessTimes.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(ctypes.c_ulonglong)] * 4
    api.GetProcessMemoryInfo.argtypes = [wintypes.HANDLE, ctypes.POINTER(Counters), wintypes.DWORD]
    began = time.time()

    def sample():
        times, memory = [ctypes.c_ulonglong() for _ in range(4)], Counters()
        memory.cb = ctypes.sizeof(memory)
        kernel.GetProcessTimes(handle, *map(ctypes.byref, times))
        api.GetProcessMemoryInfo(handle, ctypes.byref(memory), memory.cb)
        return {"Seconds": time.time() - began, "CpuSeconds": (times[2].value + times[3].value) / 1e7,
                "WorkingSetMB": memory.working / 2**20, "PrivateMB": memory.private / 2**20}
    return sample


def run(exe, source, out, dungeon, memory):
    limits = json.loads(LIMITS.read_text(encoding="utf-8"))
    folder = Path(os.environ["USERPROFILE"]) / "AppData/LocalLow/gdg3417/Dungeon Lord Preview"
    folder.mkdir(parents=True, exist_ok=True)
    if list(folder.glob("preview_speed_check*")):
        sys.exit("Files of an earlier speed check are still there: " + str(folder))
    out.mkdir(parents=True)
    if source != "new":
        for part in PARTS:
            item = Path(source) / (SAVE + part)
            if item.is_dir():
                shutil.copytree(item, folder / (CHECK + part))
            elif item.exists():
                shutil.copy2(item, folder / (CHECK + part))
    grow = limits["MemoryGrowth"]
    command = [str(exe), "-speedCheck", "-logFile", str(out / "player.log"), "-screen-fullscreen", "0", "-screen-width", "1600", "-screen-height", "900"]
    longest = 600
    if memory:
        seconds = (grow["WarmUpMinutes"] + grow["Minutes"] + 1) * 60
        command += ["-speedCheckSeconds", str(seconds)]
        longest += seconds
    program = subprocess.Popen(command)
    sample, samples = sampler(int(program._handle)), []
    while program.poll() is None and (not samples or samples[-1]["Seconds"] < longest):
        samples.append(sample())
        time.sleep(1 if not (folder / REPORT).exists() else 0.05)
    ended = time.time()
    if program.poll() is None:
        program.kill()  # Our own program, and only this one.
        program.wait()
        print("The program did not end and was stopped.")
        ended = None
    report = folder / REPORT
    gone = (ended - report.stat().st_mtime) * 1000 if ended and report.exists() else None
    for item in list(folder.glob("preview_speed_check*")):
        shutil.move(str(item), str(out / item.name))
    samples = [s for s in samples if s["WorkingSetMB"] > 1]
    (out / "samples.json").write_text(json.dumps({"GoneMs": gone, "Samples": samples}), encoding="utf-8")
    return show(out, dungeon)


def show(out, dungeon):
    limits = json.loads(LIMITS.read_text(encoding="utf-8"))
    report = json.loads((out / REPORT).read_text(encoding="utf-8"))
    taken = json.loads((out / "samples.json").read_text(encoding="utf-8"))
    rows = judge(limits, report, taken["Samples"], taken["GoneMs"], dungeon)
    (out / "speed-limits.json").write_text(json.dumps(rows, indent=1), encoding="utf-8")
    for row in rows:
        value = "missing" if row["Measured"] is None else f"{row['Measured']:.1f}"
        print("ok  " if row["Passed"] else "OVER", row["Limit"], value, "limit", row.get("AtMost", row.get("AtLeast")))
    longest = max(report.get("SavedChanges") or [], key=lambda change: change["WaitMs"], default=None)
    if longest and "Save" in longest:
        print("     Longest wait saved at", longest["SavedAt"], "UTC:", longest["Save"])
    return 0 if report["Result"] == "Done" and all(row["Passed"] for row in rows) else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=("run", "judge"))
    parser.add_argument("paths", nargs="+")
    parser.add_argument("--dungeon", choices=("typical", "full"), required=True)
    parser.add_argument("--memory", action="store_true")
    given = parser.parse_args()
    if given.mode == "judge":
        sys.exit(show(Path(given.paths[0]), given.dungeon))
    sys.exit(run(Path(given.paths[0]), given.paths[1], Path(given.paths[2]), given.dungeon, given.memory))
