# Old tests and the native system (activation PR 2)

Owner correction 2 of 2026-12-23: before step 13 every test that depends on the old save system or the old screens is listed here as still valid, moved, or replaced by a named test. No test is deleted or skipped silently. This file grew with steps 3, 5, 7, 8 and 9. **Complete since step 11:** the last part lists every file.

**Since the switch-over (step 13, 2026-12-27) the game only starts the native dungeon.** No old test was deleted or skipped for it. Tests with their own product name (`... B3B2 Smoke ...`) can still start the system before it in the Editor and in development test programs, so groups C to H below still run until the old code is deleted. They then prove nothing about the game that a player starts. That is what the native tests are for. A release build does not contain the old start.

**The old code is deleted now** (pull request after PR #291). Groups D to H are gone with it, and the part of group C that was about the old save. [The last part](#deleted-with-the-old-code-2026-12-27) says exactly what went.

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

## Step 11: the complete list (2026-12-25)

Made from the code by a script, then sorted by hand. It covers every test file that uses the save data, the start of the game or the screens: **197 files**. The numbers count test methods. One method can run several cases.

| Group | Files | Methods | What happens |
| --- | --- | --- | --- |
| A. Rules that both systems share | 68 | 875 | Stay valid, nothing to do |
| B. Native play | 20 | 157 | New tests of this PR, stay |
| C. Mixed: the rule is shared, the saving is the old way | 28 | 702 | Stay valid until the old code is deleted. Then the part about the rule stays and the part about the old save goes |
| D. Old writer and old clock | 40 | 495 | Stay valid until the old code is deleted. Each has a native replacement |
| E. Reading old saves | 18 | 272 | Recognising and refusing stays. Upgrading goes with the old code |
| F. Real screens with an old save | 16 | 358 | **Before the switch-over: replaced or moved, see below** |
| G. Detailed replay | 3 | 33 | Goes. The owner approved on 2026-12-22 that native play has no detailed replay |
| H. Buttons of the older developer screen | 4 | 29 | Go with these buttons |

**No test is deleted or skipped before the switch-over.** The plan expected that group F can no longer run after it. **It can:** see the first paragraph of this file. So the replacement of each test was checked while the old test still ran.

### F. The screen tests, one by one

The official runner starts most of them under a second name in `PhaseSevenA4ProductionShellPlayModeTests`. So the same check often appears twice here.

**The 101 open screen tests, done in step 11b (2026-12-26).** Step 11 found that 101 old screen tests (55 of them only second names, started by the official runner) had no native test yet. Owner rule of 2026-12-26: build towards new features and do no work twice. The owner redoes this screen, and milestone 7 modernizes the interface. So the new tests check what a player needs on any screen, and not how the present one looks: every button can be reached and tapped, every text is a text, a draft is never lost by accident, and looking around changes nothing. Result: 89 replaced, 7 wait for the new screen, 5 go. The new tests are in `NativeScreensSceneTests.cs`.

| Tests | Result | Native test, or what is left to do |
| --- | --- | --- |
| `FirstRoomConfirmationUsesCanonicalPlacementAndReopens` | Replaced | `NewDungeonIsBuiltFilledVisitedLeftAndReopened` |
| `SceneClockEligibilityRejectsOwnerProductAndNonBatchContext`, `SceneClockInvalidMonotonicFailsClosed`, `SceneClockInvalidUtcFailsClosed`, `SceneClockNativeFractionAndOwnerRemainBound`, `SceneClockQualificationAdvanceRetainsTheCanonicalOwner`, `SceneClockRepeatedFractionalOrdinaryCutsDoNotDuplicateCredit` | Replaced | The test clock of the old scene. Native scene tests use the real clock |
| `CombinesBothCornerDoorwaysThroughMapAndSavesConvertedConnection`, `CompletesNewManualFallbackAndContinuesSequentialReconstruction`, `MovesExistingStructuresWithProductionPointers`, `NativeConstructionAuthorsMiddleInsertionAndReopens`, `NativeConstructionReachesUninvestedMiddleDoorway`, `TransactionalRoomConstructionProductionParity`, `TransactionalRoomConstructionProductionPreviewConfirmSaveRecovery` | Replaced | `RoomsAreBuiltMovedAndRemovedOnTheScreens` |
| `AuthorsStraightAndBentOptionalCorridorsThroughProductionMap`, `ReopensAndExtendsAnInferredOptionalCorridorThroughProductionMap` | Replaced | `SideBranchIsDrawnFilledAndTakenAway` |
| `ManipulatesFloorTwoDoorwaysSectionsBendsAndTiles` | Replaced | `SecondFloorIsPlannedClosedAndOpenedAgain`. No native test clicks every bend of a hallway |
| `ActualSceneNormalEditMoveInvalidSaveDiscardAndTextModes`, `ProductionShellNormalEditMoveSaveDiscardAndTextModes` | Replaced | `NewDungeonIsBuiltFilledVisitedLeftAndReopened`, `DraftIsUndoneKeptAcrossALeaveAndDiscarded` |
| `ExplicitDeleteQuiescesProductionShellAndFreshBootHasNoDraft`, `ExplicitDevDeleteQuiescesCanonicalRuntimeAndFreshRootCreatesNativeSave`, `ProductionShellExplicitDeleteQuiescenceAndFreshBoot` | Replaced | `NewDungeonReplacesTheOldOneAfterAQuestion` |
| `ProductionShellUnresolvedRecoveryAndDeleteRetry`, `UnresolvedRecoveryRetainsResolutionAndFailedDeleteCanRetry` | Replaced | `FailedStartKeepsTheSaveAndLetsGoOfIt`, `DamagedSaveIsReplacedByItsCopyWhenThePlayerChooses` |
| `ProductionShellValidRecoveryDiscardAndDeleteRetry`, `ProductionShellValidRecoveryResume`, `ValidRecoveryDiscardFailureRemovesResumeAndAllowsRetry`, `ValidRecoveryResumeKeepsCanonicalAndManaUnchanged` | Replaced | `DraftIsUndoneKeptAcrossALeaveAndDiscarded` |
| `LivingDungeonB3B2ActiveIdleFramesDoNotReconstructSaveOrRebuildUi`, `LivingDungeonB3B2FramesBeforeCachedBoundaryDoNotReconstructOrPublish` | Replaced | The approved speed limits (step 11) and `SpeedCheckReportsAndPlayingOnGivesTheSameBytes` |
| `LivingDungeonB3B2AutomaticSceneLoopSettlesAndAdmitsAgainstCommittedEdit`, `LivingDungeonB3B2LiveFloorActionsValidateAfterTheirElapsedTimeBarrier`, `LivingDungeonB3B2ResumeCompletesSeveralBoundedPassesBeforeRunningAgain`, `LivingDungeonB3B2SuspendedDrainRecognizesItsDurablyPersistedPauseBoundary` | Replaced | `NewDungeonIsBuiltFilledVisitedLeftAndReopened`, `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart` |
| `LivingDungeonB3B2ProvenRollbackRetriesThroughRealSaveBarrier`, `LivingDungeonB3B2UncertainRollbackKeepsRealRootRecoveryLatch` | Replaced | `StoppedDungeonSaysSoAndRetryGoesOn` |
| `LivingDungeonB3B2LiveLabelsSessionReplayAndLargeLayoutsObserveOnlyCommittedState`, `LivingDungeonB3B2PresentationSnapsGapsAndInterruptionsAndHidesUnknownGeometry`, `LivingDungeonB3B2RecordedAdjacentMovementInterpolatesWithoutCanonicalEffects` | Replaced | Movement of adventurers on the map: native play has its own display. `NewDungeonIsBuiltFilledVisitedLeftAndReopened` |
| `R0ResearchClaimProvenRollback`, `R0ResearchClaimUncertainRecovery`, `R0ResearchForegroundRollbackBlocksAction`, `R0ResearchStartProvenRollback`, `R0ResearchStartUncertainRecovery` | Replaced | `StoppedDungeonSaysSoAndRetryGoesOn`. Research is an action like every other |
| `R0ResearchPrerequisiteAutomaticSettlement`, `R0ResearchPrerequisiteNativeShellBlocks`, `R0ResearchPrerequisiteNativeShellBlocksWithoutResearchWrite`, `R0ResearchPrerequisiteRequiresAutomaticTerminalSettlement`, `R0ResearchStartProgressClaimAndReopen`, `R0ResearchStartProgressClaimAndReopenUseCommittedPublication`, `R1ResearchProductionEntryReflectsPaidForegroundLifecycle`, `R1ResearchProductionLifecycle` | Replaced | `ResearchIsStartedContinuedAndClaimed` |
| `CombatC0ProductionEvidenceExport`, `CombatC0ProductionManualRunUsesRealGeometryAndKeepsTransientDiagnostics` | Replaced | Record reference data of the old fight. None needed |
| `CombatC2ConsecutiveRunsAndReadOnlyReplay`, `CombatC2ConsecutiveRunsStartFromCommittedIndividualsAndReplayRemainsReadOnly` | Replaced | `H1FineNativeAcknowledgedStarterBuildsAuthoredRouteAndColdReopens` |
| `CombatC2ReserveAffordabilityVisibleWithoutHover` | Replaced | `TooLittleManaIsShownBeforePlacingAndWhenRefused` |
| `NormalModeMonsterAdvancementReviewsCancelsAndPurchases`, `StarterMonsterologyAdvancesOwnedDefenderAndRetainsItsIdentityOnRedeploy` | Replaced | `MonsterIsBoughtWithLevelsUpgradedAndRetired` |
| `MonsterSpriteDraggingUsesSameRoomAndAcknowledgedSaveOrDiscard` | Replaced | `MonsterIsDraggedToItsNewPlace` |
| `RoomContentLootRejectionReasons`, `RoomContentProductionParity`, `RoomContentProductionPreviewCustodySaveDiscardAndLayouts`, `RoomContentRepeatedLootInstances`, `RoomContentRepeatedTrapInstances`, `RoomContentSequentialLootDraft`, `RoomContentSequentialLootSaveBetween` | Replaced | `TwoMonstersAndTwoLootNodesGoIntoOneDraft`, `EveryKindOfTrapCanBePlaced`, `SecondMonsterAndLootNodeAreAddedInALaterEdit` |
| `RoomContentExplicitReassignmentWithConstructionAndInspectionReuse`, `RoomContentMapReassignmentCapacity`, `RoomContentMapReassignmentCapacityMoveOwnedAndDiscard`, `RoomContentMapReassignmentCategories`, `RoomContentMapReassignmentCategoriesInvalidRetryAndSave`, `RoomContentMapReassignmentInput`, `RoomContentMapReassignmentProductionMouseTouchRecovery`, `RoomContentReassignmentAndConstruction` | Replaced | `NewDungeonIsBuiltFilledVisitedLeftAndReopened`, `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `RoomsAreBuiltMovedAndRemovedOnTheScreens` |
| `RoomContentInputAndResume`, `RoomContentMouseTouchPreviewAndResumeKeepCanonicalIsolated` | Replaced | `DraftIsUndoneKeptAcrossALeaveAndDiscarded`, `NativeTouchSceneTests` |
| `RequiredCorridorTrapManagementPersistsThroughSaveChanges` | Replaced | `TrapGoesFromAChangedHallwayStraightToItsNewPlace`, `H1FineAHallwayThatLeadsElsewhereGivesItsTrapBack` |
| `CompositionSpriteReplacementPreservesPositionsIdentitiesAndSaveBytes`, `CompositionVisualCheckpoint` | Replaced | Pictures and sprites. They do not depend on the save |
| `GraphicalFloorsConfirmationCancellationAndChangedSelectionAreSafe`, `GraphicalFloorsConstructionRequirementsBlockersRefreshAndReopen`, `GraphicalFloorsLifecycleUsesProductionSelectionAndRefreshesInPlace` | Replaced | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `SecondFloorIsPlannedClosedAndOpenedAgain` |
| `ForegroundPerformanceSustainedProduction68Runs` | Replaced | The approved speed limits (step 11) |
| `NativeReopenDefersHomeUntilCanonicalRecoveryCloses`, `PassiveManaUsesConfiguredPeriodicSaveAndReopensFractionalBalance`, `SuccessfulCanonicalBootCompletionInstallsAuthorityAndEntersHome` | Replaced | `NewDungeonIsBuiltFilledVisitedLeftAndReopened` |
| `FailedBootCompletionLeavesGameplayAndHomeUninitialized` | Replaced | `FailedStartKeepsTheSaveAndLetsGoOfIt` |
| `BootstrapDeletionPresentationLocalizesReturnedRemovedAndAllBlockingContentWithoutRawIds`, `BootstrapRenovationPresentationDisclosesDownstreamRoomAndTerminalMovement`, `BootstrapRenovationPresentationDisclosesLocalizedMovementReplacementAndCapacityConsequences`, `BootstrapSameDefinitionReplacementShowsLocalizedReasonAndCannotCommit`, `CanonicalInterveningWritePublishesClearsFeedbackAndRejectsRetainedRenovation`, `StructuralConstructionThroughRealRootPersistsPublishesAndClearsPreview`, `StructuralDeletionMissingRuntimePolicyFailsClosedThroughRealRoot`, `StructuralDeletionThroughRealRootPersistsPublishesAndPresents`, `StructuralMovementThroughRealRootPersistsPublishesAndReopens`, `StructuralRenovationPersistenceFailureDoesNotPublishOrReplaceSession`, `StructuralReplacementThroughRealRootPersistsPublishesAndReopens` | Replaced | Building on the developer screen. In native play players build on the main screen: `RoomsAreBuiltMovedAndRemovedOnTheScreens` |
| `CanonicalActionFeedbackNamesEachPlacementWithoutWritingLegacyEvidence`, `CanonicalAdditiveFeedbackDoesNotClaimReplacementAndFailureDoesNotInventSuccess` | Replaced | Texts of the older screen. Its buttons do not exist in native play |
| `LivingDungeonSingleFloorEditorProductionProfile`, `LivingDungeonSingleFloorFocusedFourRuns`, `LivingDungeonTwoFloorEditorProductionProfile`, `LivingDungeonTwoFloorFocusedFourRuns` | Replaced | `H1F4RecoveryIntegrationTests.NativePlay.cs` and `NewDungeonIsBuiltFilledVisitedLeftAndReopened` |
| `TransactionalRoomConstructionInvalidCorrection`, `TransactionalRoomConstructionInvalidCorrectionAndCollapseKeepActionsVisible`, `TransactionalRoomConstructionOutOfBoundsIntentBoundsRecoverCameraAndSave`, `TransactionalRoomConstructionOutOfBoundsIntentRecoveryBoundsCameraInputAndSave` | Replaced | `AWrongPlaceSaysWhyAndLeavesAWayBack`. The buttons on small screens: `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `TransactionalRoomConstructionActualInput`, `TransactionalRoomConstructionLayoutsLocalizationAndResume`, `TransactionalRoomConstructionLocalizationLayoutsAndResume` | Replaced | `NativeTouchSceneTests`, `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)), `DraftIsUndoneKeptAcrossALeaveAndDiscarded` |
| `PhaseSevenA5MoveGuidanceLongTextAndInvalidRecovery`, `PhaseSevenA5MoveGuidanceLongTextRecovery`, `PhaseSevenA5MoveGuidanceNoAlternative`, `PhaseSevenA5MoveGuidanceNoAlternativeIsLocalized`, `PhaseSevenA5MoveGuidancePortraitLandscape`, `PhaseSevenA5MoveGuidancePortraitLandscapeAndCurrentDraft` | Replaced | `AWrongPlaceSaysWhyAndLeavesAWayBack`, `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)). The marks on every allowed place were made for the old tile grid. Native play answers for the place that the player chooses |
| `PhaseSevenA5ExperimentationAndInsufficientMana`, `PhaseSevenA5ExperimentationOriginRecoveryAndInsufficientManaKeepDraft`, `PhaseSevenA5GraphicalRoomInvalidCorrectionEconomyAndAtomicSave`, `PhaseSevenA5InvalidRecovery`, `PhaseSevenA5InvalidRecoveryRestoresFootprintReasonAndDiscard`, `PhaseSevenA5RoomMovementProductionParity` | Replaced | `AWrongPlaceSaysWhyAndLeavesAWayBack`, `RoomsAreBuiltMovedAndRemovedOnTheScreens` (prices and saving) |
| `PhaseSevenA5LongLocalization`, `PhaseSevenA5LongLocalizedRoomSheetInvalidReasonAndEconomicsRemainReadable` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) (with longer texts) |
| `LongerLocalizationWrapsWithoutLosingCriticalActions`, `ProductionShellLongerLocalization`, `ProductionShellPortraitLandscapeCutoutAndScreenshotEvidence`, `RepresentativeLayoutsKeepChromeInsideSafeRootAndCaptureEvidence` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `ProductionShellRealInputSystemChromeAndPinch` | Replaced | `LookingAroundChangesNothing` |
| `ProductionShellRuntimeThemeAndVisibleLocalizedText`, `RuntimeThemeAndLocalizedTextRenderInActualScene` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) (every text is a text). The look of the theme waits for the new screen |
| `FailedExplicitDeleteStillQuiescesProductionShellWithoutFurtherWrites`, `FailedExplicitDevDeleteStillQuiescesAndBlocksLifecycleWrites`, `ProductionShellFailedExplicitDeleteQuiescence` | Replaced | `ADungeonThatWindowsHoldsIsNotReplacedAndSaysSo` |
| `ProductionShellSelectionPreviewLifetime`, `SelectionCloseEmptyTapFloorDiscardAndCommitClearPreview` | Replaced | `LookingAroundChangesNothing` |
| `OwnerUsabilityConstructionAndContentReachability` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `AnalysisMissingLocalization`, `AnalysisMissingLocalizationUsesExistingAvailabilityFeedback` | Goes | A text that is missing in the table. `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) fails when a screen shows one |
| `AnalysisPhoneInvalidAndStaleDialogs`, `AnalysisPhoneInvalidAndStaleDialogsRemainAccessible`, `AnalysisPhoneValidDraftChoices`, `AnalysisPhoneValidDraftChoicesUseTouchButtons`, `AnalysisCleanAndModifiedDraftChoices`, `AnalysisCleanAndModifiedDraftContinueDiscardSave`, `AnalysisFailedDiscardAndFailedSaveNeverNavigateOrLoseDraft`, `AnalysisFailedTransactionsKeepDraft`, `AnalysisInvalidDraftChoices`, `AnalysisInvalidDraftOffersOnlyDiscardAndContinue`, `AnalysisPendingAndStaleDrafts`, `AnalysisPendingAndStaleSaveRemainDisabledWithDraftIntact`, `R1ResearchDraftExit`, `R1ResearchNavigationUsesDraftExitAuthority` | Replaced | `OtherScreensKeepTheDraftAndTheDungeonGoesOn`. Native play has no question with several choices here. It says that the draft must be saved or discarded first, and keeps it |
| `AnalysisPhoneNavigationAndCoveredInput`, `AnalysisPhoneNavigationSafeAreaAndCoveredInput`, `AnalysisDoesNotInterruptAuthoritativeForegroundAdmissionAndSettlement`, `AnalysisForegroundContinuity`, `AnalysisNavigationAndReopen`, `AnalysisNavigationRetainsFloorAndReadOnlySaveAcrossShellReopen` | Replaced | `OtherScreensKeepTheDraftAndTheDungeonGoesOn`, `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `AnalysisPhoneOpeningDuringReplayClosesPresentationOnly`, `AnalysisPhoneReplayExit` | Goes | Only with the detailed replay. Left out, approved on 2026-12-22 |
| `AnalysisResponsiveLayouts`, `AnalysisResponsiveSafeAreaLocalizationAndScroll`, `R1ResearchExpandedProjectTitleFitsSupportedPhoneTextSizes`, `R1ResearchPhoneTextSizes` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `VisualRunFeedbackCasualtyAndMitigatedDamageAreRecordedAndReadOnly` | Replaced | `TheActivityTellsWhyNobodyComesAndWhoDied` (survivors and deaths) and the lines for each trap (L18). The damage numbers over a figure belong to the detailed replay, which is left out |
| `RoomContentCompactAcquisitionOwnedReassignAndOverflow`, `RoomContentCompactMove`, `RoomContentCompactMoveAllCategoriesAndDraftCosts`, `RoomContentCompactPlacementAndOverflow`, `RoomContentUatMeasuredPlacementLayout`, `RoomContentUatPlacementGeometryAndLocalizedFeedback` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)), `NewDungeonIsBuiltFilledVisitedLeftAndReopened` (moving), `TooLittleManaIsShownBeforePlacingAndWhenRefused` (prices) |
| `RoomContentUatBrowserAndTargets`, `RoomContentUatBrowserIdentityAndDirectTargetSwitch` | Replaced | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `RoomsAreBuiltMovedAndRemovedOnTheScreens` (things in storage and another room) |
| `RoomContentUatGridAndInvalidFootprints`, `RoomContentUatGridAndMulticellInvalidTransitions` | Replaced | `AWrongPlaceSaysWhyAndLeavesAWayBack`. The size of things: `H1FinePreviewDraftHoldsSeveralChangesThroughUndoAndACrash`. The old tile grid goes |
| `CompositionAuthoredCorridorInspectionAndOutlineAreReadOnly`, `CompositionCorridorInspection`, `CompositionGenuineInputFloorsMousePanZoom`, `CompositionGenuineInputInspectionFocusAndChrome`, `CompositionNormalInspectionFocusRailAndCollapseAreReadOnly`, `CompositionNormalInspectionFocusRailCollapse`, `UatGenuineWheelDisplayAndZoomBounds`, `UatGenuineWheelDisplayZoomBounds` | Replaced | `LookingAroundChangesNothing`, `SideBranchIsDrawnFilledAndTakenAway` (choosing a hallway) |
| `CompositionLayoutsAndBoundedPresentation`, `CompositionLayoutsAndPresentationWorkRemainBounded` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)). The work for each picture: the approved speed limits (step 11) |
| `OverlayFullWidthAndTransparentInput`, `OverlayFullWidthSafeAreasAndTransparentInput`, `UatContentHeightCardsDisplayAndSafeActions`, `UatContentHeightCardsDisplaySafeActions` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `OverlayCompactFootprintCards`, `OverlayCompactFootprintCardsAndRuntimeCaptures` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) (the cards can be reached). Their exact look waits for the new screen |
| `CompositionFloorLayoutSummaryDoesNotMisreportRequiredRoute`, `CompositionFloorLayoutSummarySemantics`, `FloorHudStatesAndInput`, `FloorHudStatesAndInputCapture`, `UatCorridorVisualCheckpointAndDisplayPopover`, `UatRoomBoundariesConnectionsRotation`, `UatRoomBoundariesRespectSavedConnectionsAndRotation` | Waits for the new screen | The look of walls, doorways, hallways, the summary and the top bar. The owner redoes this screen, so a new test now would be thrown away. That every button works is in `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `GraphicalFloorReviewMeaningfulInvalidations`, `GraphicalFloorsControlsRemainReachableAtSupportedSizes` | Replaced | `SecondFloorIsBuiltLaidOutOpenedAndFilled` (price and permit), `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) |
| `GraphicalFloorReviewTickProbe` | Replaced | The approved speed limits (step 11) |
| `GraphicalFloorReviewOpenConfirmationRejectsUnpublishedChanges` | Goes | A question that is out of date. Native play has no such question: the running dungeon checks every order again when it is given |
| `LivingDungeonTwoFloorWaitingSelectedFloorLayoutsPreserveCanonicalState` | Replaced | `EveryScreenWorksOnEverySize` ([limits K8](#limits-of-the-general-screen-test-k8)) (with two floors) |
| `AnalysisReplayEntryImmediatelyUsesCompactHeader`, `AnalysisReplayHeaderTransition` | Goes | Only with the detailed replay |
| `CombatC1EditSuspensionLayoutInvalidationAndPinnedRun`, `CombatC1FloorSelectionDoesNotAnimateOffscreenOrInterpolateTransfers`, `CombatC1LocalizedNamesKeepHealthVisibleWithoutOverflow`, `CombatC1MultiDefenderPlaybackControlsAndResponsiveEvidence`, `CombatC1PartyFollowsRoomsCorridorsAndFloors`, `CombatC1TargetFeedbackTracksRecordedHitsAndDefeats`, `VisualRunReplayProductionLifecycleAndResponsiveControls` | Goes | Detailed replay. Left out, approved on 2026-12-22 |
| `FailedFrozenNarrowHallRepairPreservesBytesAndCurrentRootStaysBlocked`, `FrozenNarrowHallRepairMigratesOnceAndCurrentRootRemainsBlocked`, `MissingRecoveryBindingRefusesNativeCreationWithoutPublication`, `UnboundCurrentLoaderRefusesExactHistoricalRepairBytes` | Goes with the old code | Refusing or repairing an old save. The repair goes with the old upgrades |

### C. Mixed files

| File | Methods | What it checks | Native test |
| --- | --- | --- | --- |
| `CombatC0DiagnosticsTests` | 7 | Rules of the fight are shared (`CombatC0Kernel`). Positions on tiles are the old way | `H1F4RecoveryIntegrationTests.WalkingMonsters.cs` |
| `CombatC2Tests` | 22 | The rule for healing and its cost is shared. Saving it is the old way | `H1FineAnAbsenceHealsRepairsAndContinuesResearch`, step 11 comparison |
| `ContentAcquisitionEconomyTests` | 20 | Prices are shared. Buying on the old screen is the old way | `TwoMonstersAndTwoLootNodesGoIntoOneDraft`, `H1F4RecoveryIntegrationTests.Progress.cs` |
| `DirectContentUnassignmentTests` | 11 | Storage: rules shared, saving the old way | `H1F4RecoveryIntegrationTests.StoredItems.cs` |
| `H1F4RecoveryIntegrationTests` | 105 | Mixed file. The tests with `Fine` in their name are native. The others test the recovery, research and settlement of the old save | `TimedSaves`, `TimeAway`, `SaveCopies`, `Progress` (parts of this class) |
| `OfflinePassiveManaTests` | 21 | The calculation of mana for time away is shared. Saving it is the old way | `H1F4RecoveryIntegrationTests.TimeAway.cs` |
| `OfflineSummaryDiagnosticsTests` | 9 | Text about time away. The calculation is shared | `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart` |
| `PassiveOnlineManaTests` | 25 | The calculation is shared. Saving is the old way | Step 11 comparison, `H1F4RecoveryIntegrationTests.TimedSaves.cs` |
| `PhaseFiveADurableBranchTests` | 13 | Side branches: rules shared, saving the old way | `SideBranchIsDrawnFilledAndTakenAway`, `H1F4RecoveryIntegrationTests.Renovation.cs` |
| `PhaseFiveBBranchIntegrationTests` | 12 | The choice at a side branch is shared. The visit on tiles is the old way | `H1FineAPartyDecidesWhetherItEntersASideBranch` |
| `PhaseFiveBPartyHealthTests` | 19 | Parties and their health are shared. Damage without a fight is the old way | `H1F4RecoveryIntegrationTests.NativePlay.cs` |
| `PhaseSevenA5TransactionalRoomMovementTests` | 26 | Moving rooms: rules shared, saving the old way | `H1F4RecoveryIntegrationTests.Renovation.cs` |
| `PhaseSevenFloorLifecycleTests` | 9 | Closing and opening a floor: rules shared, saving the old way | `SecondFloorIsPlannedClosedAndOpenedAgain` |
| `PhaseSixA2FloorConstructionTests` | 21 | The rules for a second floor are shared. Saving it is the old way | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `H1FineNativeFloorShellRequiresEntitlementAndPaysCanonicalBasis` |
| `PhaseSixA3FloorActivationEligibilityTests` | 20 | The rules for opening a floor are shared. Saving it is the old way | `H1FineTheSecondFloorClosesAndOpensAgain` |
| `PhaseSixA4Tests` | 37 | The choice to go down is shared. The visit on tiles is the old way | `H1F4RecoveryIntegrationTests.Progress.cs`, step 11 comparison |
| `PhaseSixA5ATests` | 16 | Knowledge of floors is shared. Saving it is the old way | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame` |
| `PhaseSixA5BTests` | 9 | Knowledge of floors is shared. Saving it is the old way | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame` |
| `PhaseSixAActivationTests` | 16 | The rules for opening a floor are shared. Saving it is the old way | `H1FineTheSecondFloorClosesAndOpensAgain` |
| `PlayerResearchActionHandlerTests` | 15 | The research rules are shared. Saving is the old way | `ResearchIsStartedContinuedAndClaimed` |
| `PlayerResearchSaveServiceIntegrationTests` | 3 | The research rules are shared. Saving is the old way | `ResearchIsStartedContinuedAndClaimed` |
| `ProductionSpatialContentLoadingTests` | 32 | Loading the game data is shared. A few tests start the old save | `NativeStartIsOnlyPossibleInThePreview` (rewritten in step 13) |
| `ResearchProgressActiveTickIntegrationTests` | 9 | Research time while playing. The rule is shared, the clock is the old one | `ResearchIsStartedContinuedAndClaimed`, `H1F4RecoveryIntegrationTests.Progress.cs` |
| `ReturnedContentRedeploymentTests` | 13 | Storage: rules shared, saving the old way | `H1F4RecoveryIntegrationTests.StoredItems.cs` |
| `RunSimulationTests` | 126 | About half are shared rules (Heat, loot, extraction, attraction). The rest is the old visit without a fight and its developer text | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame`, `H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame` |
| `StructuralEconomyTests` | 35 | Prices, refunds and the 30-second undo are shared. Saving is the old way, and the test mana belongs to the developer screen | `H1F4RecoveryIntegrationTests.Renovation.cs` |
| `TransactionalRoomConstructionTests` | 29 | Building and contents in one draft: rules shared, saving the old way | `H1F4RecoveryIntegrationTests.Renovation.cs`, `H1F4RecoveryIntegrationTests.StoredItems.cs` |
| `TransactionalRoomContentTests` | 22 | Building and contents in one draft: rules shared, saving the old way | `H1F4RecoveryIntegrationTests.Renovation.cs`, `H1F4RecoveryIntegrationTests.StoredItems.cs` |

### D. Old writer and old clock

| File | Methods | What it checks | Native replacement |
| --- | --- | --- | --- |
| `AdmissionStartBenchmark` | 1 | The old clock rebuilds a visit from its start | `H1FineNativeAcknowledgedStarterBuildsAuthoredRouteAndColdReopens`, `H1F4RecoveryIntegrationTests.NativePlay.cs` |
| `AdmissionStartReconstructionTests` | 9 | The old clock rebuilds a visit from its start | `H1FineNativeAcknowledgedStarterBuildsAuthoredRouteAndColdReopens`, `H1F4RecoveryIntegrationTests.NativePlay.cs` |
| `CombatC0IntegrationTests` | 28 | The old fight on tiles, as part of an old visit | `H1F4RecoveryIntegrationTests.WalkingMonsters.cs`, `FineActualCombatTests` |
| `CombatC0ProductionEvidenceSceneTests` | 1 | Records reference data of the old fight in the scene | None needed |
| `DetachedCanonicalWriteAuthorityTests` | 48 | The old save writer | `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `FineRecordStoreTests` |
| `ForegroundPerformanceDiagnosticSceneTests` | 2 | Speed measurements of the old clock | `NativePreviewSceneTests.SpeedCheckReportsAndPlayingOnGivesTheSameBytes` and the approved speed limits |
| `ForegroundPerformanceInstrumentationTests` | 9 | Speed measurements of the old clock | `NativePreviewSceneTests.SpeedCheckReportsAndPlayingOnGivesTheSameBytes` and the approved speed limits |
| `ForegroundPredecessorValidationTests` | 8 | The old clock only continues the save it knows | `FineRecordStoreTests`, `H1F4RecoveryIntegrationTests.TimedSaves.cs` |
| `ForegroundSuccessorAdoptionTests` | 5 | The old clock publishes a step once | `H1F4RecoveryIntegrationTests.TimedSaves.cs` |
| `Gd66SaveWorkloadMeasurementTests` | 9 | Size of the old save | `FineRootLimitDerivationTests` |
| `H1F4RecoveryClockTests` | 22 | Clock, crash recovery and time away of the old save | `H1F4RecoveryIntegrationTests.TimeAway.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs` |
| `H1F4RecoveryContractTests` | 11 | Clock, crash recovery and time away of the old save | `H1F4RecoveryIntegrationTests.TimeAway.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs` |
| `H1F4RecoveryIntegrationTests.CurrentGameNumbers` | 1 | The old save writes the same bytes as before the new number form | None needed: it protects the old game until it is deleted |
| `H1F4RecoveryTransitionTests` | 9 | Clock, crash recovery and time away of the old save | `H1F4RecoveryIntegrationTests.TimeAway.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs` |
| `LivingDungeonB3B1PlayModeTests` | 1 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonB3B1Tests` | 20 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonB3B2PlayModeTests` | 2 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonB3B2Tests` | 36 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseABaselineTests` | 1 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseABoundaryTests` | 8 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseAExecutionTests` | 16 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseAPlayModeTests` | 2 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseB1PlayModeTests` | 1 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseB1Tests` | 19 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseB2PlayModeTests` | 2 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseB2Tests` | 34 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseB3APlayModeTests` | 1 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonPhaseB3ATests` | 32 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonTwoFloorPlayModeTests` | 3 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonTwoFloorProductionProfileSceneTests` | 5 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `LivingDungeonTwoFloorTests` | 33 | The old dungeon clock: arrivals, parallel visits, settlement, reopening | `H1F4RecoveryIntegrationTests.NativePlay.cs`, `H1F4RecoveryIntegrationTests.TimedSaves.cs`, `H1F4RecoveryIntegrationTests.VisitsEnd.cs` |
| `MvpSaveLifecycleIntegrityTests` | 4 | Pause, closing, damaged save | `DamagedSaveIsReplacedByItsCopyWhenThePlayerChooses`, `H1F4RecoveryIntegrationTests.SaveCopies.cs` |
| `OrderedRouteSaveServiceTests` | 3 | The oldest save form | None needed |
| `PairedForegroundObservationTests` | 8 | How the old clock pairs its two time sources | `FineForegroundClockTests`, `H1F4RecoveryIntegrationTests.TimeAway.cs` |
| `PhaseFiveBTraversalTests` | 8 | The way through the dungeon on tiles | `FineFoundationTests`, `FineExecutionTests` |
| `PhaseSevenA3IntraroomTests` | 29 | The way inside a room on tiles | `FineFoundationTests`, `FineExecutionTests` |
| `RecoveryEntryAndPrecisePassiveManaTests` | 12 | Exact mana for the time after a crash | `H1F4RecoveryIntegrationTests.TimeAway.cs` |
| `ResearchDurableAcknowledgementTests` | 10 | Research and a failing save | `H1F4RecoveryIntegrationTests.Progress.cs`, `ResearchIsStartedContinuedAndClaimed` |
| `StructureSimulationTests` | 23 | The very first version of mana and buildings | None needed |
| `TimeProvenanceTests` | 19 | The time stamp inside the old save | `H1F4RecoveryIntegrationTests.TimeAway.cs` |

### E. Reading old saves

| File | Methods | What it checks | Later |
| --- | --- | --- | --- |
| `DetachedCanonicalSaveSessionTests` | 8 | Reading and checking the old save | Stays while the old reader stays |
| `DetachedSpatialSaveLoadCoordinatorTests` | 38 | Opening, upgrading and refusing old saves | Refusal: `H1FinePreviewFailedStartsReleaseTheSaveAndChangeNothing` |
| `FrozenSchemaFifteenEditModeFixtures` | 3 | Upgrading old saves | Goes with the old upgrades |
| `FrozenSchemaFifteenTests` | 13 | Upgrading old saves | Goes with the old upgrades |
| `Gd66CanonicalRuntimeProjectionTests` | 10 | Reading an old save into the game | Goes with the old reader |
| `Gd66DetachedCompleteSaveContractTests` | 10 | Upgrading old saves | Goes with the old upgrades |
| `Gd66DetachedCompleteSaveSemanticValidationTests` | 11 | Upgrading old saves | Goes with the old upgrades |
| `Gd66DetachedSpatialMigrationPreparationTests` | 9 | Upgrading old saves | Goes with the old upgrades |
| `Gd66DetachedSpatialMigrationTransactionTests` | 64 | Upgrading old saves | Goes with the old upgrades |
| `Gd66DetachedWholeSaveCandidateTests` | 7 | Upgrading old saves | Goes with the old upgrades |
| `Gd66RawSavePayloadClassifierTests` | 27 | Recognising an old save | Stays |
| `Gd66SpatialMigrationContractCorrectionTests` | 25 | Upgrading old saves | Goes with the old upgrades |
| `Gd66SpatialMigrationContractTests` | 6 | Upgrading old saves | Goes with the old upgrades |
| `H1F4RecoveryIntegrationTests.SchemaTwentyThreeBoundary` | 1 | A native save and an old save are never mixed up | Stays |
| `MigrationRunnerTests` | 7 | Upgrading very old saves | Goes with the old upgrades |
| `PhaseSevenA2PositionalCanonicalStateTests` | 9 | Positions in an old save | Goes with the old upgrades |
| `RoomContentPositionMigrationProfileTests` | 14 | Upgrading old saves | Goes with the old upgrades |
| `SchemaEightLifecycleOwnershipTests` | 10 | Upgrading old saves | Goes with the old upgrades |

### G. Detailed replay

| File | Methods | What it checks | Result |
| --- | --- | --- | --- |
| `CombatC1ReplaySceneTests` | 6 | Detailed replay of a visit | Left out, approved on 2026-12-22 |
| `CombatC1ReplayTests` | 17 | Detailed replay of a visit | Left out, approved on 2026-12-22 |
| `VisualRunReplayTests` | 10 | Detailed replay of a visit | Left out, approved on 2026-12-22 |

### H. Buttons of the older developer screen

| File | Methods | What it checks | Result |
| --- | --- | --- | --- |
| `BootstrapMvpActionHandlerTests` | 9 | Buttons of the older screen | See the developer tools below |
| `CleanMvpValidationResetTests` | 8 | Developer button that resets the old save | `NewDungeonReplacesTheOldOneAfterAQuestion` |
| `MinimalMvpActionGameRootTests` | 3 | Buttons of the older screen | See the developer tools below |
| `ResearchPendingDevControlsTests` | 9 | Developer button that finishes research | See the developer tools below |

### A. Shared rules, still valid

`ActualLevelCombatTests` (5), `ActualLevelWithdrawalTests` (3), `AdventurerArrivalPressureResolverTests` (13), `AdventurerAttractionResolverTests` (5), `AdventurerDemandBudgetResolverTests` (7), `AdventurerInterestForecastResolverTests` (7), `AdventurerPartyCompositionResolverTests` (6), `AdventurerRunIntentResolverTests` (6), `AdventurerTrafficPressureResolverTests` (11), `AuthoredRouteGeometryFixtures` (5), `BasicRunAnalysisAppliedAdjustmentPresenterTests` (7), `BasicRunAnalysisPlacementTargetPresenterTests` (9), `BasicRunAnalysisRecommendationPresenterTests` (7), `BasicRunAnalysisSelectedPlacementFitPresenterTests` (11), `BootstrapSmokeTextComposerTests` (7), `CompletedResearchStateResolverTests` (6), `CurrentHeatTierDiagnosticsTests` (5), `DetachedCanonicalSpatialSaveContractTests` (31), `DungeonVisualCatalogTests` (6), `FirstSessionMvpCompletionPresenterTests` (8), `Gd66WindowsSpatialMigrationFileSystemTests` (27), `GuidedMvpActionPathPanelPresenterTests` (3), `GuidedMvpActionPathPresenterTests` (13), `LootConfigValidatorTests` (14), `LootRollResolverTests` (19), `MinimalMvpActionPanelPresenterTests` (4), `MvpDungeonLayoutPresenterTests` (15), `MvpDungeonPlacementScaffoldTests` (27), `MvpFirstSessionObjectivePresenterTests` (26), `MvpLoopSummaryPanelPresenterTests` (25), `MvpOrderedRoomRouteResolverTests` (9), `MvpPlacementComparisonPresenterTests` (15), `MvpPlacementEffectsPresentationTests` (4), `MvpPlacementEffectsResolverTests` (14), `MvpPlayableScreenPresenterTests` (11), `MvpPlayerLoopSummaryPresenterTests` (24), `MvpPostContractGreedTrialPresenterTests` (6), `MvpPrimaryNextActionPresenterTests` (10), `MvpRecentSpoilsLedgerPresenterTests` (11), `MvpRouteResultPresenterTests` (2), `MvpRunResultFeedbackPresenterTests` (11), `MvpStructureImpactPreviewPresenterTests` (8), `MvpStructurePlacementFeedbackPresenterTests` (13), `NativeStructuralIdentityTests` (9), `OfflineSummaryResolverTests` (7), `PhaseSevenA4DraftDurabilityTests` (13), `PhaseSevenA4TransactionalEditorTests` (20), `PlacementDeterminismTests` (8), `ProductionAnalysisPresenterTests` (6), `ProductionSpatialContentBuildGateTests` (30), `ProductionSpatialContentExportTests` (49), `ResearchCompletionClaimApplyResolverTests` (5), `ResearchCompletionClaimReadinessResolverTests` (14), `ResearchCompletionEligibilityDiagnosticsTests` (11), `ResearchCompletionEligibilityResolverTests` (16), `ResearchCompletionPendingApplyResolverTests` (15), `ResearchProgressApplyResolverTests` (20), `ResearchProgressDiagnosticsTests` (12), `ResearchProgressResolverTests` (11), `ResearchProgressStateResolverTests` (13), `ResearchStatusPresenterTests` (13), `ResearchUnlockSummaryPresenterTests` (5), `ResearchVerificationBoundaryResolverTests` (15), `RunHeatDeltaResolverTests` (12), `SaveSpatialMigrationLimitsTests` (8), `SimulationClockTests` (4), `SpatialLayoutCompatibilityProfileTests` (26), `StructuralEditServiceTests` (57).

### B. Native play

`FineCodecInventoryTests` (1), `FineRootLimitDerivationTests` (1), `FineRootRecordsTests` (15), `FineRuntimeCodecTests` (8), `H1F4RecoveryIntegrationTests.ConcurrentSaves` (2), `H1F4RecoveryIntegrationTests.ExactRuntime` (6), `H1F4RecoveryIntegrationTests.FolderSet` (10), `H1F4RecoveryIntegrationTests.NativePlay` (6), `H1F4RecoveryIntegrationTests.NativePreview` (6), `H1F4RecoveryIntegrationTests.OccupiedBuilding` (7), `H1F4RecoveryIntegrationTests.Progress` (8), `H1F4RecoveryIntegrationTests.SaveCopies` (7), `H1F4RecoveryIntegrationTests.StoredItems` (5), `H1F4RecoveryIntegrationTests.SyntheticFloors` (2), `H1F4RecoveryIntegrationTests.TimeAway` (14), `H1F4RecoveryIntegrationTests.TimedSaves` (21), `H1F4RecoveryIntegrationTests.ZZCompare` (1), `NativePreviewSceneTests` (22), `NativeTouchSceneTests` (3), `SaveNumberTests` (12).

### New tests of the switch-over (step 13)

| Test | What it proves |
| --- | --- |
| `NothingReachesTheOldSaveOrTheOldClock` | In a played, paused native dungeon every method of the old save service and of the game is called (277). An old save with its side files lies beside it and is locked for everybody. Not one byte changes, no save is opened by the old service, and the old clock never exists |
| `EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown` | Every place in the code that writes a file or makes the old clock is known, and each one in the old service is locked in native play |
| `TheGameOnlyStartsTheNativeDungeonWithANewSave` | The names, the refusals, no old start and no test unlock in a release build. It replaces `NativeStartIsOnlyPossibleInThePreview`, whose rule the switch-over ended |
| `TheNormalGameHasOneFloorAndNoSideBranches` | Without the test unlock: 300 mana, one floor, and a second one is refused on the screen and past it |

### Developer tools (plan row P28)

| Tool of the older screen | In native play |
| --- | --- |
| Let one party in | Not on the screen. A party comes by itself 30 to 90 seconds after the dungeon is ready |
| Simulate a visit at once | Not carried over. Native visits take real time |
| Give test mana | Not on the screen. Tests and prepared dungeons use their own way |
| Finish research | Not on the screen |
| Reset the save | "New dungeon", with a question first |

These buttons exist only in development builds. On a native save the older screen only shows text (`BootstrapOverlay.ShowsTextOnly`), so all of them are hidden.

## Limits of the general screen test (K8)

Review 3 found that `EveryScreenWorksOnEverySize` covers less than the old tests did. Corrected on 2026-12-27, before the switch-over: the longer texts are there before the screens start, a list of buttons that gets shorter is an error, and `MessagesAboutTheSaveWorkOnEverySize` checks every message about the save (does not open, older copy, refused by Windows, unfinished deletion, other rules, the question before a new dungeon, a last save that fails). The new test found one fault: these messages had neither the chosen letter size nor buttons big enough for a finger (33 instead of 48). Corrected.

Every row above that names the test has these limits:

| Limit | Why it stays |
| --- | --- |
| Phone of 360x640: only the display settings, the question, the results and the research are checked, not the map and not building | The present building screen has no room there. New screen |
| Upright tablet (1536x2048) with large letters: no building | Decision of the owner 2026-12-26: not supported until the new screen |
| Very low screen (1024x600) with large letters: no map and no list of floors | New screen |
| Small letters are not checked, only normal and large ones | Small letters only need less room |
| Texts a third longer than English: on 11 combinations of size and screen (named in the test, `NoRoomForLongerTexts`) a button is partly outside or something lies on it: the map and the list of floors on wide screens, a new room on an upright tablet, monsters and rooms on an upright phone with large letters | There is no translation yet. The test still visits these places, prints what it finds and fails for any other place. New screen |
| Not noticed at all: text that is cut off or lies on other text, and a map that gets too small. Since step 13 the test does notice text that is too dark to read | Needs a person or a picture comparison. New screen |

**For the new screen: a test now would be wasted.** The old tests looked at these on several sizes, and no native test does. What they do is tested, only their look on every size is not:

- hallways and side branches while they are drawn or changed
- something that is being moved, and the guidance for it
- the message about time away
- the detailed layout of the cards, the theme and the colors

The new screen gets its own tests for all sizes, for longer texts and for touch, together with K7 a, b and e of Review 3.

## Deleted with the old code (2026-12-27)

The owner approved it with the order for the pull request after PR #291: old code that nothing uses any more goes, together with its tests. Counted by a script from the difference of the code: **1098 test methods**. The same method often ran twice, in edit mode and in play mode.

Every one of them checked the save, the clock, the visits, the replay or the start of the game before PR #291. What a player needs is checked by the native tests that the parts above name.

| What | Files (number of test methods) |
| --- | --- |
| Whole files | `AdmissionStartBenchmark` (1), `AdmissionStartReconstructionPlayModeTests` (1), `AdmissionStartReconstructionTests` (9), `BootstrapMvpActionHandlerTests` (9), `CleanMvpValidationResetTests` (8), `CombatC0ProductionEvidenceSceneTests` (1), `CombatC1ReplaySceneTests` (6), `CombatC1ReplayTests` (17), `CombatC2ProductionSceneTests` (1), `CombatC2ReserveUiSceneTests` (4), `DetachedSpatialSaveLoadCoordinatorTests` (38), `ForegroundPerformanceDiagnosticSceneTests` (2), `ForegroundPerformanceInstrumentationTests` (9), `ForegroundPredecessorValidationTests` (8), `ForegroundSuccessorAdoptionTests` (5), `FrozenSchemaFifteenEditModeFixtures` (3), `FrozenSchemaFifteenTests` (13), `Gd66CanonicalRuntimeProjectionTests` (10), `Gd66DetachedCompleteSaveContractTests` (10), `Gd66DetachedCompleteSaveSemanticValidationTests` (11), `Gd66DetachedMigrationSemanticTests` (6), `Gd66DetachedSpatialMigrationPreparationTests` (9), `Gd66DetachedSpatialMigrationTransactionFailureMatrixTests` (3), `Gd66DetachedWholeSaveCandidateTests` (7), `Gd66GameRootBootIntegrationTests` (23), `Gd66SaveWorkloadMeasurementTests` (9), `Gd66SpatialMigrationContractCorrectionTests` (25), `Gd66SpatialMigrationContractTests` (6), `H1F2PairedObservationPlayModeTests` (1), `LivingDungeonB3B1PlayModeTests` (1), `LivingDungeonB3B1Tests` (20), `LivingDungeonB3B2PlayModeTests` (2), `LivingDungeonPhaseABaselineTests` (1), `LivingDungeonPhaseABoundaryTests` (8), `LivingDungeonPhaseAExecutionTests` (16), `LivingDungeonPhaseAPlayModeTests` (2), `LivingDungeonPhaseB1PlayModeTests` (1), `LivingDungeonPhaseB1Tests` (19), `LivingDungeonPhaseB2PlayModeTests` (2), `LivingDungeonPhaseB2Tests` (34), `LivingDungeonPhaseB3APlayModeTests` (1), `LivingDungeonPhaseB3ATests` (32), `LivingDungeonTwoFloorProductionProfileSceneTests` (5), `MigrationRunnerTests` (7), `MinimalMvpActionGameRootTests` (3), `MvpCanonicalJourneyIntegrationTests` (1), `MvpSaveLifecycleIntegrityTests` (4), `OrderedRouteSaveServiceTests` (3), `PairedForegroundObservationTests` (8), `PhaseFiveBTraversalTests` (8), `PhaseSevenA2PositionalCanonicalStateTests` (9), `PhaseSevenA3IntraroomTests` (29), `PhaseSevenA4ProductionSceneTests` (35), `PhaseSevenA4ProductionShellPlayModeTests` (122), `ProductionDungeonAnalysisSceneTests` (15), `ProductionDungeonCompositionSceneTests` (10), `ProductionDungeonFloorSceneTests` (7), `ProductionDungeonForegroundReadabilityTests` (4), `ProductionDungeonForegroundSceneTests` (18), `ProductionDungeonOverlaySceneTests` (3), `ProductionDungeonReplaySceneTests` (3), `ProductionDungeonRoomContentSceneTests` (17), `RecoveryEntryAndPrecisePassiveManaTests` (12), `ResearchPendingDevControlsTests` (9), `RoomContentPositionMigrationProfileTests` (14), `SchemaEightLifecycleOwnershipTests` (10), `StructureSimulationTests` (23), `TimeProvenanceTests` (19) |
| All tests of the file. The file stays, because other tests use its helpers | `CombatC0IntegrationTests` (28), `DetachedCanonicalWriteAuthorityTests` (48), `Gd66DetachedSpatialMigrationTransactionTests` (64), `H1F4RecoveryClockTests` (22), `H1F4RecoveryContractTests` (11), `H1F4RecoveryIntegrationTests.CurrentGameNumbers` (1), `H1F4RecoveryTransitionTests` (9), `LivingDungeonB3B2Tests` (36), `LivingDungeonTwoFloorTests` (33), `ResearchDurableAcknowledgementTests` (10), `StructuralConstructionGameRootTests` (13), `VisualRunReplayTests` (10) |
| Files without own tests, which only started others | `AdmissionStartReconstructionEditModeFixtures`, `CombatC1ReplayEditModeFixtures`, `ForegroundPredecessorValidationEditModeFixtures`, `LivingDungeonB3B1EditModeFixtures`, `LivingDungeonHistoricalCheckpointCapture`, `LivingDungeonPhaseAEditModeFixtures`, `LivingDungeonPhaseB1EditModeFixtures`, `LivingDungeonPhaseB2EditModeFixtures`, `LivingDungeonPhaseB3AEditModeFixtures`, `PhaseSevenA3EditModeFixtures`, `PhaseSevenA4SceneFixtures`, `RecoveryEntryEditModeFixtures`, `TimeProvenanceEditModeFixtures` |

**Single tests** from files that stay:

| File | Test | Why |
| --- | --- | --- |
| `BootstrapOverlayPagingTests` | `NarrowHallBlockedBootExposesRepairOnlyAndValidSaveRestoresGameplayPanel` | The repair of an old narrow hall is gone |
| `CombatC2Tests` | `MigrationStageDiagnostics`, `MigrationAddsHealthyStateWithoutChangingAnyHistoricalOwner`, `WindowsFrozenFourteenMigrationAndNativeCurrentReopenUseIsolatedFiles` | Upgrades of old saves |
| `Gd66WindowsSpatialMigrationFileSystemTests` | `EvidenceProbeAndTransactionShareExtensionlessSaveStemGrammar`, `WindowsTransactionExecutesLegacyFixtureToFinalizedAndReopens`, `WindowsPersistedReplacedRecoveryFinalizesWithoutRepeatingActiveReplacement` | They tested the file steps of an old upgrade. The tests of the file system itself stay |
| `H1F4RecoveryIntegrationTests` | `RootDoesNotCreateRecoveryEpisodesEveryFrameWhileBootRemainsBackground` | The old start is gone |
| `LivingDungeonTwoFloorPlayModeTests` | `WaitingReleaseAndSnapshotReconciliationUseTheCanonicalWriter` | It needs the old clock. The two native tests of the file stay |
| `MvpFirstSessionObjectivePresenterTests` | `Resolve_CanonicalImplicitContainerDoesNotInventExplicitRoomCoverage` | Only an upgraded old save could have this state |
| `PhaseFiveADurableBranchTests` | `SchemaNineUpgradesOnceToTenWithEmptyOwnersAndFrozenBytesOtherwisePreserved`, `FrozenSchemasRejectDeadEndWhileSchemaTenAcceptsItAndMigrationCannotSmuggleIt` | Upgrades of old saves |
| `PhaseSixA5ATests` | `ElevenToTwelveAddsOnlyEmptyOwnerAndPreservesSourceBytes`, `ElevenToTwelveRejectsReservedPrimaryOwnerCollisionWithoutChangingSource` | Upgrades of old saves |
| `PhaseSixAActivationTests` | `FrozenTenRetainsExactShapeAndRejectsSmuggledActivation`, `TenUpgradeIsLosslessDeterministicAndRejectsElevenSource`, `MigrationAddsActiveToEveryFloorWithoutCreatingOrReordering`, `MigratedOneFloorKeepsTheExistingPassiveRate`, `FrozenChainContinuesThroughEachHistoricalStepToThirteen`, `FrozenTenWithMissingShallowerFloorIsRejectedByUpgradeWithoutRepair` | Upgrades of old saves |
| `StructuralEconomyTests` | `SchemaEightUpgradePreservesEverythingAndCreatesOnlyZeroInvestment` | Upgrades of old saves |

Some files are not in the lists of step 11 by their own name:

- `MvpCanonicalJourneyIntegrationTests`: one journey from a new game to the first goal with the old start. Native: `NewDungeonIsBuiltFilledVisitedLeftAndReopened`.
- `StructuralConstructionGameRootTests`, `Gd66GameRootBootIntegrationTests` and the scene files (`ProductionDungeon...SceneTests`, `PhaseSevenA4ProductionSceneTests`, `CombatC2...SceneTests`): group F names them test by test.
- `Gd66DetachedMigrationSemanticTests` and `Gd66DetachedSpatialMigrationTransactionFailureMatrixTests`: upgrades of old saves, group E.
- `AdmissionStartReconstructionPlayModeTests`, `H1F2PairedObservationPlayModeTests`: second runs of group D in play mode.

**The 7 tests that wait for the new screen are gone too** (`CompositionFloorLayoutSummary...`, `FloorHudStatesAndInput...`, `UatCorridorVisualCheckpointAndDisplayPopover`, `UatRoomBoundaries...`). They started the old game. What they looked at is still on the list for the new screen: walls, doorways, hallways, the summary and the top bar.

**Changed, not made weaker:** tests of shared rules used to get their first dungeon by upgrading a very old save. Now it is written down once as a fixed dungeon (`PhaseFourTestSupport`). All starting dungeons were compared before and after. `EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown` also looks for `File.Open`, `new FileStream`, `new StreamWriter` and `new FileInfo` now (Review 4, R6). The comment of `AnObjectIsWrittenAndReadWithItsOwnNumbers` says what R4 found.
