# Timed saves for the native dungeon: design for owner approval, 2026-12-22

**Status: proposal. No game code has been written.** The rule changes in section 8 apply only after the owner approves the final wording. It follows the [speed investigation](Speed-Investigation-2026-12-22.md) and covers its option 1 (part A) and option 3 (part B) together.

**Owner direction, 2026-12-22:** this is a game first. Losing a few seconds of automatic adventurer activity in a crash is acceptable. Corrupting a save or losing a player's own action is not.

**Authority:** [Spec 17](../../../Docs/17%20-%20Save_State_Offline_Simulation_and_Time_Handling.md) section 4 ("Saves occur on fixed intervals and key actions"), the bounded rollback policy of 2026-10-24, and Development Rule 10. No spec asks for a save at every event. That came from the native path's own numbering and registry text.

## 1. The design in short

1. The dungeon runs in memory, away from the main thread, so the screen never waits for it.
2. Every 5 seconds the game saves **the whole dungeon as one complete save**, also in the background.
3. A player action, pause or quit saves immediately.
4. Before a new save replaces the old one, the game reloads it from its bytes, checks that it equals the running dungeon, and runs the same check that opening it would run.
5. After a crash, the player gets the last complete save. Everything after it is gone together: movement, combat, finished runs and their rewards.

**Part A follows from this.** Every save is now a root, so record files are checked when a save opens and once per save. Nothing checks them at events any more.

**The biggest simplification:** a save holds the finished state, not a history to replay. So the game no longer needs to replay history to open a save, or to prove a root.

## 2. Results against the targets

A throwaway prototype ran the real simulation and the real save format in a Windows release player on the reference PC. Dungeons ran in real time for 60 s, with a stand-in player action every 7 s that also saved.

| | Early | Typical, two floors | Full, storage at the cap |
| --- | --- | --- | --- |
| Share of real time, today | 146% | 182% | 443% |
| **Share of real time, 5 s saves** | **10%** (target 25%) | **15%** (target 25%) | **25%** (target 50%) |
| of which simulation / saving | 6.5 / 3.9 | 9.5 / 5.0 | 15.3 / 9.9 |
| **Longest delay to the main thread** | **1.8 ms** | **1.5 ms** | **2.6 ms** |
| Time for one background save, median / longest | 149 / 170 ms | 188 / 207 ms | 364 / 418 ms |
| Player action saved and confirmed, median / longest | 145 / 159 ms | 185 / 197 ms | 352 / 366 ms |
| Opening the save | 0.09 s | 0.14 s | 0.31 s |
| Opening it today, after 30 to 60 s of play | 4.8 s | 9.1 s | 11.7 s |

"Share of real time" is work on one processor core. The PC has several, and the main thread does almost none of it.

**Intervals compared**

| Interval | Early | Typical | Full | Most play lost in a crash |
| --- | --- | --- | --- | --- |
| 2 s | 14% | 19% | 36% | about 2.5 s |
| **5 s (proposed)** | **10%** | **15%** | **25%** | about 5.5 s |
| 10 s | 9% | 12% | 20% | about 10.5 s |

**Same gameplay at every interval: proved in the prototype.** For each dungeon the same play ran through today's published path, and through the new path with a save and reload every 2, 5 and 10 s. The complete final states were identical in all cases. This covered 60 s of play (30 s for the full dungeon) with automatic visitors. Player building actions between saves were not part of this proof and are in the tests in section 7.

**Why simulation must leave the main thread too.** With only saving in the background, the full dungeon still froze 24 to 29 frames per minute. One adventurer decision can take up to 81 ms there, and a frame at 30 FPS has 33 ms.

### What is not proved

- **30 FPS with drawing.** The prototype drew nothing. It shows that simulation and saving leave the main thread free. The full frame rate must be measured in the real game.
- **Phones.** Spec 36 targets low-end phones. Nothing was measured there. If a phone's core were five times slower than this PC's, typical play would need about 70% and miss the target.
- **Five floors.** The native game stops at two. Scaling the two-floor figures by 2.5 gives:

| Five floors, estimate | 5 s | 10 s | Target |
| --- | --- | --- | --- |
| Typical | about 36% | about 30% | 25%: **missed** |
| Full | about 63% | about 50% | 50%: **missed, or borderline at 10 s** |

At five floors the screen should still not freeze, because the work stays off the main thread. A save would take about 0.5 to 1 s, and so would confirming a player action. Meeting the percentages would take some of the following, all in Milestone 4:
- a longer interval for large dungeons (configuration only)
- cheaper adventurer decisions, which are the slowest single events
- saving only the floors that changed. This is already a public-release blocker.

## 3. How it works

**Two background threads.** One owns the running dungeon. The other builds and writes saves from a copy, which takes at most 3.1 ms to make. The main thread only reads finished, unchangeable pictures of the dungeon. The project has no background threads today, so this is new and the main technical risk (section 10).

**Automatic play.** Each step advances the dungeon to the current time. Each event works on a copy, so a failing event leaves the last good state in place. Today's second execution of every event is removed.

**A save writes files in this order:**

| Step | If the game crashes here, reopening gives |
| --- | --- |
| 1. Build the save, reload it from its bytes, compare it with the running dungeon, and run the opening check | Old save |
| 2. Write new record files under temporary names, then rename them | Old save |
| 3. Read every record this save uses once. Rewrite a damaged one from memory | Old save |
| 4. Write the document under a temporary name and read it back | Old save |
| 5. Write the pending receipt | Old save |
| 6. **Replace the document in one atomic step** | **New save** |
| 7. Finish the receipt. Delete records that neither this save nor the previous one uses | New save |

There is one switch, at step 6. Before it the player has the whole old save, after it the whole new one. A run and its rewards are in the same document, so they appear or roll back together and cannot be counted twice.

**Player actions.** The game finishes any save in progress, applies the action to a copy and saves it. Only then does it show the action as done. If the save fails, the action did not happen and the player is told. The screen stays responsive, but adventurers stand still while the action saves (0.15 to 0.35 s). An unfinished construction draft keeps its own existing file.

**Pause and quit.** The dungeon stops, and the game waits for the save to finish.

**When saving fails.** Play continues and the game retries. If unsaved play reaches its limit, the dungeon stops with a clear message and a retry button. This keeps item 3 of the 2026-10-24 policy.

**When the PC cannot keep up.** The dungeon runs slower. It never builds up a growing backlog.

**Time after a crash.** The saved time is the time of the last save. The gap until reopening counts as absence under the existing offline rules. No second is counted twice.

**Save format.** The bytes do not change: it is still `fine.root.occupied.v2`, with an empty history. One validity rule changes: a root may now also move time forward. No native save exists, so nothing needs converting.

**Before the first floor is built** there is no dungeon to run. Those few steps keep today's path.

**Schema 23 is untouched**, including its H1 save code. The current production game keeps saving as it does now.

## 4. Settings

All are in one new validated file, `Assets/_Project/Data/Production/Save/timed_save.json`.

| Setting | Default | Allowed | Effect |
| --- | --- | --- | --- |
| `SaveIntervals`: list of `MinimumActiveFloors` and `Seconds` | one row: 1 floor, 5 s | 1 to 8 rows, 1 to 60 s | Time between automatic saves. The last row that fits the dungeon applies |
| `StepMilliseconds` | 33 | 16 to 250 | How often the dungeon advances |
| `PanelRefreshMilliseconds` | 250 | 33 to 2,000 | How often numbers such as mana refresh |
| `MaximumLagMilliseconds` | 2,000 | 250 to 10,000 | How far the dungeon may fall behind before it runs slower instead |
| `SaveRetrySeconds` | 2 | 1 to 60 | Wait before retrying a failed save |
| `MaximumUnsavedSeconds` | 30 | 10 to 300, and at least twice the longest interval | Unsaved play allowed while saves fail, before the dungeon stops |
| `QuitWaitSeconds` | 10 | 2 to 60 | Longest wait for the last save when quitting |

- **Interval by dungeon size is simple**, so it is included: one table lookup, with one row by default.
- **No code, format or migration is needed to change a value.** None is written to a save or is part of any identity or rules hash, so existing saves and open layout drafts keep working.
- **The existing `activeSaveIntervalSeconds` cannot be used.** Its file is part of the rules hash, so changing it would break existing saves.
- **An invalid value is refused, not replaced by a default**, with the reason `save.timed.settings.invalid`. A missing file gives `save.timed.settings.missing`.
- **The old root threshold is removed.** `retention.occupied.v1` (48 inputs or 12,288 bytes) has no use when every save is a root. It sits inside the rules hash. Removing it is free now, but not once players have native saves.

**Fixed on purpose, not settings:**
- Player actions, pause and quit always save immediately.
- An action is shown as done only after it is saved.
- A new save replaces the old one only after it reloads correctly.
- Everything since the last save rolls back together.
- An unreadable save is refused with its files kept, never reset silently.

## 5. Every check made while saving

Today's cost is for the typical dungeon, in ms per second of play, rounded. The new cost is ms per save, once every 5 s, off the main thread.

| Check today | Harm to the player that it prevents | Cost today | Proposal | New cost |
| --- | --- | --- | --- | --- |
| Run every event twice and compare | A save that cannot be replayed. No longer possible: saves are not replayed | 72 | **Remove from play.** Keep as an automated test | 0 |
| Copy the dungeon before each event | A failed event leaving a half-changed dungeon | 5 | **Keep** | 5 per second |
| Read and check all record files, about 13 times | A save whose files are damaged or missing | 580 | **Reduce** to once per save and once at open | about 8 |
| Full rules check of the document at each readback | Replacing a good save with one the game then refuses | 280 | **Reduce** to once per save, before replacing | 19 |
| Build and encode the save at every event | None at that rate | 130 | **Reduce** to once per save | 44 |
| Verify a root by replaying all play since the last | A root that differs from the real dungeon | 220 | **Replace** with: reload the save and compare | 86 |
| Capture both root copies again and compare the bytes | Nothing that the reload does not already catch | in the line above | **Remove** | 0 |
| Read the document 17 times | A failed write | 70 | **Reduce** to one readback, plus one check that the old file is unchanged | about 2 |
| Write a second copy of the old document first | A bad replacement. The new save is now checked before replacing | 3 | **Remove** | 0 |
| Check the drive and folder 10 times | Writing to an unsupported or redirected folder | 120 | **Reduce** to once at open and once per save | about 2 |
| Check file paths outside the store, 46 times | Same as above | 27 | **Reduce** to once per file at open | about 1 |
| H1 receipt | Accepting a document that the game did not finish writing, or a mixed copy of files | 40 | **Keep.** Small cost, and it settles an interrupted save | about 5 |
| Check that no other game has the save open | Two copies of the game overwriting each other | about 0 | **Keep** | about 0 |
| Rebuild the session and all screens' data after every event | None | 190 | **Reduce** to `PanelRefreshMilliseconds` | not a save cost |

The reload and compare step protects the player most. It runs at every save, where today the full proof runs only about every 45 s.

## 6. What the player gives up

- **Up to about 5.5 s of automatic play after a crash:** the interval, plus the save in progress. If saves were already failing, up to 30 s.
- **A run result shown just before a crash can disappear.** I propose showing results at once and not waiting for the save.
- **Closing the game by force can undo a few seconds of bad luck**, such as a lost monster. Spec 17 also says that save scumming is prevented. The player's own actions cannot be undone this way.
- **Detailed playback of finished runs is not available in native play.** Reports and Analysis stay. The 2026-12-16 decisions already accept this limitation and plan to remove player-facing replay.

## 7. Tests

- The same play at 2, 5 and 10 s, with reloads, gives identical results in the early, typical and full dungeons.
- A crash at each step of section 3 leaves exactly the old or the new save. This includes a run that finishes between two saves: its rewards are there once or not at all.
- An action, pause or quit saves immediately. An action whose save fails did not happen.
- Each invalid setting is refused with its reason, and changing any setting changes no save byte, identity or rules hash. An existing save and an open layout draft still open.
- A damaged record is found, and rewritten from memory during play.
- A save that would not reopen never replaces the old one.
- Repeated save failures stop play at the limit, and retry works.
- Every event run twice still matches (moved out of play, kept as a test).
- The two inactive-path guards pass unchanged.
- Speed is measured again in the Windows player against the targets. Pass limits need the owner's approval first.

## 8. Rule changes, for the owner's approval

Nothing below applies until the owner approves this wording.

| Where | Today | Proposed |
| --- | --- | --- |
| [Native registry](../../../Docs/planning/decisions/phase-8-fine-native-registry.md), prohibitions | "The prohibitions remain in force: arbitrary snapshots, approximate checkpoints, unverified runtime restoration, H2, and live foreground capabilities recreated from disk." | "The prohibitions remain in force: approximate checkpoints, unverified runtime restoration, and live foreground capabilities recreated from disk. Timed complete-state saves are authorized for the native path under *Timed saves*." |
| Registry, independent causal verification | A fresh validator replays the committed predecessor, and a second restores the candidate | "Before a save replaces the committed one, a fresh instance restores the candidate from its bytes. Its complete state must equal the running dungeon exactly, and the document must pass the same validation as opening it. No replay of the predecessor is required." |
| Registry, existing H1 authority | A root preserves the exact confirmed identity and horizons of its predecessor | "A root may also advance the confirmed state, horizons and wall boundary. None of them may move backwards." |
| Registry, equivalent future execution and exact restoration | Required | Unchanged |
| Registry, retention threshold | `retention.occupied.v1`: 48 inputs or 12,288 bytes | "Retired. Every timed save is a root." |
| Registry, concurrent lineage protocol | Verify, catch up, compare and swap | "One writer per open save. A save is built from one consistent copy of the running dungeon." |
| Registry, authority condition 4, and [revision 3](Root-Format-Design-Revision-3-2026-12-18.md) section 4 | Every validation of bytes read from disk resolves every record from disk | "Every record is resolved from disk when a save opens, and once per save before the document is replaced." |
| Registry, new section *Timed saves* | None | "Automatic dungeon activity is saved together at a configured interval. Player actions, pause and quit save immediately, and an action is acknowledged only after its save. After an unexpected end, everything since the last save rolls back together. The interval and related settings are configuration and never part of a save, an identity or a rules hash." |
| Bounded rollback policy, 2026-10-24, item 1 | "confirmed construction, resources, research transactions, settlements and rewards never lose durability or duplicate" | Add: "For the native path, *confirmed* means contained in the last completed save. Finished automatic runs and their rewards may roll back with the rest of the unsaved interval. Player actions are always confirmed before they are acknowledged." |
| [Hybrid persistence proposal](../../../Docs/planning/living-dungeon-hybrid-persistence-proposal.md), section 12 | Proposed: any settlement or permanent effect is a mandatory save point | "Not adopted for the native path." |
| [Development Rule 10](../../development/codex-development-rules.md) | "H2 hybrid persistence is paused." | "H2 hybrid persistence is paused for schema 23. The native path uses timed saves." |
| [Spec 28](../../../Docs/28%20-%20Save_Data_Model_Versioning_and_Migration.md), 5.1 | "Interval: every 30 seconds during active play." | "Interval: configured, default 5 seconds during active native play." |
| Other notes that H2 is paused, and the [H2 eligibility amendment](../../../Docs/planning/h2-eligibility-amendment.md) | Apply to all play | One dated note in the decision log: they apply to schema 23 only |

Spec 17 section 4 and Spec 28 section 5.2 (key actions always save) need no change.

## 9. Scope and effort

**In this PR (inactive):**
1. The settings file and its checks.
2. The new save: build, reload, compare, write, and the relaxed receipt rule.
3. The background dungeon and saver, including immediate saves and failure handling.
4. Removal of code that is no longer needed: saving at every event, root verification by replay and its catch-up logic, and the root threshold.
5. Tests, rule text, speed measurement, and an impacted stage.

**Moves to activation PR 2:** connecting the game's real pause and quit events, the player messages, owner play testing with a forced crash, and the Windows shutdown hang (already there).

**Suggested for PR 2: keep the previous save as a fallback.** If the newest save is ever damaged on disk, today's rule refuses it and the player is stuck. The game could instead offer the one from a few seconds earlier. The records are kept anyway, so this adds one small file.

**Stays in Milestone 4 or later:** five-floor targets, saving by floor, phones.

**Effort:** about one to two working days for me, judged by the pace of steps 7 to 10. Most of it is Unity test time, not writing. The independent design check and code review come on top. The review packet should wait for this change, because it replaces code that the review would otherwise cover.

## 10. Risks

| Risk | How it is handled |
| --- | --- |
| First use of background threads in this project | Only one thread ever changes the dungeon. Others get finished copies. One shared cache (`FineExactRuntime`) is not safe for this and must be fixed |
| The same bug in both writing and reading would pass the reload check | The comparison is against the running dungeon, field by field, not against another file |
| A wrong game rule result would be saved as it is | True today too: running an event twice repeats the same rule. Tests cover the rules |
| The inactive-path guards may see the new code as a new caller | The code stays inside the native path. If a guard would need a change, I stop and ask |
| The prototype is not the final code | Targets are measured again on the real code |

## 11. Method

- **Prototype source**, published as text and not part of the game: [Timed-Save-Prototype.cs.txt](Timed-Save-Prototype.cs.txt) and [Timed-Save-Prototype-Core.cs.txt](Timed-Save-Prototype-Core.cs.txt). It lived only in a throwaway copy of `66adb81b`.
- **It includes** copying before each event, reload, comparison, the opening check, one read of every record, and real write-through file writes with an atomic replace.
- **It leaves out** the real receipt contents (a file of the same size is written), refreshing the screens' data, drawing, and handling failed saves.
- **Machine:** the reference PC (i7-12700KF, NVMe SSD), Unity 6000.3.2f1, Mono, release build. One run per setting. An earlier full set without the opening check and record read gave 9%, 14% and 22% at 5 s.
- **Costs in section 5** are derived from the [speed investigation](Speed-Investigation-2026-12-22.md). New costs marked "about" are estimates; the others are prototype medians.

## 12. Decisions for the owner

1. Approve this design, with 5 s as the default interval.
2. Approve the wording in section 8.
3. Confirm that run results may be shown before they are saved (section 6).
4. Confirm that detailed playback of finished runs is unavailable in native play (section 6).
5. Decide whether PR 2 should keep the previous save as a fallback (section 9).

After approval, the design review chat checks this document before any code is written.
