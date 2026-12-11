using System;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Exact expedition microseconds relative to an outer millisecond clock.</summary>
    internal readonly struct FineOuterTime : IComparable<FineOuterTime>
    {
        internal readonly long Milliseconds;
        internal readonly int SubMillisecond;

        internal FineOuterTime(long milliseconds, int microseconds)
        {
            if (milliseconds < 0 || microseconds < 0 || microseconds >= 1000)
                throw new ArgumentOutOfRangeException(nameof(microseconds));
            Milliseconds = milliseconds;
            SubMillisecond = microseconds;
        }

        internal FineOuterTime AddMicroseconds(long elapsed)
        {
            if (elapsed < 0) throw new ArgumentOutOfRangeException(nameof(elapsed));
            long remainder = SubMillisecond + elapsed % 1000;
            long whole = checked(Milliseconds + elapsed / 1000 + remainder / 1000);
            return new FineOuterTime(whole, (int)(remainder % 1000));
        }

        public int CompareTo(FineOuterTime other) => Milliseconds == other.Milliseconds
            ? SubMillisecond.CompareTo(other.SubMillisecond) : Milliseconds.CompareTo(other.Milliseconds);
    }
}
