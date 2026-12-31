using System;

namespace DungeonBuilder.M0.Economy
{
    public enum OfflinePassiveManaReason
    {
        Applied = 0,
        ZeroElapsedInterval = 1,
        AlreadyAtCapacity = 2,
        CurrentTimestampInvalid = 3,
        SavedTimestampInvalid = 4,
        BackwardClockMovement = 5,
        CanonicalStateOrConfigurationInvalid = 6,
        StaleSession = 7,
        PersistenceFailure = 8,
        NoManaGenerated = 9
    }

    /// <summary>
    /// Deterministic evidence for one offline grant attempt. This is derived evidence, not a
    /// writable gameplay authority or proof that a local clock is trustworthy.
    /// </summary>
    public sealed class OfflinePassiveManaResult
    {
        public OfflinePassiveManaReason Reason { get; internal set; }
        public long SourceSavedUtcUnix { get; internal set; }
        public long ObservedCurrentUtcUnix { get; internal set; }
        public long ObservedElapsedSeconds { get; internal set; }
        public double ApplicableOnlineManaPerHour { get; internal set; }
        public double ConfiguredBaseOfflineEfficiency { get; internal set; }
        public double EffectiveOfflineEfficiency { get; internal set; }
        public double EffectiveOfflineManaPerHour { get; internal set; }
        public double CalculatedPreCapacityAward { get; internal set; }
        public double ActualAwardedMana { get; internal set; }
        public double WalletBefore { get; internal set; }
        public double WalletAfter { get; internal set; }
        public double RecoveryManaSpent { get; internal set; }
        public double PublishedWallet => WalletAfter - RecoveryManaSpent;
        public double Capacity { get; internal set; }
        public bool CapacityLimited { get; internal set; }
        public bool PersistenceRequired { get; internal set; }
        public bool Persisted { get; internal set; }
        public PassiveManaRateSummary CanonicalRate { get; internal set; }

        public bool CalculationAccepted => Reason == OfflinePassiveManaReason.Applied ||
            Reason == OfflinePassiveManaReason.AlreadyAtCapacity ||
            Reason == OfflinePassiveManaReason.NoManaGenerated;

        internal OfflinePassiveManaResult WithPersistence(
            OfflinePassiveManaReason reason, bool persisted, double recoveryManaSpent = 0)
        {
            return new OfflinePassiveManaResult
            {
                Reason = reason,
                SourceSavedUtcUnix = SourceSavedUtcUnix,
                ObservedCurrentUtcUnix = ObservedCurrentUtcUnix,
                ObservedElapsedSeconds = ObservedElapsedSeconds,
                ApplicableOnlineManaPerHour = ApplicableOnlineManaPerHour,
                ConfiguredBaseOfflineEfficiency = ConfiguredBaseOfflineEfficiency,
                EffectiveOfflineEfficiency = EffectiveOfflineEfficiency,
                EffectiveOfflineManaPerHour = EffectiveOfflineManaPerHour,
                CalculatedPreCapacityAward = CalculatedPreCapacityAward,
                ActualAwardedMana = ActualAwardedMana,
                WalletBefore = WalletBefore,
                WalletAfter = WalletAfter,
                RecoveryManaSpent = recoveryManaSpent,
                Capacity = Capacity,
                CapacityLimited = CapacityLimited,
                PersistenceRequired = PersistenceRequired,
                Persisted = persisted,
                CanonicalRate = CanonicalRate
            };
        }
    }

    /// <summary>
    /// Resolves a single offline award from the canonical online mana/hour result. The caller
    /// supplies one captured current timestamp and an effective efficiency so a future approved
    /// research authority can modify the configured base without changing lifecycle/persistence.
    /// </summary>
    public sealed class CanonicalOfflinePassiveManaService
    {
        private const double SecondsPerHour = 3600d;
        private readonly PassiveOnlineManaConfigurationSnapshot configuration;
        private readonly CanonicalPassiveManaService canonicalOnline;
        internal bool MatchesRecoveryInputs(DungeonBuilder.M0.Gameplay.DungeonSpatial.RecoveryRuntimeInputs inputs) =>
            inputs != null && ReferenceEquals(configuration, inputs.Passive) && canonicalOnline.MatchesRecoveryInputs(inputs);

        public CanonicalOfflinePassiveManaService(
            PassiveOnlineManaConfigurationSnapshot configuration,
            CanonicalPassiveManaService canonicalOnline)
        {
            this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            this.canonicalOnline = canonicalOnline ?? throw new ArgumentNullException(nameof(canonicalOnline));
        }

        public OfflinePassiveManaResult Resolve(SaveData save,
            RunSimulationConfig heatConfiguration, long observedCurrentUtcUnix) =>
            Resolve(save, heatConfiguration, observedCurrentUtcUnix,
                configuration.BaseOfflineEfficiency);

        public OfflinePassiveManaResult Resolve(SaveData save,
            RunSimulationConfig heatConfiguration, long observedCurrentUtcUnix,
            double effectiveOfflineEfficiency)
        {
            long sourceTimestamp = save?.lastSavedUtcUnix ?? 0;
            double wallet = save?.structureRuntime?.ManaReserve ?? double.NaN;
            var result = new OfflinePassiveManaResult
            {
                Reason = OfflinePassiveManaReason.CanonicalStateOrConfigurationInvalid,
                SourceSavedUtcUnix = sourceTimestamp,
                ObservedCurrentUtcUnix = observedCurrentUtcUnix,
                ConfiguredBaseOfflineEfficiency = configuration.BaseOfflineEfficiency,
                EffectiveOfflineEfficiency = effectiveOfflineEfficiency,
                WalletBefore = wallet,
                WalletAfter = wallet,
                Capacity = canonicalOnline.ManaCapacity(save)
            };

            if (observedCurrentUtcUnix <= 0 || observedCurrentUtcUnix > UnixTimePoint.MaximumSeconds)
                return Reject(result, OfflinePassiveManaReason.CurrentTimestampInvalid);
            if (sourceTimestamp <= 0 || sourceTimestamp > UnixTimePoint.MaximumSeconds)
                return Reject(result, OfflinePassiveManaReason.SavedTimestampInvalid);
            if (observedCurrentUtcUnix < sourceTimestamp)
                return Reject(result, OfflinePassiveManaReason.BackwardClockMovement);
            result.ObservedElapsedSeconds = observedCurrentUtcUnix - sourceTimestamp;
            if (result.ObservedElapsedSeconds == 0)
                return Reject(result, OfflinePassiveManaReason.ZeroElapsedInterval);
            if (!FiniteNonnegative(wallet) ||
                !FiniteNonnegative(effectiveOfflineEfficiency))
                return result;

            PassiveManaRateSummary rate = canonicalOnline.ResolveRate(save, heatConfiguration);
            return Calculate(result, rate, result.ObservedElapsedSeconds);
        }

        // One formula shared by live legacy grants and read-only calculations.
        // Legacy callers still pass whole seconds with the original operation order.
        private static OfflinePassiveManaResult Calculate(OfflinePassiveManaResult result,
            PassiveManaRateSummary rate, double elapsedSeconds)
        {
            double wallet = result.WalletBefore;
            double effectiveOfflineEfficiency = result.EffectiveOfflineEfficiency;
            result.CanonicalRate = rate;
            if (rate == null || !rate.RuleResolved || !FiniteNonnegative(rate.ManaPerHour))
                return result;

            result.ApplicableOnlineManaPerHour = rate.ManaPerHour;
            result.EffectiveOfflineManaPerHour = rate.ManaPerHour * effectiveOfflineEfficiency;
            result.CalculatedPreCapacityAward = result.EffectiveOfflineManaPerHour *
                elapsedSeconds / SecondsPerHour;
            if (!FiniteNonnegative(result.EffectiveOfflineManaPerHour) ||
                !FiniteNonnegative(result.CalculatedPreCapacityAward))
                return result;

            double candidateWallet = wallet + result.CalculatedPreCapacityAward;
            result.CapacityLimited = candidateWallet > result.Capacity;
            // A purse that is over its limit earns nothing and loses nothing.
            result.WalletAfter = Math.Max(wallet, Math.Min(result.Capacity, candidateWallet));
            result.ActualAwardedMana = result.WalletAfter - wallet;
            result.PersistenceRequired = true;
            result.Reason = result.ActualAwardedMana > 0d
                ? OfflinePassiveManaReason.Applied
                : wallet >= result.Capacity
                    ? OfflinePassiveManaReason.AlreadyAtCapacity
                    : OfflinePassiveManaReason.NoManaGenerated;
            return result;
        }

        // Publication callers must prove the episode phase/duration independently.
        // A zero-duration obligation still closes durably and performs the one
        // applicable recovery pass. Grouped durations have no fabricated UTC end.
        internal OfflinePassiveManaResult ResolveRecoveryDuration(SaveData save,
            RunSimulationConfig heatConfiguration, long eligible100ns, bool legacyWholeSeconds)
        {
            double wallet = save?.structureRuntime?.ManaReserve ?? double.NaN;
            var result = new OfflinePassiveManaResult {
                Reason = OfflinePassiveManaReason.CanonicalStateOrConfigurationInvalid,
                SourceSavedUtcUnix = save?.lastSavedUtcUnix ?? 0,
                ObservedElapsedSeconds = eligible100ns / UnixTimePoint.UnitsPerSecond,
                WalletBefore = wallet, WalletAfter = wallet, Capacity = canonicalOnline.ManaCapacity(save),
                ConfiguredBaseOfflineEfficiency = configuration.BaseOfflineEfficiency,
                EffectiveOfflineEfficiency = configuration.BaseOfflineEfficiency };
            if (eligible100ns < 0 || eligible100ns >
                new UnixTimePoint(UnixTimePoint.MaximumSeconds, 9999999).Elapsed100nsSince(new UnixTimePoint(1, 0)) ||
                legacyWholeSeconds && eligible100ns % UnixTimePoint.UnitsPerSecond != 0 ||
                !FiniteNonnegative(wallet)) return result;
            double elapsed = eligible100ns / UnixTimePoint.UnitsPerSecond;
            if (!legacyWholeSeconds) elapsed += (double)(eligible100ns % UnixTimePoint.UnitsPerSecond) / UnixTimePoint.UnitsPerSecond;
            return Calculate(result, canonicalOnline.ResolveRate(save, heatConfiguration), elapsed);
        }

        private static OfflinePassiveManaResult Reject(OfflinePassiveManaResult result,
            OfflinePassiveManaReason reason)
        {
            result.Reason = reason;
            return result;
        }

        private static bool FiniteNonnegative(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0d;
    }
}
