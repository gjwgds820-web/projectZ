using System;

namespace ProjectZ.MapEdit
{
    // Persistent ProjectZ clock using the native 4 seasons / 8 days / 24 hours.
    // Preparation hour selection is a prototype UI adapter, not a native time-skip claim.
    public sealed class HuntingCalendar
    {
        public double TotalMinutes { get; private set; }
        public long WholeMinutes => (long)Math.Floor(TotalMinutes + 1e-8);
        public int SeasonIndex => NdsEncounterRules.SeasonIndex(WholeMinutes);
        public int DayWithinSeason => NdsEncounterRules.DayWithinSeason(WholeMinutes);
        public double Hour => TotalMinutes % NdsEncounterRules.MinutesPerDay / 60d;

        public HuntingCalendar(double totalMinutes)
        {
            Validate(totalMinutes);
            TotalMinutes = totalMinutes;
        }
        public void Advance(double minutes)
        {
            Validate(minutes);
            Validate(TotalMinutes + minutes);
            TotalMinutes += minutes;
        }
        public double NextDepartureMinutes(double hour)
        {
            if (double.IsNaN(hour) || double.IsInfinity(hour) || hour < 0 || hour >= 24)
                throw new ArgumentOutOfRangeException(nameof(hour));
            double selected = Math.Floor(TotalMinutes / 1440d) * 1440d + hour * 60d;
            // The minute-only slider must not add a day when only seconds differ.
            if (Math.Floor(selected + 1e-7) < Math.Floor(TotalMinutes + 1e-7)) selected += 1440d;
            double result = Math.Max(TotalMinutes, selected);
            Validate(result);
            return result;
        }
        public void SelectDepartureHour(double hour) => TotalMinutes = NextDepartureMinutes(hour);
        public bool StartHunt(HuntingSessionTimeline timeline, double selectedHour, double closingHour)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            if (timeline.Phase != HuntingSessionPhase.Preparing || !HuntingSessionTimeline.CanDepart(selectedHour, closingHour)) return false;
            double departure = NextDepartureMinutes(selectedHour);
            // The displayed float hour must not discard seconds restored from the save.
            if (!timeline.Start(departure % 1440d / 60d, closingHour)) return false;
            TotalMinutes = departure;
            return true;
        }
        internal static void Validate(double minutes)
        {
            if (double.IsNaN(minutes) || double.IsInfinity(minutes) || minutes < 0 || minutes > 1e12)
                throw new ArgumentOutOfRangeException(nameof(minutes), "Invalid persistent game time.");
        }
    }
}
