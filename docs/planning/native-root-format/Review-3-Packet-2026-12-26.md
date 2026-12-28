# Review 3: full code review before the owner's play test

For an independent reviewer. The review covers all code built after Review 2 (steps 6 to 11b) and the comparison with the current game. It decides whether the owner's play test (step 12) may begin.

**[Review 3](PR_291_Review_3_Full_Code_2026-12-26.md) is done (2026-12-26): the play test may begin after small corrections.** This packet had mistakes. They are corrected here and listed in [Corrections after the review](#corrections-after-the-review). The tables still describe the state that was reviewed, `385450e9`.

**Before you start, please confirm that you run at High effort, and say where you read it.**

## The questions

1. **Safety of the save.** Can a player lose progress, be locked out, or get mana or items twice or not at all? Can a saved dungeon and its reopened copy differ?
2. **Correctness.** Do building, closing a floor, walking monsters, side branches and results follow the approved rules?
3. **Nothing lost.** Is the comparison with the current game complete and right? Is every open difference approved?
4. **The normal game.** Is it still unable to reach the native system, and does it still behave and save as before?
5. **May the owner's play test begin?**

Please answer each question with yes, yes with corrections (list them, with the step in which each must be done), or no (with the reason).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/phase8-native-activation-2`, #291 |
| Reviewed before | Review 1: design of step 4. Review 2: code up to `6b5951c8` and the design of walking monsters |
| Start of this review | `a1a47f1037d9bb03316540eab7aecf481a601eea` (Review 2 recorded. After `6b5951c8` only one comment in `NativePlay.cs` changed) |
| Code to review | `385450e9147f20848160f7341be4901a789d1077`. A later commit on the branch changes documents only |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: Ambiguous or High-Risk |

All of it: `git diff a1a47f10 385450e9 -- Assets Tools`. That is about 177 files, 13,977 lines added and 1,069 removed. The review is split into seven parts, so that each can be read and answered alone.

## The parts

Folder `Assets/_Project/Scripts/`, mostly `Gameplay/DungeonSpatial/`. `H1F4...X.cs` stands for `Assets/_Project/Tests/EditMode/H1F4RecoveryIntegrationTests.X.cs`. Read each part in the final code. The commits show how it came about.

### Part A: safety of the save (step 6)

- **Commits:** `4766b96a`, `917adf15`, `83439d5d`. Changed later by `fc2217aa` (a refused safety copy).
- **Code:** `FineSaveCopies.cs`, `NativePlay.cs`, `FineRecordStore.cs`, `FineTimedSaveWriter.cs`, `FineAcceptedInputReceipt.cs`, `DetachedCanonicalWriteAuthority.cs`, `FinePlacement.cs`, `FineNativeRoomContent.cs`, `Core/GameRoot.Native.cs`, `UI/ProductionDungeonNativeTrouble.cs`.
- **Tests:** `H1F4...SaveCopies.cs`, `H1F4...TimeAway.cs`, `H1F4...VisitsEnd.cs`, `FineRecordStoreTests.cs`.
- **What to check:** separate point S4.

### Part B: progress and visits that always end (step 7)

- **Commits:** `7659d0e1`, `343eb065`.
- **Code:** `FineDetachedForeground.cs`, `RunSimulationService.cs`, `MonsterContinuity.cs`, `FineRoomEditor.cs`, `FineDungeonDraftFormat.cs`, `NativePreviewSettings.cs` (test unlock), `DetachedCompleteSaveContract.cs`, `Core/GameRoot.Foreground.cs`, `UI/BootstrapOverlay.cs`, `UI/ProductionDungeonFloors.cs`, `UI/ProductionDungeonComposition.cs`, `UI/ProductionDungeonNativeFloors.cs`, `UI/ProductionDungeonMonsterology.cs`, `UI/ProductionDungeonResearch.cs`, `fine_floor_layouts.json`.
- **Tests:** `H1F4...Progress.cs`, `H1F4...VisitsEnd.cs`.
- **What to check:** a level bought on an empty floor while a party is on another one (C3). Every visit ends (A1, L12). The same deaths, survivors and loot give the same Heat as in the current game. The test unlock of `ac_100` and `ac_300` cannot reach a release build.

### Part C: save format, own floor plan, walking monsters, loot on the way (step 8)

- **Commits:** `c2cdae07` format, `7c54b00f` own floor plan, `da408370` walking monsters, `cb62fc3d` loot and untouched traps.
- **Code:** `FineCellSet.cs`, `FineDelivery.cs`, `FineDetachedForeground.OccupiedRoot.cs`, `FineDetachedForeground.cs`, `FineDetachedForeground.Monsters.cs`, `FineWalkGrid.cs`, `FineMotion.cs`, `FineActualCombat.cs`, `FineTrapContacts.cs`, `CanonicalSaveSchemaVersions.cs`, `FineGeometry.cs`, `FineFloorProjection.cs`, `FineDetachedForeground.Running.cs`, `FineNativeBootstrap.Timed.cs`, `UI/DungeonFloorWorldView.cs`, `UI/DungeonFloorWorldForeground.cs`, `fine_geometry_content.json`.
- **Tests:** `H1F4...OccupiedBuilding.cs`, `H1F4...WalkingMonsters.cs`, `H1F4...RootFormat.cs`, `FineCellSetTests.cs`, `FineExecutionTests.cs`.
- **What to check:** which facts come from the plan of the party and which from the present floor? What happens to a trap, a monster or loot that was moved, stored or bought meanwhile? What does a monster on its way back do while its room moves, goes, or gets a new wall? Can two parties, walking monsters and used traps still block each other for ever?

### Part D: renovation, closing a floor, automatic rooms, dragging (steps 9 and 9b)

- **Commits:** `53cc8684`, `ff50c89b`, `338612ee` (test), `56370d0f` (L22), `d0da9dd7`.
- **Code:** `FineRoomEditor.cs`, `FineDraftActions.cs`, `FineDungeonDraftFormat.cs`, `FineNativeRoomContent.cs`, `FineNativeBootstrap.cs`, `FileDungeonDraftStore.cs`, `AutomaticRoomPlacement.cs`, `UI/ProductionDungeonNativeBuilding.cs`, `UI/ProductionDungeonNativePlacing.cs`, `UI/ProductionDungeonNativeFloors.cs`.
- **Tests:** `H1F4...Renovation.cs`, `H1F4...EasyBuilding.cs`, `NativePreviewSceneTests.cs`, `NativeTouchSceneTests.cs`.
- **What to check:** a draft can hold rooms, hallways, contents, purchases and refunds on two floors at once. Can any order of undo, save, failed save, crash and reopening lose or double something? Does every refusal have a text, and does none of them leave a draft or a save half done? See also separate point S1.

### Part E: number form, limits, closing the program (step 10)

- **Commits:** `a3ea0749` measuring, `a571902c` number form, `fc2217aa` limits, `1ae8f98d` closing, `ee6ea707` (results of the step, and one line in `NativePreviewQuit.cs`).
- **Code:** `SaveNumber.cs`, `SaveJson.cs`, `FineLargestVisit.cs`, `FineStoreLimits.cs`, `fine_store_limits.json`, `Core/NativePreviewQuit.cs`, `Core/GameRoot.Native.cs`.
- **Tests:** `SaveNumberTests.cs`, `H1F4...Numbers.cs`, `H1F4...CurrentGameNumbers.cs`, `FineRootLimitDerivationTests.cs`.
- **What to check:** separate points S2 and S3. Does any number still reach a native save, a hash or a comparison in another way? Windows ends the program 3 seconds after closing. **At `385450e9` that also happened when the last save had failed** (K3, corrected in `76b5fa2c`).

### Part F: comparison with the current game (step 11)

- **Commits:** `cda9fc1a` (test), `a4e84731` trap lines, `07e270ea` speed check, `2567d3c0` visitors come back.
- **Code:** `FineDetachedForeground.cs`, `TrapCheckpointCodec.cs`, `FineRuntimeCodec.Generated.cs`, `RunTransientEvidence.cs`, `Util/Models.cs`, `Services/ProductionDungeonPresenter.cs`, `Core/NativePreviewSpeedCheck.cs`, `Tools/Presentation/check_native_speed.py`, `native_speed_limits.json`.
- **Documents:** [Action-Comparison-2026-12-25.md](Action-Comparison-2026-12-25.md), [Fight-And-Visit-Comparison-2026-12-23.md](Fight-And-Visit-Comparison-2026-12-23.md) (L1 to L25), [Step-11-Decisions-2026-12-25.md](Step-11-Decisions-2026-12-25.md).
- **What to check:** is the comparison complete, and is every open difference approved?

### Part G: approved small changes, hints, slow saves, new screen tests (step 11b)

- **Commits:** `be53b8b4` used traps, reach, sight and allies, `60945941` 300 mana, hint and clock message, `4950ce72` screen tests, `50e892ac` slow saves, closing, mana hint and dead ends, `385450e9` pinned save text.
- **Code:** `FineDetachedForeground.cs`, `FineDetachedForeground.OccupiedRoot.cs`, `FineActualCombat.cs`, `LivingDungeonForeground.cs`, `FineLiveDungeon.cs`, `WindowsSpatialMigrationFileSystem.cs`, `TimedSaveSettings.cs`, `Core/GameRoot.Native.cs`, `Core/NativePreviewQuit.cs`, `UI/ProductionDungeonForeground.cs`, `UI/ProductionDungeonNative.cs`, `UI/ProductionDungeonNativeTrouble.cs`.
- **Tests:** `H1F4...NoDeadEnd.cs`, `H1F4...TimedSaves.cs`, `H1F4...Progress.cs`, `NativeScreensSceneTests.cs`.
- **What to check:**
  1. A trap that has fired and is not restored yet now does nothing (`FindIdleTraps`). Is that asked again everywhere: in the walk, at the admission of a party, when it is restored during a visit, and in the count of traps for the result?
  2. A ranger or mage hits what the party can see within 20 feet. Allies no longer block a shot. Walls still do. Is that true at doorways and corners?
  3. **No permanent dead end** (owner decision of 2026-11-30: it blocks the merge). `H1F4...NoDeadEnd.cs` shows a way out without mana, without visitors, and without both, and the screen says what to do. Is there a third way to get stuck?
  4. **A save that waits for Windows.** See "The long wait" below. A drive that answers late no longer counts as a failed thread, and closing waits for the last save. **At `385450e9` this was not true in every case:** the end of a slow save and the deletion of a draft could still count as a failed thread (K2, corrected in `8c91e7ea`), and closing waited a second time with a frozen window (K3, corrected in `76b5fa2c`). Can that hide a thread that has really failed, or lose a change?

## Separate points

### S1. The building code of step 9 that the normal game uses too

Commits `53cc8684`, `ff50c89b` and `d0da9dd7` changed rules that the current game runs today:

- `TransactionalDungeonDraft.cs`, `TransactionalDungeonDraftCommit.cs` (`DungeonDraftFinalState`: one final state for both games), `StructuralEditService.cs`, `StructuralRouteRenovationService.cs`, `StructuralRouteInsertionService.cs`, `StructuralRenovationService.cs`, `StructuralRenovationEconomy.cs`, `CorridorRenovationConsequences.cs`, `FloorConstructionAuthority.cs`, `AutomaticRoomPlacement.cs` (moved out of the screen), `Services/SaveService.cs`, `Services/SaveService.Foreground.cs`.
- Screens: `UI/ProductionDungeonController.cs`, `UI/ProductionDungeonRenovation.cs`, `UI/ProductionDungeonConstruction.cs`, `UI/ProductionDungeonRouteAuthoring.cs`, `UI/ProductionDungeonForeground.cs`.

Does the normal game still build, charge, refund, undo and save exactly as before?

### S2. The number form in `ActualLevelCombatRules` and `MonsterInvestment`

Commit `a571902c`. Both classes are used by the current game too, and now read and write amounts through `SaveNumber`. **They are not the only ones.** The same commit changed these shared classes: `StructuralInvestment.cs`, `MonsterContinuity.cs`, `TrapApparatusState.cs`, `PhaseFiveSaveContracts.cs`, `PhaseSixFloorKnowledge.cs`, `ActiveFloorRunSnapshot.cs`, `RunSimulationService.cs`, `CanonicalSpatialSaveSerializer.cs`, `DetachedCanonicalSaveSession.cs`, `DetachedCompleteSaveContract.cs`, `NativeCanonicalSaveCreator.cs` and `SpatialMigrationContractPrimitives.cs`. `SaveNumberTests.cs` and `H1F4...CurrentGameNumbers.cs` (`cda9fc1a`) compare old and new results for all values in the game data and for many random amounts. The current game (schema 23) must write the same bytes as before. Is that proof complete?

### S3. The raised limits

Commit `fc2217aa`: `fine_store_limits.json`, `FineStoreLimits.cs`, `SaveSpatialMigrationLimits.cs`, `CanonicalSpatialSaveSerializer.cs`. `FineRootLimitDerivationTests.cs` calculates the worst case of each record, and `FineLargestVisit.cs` with `H1FineTheLargestVisitResultFitsItsRecord` builds the largest visit. The owner's rule: each worst case at or below half of its limit, and the whole save at or below 8 MB. Are the counted worst cases complete? Sight of 20 feet (step 11b) lets a party see more at once, but not more in total.

### S4. The older save copies

Commits `83439d5d` and `fc2217aa`: `FineSaveCopies.cs`, `NativePlay.cs`, `UI/ProductionDungeonNativeTrouble.cs`, `H1F4...SaveCopies.cs`, `Tools/Presentation/fine_folder_set.py` and `qualification_supervisor.py`. When is a copy made, checked, offered and removed? Can going back to an older copy destroy a newer good save? Can a refused copy damage the save or stop the dungeon?

### S5. The table of old tests

[Test-Migration-Table.md](Test-Migration-Table.md) names every test that depends on the old save system or the old screens. 101 of them are old screen tests that had no result until step 11b: 89 are replaced, 7 wait for the new screen that the owner plans, and 5 go with the old save system. No test has been deleted without a replacement. In PR 2 three tests got a new name, because the rule they check changed:

| Old name | New name | Why |
| --- | --- | --- |
| `H1FineASaveWithMorePlacesThanReadingAllowsNeverReplacesAGoodOne` | `H1FineTheMostPlacesFitAndAnImpossibleOneNeverReplacesAGoodSave` | Explored places are stored as areas (`c2cdae07`), so the old limit no longer exists |
| `ProjectileRequiresSideOrOverheadClearanceOfFriendlyBodies` | `AnArrowPassesFriendsAndNeedsClearancePastEnemies` | Allies no longer block a shot (`be53b8b4`, owner decision 12) |
| `test_reserved_fallback_files_belong_to_the_set_but_not_to_its_identity` | `test_older_copies_belong_to_the_set_but_not_to_its_identity` | The older copies exist now (`83439d5d`) |

In `H1FinePlayStopsWithAMessageWhenSavingFailsAnEventFailsOrAThreadHangs` a write that never returns now stops play at the limit for unsaved play and not after 10 seconds (step 11b). **The general screen test covers less than the old ones** (Review 3, K8): see the checklist. Please check a sample: does the named new test really cover what the old one covered? [Old-Code-Table.md](Old-Code-Table.md) does the same for the old code.

### The normal game

Can it still not reach the native system? Look at `Core/GameRoot.cs`, `Core/GameRoot.Native.cs` and `Gameplay/DungeonSpatial/NativePreviewSettings.cs`.

## Reading order

1. [Requirement-Checklist.md](Requirement-Checklist.md), section 11, with the progress notes of steps 6 to 11b.
2. [Renovation-And-Occupied-Building-Design-2026-12-23.md](Renovation-And-Occupied-Building-Design-2026-12-23.md) with C1 to C12, and [Monster-Movement-Design-2026-12-23.md](Monster-Movement-Design-2026-12-23.md) with B1 to B9.
3. The decision log, "2026-12-23 Activation PR 2".
4. Parts A to G, then the separate points.

## The long wait, and a correction

An earlier report of the author said that all speed limits hold. **That was wrong.** In the 30 minute run of 2026-12-25 one saved change took 8845 ms. The limit is 1500 ms, and the check itself reported the failure.

**Cause of the wait: the Windows restore point, with strong evidence, but not measured directly.**

- During the wait the game itself did almost nothing: it used 0.12 to 0.25 of one processor core. It was waiting for the drive. The picture never froze.
- Windows makes a restore point once a day. On 2026-12-25 it was created at 18:05:28.99, inside the 30 minute run. After it, Windows reads its table of the free space on drive C again. The Windows log gives the time for this: 8462 ms, finished at 18:05:39.14. That is when the waiting change was done. The next longest wait of that run was 887 ms.
- This rereading took less than 0.4 seconds after every restore point from 2026-12-12 to the afternoon of 2026-12-18. Since that evening it has taken 8.5 to 11.6 seconds every time. Why it changed is not known. It is a matter of this PC and of Windows, not of the game.
- **Not proven:** a write to a file was not timed during a restore point. A small file check waited for the one of 2026-12-26 (18:00 to 18:15 and 18:18 to 18:45, 9776 writes, the longest 0.25 seconds). Windows makes it only when nobody uses the PC, and made none that day.

**The long run was repeated twice on 2026-12-26**, with the final code and at different times:

| | Limit | 11:33 to 12:10 | 19:14 to 19:51 |
| --- | --- | --- | --- |
| Changes, finished visits | | 822, 79 | 824, 79 |
| Longest wait after a change | 1500 ms | 912 ms | 828 ms |
| Usual wait after a building change | 700 ms | 516 ms | 508 ms |
| Memory growth in 30 minutes | 50 MB | -1.4 MB | -1.9 MB |
| All other limits | | Hold | Hold |

No restore point was made during these two runs, and no wait came near the limit. One more run in between was stopped and does not count: the PC was used, and the program was in the background for 10 minutes.

## Known and accepted

- **The balance is not tuned.** The mana runs out in every dungeon without player actions. The owner decided on 2026-12-26 that mana, Heat, visitors and danger wait for Monsterology, Architecture and Core, because those milestones change them. A shortage always has a way out: storing monsters is free, mana then rises, and better loot brings visitors back. Permanent tests check it (part G).
- **Not supported until the new screen (owner, 2026-12-26):** editing on an upright tablet with large letters. The screen tests also leave out editing on the smallest phone, and the map on a very low screen with large letters.
- **Left out by the owner:** the detailed replay, and the 30-second undo after saving on the developer screen (L23).
- **F12, the pause after a building change** (about 0.5 to 0.8 seconds). The owner decides in step 12.
- **C12, splitting the save by floor,** is needed before five floors and gets its own version of the save format.
- **The normal game still uses the old system.** The switch-over is step 13, with a new save file name (D3). The old file stays untouched.
- **`fine_geometry` is part of a save's identity.** A change of its values means that a dungeon of an older preview does not open in a newer one. See "Not solved" below.

## Evidence

Private evidence folder `PR-activation-2`, which the owner can attach: `runs` (test results), `step-10`, `step-11` and `step-11b` (measurements, equal bytes in Editor and Windows build, long play).

2026-12-26. The two large runs of the new system were made on `50e892ac`, one commit before the final code `385450e9`. Only one expected value in a test file differs, so the game code is the same. The official runner used `385450e9`.

| Group | Passed | Failed |
| --- | --- | --- |
| New system with its screens (Unity, 627 play mode and 130 edit mode) | 757 of 757 | 0 at the end, 4 in the first run |
| Normal game, official runner: impacted edit mode | 124 of 124 | 0 |
| Normal game, official runner: impacted play mode | 3 of 3 | 0 |
| Tool tests (Python) | 224 of 224 | 0 |

**Left out of this run: three long tests.** The author's runner leaves them out unless they are named, and this packet did not say so. `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded`, `H1FineTheRunningDungeonPlaysFifteenMinutesOnItsThreadsAndLevelsOff` and `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsSaveReopenAndContinueExactly` did not run on `385450e9`. They ran after the corrections: see below.

**The four that failed first**

- Three screen tests (`ResearchIsStartedContinuedAndClaimed`, `RoomsAreAddedAutomaticallyWithOneFinger`, `RoomsAreBuiltMovedAndRemovedOnTheScreens`): another game was started on the PC during the first of them, and the tests then found the dungeon paused. That is the likely cause. With a free PC all three passed without a change.
- `H1FineHistoryAndFinishedExpeditionsAreStoredOnceAndTheCanonicalTextIsPinned`: the approved combat rules change how visits end, so the saved text is another one. With only these rules taken back the old text came back exactly. The expected value was updated in `385450e9`.

**The 101 old screen tests:** 89 are replaced by new tests, 7 wait for the owner's new screen, 5 go with the old save system. The table names each one.

**New "Access is denied" failures:** none.

## Not solved or not shown

- **Changing the rules of a running save.** The hash of the geometry and tuning file is stored in every native save, and a save with another hash is refused. Later milestones will change such values. Before the first version that players keep, there must be a rule for which values may change without refusing the save. This is not part of PR 2: the pre-release save policy allows a refusal with a new start until the first public release. Please say if you see it differently.
- The balance (see above).
- The full regular suite did not run on the final code. It belongs to step 14.
- Real phones, other platforms and IL2CPP. They are on the list for the phone version.
- A crash of the real Windows program. It is part of the owner's play test.

## Corrections after the review

Mistakes 1 to 3, 5, 10 and 11 were found by the reviewer. The author checked the packet against the code again and found the others.

| # | Mistake | Right |
| --- | --- | --- |
| 1 | Three long tests were left out of the last run, and the packet did not say so | Named under "Evidence". They ran on the corrected code, see below |
| 2 | "A drive that answers late no longer counts as a failed thread" | Not in every case (K2) |
| 3 | "Windows ends the program 3 seconds after everything is saved" | It also did so when the last save had failed (K3) |
| 4 | S2 named two shared classes that now use the number form | There are fourteen. All are listed now |
| 5 | Three paths did not exist: `Save/SaveService.cs`, `UI/ProductionDungeonPresenter.cs`, `Core/NativePreviewSettings.cs` | `Services/SaveService.cs`, `Services/ProductionDungeonPresenter.cs`, `Gameplay/DungeonSpatial/NativePreviewSettings.cs` |
| 6 | Changed code files were missing in parts B, C, F, S1 and S4 | Added |
| 7 | The list of differences goes to L25, not L24 | Corrected |
| 8 | "No code after `6b5951c8`" | One comment changed |
| 9 | The limit for upright tablets with large letters stood only in a comment of the test | Under "Known and accepted" |
| 10 | "All on the final code `385450e9`" | The two large runs were made on `50e892ac`. The game code is the same |
| 11 | `IsGone` does not exist in the code | The function is `FindIdleTraps` |

The reviewer did not find the results of the official runner (124 and 3) and of the tool tests (224). They were in the worktree and in a scratch folder. They are now in the evidence folder: `step-11b/official-385450e9` and `step-11b/tool-tests-224.log`.

Checked and right: the number of files and lines, all commits, the three renamed tests, and that no other test name disappeared.

**The corrections of the code**

| Point | Checked in the code | Commit |
| --- | --- | --- |
| K1. A ready trap on the closed second floor | Right. All four cases (moved, stored, given up, room moved) refused the save with `save.timed.reload_differs`. The save on the disk stayed good, the player's change was lost | `19780afb` |
| K2. A slow save reported as a failed thread | Right for the end of a save and for deleting the draft. Settling an unknown save had no mark either, but it runs only while play has stopped, and the threads are not judged then. It has the mark and a test now | `8c91e7ea` |
| K3. Closing waited twice, and a failed last save was hidden | Right. One waiting time now. When the last save fails, the window says so and offers "Try again" and "Close without saving" | `76b5fa2c` |
| K7 c and d. Numbers while editing, and the research for another trap place | Back, with the texts and the calculation of the current game | `ea753194` |

**Tests on the corrected code:** all on `ea753194`, 2026-12-26.

| Group | Passed | Failed |
| --- | --- | --- |
| New system, play mode | 640 of 640 | 0 |
| New system, edit mode with its screens | 132 of 132 | 0 |
| `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded` (9 minutes) | 1 of 1 | 0 |
| `H1FineTheRunningDungeonPlaysFifteenMinutesOnItsThreadsAndLevelsOff` (15 minutes) | 1 of 1 | 0 |
| `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsSaveReopenAndContinueExactly` (5 minutes) | 1 of 1 | 0 |

The screens of the normal game share the text for trap places now (`CorridorTrapCapacityText`), so the official runner ran again after this table was written. Its result is in the pull request. The Python tools did not change, so their tests did not run again.
