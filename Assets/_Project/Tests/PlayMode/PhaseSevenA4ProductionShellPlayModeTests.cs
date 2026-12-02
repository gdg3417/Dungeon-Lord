#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DungeonBuilder.M0.Tests.PlayMode
{
    /// <summary>
    /// The predefined runtime assembly cannot be a compile-time dependency of this isolated
    /// qualification assembly. Follow its existing reflection boundary and run the same actual
    /// scene scenarios in the PlayMode runner, where Application.isPlaying is required.
    /// </summary>
    public sealed class PhaseSevenA4ProductionShellPlayModeTests
    {
        private object fixture;
        private Type fixtureType;


        // Actual PlayMode entry; these reuse the same real scene bootstrap and
        // one prebound clock owner, not an alternate simulation fixture.
        [UnityTest] public IEnumerator LivingDungeonB3B2ActiveIdleFramesDoNotReconstructSaveOrRebuildUi() { yield return Invoke("LivingDungeonB3B2ActiveIdleFramesDoNotReconstructSaveOrRebuildUi"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2AutomaticSceneLoopSettlesAndAdmitsAgainstCommittedEdit() { yield return Invoke("LivingDungeonB3B2AutomaticSceneLoopSettlesAndAdmitsAgainstCommittedEdit"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2FramesBeforeCachedBoundaryDoNotReconstructOrPublish() { yield return Invoke("LivingDungeonB3B2FramesBeforeCachedBoundaryDoNotReconstructOrPublish"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2LiveFloorActionsValidateAfterTheirElapsedTimeBarrier() { yield return Invoke("LivingDungeonB3B2LiveFloorActionsValidateAfterTheirElapsedTimeBarrier"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2LiveLabelsSessionReplayAndLargeLayoutsObserveOnlyCommittedState() { yield return Invoke("LivingDungeonB3B2LiveLabelsSessionReplayAndLargeLayoutsObserveOnlyCommittedState"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2PresentationSnapsGapsAndInterruptionsAndHidesUnknownGeometry() { yield return Invoke("LivingDungeonB3B2PresentationSnapsGapsAndInterruptionsAndHidesUnknownGeometry"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2ProvenRollbackRetriesThroughRealSaveBarrier() { yield return Invoke("LivingDungeonB3B2ProvenRollbackRetriesThroughRealSaveBarrier"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2RecordedAdjacentMovementInterpolatesWithoutCanonicalEffects() { yield return Invoke("LivingDungeonB3B2RecordedAdjacentMovementInterpolatesWithoutCanonicalEffects"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2ResumeCompletesSeveralBoundedPassesBeforeRunningAgain() { yield return Invoke("LivingDungeonB3B2ResumeCompletesSeveralBoundedPassesBeforeRunningAgain"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2SuspendedDrainRecognizesItsDurablyPersistedPauseBoundary() { yield return Invoke("LivingDungeonB3B2SuspendedDrainRecognizesItsDurablyPersistedPauseBoundary"); }
        [UnityTest] public IEnumerator LivingDungeonB3B2UncertainRollbackKeepsRealRootRecoveryLatch() { yield return Invoke("LivingDungeonB3B2UncertainRollbackKeepsRealRootRecoveryLatch"); }
        [UnityTest] public IEnumerator SceneClockEligibilityRejectsOwnerProductAndNonBatchContext() { yield return Invoke("SceneClockEligibilityRejectsOwnerProductAndNonBatchContext"); }
        [UnityTest] public IEnumerator SceneClockInvalidMonotonicFailsClosed() { yield return Invoke("SceneClockInvalidMonotonicFailsClosed"); }
        [UnityTest] public IEnumerator SceneClockInvalidUtcFailsClosed() { yield return Invoke("SceneClockInvalidUtcFailsClosed"); }
        [UnityTest] public IEnumerator SceneClockNativeFractionAndOwnerRemainBound() { yield return Invoke("SceneClockNativeFractionAndOwnerRemainBound"); }
        [UnityTest] public IEnumerator SceneClockRepeatedFractionalOrdinaryCutsDoNotDuplicateCredit() { yield return Invoke("SceneClockRepeatedFractionalOrdinaryCutsDoNotDuplicateCredit"); }
        [UnityTest] public IEnumerator SceneClockQualificationAdvanceRetainsTheCanonicalOwner() { yield return Invoke("SceneClockQualificationAdvanceRetainsTheCanonicalOwner"); }

        [UnityTest] public IEnumerator R0ResearchPrerequisiteNativeShellBlocks() { yield return Invoke("R0ResearchPrerequisiteNativeShellBlocksWithoutResearchWrite"); }
        [UnityTest] public IEnumerator R0ResearchPrerequisiteAutomaticSettlement() { yield return Invoke("R0ResearchPrerequisiteRequiresAutomaticTerminalSettlement"); }
        [UnityTest] public IEnumerator R0ResearchStartProgressClaimAndReopen() { yield return Invoke("R0ResearchStartProgressClaimAndReopenUseCommittedPublication"); }
        [UnityTest] public IEnumerator R0ResearchStartProvenRollback() { yield return Invoke("R0ResearchStartProvenRollback"); }
        [UnityTest] public IEnumerator R0ResearchClaimProvenRollback() { yield return Invoke("R0ResearchClaimProvenRollback"); }
        [UnityTest] public IEnumerator R0ResearchStartUncertainRecovery() { yield return Invoke("R0ResearchStartUncertainRecovery"); }
        [UnityTest] public IEnumerator R0ResearchClaimUncertainRecovery() { yield return Invoke("R0ResearchClaimUncertainRecovery"); }
        [UnityTest] public IEnumerator R0ResearchForegroundRollbackBlocksAction() { yield return Invoke("R0ResearchForegroundRollbackBlocksAction"); }
        [UnityTest] public IEnumerator R1ResearchProductionLifecycle() { yield return Invoke("R1ResearchProductionEntryReflectsPaidForegroundLifecycle"); }
        [UnityTest] public IEnumerator R1ResearchDraftExit() { yield return Invoke("R1ResearchNavigationUsesDraftExitAuthority"); }
        [UnityTest] public IEnumerator R1ResearchPhoneTextSizes() { yield return Invoke("R1ResearchExpandedProjectTitleFitsSupportedPhoneTextSizes"); }

        [UnityTest] public IEnumerator AnalysisPhoneNavigationAndCoveredInput()
        { yield return Invoke("AnalysisPhoneNavigationSafeAreaAndCoveredInput"); }
        [UnityTest] public IEnumerator AnalysisPhoneValidDraftChoices()
        { yield return Invoke("AnalysisPhoneValidDraftChoicesUseTouchButtons"); }
        [UnityTest] public IEnumerator AnalysisPhoneInvalidAndStaleDialogs()
        { yield return Invoke("AnalysisPhoneInvalidAndStaleDialogsRemainAccessible"); }
        [UnityTest] public IEnumerator AnalysisPhoneReplayExit()
        { yield return Invoke("AnalysisPhoneOpeningDuringReplayClosesPresentationOnly"); }

        [UnityTest] public IEnumerator AnalysisNavigationAndReopen()
        { yield return Invoke("AnalysisNavigationRetainsFloorAndReadOnlySaveAcrossShellReopen"); }
        [UnityTest] public IEnumerator AnalysisCleanAndModifiedDraftChoices()
        { yield return Invoke("AnalysisCleanAndModifiedDraftContinueDiscardSave"); }
        [UnityTest] public IEnumerator AnalysisFailedTransactionsKeepDraft()
        { yield return Invoke("AnalysisFailedDiscardAndFailedSaveNeverNavigateOrLoseDraft"); }
        [UnityTest] public IEnumerator AnalysisInvalidDraftChoices()
        { yield return Invoke("AnalysisInvalidDraftOffersOnlyDiscardAndContinue"); }
        [UnityTest] public IEnumerator AnalysisPendingAndStaleDrafts()
        { yield return Invoke("AnalysisPendingAndStaleSaveRemainDisabledWithDraftIntact"); }
        [UnityTest] public IEnumerator AnalysisResponsiveLayouts()
        { yield return Invoke("AnalysisResponsiveSafeAreaLocalizationAndScroll"); }
        [UnityTest] public IEnumerator AnalysisMissingLocalization()
        { yield return Invoke("AnalysisMissingLocalizationUsesExistingAvailabilityFeedback"); }
        [UnityTest] public IEnumerator AnalysisForegroundContinuity()
        { yield return Invoke("AnalysisDoesNotInterruptAuthoritativeForegroundAdmissionAndSettlement"); }
        [UnityTest] public IEnumerator AnalysisReplayHeaderTransition()
        { yield return Invoke("AnalysisReplayEntryImmediatelyUsesCompactHeader"); }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Assert.That(Application.isPlaying, Is.True);
            fixtureType = Type.GetType("DungeonBuilder.M0.EditorTools.DungeonSpatial.Tests.PhaseSevenA4ProductionScene, Assembly-CSharp-Editor", true);
            fixture = Activator.CreateInstance(fixtureType);
            yield return Invoke("SetUp");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (fixture != null) yield return Invoke("TearDown");
            fixture = null;
        }

        [UnityTest]
        public IEnumerator OwnerUsabilityConstructionAndContentReachability()
        { yield return Invoke("OwnerUsabilityConstructionAndContentReachability"); }
        [UnityTest]
        public IEnumerator NativeConstructionReachesUninvestedMiddleDoorway()
        { yield return Invoke("NativeConstructionReachesUninvestedMiddleDoorway"); }

        [UnityTest]
        public IEnumerator NativeConstructionAuthorsMiddleInsertionAndReopens()
        { yield return Invoke("NativeConstructionAuthorsMiddleInsertionAndReopens"); }

        [UnityTest]
        public IEnumerator CombinesBothCornerDoorwaysThroughMapAndSavesConvertedConnection()
        { yield return Invoke("CombinesBothCornerDoorwaysThroughMapAndSavesConvertedConnection"); }
        [UnityTest] public IEnumerator MovesExistingStructuresWithProductionPointers() { yield return Invoke("MovesExistingStructuresWithProductionPointers"); }
        [UnityTest] public IEnumerator CompletesNewManualFallbackAndContinuesSequentialReconstruction()
        { yield return Invoke("CompletesNewManualFallbackAndContinuesSequentialReconstruction"); }

        [UnityTest]
        public IEnumerator AuthorsStraightAndBentOptionalCorridorsThroughProductionMap()
        { yield return Invoke("AuthorsStraightAndBentOptionalCorridorsThroughProductionMap"); }

        [UnityTest]
        public IEnumerator ReopensAndExtendsAnInferredOptionalCorridorThroughProductionMap()
        { yield return Invoke("ReopensAndExtendsAnInferredOptionalCorridorThroughProductionMap"); }

        [UnityTest]
        public IEnumerator ManipulatesFloorTwoDoorwaysSectionsBendsAndTiles()
        { yield return Invoke("ManipulatesFloorTwoDoorwaysSectionsBendsAndTiles"); }

        [UnityTest]
        public IEnumerator TransactionalRoomConstructionProductionParity()
        { yield return Invoke("TransactionalRoomConstructionProductionPreviewConfirmSaveRecovery"); }
        [UnityTest]
        public IEnumerator TransactionalRoomConstructionLayoutsLocalizationAndResume()
        { yield return Invoke("TransactionalRoomConstructionLayoutsLocalizationAndResume"); }
        [UnityTest]
        public IEnumerator VisualRunReplayProductionLifecycleAndResponsiveControls()
        { yield return Invoke("VisualRunReplayProductionLifecycleAndResponsiveControls"); }
        [UnityTest]
        public IEnumerator VisualRunFeedbackCasualtyAndMitigatedDamageAreRecordedAndReadOnly()
        { yield return Invoke("VisualRunFeedbackCasualtyAndMitigatedDamageAreRecordedAndReadOnly"); }
        [UnityTest]
        public IEnumerator RoomContentProductionParity()
        { yield return Invoke("RoomContentProductionPreviewCustodySaveDiscardAndLayouts"); }
        [UnityTest]
        public IEnumerator RoomContentInputAndResume()
        { yield return Invoke("RoomContentMouseTouchPreviewAndResumeKeepCanonicalIsolated"); }
        [UnityTest]
        public IEnumerator RoomContentReassignmentAndConstruction()
        { yield return Invoke("RoomContentExplicitReassignmentWithConstructionAndInspectionReuse"); }
        [UnityTest] public IEnumerator RoomContentSequentialLootDraft() { yield return Invoke("RoomContentSequentialLootDraft"); }
        [UnityTest] public IEnumerator RoomContentSequentialLootSaveBetween() { yield return Invoke("RoomContentSequentialLootSaveBetween"); }
        [UnityTest] public IEnumerator RoomContentLootRejectionReasons() { yield return Invoke("RoomContentLootRejectionReasons"); }
        [UnityTest] public IEnumerator RoomContentRepeatedTrapInstances() { yield return Invoke("RoomContentRepeatedTrapInstances"); }
        [UnityTest] public IEnumerator RequiredCorridorTrapManagementPersistsThroughSaveChanges() { yield return Invoke("RequiredCorridorTrapManagementPersistsThroughSaveChanges"); }
        [UnityTest] public IEnumerator RoomContentRepeatedLootInstances() { yield return Invoke("RoomContentRepeatedLootInstances"); }
        [UnityTest]
        public IEnumerator RoomContentMapReassignmentCategories()
        { yield return Invoke("RoomContentMapReassignmentCategoriesInvalidRetryAndSave"); }
        [UnityTest]
        public IEnumerator RoomContentMapReassignmentCapacity()
        { yield return Invoke("RoomContentMapReassignmentCapacityMoveOwnedAndDiscard"); }
        [UnityTest]
        public IEnumerator RoomContentMapReassignmentInput()
        { yield return Invoke("RoomContentMapReassignmentProductionMouseTouchRecovery"); }
        [UnityTest]
        public IEnumerator RoomContentUatBrowserAndTargets()
        { yield return Invoke("RoomContentUatBrowserIdentityAndDirectTargetSwitch"); }
        [UnityTest]
        public IEnumerator RoomContentUatGridAndInvalidFootprints()
        { yield return Invoke("RoomContentUatGridAndMulticellInvalidTransitions"); }
        [UnityTest]
        public IEnumerator RoomContentUatMeasuredPlacementLayout()
        { yield return Invoke("RoomContentUatPlacementGeometryAndLocalizedFeedback"); }
        [UnityTest]
        public IEnumerator RoomContentCompactMove()
        { yield return Invoke("RoomContentCompactMoveAllCategoriesAndDraftCosts"); }
        [UnityTest]
        public IEnumerator RoomContentCompactPlacementAndOverflow()
        { yield return Invoke("RoomContentCompactAcquisitionOwnedReassignAndOverflow"); }
        [UnityTest]
        public IEnumerator CompositionNormalInspectionFocusRailCollapse()
        { yield return Invoke("CompositionNormalInspectionFocusRailAndCollapseAreReadOnly"); }
        [UnityTest]
        public IEnumerator UatContentHeightCardsDisplaySafeActions()
        { yield return Invoke("UatContentHeightCardsDisplayAndSafeActions"); }
        [UnityTest]
        public IEnumerator UatGenuineWheelDisplayZoomBounds()
        { yield return Invoke("UatGenuineWheelDisplayAndZoomBounds"); }
        [UnityTest]
        public IEnumerator UatRoomBoundariesConnectionsRotation()
        { yield return Invoke("UatRoomBoundariesRespectSavedConnectionsAndRotation"); }
        [UnityTest]
        public IEnumerator OverlayFullWidthAndTransparentInput()
        { yield return Invoke("OverlayFullWidthSafeAreasAndTransparentInput"); }
        [UnityTest]
        public IEnumerator OverlayCompactFootprintCards()
        { yield return Invoke("OverlayCompactFootprintCardsAndRuntimeCaptures"); }
        [UnityTest]
        public IEnumerator CompositionCorridorInspection()
        { yield return Invoke("CompositionAuthoredCorridorInspectionAndOutlineAreReadOnly"); }
        [UnityTest]
        public IEnumerator CompositionLayoutsAndBoundedPresentation()
        { yield return Invoke("CompositionLayoutsAndPresentationWorkRemainBounded"); }
        [UnityTest]
        public IEnumerator CompositionFloorLayoutSummarySemantics()
        { yield return Invoke("CompositionFloorLayoutSummaryDoesNotMisreportRequiredRoute"); }
        [UnityTest]
        public IEnumerator CompositionGenuineInputInspectionFocusAndChrome()
        { yield return Invoke("CompositionInputSystemInspectionFocusFitAndChrome"); }
        [UnityTest]
        public IEnumerator CompositionGenuineInputFloorsMousePanZoom()
        { yield return Invoke("CompositionInputSystemFloorNavigationMousePanAndZoom"); }
        [UnityTest]
        public IEnumerator TransactionalRoomConstructionInvalidCorrection()
        { yield return Invoke("TransactionalRoomConstructionInvalidCorrectionAndCollapseKeepActionsVisible"); }
        [UnityTest]
        public IEnumerator TransactionalRoomConstructionOutOfBoundsIntentRecoveryBoundsCameraInputAndSave()
        { yield return Invoke("TransactionalRoomConstructionOutOfBoundsIntentBoundsRecoverCameraAndSave"); }
        [UnityTest]
        public IEnumerator TransactionalRoomConstructionLocalizationLayoutsAndResume()
        { yield return Invoke("TransactionalRoomConstructionLayoutsLocalizationAndResume"); }
        [UnityTest]
        public IEnumerator TransactionalRoomConstructionActualInput()
        { yield return Invoke("InputSystemConstructionTapAcknowledgesOnlyOnRelease"); }

        [UnityTest]
        public IEnumerator ProductionShellRuntimeThemeAndVisibleLocalizedText()
        { yield return Invoke("RuntimeThemeAndLocalizedTextRenderInActualScene"); }

        [UnityTest]
        public IEnumerator PhaseSevenA5RoomMovementProductionParity()
        { yield return Invoke("PhaseSevenA5GraphicalRoomInvalidCorrectionEconomyAndAtomicSave"); }
        [UnityTest]
        public IEnumerator PhaseSevenA5InvalidRecovery()
        { yield return Invoke("PhaseSevenA5InvalidRecoveryRestoresFootprintReasonAndDiscard"); }
        [UnityTest]
        public IEnumerator PhaseSevenA5ExperimentationAndInsufficientMana()
        { yield return Invoke("PhaseSevenA5ExperimentationOriginRecoveryAndInsufficientManaKeepDraft"); }
        [UnityTest]
        public IEnumerator PhaseSevenA5LongLocalization()
        { yield return Invoke("PhaseSevenA5LongLocalizedRoomSheetInvalidReasonAndEconomicsRemainReadable"); }
        [UnityTest]
        public IEnumerator PhaseSevenA5MoveGuidancePortraitLandscape()
        { yield return Invoke("PhaseSevenA5MoveGuidancePortraitLandscapeAndCurrentDraft"); }
        [UnityTest]
        public IEnumerator PhaseSevenA5MoveGuidanceNoAlternative()
        { yield return Invoke("PhaseSevenA5MoveGuidanceNoAlternativeIsLocalized"); }
        [UnityTest]
        public IEnumerator PhaseSevenA5MoveGuidanceLongTextRecovery()
        { yield return Invoke("PhaseSevenA5MoveGuidanceLongTextAndInvalidRecovery"); }

        [UnityTest]
        public IEnumerator ProductionShellNormalEditMoveSaveDiscardAndTextModes()
        {
            yield return Invoke("ActualSceneNormalEditMoveInvalidSaveDiscardAndTextModes");
        }

        [UnityTest]
        public IEnumerator ProductionShellPortraitLandscapeCutoutAndScreenshotEvidence()
        {
            yield return Invoke("RepresentativeLayoutsKeepChromeInsideSafeRootAndCaptureEvidence");
        }

        [UnityTest]
        public IEnumerator ProductionShellRealInputSystemChromeAndPinch()
        {
            yield return Invoke("InputSystemChromeOriginDoesNotLeakAndTwoTouchesZoomWithoutDraftWrites");
        }

        [UnityTest]
        public IEnumerator ProductionShellLongerLocalization()
        {
            yield return Invoke("LongerLocalizationWrapsWithoutLosingCriticalActions");
        }

        [UnityTest]
        public IEnumerator ProductionShellUnresolvedRecoveryAndDeleteRetry()
        { yield return Invoke("UnresolvedRecoveryRetainsResolutionAndFailedDeleteCanRetry"); }

        [UnityTest]
        public IEnumerator ProductionShellValidRecoveryResume()
        { yield return Invoke("ValidRecoveryResumeKeepsCanonicalAndManaUnchanged"); }

        [UnityTest]
        public IEnumerator ProductionShellValidRecoveryDiscardAndDeleteRetry()
        { yield return Invoke("ValidRecoveryDiscardFailureRemovesResumeAndAllowsRetry"); }

        [UnityTest]
        public IEnumerator ProductionShellSelectionPreviewLifetime()
        { yield return Invoke("SelectionCloseEmptyTapFloorDiscardAndCommitClearPreview"); }

        [UnityTest]
        public IEnumerator ProductionShellExplicitDeleteQuiescenceAndFreshBoot()
        { yield return Invoke("ExplicitDeleteQuiescesProductionShellAndFreshBootHasNoDraft"); }

        [UnityTest]
        public IEnumerator FirstRoomConfirmationUsesCanonicalPlacementAndReopens()
        { yield return Invoke("FirstRoomConfirmationUsesCanonicalPlacementAndReopens"); }

        [UnityTest]
        public IEnumerator ProductionShellFailedExplicitDeleteQuiescence()
        { yield return Invoke("FailedExplicitDeleteStillQuiescesProductionShellWithoutFurtherWrites"); }

        [UnityTest]
        public IEnumerator FloorHudStatesAndInput()
        { yield return Invoke("FloorHudStatesAndInputCapture"); }

        [UnityTest] public IEnumerator CombatC0ProductionEvidenceExport() { yield return Invoke("CombatC0ProductionEvidenceExport"); }
        [UnityTest] public IEnumerator CombatC1MultiDefenderPlaybackControlsAndResponsiveEvidence() { yield return Invoke("CombatC1MultiDefenderPlaybackControlsAndResponsiveEvidence"); }
        [UnityTest] public IEnumerator CombatC2ConsecutiveRunsAndReadOnlyReplay() { yield return Invoke("CombatC2ConsecutiveRunsStartFromCommittedIndividualsAndReplayRemainsReadOnly"); }
        [UnityTest] public IEnumerator CombatC2ReserveAffordabilityVisibleWithoutHover() { yield return Invoke("CombatC2ReserveAffordabilityVisibleWithoutHover"); }
        [UnityTest] public IEnumerator CombatC1EditSuspensionLayoutInvalidationAndPinnedRun() { yield return Invoke("CombatC1EditSuspensionLayoutInvalidationAndPinnedRun"); }
        [UnityTest] public IEnumerator CombatC1FloorSelectionDoesNotAnimateOffscreenOrInterpolateTransfers() { yield return Invoke("CombatC1FloorSelectionDoesNotAnimateOffscreenOrInterpolateTransfers"); }
        [UnityTest] public IEnumerator CombatC1TargetFeedbackTracksRecordedHitsAndDefeats() { yield return Invoke("CombatC1TargetFeedbackTracksRecordedHitsAndDefeats"); }
        [UnityTest] public IEnumerator CombatC1PartyFollowsRoomsCorridorsAndFloors() { yield return Invoke("CombatC1PartyFollowsRoomsCorridorsAndFloors"); }
        [UnityTest] public IEnumerator CombatC1LocalizedNamesKeepHealthVisibleWithoutOverflow() { yield return Invoke("CombatC1LocalizedNamesKeepHealthVisibleWithoutOverflow"); }

        [UnityTest] public IEnumerator GraphicalFloorsConstructionRequirementsBlockersRefreshAndReopen() { yield return Invoke("GraphicalFloorsConstructionRequirementsBlockersRefreshAndReopen"); }
        [UnityTest] public IEnumerator GraphicalFloorsLifecycleUsesProductionSelectionAndRefreshesInPlace() { yield return Invoke("GraphicalFloorsLifecycleUsesProductionSelectionAndRefreshesInPlace"); }
        [UnityTest] public IEnumerator GraphicalFloorsConfirmationCancellationAndChangedSelectionAreSafe() { yield return Invoke("GraphicalFloorsConfirmationCancellationAndChangedSelectionAreSafe"); }
        [UnityTest] public IEnumerator GraphicalFloorsControlsRemainReachableAtSupportedSizes() { yield return Invoke("GraphicalFloorsControlsRemainReachableAtSupportedSizes"); }

        [UnityTest] public IEnumerator GraphicalFloorReviewTickProbe() { yield return Invoke("GraphicalFloorReviewTickProbe"); }
        [UnityTest] public IEnumerator GraphicalFloorReviewMeaningfulInvalidations() { yield return Invoke("GraphicalFloorReviewMeaningfulInvalidations"); }
        [UnityTest] public IEnumerator GraphicalFloorReviewOpenConfirmationRejectsUnpublishedChanges() { yield return Invoke("GraphicalFloorReviewOpenConfirmationRejectsUnpublishedChanges"); }

        private IEnumerator Invoke(string method) => (IEnumerator)fixtureType.GetMethod(method,
            BindingFlags.Public | BindingFlags.Instance).Invoke(fixture, null);
    }
}
#endif
