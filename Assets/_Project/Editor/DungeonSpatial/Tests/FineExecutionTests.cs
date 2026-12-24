#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    public sealed class FineExecutionTests
    {
        private const int TrapInterval = 1000000;

        private static readonly Lazy<FineRetreatPolicy> AuthoredRetreat = new Lazy<FineRetreatPolicy>(() =>
            FineGeometryAuthoring.ReadVerifiedRetreatPolicy(File.ReadAllBytes(FineGeometryAuthoring.InputPath),
                File.ReadAllBytes(FineGeometryAuthoring.OutputPath)));

        private static FineRetreatPolicy RetreatPolicy => AuthoredRetreat.Value;

        [Test]
        public void RetreatUsesAuthenticatedUnwalkedShortcutAndIgnoresUnknownShortcut()
        {
            var entrance = new TileCoordinate(0, 0);
            var first = new TileCoordinate(1, 0);
            var second = new TileCoordinate(1, 1);
            var last = new TileCoordinate(0, 1);
            var route = new[] { (entrance, first), (first, second), (second, last) };
            var known = Run(true, true, 1);
            Assert.That(Run(true, true, 127), Is.EqualTo(known));
            Assert.That(known.Last().Time, Is.EqualTo(600000));
            var unknown = Run(true, false, 67);
            Assert.That(Run(false, false, 67), Is.EqualTo(unknown));
            Assert.That(unknown.Last().Time, Is.GreaterThan(known.Last().Time));
            TestContext.WriteLine("shortcut observed logical us={0}, same hidden trace with or without opening={1}",
                known.Last().Time, unknown.Last().Time);

            List<(FineCell Pose, long Time)> Run(bool shortcut, bool observe, int work)
            {
                var floor = new FineFloorGeometry(new[] { Tile(0, 0, "entrance"), Tile(1, 0, "first"),
                        Tile(1, 1, "second"), Tile(0, 1, "last") },
                    shortcut ? route.Append((entrance, last)) : route, Array.Empty<FineCell>(), "entrance");
                var live = Motion(floor, null, Actor("a", 2, 3));
                var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
                Assert.That(retreat.Policy.Id, Is.EqualTo("retreat.protected"));
                Assert.That(retreat.Policy.Version, Is.EqualTo(1));
                Assert.That(() => retreat.ObserveKnownConnection(new FineCell(9, 6), new FineCell(10, 6)),
                    Throws.ArgumentException);
                Move(1, 0, 6);
                Move(0, 1, 3);
                Move(-1, 0, 6);
                if (observe) retreat.ObserveKnownConnection(new FineCell(2, 5), new FineCell(2, 4));
                long start = live.Now;
                var trace = new List<(FineCell Pose, long Time)>();
                retreat.Begin();
                Assert.That(() => retreat.ObserveKnownConnection(new FineCell(2, 5), new FineCell(2, 4)),
                    Throws.InvalidOperationException);
                for (int i = 0; i < 5000; i++)
                {
                    var result = retreat.Continue(work);
                    if (result == FineReturnProgress.Computing) continue;
                    if (result == FineReturnProgress.ArrivedAtEntrance)
                    {
                        if (observe) Assert.That(live.Position("a"), Is.EqualTo(new FineCell(2, 3)));
                        return trace;
                    }
                    Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                    trace.Add((retreat.Advance().Single().After, live.Now - start));
                }
                throw new InvalidOperationException("retreat did not finish");

                void Move(int dx, int dy, int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                        retreat.Advance();
                    }
                }
            }
        }

        [Test]
        public void RetreatActorContinuesWhileAnOlderDiagonalAndTurnRemainReserved()
        {
            var tiles = from x in Enumerable.Range(0, 3)
                        from y in Enumerable.Range(0, 3)
                        select Tile(x, y, x == 0 ? "entrance" : "route");
            var faces = Enumerable.Range(0, 3).Select(y => (new TileCoordinate(0, y), new TileCoordinate(1, y)));
            var floor = new FineFloorGeometry(tiles, faces, Array.Empty<FineCell>(), "entrance");
            var wide = Mask(2);
            var narrow = new FineMask(new[] { new FineCell(0, 0), new FineCell(0, 1), new FineCell(0, 2) });
            var sweep = new FineMask(wide.Offsets.Union(narrow.Offsets));
            var turn = new FineMotion.FineTurn(0, 1, wide, narrow, sweep, sweep);
            var contacts = new FineTrapContacts(new[] { Trap("spike", 0, 2, 0, new FineCell(12, 12)) },
                TrapInterval, .5, _ => true);
            var live = Motion(floor, contacts, Actor("fast", 8, 1), Actor("held", 12, 12),
                new FineMotion.ActorDefinition("diagonal", new FineCell(8, 5), wide, 2),
                new FineMotion.ActorDefinition("turn", new FineCell(8, 10), wide, 1,
                    turns: new[] { turn, turn.Reverse }));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            foreach (int y in new[] { 1, 6, 11 })
                retreat.ObserveKnownConnection(new FineCell(4, y), new FineCell(5, y));
            Assert.That(retreat.StartOrdinary(new FineMotion.Request("diagonal", -1, 1),
                new FineMotion.Request("turn", turn)), Is.EqualTo(FineReturnProgress.Started));
            retreat.Begin();

            for (int step = 1; step <= 3; step++)
            {
                FineReturnProgress result = FineReturnProgress.Computing;
                for (int slice = 0; slice < 2000 && result == FineReturnProgress.Computing; slice++)
                    result = retreat.Continue(37);
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                Assert.That(retreat.Advance().Single().Id, Is.EqualTo("fast"));
                Assert.That(live.Position("fast"), Is.EqualTo(new FineCell(8 - step, 1)));
                Assert.That(live.Now, Is.EqualTo(step * 200000L));
                Assert.That(live.InFlight("diagonal"), Is.True);
                Assert.That(live.Position("diagonal"), Is.EqualTo(new FineCell(8, 5)));
                Assert.That(live.InFlight("turn"), Is.True);
                Assert.That(live.Orientation("turn"), Is.Zero);
                Assert.That(live.Held("held"), Is.True);
            }
            Assert.That(live.NextDeadline, Is.EqualTo(707107));
        }

        [Test]
        public void HeldRecipientDoesNotDelayAnotherSurvivorAndWipeCheckWaitsForContact()
        {
            var floor = new FineFloorGeometry(new[] { Tile(0, 0, "entrance"), Tile(1, 0, "route"), Tile(2, 0, "route") },
                new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) }, Array.Empty<FineCell>(), "entrance");
            var traps = new FineTrapContacts(new[] { Trap("spike", 0, 2, 0, new FineCell(10, 0)) },
                TrapInterval, .5, _ => true);
            var live = Motion(floor, traps, Actor("held", 10, 0), Actor("moving", 6, 3));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            retreat.ObserveKnownConnection(new FineCell(4, 3), new FineCell(5, 3));
            retreat.Begin();
            for (int slice = 0; slice < 4000; slice++)
            {
                var result = retreat.Continue(51);
                if (result == FineReturnProgress.Computing) continue;
                if (result == FineReturnProgress.EventsPending)
                {
                    Assert.That(live.Now, Is.EqualTo(600000));
                    Assert.That(live.Held("held"), Is.True);
                    Assert.That(live.Health("held"), Is.EqualTo(1));
                    Assert.That(Mask(2).At(live.Position("moving")).All(cell => floor.Region(cell) == "entrance"), Is.True);
                    Assert.That(retreat.Advance(), Is.Empty);
                    Assert.That(live.Now, Is.EqualTo(1000000));
                    Assert.That(live.HasCorpse(new FineCell(10, 0)), Is.True);
                    Assert.That(live.TrapOutcomes.Single().Contact.Actor, Is.EqualTo("held"));
                    Assert.That(retreat.Continue(51), Is.EqualTo(FineReturnProgress.ArrivedAtEntrance));
                    return;
                }
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                Assert.That(retreat.Advance().Single().Id, Is.EqualTo("moving"));
            }
            Assert.Fail("the independent survivor did not reach the entrance");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BlockageAndUnresolvedCoordinationRetainTheCut(bool open)
        {
            var expected = open ? FineReturnProgress.CoordinationPending : FineReturnProgress.Blocked;
            var tiles = new[] { Tile(0, 0, "entrance"), Tile(1, 0, "room") };
            var openFaces = open ? new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) } :
                Array.Empty<(TileCoordinate, TileCoordinate)>();
            var blocked = from x in Enumerable.Range(0, 10)
                          from y in new[] { 0, 3, 4 }
                          select new FineCell(x, y);
            var floor = new FineFloorGeometry(tiles, openFaces, blocked, "entrance", stationRooms: new[] { "room" });
            var live = Motion(floor, null, Actor("safe", 0, 1), Actor("a", 8, 1), Actor("d", 5, 1, defender: true));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            if (open) retreat.ObserveKnownConnection(new FineCell(4, 1), new FineCell(5, 1));
            retreat.Begin();
            FineReturnProgress result = FineReturnProgress.Computing;
            for (int slice = 0; slice < 1000; slice++)
            {
                result = retreat.Continue(32);
                if (result == FineReturnProgress.Started)
                {
                    Assert.That(open, Is.True);
                    Assert.That(retreat.Advance().Single().Id, Is.EqualTo("a"));
                    continue;
                }
                if (result != FineReturnProgress.Computing) break;
            }
            Assert.That(result, Is.EqualTo(expected));
            Assert.That(retreat.Continue(41), Is.EqualTo(expected));
            Assert.That(live.Position("a"), Is.EqualTo(new FineCell(open ? 7 : 8, 1)));
            Assert.That(live.Position("d"), Is.EqualTo(new FineCell(5, 1)));
            Assert.That(live.Now, Is.EqualTo(open ? 200000L : 0L));
            Assert.That(live.NextDeadline, Is.Null);
        }

        [Test]
        public void EstimatedTravelUsesOnlyObservedCorpseTerrain()
        {
            Assert.That(Return(true), Is.LessThan(Return(false)));

            long Return(bool observe)
            {
                var floor = new FineFloorGeometry(new[] { Tile(0, 0, "entrance"), Tile(1, 0, "route"), Tile(2, 0, "route") },
                    new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) }, Array.Empty<FineCell>(), "entrance");
                var single = Mask(1);
                var bodies = Enumerable.Range(5, 6).Select(x =>
                    new FineMotion.ActorDefinition("fallen" + x, new FineCell(x, 2), single, 5)).ToArray();
                var live = Motion(floor, null, bodies.Append(new FineMotion.ActorDefinition("survivor",
                    new FineCell(14, 2), single, 5)).ToArray());
                var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
                retreat.ObserveKnownConnection(new FineCell(4, 2), new FineCell(5, 2));
                Assert.That(() => retreat.ObserveKnownCorpse(new FineCell(6, 2)), Throws.ArgumentException);
                foreach (var body in bodies)
                {
                    live.RemoveDefeated(body.Id);
                    if (observe) retreat.ObserveKnownCorpse(body.Anchor);
                }
                retreat.Begin();
                for (int i = 0; i < 2000; i++)
                {
                    var result = retreat.Continue(39);
                    if (result == FineReturnProgress.Computing) continue;
                    if (result == FineReturnProgress.ArrivedAtEntrance)
                    {
                        TestContext.WriteLine("corpse terrain observed={0}, logical us={1}", observe, live.Now);
                        return live.Now;
                    }
                    Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                    retreat.Advance();
                }
                throw new InvalidOperationException("corpse terrain retreat did not finish");
            }
        }

        [TestCase(16)]
        [TestCase(64)]
        [TestCase(128)]
        public void RetreatWorkScalesWithSingleBodyGeometry(int segments)
        {
            var tiles = Enumerable.Range(0, segments + 1).Select(x => Tile(x, 0, x == 0 ? "entrance" : "route"));
            var floor = new FineFloorGeometry(tiles, new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) },
                Array.Empty<FineCell>(), "entrance");
            var live = Motion(floor, null, Actor("a", 1, 1));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            int distance = segments * FineProjection.Scale;
            for (int i = 0; i < distance; i++)
            {
                Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", 1, 0)), Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
            retreat.Begin();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long before = GC.GetTotalMemory(false);
            long logical = live.Now;
            for (int slice = 0; slice < distance * 12; slice++)
            {
                var result = retreat.Continue(47);
                if (result == FineReturnProgress.Computing) continue;
                if (result == FineReturnProgress.ArrivedAtEntrance)
                {
                    Assert.That(retreat.NavigationExpansions, Is.LessThanOrEqualTo((segments + 1) * 25));
                    Assert.That(retreat.CooperationExpansions, Is.Zero);
                    TestContext.WriteLine("segments={0} expansions={1} states={2} frontier={3} planned={4} " +
                        "reservations={5} wall-ms={6} logical-us={7} managed-heap-delta={8}",
                        segments, retreat.NavigationExpansions, retreat.PeakSearchStates, retreat.PeakSearchFrontier,
                        retreat.PeakPlannedSteps, live.ReservationChecks, clock.ElapsedMilliseconds, live.Now - logical,
                        GC.GetTotalMemory(false) - before);
                    return;
                }
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
            Assert.Fail("scaled retreat did not finish");
        }

        [Test]
        public void SixtyFifthLegalMoveAndRejectedBatchesPreservePhysicalMotion()
        {
            var floor = new FineFloorGeometry(from x in Enumerable.Range(0, 4)
                from y in Enumerable.Range(0, 4) select Tile(x, y, "room"),
                Array.Empty<(TileCoordinate, TileCoordinate)>(), Array.Empty<FineCell>(), stationRooms: new[] { "room" });
            var live = Motion(floor, null, Actor("a", 0, 0), Actor("d", 10, 16, defender: true));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            var steps = new List<(int X, int Y)>();
            for (int row = 0; row < 6; row++)
            {
                if (row != 0) steps.Add((0, 1));
                for (int column = 0; column < 18; column++) steps.Add((row % 2 == 0 ? 1 : -1, 0));
            }
            for (int i = 0; i < steps.Count; i++)
            {
                if (i == 64)
                {
                    Assert.That(live.Position("a"), Is.EqualTo(new FineCell(11, 3)));
                    Assert.That(live.Now, Is.EqualTo(12800000));
                    Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", 2, 0)), Is.EqualTo(FineReturnProgress.Blocked));
                    Assert.That(retreat.StartOrdinary(new FineMotion.Request("d", -1, 0)), Is.EqualTo(FineReturnProgress.Started));
                    retreat.Advance();
                }
                Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", steps[i].X, steps[i].Y)),
                    Is.EqualTo(FineReturnProgress.Started));
                Assert.That(retreat.Advance().Length, Is.EqualTo(1));
                if (i == 64) Assert.That(live.Position("a"), Is.EqualTo(new FineCell(10, 3)));
            }
            Assert.That(live.CompletedTransitions, Is.EqualTo(114));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DueLethalEntryIsResolvedBeforeWipeOrSurvivingEntranceArrival(bool includeSurvivor)
        {
            var floor = new FineFloorGeometry(new[] { Tile(0, 0, "entrance"), Tile(1, 0, "entrance") },
                Array.Empty<(TileCoordinate, TileCoordinate)>(), Array.Empty<FineCell>(), "entrance");
            var contacts = new FineTrapContacts(new[] { Trap("spike", 0, 2, 0, new FineCell(2, 0)) },
                TrapInterval, .5, _ => true);
            var actors = includeSurvivor ? new[] { Actor("a", 0, 0), Actor("b", 6, 0) } : new[] { Actor("a", 0, 0) };
            var motion = Motion(floor, contacts, actors);
            var withdrawal = new FineWithdrawal(floor, motion, RetreatPolicy);
            Assert.That(withdrawal.StartOrdinary(new FineMotion.Request("a", 1, 0)), Is.EqualTo(FineReturnProgress.Started));
            withdrawal.Begin();
            Assert.That(withdrawal.Continue(1), Is.EqualTo(FineReturnProgress.EventsPending));
            withdrawal.Advance();
            Assert.That(motion.Held("a"), Is.True);
            Assert.That(withdrawal.Continue(1), Is.EqualTo(FineReturnProgress.EventsPending));
            withdrawal.Advance();
            Assert.That(withdrawal.Continue(1), Is.EqualTo(includeSurvivor ?
                FineReturnProgress.ArrivedAtEntrance : FineReturnProgress.Wiped));
            Assert.That(motion.TrapOutcomes.Single().Contact.CommittedPose, Is.EqualTo(new FineCell(1, 0)));
            Assert.That(motion.Now, Is.EqualTo(1200000));
        }

        [Test]
        public void RepeatedPoseKeepsGenuineReachedTrapReceiptsAndElapsedTime()
        {
            var contacts = new FineTrapContacts(new[] { Trap("sigil", 0, 0, -1, new FineCell(2, 0)) },
                TrapInterval, .5, _ => true);
            var floor = Room();
            var motion = Motion(floor, contacts, Actor("a", 0, 0));
            var withdrawal = new FineWithdrawal(floor, motion, RetreatPolicy);
            Assert.That(withdrawal.StartOrdinary(new FineMotion.Request("a", 1, 0)), Is.EqualTo(FineReturnProgress.Started));
            withdrawal.Advance();
            Assert.That(motion.Held("a"), Is.True);
            withdrawal.Advance();
            Assert.That(withdrawal.StartOrdinary(new FineMotion.Request("a", -1, 0)), Is.EqualTo(FineReturnProgress.Started));
            withdrawal.Advance();
            Assert.That(motion.TrapOutcomes.Select(outcome => outcome.Reason), Is.EqualTo(new[] {
                FineTrapResolution.Activated, FineTrapResolution.AlreadyActivated }));
            Assert.That(motion.TrapOutcomes.Select(outcome => outcome.At), Is.EqualTo(new long[] { 1200000, 1400000 }));
            Assert.That(motion.TrapOutcomes.Sum(outcome => outcome.HeatPressure), Is.EqualTo(-1));
        }

        [Test]
        public void SweptOnlyContactHoldsTheActualRecipientAndUsesCommittedCorpsePose()
        {
            var floor = Room();
            var contacts = new FineTrapContacts(new[] { Trap("spike", 0, 4, 0, new FineCell(2, 0)) },
                TrapInterval, .5, contact => contact.Trigger.PlacementBinding == "spike.bound");
            var live = Motion(floor, contacts, Actor("entrant", 0, 0, health: 2),
                Actor("expert", 5, 0, expertise: 1));
            live.Start(new[] { new FineMotion.Request("entrant", 1, 1) });
            live.CompleteNext();
            Assert.That(live.Now, Is.EqualTo(282843));
            Assert.That(live.Position("entrant"), Is.EqualTo(new FineCell(1, 1)));
            Assert.That(live.Held("entrant"), Is.True);
            Assert.That(live.Start(new[] { new FineMotion.Request("entrant", 0, 1),
                new FineMotion.Request("expert", 1, 0) }), Is.EqualTo(new[] { "expert" }));
            live.CompleteNext();
            Assert.That(live.Now, Is.EqualTo(482843));
            Assert.That(live.Health("entrant"), Is.EqualTo(2));
            live.CompleteNext();

            var outcome = live.TrapOutcomes.Single();
            Assert.That(outcome.Reason, Is.EqualTo(FineTrapResolution.Activated));
            Assert.That(outcome.Contact.Actor, Is.EqualTo("entrant"));
            Assert.That(outcome.Contact.Visit, Is.EqualTo("visit.1"));
            Assert.That(outcome.Contact.EndpointOverlap, Is.False);
            Assert.That(outcome.Contact.Exposure, Is.EqualTo(new[] { new FineCell(2, 0) }));
            Assert.That(outcome.Damage, Is.EqualTo(2));
            Assert.That(outcome.At, Is.EqualTo(1282843));
            Assert.That(live.Health("entrant"), Is.Zero);
            Assert.That(live.HasCorpse(new FineCell(1, 1)), Is.True);
            Assert.That(live.HasCorpse(new FineCell(0, 0)), Is.False);
        }

        [Test]
        public void SharedReachedStepUsesOneDueCutAndSuppressesDeadRecipientBeforeSpending()
        {
            var contacts = new FineTrapContacts(new[] {
                Trap("spike", 0, 2, 0, new FineCell(2, 1), new FineCell(2, 2)),
                Trap("sigil", 1, 0, -1, new FineCell(2, 3)) }, TrapInterval, .5, _ => true);
            var live = Motion(Room(), contacts, Actor("a", 0, 0), Actor("b", 0, 2, health: 3));
            live.Start(new[] { new FineMotion.Request("b", 1, 0), new FineMotion.Request("a", 1, 0) });
            Assert.That(live.CompleteNext().Length, Is.EqualTo(2));
            live.RemoveDefeated("a");
            Assert.That(live.NextDeadline, Is.EqualTo(1200000));
            live.CompleteNext();
            Assert.That(live.TrapOutcomes.Select(outcome => outcome.Reason), Is.EqualTo(new[] {
                FineTrapResolution.RecipientDefeated, FineTrapResolution.Activated, FineTrapResolution.Activated }));
            Assert.That(live.TrapOutcomes.Select(outcome => outcome.Damage), Is.EqualTo(new[]{ 0, 2, 0 }));
            Assert.That(live.TrapOutcomes.Last().HeatPressure, Is.EqualTo(-1));
            Assert.That(live.Health("b"), Is.EqualTo(1));
            Assert.That(live.Held("b"), Is.False);
        }

        [Test]
        public void DueContactsCanBeConsumedIndividuallyInPredecessorOrder()
        {
            var contacts = new FineTrapContacts(new[] {
                Trap("spike", 0, 4, 0, new FineCell(2, 1), new FineCell(2, 2)),
                Trap("sigil", 1, 0, -1, new FineCell(2, 0), new FineCell(2, 3)) }, TrapInterval, .5, _ => true);
            var live = Motion(Room(), contacts, Actor("a", 0, 0, health: 1), Actor("b", 0, 2, health: 3));
            live.Start(new[] { new FineMotion.Request("b", 1, 0), new FineMotion.Request("a", 1, 0) });
            Assert.That(live.CompleteTransitionsAt(live.NextTransitionAt.Value).Length, Is.EqualTo(2));
            Assert.That(live.Held("a") && live.Held("b"), Is.True);
            var first = live.NextTrapContact;
            var lethal = live.ResolveTrapContact(first);
            Assert.That(lethal.At, Is.EqualTo(1200000));
            Assert.That(lethal.Damage, Is.EqualTo(4));
            Assert.That(lethal.AppliedDamage, Is.EqualTo(1));
            Assert.That(live.HasCorpse(new FineCell(1, 0)), Is.True);
            Assert.That(live.Held("b"), Is.True);
            Assert.Throws<InvalidOperationException>(() => live.ResolveTrapContact(first));
            Assert.That(live.TrapOutcomes.Count, Is.EqualTo(1));
            Assert.That(live.ResolveTrapContact(live.NextTrapContact).Reason, Is.EqualTo(FineTrapResolution.AlreadyActivated));
            Assert.That(live.ResolveTrapContact(live.NextTrapContact).Reason, Is.EqualTo(FineTrapResolution.RecipientDefeated));
            var zero = live.ResolveTrapContact(live.NextTrapContact);
            Assert.That(zero.Reason, Is.EqualTo(FineTrapResolution.Activated));
            Assert.That(zero.AppliedDamage, Is.Zero);
            Assert.That(zero.HeatPressure, Is.EqualTo(-1));
            Assert.That(live.Held("b"), Is.False);
            Assert.That(live.NextDeadline, Is.Null);
        }

        [Test]
        public void ChecksInitialOverlapOnlyForAdventurersAndDoesNotContactOnInterruptedMove()
        {
            var contacts = new FineTrapContacts(new[] { Trap("initial", 0, 0, -1, new FineCell(0, 0)),
                Trap("unreached", 1, 2, 0, new FineCell(2, 0)),
                Trap("defender", 2, 2, 0, new FineCell(5, 0)) }, TrapInterval, .5, _ => true);
            var live = Motion(Room(), contacts, Actor("a", 0, 0), Actor("d", 5, 0, defender: true));
            Assert.That(live.Held("a"), Is.True);
            Assert.That(live.Held("d"), Is.False);
            live.CompleteNext();
            Assert.That(live.TrapOutcomes.Single().Contact.ReachedAt, Is.Zero);
            live.Start(new[] { new FineMotion.Request("a", 1, 0) });
            live.Interrupt("a");
            Assert.That(live.NextDeadline, Is.Null);
            Assert.That(live.Position("a"), Is.EqualTo(new FineCell(0, 0)));
            Assert.That(live.TrapOutcomes.Count, Is.EqualTo(1));
        }

        [Test]
        public void CorpseUnionChargesActualAffectedPrimitiveOnly()
        {
            var one = new FineMask(new[] { new FineCell(0, 0) });
            var live = Motion(Room(), null, Actor("a", 0, 0),
                new FineMotion.ActorDefinition("c1", new FineCell(2, 0), one, 5),
                new FineMotion.ActorDefinition("c2", new FineCell(0, 2), one, 5),
                new FineMotion.ActorDefinition("grazing", new FineCell(3, 1), one, 5));
            live.RemoveDefeated("c1");
            live.RemoveDefeated("c2");
            live.RemoveDefeated("grazing");
            live.Start(new[] { new FineMotion.Request("a", 1, 1) });
            live.CompleteNext();
            Assert.That(live.Now, Is.EqualTo(353554));
            live.Start(new[] { new FineMotion.Request("a", 0, 1) });
            live.CompleteNext();
            Assert.That(live.Now, Is.EqualTo(553554)); // x=3 edge touch is not exposure.
            Assert.That(live.NextDeadline, Is.Null);
        }

        [Test]
        public void OldEligibleWaitBeatsRepeatedNewOfferRegardlessOfEnumeration()
        {
            var a = new FineMotion.Request("a", 1, 0);
            var b = new FineMotion.Request("b", -1, 0);
            foreach (var first in new[] { new[] { a, b }, new[] { b, a } })
            {
                var live = Motion(Room(), null, Actor("a", 0, 0), Actor("b", 3, 0));
                Assert.That(live.Start(first), Is.EqualTo(new[] { "a" }));
                long rejected = live.RejectedRequests;
                Assert.That(live.Start(new[] { b }), Is.Empty);
                Assert.That(live.RejectedRequests, Is.EqualTo(rejected));
                live.CompleteNext();
                Assert.That(live.Start(new[] { b, new FineMotion.Request("a", -1, 0) }), Is.EqualTo(new[] { "a" }));
                live.CompleteNext();
                Assert.That(live.Start(new[] { a, b }), Is.EqualTo(new[] { "b" }));
            }
        }

        [TestCase(2, true)]
        [TestCase(3, false)]
        public void ObservedStationaryBodyAllowsOvertakingOnlyWithWholeBodySpace(int bodyWidth, bool canPass)
        {
            var expected = canPass ? FineAccess.Reachable : FineAccess.Unreachable;
            var floor = new FineFloorGeometry(Enumerable.Range(0, 3).Select(x => Tile(x, 0, "passage")),
                Array.Empty<(TileCoordinate, TileCoordinate)>(), Array.Empty<FineCell>());
            var mover = new FineMotion.ActorDefinition("a", new FineCell(1, 0), Mask(bodyWidth), 5);
            var blocker = new FineMotion.ActorDefinition("b", new FineCell(6, 0), Mask(bodyWidth), 5);
            var bodies = new HashSet<FineCell>(blocker.Mask.At(blocker.Anchor));
            var corpses = new HashSet<FineCell>();
            var runtime = Motion(floor, null, mover, blocker);
            int searches = 0, work = 0;
            var goal = new FineCell(10, 0);
            while (!runtime.Position("a").Equals(goal))
            {
                var current = runtime.InspectQuiet().First();
                var result = FineNavigation.FindNext(floor, current, goal, bodies, corpses, null,
                    1000000, 1414214, 125, 100, out var selected, out int expansions);
                Assert.That(result, Is.EqualTo(expected));
                work += expansions;
                if (result != FineAccess.Reachable) break;
                Assert.That(++searches, Is.LessThan(25));
                Assert.That(runtime.Start(new[] { selected }).Length, Is.EqualTo(1));
                runtime.CompleteNext();
            }
            Assert.That(runtime.Position("a").Equals(goal), Is.EqualTo(expected == FineAccess.Reachable));
            TestContext.WriteLine("overtake={0} committed={1} expansions={2} reservations={3} logical={4}",
                bodyWidth, searches, work, runtime.ReservationChecks, runtime.Now);
        }

        [Test]
        public void DefenderCannotFinishAnUncommittedOrdinaryMoveOnWithdrawal()
        {
            var floor = Room();
            var live = Motion(floor, null, Actor("a", 0, 0),
                new FineMotion.ActorDefinition("d", new FineCell(5, 0), Mask(2), 5, adventurer: false, station: "room"));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            for (int i = 0; i < 20; i++)
            {
                Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", i % 2 == 0 ? 1 : -1, 0)),
                    Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
            Assert.That(retreat.StartOrdinary(new FineMotion.Request("d", 1, 0)), Is.EqualTo(FineReturnProgress.Started));
            retreat.Begin();
            Assert.That(retreat.Continue(1), Is.EqualTo(FineReturnProgress.IncompleteEvidence));
            Assert.That(live.Position("d"), Is.EqualTo(new FineCell(5, 0)));
        }

        [Test]
        public void CompatiblePhysicalTurnsCommitTogetherAndInterruptedTurnReleasesSweep()
        {
            var before = Mask(2);
            var after = new FineMask(new[] { new FineCell(0, 0), new FineCell(0, 1), new FineCell(0, 2) });
            var sweep = new FineMask(before.Offsets.Concat(after.Offsets).Distinct());
            var turn = new FineMotion.FineTurn(0, 1, before, after, sweep, sweep);
            var turns = new[] { turn, turn.Reverse };
            var live = Motion(Room(), null,
                new FineMotion.ActorDefinition("a", new FineCell(0, 0), before, 5, turns: turns),
                new FineMotion.ActorDefinition("b", new FineCell(5, 0), before, 5, turns: turns));
            Assert.That(live.Start(new[] { new FineMotion.Request("a", turn), new FineMotion.Request("b", turn) }).Length, Is.EqualTo(2));
            Assert.That(live.Orientation("a"), Is.Zero);
            live.Interrupt("a");
            Assert.That(live.Start(new[] { new FineMotion.Request("a", turn) }).Length, Is.EqualTo(1));
            Assert.That(live.CompleteNext().Length, Is.EqualTo(2));
            Assert.That(live.Now, Is.EqualTo(200000));
            Assert.That(live.Orientation("a"), Is.EqualTo(1));
            Assert.That(live.Start(new[] { new FineMotion.Request("a", turn) }), Is.Empty);
        }

        [Test]
        public void ReachableAccessRejectsWallStraddlingAndNarrowPassage()
        {
            var floor = new FineFloorGeometry(new[] { Tile(0, 0, "one"), Tile(1, 0, "two") },
                new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) }, Array.Empty<FineCell>());
            var fixture = new HashSet<FineCell>{ new FineCell(8, 2) };
            var narrow = new HashSet<FineCell>(Enumerable.Range(0, 4).Select(y => new FineCell(5, y)));
            Assert.That(FinePlacement.FindAccess(floor, Mask(2), new FineCell(1, 1), fixture, narrow, 100),
                Is.EqualTo(FineAccess.Unreachable));
            narrow.Clear();
            Assert.That(FinePlacement.FindAccess(floor, Mask(2), new FineCell(1, 1), fixture, narrow, 100),
                Is.EqualTo(FineAccess.Reachable));
            Assert.That(FinePlacement.FindAccess(floor, Mask(2), new FineCell(1, 1), fixture, narrow, 1),
                Is.EqualTo(FineAccess.WorkExhausted));

            var wall = new FineFloorGeometry(new[] { Tile(0, 0, "one"), Tile(1, 0, "two") },
                Array.Empty<(TileCoordinate, TileCoordinate)>(), Array.Empty<FineCell>());
            Assert.That(FinePlacement.HasCardinalAccess(wall, Mask(2).At(new FineCell(4, 1)),
                new HashSet<FineCell> { new FineCell(6, 2) }), Is.False);
        }

        [Test]
        public void TwoFloorDueCutReconstructsFromAdmissionAcrossPartitions()
        {
            var whole = Replay(64);
            Assert.That(Replay(1), Is.EqualTo(whole));
            Assert.That(Replay(3), Is.EqualTo(whole));
            Assert.That(whole.Skip(whole.Count - 6), Is.EqualTo(new[] {
                "passive", "floor.0:RecipientDefeated", "floor.1:arrived", "vacant.recover",
                "release.whole.party", "admission.considered.after.release" }));
            var oldEpoch = new FineOuterTime(long.MaxValue - 1, 999);
            Assert.That(oldEpoch.AddMicroseconds(2).Milliseconds, Is.EqualTo(long.MaxValue));
            Assert.That(oldEpoch.AddMicroseconds(2).SubMillisecond, Is.EqualTo(1));
            Assert.Throws<OverflowException>(() => oldEpoch.AddMicroseconds(1001));

            List<string> Replay(int budget)
            {
                var traces = new List<string>();
                var floor = Room();
                var contacts = new FineTrapContacts(new[] { Trap("spike", 0, 2, 0, new FineCell(2, 0)) },
                    TrapInterval, .5, _ => true);
                var source = Motion(floor, contacts, Actor("source", 0, 0), Actor("entrant", 0, 2));
                var destination = Motion(floor, null, Actor("destination", 0, 0));
                source.Start(new[] { new FineMotion.Request("source", 1, 0) });
                destination.Start(new[] { new FineMotion.Request("destination", 1, 0) });
                var floors = new[] { source, destination };
                var epoch = new FineOuterTime(long.MaxValue - 4000, 0);
                bool destinationOccupied = true;
                int completed = 0;
                while (floors.Any(runtime => runtime.NextDeadline.HasValue))
                {
                    for (int eventCut = 0; eventCut < budget && floors.Any(runtime => runtime.NextDeadline.HasValue); eventCut++)
                    {
                        long due = floors.Where(runtime => runtime.NextDeadline.HasValue).Min(runtime => runtime.NextDeadline.Value);
                        var stamp = epoch.AddMicroseconds(due);
                        if (due == 1200000)
                        {
                            Assert.That(stamp.CompareTo(new FineOuterTime(long.MaxValue - 2800, 0)), Is.Zero);
                            traces.Add("passive");
                            source.RemoveDefeated("source");
                        }
                        foreach (var pair in floors.Select((runtime, index) => (Runtime: runtime, Index: index)))
                        {
                            if (pair.Runtime.NextDeadline != due) continue;
                            pair.Runtime.CompleteNext();
                            if (pair.Index == 0)
                            {
                                if (due == 1200000)
                                    traces.Add("floor.0:" + source.TrapOutcomes.Single().Reason);
                            }
                            else
                            {
                                traces.Add("floor.1:arrived");
                                if (++completed < 6) destination.Start(new[] { new FineMotion.Request("destination", 1, 0) });
                                else
                                {
                                    // Controlled outer dependencies. No actual transfer, recovery or admission authority.
                                    Assert.That(destinationOccupied, Is.True);
                                    destinationOccupied = false;
                                    traces.Add("vacant.recover");
                                    Assert.That(source.Health("entrant"), Is.EqualTo(1));
                                    destinationOccupied = true;
                                    traces.Add("release.whole.party");
                                }
                            }
                        }
                        if (due == 1200000)
                        {
                            Assert.That(destinationOccupied, Is.True);
                            traces.Add("admission.considered.after.release");
                        }
                    }
                }
                return traces;
            }
        }

        [TestCase(false, 1)]
        [TestCase(false, 100)]
        [TestCase(true, 1)]
        public void RetreatUsesRealTimeOnEitherSideOfAPassage(bool mirror, int slice)
        {
            // Same coarse Basic room and ordered passage mouth as the authored Floor Two fixture.
            // Mirrored local poses require the opposite yield direction.
            var floor = new FineFloorGeometry(Enumerable.Range(2, 4).SelectMany(x => Enumerable.Range(5, 4)
                .Select(y => Tile(x, y, "room"))).Append(Tile(3, 4, "passage")),
                new[] { (new TileCoordinate(3, 4), new TileCoordinate(3, 5)) }, Array.Empty<FineCell>(),
                entranceRegion: "passage", stationRooms: new[] { "room" });
            int X(int value) => mirror ? 33 - value : value;
            var live = Motion(floor, null, Actor("a", X(15), 23), Actor("d1", X(17), 25, defender: true),
                Actor("d2", X(19), 25, defender: true));
            var withdrawal = new FineWithdrawal(floor, live, RetreatPolicy);
            Step("a", 0, 1);
            Step("a", 0, 1);
            Step("a", mirror ? 1 : -1, 0);
            Step("d1", mirror ? 1 : -1, 0);
            withdrawal.Begin();
            int slices = 0, yields = 0, returns = 0;
            while (true)
            {
                long before = live.Now;
                var result = withdrawal.Continue(slice);
                if (result == FineReturnProgress.ArrivedAtEntrance) break;
                Assert.That(++slices, Is.LessThan(12000));
                Assert.That(live.Now, Is.EqualTo(before));
                if (result == FineReturnProgress.Computing) continue;
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                var completed = withdrawal.Advance().Single();
                if (completed.Adventurer) returns++;
                else yields++;
                Assert.That(live.Now, Is.GreaterThan(before));
            }
            Assert.That(returns, Is.Positive);
            Assert.That(Mask(2).At(live.Position("a")).All(cell => floor.Region(cell) == "passage"), Is.True);
            Assert.That(live.Now, Is.GreaterThan(800000));
            TestContext.WriteLine("slice={0} yields={1} navigation={2} reservations={3} logical={4}",
                slice, yields, withdrawal.NavigationExpansions, live.ReservationChecks, live.Now);

            void Step(string id, int dx, int dy)
            {
                Assert.That(withdrawal.StartOrdinary(new FineMotion.Request(id, dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                Assert.That(withdrawal.Advance().Length, Is.EqualTo(1));
            }
        }

        [Test]
        public void RetreatUsesNarrowingTurnWhenStationTranslationsFail()
        {
            var floor = new FineFloorGeometry(Enumerable.Range(2, 4).SelectMany(x => Enumerable.Range(5, 4)
                .Select(y => Tile(x, y, "room"))).Append(Tile(3, 4, "passage")),
                new[] { (new TileCoordinate(3, 4), new TileCoordinate(3, 5)) },
                Mask(2).At(new FineCell(14, 25)).Concat(Mask(2).At(new FineCell(20, 25))),
                entranceRegion: "passage", stationRooms: new[] { "room" });
            var narrow = new FineMask(from x in Enumerable.Range(0, 2) from y in Enumerable.Range(0, 3) select new FineCell(x, y));
            var wide = new FineMask(from x in Enumerable.Range(0, 3) from y in Enumerable.Range(0, 2) select new FineCell(x, y));
            var covered = new FineMask(narrow.Offsets.Union(wide.Offsets));
            var turn = new FineMotion.FineTurn(1, 0, narrow, wide, covered, covered);
            var live = Motion(floor, null, Actor("a", 18, 23),
                new FineMotion.ActorDefinition("d", new FineCell(16, 25), narrow, 5, adventurer: false,
                    station: "room", orientation: 1, turns: new[] { turn, turn.Reverse }));
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            for (int i = 0; i < 4; i++)
            {
                Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", 0, 1)), Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
            Assert.That(retreat.StartOrdinary(new FineMotion.Request("d", turn)), Is.EqualTo(FineReturnProgress.Started));
            retreat.Advance();
            var defender = live.InspectQuiet().Single(actor => actor.Id == "d");
            Assert.That(StationTranslations(16), Is.EqualTo(new[] { new FineCell(17, 25) }));
            Assert.That(StationTranslations(17), Is.EqualTo(new[] { new FineCell(16, 25) }));

            retreat.Begin();
            bool turned = false;
            for (int slice = 0; slice < 12000; slice++)
            {
                var outcome = retreat.Continue(17);
                if (outcome == FineReturnProgress.Computing) continue;
                if (outcome == FineReturnProgress.ArrivedAtEntrance)
                {
                    Assert.That(turned, Is.True);
                    return;
                }
                Assert.That(outcome, Is.EqualTo(FineReturnProgress.Started));
                var step = retreat.Advance().Single();
                if (step.Turn == turn.Reverse) turned = true;
            }
            Assert.Fail("narrowing-turn retreat did not finish");

            IEnumerable<FineCell> StationTranslations(int x)
            {
                var origin = new FineCell(x, 25);
                var party = new HashSet<FineCell>(Mask(2).At(live.Position("a")));
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (FineMotion.TrySweep(floor, defender, origin, wide, 0, new FineMotion.Request("d", dx, dy), out var swept) &&
                        !swept.Overlaps(party))
                        yield return origin.Offset(dx, dy);
            }
        }

        [Test]
        public void ConfirmedWithdrawalRootRetainsKnownOpeningAndTimedReturn()
        {
            var floor = new FineFloorGeometry(new[] { Tile(0, 0, "entrance"), Tile(1, 0, "route") },
                new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) }, Array.Empty<FineCell>(), "entrance");
            var body = Actor("survivor", 7, 2);
            var profiles = new Dictionary<string, FineMotion.ActorDefinition> { [body.Id] = body };
            var motion = Motion(floor, null, body);
            var withdrawal = new FineWithdrawal(floor, motion, RetreatPolicy);
            var opening = (new FineCell(4, 2), new FineCell(5, 2));
            withdrawal.ObserveKnownConnection(opening.Item1, opening.Item2);
            withdrawal.ObservePrivate(body.Id, new[] { opening }, Array.Empty<FineCell>());
            withdrawal.Begin();
            Assert.That(Continue(withdrawal), Is.EqualTo(FineReturnProgress.Started));
            withdrawal.CloseLocalSearch();
            var limits = new SpatialSerializedInputLimits(8192, 512, 128, 1024, 4);
            var bytes = withdrawal.CaptureConfirmedRoot();
            var restoredMotion = FineMotion.RestoreRoot(motion.CanonicalProjection(), limits, floor, profiles,
                1000000, 1414214, 125, null, TrapInterval, .5);
            var restored = FineWithdrawal.RestoreRoot(bytes, limits, floor, restoredMotion, RetreatPolicy, profiles);

            CollectionAssert.AreEqual(bytes, restored.CaptureConfirmedRoot());
            Assert.That(restoredMotion.NextDeadline, Is.EqualTo(motion.NextDeadline));
            Return(withdrawal);
            Return(restored);
            Assert.That(floor.Region(restoredMotion.Position(body.Id)), Is.EqualTo("entrance"));
            Assert.That(restoredMotion.Now, Is.EqualTo(motion.Now));
            CollectionAssert.AreEqual(motion.CanonicalProjection(), restoredMotion.CanonicalProjection());

            void Return(FineWithdrawal attempt)
            {
                for (int i = 0; i < 64; i++)
                {
                    var progress = Continue(attempt);
                    if (progress == FineReturnProgress.ArrivedAtEntrance) return;
                    Assert.That(progress, Is.EqualTo(FineReturnProgress.EventsPending).Or.EqualTo(FineReturnProgress.Started));
                    attempt.Advance();
                }
                Assert.Fail("Expected legal entrance arrival.");
            }

            FineReturnProgress Continue(FineWithdrawal attempt)
            {
                for (int i = 0; i < 128; i++)
                {
                    var progress = attempt.Continue(64);
                    if (progress != FineReturnProgress.Computing) return progress;
                }
                throw new InvalidOperationException("Expected bounded fixture search.");
            }
        }

        [Test]
        public void ConfirmedMotionRootRestoresSimultaneousReservationsAndHeldContact()
        {
            var tiles = from x in Enumerable.Range(0, 3)
                        from y in Enumerable.Range(0, 3)
                        select Tile(x, y, x == 0 ? "entrance" : "route");
            var faces = Enumerable.Range(0, 3).Select(y => (new TileCoordinate(0, y), new TileCoordinate(1, y)));
            var floor = new FineFloorGeometry(tiles, faces, Array.Empty<FineCell>(), "entrance");
            var wide = Mask(2);
            var narrow = new FineMask(new[] { new FineCell(0, 0), new FineCell(0, 1), new FineCell(0, 2) });
            var sweep = new FineMask(wide.Offsets.Union(narrow.Offsets));
            var turn = new FineMotion.FineTurn(0, 1, wide, narrow, sweep, sweep);
            var trap = Trap("spike", 0, 2, 0, new FineCell(12, 12));
            var contacts = new FineTrapContacts(new[] { trap }, TrapInterval, .5, null);
            var roster = new[] {
                Actor("held", 12, 12), new FineMotion.ActorDefinition("diagonal", new FineCell(8, 5), wide, 2),
                new FineMotion.ActorDefinition("turn", new FineCell(8, 10), wide, 1, turns: new[] { turn, turn.Reverse })
            };
            const int cardinal = 1000000, diagonal = 1414214, corpsePercent = 125;
            var motion = new FineMotion(floor, roster, cardinal, diagonal, corpsePercent, contacts);
            Assert.That(motion.Start(new[] { new FineMotion.Request("diagonal", -1, 1), new FineMotion.Request("turn", turn) }),
                Is.EquivalentTo(new[] { "diagonal", "turn" }));
            motion.ReachDecisionTime(600000L);
            byte[] bytes = motion.CanonicalProjection();
            var limits = new SpatialSerializedInputLimits(4096, 512, 64, 1024, 4);
            var restored = FineMotion.RestoreRoot(bytes, limits, floor, roster.ToDictionary(body => body.Id),
                cardinal, diagonal, corpsePercent, new[] { trap }, TrapInterval, .5);

            Assert.That(restored.Now, Is.EqualTo(600000L));
            Assert.That(restored.NextDeadline, Is.EqualTo(707107L));
            Assert.That(restored.Held("held"), Is.True);
            Assert.That(restored.InFlight("turn") && restored.InFlight("diagonal"), Is.True);
            CollectionAssert.AreEqual(bytes, restored.CanonicalProjection());
            Drain(motion);
            Drain(restored);
            Assert.That(restored.Orientation("turn"), Is.EqualTo(1));
            Assert.That(restored.TrapOutcomes.Single().Reason, Is.EqualTo(FineTrapResolution.Activated));
            CollectionAssert.AreEqual(motion.CanonicalProjection(), restored.CanonicalProjection());

            // A save holds how many traps were settled and no note about any of them. The clock goes on from that number.
            var later = FineMotion.RestoreRoot(motion.CanonicalProjection(), limits, floor, roster.ToDictionary(body => body.Id),
                cardinal, diagonal, corpsePercent, new[] { trap }, TrapInterval, .5);
            Assert.That(motion.TrapOutcomeCount, Is.EqualTo(1));
            Assert.That(later.TrapOutcomeCount, Is.EqualTo(1));
            Assert.That(later.TrapOutcomes, Is.Empty);

            void Drain(FineMotion current)
            {
                while (current.NextDeadline is long deadline)
                {
                    if (current.NextTransitionAt == deadline) current.CompleteTransitionsAt(deadline);
                    while (current.NextTrapContact?.Due == deadline)
                        current.ResolveTrapContact(current.NextTrapContact, TrapAuthorization.Activated);
                }
            }
        }

        [Test]
        public void ConfirmedTrapRootRetainsPendingContactAndConsumedVisitRight()
        {
            var firstCell = new FineCell(2, 0);
            var secondCell = new FineCell(4, 0);
            var first = Trap("spent", 0, 2, 0, firstCell);
            var second = Trap("pending", 1, 3, 0, secondCell);
            var triggers = new[] { first, second };
            var contact = new FineTrapContacts(triggers, TrapInterval, 0, null);
            contact.Bind();
            var outcomes = new List<FineTrapOutcome>();
            var firstFoot = new HashSet<FineCell> { firstCell };
            var secondFoot = new HashSet<FineCell> { secondCell };
            contact.Reach("fighter", "visit", firstCell, firstFoot, firstFoot, 0, 8, outcomes.Add);
            int hp = 8;
            contact.ResolveNext(TrapInterval, contact.PeekNext(), _ => hp, () => 0,
                (_, damage) => hp -= damage, TrapAuthorization.Activated);
            const long reached = TrapInterval + 1;
            contact.Reach("fighter", "visit", secondCell, secondFoot, secondFoot, reached, hp, outcomes.Add);

            var limits = new SpatialSerializedInputLimits(4096, 512, 16, 1024, 4);
            var bytes = RunCheckpointCodec.Bytes(contact.WriteCanonicalProjection);
            var restored = FineTrapContacts.RestoreRoot(bytes, limits, triggers, TrapInterval, 0, reached);
            CollectionAssert.AreEqual(bytes, RunCheckpointCodec.Bytes(restored.WriteCanonicalProjection));
            Assert.That(restored.IsHeld("fighter"), Is.True);
            Assert.That(restored.PeekNext().Trigger, Is.SameAs(second));
            restored.Reach("fighter", "visit", firstCell, firstFoot, firstFoot, reached, hp, outcomes.Add);
            Assert.That(outcomes.Single().Reason, Is.EqualTo(FineTrapResolution.AlreadyActivated));
            Assert.That(outcomes.Single().AppliedDamage, Is.Zero);

            var expected = contact.ResolveNext(reached + TrapInterval, contact.PeekNext(), _ => hp, () => 0,
                (_, _) => { }, TrapAuthorization.Unready);
            var actual = restored.ResolveNext(reached + TrapInterval, restored.PeekNext(), _ => hp, () => 0,
                (_, _) => { }, TrapAuthorization.Unready);
            Assert.That(actual.Reason, Is.EqualTo(expected.Reason));
            Assert.That(actual.At, Is.EqualTo(expected.At));
            CollectionAssert.AreEqual(RunCheckpointCodec.Bytes(contact.WriteCanonicalProjection),
                RunCheckpointCodec.Bytes(restored.WriteCanonicalProjection));
            Assert.Throws<InvalidDataException>(() => FineTrapContacts.RestoreRoot(bytes, limits,
                new[] { first }, TrapInterval, 0, reached));
            Assert.Throws<InvalidDataException>(() => FineTrapContacts.RestoreRoot(bytes, limits,
                triggers, TrapInterval, 0, reached + TrapInterval));
            Assert.Throws<InvalidDataException>(() => FineTrapContacts.RestoreRoot(bytes.Concat(new byte[] { 0 }).ToArray(),
                limits, triggers, TrapInterval, 0, reached));
        }

        [Test]
        public void ConfirmedPlacementRootReadsOnlyCanonicalRoomEdgeAndCustodyRecords()
        {
            string lineage = new string('a', 63) + "f";
            var room = new FineNativeRoomContent.Placement("floor.00.content.01", "floor.00",
                new FineDraftLocation { RoomInstanceId = "floor.00.room.01", Segment = -1, X = 6, Y = 5, QuarterTurns = 1 }, 15);
            var edge = new FineNativeRoomContent.Placement("floor.00.content.02", "floor.00",
                new FineDraftLocation { EdgeId = "floor.00.edge.01", EdgeLineage = lineage, Segment = 2, X = 1, Y = 4, QuarterTurns = 3 }, 20.5);
            var held = new FineNativeRoomContent.Placement("floor.00.content.03", "floor.00",
                new FineDraftLocation { EdgeId = "floor.00.edge.01", EdgeLineage = lineage, Segment = 0, X = 0, Y = 0 }, 0.1)
                .ReturnToCustody();
            var limits = new SpatialSerializedInputLimits(4096, 512, 16, 1024, 4);
            byte[] Encode(IEnumerable<FineNativeRoomContent.Placement> items)
            {
                var writer = new ContractJsonWriter(limits);
                FineNativeRoomContent.Write(writer, items);
                return writer.Finish();
            }
            var expected = new[] { room, edge, held };
            byte[] bytes = Encode(expected);
            var restored = FineNativeRoomContent.ReadRoot(bytes, limits);
            CollectionAssert.AreEqual(bytes, Encode(restored));
            CollectionAssert.AreEqual(expected.Select(Fields), restored.Select(Fields));
            Assert.That(restored[0].Segment, Is.Null);
            Assert.That(restored[1].Segment, Is.EqualTo(2));
            Assert.That(restored[2].InCustody, Is.True);
            CollectionAssert.AreEqual(expected.Select(item => item.ToForegroundAddress()).Select(Address),
                restored.Select(item => item.ToForegroundAddress()).Select(Address));
            CollectionAssert.IsEmpty(FineNativeRoomContent.ReadRoot(Encode(Array.Empty<FineNativeRoomContent.Placement>()), limits));

            string text = System.Text.Encoding.UTF8.GetString(bytes);
            var refusals = new Dictionary<string, byte[]>
            {
                ["reordered"] = Encode(new[] { edge, room, held }),
                ["duplicate"] = Encode(new[] { room, room, edge }),
                ["trailing"] = bytes.Concat(new byte[] { (byte)' ' }).ToArray(),
                ["trailing-null"] = bytes.Concat(new byte[] { 0 }).ToArray(),
                ["bom"] = new byte[] { 0xef, 0xbb, 0xbf }.Concat(bytes).ToArray(),
                ["not-array"] = System.Text.Encoding.UTF8.GetBytes(text.Substring(1, text.IndexOf('}'))),
                ["field-order"] = Replace(text, "\"X\":6,\"Y\":5", "\"Y\":5,\"X\":6"),
                ["unknown-field"] = Replace(text, ",\"PaidMana\":15}", ",\"PaidMana\":15,\"Extra\":1}"),
                ["missing-field"] = Replace(text, ",\"QuarterTurns\":1,", ","),
                ["blank-assignment"] = Replace(text, "\"floor.00.content.01\"", "\" \""),
                ["blank-floor"] = Replace(text, "\"AssignmentId\":\"floor.00.content.01\",\"FloorInstanceId\":\"floor.00\"",
                    "\"AssignmentId\":\"floor.00.content.01\",\"FloorInstanceId\":\"\""),
                ["room-on-edge"] = Replace(text, "\"FloorInstanceId\":\"floor.00\",\"RoomInstanceId\":\"\",\"EdgeId\":\"floor.00.edge.01\",\"EdgeLineage\":\"" + lineage + "\",\"Segment\":2",
                    "\"FloorInstanceId\":\"floor.00\",\"RoomInstanceId\":\"floor.00.room.01\",\"EdgeId\":\"floor.00.edge.01\",\"EdgeLineage\":\"" + lineage + "\",\"Segment\":2"),
                ["short-lineage"] = Replace(text, lineage + "\",\"Segment\":2", lineage.Substring(1) + "\",\"Segment\":2"),
                ["upper-lineage"] = Replace(text, lineage + "\",\"Segment\":2", lineage.ToUpperInvariant() + "\",\"Segment\":2"),
                ["edge-segment"] = Replace(text, "\"Segment\":2", "\"Segment\":-1"),
                ["edge-outside-cell"] = Replace(text, "\"Segment\":2,\"X\":1", "\"Segment\":2,\"X\":5"),
                ["negative-cell"] = Replace(text, "\"X\":6", "\"X\":-1"),
                ["orientation"] = Replace(text, "\"QuarterTurns\":1", "\"QuarterTurns\":4"),
                ["fractional-cell"] = Replace(text, "\"X\":6", "\"X\":6.0"),
                ["noncanonical-paid"] = Replace(text, "\"PaidMana\":15}", "\"PaidMana\":15.0}"),
                ["exponent-paid"] = Replace(text, "\"PaidMana\":15}", "\"PaidMana\":1.5E1}"),
                ["negative-paid"] = Replace(text, "\"PaidMana\":15}", "\"PaidMana\":-15}"),
                ["negative-zero-paid"] = Replace(text, "\"PaidMana\":15}", "\"PaidMana\":-0}"),
                ["string-paid"] = Replace(text, "\"PaidMana\":15}", "\"PaidMana\":\"15\"}"),
                ["false-custody"] = Replace(text, "\"InCustody\":true", "\"InCustody\":false"),
                ["string-custody"] = Replace(text, "\"InCustody\":true", "\"InCustody\":\"true\""),
                ["custody-case"] = Replace(text, "\"InCustody\":true", "\"incustody\":true"),
                ["over-limit"] = bytes
            };
            foreach (var refusal in refusals)
            {
                var bound = refusal.Key == "over-limit" ? new SpatialSerializedInputLimits(4096, 512, 2, 1024, 4) : limits;
                Assert.Throws<InvalidDataException>(() => FineNativeRoomContent.ReadRoot(refusal.Value, bound), refusal.Key);
            }
            Assert.Throws<InvalidDataException>(() => FineNativeRoomContent.ReadRoot(null, limits));
            Assert.Throws<InvalidDataException>(() => FineNativeRoomContent.ReadRoot(bytes, default));

            static byte[] Replace(string source, string from, string to)
            {
                Assert.That(source.Split(new[] { from }, StringSplitOptions.None).Length, Is.EqualTo(2), from);
                return System.Text.Encoding.UTF8.GetBytes(source.Replace(from, to));
            }
            static (string, string, string, string, string, int?, FineCell, CardinalOrientation, double, bool) Fields(
                FineNativeRoomContent.Placement item) => (item.AssignmentId, item.FloorInstanceId, item.RoomInstanceId,
                item.EdgeId, item.EdgeLineage, item.Segment, item.Local, item.Orientation, item.PaidMana, item.InCustody);
            static (string, FineCell, CardinalOrientation, int?) Address(FineDetachedForeground.Address address) =>
                (address.Assignment, address.RoomLocal, address.Orientation, address.Segment);
        }

        private static FineTrapTrigger Trap(string name, int order, int damage, int heat, params FineCell[] cells) =>
            new FineTrapTrigger(name, name + ".bound", order, cells, damage, damage, 0, heat);

        private static FineMotion.ActorDefinition Actor(string name, int x, int y, int health = 1,
            double expertise = 0, bool defender = false) =>
            new FineMotion.ActorDefinition(name, new FineCell(x, y), Mask(2), 5, health,
                expertise, visit: "visit.1", adventurer: !defender, station: defender ? "room" : null);

        private static FineMotion Motion(FineFloorGeometry floor, FineTrapContacts traps, params FineMotion.ActorDefinition[] actors) =>
            new FineMotion(floor, actors, 1000000, 1414214, 125, traps);

        private static FineMask Mask(int side) => new FineMask(from x in Enumerable.Range(0, side)
            from y in Enumerable.Range(0, side) select new FineCell(x, y));
        private static KeyValuePair<TileCoordinate, string> Tile(int x, int y, string id) =>
            new KeyValuePair<TileCoordinate, string>(new TileCoordinate(x, y), id);
        private static FineFloorGeometry Room() => new FineFloorGeometry(new[] { Tile(0, 0, "room"), Tile(1, 0, "room") },
            Array.Empty<(TileCoordinate, TileCoordinate)>(), Array.Empty<FineCell>(), stationRooms: new[] { "room" });
    }
}
#endif
