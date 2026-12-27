"""Ends the native test program by force while it saves building changes, and checks what is there afterwards.

check_native_crashes.py run <exe> <save folder of its product> <new output folder> [--ends 60]

The program (started with -crashCheck) writes down every change before it saves it, and at every start what is really there.
A change must be there completely or not at all, one that was reported as saved must be there, and no mana may be lost or
doubled. The draft must not offer a saved change again, and an unsaved one must still be in it. The program has its own
product name and save. It runs without a window.
"""
import argparse, json, random, shutil, subprocess, sys, time
from pathlib import Path

SETTINGS = Path(__file__).resolve().parents[2] / "Assets/_Project/Data/Bootstrap/native_preview.json"
NORMAL_PRODUCT = "Dungeon Lord"


def entries(text):
    """The complete lines of the journal. The last one can be cut off when the program ended while it was written."""
    found = []
    for line in text.split("\n")[:-1]:
        try:
            found.append(json.loads(line))
        except json.JSONDecodeError:
            pass
    return found


def judge(journal, tolerance=0.25):
    """One result for every start after an end by force: what the last change before it became."""
    results = []
    for index, entry in enumerate(journal):
        if entry["Event"] != "open" or index == 0:
            continue
        before = journal[index - 1]
        asked = next((e for e in reversed(journal[:index]) if e["Event"] == "asked"), None)
        problems = []
        if before["Event"] in ("asked", "done") and asked is not None:
            price = asked["NextMana"] - asked["Mana"]
            there = entry["State"] == asked["Next"]
            not_there = entry["State"] == asked["State"]
            if not there and not not_there:
                problems.append("neither completely there nor completely missing")
            if before["Event"] == "done" and not there:
                problems.append("reported as saved, but not there")
            expected = asked["NextMana"] if there else asked["Mana"]
            # Between the note and the last save the dungeon earns and spends a little. A price is much more than that.
            if abs(price) > 1 and abs(entry["Mana"] - expected) > abs(price) * tolerance:
                problems.append(f"mana {entry['Mana']} instead of about {expected}")
            draft = next((e["Draft"] for e in journal[index + 1:index + 2] if e["Event"] == "draft"), None)
            if draft is None:
                problems.append("the draft was not looked at")
            elif there and draft == "usable":
                problems.append("saved, and offered once more")
            elif not_there and draft != "usable":
                problems.append("not saved, and the draft is " + draft)
            outcome = "there" if there else "not there" if not_there else "damaged"
            results.append({"Kind": asked["Kind"], "Reported": before["Event"] == "done", "Outcome": outcome, "Price": round(-price, 3) + 0.0,
                            "ManaDifference": round(entry["Mana"] - expected, 3), "Problems": problems})
        else:
            if entry["State"] != before["State"]:
                problems.append("changed without a change")
            results.append({"Kind": before["Event"], "Reported": True, "Outcome": "unchanged" if not problems else "damaged",
                            "Price": 0, "ManaDifference": round(entry["Mana"] - before["Mana"], 3), "Problems": problems})
    return results


def run(options):
    settings = json.loads(SETTINGS.read_text(encoding="utf-8"))["CrashCheck"]
    exe, folder, out = Path(options.exe), Path(options.folder), Path(options.output)
    if folder.name.strip().lower() == NORMAL_PRODUCT.lower() or exe.stem.strip().lower() == NORMAL_PRODUCT.lower():
        sys.exit("Never with the product name of the normal game.")
    out.mkdir(parents=True)
    save, name = folder / settings["SaveFileName"], settings["JournalFileName"]
    own = lambda: [p for p in folder.glob("*") if p.name.startswith(save.name) or p.name == name] if folder.exists() else []
    if own():
        sys.exit("There is an earlier dungeon of this check in " + str(folder))
    chance = random.Random(options.seed)
    ends, results, dungeon, delays = [], [], 0, []

    def finish():
        nonlocal dungeon
        target = out / f"dungeon-{dungeon:02d}"
        target.mkdir()
        results.extend(judge(entries((folder / name).read_text(encoding="utf-8"))))
        for path in own():
            shutil.move(str(path), str(target / path.name))
        dungeon += 1

    def close():  # The last end of a dungeon is checked too.
        process = start()
        wait(process, count(), ("draft",))
        process.kill(); process.wait()
        finish()

    def start():
        return subprocess.Popen([str(exe), "-crashCheck", "-batchmode", "-nographics", "-logFile", str(out / "player.log")])

    def wait(process, seen, events):
        until = time.monotonic() + options.patience
        while time.monotonic() < until and process.poll() is None:
            now = entries((folder / name).read_text(encoding="utf-8")) if (folder / name).exists() else []
            for index in range(seen, len(now)):
                if now[index]["Event"] in events:
                    return now[index], index + 1
            time.sleep(.002)
        process.kill(); process.wait()
        sys.exit(f"The program did not answer. Ended with {process.returncode}. See {out / 'player.log'}")

    count = lambda: len(entries((folder / name).read_text(encoding="utf-8"))) if (folder / name).exists() else 0
    # How long a change takes here, from the note before it until it is reported as saved.
    process = start()
    seen, needed = 0, []
    while len(needed) < 4:
        _, seen = wait(process, seen, ("asked",))
        asked = time.monotonic()
        _, seen = wait(process, seen, ("done",))
        needed.append((time.monotonic() - asked) * 1000)
    process.kill(); process.wait()
    finish()
    # From the request to just after the end of the save, evenly, in a random order.
    span = max(needed) * 1.15
    delays = [span * n / max(1, options.ends - 1) for n in range(options.ends)]
    chance.shuffle(delays)
    while len(ends) < options.ends:
        if own() and len(ends) % options.per_dungeon == 0:
            close()
        seen = count()
        process = start()
        _, seen = wait(process, seen, ("open",))
        entry, seen = wait(process, seen, ("asked", "full"))
        if entry["Event"] == "full":
            process.kill(); process.wait()
            finish()
            continue
        delay = delays[len(ends)]
        time.sleep(delay / 1000)
        process.kill(); process.wait()
        halfway = sorted(p.name[len(save.name):] for p in own() if p.name.endswith((".pending", ".prepare", ".candidate", ".rollback")))
        store = folder / (save.name + ".fine-records")
        halfway += ["a record"] * any(len(p.name) != 64 and p.name != ".lock" and "lock" not in p.name for p in store.glob("*"))
        ends.append({"DelayMs": round(delay, 1), "Kind": entry["Kind"], "InTheMiddleOfWriting": halfway})
    if own():
        close()
    summary = {"Ends": len(ends), "ChangeTakesMs": [round(n) for n in needed], "Dungeons": dungeon, "Checked": len(results), "InTheMiddleOfWriting": sum(bool(e["InTheMiddleOfWriting"]) for e in ends),
               "Outcomes": {o: sum(r["Outcome"] == o for r in results) for o in sorted({r["Outcome"] for r in results})},
               "ReportedAndThere": sum(r["Reported"] and r["Outcome"] == "there" for r in results),
               "NotReportedButThere": sum(not r["Reported"] and r["Outcome"] == "there" for r in results),
               "LargestManaDifference": max((abs(r["ManaDifference"]) for r in results), default=0),
               "Prices": sorted({r["Price"] for r in results}), "Kinds": {k: sum(r["Kind"] == k for r in results) for k in sorted({r["Kind"] for r in results})},
               "Problems": [r for r in results if r["Problems"]]}
    (out / "result.json").write_text(json.dumps({"Summary": summary, "Ends": ends, "Results": results}, indent=1), encoding="utf-8")
    print(json.dumps(summary, indent=1))
    return 1 if summary["Problems"] or len(ends) != options.ends else 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    commands = parser.add_subparsers(dest="command", required=True)
    command = commands.add_parser("run")
    command.add_argument("exe"); command.add_argument("folder"); command.add_argument("output")
    command.add_argument("--ends", type=int, default=60)
    command.add_argument("--per-dungeon", type=int, default=4, help="a new dungeon has the most expensive changes")
    command.add_argument("--patience", type=float, default=90)
    command.add_argument("--seed", type=int, default=1)
    sys.exit(run(parser.parse_args()))
