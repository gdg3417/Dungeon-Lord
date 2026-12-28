# Timed saves for the native dungeon: design, 2026-12-22

**Status: approved by the owner on 2026-12-22, with the corrections M1 to M9 and suggestions S1 to S4 of the [independent check](Timed-Save-Design-Check-2026-12-22.md).** This text includes them. The version that was checked is in commit `7cfa91c5`. The design follows the [speed investigation](Speed-Investigation-2026-12-22.md) and covers its option 1 (part A) and option 3 (part B) together.

**Owner direction, 2026-12-22:** this is a game first. Losing a few seconds of automatic adventurer activity in a crash is acceptable. Corrupting a save or losing a player's own action is not.

**Authority:** [Spec 17](../../../Docs/17%20-%20Save_State_Offline_Simulation_and_Time_Handling.md) section 4 ("Saves occur on fixed intervals and key actions"), the bounded rollback policy of 2026-10-24, and Development Rule 10. No spec asks for a save at every event. That came from the native path's own numbering and registry text.

## 0. Corrections and owner answers

| Item | What changed | Where |
| --- | --- | --- |
| M1 | The pending receipt is written before the staged document, and must follow the current one | 3.2 |
| M2 | Three save results, not two: done, failed, unknown | 3.3 |
| M3 | A damaged record is replaced from memory. No quarantine in that case | 3.2, 8 |
| M4 | An open draft is tied to the layout and placed content, not to the bytes of the save | 3.4 |
| M5 | One owner for every saved value, and a watcher on the main thread | 3.1, 3.5, 10 |
| M6 | A clock change never blocks a save. Dropped time is gone | 3.6 |
| M7 | The rule changes that were missing | 8 |
| M8 | A threaded equality test, an honest action time, and more failure tests | 2, 7 |
| M9 | The contract for the previous-save fallback, required in PR 2 before activation | 9.1 |
| S1 | A player action cancels an automatic save that has written nothing yet | 3.3 |
| S2 | Waiting actions share one save. It stayed simple, so it is included | 3.3 |
| S3 | A failed action save is retried at once before the player is told | 3.3 |
| S4 | Both threads stop when play mode ends in the Editor | 3.1 |

**Owner answers, 2026-12-22:** 5 seconds is the default. The section 8 wording is approved as corrected. Results are shown before they are saved. Finished native runs have no detailed replay. The previous-save fallback is required in PR 2 before activation, with one full backup copy made each time a save opens successfully.

## 1. The design in short

1. The dungeon runs in memory, away from the main thread, so the screen never waits for it.
2. Every 5 seconds the game saves **the whole dungeon as one complete save**, also in the background.
3. A player action, pause or quit saves immediately. An action goes ahead of an automatic save.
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
| Player action confirmed, no save running: median / longest | 145 / 159 ms | 185 / 197 ms | 352 / 366 ms |
| Player action confirmed, a save just started: calculated, not measured | about 340 ms | about 410 ms | about 840 ms |
| Opening the save | 0.09 s | 0.14 s | 0.31 s |
| Opening it today, after 30 to 60 s of play | 4.8 s | 9.1 s | 11.7 s |

"Share of real time" is work on one processor core. The PC has several, and the main thread does almost none of it.

**Intervals compared**

| Interval | Early | Typical | Full | Most play lost in a crash |
| --- | --- | --- | --- | --- |
| 2 s | 14% | 19% | 36% | about 2.5 s |
| **5 s (proposed)** | **10%** | **15%** | **25%** | about 5.5 s |
| 10 s | 9% | 12% | 20% | about 10.5 s |

The prototype's player actions never met a save in progress, so its measured action times are best cases. With S1 (section 3.3) the wait should drop to about one save. This is measured early in the real code.

**Same gameplay at every interval: shown in the prototype on one thread.** For each dungeon the same play ran through today's published path, and through the new path with a save and reload every 2, 5 and 10 s. The complete final states were identical in all cases. This covered 60 s of play (30 s for the full dungeon) with automatic visitors. Player building actions between saves were not part of this, and the threaded path was timed but not compared. Both are in the tests in section 7.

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
- checking only the records that changed. Splitting the save by floor (P2, already a public-release blocker) changes what is stored, but the game would still build, reload, compare and check the whole dungeon at every save, which is most of the time.

## 3. How it works

### 3.1 Two background threads, one owner

- **The dungeon thread** owns the running dungeon. Only it changes a saved value: runs, mana, research, heat, layout and everything else in the save. A change from anywhere else reaches it as an action.
- **The saver thread** builds and writes saves from one complete copy. Making the copy took at most 3.1 ms.
- **The main thread** only reads finished pictures of the dungeon that nothing changes afterwards.
- Both are background threads, so a stuck save cannot keep the game's process alive. Both stop when play mode ends in the Editor.
- Rule files are loaded before the threads start. The qualification counters in `ForegroundQualificationMetrics` are not safe across threads, so the new threads never use them.

**Automatic play.** Each step advances the dungeon to the current time. Each event works on a copy, so a failing event leaves the last good state in place. The second execution of every event is gone.

### 3.2 A save writes files in this order

| Step | If the game crashes here, reopening gives |
| --- | --- |
| 1. Build the save, reload it from its bytes, compare it with the copy, and run the opening check, including that its receipt follows the current one | Old save |
| 2. Write new record files under temporary names, then rename them | Old save |
| 3. Read every record this save uses once. Replace a damaged one from memory | Old save |
| 4. Write the pending receipt | Old save |
| 5. Write the document under a temporary name and read it back | Old save |
| 6. **Replace the document in one atomic step** | **New save** |
| 7. Finish the receipt. Delete records that the save no longer uses | New save |

There is one switch, at step 6. Before it the player has the whole old save, after it the whole new one. A run and its rewards are in the same document, so they appear or roll back together and cannot be counted twice.

The receipt comes before the document because opening refuses a staged document that no receipt names. A leftover pending receipt from a failed save is settled before the next one is written.

**Damaged records.** A record that cannot be read counts as damaged. One that another program holds cannot be replaced either, so that save fails and is tried again. The game holds the correct bytes of every record of the save it is writing. It replaces a damaged file and continues, also when the file belongs to the save on disk. It keeps no copy of the damaged bytes, which are useless to the player and would in the end block saving.

**A full record folder.** A failed save leaves its new records behind. When the folder has no room for the next save, everything that no save needs is deleted first: temporary files, and records used by neither the save on disk, an unsettled save nor the new one. Files with other names are never touched.

### 3.3 Player actions

1. The button shows a pending state at once.
2. If an automatic save is still in step 1, it is cancelled. Nothing is on disk yet, and the action's own save contains everything. A save past step 1 finishes first.
3. The action is applied to a copy, together with any other actions that are waiting. One that the rules refuse is refused alone.
4. The copy is saved. Only then does the game continue from it and show the action as done. The picture on the screen follows a moment later.
5. If every waiting action was refused, an automatic save that was cancelled for them starts again at once.

Adventurers stand still while an action saves. The screen stays responsive.

**A save has three results.** After any error at step 6 or later, the game reads the document on disk:

| On disk | Result | The player sees |
| --- | --- | --- |
| The new document | **Done.** The receipt is finished | The action worked |
| The old document | **Failed.** It is retried at once a few times, because a virus scanner can lock a file briefly | After the retries: it was not saved, and it did not happen |
| Neither, or it cannot be read | **Unknown.** The dungeon stops | The game cannot tell yet, with a retry button. It claims neither result |

### 3.4 Construction drafts

A draft keeps its own existing file. It is tied to a digest of the dungeon's layout and placed content, which only player actions change. So it stays usable across timed saves and after a crash. Schema 23 already works this way. The field stays a 64-character digest, so the draft format does not change. Price and vacancy are checked again when the draft is applied.

### 3.5 When something goes wrong

- **A save fails:** play continues and the game retries. This keeps item 3 of the 2026-10-24 policy.
- **Unsaved play reaches its limit:** the main thread compares the time played with the last completed save on every frame; the saver does not judge itself. At the limit the dungeon stops with a clear message and a retry button.
- **A background thread fails or hangs:** the main thread notices, stops play and shows the same message. A PC that slept does not count as a hang.
- **Anything unexpected fails:** the dungeon stops with a message, everyone who waits for an answer gets one, and Retry works. An action whose save is on disk is always answered as done.
- **Retry** first settles what is on disk, whatever stopped play, because a save can end unknown after something else has stopped the dungeon.
- **One event fails:** the dungeon stops with a message, and the last good state is saved. The player can retry. The game does not retry forever by itself.
- **Pause and quit:** the dungeon stops, and the game waits for the save, each with its own limit. Stopping the wait loses automatic play only, because an action is never shown as done before it is saved.

### 3.6 Time

- Play time comes from the steady internal clock. The saved wall time is the later of the last saved wall time and now, so a clock that moves back never blocks a save, and no time can be earned twice.
- When the PC cannot keep up, the dungeon runs slower. The time it drops is gone: it is not simulated, and it does not come back later as absence. The save holds the real wall time with the simulated dungeon time.
- After a crash, the gap from the last save until reopening counts as absence under the existing offline rules.

### 3.7 Format and limits of the change

- **The save bytes do not change.** It is still `fine.root.occupied.v2`, with an empty history. One validity rule changes: a root may now also move time forward. No native save exists, so nothing needs converting.
- **Before the first floor is built** there is no dungeon to run. Those few steps keep today's path.
- **Schema 23 is untouched**, including its H1 save code. The current production game keeps saving as it does now.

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
| `ActionSaveAttempts` | 3 | 1 to 5 | Tries for a player action's save before the player is told that it failed |
| `ActionRetryMilliseconds` | 100 | 10 to 1,000 | Wait between those tries |
| `ThreadStallSeconds` | 10 | 2 to 120 | How long a background thread may show no progress before play stops |
| `PauseWaitSeconds` | 4 | 1 to 30 | Longest wait for the save when the game is paused by the system |
| `QuitWaitSeconds` | 10 | 2 to 60 | Longest wait for the last save when quitting |
| `ThreadEndWaitMilliseconds` | 1,000 | 100 to 10,000 | Longest wait for each background thread to end when the dungeon closes |
| `AwayMessageSeconds` (activation PR 2, step 5) | 60 | 1 to 86,400 | From how long an absence the player is told what happened meanwhile. Shorter ones are credited without a message |
| `AccessAttempts` (step 5) | 10 | 1 to 50 | How often the game tries a file that Windows refuses while a save is opened |
| `AccessRetryMilliseconds` (step 5) | 100 | 10 to 1,000 | Wait between those tries |

- **Interval by dungeon size is simple**, so it is included: one table lookup, with one row by default.
- **No code, format or migration is needed to change a value.** None is written to a save or is part of any identity or rules hash, so existing saves and open layout drafts keep working.
- **The existing `activeSaveIntervalSeconds` cannot be used.** Its file is part of the rules hash, so changing it would break existing saves.
- **An invalid value is refused, not replaced by a default**, with the reason `save.timed.settings.invalid`. A missing file gives `save.timed.settings.missing`.
- **The old root threshold is removed.** `retention.occupied.v1` (48 inputs or 12,288 bytes) has no use when every save is a root. It sits inside the rules hash. Removing it changes that hash once, which is free now but not once players have native saves. Test saves are made again.

**Fixed on purpose, not settings:**
- Player actions, pause and quit always save immediately.
- An action is shown as done only after it is saved, and as failed only when the old save is proved to be on disk.
- A new save replaces the old one only after it reloads correctly and passes the opening check.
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
| Write a second copy of the old document first | A bad replacement. The new save is now checked before replacing | 3 | **Remove** in PR 1, which is inactive. It returns in PR 2 as the previous-save fallback (9.1) | 0 |
| Check the drive and folder 10 times | Writing to an unsupported or redirected folder | 120 | **Reduce** to once at open. If the drive disappears, the write fails anyway | 0 |
| Check file paths, 46 times outside the store and once for every record read | Same as above | 27, plus part of the record line | **Reduce** to once at open | 0 |
| Keep a copy of a damaged record (quarantine) when the correct bytes are in memory | None. It can block saving | 0 | **Remove** (3.2) | 0 |
| Compare the runtime data as text and as bytes, besides field by field | Nothing that the field comparison misses | in the root line | **Move** to tests | 0 |
| H1 receipt | Accepting a document that the game did not finish writing, or a mixed copy of files | 40 | **Keep**, and do not extend it. Small cost, and removing it would reopen the approved recovery rules | about 5 |
| Check that no other game has the save open | Two copies of the game overwriting each other | about 0 | **Keep** | about 0 |
| Rebuild the session and all screens' data after every event | None | 190 | **Reduce** to `PanelRefreshMilliseconds` | not a save cost |

The reload and compare step protects the player most. It runs at every save, where today the full proof runs only about every 45 s.

## 6. What the player gives up

- **Up to about 5.5 s of automatic play after a crash:** the interval, plus the save in progress. If saves were already failing, up to 30 s.
- **A run result shown just before a crash can disappear.** Results are shown at once and do not wait for the save (owner answer 3).
- **Closing the game by force can undo a few seconds of bad luck**, such as a lost monster. Spec 17 now says so. The player's own actions cannot be undone this way.
- **Detailed playback of finished runs is not available in native play.** Reports and Analysis stay. The 2026-12-16 decisions already accept this limitation and plan to remove player-facing replay.

## 7. Tests

**Same gameplay**
- The same play at 2, 5 and 10 s, with reloads, gives identical results in the early, typical and full dungeons. It includes building, room edits and opening the second floor. A manually started run records the digest of the save before it, so that one identity may differ.
- The real threaded path, with saves and player actions, ends in the same state as the same play on one thread.
- Every event run twice still matches (moved out of play, kept as a test).

**Crashes and failures**
- A crash at each step of 3.2 leaves exactly the old or the new save, and it opens. This includes a run that finishes between two saves: its rewards are there once or not at all.
- An error at or after the replacement gives the right one of the three results, and the next save works.
- A damaged record is replaced from memory, also when it belongs to the save on disk.
- A save that would not reopen never replaces the old one.
- A failed or hung background thread, an event that always fails, and repeated save failures each stop play with a message. Retry works.

**Player actions, drafts and time**
- An action, pause or quit saves immediately. An action whose save fails did not happen. An action cancels an automatic save in step 1, and waiting actions share one save.
- A draft that is open across several saves and a crash still opens and applies.
- A clock moved back does not block a save or an action and earns no time. Dropped time does not return.

**Settings and limits**
- Each invalid setting is refused with its reason. Changing any setting changes no save byte, identity or rules hash. An existing save and an open layout draft still open.
- The two inactive-path guards pass unchanged.

**Speed**
- Early, in a throwaway copy with the real dungeon screen drawing: frame rate, longest freeze, memory clean-up pauses, and an action requested just after a save starts.
- Again on the final code, against the targets. Pass limits need the owner's approval first.

## 8. Rule changes

Approved by the owner on 2026-12-22, as corrected by M7. The documents named here now carry this text. For the native registry, the section *Timed saves* takes precedence over older text there.

| Where | Change |
| --- | --- |
| [Native registry](../../../Docs/planning/decisions/phase-8-fine-native-registry.md), new section *Timed saves* | Automatic activity is saved together at a configured interval. Player actions, pause and quit save immediately. Everything since the last save rolls back together. Settings are never part of a save, an identity or a rules hash |
| Registry, prohibitions | H2 and "arbitrary snapshots" are no longer prohibited for the native path. Approximate checkpoints, unverified restoration and live capabilities recreated from disk stay prohibited |
| Registry, independent causal verification | Reload, compare and the opening check replace the replay of the predecessor |
| Registry, H1 authority (both places) | A root may also advance the confirmed state, horizons and wall boundary, never backwards |
| Registry, capture source (both places) | A timed save is captured from one complete copy of the running dungeon |
| Registry, drafts | A draft baseline is the digest of layout and placed content |
| Registry, replay rights and the replay limitation | Detailed playback of native runs is not available. Reports and Analysis stay |
| Registry, retention threshold | Retired. Every timed save is a root |
| Registry, concurrent lineage protocol and lost time | One writer per open save. Time that a slow device drops is gone |
| Registry, store: write order, damaged records, record checks | As in 3.2. Records are checked when a save opens and once per save |
| [Revision 3](Root-Format-Design-Revision-3-2026-12-18.md), sections 3 and 4 | Superseded for timed saves. The file keeps its approved text; the folder's README records this |
| Bounded rollback policy, 2026-10-24, item 1 | For the native path, *confirmed* means contained in the last completed save. Finished automatic runs and their rewards may roll back. Player actions are always confirmed before they are acknowledged |
| [Hybrid persistence proposal](../../../Docs/planning/living-dungeon-hybrid-persistence-proposal.md), section 12 | Its mandatory save point for every settlement is not adopted for the native path |
| [H1 time provenance](../../../Docs/planning/h1-f2-time-provenance-paired-cuts.md), D6 | Native exception: the saved wall time is the later of the last saved wall time and now |
| [H2 eligibility amendment](../../../Docs/planning/h2-eligibility-amendment.md) and other notes that H2 is paused | They apply to schema 23 only |
| [Development Rule 10](../../development/codex-development-rules.md) | H2 hybrid persistence is paused for schema 23. The native path uses timed saves |
| [Spec 28](../../../Docs/28%20-%20Save_Data_Model_Versioning_and_Migration.md), 5.1 | Adds the native interval. The existing rule stays |
| [Spec 17](../../../Docs/17%20-%20Save_State_Offline_Simulation_and_Time_Handling.md), section 4 | Adds that up to one save interval of automatic play may be undone by closing the game, and player actions may not |

## 9. Scope and effort

The [code review of 2026-12-22](Code-Review-Fixes-2026-12-22.md) added fixes to sections 3 and 4, and items that PR 2 must deliver before activation.

**In this PR (inactive):**
1. The settings file and its checks.
2. The new save: build, reload, compare, write, and the relaxed receipt rule.
3. The background dungeon and saver, including immediate saves and failure handling.
4. Removal of code that is no longer needed: saving at every event, root verification by replay and its catch-up logic, and the root threshold. This lowers counts that an inactive-path guard pins. The owner agreed on 2026-12-22. See [the removal record](Removed-Per-Event-Saving-2026-12-22.md).
5. Tests, rule text, speed measurement, and an impacted stage.

**Moves to activation PR 2** (full list in [section 11 of the checklist](Requirement-Checklist.md#11-required-in-activation-pr-2-before-activation)):
- Connecting the game to the running dungeon at all (A4), and measuring it in a Windows build (A5). Owner decision 2026-12-22.
- The player actions that native play does not have yet: research, monster upgrades, renovation and closing a floor.
- Connecting the game's real pause and quit events, and the player messages.
- Listing every place where main-thread code changes a saved value, and routing it through the dungeon thread or showing that it is not saved.
- The previous-save fallback (9.1), required before activation.
- Owner play testing with a forced crash, and the Windows shutdown hang (already there).

**Stays in Milestone 4 or later:** five-floor targets, saving by floor, phones.

**Effort:** about one to two working days for me, judged by the pace of steps 7 to 10. Most of it is Unity test time, not writing. The independent design check and code review come on top. The review packet waits for this change, because it replaces code that the review would otherwise cover.

### 9.1 Contract for the previous-save fallback (PR 2)

1. **Files.** The previous document and its receipt are kept as `<save>.previous` and `<save>.previous.receipt`. They are complete on disk before step 6 of the next save.
2. **Full backup.** Each time a save opens successfully, one complete copy of it (document, receipt and all its records, about 0.25 to 0.6 MB) is written to `<save>.opened-backup/`. It replaces the copy before it only when the new one is complete. It covers a shared record that is damaged while the game is closed, which would make both the newest and the previous save fail.
3. **Cleanup** keeps the records of the newest and the previous save, also after a restart. It reads both documents from disk; a list in memory is not enough.
4. **Never automatic.** The fallback is offered only when the newest save cannot be opened, and only a copy that passes the full opening check is offered: the previous save first, then the backup. The refused files are kept.
5. **Honest message.** An older save can lack a confirmed player action. The player is told that recent play, including building, may be missing, and how old the copy is.
6. **Names are reserved now.** PR 1 makes the folder-set tool and the deletion primitive know these names. PR 1 does not write the files.
7. **Built in activation PR 2, step 6.** While a backup is replaced, its next files are named `document.next` and `receipt.next`. If the previous save cannot be kept, the new save still goes on, because stopping it would lose more. The files of a save that did not open are kept in `<save>.refused-<n>/`.

### 9.2 Public-release blocker, beside P2

**A game update or balance change must not stop existing saves from opening.** Today it would: a native save opens only with exactly the same rules hash. Saves that hold finished state should make this easier to solve. It has no owner yet beyond this entry, which is also in the native registry and the decision log.

## 10. Risks

| Risk | How it is handled |
| --- | --- |
| First use of background threads in this project | Only one thread ever changes the dungeon. Others get finished copies. The points to check are main-thread code that writes saved values, rule files loaded while the threads run, and the qualification counters (3.1) |
| The same bug in both writing and reading would pass the reload check | The comparison is field by field against the copy that the save was made from. The running dungeon is copied the same way at every event, so a loss in copying would show in play at once |
| A wrong game rule result, or a mistake between threads, would be saved as it is | Rules: true today too, and covered by tests. Threads: the threaded equality test |
| The inactive-path guards may see the new code as a new caller | The code stays inside the native path. If a guard would need a change, I stop and ask |
| The prototype is not the final code | Targets are measured again on the real code |

## 11. Method

- **Prototype source**, published as text and not part of the game: [Timed-Save-Prototype.cs.txt](Timed-Save-Prototype.cs.txt) and [Timed-Save-Prototype-Core.cs.txt](Timed-Save-Prototype-Core.cs.txt). It lived only in a throwaway copy of `66adb81b`.
- **It includes** copying before each event, reload, comparison, the opening check, one read of every record, and real write-through file writes with an atomic replace.
- **It leaves out** the real receipt contents (a file of the same size is written), refreshing the screens' data, drawing, and handling failed saves.
- **Machine:** the reference PC (i7-12700KF, NVMe SSD), Unity 6000.3.2f1, Mono, release build. One run per setting. An earlier full set without the opening check and record read gave 9%, 14% and 22% at 5 s.
- **Costs in section 5** are derived from the [speed investigation](Speed-Investigation-2026-12-22.md). New costs marked "about" are estimates; the others are prototype medians.
