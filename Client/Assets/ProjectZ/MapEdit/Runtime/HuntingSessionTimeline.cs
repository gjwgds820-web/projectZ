using System;

namespace ProjectZ.MapEdit
{
    public enum HuntingSessionPhase { Preparing, Hunting, Finished }
    public enum HuntingEndReason { None, Returned, Deadline }

    // YDIK 0x0211A238: deadline = min(current minute + 8 * 60, 22 * 60).
    // The Korean help documents a 600-second day.
    public sealed class HuntingSessionTimeline
    {
        public const double ClosingHour = 22;
        public const double MaximumHuntHours = 8;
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

        public static double DeadlineFor(double departureHour, double closingHour = ClosingHour)
            => Math.Min(Math.Floor(departureHour * 60d + 1e-7) / 60d + MaximumHuntHours, closingHour);

        public bool Start(double departureHour, double closingHour)
        {
            if (Phase != HuntingSessionPhase.Preparing || !CanDepart(departureHour, closingHour)) return false;
            DepartureHour = departureHour;
            DeadlineHour = DeadlineFor(departureHour, closingHour);
            PlannedMinutes = (DeadlineHour - departureHour) * 60d;
            ElapsedMinutes = 0;
            EndReason = HuntingEndReason.None;
            Phase = HuntingSessionPhase.Hunting;
            return true;
        }

        // Excludes a long frame's overshoot past the deadline.
        public double Advance(double seconds, double dayLengthSeconds)
        {
            if (Phase != HuntingSessionPhase.Hunting || !Finite(seconds) || seconds <= 0
                || !Finite(dayLengthSeconds) || dayLengthSeconds <= 0) return 0;
            double minutes = Math.Min(RemainingMinutes, seconds * 1440d / dayLengthSeconds);
            ElapsedMinutes += minutes;
            if (RemainingMinutes <= 1e-8)
            {
                ElapsedMinutes = PlannedMinutes;
                End(HuntingEndReason.Deadline);
            }
            return minutes * dayLengthSeconds / 1440d;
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
