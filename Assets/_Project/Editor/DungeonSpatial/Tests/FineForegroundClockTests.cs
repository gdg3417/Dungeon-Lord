#if UNITY_EDITOR
using System;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    public sealed class FineForegroundClockTests
    {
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

        private static FineForegroundClock.Cut At(long ms, int remainder, FineForegroundPhase phase, long ordinal = 0)
            => new FineForegroundClock.Cut(new FineOuterTime(ms, remainder), phase, ordinal);
    }
}
#endif
