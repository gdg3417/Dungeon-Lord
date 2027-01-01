using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    // Reads only the immutable pre-run knowledge and applicability fingerprint.
    public static class FloorTransitionPerceptionResolver
    {
        public static FloorTransitionPerception Resolve(ActiveFloorRunSnapshot snapshot, int nextFloorOrdinal,
            RunParty party)
        {
            if (snapshot == null || party == null) throw new ArgumentNullException(
                snapshot == null ? nameof(snapshot) : nameof(party));
            PhaseSixRunConfig config = snapshot.Configuration.PhaseSix;
            if (nextFloorOrdinal < 0 || nextFloorOrdinal >= snapshot.Floors.Count)
                return FloorTransitionPerception.Unknown(config);
            RunnableFloorSnapshot floor = snapshot.Floors[nextFloorOrdinal];
            FloorKnowledgeRecord record = snapshot.FloorKnowledge?.Records?.SingleOrDefault(item =>
                item != null && string.Equals(item.FloorInstanceId, floor.FloorInstanceId, StringComparison.Ordinal));
            return Resolve(record, floor.KnowledgeFingerprint, party.IntelligenceInterpretationFactor, config);
        }

        /// <summary>What a party of the native dungeon thinks of the next floor (owner decisions 2026-12-31, Y1 and Y2): the danger that
        /// it heard of when it came in, against its own level. How sure the reports are changes only the uncertainty.</summary>
        internal static FloorTransitionPerception Resolve(FloorTalk heard, double partyLevel, int tolerance,
            double intelligenceInterpretationFactor, PhaseSixRunConfig config)
        {
            if (heard.DangerCertainty <= 0 && heard.RewardCertainty <= 0) return FloorTransitionPerception.Unknown(config);
            double Unsure(double certainty) => certainty <= 0 ? config.UnknownInformationUncertainty :
                1 - Math.Max(0, Math.Min(1, certainty * intelligenceInterpretationFactor));
            return new FloorTransitionPerception(heard, heard.DangerCertainty <= 0 ? 0 : Math.Max(0, Math.Min(1, (heard.Danger - partyLevel) / tolerance)),
                (Unsure(heard.RewardCertainty) + Unsure(heard.DangerCertainty)) / 2);
        }

        public static FloorTransitionPerception Resolve(FloorKnowledgeRecord record, string fingerprint,
            double intelligenceInterpretationFactor, PhaseSixRunConfig config)
        {
            if (!PhaseSixRunConfigValidation.IsValid(config) ||
                !PhaseSixRunConfigValidation.Finite(intelligenceInterpretationFactor) ||
                intelligenceInterpretationFactor < 0d)
                throw new ArgumentException(PhaseSixRunConfigValidation.Invalid);
            if (record == null || !string.Equals(record.ApplicabilityFingerprint, fingerprint, StringComparison.Ordinal) ||
                !SpatialContractSha256.IsCanonical(fingerprint) ||
                !record.ConfidenceKnown || !PhaseSixRunConfigValidation.Unit(record.Confidence) ||
                record.Confidence <= 0d ||
                !PhaseSixRunConfigValidation.Finite(record.PerceivedRewardScore) || record.PerceivedRewardScore < 0d ||
                !PhaseSixRunConfigValidation.Finite(record.PerceivedDangerScore) || record.PerceivedDangerScore < 0d ||
                !record.RewardKnown && !record.DangerKnown)
                return FloorTransitionPerception.Unknown(config);
            double effective = Math.Max(0d, Math.Min(1d, record.Confidence * intelligenceInterpretationFactor));
            double rewardUncertainty = record.RewardKnown
                ? 1d - effective : config.UnknownInformationUncertainty;
            double dangerUncertainty = record.DangerKnown
                ? 1d - effective : config.UnknownInformationUncertainty;
            return new FloorTransitionPerception(record.RewardKnown,
                record.RewardKnown ? record.PerceivedRewardScore : 0d,
                record.DangerKnown, record.DangerKnown ? record.PerceivedDangerScore : 0d,
                (rewardUncertainty + dangerUncertainty) / 2d);
        }
    }
}
