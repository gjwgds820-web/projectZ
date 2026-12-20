using System;

namespace ProjectZ.MapEdit
{
    public enum HuntingSessionPhase { Preparing, Hunting, Finished }
    public enum HuntingEndReason { None, Returned, Deadline, CapacityFull }

    // The calendar runs at the same rate on the island and on a hunt.
    // Midnight changes the date without cutting a trip short.
    public sealed class HuntingSessionTimeline
    {
        public const double ClosingHour = 24;
        public const int SecondsPerMinute = 5;
        public const int MaximumHuntHours = 3;
        public const int DurationSeconds = MaximumHuntHours * 60 * SecondsPerMinute;
        public const int LogicalTicksPerSecond = 60;
        const ulong TimerEpoch = 1000000;
        const int NativeTicksPerMinute = (int)NdsHuntingClock.MinuteInterval / (1000 / LogicalTicksPerSecond);
        NdsHuntingClock nativeClock;
        double elapsedSeconds;
        ulong logicalTicks;
        internal NdsHuntingClock NativeClock => nativeClock;
        internal ulong LogicalTickCount => logicalTicks;
        public HuntingSessionPhase Phase { get; private set; }
        public HuntingEndReason EndReason { get; private set; }
        public double DepartureHour { get; private set; }
        public double DeadlineHour { get; private set; }
        public double ElapsedMinutes { get; private set; }
        public double PlannedMinutes { get; private set; }
        public double RemainingMinutes => Math.Max(0, PlannedMinutes - ElapsedMinutes);
        public double RemainingSeconds => Math.Max(0, DurationSeconds - elapsedSeconds);
        // CurrentHour is a time of day. DeadlineHour stays unwrapped to identify next-day returns.
        public double CurrentHour => (DepartureHour + ElapsedMinutes / 60d) % 24d;

        public static bool CanDepart(double hour, double closingHour)
            => Finite(hour) && Finite(closingHour) && hour >= 0 && hour < closingHour && closingHour <= 24;

        // The slider and serialized scene clock store hours as floats. Recover an
        // exact minute step without rounding genuine fractional save times.
        internal static double MinutesFromHour(double hour)
        {
            double minutes = hour * 60d;
            double nearest = Math.Round(minutes);
            double step = nearest / 60d;
            return hour == step || hour == (float)step ? nearest : minutes;
        }

        public static double DeadlineFor(double departureHour)
            => MinutesFromHour(departureHour) / 60d + MaximumHuntHours;

        public bool Start(double departureHour, double closingHour)
        {
            if (Phase != HuntingSessionPhase.Preparing || !CanDepart(departureHour, closingHour)) return false;
            double departureMinutes = MinutesFromHour(departureHour);
            DepartureHour = departureMinutes / 60d;
            DeadlineHour = DeadlineFor(DepartureHour);
            PlannedMinutes = MaximumHuntHours * 60;
            ElapsedMinutes = 0;
            uint wholeMinutes = (uint)Math.Floor(departureMinutes + 1e-7);
            // Preserve legacy saved fractions; initialize native carry without rewinding the calendar.
            uint restoredCarry = (uint)Math.Min(399, Math.Max(0,
                Math.Floor((departureMinutes - wholeMinutes) * NdsHuntingClock.MinuteInterval + 1e-7)));
            nativeClock = new NdsHuntingClock(wholeMinutes, restoredCarry, closingHour: (uint)ClosingHour);
            nativeClock.Sample(TimerEpoch); // native first sample primes, advances no time
            elapsedSeconds = 0; logicalTicks = 0;
            EndReason = HuntingEndReason.None;
            Phase = HuntingSessionPhase.Hunting;
            return true;
        }

        // The timestamp samples still use the 60 Hz scheduler. Scale the number
        // of samples to the trip, independently of the free-running scene clock.
        public double Advance(double seconds)
        {
            if (Phase != HuntingSessionPhase.Hunting || !Finite(seconds) || seconds <= 0) return 0;
            double used = Math.Min(seconds, RemainingSeconds);
            elapsedSeconds += used;
            if (RemainingSeconds < 1e-8) elapsedSeconds = DurationSeconds;

            // Save fractional progress even when returning before the next native tick.
            ElapsedMinutes = elapsedSeconds / SecondsPerMinute;
            ulong target = (ulong)Math.Floor(ElapsedMinutes * NativeTicksPerMinute + 1e-8);
            while (logicalTicks < target)
            {
                ++logicalTicks;
                ulong timestamp = TimerEpoch + logicalTicks * NdsHuntingClock.BusClock / (64UL * LogicalTicksPerSecond);
                nativeClock.Sample(timestamp);
            }
            if (RemainingSeconds == 0) End(HuntingEndReason.Deadline);
            return used;
        }

        public bool End(HuntingEndReason reason)
        {
            if (Phase != HuntingSessionPhase.Hunting || reason == HuntingEndReason.None) return false;
            EndReason = reason;
            Phase = HuntingSessionPhase.Finished;
            return true;
        }

        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

}
