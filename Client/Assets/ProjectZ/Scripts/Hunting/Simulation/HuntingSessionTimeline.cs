using System;

namespace ProjectZ.MapEdit
{
    public enum HuntingSessionPhase { Preparing, Hunting, Finished }
    public enum HuntingEndReason { None, Returned, Deadline, CapacityFull }

    // Active play always lasts at most three real minutes. The calendar maps
    // that interval onto the available daylight, even for a late departure.
    public sealed class HuntingSessionTimeline
    {
        public const double ClosingHour = 22;
        public const int DurationSeconds = 180;
        public const double MaximumHuntHours = 3;
        public const int LogicalTicksPerSecond = 60;
        const ulong TimerEpoch = 1000000;
        const int NativeTicksPerMinute = (int)NdsHuntingClock.MinuteInterval / (1000 / LogicalTicksPerSecond);
        NdsHuntingClock nativeClock;
        double elapsedSeconds;
        double departureMinutes;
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
        public double CurrentHour => DepartureHour + ElapsedMinutes / 60d;

        // Only offer whole-hour starts that leave a complete three-hour trip before closing.
        public static int DrawDepartureHour(bool firstHunt, Random random) =>
            firstHunt ? 12 : random.Next((int)(ClosingHour - MaximumHuntHours) + 1);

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

        public static double DeadlineFor(double departureHour, double closingHour = ClosingHour)
            => Math.Min(Math.Floor(MinutesFromHour(departureHour) + 1e-7) / 60d + MaximumHuntHours, closingHour);

        public bool Start(double departureHour, double closingHour)
        {
            if (Phase != HuntingSessionPhase.Preparing || !CanDepart(departureHour, closingHour)) return false;
            departureMinutes = MinutesFromHour(departureHour);
            DepartureHour = departureMinutes / 60d;
            DeadlineHour = DeadlineFor(DepartureHour, closingHour);
            PlannedMinutes = (DeadlineHour - DepartureHour) * 60d;
            ElapsedMinutes = 0;
            uint wholeMinutes = (uint)Math.Floor(departureMinutes + 1e-7);
            // Preserve legacy saved fractions; initialize native carry without rewinding the calendar.
            uint restoredCarry = (uint)Math.Min(399, Math.Max(0,
                Math.Floor((departureMinutes - wholeMinutes) * NdsHuntingClock.MinuteInterval + 1e-7)));
            nativeClock = new NdsHuntingClock(wholeMinutes, restoredCarry,
                closingHour: (uint)Math.Ceiling(closingHour));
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

            double minutes = PlannedMinutes * elapsedSeconds / DurationSeconds;
            ulong target = (ulong)Math.Floor(minutes * NativeTicksPerMinute + 1e-8);
            while (logicalTicks < target)
            {
                ++logicalTicks;
                ulong timestamp = TimerEpoch + logicalTicks * NdsHuntingClock.BusClock / (64UL * LogicalTicksPerSecond);
                nativeClock.Sample(timestamp);
            }
            ElapsedMinutes = Math.Min(PlannedMinutes, Math.Max(0, nativeClock.Minutes - departureMinutes));
            if (RemainingSeconds == 0)
            {
                ElapsedMinutes = PlannedMinutes;
                End(HuntingEndReason.Deadline);
            }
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
