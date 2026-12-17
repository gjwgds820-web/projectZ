using System;

namespace ProjectZ.MapEdit
{
    /// <summary>
    /// Numeric NANR frame clock for native eating actions14/24. The SDK advances
    /// at duration equality; the eating FSM consumes only on frame1's first visit.
    /// Caller advances this clock only while the eating animation progresses.
    /// This does not claim the native renderer and AI run in the same order as Unity.
    /// </summary>
    public sealed class NdsFoodAnimationClock
    {
        public const int TicksPerSecond = 60;
        const double TickTolerance = 1e-9;
        readonly int firstFrameTicks, cycleTicks;
        readonly bool hasBiteFrame;
        long elapsedTicks;
        double fractionalTick;

        public NdsFoodAnimationClock(int firstFrameTicks, int secondFrameTicks, bool hasBiteFrame = true)
        {
            if (firstFrameTicks <= 0) throw new ArgumentOutOfRangeException(nameof(firstFrameTicks));
            if (hasBiteFrame && secondFrameTicks <= 0)
                throw new ArgumentOutOfRangeException(nameof(secondFrameTicks));
            if (secondFrameTicks < 0) throw new ArgumentOutOfRangeException(nameof(secondFrameTicks));
            this.firstFrameTicks = firstFrameTicks;
            this.hasBiteFrame = hasBiteFrame;
            cycleTicks = checked(firstFrameTicks + (hasBiteFrame ? secondFrameTicks : 0));
        }

        public long ElapsedTicks => elapsedTicks;
        public int CurrentFrameIndex => hasBiteFrame && elapsedTicks % cycleTicks >= firstFrameTicks ? 1 : 0;
        public bool HasBiteFrame => hasBiteFrame;
        public int CycleTicks => cycleTicks;
        public double TimeUntilNextBiteSeconds
        {
            get
            {
                if (!hasBiteFrame) return double.PositiveInfinity;
                long phase = elapsedTicks % cycleTicks;
                long ticks = phase < firstFrameTicks ? firstFrameTicks - phase : cycleTicks - phase + firstFrameTicks;
                return Math.Max(0.0, (ticks - fractionalTick) / TicksPerSecond);
            }
        }

        public void Reset()
        {
            elapsedTicks = 0;
            fractionalTick = 0.0;
        }

        public int Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0.0)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            double accumulated = fractionalTick + seconds * TicksPerSecond;
            // Bound the returned entry count as well as the checked native tick total.
            if (accumulated > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(seconds));
            long wholeTicks = (long)Math.Floor(accumulated + TickTolerance);
            fractionalTick = Math.Max(0.0, accumulated - wholeTicks);
            long previousTicks = elapsedTicks;
            elapsedTicks = checked(elapsedTicks + wholeTicks);
            if (!hasBiteFrame) return 0;
            long previousEntries = previousTicks < firstFrameTicks ? 0 : (previousTicks - firstFrameTicks) / cycleTicks + 1;
            long entries = elapsedTicks < firstFrameTicks ? 0 : (elapsedTicks - firstFrameTicks) / cycleTicks + 1;
            return checked((int)(entries - previousEntries));
        }
    }
}