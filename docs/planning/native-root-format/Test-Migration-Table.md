# Old tests and the native system (activation PR 2)

Owner correction 2 of 2026-12-23: before step 13 every test that depends on the old save system or the old screens is listed here as still valid, moved, or replaced by a named test. No test is deleted or skipped silently. This file grows with steps 3, 5, 7 and 9. **It is not complete yet.** The rows below cover steps 3, 5, 7, 8 and 9.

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

**Step 7: research, levels, refunds, the second floor, visits that end, results.** The old tests stay valid for the normal game until step 13.

New tests: `H1F4RecoveryIntegrationTests.VisitsEnd.cs` and `H1F4RecoveryIntegrationTests.Progress.cs`, and four in `NativePreviewSceneTests`: `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `MonsterIsBoughtWithLevelsUpgradedAndRetired`, `ResearchIsStartedContinuedAndClaimed`, `OlderScreenInformsAboutANewDungeonAndChangesNothing`.

| Old test | What it checks | Native test | Still missing for native play |
| --- | --- | --- | --- |
| `R0ResearchPrerequisiteNativeShellBlocksWithoutResearchWrite`, `R0ResearchPrerequisiteRequiresAutomaticTerminalSettlement` | Research needs a finished visit | `ResearchIsStartedContinuedAndClaimed` | Nothing |
| `R0ResearchStartProgressClaimAndReopenUseCommittedPublication`, `R1ResearchProductionEntryReflectsPaidForegroundLifecycle` | Start, progress, claim, there after reopening | `ResearchIsStartedContinuedAndClaimed` | Nothing |
| `R0ResearchStartProvenRollback`, `R0ResearchClaimProvenRollback`, `R0ResearchStartUncertainRecovery`, `R0ResearchClaimUncertainRecovery`, `R0ResearchForegroundRollbackBlocksAction` | Research when saving fails | The general tests of a stopped dungeon and of a crash at every step of a save. Research is an action like every other | Nothing |
| `GraphicalFloorsConstructionRequirementsBlockersRefreshAndReopen`, `GraphicalFloorsConfirmationCancellationAndChangedSelectionAreSafe` | Building a floor, its price and permit | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `H1FineEveryOfferedLayoutOfTheSecondFloorWorks` | Several rooms in the first layout: `SecondFloorIsPlannedClosedAndOpenedAgain` (step 9) |
| `GraphicalFloorsLifecycleUsesProductionSelectionAndRefreshesInPlace` | Opening, closing and reopening a floor | `SecondFloorIsBuiltLaidOutOpenedAndFilled` (opening) | Closing and reopening: `SecondFloorIsPlannedClosedAndOpenedAgain`, `H1FineTheSecondFloorClosesAndOpensAgain` (step 9) |
| `RoomContentMapReassignmentCategories`, `RoomContentMapReassignmentCapacity` | Moving content to another floor | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `H1FineOneDraftMovesItemsBetweenFloorsAndChangesBoth` | Another room on the same floor: `RoomsAreBuiltMovedAndRemovedOnTheScreens` (step 9) |
| Monster levels, upgrades and retirement in the Monsterology tests | Prices, limits, refunds | `H1FineLevelsAndRefundsFollowTheCurrentRules`, `H1FineAMonsterThatAPartyMayStillMeetIsNotRaised`, `MonsterIsBoughtWithLevelsUpgradedAndRetired` | Nothing |
| `RunHeatDelta`, `LootExtraction` and attraction rules | The results of a visit | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame`, `H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame` | Long play in both systems (step 11) |
| `GraphicalFloorsControlsRemainReachableAtSupportedSizes`, `R1ResearchExpandedProjectTitleFitsSupportedPhoneTextSizes` and the other layout tests | Screen sizes and large text | The screens are the same ones, so these tests stay valid. The new native buttons are clicked only when they are visible and enabled | Phone sizes of the native editor. The owner redoes that screen later, so this is checked in step 11 |

**Step 8: save format, building while adventurers are inside, walking monsters.** No test of the normal game changed. These native tests changed, because the rule they checked changed:

| Test before | Now | Why |
| --- | --- | --- |
| `H1FineASaveWithMorePlacesThanReadingAllowsNeverReplacesAGoodOne` | `H1FineTheMostPlacesFitAndAnImpossibleOneNeverReplacesAGoodSave` | A party that has seen everything now fits, so the old case cannot happen any more |
| `H1FineNativeAcknowledgedStarterBuildsAuthoredRouteAndColdReopens` | Same name. It expected that building with a party inside is refused. Now it proves that building works and that the party's bodies stay the same | Owner decision D1 |
| `FineDetachedForegroundDeliberateExitDistinguishesBypassedThreats`, `FineDetachedForegroundReconstructsTwoEndogenousExpeditionsAcrossVacancy` | Same names. They expected that an untouched trap prevents success | Loss L4, owner order of 2026-12-24 |
| `H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame` | Same name. The visit before now counts as a failure in every tier, because after a success the shortest time between two parties is reached in every tier | Loss L4 |

New tests: `FineCellSetTests`, `FineRootLimitDerivationTests`, `H1F4RecoveryIntegrationTests.OccupiedBuilding.cs`, `H1F4RecoveryIntegrationTests.WalkingMonsters.cs`.

**Step 9: renovation, side branches, closing a floor.** The old tests stay valid for the normal game until step 13. The layout rules themselves are the same code in both systems, so their many unit tests protect both.

New tests: `H1F4RecoveryIntegrationTests.Renovation.cs`, and three in `NativePreviewSceneTests`: `RoomsAreBuiltMovedAndRemovedOnTheScreens`, `SideBranchIsDrawnFilledAndTakenAway`, `SecondFloorIsPlannedClosedAndOpenedAgain`.

| Old test | What it checks | Native test | Still missing for native play |
| --- | --- | --- | --- |
| `MovesExistingStructuresWithProductionPointers`, `TransactionalRoomConstructionProductionPreviewConfirmSaveRecovery`, `PhaseSevenA5GraphicalRoomInvalidCorrectionEconomyAndAtomicSave` | Placing, moving and rotating rooms, wrong places, prices, saving | `RoomsAreBuiltMovedAndRemovedOnTheScreens`, `H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices` | Nothing |
| `TransactionalRoomConstructionLayoutsLocalizationAndResume`, `PhaseSevenA5ExperimentationOriginRecoveryAndInsufficientManaKeepDraft`, `PhaseSevenA5InvalidRecoveryRestoresFootprintReasonAndDiscard` | An unfinished draft is there after a restart | `RoomsAreBuiltMovedAndRemovedOnTheScreens` | Nothing |
| `NativeConstructionAuthorsMiddleInsertionAndReopens`, `NativeConstructionReachesUninvestedMiddleDoorway`, `CombinesBothCornerDoorwaysThroughMapAndSavesConvertedConnection`, `CompletesNewManualFallbackAndContinuesSequentialReconstruction` | A room in the middle, doorways, hallways one after another | `RoomsAreBuiltMovedAndRemovedOnTheScreens`, `H1FineRoomsBuiltAtRandomLoseNothing` | The panel for one room between two others is not offered. The player places the room and taps the rooms in order |
| `ManipulatesFloorTwoDoorwaysSectionsBendsAndTiles` | Building on the second floor | `SecondFloorIsPlannedClosedAndOpenedAgain`, `H1FineTheSecondFloorStartsWithSeveralRooms`, `H1FineOneDraftBuildsOnBothFloors` | The bends of a hallway by hand: the controls are the same ones, no native test clicks each of them |
| `AuthorsStraightAndBentOptionalCorridorsThroughProductionMap`, `ReopensAndExtendsAnInferredOptionalCorridorThroughProductionMap` | Side branches | `SideBranchIsDrawnFilledAndTakenAway`, `H1FineASideBranchCanGoWhileAPartyIsInIt` | Nothing |
| `RequiredCorridorTrapManagementPersistsThroughSaveChanges` | Traps in hallways when the hallway changes | `H1FineAHallwayThatLeadsElsewhereGivesItsTrapBack`, `SideBranchIsDrawnFilledAndTakenAway` | Nothing |
| Branch decision tests (`BranchDecisionResolver`) | A party enters or skips a side branch | `H1FineAPartyDecidesWhetherItEntersASideBranch` | Comparison of the numbers (step 11) |
| `Gd66GameRootBootIntegrationTests.StructuralConstructionThroughRealRootPersistsPublishesAndClearsPreview`, `StructuralMovementThroughRealRootPersistsPublishesAndReopens`, `StructuralReplacementThroughRealRootPersistsPublishesAndReopens` | Building, moving and replacing on the developer screen | The native tests of rooms above | The developer screen itself builds nothing in native play. Players use the main screen |
| `StructuralDeletionThroughRealRootPersistsPublishesAndPresents`, `StructuralDeletionMissingRuntimePolicyFailsClosedThroughRealRoot`, `BootstrapDeletionPresentationLocalizesReturnedRemovedAndAllBlockingContentWithoutRawIds` | Removing a room, contents to storage, texts | `H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices`, `RoomsAreBuiltMovedAndRemovedOnTheScreens` | Nothing |
| `StructuralRenovationPersistenceFailureDoesNotPublishOrReplaceSession` | A failing save while building | `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave` (with rooms built), the general tests of a stopped dungeon | Nothing |
