using System;

namespace ProjectZ.MapEdit
{
    // Persistent ProjectZ clock using the native 4 seasons / 8 days / 24 hours.
    // Preparation keeps the exact saved time, including partial game minutes.
    public sealed class HuntingCalendar
    {
        public double TotalMinutes { get; private set; }
        public long WholeMinutes => (long)Math.Floor(TotalMinutes + 1e-8);
        public int SeasonIndex => NdsEncounterRules.SeasonIndex(WholeMinutes);
        public int DayWithinSeason => NdsEncounterRules.DayWithinSeason(WholeMinutes);
        public double Hour => TotalMinutes % NdsEncounterRules.MinutesPerDay / 60d;
        // A float can round the last fraction before midnight to the invalid departure 24:00.
        public float DisplayHour => Math.Min((float)Hour, 23.999998f);
        double rounding;

        public HuntingCalendar(double totalMinutes)
        {
            Validate(totalMinutes);
            TotalMinutes = totalMinutes;
        }
        public void Advance(double minutes)
        {
            Validate(minutes);
            // Preserve the date boundary when adding a small frame delta to a long-running calendar.
            double delta = minutes - rounding;
            double next = TotalMinutes + delta;
            Validate(next);
            rounding = (next - TotalMinutes) - delta;
            TotalMinutes = next;
        }
        public double NextDepartureMinutes(double hour)
        {
            if (double.IsNaN(hour) || double.IsInfinity(hour) || hour < 0 || hour >= 24)
                throw new ArgumentOutOfRangeException(nameof(hour));
            // Leaving the restored float untouched must preserve even sub-minute precision.
            if (hour == DisplayHour) return TotalMinutes;
            const int day = NdsEncounterRules.MinutesPerDay;
            long currentMinute = WholeMinutes % day;
            double selectedMinute = HuntingSessionTimeline.MinutesFromHour(hour);
            double selected = WholeMinutes - currentMinute + selectedMinute;
            if ((long)Math.Floor(selectedMinute + 1e-8) < currentMinute) selected += day;
            double result = Math.Max(TotalMinutes, selected);
            Validate(result);
            return result;
        }
        public void SelectDepartureHour(double hour)
        {
            TotalMinutes = NextDepartureMinutes(hour);
            rounding = 0;
        }
        public bool StartHunt(HuntingSessionTimeline timeline, double selectedHour, double closingHour)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            if (timeline.Phase != HuntingSessionPhase.Preparing || !HuntingSessionTimeline.CanDepart(selectedHour, closingHour)) return false;
            double departure = NextDepartureMinutes(selectedHour);
            // The displayed float hour must not discard seconds restored from the save.
            if (!timeline.Start(departure % NdsEncounterRules.MinutesPerDay / 60d, closingHour)) return false;
            TotalMinutes = departure;
            rounding = 0;
            return true;
        }
        internal static void Validate(double minutes)
        {
            if (double.IsNaN(minutes) || double.IsInfinity(minutes) || minutes < 0 || minutes > 1e12)
                throw new ArgumentOutOfRangeException(nameof(minutes), "Invalid persistent game time.");
        }
    }
}
