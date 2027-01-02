# Handover for milestone 4 (2026-12-31)

For the next chat. It says where the work stands, which rules count and what comes next. Where this text and the [decision log](decisions/gameplay-decision-log.md) differ, the decision log counts.

## State

- **Milestone 3 is finished.** Pull requests #293, #294, #295 and #296 are merged.
- **Milestone 4 is planned and approved. Step 1 is finished** (the Core and the second floor). Read the [plan](milestone-4-architecture-plan-2026-12-31.md) and the [decisions](decisions/gameplay-decision-log.md#2026-12-31-milestone-4-architecture-and-five-floor-progression).
- **Pull request A** is [#297](https://github.com/gdg3417/Dungeon-Lord/pull/297). [Review 9](native-root-format/Review-9-Packet-2027-01-01.md) said yes, and the owner merged it on 2027-01-01. `main` stands at `9c521c9a`. The owner counts the trial of preview 1 as the UAT for this step. What turned out while building stands in section 12 of the [design](step-1-core-and-second-floor-design-2026-12-31.md#12-what-turned-out-while-building).
- The real game and preview 1 of step 1 are on the owner's PC, each with its own desktop shortcut. The real game is built again from `9c521c9a`. The owner opened it on 2027-01-02. The version from before was deleted on the same day, after the owner's yes.

## Branch and folders

| What | Where |
| --- | --- |
| Branch | `claude/architecture-floors-three-to-five`, from `main` at `9c521c9a`. Pull request B, a draft |
| Work folder (git worktree) | `%USERPROFILE%\ClaudeCode-Worktrees\monster-classes`. The name is old, the branch in it is the new one |
| Test results and records | `%USERPROFILE%\ClaudeCode-Evidence`. New results go to `PR-architecture` |
| Work scripts | `%USERPROFILE%\ClaudeCode-Evidence\Milestone-4-Tools`, with a `README.md`. They are not in the repository |
| The other checkout, `C:\Dev\Dungeon-Lord` | Belongs to Codex, with many worktrees of its own. Change nothing there |

## The next task

**State on 2027-01-02:** step 1 is finished and merged, and the owner has opened the new real game. The owner approved the [design of step 2](step-2-floors-three-to-five-design-2027-01-02.md) with Z1 to Z3 as recommended and five additions (section 14 of the design). What comes next, in this order:

1. Part 0 of the design: what is left over from step 1, and a real dungeon of today's save format as test data.
2. The packet for the check of the save format, with every entry and the exact limits. **The new format is not built before the reviewer has checked it and the owner has said yes.**
3. Parts 1 to 3 of the design, in this order, with previews 2a and 2b. Memory is measured as soon as a test can build five full floors.

### The task for the design of step 1 (done)

**Write the design of step 1. Build nothing before the owner approves it.** It is a short document like the [design of step 4 of milestone 3](step-4-forms-and-bosses-design-2026-12-30.md): what the player gets, every value with its source, open values with a recommendation, what is saved, the previews, and the tests.

It must cover:

1. **One Core level** decides how much mana fits and what the Core earns. Today the numbers stand in `structural_economy.json` (`ManaCapacity`) and `passive_online_mana.json` (`MvpBaselineCoreLevel`). List every place that adds, spends, returns or limits mana. Show that the level can follow from the claimed research without a new entry in the save.
2. **Research:** Architecture Fundamentals, the permit for floor 2 (`ac_100`), Basic Branching (`ac_300`) and Core 2 and 3. Core 2 also needs Adventurer Activity Analysis. The second floor and side branches then open in the real game. The test unlock stays only in previews.
3. **Depth and level together** (DL-GAME-037), and the chosen depth saved with the party. Name the exact change of the save and calculate the fullest save again. Today it uses 90.6 percent of its limit.
4. **Going deeper by reports.** Exact numbers for comparing danger with the level of a party. A floor without reports is unknown, not too dangerous. The old value (`DangerReference` 9 in `run_simulation_config.json`, used through `FloorKnowledgeRecord`) goes away. A test counts how many parties of different levels reach each floor.
5. **F1 of Review 7:** what visitors know about a closed floor stays known (`ThingsNow` holds only open floors today). With a test.
6. **Preview 1:** a new dungeon on one floor, and a button that finishes the running research, only in previews.

## Open points

| Point | When |
| --- | --- |
| The dungeon's own Core level in `RunSimulationService.Branches.cs`, line 27. Tests for visits, refunds and time away at a full store of Core 2 and 3, and for a party member who falls before the next floor | At the start of step 2 |
| The old list of floor knowledge, which is empty now, leaves the save | Step 2, with the new save format |
| Older code that the dungeon of the player does not use (departures 3 and 4 of Review 9) | A clean-up of its own |
| Limit of 64 hallway tiles, 165 things and the lists, counted again for the approved floor sizes | Step 2, before floor 3 |
| New save format: first two floors and unchanged play, fully tested, with room for columns, rocks and floor reports | Step 2 |
| A floor is fixed when a party sets out for it. What this means for a waiting party is decided (section 5 of the design) | Step 2 |
| Speed and memory with five full floors against the ten approved limits, and the pause after building of at most half a second (F12, F14) | Step 2 |
| "Change when free": a proposal, if a monster on a busy floor never becomes free | Before pull request B is finished |
| Side branches still use the old danger value 3, which ignores monster levels. Propose whether they should use the reports too | Design of step 4 |
| Pictures for column, low rock and water are missing. The game can draw plain shapes | Step 3 |
| Save folders and test pictures that wait for the owner (parts 7, 8, 10 and 11 of the clean-up list of 2026-12-31) | Only when the owner asks |
| R2 of Review 8 (a pause right after another one) and a game update that must open old saves | [Lists for later versions](native-root-format/Requirement-Checklist.md) |

## The owner's working rules

**Talking to the owner**
- The owner is not a developer. Write in plain language, short, and without em or en dashes.
- Ask only what is really open. First search the approved decisions and the later milestones. Give a recommendation with every question.
- Say honestly what is not tested, and never call something done that is not.

**Decisions and scope**
- Design first, then the owner's approval, then building.
- Balance is its own milestone, after everything is built. No tuning, no measuring for balance and no balance questions. Report only a dead end, in which a player cannot continue at all. New parts get starting values in data files.
- Never mark a pull request ready and never merge. The owner does both.
- An independent reviewer checks the work. A gets one review before the merge. Prepare a packet for it with exact commits, changes, questions and test results.
- Model: Opus 5.6 at High. If it is not available, pause and ask the owner. Before building, state model, effort, kind of task, reason and what happens if it is not available (`AGENTS.md`, rule 10).

**The owner's PC**
- The owner plays games on this PC. Background tests run at low priority at any time. Tests that need the screen, real time, speed or a Windows program run only after 20 minutes without use, and stop when somebody comes back.
- "Pause" means: stop at the next safe point.
- Only one Unity may run on the PC. Never stop a program that this work did not start.
- Do not repeat a test that has passed on the same code.

**Saves and deleting**
- Never touch the save folder of the real game (`Dungeon Lord`). The owner's saves need no checks and no reports.
- Delete nothing without the owner's yes, and then only exact paths. Test results always stay. Write down what was deleted.
- Very rare problems of saves or drives go on the list for the first public release.

**Previews**
- Prepare the dungeon for the test, point the shortcut "Play Dungeon Preview" to the new preview, and say in one or two sentences what to try. It opens in a window. The owner never opens folders, renames files or runs commands.
- Keep the played preview dungeon under another name.
- Enough mana, with the refill button. Preview tools never reach a release build.

## Tests and builds

Unity 6000.3.2f1 on Windows. Every run gets its own product name, so it never reaches the owner's save.

1. **Compile or run tests:** `python -B quick.py` in the folder `runner` of the work scripts. Examples: `method compile check`, `test EditMode native-1 E-native-1 group`, `test PlayMode "PartOfATestName" try regex`.
2. **While building,** run the tests that the change touches. **Before a review,** run all 17 groups on the final code: 10 in EditMode and 7 in PlayMode (`Tools/Testing/test_groups.json`). Together they take about 3 and a half hours. The groups `screens` and `realtime` need the free PC, as `fifteen` and `long` did so far.
3. **Prove that nothing is missing:** `inventory.py`, and `python Tools/Testing/test_groups.py check` and `ran`.
4. **Tests of the tools:** the `test_*.py` files in `Tools/Presentation` and `Tools/Testing`.
5. **Preview:** Unity with `-executeMethod NativePreviewBuild.Build -previewOutput <empty folder>`. Then check the pictures, on a copy of the prepared dungeon.
6. **Real game, after a merge:** `NativePreviewBuild.BuildGame -gameOutput <empty folder>`. Test it only under a test name (`NativePreviewBuild.Build` with `-normalGameAs`). Keep the version from before until the owner has started the new one.
7. **Speed:** `Tools/Presentation/check_native_speed.py`, limits in `native_speed_limits.json`.

**Known traps**
- `docs` and `Docs` are two folders for git but one for Windows. After adding a file, look with `git show --stat` whether it stands under `docs/planning`.
- Unity may change files in `ProjectSettings`. Never commit that.
- A changed rule makes older dungeons unusable, also the prepared dungeon of a preview. Prepare it again after the last change of the rules.
