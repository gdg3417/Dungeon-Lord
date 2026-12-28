using System;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0
{
    public enum PlayerResearchState
    {
        Blocked = 0,
        Available = 1,
        InProgress = 2,
        ReadyToClaim = 3,
        Completed = 4
    }

    public sealed class PlayerResearchActionResult
    {
        public bool Succeeded;
        public bool StateChanged;
        public PlayerResearchState State;
        public string FeedbackLocalizationKey = string.Empty;
        public double ProgressUnits;
        public double RequiredProgressUnits;
        public bool WouldCallServer;
        public bool WouldGrantRewards;
        public bool WouldChargeCosts;
        public bool WouldProcessOfflineProgress;
        public bool CanClaimLocalMvp;
        public bool CanClaimProduction;
        public bool UsesLocalMvpAuthority;
        public PlayerResearchAuthoritySummary Authority;
        public string PersistenceReason;
        public bool RecoveryRequired => PersistenceReason == DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
    }

    /// <summary>
    /// Owns the player-operated bridge into the existing single-slot research lifecycle.
    /// Resolver-owned validation and formulas remain authoritative; this class only applies
    /// resolver-approved transitions. Player actions stage inside the injected durable
    /// transaction; detached simulation ticks may apply without a persistence callback.
    /// </summary>
    public sealed class PlayerResearchActionHandler
    {
        public const string AvailableKey = "ui.player_research.available";
        public const string InProgressFormatKey = "ui.player_research.in_progress_format";
        public const string ReadyToClaimKey = "ui.player_research.ready_to_claim";
        public const string CompletedKey = "ui.player_research.completed";
        public const string BlockedPrerequisiteKey = "ui.player_research.blocked.prerequisite";
        internal const string BlockedFirstRoomKey = "ui.player_research.blocked.first_room";
        public const string BlockedOccupiedKey = "ui.player_research.blocked.slot_occupied";
        public const string BlockedInvalidKey = "ui.player_research.blocked.unavailable";
        public const string BlockedInvalidStateKey = "ui.player_research.blocked.invalid_state";
        public const string BlockedClaimAuthorityKey = "ui.player_research.blocked.claim_authority";
        public const string AlreadyActiveKey = "ui.player_research.already_active";
        public const string NotReadyKey = "ui.player_research.blocked.not_ready";
        public const string StartSucceededKey = "ui.player_research.start_succeeded";
        public const string ClaimSucceededKey = "ui.player_research.claim_succeeded";
        public const string PersistenceFailedKey = "ui.player_research.save_failed";
        internal const string CostUnavailableKey = "ui.player_research.cost_unavailable";
        private const string InsufficientUsableManaKey = "ui.player_research.insufficient_usable_mana";
        private const string ForegroundPendingKey = "ui.research.foreground_pending";
        private const string ForegroundPendingReason = "living.foreground.boundary_pending";

        internal ResearchTimingRules TimingRules { get; set; }
        internal ResearchProjectCatalog.Project Project { get; set; }
        internal Func<bool> PaidStartAllowed { get; set; }
        internal Func<SaveData, long> ProtectedResearchReserve { get; set; }
        internal bool AllowLocalMvpActions { get; set; }

        private readonly SaveData _initialSave;
        private readonly Func<SaveData> _currentSave;
        private readonly Func<bool> _recoveryRequired;
        private SaveData _save => _currentSave == null ? _initialSave : _currentSave();
        private bool IsBlueprint => Project?.SlotId == ResearchProjectCatalog.BlueprintSlotId;
        private ResearchPendingState Pending => IsBlueprint ? _save?.researchBlueprint?.Pending : _save?.researchPending;
        private ResearchProgressState Progress => IsBlueprint ? _save?.researchBlueprint?.Progress : _save?.researchProgress;
        private readonly ResearchPendingScaffoldConfig _pendingConfig;
        private readonly ResearchProgressScaffoldConfig _progressConfig;
        private readonly ResearchCompletionEligibilityScaffoldConfig _eligibilityConfig;
        private readonly ResearchCompletionClaimScaffoldConfig _claimConfig;
        private readonly ResearchVerificationScaffoldConfig _verificationConfig;
        private readonly string _configuredProjectId;
        private readonly IRestrictedActionGate _restrictedActionGate;
        private readonly Func<bool> _hasValidRun;
        private readonly Func<bool> _isOnline;
        private readonly Func<bool> _verificationPending;
        private readonly Action _saveTransition;
        private readonly Func<Func<SaveData, PlayerResearchActionResult>, PlayerResearchActionResult> _commitTransition;

        public PlayerResearchActionHandler(
            SaveData save,
            ResearchPendingScaffoldConfig pendingConfig,
            ResearchProgressScaffoldConfig progressConfig,
            ResearchCompletionEligibilityScaffoldConfig eligibilityConfig,
            ResearchCompletionClaimScaffoldConfig claimConfig,
            ResearchVerificationScaffoldConfig verificationConfig,
            string configuredProjectId,
            IRestrictedActionGate restrictedActionGate,
            Func<bool> hasValidRun,
            Func<bool> isOnline,
            Func<bool> verificationPending,
            Action saveTransition,
            Func<Func<SaveData, PlayerResearchActionResult>, PlayerResearchActionResult> commitTransition = null,
            Func<SaveData> currentSave = null,
            Func<bool> recoveryRequired = null)
        {
            _initialSave = save;
            _currentSave = currentSave;
            _recoveryRequired = recoveryRequired;
            _pendingConfig = pendingConfig;
            _progressConfig = progressConfig;
            _eligibilityConfig = eligibilityConfig;
            _claimConfig = claimConfig;
            _verificationConfig = verificationConfig;
            _configuredProjectId = configuredProjectId ?? string.Empty;
            _restrictedActionGate = restrictedActionGate;
            _hasValidRun = hasValidRun;
            _isOnline = isOnline;
            _verificationPending = verificationPending;
            _saveTransition = saveTransition;
            _commitTransition = commitTransition;
        }

        public PlayerResearchActionResult ResolveState()
        {
            if (_recoveryRequired?.Invoke() == true)
                return PersistenceFailure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
            PlayerResearchAuthoritySummary authority = ResolveAuthority();
            return FromAuthority(authority, authority.RuleResolved, false);
        }

        internal PlayerResearchActionResult ResolvePaidState()
        {
            if (_recoveryRequired?.Invoke() == true)
                return PersistenceFailure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
            var authority = ResolvePaidAuthority();
            return FromAuthority(authority, authority.RuleResolved, false);
        }

        // The transaction owner prepares foreground authority before invoking the
        // staging callback. Only its durable result may acknowledge a player action.
        public PlayerResearchActionResult Start() => Commit(candidate => ForCandidate(candidate).StageStart(false));

        internal PlayerResearchActionResult StartPaid() => Commit(candidate => ForCandidate(candidate).StageStart(true));

        public PlayerResearchActionResult Claim() => Commit(candidate => ForCandidate(candidate).StageClaim());

        private PlayerResearchActionResult Commit(Func<SaveData, PlayerResearchActionResult> stage) =>
            _commitTransition == null ? PersistenceFailure(DetachedCanonicalSpatialMutation.ValidationFailedReason) : _commitTransition(stage);

        private PlayerResearchActionHandler ForCandidate(SaveData candidate) => new PlayerResearchActionHandler(
            candidate, _pendingConfig, _progressConfig, _eligibilityConfig, _claimConfig, _verificationConfig,
            _configuredProjectId, _restrictedActionGate, _hasValidRun, _isOnline, _verificationPending, null)
        {
            TimingRules = TimingRules,
            Project = Project,
            PaidStartAllowed = PaidStartAllowed,
            ProtectedResearchReserve = ProtectedResearchReserve,
            AllowLocalMvpActions = AllowLocalMvpActions
        };

        internal static PlayerResearchActionResult PersistenceFailure(string reason) => new PlayerResearchActionResult
        {
            PersistenceReason = reason,
            FeedbackLocalizationKey = reason switch
            {
                DetachedCanonicalWriteAuthority.RecoveryRequiredReason => reason,
                ForegroundPendingReason => ForegroundPendingKey,
                ResearchTimingRules.Disabled or ResearchTimingRules.Invalid or ResearchTimingRules.Missing or ResearchTimingRules.Mismatch => CostUnavailableKey,
                _ => PersistenceFailedKey
            }
        };

        internal static PlayerResearchActionResult UnavailableProject() =>
            Result(false, false, PlayerResearchState.Blocked, BlockedInvalidKey, 0, 0);

        private PlayerResearchActionResult StageStart(bool paid)
        {
            var state = paid ? FromAuthority(ResolveAuthority(RunHistoryState.HasCompletedAdventurerRun(_save.runHistory)),
                true, false) : ResolveState();
            if (state.State == PlayerResearchState.InProgress || state.State == PlayerResearchState.ReadyToClaim)
                return Result(false, false, state.State, AlreadyActiveKey, state.ProgressUnits, state.RequiredProgressUnits);
            if (state.State != PlayerResearchState.Available || state.Authority == null || !state.Authority.CanStart)
            {
                state.Succeeded = false;
                return state;
            }
            ResearchPendingValidationResult pending = ResearchPendingResolver.ResolveScaffold(_pendingConfig);
            if (!pending.RuleResolved || !string.Equals(pending.ProjectId, _configuredProjectId, StringComparison.Ordinal))
                return Result(false, false, PlayerResearchState.Blocked, BlockedInvalidKey, state.ProgressUnits, state.RequiredProgressUnits);

            ResearchTimingRule rule = null;
            long start = 0;
            if (paid) {
                var scheduler = _save.livingDungeon?.Scheduler;
                if (PaidStartAllowed?.Invoke() != true || scheduler == null ||
                    scheduler.ClosedThrough < 0 || scheduler.AcceptedThrough != scheduler.ClosedThrough ||
                    _save.timeProvenance?.Episode != null)
                    return PersistenceFailure(ForegroundPendingReason);
                string reason = QuotePaidStart(pending.ProjectId, pending.SlotId, out rule, out _,
                    out double remaining, out bool affordable);
                if (reason != null) return PersistenceFailure(reason);
                if (!affordable)
                    return Result(false, false, PlayerResearchState.Blocked, InsufficientUsableManaKey, 0, rule.RequiredUnits);
                start = scheduler.ClosedThrough;
                _save.structureRuntime.ManaReserve = remaining;
            }

            var pendingState = new ResearchPendingState { SlotId = pending.SlotId, ProjectId = pending.ProjectId };
            var progressState = new ResearchProgressState
            {
                SlotId = pending.SlotId,
                ProjectId = pending.ProjectId,
                RuleSourceIdUsed = rule?.Reference ?? _progressConfig.ruleSourceId,
                StartClosedThrough = start,
                UsesOfflineTiming = rule?.AllowsOffline == true
            };
            if (IsBlueprint)
                _save.researchBlueprint = new ActiveResearchSlot { Pending = pendingState, Progress = progressState };
            else
            {
                _save.researchPending = pendingState;
                _save.researchProgress = progressState;
            }
            PlayerResearchActionResult started = FromAuthority(ResolveAuthority(), true, true);
            started.FeedbackLocalizationKey = StartSucceededKey;
            started.WouldChargeCosts = paid;
            return started;
        }

        public PlayerResearchActionResult ApplyCompletionPendingIfEligible()
        {
            if (ResearchTimingRules.IsPaidReference(_save?.researchProgress?.RuleSourceIdUsed)) return ResolveState();
            PlayerResearchActionResult state = ResolveState();
            if (state.State != PlayerResearchState.InProgress && state.State != PlayerResearchState.ReadyToClaim) return state;
            ResearchCompletionPendingApplySummary apply = ResearchCompletionPendingApplyResolver.Resolve(
                _save.researchPending, _save.researchProgress, _eligibilityConfig);
            if (!apply.RuleResolved) return Result(false, false, PlayerResearchState.Blocked, BlockedInvalidKey, state.ProgressUnits, state.RequiredProgressUnits);
            if (apply.WouldSetCompletionPending)
            {
                _save.researchProgress.CompletionPending = true;
                _saveTransition?.Invoke();
                return FromAuthority(ResolveAuthority(), true, true);
            }
            return ResolveState();
        }

        public PlayerResearchActionResult ApplyActiveTick(long elapsedSeconds)
        {
            if (ResearchTimingRules.IsPaidReference(_save?.researchProgress?.RuleSourceIdUsed)) return ResolveState();
            PlayerResearchActionResult state = ResolveState();
            if (state.State != PlayerResearchState.InProgress) return state;
            ResearchProgressApplySummary progress = ResearchProgressApplyResolver.Resolve(
                _save.researchPending, _save.researchProgress, _progressConfig, elapsedSeconds);
            if (!progress.RuleResolved)
                return Result(false, false, PlayerResearchState.Blocked, BlockedInvalidKey, state.ProgressUnits, state.RequiredProgressUnits);
            bool progressChanged = progress.NextProgressUnits != progress.PreviousProgressUnits;
            if (!progressChanged) return FromAuthority(ResolveAuthority(), true, false);
            _save.researchProgress.ProgressUnits = progress.NextProgressUnits;
            ResearchCompletionPendingApplySummary pending = ResearchCompletionPendingApplyResolver.Resolve(
                _save.researchPending, _save.researchProgress, _eligibilityConfig);
            if (pending.RuleResolved && pending.WouldSetCompletionPending)
                _save.researchProgress.CompletionPending = true;
            _saveTransition?.Invoke();
            return FromAuthority(ResolveAuthority(), true, true);
        }

        private PlayerResearchActionResult StageClaim()
        {
            PlayerResearchActionResult state = ResolveState();
            if (state.State == PlayerResearchState.Completed)
                return Result(false, false, PlayerResearchState.Completed, CompletedKey, state.ProgressUnits, state.RequiredProgressUnits);
            if (state.State != PlayerResearchState.ReadyToClaim || state.Authority == null || !state.Authority.CanClaimLocalMvp)
            {
                state.Succeeded = false;
                return state;
            }

            ResearchCompletionClaimApplySummary claim = ResearchCompletionClaimApplyResolver.Resolve(
                Pending, Progress, _save.completedResearch, EligibilityForSave(), _claimConfig);
            if (!claim.WouldRecordCompletedResearch)
                return Result(false, false, PlayerResearchState.Blocked, NotReadyKey, state.ProgressUnits, state.RequiredProgressUnits);

            CompletedResearchState completed = _save.completedResearch ?? new CompletedResearchState();
            string[] source = completed.ProjectIds ?? Array.Empty<string>();
            var appended = new string[source.Length + 1];
            Array.Copy(source, appended, source.Length);
            appended[source.Length] = claim.ProjectId;
            completed.ProjectIds = appended;
            completed.LastCompletedProjectId = claim.ProjectId;
            completed.LastCompletionRuleSourceId = claim.RuleSourceIdUsed;
            _save.completedResearch = completed;
            if (IsBlueprint)
                _save.researchBlueprint = null;
            else
            {
                _save.researchPending = null;
                _save.researchProgress = null;
            }
            PlayerResearchActionResult claimed = FromAuthority(ResolveAuthority(), true, true);
            claimed.FeedbackLocalizationKey = ClaimSucceededKey;
            return claimed;
        }

        public PlayerResearchAuthoritySummary ResolveAuthority() => ResolveAuthority(HasValidRun());

        internal PlayerResearchAuthoritySummary ResolvePaidAuthority()
        {
            var authority = ResolveAuthority();
            var progress = Progress;
            if (ResearchTimingRules.IsPaidReference(progress?.RuleSourceIdUsed))
            {
                if (TimingRules != null && TimingRules.Resolve(progress.RuleSourceIdUsed, out var activeRule) == null &&
                    activeRule.ProjectId == _configuredProjectId && activeRule.SlotId == progress.SlotId)
                {
                    authority.ManaCost = activeRule.ManaCost;
                    authority.DurationSeconds = (double)activeRule.RequiredUnits / TimingRules.UnitsPerSecond;
                    authority.RemainingSeconds = (activeRule.RequiredUnits - progress.ProgressUnits) / TimingRules.UnitsPerSecond;
                }
                if (authority.CanClaimLocalMvp && PaidStartAllowed?.Invoke() != true)
                {
                    authority.CanClaimLocalMvp = false;
                    authority.State = PlayerResearchAuthorityState.ClaimBlocked;
                    authority.FeedbackLocalizationKey = ForegroundPendingKey;
                }
                return authority;
            }

            if (progress != null) return authority;
            string reason = QuotePaidStart(_configuredProjectId, _pendingConfig?.slotId,
                out var rule, out double usable, out _, out bool affordable);
            if (reason == null)
            {
                authority.ManaCost = rule.ManaCost;
                authority.DurationSeconds = (double)rule.RequiredUnits / TimingRules.UnitsPerSecond;
                authority.UsableMana = usable;
                authority.IsAffordable = affordable;
            }

            if (!authority.CanStart) return authority;
            string blocked = reason != null ? CostUnavailableKey :
                PaidStartAllowed?.Invoke() != true ? ForegroundPendingKey :
                !affordable ? InsufficientUsableManaKey : null;
            if (blocked != null)
            {
                authority.CanStart = false;
                authority.State = PlayerResearchAuthorityState.Blocked;
                authority.FeedbackLocalizationKey = blocked;
            }
            return authority;
        }

        private string QuotePaidStart(string project, string slot, out ResearchTimingRule rule, out double usable,
            out double remaining, out bool affordable)
        {
            rule = null;
            usable = remaining = 0;
            affordable = false;
            if (TimingRules == null) return ResearchTimingRules.Disabled;
            if (Project == null)
            {
                string reason = TimingRules.Select(project, out rule);
                if (reason != null) return reason;
            }
            else if (Project.Id == project)
                rule = Project.Timing;
            else
                return ResearchTimingRules.Mismatch;
            if (rule.SlotId != slot || ProtectedResearchReserve == null || _save?.structureRuntime == null)
                return ResearchTimingRules.Mismatch;
            long reserve = ProtectedResearchReserve(_save);
            double wallet = _save.structureRuntime.ManaReserve;
            if (!double.IsFinite(wallet)) return ResearchTimingRules.StateInvalid;
            usable = Math.Max(0, wallet - reserve);
            remaining = wallet - rule.ManaCost;
            affordable = wallet - remaining == rule.ManaCost && remaining >= reserve;
            return null;
        }

        private PlayerResearchAuthoritySummary ResolveAuthority(bool hasValidRun)
        {
            if (_recoveryRequired?.Invoke() == true)
                return new PlayerResearchAuthoritySummary { RuleResolved = true,
                    State = PlayerResearchAuthorityState.Blocked,
                    FeedbackLocalizationKey = DetachedCanonicalWriteAuthority.RecoveryRequiredReason };
            GateEvaluationResult startGate = EvaluateGate(RestrictedActionType.ResearchStart);
            GateEvaluationResult claimGate = EvaluateGate(RestrictedActionType.ResearchComplete);
            var authority = PlayerResearchClaimAuthorityResolver.Resolve(
                _configuredProjectId, Project?.MeetsPrerequisites(_save) ?? hasValidRun,
                Pending, Progress, _save?.completedResearch,
                _pendingConfig, _progressConfig, EligibilityForSave(), _claimConfig, _verificationConfig, startGate, claimGate);
            authority.HasCompletedRun = hasValidRun;
            return authority;
        }

        private ResearchCompletionEligibilityScaffoldConfig EligibilityForSave()
        {
            var progress = Progress;
            if (!ResearchTimingRules.IsPaidReference(progress?.RuleSourceIdUsed)) return _eligibilityConfig;
            if (TimingRules == null || TimingRules.Resolve(progress.RuleSourceIdUsed, out var rule) != null ||
                rule.ProjectId != progress.ProjectId || rule.SlotId != progress.SlotId || _eligibilityConfig == null)
                return null;
            return new ResearchCompletionEligibilityScaffoldConfig {
                enabled = _eligibilityConfig.enabled, projectId = rule.ProjectId,
                ruleSourceId = _eligibilityConfig.ruleSourceId, requiredProgressUnits = rule.RequiredUnits
            };
        }

        private bool HasValidRun() => _hasValidRun != null && _hasValidRun();
        private GateEvaluationResult EvaluateGate(RestrictedActionType action) => _restrictedActionGate == null
            ? new GateEvaluationResult(false, BlockedInvalidKey)
            : _restrictedActionGate.Evaluate(new GateEvaluationInput(action, _isOnline?.Invoke() == true,
                _verificationPending?.Invoke() == true, AllowLocalMvpActions &&
                _claimConfig?.claimAuthorityMode == PlayerResearchClaimAuthorityResolver.LocalMvpAuthorityMode));

        private static PlayerResearchActionResult Result(bool succeeded, bool changed, PlayerResearchState state, string key, double progress, double required)
        {
            return new PlayerResearchActionResult
            {
                Succeeded = succeeded,
                StateChanged = changed,
                State = state,
                FeedbackLocalizationKey = key ?? string.Empty,
                ProgressUnits = progress,
                RequiredProgressUnits = required,
                WouldCallServer = false,
                WouldGrantRewards = false,
                WouldChargeCosts = false,
                WouldProcessOfflineProgress = false
            };
        }

        private static PlayerResearchActionResult FromAuthority(PlayerResearchAuthoritySummary authority, bool succeeded, bool changed)
        {
            authority = authority ?? new PlayerResearchAuthoritySummary { State = PlayerResearchAuthorityState.Blocked, FeedbackLocalizationKey = BlockedInvalidKey };
            PlayerResearchState state = authority.State == PlayerResearchAuthorityState.Available ? PlayerResearchState.Available :
                authority.State == PlayerResearchAuthorityState.InProgress ? PlayerResearchState.InProgress :
                authority.State == PlayerResearchAuthorityState.ReadyForLocalMvpClaim ? PlayerResearchState.ReadyToClaim :
                authority.State == PlayerResearchAuthorityState.Completed ? PlayerResearchState.Completed : PlayerResearchState.Blocked;
            PlayerResearchActionResult result = Result(succeeded, changed, state, authority.FeedbackLocalizationKey, authority.ProgressUnits, authority.RequiredProgressUnits);
            result.Authority = authority;
            result.CanClaimLocalMvp = authority.CanClaimLocalMvp;
            result.CanClaimProduction = authority.CanClaimProduction;
            result.UsesLocalMvpAuthority = authority.UsesLocalMvpAuthority;
            return result;
        }
    }
}
