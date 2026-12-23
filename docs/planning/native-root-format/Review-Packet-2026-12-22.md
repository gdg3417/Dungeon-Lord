# Review packet: Phase 8 native activation PR 1

For the independent code review before anything else is built on this PR. [PR #290](https://github.com/gdg3417/Dungeon-Lord/pull/290) is a draft. Everything needed for the review is in the repository.

**This is the first packet. The [final packet](Final-Review-Packet-2026-12-22.md) has the final test results.**

**Update, 2026-12-22.** The review of `fcf48a9f` is done: "ready after listed fixes". [The review fixes](Code-Review-Fixes-2026-12-22.md) list each finding, its fix and test, the decision on F15, and what PR 2 must deliver. The rest of this packet describes `fcf48a9f`, with two statements corrected.

## 1. What to review

| | |
| --- | --- |
| Base | `5f26b1a443cc087414a2132007896cb4caeaaf73` (`main`, already merged in) |
| Code head | `fcf48a9fbcbfdcfc960e8d82e917b55f73ebc76c` |
| Later commits | Documents only. `Assets`, `Packages` and `ProjectSettings` are identical to the code head |
| Size | 154 files at the code head. `FineRuntimeCodec.Generated.cs` (2,081 lines) is generated, and a test checks that it matches its generator |

**Scope.** Slices A0 to A2, A6 and the approved timed saves: the final native save format, and play that saves every few seconds. The native path is inactive. Players stay on schema 23, and nothing here changes what they see or how their save is written.

**Not in scope.** This PR does not connect the native system to the game. That work (A4), measuring it in a Windows build (A5), the previous-save fallback and activation are all in PR 2 (owner decision, 2026-12-22).

## 2. Reading order

1. [The timed-save design](Timed-Save-Design-2026-12-22.md), with its correction table, and its [independent check](Timed-Save-Design-Check-2026-12-22.md).
2. [The removal record](Removed-Per-Event-Saving-2026-12-22.md): what was deleted today, and which test proves each property now.
3. [The requirement checklist](Requirement-Checklist.md): every required item, its code and its test. Section 10 is the timed saves.
4. The native registry (`Docs/planning/decisions/phase-8-fine-native-registry.md`), sections "Native root format v2" and "Timed saves".
5. For the record format only: [revision 3](Root-Format-Design-Revision-3-2026-12-18.md), then [revision 2](Root-Format-Design-Revision-2-2026-12-18.md) where revision 3 does not replace it.

## 3. The code, by risk

All paths are under `Assets/_Project/Scripts/Gameplay/DungeonSpatial/` unless given.

| Order | Files | What to look for |
| --- | --- | --- |
| 1 | `FineTimedSaveWriter.cs`, `FineAcceptedInputReceipt.cs` | Write order, the commit point, recovery, and what is claimed after an error. A crash at any step must leave exactly the old or the new save |
| 2 | `FineLiveDungeon.cs` | Threads: one owner of every saved value, no deadlock, no play without saving, honest answers to player actions |
| 3 | `FineNativeBootstrap.cs`, `FineNativeBootstrap.Timed.cs`, `FineDetachedForeground.Running.cs` | Building and proving a save, restoring one, and running time |
| 4 | `DetachedCanonicalWriteAuthority.cs` | The lease, actions while the dungeon is not running, purchase permission, opening, creation and deletion |
| 5 | `FineCodec.cs`, `FineRuntimeCodec.cs`, `FineRuntimeSplit.cs`, `FineRootRecords.cs`, `FinePrimarySegments.cs`, `FineRecordStore.cs`, `FineDetachedForeground.OccupiedRoot.cs` | The record format: strict reading, exact restoration, limits |
| 6 | `FineNativeRoomContent.cs`, `FineStoreLimits.cs`, `TimedSaveSettings.cs`, `WindowsSpatialMigrationFileSystem.cs` | Footprint bounds, configuration, directory operations |
| 7 | `Scripts/UI/ProductionDungeonReplay.cs`, `ProductionDungeonForeground.cs`, `Scripts/Services/ForegroundObservation.cs` | Mostly deletions of native playback, with small changes where shared lines read native values. A native save now always shows the "retired" replay reason. The current game must behave as before (corrected after the review, F16) |
| 8 | `Tools/Presentation/fine_folder_set.py`, `development_storage.py` | A native save is kept, moved and retired only as a whole |

The main tests are `H1F4RecoveryIntegrationTests*.cs`, `FineRecordStoreTests.cs`, `FineCodecTests.cs`, `FineRuntimeCodecTests.cs` and `FineRootRecordsTests.cs` in `Assets/_Project/Tests/EditMode/`. The guards are `InactiveNativeSuccessorHasNoNewProductionCaller` (`ProductionSpatialContentLoadingTests.cs`) and `ProductionAuthorityCannotReachTheInactiveNativeSuccessor`.

## 4. Decisions the review should confirm

**Approved by the owner, with a request that the review check them**

1. **D-1.** Zero-length arrays may be shared in a capture. They are restored as `Array.Empty`.
2. **D-2.** The latest run outcome is stored once and reconnected to its history entry. No other object may be shared between records.
3. **D-3.** One configured limit (256) for all lists, instead of one for each list.
4. **Four manifest fields** (`PriorRoot`, `PriorTranscript`, `OpportunityPredecessor`, `ScheduleProfile`) cannot be checked when a save is opened. They are checked before a save is written, and the receipt binds the document.
5. **Store without its document** is refused on the native paths only. The shared probe follows in PR 2.
6. **The guard change** of 2026-12-22: the removal only lowered counts, and every way to start the running dungeon is pinned. Compared with `main`, this PR raises one count: `OpenFineBootstrap` from 1 to 2, because deleting a save first opens it to check it (corrected after the review, F16).

**Implementation choices, not decided by the owner in detail**

7. A visit's identity derives from the save's id and the dungeon time. No rule reads it.
8. A save compares the runtime field by field. The wider comparison, with its text and bytes, is kept in tests.
9. A dungeon without a room is saved with `fine.root.empty.v1`.
10. Opening a save with purchases does not need the price list.
11. Opening a save is one step and is not spread over frames.
12. A player action while the dungeon is not running uses the same steps on the calling thread. The room editor uses it.
13. Soak membership: two cases at `fcf48a9f`, three now, listed in `Docs/testing/soak-dependencies.json`.

## 5. Known limits

- **Five floors.** The time targets were met on two floors. The estimate for five floors misses them. Splitting the save by floor is a public-release blocker.
- **Updates.** A game update or balance change would stop existing native saves from opening. This is a public-release blocker.
- **Not covered:** phones, IL2CPP, low-end PCs, and editing during the screen measurement.
- **Carried to PR 2, before activation:** connecting the game, the player actions that native play does not have yet (research, monster upgrades, renovation, closing a floor), and everything else in [section 11 of the checklist](Requirement-Checklist.md#11-required-in-activation-pr-2-before-activation).

## 6. Test results

All on the code head `fcf48a9f`, Unity 6000.3.2f1, one Windows PC, 2026-12-22. No test failed and nothing was rerun.

| Run | Result | Time, with start and final checks |
| --- | --- | --- |
| Compile and discovery | Passed. 3,195 EditMode and 4,643 PlayMode tests found | 1.5 min |
| **Full regular suite, EditMode** | 3,192 passed, 1 expected skip, 0 failed | 1 h 36 min |
| **Full regular suite, PlayMode** | 4,631 passed, 10 expected skips, 0 failed | 41 min |
| Impacted EditMode groups g1 and g10 | 219 of 219 and 224 of 224 passed | 9 min and 23 min |
| Python tool tests | 217 of 217 passed | 1 min |

The skips are the ones known from earlier regular runs: one non-Windows case in each mode, eight boot tests that need EditMode, and one that needs a Windows player.

Ten slowest tests of both runs, in seconds:

| Seconds | Mode | Test |
| ---: | --- | --- |
| 1,743 | EditMode | `LivingDungeonTwoFloorEditorProductionProfile` |
| 380 | EditMode | `LivingDungeonSingleFloorEditorProductionProfile` |
| 250 | EditMode | `ForegroundPerformanceSustainedProduction68Runs` |
| 187 | PlayMode | `AutomaticProductionPartyCanChooseASurvivingFloorOneExitWithTwoCapturedFloors` |
| 187 | EditMode | `AutomaticProductionPartyCanChooseASurvivingFloorOneExitWithTwoCapturedFloors` |
| 115 | PlayMode | `SyntheticTaggedFloorScaleRetainsEngineOrderingAndReconstruction(100,5)` |
| 115 | EditMode | `SyntheticTaggedFloorScaleRetainsEngineOrderingAndReconstruction(100,5)` |
| 92 | EditMode | `LivingDungeonTwoFloorFocusedFourRuns` |
| 82 | PlayMode | `PhaseThreeLifecycle_EmitExactCompleteSaveMeasurements` |
| 82 | EditMode | `PhaseThreeLifecycle_EmitExactCompleteSaveMeasurements` |

**Owner decision, 2026-12-22: change of test order for `fcf48a9f`.** After impacted EditMode groups g1 and g10 (the first two in run order), the full regular suite runs once instead, selected by category (`!Soak`) with no list of test names: EditMode, then PlayMode. It replaces the other 9 impacted EditMode groups, all 13 PlayMode groups, and the extra replay and screen tests of the current game (69 EditMode, 71 PlayMode).

- Reason: with about 200 names in a group, Unity spends about 10 minutes for each group on work other than running tests.
- Coverage was checked against discovery before the change. All 2,337 EditMode and 2,869 PlayMode tests that were selected are in the regular suite (3,193 and 4,641 tests). None is missing.
- The results of the impacted groups that passed are kept.
- After a failure, only that test and the tests the fix could affect are rerun.
- The test tools are unchanged.

The two soak tests are not in the regular suite and were never in the impacted selection. The soak tier has not run. It and the merge-candidate runs still need the owner's go-ahead.

## 7. What the review decides

- Whether the code matches the approved design and the registry.
- Each numbered item in section 4.
- Whether any deleted test left something unproved ([the removal record](Removed-Per-Event-Saving-2026-12-22.md)).
- Whether the PR may go on, or what must change first. (The review allowed it. The native integration, A4, then moved to PR 2.)
