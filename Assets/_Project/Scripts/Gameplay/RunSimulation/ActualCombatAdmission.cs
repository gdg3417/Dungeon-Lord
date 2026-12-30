using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    internal readonly struct ActualAdmittedMember
    {
        internal readonly string Id, ClassId, BehaviorId;
        internal readonly int Level;
        internal readonly bool Elite;

        internal ActualAdmittedMember(string id, string classId, string behaviorId, int level, bool elite)
        {
            Id = id;
            ClassId = classId;
            BehaviorId = behaviorId;
            Level = level;
            Elite = elite;
        }
    }

    internal sealed class ActualAdmittedRoster
    {
        internal readonly string RuleSourceId, IntelligenceId;
        internal readonly int Seed;
        internal readonly IReadOnlyList<ActualAdmittedMember> Members;

        internal ActualAdmittedRoster(string ruleSourceId, int seed, string intelligenceId,
            IEnumerable<ActualAdmittedMember> members)
        {
            RuleSourceId = ruleSourceId;
            Seed = seed;
            IntelligenceId = intelligenceId;
            Members = Array.AsReadOnly(members.ToArray());
        }

        internal static ActualAdmittedRoster FromSelection(RunParty party, int[] levels, bool[] elite)
        {
            if (levels != null && levels.Length != party.Members.Count || elite != null && elite.Length != party.Members.Count)
                throw new ArgumentException(ActualLevelCombatRules.Invalid);
            return new ActualAdmittedRoster(party.RuleSourceId, party.DeterministicSeed, party.IntelligenceId,
                party.Members.Select((member, i) => new ActualAdmittedMember(CombatC0Kernel.MemberId(party, i),
                    member.ClassId, member.BehaviorProfileId, levels?[i] ?? member.Level, elite?[i] ?? member.IsElite)));
        }

        internal RunParty CreateParty(PhaseFiveBConfig config, string runId, ActualLevelCombatRules rules, EliteBonus bonus = null)
        {
            if (!PhaseFiveBConfigValidation.IsValid(config) || RuleSourceId != config.PartyRuleSourceId ||
                Members.Count < config.MinPartySize || Members.Count > config.MaxPartySize)
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
            var intelligence = config.IntelligenceBands.SingleOrDefault(profile => profile.Id == IntelligenceId);
            if (intelligence == null) throw new InvalidDataException("run.checkpoint.invalid_inputs");
            var members = new RunPartyMember[Members.Count];
            var behaviors = new RunBehaviorProfile[Members.Count];
            for (int i = 0; i < Members.Count; i++)
            {
                var admitted = Members[i];
                var profile = config.Classes.SingleOrDefault(candidate => candidate.ClassId == admitted.ClassId);
                behaviors[i] = config.Behaviors.SingleOrDefault(candidate => candidate.Id == admitted.BehaviorId);
                if (admitted.Id != CombatC0Kernel.MemberId(runId, i) || profile == null || behaviors[i] == null)
                    throw new InvalidDataException("run.checkpoint.invalid_inputs");
                members[i] = new RunPartyMember(i, profile, behaviors[i], admitted.Level, admitted.Elite,
                    rules.Resolve(admitted.ClassId, admitted.Level, requireEnabled: true, elite: admitted.Elite ? bonus : null));
            }
            return new RunParty(runId, RuleSourceId, Seed, members, behaviors, intelligence);
        }
    }

    // Successor admission owns a detached start. Historical start readers and
    // seeded selection are never needed to reconstruct an admitted roster.
    internal sealed class ActualCombatAdmission
    {
        private const int StartVersion = 2;
        internal readonly ActualLevelCombatRules Rules;
        internal readonly ActualAdmittedRoster Roster;
        internal readonly IReadOnlyList<TileCoordinate> EntranceSockets;

        internal ActualCombatAdmission(ActualLevelCombatRules rules, ActualAdmittedRoster roster,
            IEnumerable<TileCoordinate> entrances)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            Roster = roster ?? throw new ArgumentNullException(nameof(roster));
            EntranceSockets = Array.AsReadOnly(entrances.ToArray());
        }

        internal byte[] Capture(int sequence, ActiveFloorRunSnapshot snapshot, RunLogicalTiming timing) =>
            RunCheckpointCodec.Bytes(w => {
                w.Write(StartVersion);
                RunCheckpointCodec.Text(w, ActualLevelCombatRules.Executable);
                RunCheckpointCodec.Text(w, Rules.Identity);
                w.Write(sequence);
                CombatStartCapture.WriteTiming(w, timing);
                snapshot.WriteCheckpoint(w);
                RunCheckpointCodec.Text(w, snapshot.ActiveManaRuleReference);
                snapshot.WriteTraps(w);
                CombatStartCapture.WriteGeometryRules(w, snapshot);
                foreach (var entrance in EntranceSockets) { w.Write(entrance.X); w.Write(entrance.Y); }

                w.Write(snapshot.MonsterReadinessNumerator);
                w.Write(snapshot.MonsterReadinessDenominator);
                var starts = snapshot.MonsterStarts.Records;
                var options = snapshot.MonsterStartOptions;
                w.Write(starts.Length);
                for (int i = 0; i < starts.Length; i++)
                {
                    var monster = starts[i];
                    RunCheckpointCodec.Text(w, monster.AssignmentId);
                    RunCheckpointCodec.Text(w, monster.ProfileOf(options[i]));
                    w.Write(monster.Level);
                    w.Write(monster.Health);
                    w.Write(monster.RevivalRequired);
                    WriteStats(w, Rules.Resolve(monster.ProfileOf(options[i]), monster.Level, requireEnabled: true));
                }

                RunCheckpointCodec.Text(w, Roster.RuleSourceId);
                w.Write(Roster.Seed);
                RunCheckpointCodec.Text(w, Roster.IntelligenceId);
                w.Write(Roster.Members.Count);
                foreach (var member in Roster.Members)
                {
                    RunCheckpointCodec.Text(w, member.Id);
                    RunCheckpointCodec.Text(w, member.ClassId);
                    RunCheckpointCodec.Text(w, member.BehaviorId);
                    w.Write(member.Level);
                    w.Write(member.Elite);
                    WriteStats(w, Rules.Resolve(member.ClassId, member.Level, requireEnabled: true));
                }
            });

        internal void Validate(ActiveFloorRunSnapshot snapshot)
        {
            if (snapshot?.HasTrapAuthorization != true) throw new InvalidDataException("run.trap.unsupported_execution");
            var rooms = CombatStartCapture.ValidateGeometry(snapshot);
            if (EntranceSockets.Count != snapshot.Floors.Count) throw new InvalidDataException("run.withdrawal.invalid_path");
            for (int i = 0; i < EntranceSockets.Count; i++)
                snapshot.Floors[i].ValidateWithdrawalJoins(snapshot.CombatBounds, EntranceSockets[i]);

            var starts = snapshot.MonsterStarts?.Records;
            var options = snapshot.MonsterStartOptions;
            if (starts == null || options == null || options.Length != starts.Length ||
                starts.Length > snapshot.CombatRules.MaximumWork || snapshot.MonsterReadinessNumerator <= 0 ||
                snapshot.MonsterReadinessDenominator < snapshot.MonsterReadinessNumerator)
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
            var byId = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < starts.Length; i++)
            {
                var monster = starts[i];
                if (!CanonicalSpatialSaveContracts.IsPersistentId(monster.AssignmentId) ||
                    i > 0 && string.CompareOrdinal(starts[i - 1].AssignmentId, monster.AssignmentId) >= 0)
                    throw new InvalidDataException("run.checkpoint.invalid_inputs");
                byId.Add(monster.AssignmentId, options[i]);
                var stats = Rules.Resolve(monster.ProfileOf(options[i]), monster.Level, requireEnabled: true);
                long ready = checked(((long)stats.MaxHealth * snapshot.MonsterReadinessNumerator +
                    snapshot.MonsterReadinessDenominator - 1) / snapshot.MonsterReadinessDenominator);
                if (monster.Health < 0 || monster.Health > stats.MaxHealth ||
                    monster.Health == 0 && !monster.RevivalRequired || monster.RevivalRequired && monster.Health >= ready)
                    throw new InvalidDataException(ActualLevelCombatRules.Invalid);
            }
            foreach (var assignment in rooms.SelectMany(room => room.OrderedAssignments())
                .Where(assignment => assignment.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId))
                if (!byId.TryGetValue(assignment.AssignmentId, out var option) || option != assignment.OptionId)
                    throw new InvalidDataException("run.checkpoint.invalid_inputs");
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

        private static void VerifyStats(BinaryReader reader, ActualCombatStats stats)
        {
            var expected = RunCheckpointCodec.Bytes(writer => WriteStats(writer, stats));
            if (!reader.ReadBytes(expected.Length).SequenceEqual(expected))
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
        }

        internal static RunExecution Recreate(byte[] bytes, RunCheckpointLimits limits)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            if (reader.ReadInt32() != StartVersion || RunCheckpointCodec.Text(reader) != ActualLevelCombatRules.Executable)
                throw new InvalidDataException("run.checkpoint.unsupported_rules");
            var rules = ActualLevelCombatRules.Load();
            if (RunCheckpointCodec.Text(reader) != rules.Identity)
                throw new InvalidDataException("run.checkpoint.unsupported_rules");
            int sequence = reader.ReadInt32();
            var timing = CombatStartCapture.ReadTiming(reader);
            var snapshot = ActiveFloorRunSnapshot.ReadCheckpoint(reader);
            string manaReference = RunCheckpointCodec.Text(reader);
            if (manaReference != null) snapshot.BindActiveMana(manaReference);
            snapshot.BindTraps(CapturedTraps.Read(reader, limits.MaximumReplayEvents));
            var (combat, bounds) = CombatStartCapture.ReadGeometryRules(reader, limits);
            var entrances = new TileCoordinate[snapshot.Floors.Count];
            for (int i = 0; i < entrances.Length; i++)
                entrances[i] = new TileCoordinate(reader.ReadInt32(), reader.ReadInt32());

            int numerator = reader.ReadInt32(), denominator = reader.ReadInt32();
            var records = new MonsterContinuityRecord[CombatStartCapture.Count(reader, combat.MaximumWork)];
            var options = new string[records.Length];
            for (int i = 0; i < records.Length; i++)
            {
                string id = RunCheckpointCodec.Text(reader);
                options[i] = RunCheckpointCodec.Text(reader);
                records[i] = new MonsterContinuityRecord(id, reader.ReadInt32(), reader.ReadInt32(), RunCheckpointCodec.Flag(reader));
                VerifyStats(reader, rules.Resolve(options[i], records[i].Level, requireEnabled: true));
            }
            snapshot.RestoreCombatInputs(combat, bounds, new MonsterContinuityState(records), 0, numerator, denominator, options);

            string ruleSourceId = RunCheckpointCodec.Text(reader);
            int seed = reader.ReadInt32();
            string intelligenceId = RunCheckpointCodec.Text(reader);
            var config = snapshot.Configuration;
            if (!PhaseFiveBConfigValidation.IsValid(config?.PhaseFiveB))
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
            var members = new ActualAdmittedMember[CombatStartCapture.Count(reader, config.PhaseFiveB.MaxPartySize)];
            for (int i = 0; i < members.Length; i++)
            {
                members[i] = new ActualAdmittedMember(RunCheckpointCodec.Text(reader), RunCheckpointCodec.Text(reader),
                    RunCheckpointCodec.Text(reader), reader.ReadInt32(), RunCheckpointCodec.Flag(reader));
                VerifyStats(reader, rules.Resolve(members[i].ClassId, members[i].Level, requireEnabled: true));
            }
            RunCheckpointCodec.End(reader);

            var admission = new ActualCombatAdmission(rules, new ActualAdmittedRoster(ruleSourceId, seed, intelligenceId, members),
                entrances);
            var engine = new RunSimulationService(config, snapshot.LootConfiguration, snapshot.LootTableId);
            var execution = engine.CreateActualExecution(sequence, snapshot, timing, admission);
            if (bytes.SequenceEqual(execution.StartInputs)) return execution;
            execution.Abandon();
            throw new InvalidDataException("run.checkpoint.encoding");
        }
    }

    public sealed partial class RunSimulationService
    {
        internal RunExecution AdmitActualCombat(int sequence, ActiveFloorRunSnapshot snapshot, RunLogicalTiming timing,
            ActualLevelCombatRules rules, LivingDungeonProfile profile, int maximumEventsPerBoundary,
            out TrapAdmissionBounds bounds, int[] preparedLevels = null, bool[] preparedElite = null,
            ActualAdmittedRoster selectedRoster = null)
        {
            if (snapshot == null || timing == null) throw new ArgumentException("run.checkpoint.invalid_inputs");
            if (selectedRoster != null && (preparedLevels != null || preparedElite != null))
                throw new ArgumentException("run.checkpoint.invalid_inputs");
            var roster = selectedRoster ?? ActualAdmittedRoster.FromSelection(
                RunPartyGenerator.Create(snapshot.Configuration.PhaseFiveB, RunId(sequence)), preparedLevels, preparedElite);
            var admission = new ActualCombatAdmission(rules, roster, snapshot.Floors.Select(floor => floor.EntranceSocket));
            var execution = CreateActualExecution(sequence, snapshot.CopyForExecution(), timing, admission);
            try
            {
                execution.EnableTransfers();
                bounds = TrapAdmissionAssurance.Check(execution, profile, maximumEventsPerBoundary);
                return execution;
            }
            catch { execution.Abandon(); throw; }
        }

        internal RunExecution CreateActualExecution(int sequence, ActiveFloorRunSnapshot snapshot, RunLogicalTiming timing,
            ActualCombatAdmission admission)
        {
            admission.Validate(snapshot);
            var execution = StartCapturedSnapshot(sequence, snapshot, timing, null, true, admission: admission);
            try
            {
                execution.StartInputs = admission.Capture(sequence, snapshot, timing);
                execution.PrefixDigest = RunCheckpointCodec.Hash(execution.StartInputs);
                execution.CommittedCombatWork = execution.Combat.Kernel.WorkCount;
                return execution;
            }
            catch { execution.Abandon(); throw; }
        }

        internal RunCheckpointRestoreResult RestoreActualCombat(byte[] checkpoint, string identity, string start,
            long ordinal, RunCheckpointLimits limits, bool presentation = false) =>
            CombatCheckpointCodec.RestoreSupported(checkpoint, identity, start, ordinal, limits, presentation, allowActual: true);
    }
}
