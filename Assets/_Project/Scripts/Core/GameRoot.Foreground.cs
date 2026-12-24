using System;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;

namespace DungeonBuilder.M0
{
    public partial class GameRoot
    {
        private bool foregroundApplicationPaused, foregroundApplicationFocused = true;
        private bool foregroundDirty = true, foregroundPumping, foregroundResumePending, foregroundRetryPending;
        private string foregroundFailure;
        public LivingDungeonForegroundInspection ForegroundActivity { get; private set; }
        internal long ForegroundPresentationTime => TimeService?.ForegroundThrough ?? 0;
        internal bool ForegroundPresentationActive => IsNativePlay ? Native?.Live.Status == FineLiveDungeon.State.Running :
            !_explicitSaveDeleteQuiesced && foregroundFailure == null && !foregroundRetryPending &&
            TimeService?.ForegroundPresentationActive == true;

        // A read-only view for Research. Never capture a writer token or advance the scheduler here.
        internal int ResearchUnitsPerSecond => IsNativePlay ? recoveryRuntimeInputs.TwoFloor.UnitsPerSecond :
            SaveService.ForegroundConfiguration?.UnitsPerSecond ?? 0;

        internal long? ReadResearchPresentationHorizon()
        {
            if (IsNativePlay)
                return Native?.Live.Status == FineLiveDungeon.State.Running ? NativePicture?.At.Milliseconds : null;
            var scheduler = Save?.livingDungeon?.Scheduler;
            if (_explicitSaveDeleteQuiesced || bootRecoveryPending || foregroundFailure != null || foregroundRetryPending ||
                TimeService?.HasForegroundClock != true || TimeService.RecoveryClockActive || TimeService.HasDeferredRecovery ||
                SaveService == null || SaveService.CanonicalPublicationPending || SaveService.RequiresCanonicalRecovery ||
                Save.timeProvenance?.Episode != null || scheduler == null || scheduler.ClosedThrough < 0 ||
                scheduler.ClosedThrough != scheduler.AcceptedThrough)
                return null;

            try
            {
                // A suspended observation carries the frozen foreground horizon.
                var observation = TimeService.ReadForegroundObservation();
                return observation.Closed == scheduler.ClosedThrough &&
                    observation.Accepted == scheduler.AcceptedThrough && observation.Through >= observation.Accepted
                    ? observation.Through : (long?)null;
            }
            catch (InvalidOperationException) { return null; }
            catch (OverflowException) { return null; }
        }

        private void OnDisable()
        {
            if (IsNativePlay) { ApplyNativePause(); return; }
            if (TimeService?.HasForegroundClock != true) return;
            TimeService.SetForegroundFocus(false);
            FlushForeground(); // close eligible time before the service is suspended
        }
        private void OnEnable()
        {
            if (IsNativePlay) { ApplyNativePause(); return; }
            if (TimeService?.HasForegroundClock == true) {
                TimeService.SetForegroundFocus(foregroundApplicationFocused && !foregroundApplicationPaused);
                ApplyPauseState(foregroundApplicationPaused || !foregroundApplicationFocused);
            }
        }

        private void InitializeForeground()
        {
            if (SaveService?.ForegroundConfiguration == null || TimeService == null || !CanonicalMvpRouteProjection.IsCanonical(Save)) return;
            if (Save.livingDungeon?.Scheduler != null && !LivingDungeonForegroundConfig.IsProduction(Save.livingDungeon.Scheduler.ProfileId)) return;
            foregroundApplicationFocused = Application.isFocused;
            TimeService.SetForegroundFocus(foregroundApplicationFocused && isActiveAndEnabled);
            if (!TimeService.HasForegroundClock)
                TimeService.BeginForeground(SaveService.ForegroundConfiguration.UnitsPerSecond, Save.livingDungeon?.Scheduler?.AcceptedThrough ?? -1);
            SaveService.BeforeForegroundAction = FlushForeground;
            SaveService.ForegroundCurrent = () => Save;
            SaveService.CanonicalRuntimePublished += ForegroundPublished;
            ForegroundActivity = SaveService.InspectForeground(Save, _configuredSimulationTickSeconds);
            if (foregroundApplicationPaused || !foregroundApplicationFocused) ApplyPauseState(true);
        }

        private void ForegroundPublished(SaveData projection)
        {
            if (SaveService?.ForegroundWriting != true) foregroundDirty = true;
        }

        private void OnApplicationFocus(bool focused)
        {
            foregroundApplicationFocused = focused;
            if (IsNativePlay) { ApplyNativePause(); return; }
            TimeService?.SetForegroundFocus(focused && isActiveAndEnabled);
            if (isActiveAndEnabled && TimeService?.HasForegroundClock == true) ApplyPauseState(foregroundApplicationPaused || !focused);
        }

        private void UpdateForeground()
        {
            if (_explicitSaveDeleteQuiesced || foregroundFailure != null || foregroundRetryPending || foregroundPumping ||
                SaveService?.CanonicalPublicationPending == true || Save == null) return;
            try {
                if (TimeService.RecoveryClockActive) { PumpCanonicalRecovery(); return; }
                // A known foreground failure is held for an explicit action or
                // lifecycle retry, never retried by the frame loop as absence.
                if (TimeService.HasForegroundPersistenceStall) return;
                if (TimeService.HasDeferredRecovery) {
                    if (!TimeService.RecoveryForegroundObserved) return; // Retain grouped absence until an observed return.
                    TimeService.BeginDeferredRecoveryPreparation();
                    if (!FlushForeground()) return;
                    if (TimeService.HasDeferredRecovery) {
                        if (TimeService.HasDeferredBackground) SaveService.BeginCanonicalRecovery(Save, observedBackground: true);
                        return;
                    }
                }
                if (bootRecoveryPending) { FinishRecoveryBoot(); return; }
                long now = TimeService.SampleForeground();
                if (foregroundDirty || ForegroundActivity == null || now >= ForegroundActivity.NextBoundary || Save.livingDungeon?.IsClosed == false)
                    PumpForeground(TimeService.CaptureForegroundObservation(SaveService.CanonicalSession));
                if (foregroundResumePending && foregroundFailure == null && Save.livingDungeon.IsClosed &&
                    !foregroundApplicationPaused && foregroundApplicationFocused) ApplyPauseState(false);
            } catch { ForegroundFault("living.foreground.clock_invalid"); }
        }

        private void ForegroundFault(string reason)
        {
            foregroundFailure = reason;
            ForegroundActivity = new LivingDungeonForegroundInspection { StateKey = "ui.living.blocked", NextBoundary = long.MaxValue };
            Logger?.Warn(reason);
        }

        internal double LatestTrapRestorationMana { get; private set; }
        internal double LatestMonsterRecoveryMana { get; private set; }

        private bool PumpForeground(ForegroundObservation observation)
        {
            foregroundPumping = true;
            try {
                long beforeTicks = Save.totalTicks;
                var result = SaveService.AdvanceForeground(Save, observation, _configuredSimulationTickSeconds, ApplyForegroundPassiveTick,
                    TimeService.IsPaused ? Save.lastPausedUtcUnix : (long?)null);
                if (!result.IsSuccess) {
                    if (result.Reason == DetachedCanonicalWriteAuthority.AtomicSaveFailedReason) {
                        // The writer proved the original bytes remain authoritative.
                        // Keep that session/prefix; retry only at an explicit action
                        // or lifecycle barrier, never in a per-frame storage loop.
                        foregroundRetryPending = true;
                        ForegroundActivity = new LivingDungeonForegroundInspection { StateKey = "ui.living.retryable", NextBoundary = long.MaxValue };
                        Logger?.Warn(result.Reason);
                    } else ForegroundFault(result.Reason);
                    return false;
                }
                foregroundRetryPending = false;
                if (result.TrapRestorationManaSpent > 0) LatestTrapRestorationMana = result.TrapRestorationManaSpent;
                if (result.RecoveryManaSpent > 0) LatestMonsterRecoveryMana = result.RecoveryManaSpent;
                foregroundDirty = false;
                // A bounded pause flush can finish in later suspended pumps.
                // This successful complete-save transaction includes lastPaused
                // and the capped saved UTC, so the existing offline guard may
                // recognize it even when the initial AppPause save was pending.
                if (TimeService.IsPaused && Save.livingDungeon.IsClosed)
                    _resumeOfflineBoundaryPersisted = true;
                ForegroundActivity = SaveService.InspectForeground(Save, _configuredSimulationTickSeconds);
                if (result.ForegroundAdmissionReason != null)
                    ForegroundActivity.SetVacantReason("ui.living.admission_unavailable");
                if (Save.totalTicks > beforeTicks) {
                    _activeSessionTickCount = checked(_activeSessionTickCount + Save.totalTicks - beforeTicks);
                    HandleTickTelemetry(Save.totalTicks);
                }
                CurrentHeat = Save.structureRuntime.Heat;
                RefreshOfflineSummaryLines(); RefreshStructureRuntimeLines(); RefreshRunLine();
                return true;
            } finally { foregroundPumping = false; }
        }

        // Every edit/manual/save action closes earlier accepted work first. Capacity
        // never blocks an edit; an unresolved persistence/condition failure does.
        private bool FlushForeground()
        {
            if (TimeService?.HasForegroundClock != true || foregroundPumping) return true;
            if (SaveService?.CanonicalPublicationPending == true) return false;
            if (foregroundFailure != null || _explicitSaveDeleteQuiesced) return false;
            if (TimeService.RecoveryClockActive) { PumpCanonicalRecovery(); return false; }
            try {
                var observation = TimeService.CaptureForegroundObservation(SaveService.CanonicalSession);
                long target = observation.CapturedThrough;
                var wallTarget = Save.timeProvenance?.Mode == TimeProvenance.PreciseMode &&
                    observation.Context == ForegroundObservationContext.EligibleForeground ? observation.WallEndpoint : null;
                int pumps = SaveService.ForegroundConfiguration.MaximumBoundaries;
                while (pumps-- > 0 && (foregroundRetryPending || TimeService.HasForegroundPersistenceStall || Save.livingDungeon.IsDormant ||
                    !Save.livingDungeon.IsClosed || target > Save.livingDungeon.Scheduler.AcceptedThrough ||
                    wallTarget != null && Save.timeProvenance.AccountedBoundary.CompareTo(wallTarget) < 0))
                {
                    if (!PumpForeground(observation)) return false;
                    // Rebind a new captured full observation after publication. Elapsed
                    // storage time is retained for subsequent processing, never interpolated.
                    observation = TimeService.CaptureForegroundObservation(SaveService.CanonicalSession);
                }
                bool complete = Save.livingDungeon.IsClosed && target <= Save.livingDungeon.Scheduler.AcceptedThrough &&
                    (wallTarget == null || Save.timeProvenance.AccountedBoundary.CompareTo(wallTarget) >= 0);
                if (complete && TimeService.HasDeferredRecovery) {
                    if (TimeService.HasDeferredBackground && TimeService.RecoveryForegroundObserved) {
                        TimeService.BeginDeferredRecoveryPreparation();
                        SaveService.BeginCanonicalRecovery(Save, observedBackground: true);
                    }
                    return false; // An action cannot bypass the unresolved absence.
                }
                return complete;
            } catch { ForegroundFault("living.foreground.clock_invalid"); return false; }
        }

        private void ApplyForegroundPassiveTick(SaveData candidate, long tick)
        {
            var research = new PlayerResearchActionHandler(candidate, GetResearchPendingScaffoldConfig(), GetResearchProgressScaffoldConfig(),
                GetResearchCompletionEligibilityScaffoldConfig(), GetResearchCompletionClaimScaffoldConfig(), GetResearchVerificationScaffoldConfig(),
                RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId, _restrictedActionGate,
                () => RunHistoryState.HasCompletedAdventurerRun(candidate.runHistory),
                () => IsOnline, () => VerificationPending, null);
            if (!ResearchTimingRules.IsPaidReference(candidate.researchProgress?.RuleSourceIdUsed))
                research.ApplyActiveTick(_configuredSimulationTickSeconds);
            _passiveManaService?.ApplyTick(candidate, RunSimulationConfig, tick);
        }
    }
}
