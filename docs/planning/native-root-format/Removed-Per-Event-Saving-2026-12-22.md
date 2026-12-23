# Removal of saving at every event, 2026-12-22

The owner approved this removal on 2026-12-22, together with the matching change to the inactive-path guard. It is part of the [timed-save design](Timed-Save-Design-2026-12-22.md), section 9. This record says what was deleted, what each deleted or changed test proved, and which test proves it now.

## 1. What was removed

| Removed | Replaced by |
| --- | --- |
| Publishing a save at every observation, event and admission | One complete save every few seconds, and one per player action (`FineLiveDungeon`, `TimedSaveWriter`) |
| Recorded inputs after a root, and replaying them to open a save | Every save after creation is a complete root. Opening restores it |
| Proving a root by replaying its predecessor, and catching up while play goes on | The save is reloaded from its own bytes and compared before it is written |
| The root threshold `retention.occupied.v1` and its content row | Not needed: every save is a root |
| Detailed playback of finished native runs | Not available, by owner decision. Reports and Analysis stay |
| The older record publication, with its second read of every record and its quarantine | The timed-save writer |
| Opening a save in slices | Opening no longer replays history, so it is one step |

**Kept and extended.** Two gaps in the timed saves showed up during the removal, because only the old path covered them:

- **A dungeon without a room.** Time passes and ticks are credited before the first room exists. The running dungeon can now run and save in that state, with the existing `fine.root.empty.v1` format, and building the first room is an ordinary player action.
- **Purchase permission.** Only the old path checked that a purchase is allowed (online, and not waiting for verification). The running dungeon now makes the same check.

A third defect was found and fixed: letting a visitor in by hand added an entry to an in-memory list with a fixed limit, so a very long session would have refused further visitors.

**Formats.** No byte format changed. A save still carries its input count, which is now always zero, and a reader refuses any other value. Removing the threshold row changes the rules hash once, as the design says. No player holds a native save.

## 2. The guard

`InactiveNativeSuccessorHasNoNewProductionCaller` pins every production reference to native code by file and count.

- **Lowered or gone:** the counts of the deleted code. The removal raised no count. (Compared with `main`, one count of this PR is higher: `OpenFineBootstrap` went from 1 to 2 in an earlier commit, because deleting a save first opens it to check it.)
- **New rows:** every way to start the running dungeon or to write a native save: `BeginLive`, `FineLiveDungeon`, `RunningDungeon`, `.Run()`, `BuildSave`, `SavedDungeon`, `TimedSaveWriter`, `CommitFineAction`, `CreateFine` and `TimedSaveSettingsLoader`. None has a caller outside the native files.
- **Added after the code review (F16):** `DeleteFineFolderSet` and `ResumeFineFolderSetDeletion`.
- `ProductionAuthorityCannotReachTheInactiveNativeSuccessor` is unchanged.

The replay screen test now requires that the replay screen has no write authority at all.

## 3. Tests

**S** marks a soak case. Names are methods of `H1F4RecoveryIntegrationTests` unless another class is given.

### Moved: the same behavior, now through the timed saves

| Before | Now |
| --- | --- |
| `H1FineARootWithARunningVisitorScheduleKeepsAcceptingTime` | `H1FineASavedDungeonWithARunningVisitorScheduleKeepsAcceptingTime` |
| `H1FineFullLayoutWithStorageFilledToTheRecordCapRootsReopensAndContinuesExactly`, and the two storage-only cases | The same names with `SavesReopens` in place of `RootsReopens` |
| **S** `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsRootReopenAndContinueExactly` | **S** `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsSaveReopenAndContinueExactly` |
| `H1FineRootOverARecordLimitIsRefusedAndPlayContinues` | `H1FineASaveOverARecordLimitIsRefusedAndPlayContinues` |
| `H1FineStoreSessionLockGuardsOpenCreationAndEveryPublication` | `H1FineStoreSessionLockGuardsOpenCreationAndEverySave` |
| `H1FineRootReadbackThatFindsARecordMissingOnDiskRefusesAndDoesNotRetire`, `FineRecordStoreTests.ReadbackThatFindsANewRecordMissingOnDiskRefusesAndDoesNotRetire` | `H1FineASaveWhoseNewRecordCannotBeReadBackFailsAndKeepsTheOldSave`. Each record is read once, right after it is written |
| `H1FineNativeBootstrapWindowsRetainsExactSaveAndReceipt`, `H1FineFolderSetDeletion...`, `H1FineFolderSetCopy...`, `H1FineRootKeepsOnlyDeclaredFloorLists...`, `H1FineHistoryAndFinishedExpeditions...`, `H1FineAListOverTheConfiguredLimit...` | Same names. The pinned canonical text changed because the test plays a different length of time, not because the engine changed |
| `H1FineNativeAcknowledgedStarterBuildsAuthoredRouteAndColdReopens` (3 cases) | Same name, 2 cases. The in-memory crash case now runs on real Windows files. See the note on prices below |
| `H1FineNativeFloorShellRequiresEntitlementAndPaysCanonicalBasis`, first two cases | Same name and cases |
| `H1FineNativeConcurrentColdReopenAndWaitingLanding` | Same name, now its own test. It also compares with a twin that was never saved |
| `H1FineOccupiedRootPreservesConcurrentExecutionAndContinuation` | Forged saves, every field and record corrupted once: `H1FineForgedSavesOfConcurrentPartiesAreRefused`. Identical continuation: `H1FineNativeConcurrentColdReopenAndWaitingLanding` |
| `FineRecordStoreTests`: each record written once, exact cleanup, listing and capacity limits, a failed save tried again, a stale head, a failed cleanup | `ASaveWritesEachRecordOnce...`, `CleanupDeletesOnlyExact...`, `AStoreOverItsFileLimit...`, `AFailedSaveLeaves...`, `AStaleHeadOrAReleasedLock...`, `AFailedCleanupNever...` |
| `NativeReferenceWireRoundTripsOwedWorkAndOrderedSameTimeCommands` | `NativeReferenceWireRoundTripsOwedWorkExactly` |
| `H1FineRootTransitionReferenceRetainsFractionalBoundaryAndValidatesSuffix` | `H1FineRootReferenceKeepsAFractionalBoundaryAndNothingMayFollowIt` |
| `NativeRetentionReasonsAreStableAndLocalized` | `NativeReplayReasonsAreStableAndLocalized`. The capacity message is gone with the capacity |

### Replaced: another test proves the property

| Before | What it proved | Proved now by |
| --- | --- | --- |
| `H1FineNativeBootstrapPublishesAndColdReopensAcceptedInputWithoutCredit` | A new save refuses unresolved evidence; a save opens only with its own receipt; part of a tick earns nothing; every crash point recovers | `H1FineNativeNewSaveRefusesUnresolvedEvidenceAndADocumentWithAnotherReceipt`, `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom` |
| `H1FineNativeProcessedCutColdReopensAndCreditsPassiveTickOnce`, `H1FineEmptyRootColdTransitionPreservesOwedTickAndPrefix` | Every tick is credited once in a dungeon without a room, across saves, competing writers and an interrupted receipt | `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom` |
| `H1FineInputReceiptDistinguishesAlternativeAcceptedHorizon`, `FineNativeReferenceNeedsIndependentAcceptedInputEvidenceAfterH1Cleanup` | Of two valid saves that could follow, only the one with the receipt opens | `H1FineNativeNewSaveRefusesUnresolvedEvidenceAndADocumentWithAnotherReceipt` |
| `H1FineInputReceiptColdRecoveryAtEachDurableUpdateBoundary`, `H1FineRootTransitionSelectsExactCommittedPairAtEachDurableBoundary`, `H1FineRootTransitionRecoversExactlyFromAnInterruptionAtEveryStage` | A crash at any step leaves exactly the old or the new save | `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave`, `H1FineTimedSaveErrorAtEveryStepReportsWhatIsOnDiskAndTheNextSaveWorks` |
| `H1FineRootTransitionRejectsStalePredecessorAndChangedState` | A receipt follows only its predecessor, and nothing moves back | `H1FineReceiptFollowsOnlyItsExactPredecessorAndNeverMovesBack` |
| `H1FineStaleAndCompetingRootPublicationsAreRefusedAndCaughtUp` | A save built on a replaced save is refused; play continues meanwhile | Refusal: `H1FineNativeDungeonWithoutARoom...`, `FineRecordStoreTests.AStaleHeadOrAReleasedLock...`. Play during a save: `H1FineThreadedPlayWithSavesAndActionsEqualsTheSamePlayOnOneThread` |
| **S** `H1FineSustainedMixedInputs...`, **S** `H1FineSustainedOverlappingParties...`, **S** `H1FineOccupiedRootGrowth...` | Long play stays bounded; every state of an expedition is saved; unfinished expeditions cross saves; the result equals play without saves | **S** `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded` |
| `ACorruptRecordOfTheActiveDocumentRefusesThePublication...`, `ExistingDigestFilesAreAcceptedWhenEqualAndQuarantined...` | A damaged record is never overwritten silently | Changed on purpose (check, M3): the correct bytes are in memory, so the damaged file is replaced. `H1FineTimedSaveReplacesADamagedRecordFromMemory` |

### Gone with the feature

| Before | Why nothing replaces it |
| --- | --- |
| Four replay cases (`H1FineNativeReplayAuthentication...`, `H1FineNativeReplayV2...`) | Detailed playback of finished native runs was removed. That dividing time differently changes nothing is proved by `H1FineTimedSavesEveryTwoFiveOrTenSecondsGiveTheSameDungeon` |
| **S** `H1FineRetentionThresholdMeasurement`, `H1FineRetentionThresholdIsBoundTo...`, all five `FineRetentionPolicyTests` | The threshold was removed |
| **S** `H1FineTranscriptCapRefuses...`, **S** `InactiveNativeTranscriptLimitRefuses...` | There is no list of inputs that could fill up. `H1FineManualAdmissionsLeaveNoRecordThatCouldFillUp` covers the last such list |
| `H1FineRootPublicationTimeIsRecordedByPhase` | A measurement without a limit. The [early measurement](Timed-Save-Early-Measurement-2026-12-22.md) replaces it |

### Changed behavior to confirm in the code review

1. **Prices.** Opening a save with purchases no longer needs the price list. A save holds the result of a purchase and does not repeat it. Buying still checks the price list.
2. **Opening is one step.** It could be spread over frames before, because it replayed history. It now takes roughly 0.1 to 0.25 seconds in the Editor.
3. **The template record** is compared again when a save is reloaded. The first version of the timed saves had dropped that comparison. The forged-save test found it.

### New tests

`H1FineTheRunningDungeonStartsFromANewSaveAndBuildsItsFirstRoom`, `H1FineBuyingWithoutPermissionIsRefusedWithTheDungeonRunningOrNot`, `H1FineManualAdmissionsLeaveNoRecordThatCouldFillUp` and `H1FineTheTimeServiceAdoptsOnlyLaterSavesOfItsOwnDungeon`. The last one covers what the room editor uses when it saves. Before, only the deleted tests called it, on the way to something else.
