#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    public sealed class FineForegroundClockTests
    {
        [Test]
        public void NativeReferenceWireRoundTripsOwedWorkAndOrderedSameTimeCommands()
        {
            string root = new string('a', 64), context = new string('b', 64), confirmed = new string('c', 64);
            var limits = new SpatialSerializedInputLimits(4096, 512, 8, 1024, 4);
            var start = new FineOuterTime(1000, 0);
            var observedWall = new UnixTimePoint(100, 46321);
            var inputs = new[] {
                FineForegroundReference.RecordedInput.Admit(start, root, 1),
                FineForegroundReference.RecordedInput.Admit(start, confirmed, 2),
                FineForegroundReference.RecordedInput.Observe(start, context, 1283, observedWall)
            };
            var processed = new FineOuterTime(1282, 843);
            var value = FineForegroundReference.Create(root, context, confirmed, 1283, processed, 1282, inputs, limits);
            byte[] bytes = value.Encode(limits);
            Assert.That(FineForegroundReference.TryDecode(bytes, limits, out var decoded), Is.True);
            Assert.That(decoded.RootIdentity, Is.EqualTo(root));
            Assert.That(decoded.RecoveryContext, Is.EqualTo(context));
            Assert.That(decoded.ConfirmedIdentity, Is.EqualTo(confirmed));
            Assert.That(decoded.ProcessedThrough, Is.EqualTo(processed));
            Assert.That(decoded.AcceptedThrough, Is.EqualTo(1283));
            Assert.That(decoded.ClosedThrough, Is.EqualTo(1282));
            Assert.That(decoded.Inputs.Select(input => input.Sequence), Is.EqualTo(new[] { 1, 2, 0 }));
            Assert.That(decoded.Inputs[2].WallEndpoint, Is.EqualTo(observedWall));
            CollectionAssert.AreEqual(bytes, decoded.Encode(limits));
            Assert.That(FineForegroundReference.TryDecode(bytes.Append((byte)0).ToArray(), limits, out _), Is.False);
            Assert.That(FineForegroundReference.TryDecode(bytes.Take(bytes.Length - 1).ToArray(), limits, out _), Is.False);
            Assert.That(FineForegroundReference.TryDecode(bytes,
                new SpatialSerializedInputLimits(bytes.Length - 1, 512, 8, 1024, 4), out _), Is.False);
            Assert.That(FineForegroundReference.TryDecode(bytes,
                new SpatialSerializedInputLimits(4096, 512, 2, 1024, 4), out _), Is.False);
            Assert.Throws<System.IO.InvalidDataException>(() =>
                FineForegroundReference.Create(root, context, confirmed, 1283, processed, 1283, inputs, limits));
            Assert.Throws<System.IO.InvalidDataException>(() =>
                FineForegroundReference.Create(root, context, confirmed, 1283, processed, 1282, inputs.Reverse(), limits));
        }

        [Test]
        public void NativeRecoveryContextPinsExportWithoutChangingHistoricalBindings()
        {
            var common = Enumerable.Range(1, RecoveryContextIdentity.ComponentCount).Select(value => new[] { (byte)value }).ToArray();
            var identity = new RecoveryContextIdentity(common, new byte[] { 20 }, new byte[] { 21 },
                new byte[] { 22 }, new byte[] { 23 }, new byte[] { 24 });
            var identical = new RecoveryContextIdentity(common, new byte[] { 20 }, new byte[] { 21 },
                new byte[] { 22 }, new byte[] { 23 }, new byte[] { 24 });
            var manifest = System.IO.File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            string historical = identity.Digest;
            string successor = identity.FineSuccessorDigest(manifest);
            Assert.That(successor, Is.EqualTo(identical.FineSuccessorDigest(manifest)));
            Assert.That(successor, Is.Not.EqualTo(historical));
            Assert.That(identity.Digest, Is.EqualTo(historical));
            var changed = new RecoveryContextIdentity(common, new byte[] { 20 }, new byte[] { 21 },
                new byte[] { 22 }, new byte[] { 23 }, new byte[] { 25 });
            Assert.That(changed.FineSuccessorDigest(manifest), Is.Not.EqualTo(successor));
            manifest[0] ^= 1;
            Assert.Throws<ArgumentException>(() => identity.FineSuccessorDigest(manifest));
        }

        [Test]
        public void WideAbsoluteEpochDoesNotScaleAndRelativeTimeBorrowsExactly()
        {
            var origin = new FineOuterTime(long.MaxValue - 1, 900);
            var deadline = origin.AddMicroseconds(1099);
            Assert.That(deadline, Is.EqualTo(new FineOuterTime(long.MaxValue, 999)));
            Assert.That(deadline.ElapsedSince(origin), Is.EqualTo(1099));
            var middle = new FineOuterTime(1, 999);
            Assert.That(middle.AddMicroseconds(long.MaxValue).ElapsedSince(middle), Is.EqualTo(long.MaxValue));
            Assert.Throws<OverflowException>(() => deadline.AddMicroseconds(1));
            Assert.Throws<OverflowException>(() => deadline.ElapsedSince(new FineOuterTime(0, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => origin.ElapsedSince(deadline));
            Assert.Throws<InvalidOperationException>(() => default(FineOuterTime).AddMicroseconds(0));
        }

        [Test]
        public void FractionalSiblingAndOwedWorkPreventClosingAnAcceptedHorizon()
        {
            var clock = new FineForegroundClock();
            clock.Accept(1282);
            var before = At(1282, 842, FineForegroundPhase.Motion);
            var first = At(1282, 843, FineForegroundPhase.Trap, 1);
            var second = At(1282, 843, FineForegroundPhase.Trap, 2);
            var action = At(1282, 843, FineForegroundPhase.Action);
            var after = At(1283, 1, FineForegroundPhase.Motion);
            Assert.That(clock.Select(before, null), Is.Null);
            Assert.That(clock.ClosedThrough, Is.Null);
            Assert.That(clock.TryClose(before, false), Is.True);
            clock.Accept(1283);
            Assert.Throws<InvalidOperationException>(() => clock.Accept(1284));

            var tick = clock.NextTick(1282, 1).Value;
            Assert.That(clock.Select(before, tick).Value.At, Is.EqualTo(before.At));
            clock.Begin(before);
            Assert.That(clock.TryClose(null, false), Is.False);
            Assert.Throws<InvalidOperationException>(() => clock.RecordApplied(
                At(1282, 842, FineForegroundPhase.Action)));
            clock.RecordApplied(before);
            Assert.That(clock.TryClose(first, false), Is.True);
            clock.Begin(first);
            clock.RecordApplied(first);
            Assert.That(clock.TryClose(second, false), Is.False);
            Assert.That(clock.ProcessedThrough, Is.EqualTo(before.At));
            Assert.That(clock.ClosedThrough, Is.EqualTo(1282));
            clock.RecordApplied(second);
            Assert.Throws<InvalidOperationException>(() => clock.RecordApplied(first));
            Assert.That(clock.TryClose(action, false), Is.False);
            clock.RecordApplied(action);
            Assert.That(clock.TryClose(tick, true), Is.False);
            Assert.That(clock.TryClose(tick, false), Is.True);
            Assert.That(clock.ProcessedThrough, Is.EqualTo(first.At));

            clock.Begin(tick);
            clock.RecordApplied(tick);
            Assert.That(clock.TryClose(after, false), Is.True);
            Assert.That(clock.ClosedThrough, Is.EqualTo(1283));
            Assert.That(clock.Select(after, null), Is.Null);
        }

        [Test]
        public void LastRepresentableHorizonDoesNotNeedAnOverflowingNextTick()
        {
            var clock = new FineForegroundClock();
            clock.Accept(long.MaxValue);
            Assert.That(clock.NextTick(long.MaxValue / 2, 2), Is.Null);
            Assert.That(clock.TryClose(null, false), Is.True);
            Assert.That(clock.ClosedThrough, Is.EqualTo(long.MaxValue));
        }

        [Test]
        public void SameTimeOccupationCanCreateNewMaintenanceBeforeAnotherOccupation()
        {
            var clock = new FineForegroundClock();
            clock.Accept(100);
            var time = new FineOuterTime(100, 0);
            var landing = new FineForegroundClock.Cut(time, FineForegroundPhase.Occupation, 1);
            var maintenance = new FineForegroundClock.Cut(time, FineForegroundPhase.Maintenance, 0, generation: 1);
            var admission = new FineForegroundClock.Cut(time, FineForegroundPhase.Occupation, 0, generation: 1);
            clock.Begin(landing);
            clock.RecordApplied(landing);
            Assert.That(clock.TryClose(maintenance, false), Is.False);
            Assert.That(clock.Select(maintenance, admission).Value, Is.EqualTo(maintenance));
            clock.RecordApplied(maintenance);
            clock.RecordApplied(admission);
            Assert.That(clock.TryClose(null, false), Is.True);
        }

        [Test]
        public void SelectsRealMotionAndContactByAbsoluteTimeAcrossAdmissions()
        {
            var firstAdmission = new FineOuterTime(100, 900);
            var secondAdmission = new FineOuterTime(183, 800);
            var first = Motion(true);
            var second = Motion(false);
            var clock = new FineForegroundClock();
            clock.Accept(383);
            Assert.That(clock.SelectExpeditionMotion(firstAdmission, 1, first, null), Is.Null);
            Assert.That(clock.SelectExpeditionMotion(secondAdmission, 2, second, null), Is.Null);
            Assert.That(clock.TryClose(null, false), Is.True);
            clock.Accept(1384);
            var firstCut = Select().Value;
            Assert.That(firstCut.Ordinal, Is.EqualTo(1));
            Assert.That(firstCut.At, Is.EqualTo(new FineOuterTime(383, 743)));
            clock.Begin(firstCut);
            first.CompleteTransitionsAt(firstCut.At.ElapsedSince(firstAdmission));
            clock.RecordApplied(firstCut);
            Assert.That(clock.TryClose(Select(), false), Is.True);

            var secondCut = Select().Value;
            Assert.That(secondCut.Ordinal, Is.EqualTo(2));
            Assert.That(secondCut.At, Is.EqualTo(new FineOuterTime(383, 800)));
            clock.Begin(secondCut);
            second.CompleteTransitionsAt(secondCut.At.ElapsedSince(secondAdmission));
            clock.RecordApplied(secondCut);
            Assert.That(clock.TryClose(Select(), false), Is.True);

            var contact = Select().Value;
            Assert.That(contact.Phase, Is.EqualTo(FineForegroundPhase.Trap));
            Assert.That(contact.At, Is.EqualTo(new FineOuterTime(1383, 743)));
            clock.Begin(contact);
            var hit = first.ResolveTrapContact(first.NextTrapContact);
            Assert.That(hit.AppliedDamage, Is.EqualTo(1));
            clock.RecordApplied(contact);
            Assert.That(clock.TryClose(Select(), false), Is.True);
            Assert.That(clock.ClosedThrough, Is.EqualTo(1383));

            FineForegroundClock.Cut? Select()
            {
                var forward = clock.SelectExpeditionMotion(secondAdmission, 2, second,
                    clock.SelectExpeditionMotion(firstAdmission, 1, first, null));
                var reverse = clock.SelectExpeditionMotion(firstAdmission, 1, first,
                    clock.SelectExpeditionMotion(secondAdmission, 2, second, null));
                Assert.That(forward, Is.EqualTo(reverse));
                return forward;
            }

            FineMotion Motion(bool diagonal)
            {
                var floor = new FineFloorGeometry(
                    new[] { new KeyValuePair<TileCoordinate, string>(new TileCoordinate(0, 0), "room") },
                    Array.Empty<(TileCoordinate, TileCoordinate)>(), Array.Empty<FineCell>());
                var cell = new FineCell(0, 0);
                var mask = new FineMask(new[] { cell });
                var trap = new FineTrapTrigger("spike", "spike.bound", 0, new[] { new FineCell(1, 1) }, 1, 1, 0, 0);
                var actor = new FineMotion.ActorDefinition("a", cell, mask, 5, 1);
                var motion = new FineMotion(floor, new[] { actor }, 1000000, 1414214, 125,
                    diagonal ? new FineTrapContacts(new[] { trap }, 1000000, .5, _ => true) : null);
                motion.Start(new[] { new FineMotion.Request("a", 1, diagonal ? 1 : 0) });
                return motion;
            }
        }

        private static FineForegroundClock.Cut At(long ms, int remainder, FineForegroundPhase phase, long ordinal = 0)
            => new FineForegroundClock.Cut(new FineOuterTime(ms, remainder), phase, ordinal);
    }
}
#endif
