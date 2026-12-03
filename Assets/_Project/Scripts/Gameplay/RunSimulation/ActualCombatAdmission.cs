using System;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    // One immutable admitted input, carried in the successor start. The nested
    // predecessor start owns the unchanged topology, behaviors, traps and timing.
    internal sealed class ActualCombatAdmission
    {
        private const int StartVersion = 1;
        internal readonly ActualLevelCombatRules Rules;
        internal readonly int[] Levels;
        internal readonly bool[] Elite;
        internal readonly MonsterContinuityState Monsters;

        internal ActualCombatAdmission(ActualLevelCombatRules rules, int[] levels, bool[] elite,
            MonsterContinuityState monsters)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            Levels = (int[])levels.Clone();
            Elite = (bool[])elite.Clone();
            Monsters = monsters.Copy();
        }

        internal byte[] Capture(int sequence, byte[] predecessorStart, RunExecution execution) =>
            RunCheckpointCodec.Bytes(w => {
                w.Write(StartVersion);
                RunCheckpointCodec.Text(w, ActualLevelCombatRules.Executable);
                w.Write(sequence);
                RunCheckpointCodec.Blob(w, predecessorStart);
                RunCheckpointCodec.Text(w, Rules.Identity);
                w.Write(Levels.Length);
                for (int i = 0; i < Levels.Length; i++) { w.Write(Levels[i]); w.Write(Elite[i]); }
                var starts = Monsters.Records;
                w.Write(starts.Length);
                for (int i = 0; i < starts.Length; i++)
                {
                    var m = starts[i];
                    RunCheckpointCodec.Text(w, m.AssignmentId); w.Write(m.Level); w.Write(m.Health); w.Write(m.RevivalRequired);
                    WriteStats(w, Rules.Resolve(execution.Snapshot.MonsterStartOptions[i], m.Level, requireEnabled: true));
                }
                foreach (var member in execution.Party.Members)
                {
                    RunCheckpointCodec.Text(w, CombatC0Kernel.MemberId(execution.Party, member.MemberOrdinal));
                    RunCheckpointCodec.Text(w, member.ClassId);
                    RunCheckpointCodec.Text(w, member.BehaviorProfileId);
                    WriteStats(w, Rules.Resolve(member.ClassId, member.Level, requireEnabled: true));
                }
            });

        internal void ValidateMonsters(ActiveFloorRunSnapshot snapshot)
        {
            var starts = Monsters.Records;
            if (!starts.Select(m => m.AssignmentId).SequenceEqual(snapshot.MonsterStarts.Records.Select(m => m.AssignmentId),
                    StringComparer.Ordinal))
                throw new InvalidDataException(ActualLevelCombatRules.Invalid);
            var options = snapshot.MonsterStartOptions;
            for (int i = 0; i < starts.Length; i++)
            {
                var m = starts[i];
                var stats = Rules.Resolve(options[i], m.Level, requireEnabled: true);
                long ready = checked(((long)stats.MaxHealth * snapshot.MonsterReadinessNumerator +
                    snapshot.MonsterReadinessDenominator - 1) / snapshot.MonsterReadinessDenominator);
                if (m.Health < 0 || m.Health > stats.MaxHealth || m.Health == 0 && !m.RevivalRequired ||
                    m.RevivalRequired && m.Health >= ready)
                    throw new InvalidDataException(ActualLevelCombatRules.Invalid);
            }
        }

        private static void WriteStats(BinaryWriter writer, ActualCombatStats stats)
        {
            writer.Write(stats.Level);
            foreach (int attribute in stats.Attributes) writer.Write(attribute);
            writer.Write(stats.MaxHealth); writer.Write(stats.Attack); writer.Write(stats.Initiative);
            writer.Write(stats.PhysicalDefense); writer.Write(stats.MagicalDefense); writer.Write(stats.Range);
            RunCheckpointCodec.Text(writer, stats.Action);
            RunCheckpointCodec.Text(writer, stats.Subtype);
            RunCheckpointCodec.Text(writer, stats.Category); writer.Write(stats.Adjacent);
        }

        internal static RunExecution Recreate(byte[] bytes, RunCheckpointLimits limits)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (reader.ReadInt32() != StartVersion || RunCheckpointCodec.Text(reader) != ActualLevelCombatRules.Executable)
                throw new InvalidDataException("run.checkpoint.unsupported_rules");
            int sequence = reader.ReadInt32();
            byte[] geometry = RunCheckpointCodec.Blob(reader);
            string rulesIdentity = RunCheckpointCodec.Text(reader);
            var rules = ActualLevelCombatRules.Load();
            if (rules.Identity != rulesIdentity)
                throw new InvalidDataException("run.checkpoint.unsupported_rules");
            var baseline = CombatStartCapture.Recreate(geometry, limits, MonsterRecoveryRules.Executable);
            try
            {
                if (baseline.Party.RunId != "run-" + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                    reader.ReadInt32() != baseline.Party.Members.Count)
                    throw new InvalidDataException("run.checkpoint.invalid_inputs");
                var levels = new int[baseline.Party.Members.Count];
                var elite = new bool[levels.Length];
                for (int i = 0; i < levels.Length; i++)
                {
                    levels[i] = reader.ReadInt32(); elite[i] = RunCheckpointCodec.Flag(reader);
                }
                var records = new MonsterContinuityRecord[baseline.Snapshot.MonsterStarts.Records.Length];
                if (reader.ReadInt32() != records.Length) throw new InvalidDataException("run.checkpoint.invalid_inputs");
                for (int i = 0; i < records.Length; i++)
                {
                    records[i] = new MonsterContinuityRecord(RunCheckpointCodec.Text(reader), reader.ReadInt32(),
                        reader.ReadInt32(), RunCheckpointCodec.Flag(reader));
                    // All derived fields are authenticated by exact re-encoding below.
                    for (int stat = 0; stat < 13; stat++) reader.ReadInt32();
                    RunCheckpointCodec.Text(reader); RunCheckpointCodec.Text(reader);
                    RunCheckpointCodec.Text(reader); RunCheckpointCodec.Flag(reader);
                }
                var admission = new ActualCombatAdmission(rules, levels, elite, new MonsterContinuityState(records));
                var snapshot = baseline.Snapshot;
                var engine = new RunSimulationService(snapshot.Configuration, snapshot.LootConfiguration, snapshot.LootTableId);
                var execution = engine.CreateActualExecution(sequence, baseline, admission);
                if (bytes.SequenceEqual(execution.StartInputs)) return execution;
                execution.Abandon();
                throw new InvalidDataException("run.checkpoint.encoding");
            }
            finally { baseline.Abandon(); }
        }
    }

    public sealed partial class RunSimulationService
    {
        internal RunExecution AdmitActualCombat(int sequence, ActiveFloorRunSnapshot snapshot, RunLogicalTiming timing,
            ActualLevelCombatRules rules, LivingDungeonProfile profile, int maximumEventsPerBoundary,
            out TrapAdmissionBounds bounds, int[] preparedLevels = null, bool[] preparedElite = null,
            MonsterContinuityState preparedMonsters = null)
        {
            var baseline = StartTimedCombatSnapshot(sequence, snapshot, timing);
            try
            {
                int count = baseline.Party.Members.Count;
                var admission = new ActualCombatAdmission(rules, preparedLevels ?? Enumerable.Repeat(1, count).ToArray(),
                    preparedElite ?? new bool[count], preparedMonsters ?? snapshot.MonsterStarts);
                var execution = CreateActualExecution(sequence, baseline, admission);
                try
                {
                    execution.EnableTransfers();
                    bounds = TrapAdmissionAssurance.Check(execution, profile, maximumEventsPerBoundary);
                    return execution;
                }
                catch { execution.Abandon(); throw; }
            }
            finally { baseline.Abandon(); }
        }

        internal RunExecution CreateActualExecution(int sequence, RunExecution baseline, ActualCombatAdmission admission)
        {
            var snapshot = baseline.Snapshot.CopyForExecution();
            if (!snapshot.HasTrapAuthorization) throw new InvalidDataException("run.trap.unsupported_execution");
            admission.ValidateMonsters(snapshot);
            foreach (var floor in snapshot.Floors) floor.ValidateWithdrawalJoins(snapshot.CombatBounds);
            foreach (var floor in snapshot.Floors) floor.ValidateWithdrawalJoins(snapshot.CombatBounds);
            var execution = StartCapturedSnapshot(sequence, snapshot, baseline.CapturedTiming, null, true, admission: admission);
            execution.StartInputs = admission.Capture(sequence, baseline.StartInputs, execution);
            execution.PrefixDigest = RunCheckpointCodec.Hash(execution.StartInputs);
            execution.CommittedCombatWork = execution.Combat.Kernel.WorkCount;
            return execution;
        }

        internal RunCheckpointRestoreResult RestoreActualCombat(byte[] checkpoint, string identity, string start,
            long ordinal, RunCheckpointLimits limits, bool presentation = false) =>
            CombatCheckpointCodec.RestoreSupported(checkpoint, identity, start, ordinal, limits, presentation, allowActual: true);
    }
}
