using System;

namespace ProjectZ.MapEdit
{
    public enum HuntingSessionPhase { Preparing, Hunting, Finished }
    public enum HuntingEndReason { None, Returned, Deadline }

    // YDIK 0x0211A238: deadline = min(current minute + 8 * 60, 22 * 60).
    // Native timer conversion is sampled at an explicit nominal 60 Hz scheduler.
    public sealed class HuntingSessionTimeline
    {
        public const double ClosingHour = 22;
        public const double MaximumHuntHours = 8;
        public const int LogicalTicksPerSecond = 60;
        const ulong TimerEpoch = 1000000;
        const double TickSeconds = 1d / LogicalTicksPerSecond;
        NdsHuntingClock nativeClock;
        double pendingSeconds;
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
        public double CurrentHour => DepartureHour + ElapsedMinutes / 60d;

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
            pendingSeconds = 0; logicalTicks = 0;
            EndReason = HuntingEndReason.None;
            Phase = HuntingSessionPhase.Hunting;
            return true;
        }

        // Render frames and hitches feed the same nominal 60 Hz clock.
        // This does not emulate the DS's physical 59.826 Hz display schedule.
        public double Advance(double seconds, double dayLengthSeconds)
        {
            if (Phase != HuntingSessionPhase.Hunting || !Finite(seconds) || seconds <= 0
                || !Finite(dayLengthSeconds) || dayLengthSeconds <= 0) return 0;
            double scale = 600d / dayLengthSeconds;
            double incoming = seconds * scale;
            if (!Finite(incoming) || !Finite(pendingSeconds + incoming)) return 0;
            double before = pendingSeconds;
            pendingSeconds += incoming;
            ulong processed = 0;
            while (pendingSeconds + 1e-10 >= TickSeconds && Phase == HuntingSessionPhase.Hunting)
            {
                pendingSeconds = Math.Max(0, pendingSeconds - TickSeconds);
                logicalTicks++; processed++;
                ulong timestamp = TimerEpoch + logicalTicks * NdsHuntingClock.BusClock / (64UL * LogicalTicksPerSecond);
                nativeClock.Sample(timestamp);
                ElapsedMinutes = Math.Min(PlannedMinutes, Math.Max(0, nativeClock.Minutes - departureMinutes));
                if (RemainingMinutes <= 1e-8)
                {
                    ElapsedMinutes = PlannedMinutes;
                    End(HuntingEndReason.Deadline);
                }
            }
            return Phase == HuntingSessionPhase.Finished
                ? Math.Max(0, Math.Min(seconds, (processed * TickSeconds - before) / scale)) : seconds;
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
