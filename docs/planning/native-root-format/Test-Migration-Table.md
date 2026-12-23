# Old tests and the native system (activation PR 2)

Owner correction 2 of 2026-12-23: before step 13 every test that depends on the old save system or the old screens is listed here as still valid, moved, or replaced by a named test. No test is deleted or skipped silently. This file grows with steps 3, 5, 7 and 9. **It is not complete yet.** The rows below cover steps 3 and 5.

Until the switch-over (step 13) the normal game keeps the old system, so every old test below still runs and stays valid.

New tests of step 3:

- Scene: `NativePreviewSceneTests` (real scene, real threads, real save folder of an isolated product).
- Logic: `H1F4RecoveryIntegrationTests.NativePreview.cs`.
- Guard: `ProductionSpatialContentLoadingTests.NativeStartIsOnlyPossibleInThePreview`.
- Speed check and equal bytes: `NativePreviewSceneTests.SpeedCheckReportsAndPlayingOnGivesTheSameBytes`.

| Old test | What it checks | Native test | Still missing for native play |
| --- | --- | --- | --- |
| `FirstRoomConfirmationUsesCanonicalPlacementAndReopens` | First room, free, there after reopening | `NewDungeonIsBuiltFilledVisitedLeftAndReopened` | Nothing for step 3 |
| `RoomContentProductionParity`, `RoomContentSequentialLootDraft`, `RoomContentRepeatedLootInstances`, `RoomContentRepeatedTrapInstances` | Placing content, several in one draft, save | `NewDungeonIsBuiltFilledVisitedLeftAndReopened`, `H1FinePreviewCreatesPlaysClosesAndReopensItsOwnSave`, `H1FinePreviewDraftHoldsSeveralChangesThroughUndoAndACrash` | Filling a room up to its limit on the screen (step 7) |
| `RoomContentInputAndResume`, `ValidRecoveryResumeKeepsCanonicalAndManaUnchanged`, `ProductionShellValidRecoveryResume` | A draft is still there after a restart | `DraftIsUndoneKeptAcrossALeaveAndDiscarded`, `H1FinePreviewDraftHoldsSeveralChangesThroughUndoAndACrash` | Touch input on the native editor (step 7) |
| `ValidRecoveryDiscardFailureRemovesResumeAndAllowsRetry`, `ProductionShellValidRecoveryDiscardAndDeleteRetry` | Discarding a draft, also when the file cannot be deleted | `DraftIsUndoneKeptAcrossALeaveAndDiscarded` | A failing delete on the native screen (step 7) |
| `RoomContentCompactMove`, `RoomContentMapReassignmentCategories`, `RoomContentMapReassignmentCapacity`, `RoomContentMapReassignmentInput`, `RoomContentReassignmentAndConstruction` | Moving content inside a room and to another room | `NewDungeonIsBuiltFilledVisitedLeftAndReopened` (inside a room) | Other rooms and other floors (steps 7 and 9) |
| `RoomContentLootRejectionReasons`, `RoomContentUatGridAndInvalidFootprints` | Why a place is refused | `H1FinePreviewDraftHoldsSeveralChangesThroughUndoAndACrash` (a refusal has a reason) | Every reason on the screen (step 7) |
| `RoomContentUatBrowserAndTargets`, `RoomContentUatMeasuredPlacementLayout`, `RoomContentCompactPlacementAndOverflow` | Layout and reach of the controls | Scene tests refuse to click a control that is hidden or disabled | Screen sizes, large text and phone layouts (step 7) |
| `UnresolvedRecoveryRetainsResolutionAndFailedDeleteCanRetry`, `ProductionShellUnresolvedRecoveryAndDeleteRetry` | A save that does not open | `FailedStartKeepsTheSaveAndLetsGoOfIt`, `H1FinePreviewFailedStartsReleaseTheSaveAndChangeNothing` | The way back to the previous save (step 6) |
| `LivingDungeonB3B2ProvenRollbackRetriesThroughRealSaveBarrier`, `LivingDungeonB3B2UncertainRollbackKeepsRealRootRecoveryLatch` | Play stops when saving fails, and goes on after Retry | `StoppedDungeonSaysSoAndRetryGoesOn`, timed-save tests of PR 1 | Nothing for step 3 |
| `LivingDungeonB3B2AutomaticSceneLoopSettlesAndAdmitsAgainstCommittedEdit` | Visitors come by themselves and results are shown | `NewDungeonIsBuiltFilledVisitedLeftAndReopened` | Comparison of the numbers (step 11) |

**Step 5: messages, pause, time away, closing.** The old tests stay valid for the normal game until step 13.

New tests: `H1F4RecoveryIntegrationTests.TimeAway.cs`, and four in `NativePreviewSceneTests`: `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart`, `ValuesWrittenByTheMainThreadAreNeverSaved`, `EveryNativeRefusalCodeHasAText`, `SaveThatWindowsHoldsHasItsOwnMessage`.

| Old test | What it checks | Native test | Still missing for native play |
| --- | --- | --- | --- |
| `NormalPlayerFacingCompositionsIncludeLocalizedOfflineResult`, `ProductionLocalizationContainsAllOfflineSummaryKeys` | The message about time away | `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart` | Nothing |
| `OfflineFundingConsumesTimestampAndRecoveryTogetherWithoutASecondGrant`, `FailedRecoveryPublishesNothingAndRetryDebitsOnlyOnce` | Mana and healing for one absence, exactly once | `H1FineTimeAwayIsCreditedExactlyOnce`, `H1FineACrashAtAnyStepOfTheNextSaveCreditsTheAbsenceOnce`, `H1FineAnAbsenceHealsRepairsAndContinuesResearch` | Comparison of the numbers (step 11) |
| `OfflinePaidResearchSettlesOriginalAndResidualOnceAndReopensReady` | Research during an absence | `H1FineResearchDuringAnAbsenceFollowsTheCurrentRule` | A native save with running research (step 7) |
| `BackwardClockBootSavePreservesDurableBoundaryAcrossReopen`, `InvalidClocksCannotMutateSampleOrManufacturePreciseRecoveryEntry` | A wrong PC clock | `H1FineTimeAwayIsCreditedExactlyOnce`, `H1FineClockChangesAndDroppedTimeNeitherBlockNorEarnAndPauseAndQuitSave` | Nothing |
| `PauseResumeReanchorsWithoutBackgroundLogicalCredit`, `PauseResumeAppliesOnceAndRepeatedResumeDoesNotReplay`, `ResumePersistenceFailureKeepsSimulationPausedAndRetryDoesNotDuplicate` | Pause and resume | `H1FineManyQuickPausesCreditTheSameAsOneAbsence`, `NewDungeonIsBuiltFilledVisitedLeftAndReopened` | Nothing |
| `PauseQuitAndFrameDelaysPreserveUnfinishedCommittedPrefix` | Quitting | `H1FineClosingAfterAStopFinishesTheSaveOrSaysThatItCouldNot` | Closing a Windows build with the X (step 12) |

`H1FineStartingTheDungeonEndsEveryOtherWriterAtOnce` used the old native editor, which no longer exists. It now proves the same rule for the draft store, the quote and both kinds of save.
