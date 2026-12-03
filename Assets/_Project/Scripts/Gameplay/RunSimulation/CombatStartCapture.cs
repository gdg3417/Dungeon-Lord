using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    // Format 2 owns this explicit input contract. Never append fields to the B1 capture.
    internal static class CombatStartCapture
    {
        internal const int Version = 1;
        private const int ActiveManaVersion = 2;
        private const int TrapAuthorizationVersion = 3;
        // One privately owned admission, including its hypothetical branch. This
        // stores validated start preparation, never a prefix or mutable execution.
        internal sealed class AdmissionPreparation : IDisposable
        {
            private PreparedStart prepared;
            private bool disposed;
            private sealed class PreparedStart
            {
                internal readonly byte[] Bytes, Wrapped;
                internal readonly string Executable;
                internal readonly RunCheckpointLimits Limits;
                internal readonly int Sequence;
                internal readonly long? Limit;
                internal readonly RunLogicalTiming Timing;
                internal readonly ActiveFloorRunSnapshot Snapshot;
                internal PreparedStart(byte[] bytes, byte[] wrapped, string executable, RunCheckpointLimits limits,
                    int sequence, long? limit, RunLogicalTiming timing, ActiveFloorRunSnapshot snapshot)
                {
                    Bytes = (byte[])bytes.Clone(); Wrapped = (byte[])wrapped.Clone();
                    Executable = executable; Limits = limits; Sequence = sequence; Limit = limit; Timing = timing;
                    // Never retain the shell exposed to the first execution.
                    Snapshot = snapshot.CopyForExecution();
                }
            }
            internal bool TryRecreate(byte[] bytes, byte[] wrapped, RunCheckpointLimits limits, string executable, out RunExecution execution)
            {
                if (disposed) throw new ObjectDisposedException(nameof(AdmissionPreparation));
                execution = null;
                var p = prepared;
                if (p == null || wrapped == null || executable != p.Executable ||
                    limits.MaximumBytes != p.Limits.MaximumBytes || limits.MaximumReplayEvents != p.Limits.MaximumReplayEvents ||
                    limits.MaximumCombatWork != p.Limits.MaximumCombatWork ||
                    !bytes.SequenceEqual(p.Bytes) || !wrapped.SequenceEqual(p.Wrapped)) return false;
                using var diagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.AdmissionStartReuse);
                var snapshot = p.Snapshot.CopyForExecution();
                var engine = new RunSimulationService(snapshot.Configuration, snapshot.LootConfiguration, snapshot.LootTableId);
                // The same start validator, planning/work charges, capture and exact
                // re-encoding still run on a fresh independently mutable execution.
                execution = engine.StartTimedCombatSnapshot(p.Sequence, snapshot, p.Timing,
                    executable == MonsterRecoveryRules.Executable, p.Limit);
                if (!bytes.SequenceEqual(execution.StartInputs)) {
                    execution.Abandon(); execution = null; throw new InvalidDataException("run.checkpoint.encoding");
                }
                return true;
            }
            internal void Remember(byte[] bytes, byte[] wrapped, RunCheckpointLimits limits, string executable,
                int sequence, long? limit, RunLogicalTiming timing, ActiveFloorRunSnapshot snapshot)
            {
                if (disposed) throw new ObjectDisposedException(nameof(AdmissionPreparation));
                // Ineligible inputs use the original decoder; they cannot replace
                // this admission's one proven preparation or grow retained memory.
                if (prepared == null && wrapped != null)
                    prepared = new PreparedStart(bytes, wrapped, executable, limits, sequence, limit, timing, snapshot);
            }
            public void Dispose() { prepared = null; disposed = true; }
        }
        internal static byte[] Capture(int sequence, ActiveFloorRunSnapshot snapshot, RunLogicalTiming timing,
            long? limit, bool persistent) => RunCheckpointCodec.Bytes(w => {
                bool activeMana = snapshot.ActiveManaRuleReference != null;
                bool traps = snapshot.HasTrapAuthorization;
                w.Write(traps ? TrapAuthorizationVersion : activeMana ? ActiveManaVersion : Version);
                RunCheckpointCodec.Text(w, persistent ? MonsterRecoveryRules.Executable : CombatC0Config.Executable);
                if (traps || activeMana) RunCheckpointCodec.Text(w, snapshot.ActiveManaRuleReference);
                w.Write(sequence); w.Write(limit.HasValue); if (limit.HasValue) w.Write(limit.Value);
                WriteTiming(w, timing);
                snapshot.WriteCheckpoint(w);
                if (traps) snapshot.WriteTraps(w);
                WriteGeometryRules(w, snapshot);
                var starts = persistent ? snapshot.MonsterStarts.Records : null;
                w.Write(starts != null);
                if (starts != null) {
                    w.Write(snapshot.MonsterStartLevel); w.Write(snapshot.MonsterReadinessNumerator); w.Write(snapshot.MonsterReadinessDenominator);
                    w.Write(starts.Length);
                    var options = snapshot.MonsterStartOptions;
                    for (int i = 0; i < starts.Length; i++) {
                        var m = starts[i]; RunCheckpointCodec.Text(w, m.AssignmentId); RunCheckpointCodec.Text(w, options[i]);
                        w.Write(m.Level); w.Write(m.Health); w.Write(m.RevivalRequired);
                    }
                }
            });

        internal static void WriteTiming(BinaryWriter w, RunLogicalTiming timing)
        {
            w.Write(timing.UnitsPerTileEdge); w.Write(timing.MonsterInteractionUnits); w.Write(timing.TrapInteractionUnits);
            w.Write(timing.LootInteractionUnits); w.Write(timing.FloorTransferUnits);
        }

        internal static RunLogicalTiming ReadTiming(BinaryReader r) =>
            new RunLogicalTiming(r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64());

        internal static void WriteGeometryRules(BinaryWriter w, ActiveFloorRunSnapshot snapshot)
        {
            var c = snapshot.CombatRules;
            RunCheckpointCodec.Text(w, c.RulesId); RunCheckpointCodec.Text(w, c.TargetingId);
            w.Write(c.MaximumRounds); w.Write(c.MaximumParticipants); w.Write(c.MaximumEncounters); w.Write(c.MaximumEvents); w.Write(c.MaximumWork);
            Profiles(w, c.Classes.ToArray()); Profiles(w, c.Monsters.ToArray());
            w.Write(snapshot.CombatBounds.Length);
            foreach (var b in snapshot.CombatBounds) {
                RunCheckpointCodec.Text(w, b.FloorId); RunCheckpointCodec.Text(w, b.RoomId); w.Write(b.Width); w.Write(b.Height);
            }
        }

        internal static (CombatC0QualificationConfig Combat, CombatC0RoomBounds[] Bounds) ReadGeometryRules(
            BinaryReader r, RunCheckpointLimits limits)
        {
            string rules = RunCheckpointCodec.Text(r), targeting = RunCheckpointCodec.Text(r);
            int rounds = r.ReadInt32(), participants = r.ReadInt32(), encounters = r.ReadInt32(), events = r.ReadInt32();
            long work = r.ReadInt64();
            if (rules != CombatC0Config.Executable || work <= 0 || work > limits.MaximumCombatWork)
                throw new InvalidDataException("run.checkpoint.combat_limit");
            var combat = new CombatC0QualificationConfig(rules, targeting, CombatC0Config.InitiativePolicy,
                rounds, participants, encounters, events, work, Profiles(r), Profiles(r));
            var bounds = new CombatC0RoomBounds[Count(r, work)];
            for (int i = 0; i < bounds.Length; i++) bounds[i] = new CombatC0RoomBounds(
                RunCheckpointCodec.Text(r), RunCheckpointCodec.Text(r), r.ReadInt32(), r.ReadInt32());
            return (combat, bounds);
        }

        private static void Profiles(BinaryWriter w, CombatC0AttackProfile[] profiles)
        {
            w.Write(profiles.Length);
            foreach (var p in profiles) {
                RunCheckpointCodec.Text(w, p.Id); RunCheckpointCodec.Text(w, p.AttackId);
                w.Write(p.Damage); w.Write(p.Initiative); w.Write(p.MonsterHealth); RunCheckpointCodec.Text(w, p.AttackType);
                w.Write(p.Range.HasValue); if (p.Range.HasValue) w.Write(p.Range.Value);
                w.Write(p.TargetClassOrder.Count); foreach (var id in p.TargetClassOrder) RunCheckpointCodec.Text(w, id);
            }
        }
        internal static int Count(BinaryReader r, long maximum)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > maximum || n > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException("run.checkpoint.encoding");
            return n;
        }
        private static CombatC0AttackProfile[] Profiles(BinaryReader r)
        {
            var profiles = new CombatC0AttackProfile[Count(r, r.BaseStream.Length)];
            for (int i = 0; i < profiles.Length; i++) {
                string id = RunCheckpointCodec.Text(r), attack = RunCheckpointCodec.Text(r);
                int damage = r.ReadInt32(), initiative = r.ReadInt32(), hp = r.ReadInt32(); string type = RunCheckpointCodec.Text(r);
                int? range = RunCheckpointCodec.Flag(r) ? r.ReadInt32() : (int?)null;
                var targets = new string[Count(r, r.BaseStream.Length)];
                for (int j = 0; j < targets.Length; j++) targets[j] = RunCheckpointCodec.Text(r);
                profiles[i] = new CombatC0AttackProfile(id, attack, damage, initiative, hp, targets, type, range);
            }
            return profiles;
        }
        internal static RunExecution Recreate(byte[] bytes, RunCheckpointLimits limits, string executable,
            AdmissionPreparation preparation = null, byte[] wrapped = null)
        {
            using var diagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.StartRecreation);
            if (preparation != null && preparation.TryRecreate(bytes, wrapped, limits, executable, out var reused)) return reused;
            using var preparationDiagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.StartPreparation);
            using (var r = new BinaryReader(new MemoryStream(bytes), new UTF8Encoding(false, true))) {
                int version = r.ReadInt32();
                if ((version != Version && version != ActiveManaVersion && version != TrapAuthorizationVersion) ||
                    RunCheckpointCodec.Text(r) != executable)
                    throw new InvalidDataException("run.checkpoint.unsupported_rules");
                string manaReference = version >= ActiveManaVersion ? RunCheckpointCodec.Text(r) : null;
                int sequence = r.ReadInt32(); long? limit = RunCheckpointCodec.Flag(r) ? r.ReadInt64() : (long?)null;
                var timing = ReadTiming(r);
                var snapshot = ActiveFloorRunSnapshot.ReadCheckpoint(r);
                if (manaReference != null) snapshot.BindActiveMana(manaReference);
                if (version == TrapAuthorizationVersion) snapshot.BindTraps(CapturedTraps.Read(r, limits.MaximumReplayEvents));
                var (combat, bounds) = ReadGeometryRules(r, limits);
                MonsterContinuityState starts = null;
                string[] options = null;
                int level = 0, numerator = 0, denominator = 0;
                if (RunCheckpointCodec.Flag(r)) {
                    level = r.ReadInt32(); numerator = r.ReadInt32(); denominator = r.ReadInt32();
                    var records = new MonsterContinuityRecord[Count(r, combat.MaximumWork)];
                    options = new string[records.Length];
                    for (int i = 0; i < records.Length; i++) {
                        string id = RunCheckpointCodec.Text(r); options[i] = RunCheckpointCodec.Text(r);
                        records[i] = new MonsterContinuityRecord(id, r.ReadInt32(), r.ReadInt32(), RunCheckpointCodec.Flag(r));
                    }
                    starts = new MonsterContinuityState(records);
                }
                RunCheckpointCodec.End(r);
                bool persistent = executable == MonsterRecoveryRules.Executable;
                if (persistent != (starts != null)) throw new InvalidDataException("run.checkpoint.invalid_inputs");
                snapshot.RestoreCombatInputs(combat, bounds, starts, level, numerator, denominator, options);
                Validate(snapshot, persistent);
                var engine = new RunSimulationService(snapshot.Configuration, snapshot.LootConfiguration, snapshot.LootTableId);
                var execution = engine.StartTimedCombatSnapshot(sequence, snapshot, timing, persistent, limit);
                if (!bytes.SequenceEqual(execution.StartInputs)) { execution.Abandon(); throw new InvalidDataException("run.checkpoint.encoding"); }
                preparation?.Remember(bytes, wrapped, limits, executable, sequence, limit, timing, snapshot);
                return execution;
            }
        }

        internal static void Validate(ActiveFloorRunSnapshot snapshot, bool persistent)
        {
            var rooms = ValidateGeometry(snapshot);
            var c = snapshot?.CombatRules;
            if (persistent) {
                ValidateHistoricalMonsters(snapshot, rooms, c);
            }
        }

        internal static MvpOrderedRouteRoom[] ValidateGeometry(ActiveFloorRunSnapshot snapshot)
        {
            var c = snapshot?.CombatRules;
            if (c == null || !c.IsProduction || snapshot.CombatBounds == null) throw new ArgumentException(CombatC0Kernel.InvalidState);
            for (int i = 0; i < snapshot.Floors.Count; i++) {
                if (snapshot.Floors[i].FloorIndex != i) throw new ArgumentException(CombatC0Kernel.InvalidState);
                snapshot.Floors[i].ValidateCombatCapture(c.MaximumWork);
            }
            var rooms = snapshot.Floors.SelectMany(f => f.MaterializePlan().RequiredRooms.Select(r => r.Room)).ToArray();
            if (rooms.Length != snapshot.CombatBounds.Length || rooms.Length > c.MaximumWork) throw new ArgumentException(CombatC0Kernel.InvalidState);
            var bounds = snapshot.CombatBounds.ToDictionary(b => (b.FloorId, b.RoomId));
            long cells = 0;
            foreach (var room in rooms) {
                var s = room.Spatial;
                if (s == null || !bounds.TryGetValue((s.FloorInstanceId, room.RoomInstanceId), out var b) ||
                    b.Width <= 0 || b.Height <= 0 || s.MaximumMaterializedTiles <= 0 ||
                    (long)b.Width * b.Height > s.MaximumMaterializedTiles ||
                    s.TraversableTiles == null || s.TraversableTiles.Length > s.MaximumMaterializedTiles ||
                    s.TraversableTiles.Any(t => t.X < 0 || t.Y < 0 || t.X >= b.Width || t.Y >= b.Height))
                    throw new ArgumentException(CombatC0Kernel.InvalidState);
                cells = checked(cells + s.TraversableTiles.Length);
                if (cells > c.MaximumWork) throw new ArgumentException(CombatC0Kernel.Workload);
            }
            return rooms;
        }

        private static void ValidateHistoricalMonsters(ActiveFloorRunSnapshot snapshot, MvpOrderedRouteRoom[] rooms,
            CombatC0QualificationConfig c)
        {
                var starts = snapshot.MonsterStarts?.Records ?? throw new ArgumentException(CombatC0Kernel.InvalidState);
                if (snapshot.MonsterStartLevel <= 0 || snapshot.MonsterReadinessNumerator <= 0 ||
                    snapshot.MonsterReadinessDenominator < snapshot.MonsterReadinessNumerator) throw new ArgumentException(CombatC0Kernel.InvalidState);
                if (starts.Length > c.MaximumWork || starts.Any(m => m == null || string.IsNullOrEmpty(m.AssignmentId) ||
                    m.Level != snapshot.MonsterStartLevel || m.Health < 0 || (m.Health == 0 && !m.RevivalRequired)) ||
                    !starts.Select(m => m.AssignmentId).SequenceEqual(starts.Select(m => m.AssignmentId).Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal)))
                    throw new ArgumentException(CombatC0Kernel.InvalidState);
                var states = starts.ToDictionary(m => m.AssignmentId, StringComparer.Ordinal);
                var options = snapshot.MonsterStartOptions;
                if (options == null || options.Length != starts.Length) throw new ArgumentException(CombatC0Kernel.InvalidState);
                for (int i = 0; i < starts.Length; i++) {
                    var profile = c.Monsters.SingleOrDefault(p => p.Id == options[i]);
                    if (profile == null || starts[i].Health > profile.MonsterHealth || starts[i].RevivalRequired &&
                        starts[i].Health >= checked(((long)profile.MonsterHealth * snapshot.MonsterReadinessNumerator +
                            snapshot.MonsterReadinessDenominator - 1) / snapshot.MonsterReadinessDenominator))
                        throw new ArgumentException(CombatC0Kernel.InvalidState);
                }
                var optionById = starts.Select((m, i) => (m.AssignmentId, Option: options[i])).ToDictionary(m => m.AssignmentId, m => m.Option, StringComparer.Ordinal);
                foreach (var a in rooms.SelectMany(r => r.OrderedAssignments()).Where(a => a.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId))
                    if (!states.ContainsKey(a.AssignmentId) || optionById[a.AssignmentId] != a.OptionId)
                        throw new ArgumentException(CombatC0Kernel.InvalidState);
        }
    }
}
