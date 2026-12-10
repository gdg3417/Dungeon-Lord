using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Feasibility executor. All deadlines are relative to admission, in integral microseconds.
    // It does not mutate a production run or any save authority.
    internal sealed class FineMotion
    {
        internal readonly struct ActorDefinition
        {
            internal readonly string Id;
            internal readonly FineCell Anchor;
            internal readonly FineMask Mask;
            internal readonly int DryFeetPerSecond;
            internal ActorDefinition(string id, FineCell anchor, FineMask mask, int dryFeetPerSecond)
            {
                Id = id;
                Anchor = anchor;
                Mask = mask;
                DryFeetPerSecond = dryFeetPerSecond;
            }
        }

        internal readonly struct Request
        {
            internal readonly string Id;
            internal readonly int Dx;
            internal readonly int Dy;
            internal Request(string id, int dx, int dy) { Id = id; Dx = dx; Dy = dy; }
        }

        internal readonly struct Arrival
        {
            internal readonly string Id;
            internal readonly FineCell Before;
            internal readonly FineCell After;
            internal Arrival(string id, FineCell before, FineCell after)
            {
                Id = id;
                Before = before;
                After = after;
            }
        }

        private sealed class Actor
        {
            internal FineCell Anchor;
            internal FineMask Mask;
            internal int Speed;
            internal long RoundingDebt;
            internal Transit Pending;
        }

        private sealed class Transit
        {
            internal FineCell Destination;
            internal long Due;
            internal long RoundingDebt;
            internal HashSet<FineCell> Reserved;
        }

        private readonly FineFloorGeometry floor;
        private readonly SortedDictionary<string, Actor> actors = new SortedDictionary<string, Actor>(StringComparer.Ordinal);
        private readonly HashSet<FineCell> corpses = new HashSet<FineCell>();
        private readonly int cardinalDistance;
        private readonly int diagonalDistance;
        private readonly int corpsePercent;

        internal long Now { get; private set; }
        internal long ReservationChecks { get; private set; }
        internal long RejectedRequests { get; private set; }
        internal long CompletedTransitions { get; private set; }

        internal FineMotion(FineFloorGeometry floor, IEnumerable<ActorDefinition> initial,
            int cardinalDistance, int diagonalDistance, int corpsePercent)
        {
            if (cardinalDistance <= 0 || diagonalDistance <= cardinalDistance || corpsePercent <= 100)
                throw new ArgumentException("fine.motion.invalid_timing");
            this.floor = floor;
            this.cardinalDistance = cardinalDistance;
            this.diagonalDistance = diagonalDistance;
            this.corpsePercent = corpsePercent;
            var occupied = new HashSet<FineCell>();
            foreach (var definition in initial)
            {
                if (string.IsNullOrWhiteSpace(definition.Id) || definition.DryFeetPerSecond <= 0 ||
                    definition.DryFeetPerSecond > cardinalDistance ||
                    !floor.Fits(definition.Mask, definition.Anchor) ||
                    definition.Mask.At(definition.Anchor).Any(cell => !occupied.Add(cell)))
                    throw new ArgumentException("fine.motion.invalid_admission");
                actors.Add(definition.Id, new Actor
                {
                    Anchor = definition.Anchor,
                    Mask = definition.Mask,
                    Speed = definition.DryFeetPerSecond
                });
            }
        }

        internal FineCell Position(string id) => actors[id].Anchor;
        internal bool HasCorpse(FineCell cell) => corpses.Contains(cell);
        internal long? NextDeadline => actors.Values.Where(actor => actor.Pending != null)
            .Select(actor => (long?)actor.Pending.Due).Min();

        internal string[] Start(IEnumerable<Request> requests)
        {
            var batch = requests.OrderBy(request => request.Id, StringComparer.Ordinal).ToArray();
            if (batch.Any(request => request.Id == null || !actors.ContainsKey(request.Id)) ||
                batch.Select(request => request.Id).Distinct(StringComparer.Ordinal).Count() != batch.Length)
                throw new ArgumentException("fine.motion.invalid_request_batch");

            var occupied = new Dictionary<FineCell, string>();
            foreach (var pair in actors)
            foreach (var cell in pair.Value.Pending?.Reserved ?? new HashSet<FineCell>(pair.Value.Mask.At(pair.Value.Anchor)))
                occupied.Add(cell, pair.Key);

            var accepted = new List<string>();
            foreach (var request in batch)
            {
                var actor = actors[request.Id];
                if (actor.Pending != null || !floor.CanStep(actor.Mask, actor.Anchor, request.Dx, request.Dy))
                {
                    RejectedRequests++;
                    continue;
                }

                var destination = actor.Anchor.Offset(request.Dx, request.Dy);
                bool diagonal = request.Dx != 0 && request.Dy != 0;
                var swept = new HashSet<FineCell>(actor.Mask.At(actor.Anchor));
                swept.UnionWith(actor.Mask.At(destination));
                if (diagonal)
                {
                    swept.UnionWith(actor.Mask.At(actor.Anchor.Offset(request.Dx, 0)));
                    swept.UnionWith(actor.Mask.At(actor.Anchor.Offset(0, request.Dy)));
                }

                bool conflict = false;
                foreach (var cell in swept)
                {
                    ReservationChecks++;
                    if (occupied.TryGetValue(cell, out var owner) && owner != request.Id) conflict = true;
                }
                if (conflict)
                {
                    RejectedRequests++;
                    continue;
                }

                long denominator = actor.Speed * 100L;
                long numerator = checked((long)(diagonal ? diagonalDistance : cardinalDistance) *
                    (swept.Overlaps(corpses) ? corpsePercent : 100) - actor.RoundingDebt);
                long duration = (numerator + denominator - 1) / denominator;
                long due = checked(Now + duration);
                actor.Pending = new Transit
                {
                    Destination = destination,
                    Due = due,
                    RoundingDebt = duration * denominator - numerator,
                    Reserved = swept
                };
                foreach (var cell in swept) occupied[cell] = request.Id;
                accepted.Add(request.Id);
            }
            return accepted.ToArray();
        }

        // Completion atomically commits every due pose. This cut can authorize landing
        // contacts, never a speculative future position. Intermediate contact remains
        // outside this feasibility executor and is not simulated by a late landing effect.
        internal Arrival[] CompleteNext()
        {
            if (!NextDeadline.HasValue) return Array.Empty<Arrival>();
            Now = NextDeadline.Value;
            var arrivals = new List<Arrival>();
            foreach (var pair in actors)
            {
                var actor = pair.Value;
                if (actor.Pending?.Due != Now) continue;
                arrivals.Add(new Arrival(pair.Key, actor.Anchor, actor.Pending.Destination));
                actor.Anchor = actor.Pending.Destination;
                actor.RoundingDebt = actor.Pending.RoundingDebt;
                actor.Pending = null;
            }
            CompletedTransitions += arrivals.Count;
            return arrivals.ToArray();
        }

        internal void Interrupt(string id) => actors[id].Pending = null;

        internal void RemoveDefeated(string id)
        {
            var actor = actors[id];
            corpses.UnionWith(actor.Mask.At(actor.Anchor));
            actors.Remove(id);
        }
    }
}
