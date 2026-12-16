using System;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>An exact outer timestamp. Compute elapsed microseconds only between two bounded instants.</summary>
    internal readonly struct FineOuterTime : IComparable<FineOuterTime>, IEquatable<FineOuterTime>
    {
        internal readonly long Milliseconds;
        internal readonly int SubMillisecond;

        internal readonly bool IsInitialized;

        internal FineOuterTime(long milliseconds, int microseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            if (microseconds < 0 || microseconds >= 1000)
                throw new ArgumentOutOfRangeException(nameof(microseconds));
            IsInitialized = true;
            Milliseconds = milliseconds;
            SubMillisecond = microseconds;
        }

        internal FineOuterTime AddMicroseconds(long elapsed)
        {
            RequireInitialized();
            if (elapsed < 0) throw new ArgumentOutOfRangeException(nameof(elapsed));
            long remainder = SubMillisecond + elapsed % 1000;
            long whole = checked(Milliseconds + elapsed / 1000 + remainder / 1000);
            return new FineOuterTime(whole, (int)(remainder % 1000));
        }

        internal long ElapsedSince(FineOuterTime origin)
        {
            RequireInitialized();
            origin.RequireInitialized();
            if (CompareTo(origin) < 0) throw new ArgumentOutOfRangeException(nameof(origin));
            long whole = checked(Milliseconds - origin.Milliseconds);
            int remainder = SubMillisecond - origin.SubMillisecond;
            if (remainder < 0)
            {
                whole--;
                remainder += 1000;
            }
            return checked(whole * 1000 + remainder);
        }

        public int CompareTo(FineOuterTime other)
        {
            int initialized = IsInitialized.CompareTo(other.IsInitialized);
            if (initialized != 0) return initialized;
            int whole = Milliseconds.CompareTo(other.Milliseconds);
            return whole == 0 ? SubMillisecond.CompareTo(other.SubMillisecond) : whole;
        }

        public bool Equals(FineOuterTime other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is FineOuterTime other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(IsInitialized, Milliseconds, SubMillisecond);

        private void RequireInitialized()
        {
            if (!IsInitialized) throw new InvalidOperationException("fine.clock.uninitialized");
        }
    }
}
