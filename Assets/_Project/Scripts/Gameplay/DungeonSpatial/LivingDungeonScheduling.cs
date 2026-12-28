using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal static class LivingDungeonScheduling
    {
        internal const string Invalid = "living.scheduler.invalid_state";
        internal const string Boundary = "living.scheduler.closed_boundary_required";
        internal static void Change(LivingDungeonState state) => state.Revision = checked(state.Revision + 1);
        internal static void Activate(LivingDungeonState state, LivingDungeonProfile profile, long spacing, RunHistoryState history)
        {
            if (!state.IsDormant || spacing <= 0 || !AllocatorValid(history, state, true)) throw new InvalidOperationException(Invalid);
            state.Scheduler = new LivingDungeonScheduler { ProfileId = profile.Id, MinimumOpportunitySpacingUnits = spacing };
            Change(state);
        }
        internal static void UpgradeProfile(LivingDungeonState state, LivingDungeonProfile before, LivingDungeonProfile after)
        {
            if (!state.IsClosed || after.MaximumActive < before.MaximumActive || after.MaximumRetained < before.MaximumRetained ||
                after.MaximumCheckpointBytes < before.MaximumCheckpointBytes || after.MaximumPartyReplay < before.MaximumPartyReplay ||
                after.MaximumTotalReplay < before.MaximumTotalReplay || after.MaximumBaseSaveBytes < before.MaximumBaseSaveBytes ||
                after.MaximumOwnerBytes < before.MaximumOwnerBytes || after.MaximumCombatWork < before.MaximumCombatWork)
                throw new InvalidOperationException(Invalid);
            if (before.Id == after.Id) return;
            state.Scheduler.ProfileId = after.Id; Change(state);
        }
        internal static void Accept(LivingDungeonState state, long horizon)
        {
            var s = state.Scheduler ?? throw new InvalidOperationException(Invalid);
            if (horizon < 0 || horizon < s.AcceptedThrough) throw new InvalidOperationException(Invalid);
            if (horizon == s.AcceptedThrough) return;
            if (!state.IsClosed) throw new InvalidOperationException(Boundary);
            s.AcceptedThrough = horizon; Change(state);
        }
        // Allocation validity is deliberately gated on activation, preserving dormant historical behavior.
        internal static bool HistorySequence(ContractJsonNode history, out int sequence)
        {
            sequence = 0;
            if (history?.Kind != ContractJsonKind.Object || history.Fields.Count(f =>
                string.Equals(f.Key, "NextRunSequence", StringComparison.OrdinalIgnoreCase)) != 1 ||
                history.Fields.GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1)) return false;
            foreach (var item in history.Fields)
            {
                bool latest = string.Equals(item.Key, "LatestOutcome", StringComparison.OrdinalIgnoreCase);
                bool recent = string.Equals(item.Key, "RecentOutcomes", StringComparison.OrdinalIgnoreCase);
                if ((latest && item.Key != "LatestOutcome") || (recent && item.Key != "RecentOutcomes")) return false;
                if (latest && item.Value.Kind != ContractJsonKind.Null && !HistoryIdentityShape(item.Value, false)) return false;
                if (recent && item.Value.Kind != ContractJsonKind.Null &&
                    (item.Value.Kind != ContractJsonKind.Array || item.Value.Items.Any(record => !HistoryIdentityShape(record, true)))) return false;
            }
            var field = history.Fields.Single(f => string.Equals(f.Key, "NextRunSequence", StringComparison.OrdinalIgnoreCase));
            return field.Key == "NextRunSequence" && ContractJson.Int(field.Value, out sequence) && sequence > 0 &&
                field.Value.Text == sequence.ToString(CultureInfo.InvariantCulture);
        }
        private static bool HistoryIdentityShape(ContractJsonNode record, bool required)
        {
            if (record.Kind != ContractJsonKind.Object || record.Fields.GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1)) return false;
            var fields = record.Fields.Where(f => string.Equals(f.Key, "RunId", StringComparison.OrdinalIgnoreCase)).ToArray();
            return fields.Length == 0 ? !required : fields.Length == 1 && fields[0].Key == "RunId" && fields[0].Value.Kind == ContractJsonKind.String;
        }
        internal static bool AllocatorValid(RunHistoryState history, LivingDungeonState state, bool requireAvailable)
        {
            if (history == null || history.NextRunSequence <= 0 ||
                (requireAvailable && history.NextRunSequence == int.MaxValue)) return false;
            var recent = history.RecentOutcomes ?? Array.Empty<RunOutcomeRecord>();
            if (recent.Length != 0 && history.LatestOutcome == null) return false;
            var ids = new HashSet<int>();
            foreach (var r in recent)
                if (r == null || !Sequence(r.RunId, out int sequence) || sequence >= history.NextRunSequence || !ids.Add(sequence)) return false;
            // Unity's historical null-class encoding writes an exact default record for an empty latest slot.
            // Interpret only that byte-equivalent default with empty recent history as absence; preserve its bytes.
            bool emptyLatest = (history.RecentOutcomes?.Length ?? 0) == 0 && history.LatestOutcome != null &&
                UnityEngine.JsonUtility.ToJson(history.LatestOutcome) == UnityEngine.JsonUtility.ToJson(new RunOutcomeRecord());
            if (history.LatestOutcome != null && !emptyLatest)
            {
                if (!Sequence(history.LatestOutcome.RunId, out int latest) || latest >= history.NextRunSequence) return false;
                // Latest is an alias only for the final recent record; contradictory aliases are rejected.
                if (recent.Length != 0 && (recent[recent.Length - 1].RunId != history.LatestOutcome.RunId ||
                    UnityEngine.JsonUtility.ToJson(recent[recent.Length - 1]) != UnityEngine.JsonUtility.ToJson(history.LatestOutcome))) return false;
                ids.Add(latest);
            }
            foreach (var p in state.Parties)
                if (p.Sequence >= history.NextRunSequence || !ids.Add(p.Sequence)) return false;
            return true;
        }
        // Shared canonical run identity grammar; spans avoid allocation in research ticks.
        internal static bool Sequence(string id, out int sequence)
        {
            sequence = 0;
            if (id == null || id.Length <= 4 || !id.StartsWith("run-", StringComparison.Ordinal) || id[4] == '0') return false;
            // TryParse accepts trailing NULs; the original canonical string equality did not.
            for (int i = 4; i < id.Length; i++) if (id[i] < '0' || id[i] > '9') return false;
            return int.TryParse(id.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out sequence) && sequence > 0;
        }
        internal static void Pin(LivingDungeonParty party, RunExecution execution, LivingDungeonProfile profile)
        {
            var checkpoint = execution.ExportCheckpoint(profile.Checkpoints);
            if (party.StartIdentity != null && party.StartIdentity != checkpoint.StartIdentity) throw new InvalidOperationException(Invalid);
            party.StartIdentity = checkpoint.StartIdentity; party.CheckpointIdentity = checkpoint.Identity;
            party.NextOrdinal = checkpoint.NextOrdinal; party.Checkpoint = checkpoint.GetBytes();
        }
    }
}
