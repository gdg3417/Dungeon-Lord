using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineProposalDisposition { Started, InFlight, PendingInteraction, InvalidGeometry, Occupied }

    internal sealed class FineMotion
    {
        internal readonly struct ActorDefinition
        {
            internal readonly string Id;
            internal readonly FineCell Anchor;
            internal readonly FineMask Mask;
            internal readonly int DryFeetPerSecond;
            internal readonly int Health;
            internal readonly double TrapExpertise;
            internal readonly int RolePriority;
            internal readonly string Visit;
            internal readonly bool Adventurer;
            internal readonly string Station;
            internal readonly int Orientation;
            internal readonly IReadOnlyList<FineTurn> Turns;

            internal ActorDefinition(string id, FineCell anchor, FineMask mask, int dryFeetPerSecond,
                int health = 1, double trapExpertise = 0, int rolePriority = 0, string visit = "fixture",
                bool adventurer = true, string station = null, int orientation = 0, IEnumerable<FineTurn> turns = null)
            {
                Id = id;
                Anchor = anchor;
                Mask = mask;
                DryFeetPerSecond = dryFeetPerSecond;
                Health = health;
                TrapExpertise = trapExpertise;
                RolePriority = rolePriority;
                Visit = visit;
                Adventurer = adventurer;
                Station = station;
                Orientation = orientation;
                Turns = Array.AsReadOnly((turns ?? Array.Empty<FineTurn>()).ToArray());
            }
        }

        internal readonly struct Request
        {
            internal readonly string Id;
            internal readonly int Dx;
            internal readonly int Dy;
            internal readonly FineTurn Turn;

            internal Request(string id, int dx, int dy) { Id = id; Dx = dx; Dy = dy; Turn = null; }
            internal Request(string id, FineTurn turn) { Id = id; Dx = Dy = 0; Turn = turn; }
            internal bool SameAs(Request other) => Id == other.Id && Dx == other.Dx && Dy == other.Dy &&
                ReferenceEquals(Turn, other.Turn);
        }

        internal sealed class FineTurn
        {
            internal int From { get; }
            internal int To { get; }
            internal FineMask Before { get; }
            internal FineMask After { get; }
            internal FineMask Clearance { get; }
            internal FineMask Exposure { get; }
            internal FineTurn Reverse { get; }

            internal FineTurn(int from, int to, FineMask before, FineMask after, FineMask clearance, FineMask exposure)
                : this(from, to, before, after, clearance, exposure, null)
            {
                Reverse = new FineTurn(to, from, after, before, clearance, exposure, this);
            }

            private FineTurn(int from, int to, FineMask before, FineMask after, FineMask clearance,
                FineMask exposure, FineTurn paired)
            {
                if (from < 0 || from >= 8 || to < 0 || to >= 8 ||
                    ((from + 1) % 8 != to && (to + 1) % 8 != from) ||
                    before.Offsets.SequenceEqual(after.Offsets) ||
                    before.Offsets.Concat(after.Offsets).Except(exposure.Offsets).Any() ||
                    exposure.Offsets.Except(clearance.Offsets).Any())
                    throw new ArgumentException("fine.motion.invalid_authored_turn");
                From = from;
                To = to;
                Before = before;
                After = after;
                Clearance = clearance;
                Exposure = exposure;
                Reverse = paired;
            }
        }

        internal readonly struct Arrival
        {
            internal readonly string Id;
            internal readonly FineCell Before;
            internal readonly FineCell After;
            internal readonly FineTurn Turn;
            internal readonly bool Adventurer;
            internal readonly FineMask BeforeMask;
            internal Arrival(string id, FineCell before, FineCell after, FineTurn turn, bool adventurer,
                FineMask beforeMask)
            {
                Id = id;
                Before = before;
                After = after;
                Turn = turn;
                Adventurer = adventurer;
                BeforeMask = beforeMask;
            }

            internal Request Inverse() => Turn == null
                ? new Request(Id, Before.X - After.X, Before.Y - After.Y) : new Request(Id, Turn.Reverse);
        }

        internal readonly struct ObservedTransit
        {
            internal FineCell Destination { get; }
            internal FineOuterTime StartedAt { get; }
            internal FineOuterTime DueAt { get; }
            internal int DestinationOrientation { get; }

            internal ObservedTransit(FineCell destination, FineOuterTime startedAt, FineOuterTime dueAt, int orientation)
            {
                Destination = destination;
                StartedAt = startedAt;
                DueAt = dueAt;
                DestinationOrientation = orientation;
            }
        }

        private sealed class Actor
        {
            internal FineCell Anchor;
            internal FineMask Mask;
            internal int Orientation;
            internal ActorDefinition Definition;
            internal int Health;
            internal long RoundingDebt;
            internal Transit Pending;
            internal long? WaitingSince;
            internal long WaitingRevision;
            internal Request WaitingRequest;
            internal Actor Copy() => (Actor)MemberwiseClone();
        }

        private sealed class Transit
        {
            internal FineCell Destination;
            internal long Started, Due;
            internal long RoundingDebt;
            internal HashSet<FineCell> Reserved;
            internal FineTurn Turn;
        }

        private readonly FineFloorGeometry floor;
        private readonly SortedDictionary<string, Actor> actors = new SortedDictionary<string, Actor>(StringComparer.Ordinal);
        private readonly HashSet<FineCell> corpses = new HashSet<FineCell>();
        private readonly int cardinalDistance;
        private readonly int diagonalDistance;
        private readonly int corpsePercent;
        private readonly FineTrapContacts traps;
        // Traps that this party has settled, those without an effect included. The clock tells two traps at one moment apart
        // by this number. The notes are only for looking at in this process: nothing in play reads them, and no save holds
        // them, because their number has no limit.
        private int trapOutcomeCount;
        private TrapNote trapNotes;
        private readonly Dictionary<string, FineProposalDisposition> proposals =
            new Dictionary<string, FineProposalDisposition>(StringComparer.Ordinal);
        private bool initialContactsEvaluated;
        private long revision;

        internal long Now { get; private set; }
        internal long ReservationChecks { get; private set; }
        internal long RejectedRequests { get; private set; }
        internal long CompletedTransitions { get; private set; }
        internal int PendingMovements => actors.Values.Count(actor => actor.Pending != null);
        internal long Revision => revision;
        private int Distance(int dx, int dy) => dx != 0 && dy != 0 ? diagonalDistance : cardinalDistance;

        // Speed is constant in a single-body plan. The sum of the scaled
        // distances therefore orders estimated elapsed time before rounding.
        internal long TravelNumerator(Request request, ISet<FineCell> sweep, ISet<FineCell> terrain) =>
            (long)Distance(request.Dx, request.Dy) *
            (request.Turn == null && sweep.Overlaps(terrain) ? corpsePercent : 100);
        internal FineProposalDisposition LastProposal(string id) => proposals[id];
        internal int TrapOutcomeCount => trapOutcomeCount;
        internal IReadOnlyList<FineTrapOutcome> TrapOutcomes
        {
            get
            {
                var notes = new List<FineTrapOutcome>();
                for (var note = trapNotes; note != null; note = note.Earlier) notes.Add(note.Outcome);
                notes.Reverse();
                return notes;
            }
        }
        internal FineReachedTrap NextTrapContact => traps?.PeekNext();
        internal long? NextTransitionAt
        {
            get
            {
                long? due = null;
                foreach (var actor in actors.Values)
                    if (actor.Pending != null && (!due.HasValue || actor.Pending.Due < due.Value))
                        due = actor.Pending.Due;
                return due;
            }
        }

        // Something of an adventurer is still going on: a step, or a trap that has to be settled. Monsters do not count.
        internal bool PartyMoves => traps?.NextDue != null || actors.Values.Any(actor => actor.Pending != null && actor.Definition.Adventurer);

        // The cells that each body holds: where it stands and, during a step, where it goes.
        internal Dictionary<string, HashSet<FineCell>> Claims() => actors.ToDictionary(pair => pair.Key,
            pair => new HashSet<FineCell>(pair.Value.Pending?.Reserved ?? pair.Value.Mask.At(pair.Value.Anchor)), StringComparer.Ordinal);

        internal long? NextDeadline
        {
            get
            {
                long? transition = NextTransitionAt, contact = traps?.NextDue;
                if (!transition.HasValue) return contact;
                return contact.HasValue ? Math.Min(transition.Value, contact.Value) : transition;
            }
        }

        internal FineMotion(FineFloorGeometry floor, IEnumerable<ActorDefinition> initial, int cardinalDistance,
            int diagonalDistance, int corpsePercent, FineTrapContacts traps = null, long initialElapsed = 0)
        {
            if (cardinalDistance <= 0 || diagonalDistance <= cardinalDistance || corpsePercent <= 100 || initialElapsed < 0)
                throw new ArgumentException("fine.motion.invalid_timing");
            this.floor = floor;
            this.cardinalDistance = cardinalDistance;
            this.diagonalDistance = diagonalDistance;
            this.corpsePercent = corpsePercent;
            this.traps = traps;
            Now = initialElapsed;
            var occupied = new HashSet<FineCell>();
            foreach (var definition in initial)
            {
                if (string.IsNullOrWhiteSpace(definition.Id) || string.IsNullOrWhiteSpace(definition.Visit) ||
                    definition.DryFeetPerSecond <= 0 || definition.DryFeetPerSecond > cardinalDistance ||
                    definition.Health <= 0 || !(definition.TrapExpertise >= 0 && definition.TrapExpertise <= 1) ||
                    definition.Orientation < 0 || definition.Orientation >= 8 ||
                    !ValidTurnProfile(definition) ||
                    !floor.Fits(definition.Mask, definition.Anchor) ||
                    !AllowsScope(floor, definition, definition.Mask.At(definition.Anchor)) ||
                    definition.Mask.At(definition.Anchor).Any(cell => !occupied.Add(cell)))
                    throw new ArgumentException("fine.motion.invalid_admission");
                actors.Add(definition.Id, new Actor
                {
                    Anchor = definition.Anchor, Mask = definition.Mask, Definition = definition,
                    Health = definition.Health, Orientation = definition.Orientation
                });
            }
            if (traps != null)
            {
                traps.Bind();
                EvaluateAdmissionContacts();
            }
        }

        private FineMotion(FineMotion predecessor, FineTrapContacts restoredContacts = null)
        {
            floor = predecessor.floor;
            cardinalDistance = predecessor.cardinalDistance;
            diagonalDistance = predecessor.diagonalDistance;
            corpsePercent = predecessor.corpsePercent;
            traps = restoredContacts ?? predecessor.traps?.ForkCanonical();
            foreach (var pair in predecessor.actors)
            {
                var actor = pair.Value.Copy();
                if (actor.Pending is Transit transit)
                    actor.Pending = new Transit {
                        Destination = transit.Destination, Started = transit.Started, Due = transit.Due, RoundingDebt = transit.RoundingDebt,
                        Turn = transit.Turn, Reserved = new HashSet<FineCell>(transit.Reserved)
                    };
                actors.Add(pair.Key, actor);
            }
            corpses.UnionWith(predecessor.corpses);
            trapOutcomeCount = predecessor.trapOutcomeCount;
            trapNotes = predecessor.trapNotes;
            foreach (var pair in predecessor.proposals) proposals.Add(pair.Key, pair.Value);
            initialContactsEvaluated = predecessor.initialContactsEvaluated;
            revision = predecessor.revision;
            Now = predecessor.Now;
            ReservationChecks = predecessor.ReservationChecks;
            RejectedRequests = predecessor.RejectedRequests;
            CompletedTransitions = predecessor.CompletedTransitions;
        }

        internal FineMotion ForkCanonical() => new FineMotion(this);

        // The foreground owner certifies destination occupancy before allowing a
        // carry. The constructor validates every new pose and establishes initial
        // contacts at the actual run-relative landing time.
        internal FineMotion Land(FineFloorGeometry destination, IReadOnlyDictionary<string, FineCell> anchors,
            string visit, long elapsed, FineTrapContacts contacts, IEnumerable<ActorDefinition> defenders = null)
        {
            var survivors = actors.Where(pair => pair.Value.Definition.Adventurer).ToArray();
            if (PartyMoves || elapsed < Now || survivors.Length == 0 || anchors.Count != survivors.Length ||
                survivors.Any(pair => !anchors.ContainsKey(pair.Key)))
                throw new InvalidOperationException("fine.motion.unproven_landing");
            var roster = survivors.Select(pair =>
            {
                var actor = pair.Value;
                var profile = actor.Definition;
                var anchor = anchors[pair.Key];
                if (!actor.Mask.At(anchor).All(cell => destination.Region(cell) == destination.EntranceRegion))
                    throw new ArgumentException("fine.motion.unproven_landing");
                return new ActorDefinition(pair.Key, anchor, actor.Mask, profile.DryFeetPerSecond, actor.Health,
                    profile.TrapExpertise, profile.RolePriority, visit, orientation: actor.Orientation, turns: profile.Turns);
            }).ToArray();
            var result = new FineMotion(destination, roster.Concat(defenders ?? Array.Empty<ActorDefinition>()),
                cardinalDistance, diagonalDistance, corpsePercent, contacts, elapsed);
            foreach (var pair in survivors) result.actors[pair.Key].RoundingDebt = pair.Value.RoundingDebt;
            var landed = result.TrapOutcomes;
            result.trapOutcomeCount = trapOutcomeCount;
            result.trapNotes = trapNotes;
            foreach (var outcome in landed) result.Settle(outcome);
            result.CompletedTransitions = CompletedTransitions;
            result.ReservationChecks = ReservationChecks;
            result.RejectedRequests = RejectedRequests;
            result.revision = checked(revision + 1);
            return result;
        }

        internal byte[] CanonicalProjection() => RunSimulation.RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(Now); writer.Write(revision); writer.Write(initialContactsEvaluated);
            writer.Write(ReservationChecks); writer.Write(RejectedRequests); writer.Write(CompletedTransitions);
            writer.Write(actors.Count);
            foreach (var pair in actors)
            {
                var actor = pair.Value;
                writer.Write(pair.Key);
                Cell(actor.Anchor);
                Cells(actor.Mask.Offsets);
                writer.Write(actor.Orientation); writer.Write(actor.Health); writer.Write(actor.RoundingDebt);
                writer.Write(actor.WaitingSince ?? -1);
                if (actor.WaitingSince.HasValue)
                {
                    writer.Write(actor.WaitingRevision); writer.Write(actor.WaitingRequest.Id);
                    writer.Write(actor.WaitingRequest.Dx); writer.Write(actor.WaitingRequest.Dy);
                    writer.Write(actor.WaitingRequest.Turn?.To ?? -1);
                }
                writer.Write(actor.Pending != null);
                if (actor.Pending is Transit move)
                {
                    Cell(move.Destination);
                    writer.Write(move.Started); writer.Write(move.Due); writer.Write(move.RoundingDebt); writer.Write(move.Turn?.To ?? -1);
                    Cells(move.Reserved);
                }
            }
            Cells(corpses);
            writer.Write(proposals.Count);
            foreach (var pair in proposals.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                writer.Write(pair.Key); writer.Write((int)pair.Value);
            }
            writer.Write(traps != null);
            traps?.WriteCanonicalProjection(writer);
            writer.Write(trapOutcomeCount);

            void Cell(FineCell cell) { writer.Write(cell.X); writer.Write(cell.Y); }
            void Cells(IEnumerable<FineCell> cells)
            {
                var ordered = cells.OrderBy(cell => cell).ToArray();
                writer.Write(ordered.Length);
                foreach (var cell in ordered) Cell(cell);
            }
        });

        internal static FineMotion RestoreRoot(byte[] bytes, SpatialSerializedInputLimits limits, FineFloorGeometry geometry,
            IReadOnlyDictionary<string, ActorDefinition> profiles, int cardinal, int diagonal, int corpsePercent,
            IReadOnlyList<FineTrapTrigger> currentTraps, long trapInterval, double mitigation)
        {
            const string invalid = "fine.motion.invalid_root";
            if (!limits.IsValid || bytes == null || bytes.Length > limits.MaximumInputBytes || geometry == null || profiles == null ||
                trapInterval <= 0) throw new InvalidDataException(invalid);
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
            long now = NonNegative(), revision = NonNegative();
            bool evaluated = reader.ReadBoolean();
            var motion = new FineMotion(geometry, Array.Empty<ActorDefinition>(), cardinal, diagonal, corpsePercent, initialElapsed: now)
            {
                revision = revision, initialContactsEvaluated = evaluated, ReservationChecks = NonNegative(),
                RejectedRequests = NonNegative(), CompletedTransitions = NonNegative()
            };
            var occupied = new Dictionary<FineCell, string>();
            int bodies = Count();
            for (int index = 0; index < bodies; index++)
            {
                string id = reader.ReadString();
                if (!profiles.TryGetValue(id, out var definition) || definition.Id != id || !ValidTurnProfile(definition) ||
                    definition.DryFeetPerSecond <= 0 || definition.DryFeetPerSecond > cardinal ||
                    string.IsNullOrWhiteSpace(definition.Visit) || !(definition.TrapExpertise >= 0 && definition.TrapExpertise <= 1))
                    throw new InvalidDataException(invalid);
                var anchor = Cell();
                var mask = new FineMask(Cells());
                int orientation = reader.ReadInt32(), hp = reader.ReadInt32();
                long debt = NonNegative();
                long denominator = definition.DryFeetPerSecond * 100L;
                var authoredMask = orientation == definition.Orientation ? definition.Mask :
                    definition.Turns.FirstOrDefault(turn => turn.To == orientation)?.After;
                if (hp <= 0 || authoredMask == null || !mask.Offsets.SequenceEqual(authoredMask.Offsets) ||
                    orientation < 0 || orientation >= 8 || debt >= denominator || !geometry.Fits(mask, anchor) ||
                    !AllowsScope(geometry, definition, mask.At(anchor)) || motion.actors.ContainsKey(id))
                    throw new InvalidDataException(invalid);
                var actor = new Actor { Anchor = anchor, Mask = mask, Orientation = orientation, Definition = definition, Health = hp, RoundingDebt = debt };
                motion.actors.Add(id, actor);
                Reserve(id, mask.At(anchor));

                long waiting = reader.ReadInt64();
                if (waiting < -1 || waiting > now) throw new InvalidDataException(invalid);
                if (waiting >= 0)
                {
                    actor.WaitingSince = waiting;
                    actor.WaitingRevision = NonNegative();
                    if (actor.WaitingRevision > revision || reader.ReadString() != id) throw new InvalidDataException(invalid);
                    int dx = reader.ReadInt32(), dy = reader.ReadInt32();
                    actor.WaitingRequest = RequestFor(id, actor, dx, dy, reader.ReadInt32());
                    if (!TrySweep(geometry, definition, anchor, mask, orientation, actor.WaitingRequest, out _))
                        throw new InvalidDataException(invalid);
                }
                if (!reader.ReadBoolean()) continue;
                var destination = Cell();
                long started = NonNegative(), due = NonNegative(), nextDebt = NonNegative();
                var request = RequestFor(id, actor, checked(destination.X - anchor.X), checked(destination.Y - anchor.Y), reader.ReadInt32());
                var reserved = new HashSet<FineCell>(Cells());
                if (waiting >= 0 || started > now || due <= now || nextDebt >= denominator ||
                    !TrySweep(geometry, definition, anchor, mask, orientation, request, out var sweep) || !sweep.SetEquals(reserved))
                    throw new InvalidDataException(invalid);
                Reserve(id, reserved);
                actor.Pending = new Transit {
                    Destination = destination, Started = started, Due = due, RoundingDebt = nextDebt, Reserved = reserved, Turn = request.Turn
                };
            }

            foreach (var corpse in Cells())
            {
                if (!geometry.Walkable(corpse)) throw new InvalidDataException(invalid);
                motion.corpses.Add(corpse);
            }
            int proposals = Count();
            for (int index = 0; index < proposals; index++)
            {
                string id = reader.ReadString();
                int disposition = reader.ReadInt32();
                if (!profiles.ContainsKey(id) || motion.proposals.ContainsKey(id) ||
                    disposition < (int)FineProposalDisposition.Started || disposition > (int)FineProposalDisposition.Occupied)
                    throw new InvalidDataException(invalid);
                motion.proposals.Add(id, (FineProposalDisposition)disposition);
            }
            if (reader.ReadBoolean())
            {
                if (!evaluated || currentTraps == null) throw new InvalidDataException(invalid);
                motion = new FineMotion(motion, FineTrapContacts.ReadRoot(reader, limits, currentTraps, trapInterval, mitigation, now));
            }
            else if (evaluated || currentTraps != null) throw new InvalidDataException(invalid);

            motion.trapOutcomeCount = reader.ReadInt32();
            if (motion.trapOutcomeCount < 0) throw new InvalidDataException(invalid);
            if (reader.BaseStream.Position != reader.BaseStream.Length || !bytes.AsSpan().SequenceEqual(motion.CanonicalProjection()))
                throw new InvalidDataException(invalid);
            return motion;

            long NonNegative()
            {
                long value = reader.ReadInt64();
                return value >= 0 ? value : throw new InvalidDataException(invalid);
            }

            int Count()
            {
                int count = reader.ReadInt32();
                if (count < 0 || count > limits.MaximumCollectionRecords) throw new InvalidDataException(invalid);
                return count;
            }

            FineCell Cell() => new FineCell(reader.ReadInt32(), reader.ReadInt32());

            FineCell[] Cells()
            {
                var values = new FineCell[Count()];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = Cell();
                    if (i != 0 && values[i - 1].CompareTo(values[i]) >= 0) throw new InvalidDataException(invalid);
                }
                return values;
            }

            Request RequestFor(string id, Actor actor, int dx, int dy, int turn)
            {
                if (turn == -1)
                {
                    if (dx < -1 || dx > 1 || dy < -1 || dy > 1 || dx == 0 && dy == 0)
                        throw new InvalidDataException(invalid);
                    return new Request(id, dx, dy);
                }
                var authored = actor.Definition.Turns.SingleOrDefault(item => item.From == actor.Orientation && item.To == turn);
                if (dx != 0 || dy != 0 || authored == null) throw new InvalidDataException(invalid);
                return new Request(id, authored);
            }

            void Reserve(string id, IEnumerable<FineCell> cells)
            {
                foreach (var cell in cells)
                {
                    if (occupied.TryGetValue(cell, out string other) && other != id) throw new InvalidDataException(invalid);
                    occupied[cell] = id;
                }
            }
        }

        private static bool ValidTurnProfile(ActorDefinition actor)
        {
            if (actor.Turns == null || actor.Turns.Any(turn => turn == null)) return false;
            var masks = new Dictionary<int, FineMask> { { actor.Orientation, actor.Mask } };
            var edges = new HashSet<(int, int)>();
            foreach (var turn in actor.Turns)
            {
                if (!edges.Add((turn.From, turn.To)) || !Allows(turn.From, turn.Before) || !Allows(turn.To, turn.After) ||
                    !actor.Turns.Contains(turn.Reverse)) return false;
            }
            return true;

            bool Allows(int orientation, FineMask mask)
            {
                if (masks.TryGetValue(orientation, out var prior)) return prior.Offsets.SequenceEqual(mask.Offsets);
                masks.Add(orientation, mask);
                return true;
            }
        }

        private void EvaluateAdmissionContacts()
        {
            if (initialContactsEvaluated) return;
            initialContactsEvaluated = true;
            foreach (var pair in actors)
            {
                var actor = pair.Value;
                var endpoint = new HashSet<FineCell>(actor.Mask.At(actor.Anchor));
                RecordReached(pair.Key, actor, endpoint, endpoint);
            }
        }

        internal FineCell Position(string id) => actors[id].Anchor;
        internal int Orientation(string id) => actors[id].Orientation;
        internal int Health(string id) => actors.TryGetValue(id, out var actor) ? actor.Health : 0;
        internal bool HasCorpse(FineCell cell) => corpses.Contains(cell);
        internal void ReleaseFloorCorpses() => corpses.Clear();
        internal bool Held(string id) => traps?.IsHeld(id) == true;
        internal bool InFlight(string id) => actors.TryGetValue(id, out var actor) && actor.Pending != null;

        internal ActorDefinition[] InspectQuiet()
        {
            if (NextDeadline.HasValue) throw new InvalidOperationException("fine.motion.not_quiet");
            return InspectCommitted();
        }

        // The adventurers, standing still. Monsters may walk meanwhile: the next floor waits for nobody.
        internal ActorDefinition[] InspectQuietParty()
        {
            if (PartyMoves) throw new InvalidOperationException("fine.motion.not_quiet");
            return InspectCommitted().Where(actor => actor.Adventurer).ToArray();
        }

        // Root capture reads the exact authored definitions, not the committed poses.
        internal ActorDefinition[] InspectDefinitions() => actors.Values.Select(actor => actor.Definition).ToArray();
        internal bool HasContacts => traps != null;
        internal FineTrapTrigger[] ContactTriggers => traps?.Triggers;
        internal void IgnoreTraps(IEnumerable<string> assignments) => traps.Ignore(assignments);
        internal IEnumerable<string> IgnoredTraps => traps?.Ignored ?? Array.Empty<string>();

        internal ActorDefinition[] InspectCommitted() =>
            actors.Values.Select(actor => new ActorDefinition(actor.Definition.Id, actor.Anchor, actor.Mask,
                actor.Definition.DryFeetPerSecond, actor.Health, actor.Definition.TrapExpertise,
                actor.Definition.RolePriority, actor.Definition.Visit, actor.Definition.Adventurer,
                actor.Definition.Station, actor.Orientation, actor.Definition.Turns)).ToArray();

        internal IReadOnlyList<(ActorDefinition Body, ObservedTransit? Transit, bool Held)> InspectPresentation(FineOuterTime origin) =>
            Array.AsReadOnly(InspectCommitted().Select(body =>
            {
                var move = actors[body.Id].Pending;
                ObservedTransit? transit = move == null ? null : new ObservedTransit(move.Destination,
                    origin.AddMicroseconds(move.Started), origin.AddMicroseconds(move.Due), move.Turn?.To ?? body.Orientation);
                return (body, transit, Held(body.Id));
            }).ToArray());

        internal IReadOnlyList<FineCell> InspectCorpseCells() => Array.AsReadOnly(corpses.OrderBy(cell => cell).ToArray());

        internal string[] Start(IEnumerable<Request> requests)
        {
            var batch = requests.ToArray();
            if (batch.Any(request => request.Id == null || !actors.ContainsKey(request.Id)) ||
                batch.Select(request => request.Id).Distinct(StringComparer.Ordinal).Count() != batch.Length)
                throw new ArgumentException("fine.motion.invalid_request_batch");

            proposals.Clear();
            var offered = new HashSet<string>(batch.Select(request => request.Id), StringComparer.Ordinal);
            var occupied = new Dictionary<FineCell, string>();
            foreach (var pair in actors)
            {
                if (!offered.Contains(pair.Key)) pair.Value.WaitingSince = null;
                foreach (var cell in pair.Value.Pending?.Reserved ?? new HashSet<FineCell>(pair.Value.Mask.At(pair.Value.Anchor)))
                    occupied.Add(cell, pair.Key);
            }

            var accepted = new List<string>();
            foreach (var request in batch.OrderBy(WaitingSince).ThenBy(item => actors[item.Id].Definition.RolePriority)
                         .ThenBy(item => item.Id, StringComparer.Ordinal))
            {
                var actor = actors[request.Id];
                bool sameWait = actor.WaitingSince.HasValue && actor.WaitingRequest.SameAs(request);
                if (sameWait && actor.WaitingRevision == revision)
                {
                    proposals.Add(request.Id, FineProposalDisposition.Occupied);
                    continue;
                }
                if (!sameWait) actor.WaitingSince = null;
                if (actor.Pending != null || Held(request.Id))
                {
                    Reject(request.Id, actor.Pending == null ? FineProposalDisposition.PendingInteraction : FineProposalDisposition.InFlight);
                    continue;
                }
                if ((request.Turn != null && !actor.Definition.Turns.Contains(request.Turn)) ||
                    !TrySweep(floor, actor.Definition, actor.Anchor, actor.Mask, actor.Orientation, request, out var swept))
                {
                    Reject(request.Id, FineProposalDisposition.InvalidGeometry);
                    continue;
                }
                bool conflict = false;
                foreach (var cell in swept)
                {
                    ReservationChecks++;
                    if (occupied.TryGetValue(cell, out var owner) && owner != request.Id) conflict = true;
                }
                if (conflict)
                {
                    actor.WaitingSince = actor.WaitingSince ?? Now;
                    actor.WaitingRevision = revision;
                    actor.WaitingRequest = request;
                    Reject(request.Id, FineProposalDisposition.Occupied);
                    continue;
                }

                long denominator = actor.Definition.DryFeetPerSecond * 100L;
                long numerator = checked(TravelNumerator(request, swept, corpses) - actor.RoundingDebt);
                long duration = (numerator + denominator - 1) / denominator;
                actor.Pending = new Transit
                {
                    Destination = actor.Anchor.Offset(request.Dx, request.Dy),
                    Started = Now,
                    Due = checked(Now + duration),
                    RoundingDebt = duration * denominator - numerator,
                    Reserved = swept,
                    Turn = request.Turn
                };
                actor.WaitingSince = null;
                foreach (var cell in swept) occupied[cell] = request.Id;
                proposals.Add(request.Id, FineProposalDisposition.Started);
                accepted.Add(request.Id);
            }
            return accepted.ToArray();

            long WaitingSince(Request request)
            {
                var actor = actors[request.Id];
                return actor.WaitingSince.HasValue && actor.WaitingRequest.SameAs(request) ? actor.WaitingSince.Value : Now;
            }

            void Reject(string id, FineProposalDisposition reason)
            {
                proposals.Add(id, reason);
                RejectedRequests++;
            }
        }

        internal static bool AllowsScope(FineFloorGeometry floor, ActorDefinition actor, IEnumerable<FineCell> cells) =>
            actor.Adventurer || floor.ContainsStationBody(actor.Station, cells);

        internal static bool TrySweep(FineFloorGeometry floor, ActorDefinition actor, FineCell anchor, FineMask mask,
            int orientation, Request request, out HashSet<FineCell> sweep)
        {
            if (TryGeometrySweep(floor, anchor, mask, orientation, request, out sweep) &&
                AllowsScope(floor, actor, sweep)) return true;
            sweep = null;
            return false;
        }

        private static bool TryGeometrySweep(FineFloorGeometry floor, FineCell anchor, FineMask mask,
            int orientation, Request request, out HashSet<FineCell> sweep)
        {
            sweep = null;
            if (request.Turn == null)
            {
                if (!floor.CanStep(mask, anchor, request.Dx, request.Dy)) return false;
                sweep = FineTranslation.ExposedCells(mask, anchor, request.Dx, request.Dy);
                return true;
            }
            var turn = request.Turn;
            if (turn.From != orientation || !mask.Offsets.SequenceEqual(turn.Before.Offsets) ||
                !floor.Fits(turn.Clearance, anchor)) return false;
            sweep = new HashSet<FineCell>(turn.Clearance.At(anchor));
            return true;
        }

        internal void ReachDecisionTime(long at)
        {
            if (at < Now || (NextDeadline.HasValue && NextDeadline.Value <= at))
                throw new InvalidOperationException("fine.motion.unprocessed_deadline");
            Now = at;
        }

        internal Arrival[] CompleteNext()
        {
            long? next = NextDeadline;
            if (!next.HasValue) return Array.Empty<Arrival>();
            var arrivals = NextTransitionAt == next ? CompleteTransitionsAt(next.Value) : Array.Empty<Arrival>();
            while (traps?.NextDue == next) ResolveTrapContact(NextTrapContact);
            return arrivals;
        }

        internal Arrival[] CompleteTransitionsAt(long due)
        {
            if (due < Now || NextTransitionAt != due || traps?.NextDue < due)
                throw new InvalidOperationException("fine.motion.invalid_transition_cut");
            Now = due;
            var arrivals = new List<Arrival>();
            var exposures = new List<(string Id, Actor Actor, Transit Transit)>();
            foreach (var pair in actors)
            {
                var actor = pair.Value;
                var transit = actor.Pending;
                if (transit?.Due != Now) continue;
                arrivals.Add(new Arrival(pair.Key, actor.Anchor, transit.Destination, transit.Turn, actor.Definition.Adventurer, actor.Mask));
                actor.Anchor = transit.Destination;
                actor.RoundingDebt = transit.RoundingDebt;
                if (transit.Turn != null)
                {
                    actor.Mask = transit.Turn.After;
                    actor.Orientation = transit.Turn.To;
                }
                actor.Pending = null;
                exposures.Add((pair.Key, actor, transit));
            }

            foreach (var entry in exposures)
            {
                var endpoint = new HashSet<FineCell>(entry.Actor.Mask.At(entry.Actor.Anchor));
                var turn = entry.Transit.Turn;
                RecordReached(entry.Id, entry.Actor, turn == null ? entry.Transit.Reserved :
                    new HashSet<FineCell>(turn.Exposure.At(entry.Actor.Anchor)), endpoint);
            }
            CompletedTransitions = checked(CompletedTransitions + arrivals.Count);
            revision = checked(revision + 1);
            return arrivals.ToArray();
        }

        internal FineTrapOutcome ResolveTrapContact(FineReachedTrap expected, RunSimulation.TrapAuthorization? canonical = null)
        {
            if (expected == null || expected.Due < Now || NextTransitionAt <= expected.Due ||
                !ReferenceEquals(NextTrapContact, expected))
                throw new InvalidOperationException("fine.trap.invalid_due_contact");
            var outcome = traps.ResolveNext(expected.Due, expected, Health,
                () => actors.Values.Where(actor => actor.Definition.Adventurer).Select(actor => actor.Definition.TrapExpertise)
                    .DefaultIfEmpty().Max(), ApplyDamage, canonical);
            Now = expected.Due;
            Settle(outcome);
            revision = checked(revision + 1);
            return outcome;
        }

        private void RecordReached(string id, Actor actor, ISet<FineCell> exposure, ISet<FineCell> endpoint)
        {
            if (actor.Definition.Adventurer)
                traps?.Reach(id, actor.Definition.Visit, actor.Anchor, exposure, endpoint, Now, actor.Health, Settle);
        }

        private void Settle(FineTrapOutcome outcome)
        {
            trapOutcomeCount = checked(trapOutcomeCount + 1);
            trapNotes = new TrapNote { Outcome = outcome, Earlier = trapNotes };
        }

        private sealed class TrapNote
        {
            internal FineTrapOutcome Outcome;
            internal TrapNote Earlier;
        }

        internal void Interrupt(string id)
        {
            if (actors[id].Pending == null) return;
            actors[id].Pending = null;
            revision = checked(revision + 1);
        }

        internal void HoldDefenders()
        {
            foreach (var actor in actors)
                if (!actor.Value.Definition.Adventurer) Interrupt(actor.Key);
        }

        internal void ApplyDamage(string id, int damage)
        {
            if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            var actor = actors[id];
            actor.Health = Math.Max(0, actor.Health - damage);
            if (actor.Health == 0) RemoveDefeated(id);
        }

        internal void RemoveDefeated(string id)
        {
            var actor = actors[id];
            corpses.UnionWith(actor.Mask.At(actor.Anchor));
            actors.Remove(id);
            revision = checked(revision + 1);
        }
    }
}
