using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.IO;
using ProjectZ.MapEdit;
static class HuntingCalendarSpawnStandaloneValidation
{
    static int checks;
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
    static void Reject(Action action, string message)
    {
        bool rejected = false;
        try { action(); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Check(rejected, message);
    }

    static void ValidateDepartureMinutes()
    {
        const int day8 = 7 * NdsEncounterRules.MinutesPerDay;
        const int closing = (int)HuntingSessionTimeline.ClosingHour * 60;
        for (int minute = 0; minute < closing; minute++)
        {
            var saved = new HuntingCalendar(day8 + minute);
            float displayed = (float)saved.Hour; // HuntingDayNightCycle.RestoreCalendar
            double deadline = minute + 180;
            Check(saved.NextDepartureMinutes(displayed) == day8 + minute, "Restored preview changed date at " + minute);
            Check(Near(HuntingSessionTimeline.DeadlineFor(displayed) * 60, deadline), "Wrong HUD deadline at " + minute);
            var hunt = new HuntingSessionTimeline();
            Check(saved.StartHunt(hunt, displayed, 24) && saved.TotalMinutes == day8 + minute
                && saved.SeasonIndex == 0 && saved.DayWithinSeason == 7, "Restored departure changed season at " + minute);
            Check(Near(hunt.DeadlineHour * 60, deadline), "Restored deadline lost a minute at " + minute);

            var fresh = new HuntingCalendar(0);
            var selected = new HuntingSessionTimeline();
            Check(fresh.StartHunt(selected, minute / 60f, 24) && fresh.TotalMinutes == minute
                && Near(selected.DeadlineHour * 60, deadline), "Slider selected the wrong minute at " + minute);
        }
        var previous = new HuntingCalendar(day8 + 722.75);
        Check(previous.NextDepartureMinutes(721 / 60f) == day8 + 1440 + 721, "An earlier minute must roll exactly once");
        Check(previous.NextDepartureMinutes(723 / 60f) == day8 + 723, "A later minute stays on the current day");
        Check(previous.NextDepartureMinutes((float)previous.Hour) == previous.TotalMinutes, "Restoring fractional minutes must not drift");
        Check(previous.NextDepartureMinutes(722 / 60f) == previous.TotalMinutes, "Reselecting the displayed minute keeps saved seconds");
        Check(previous.StartHunt(new HuntingSessionTimeline(), 721 / 60f, 22) && previous.SeasonIndex == 1
            && previous.DayWithinSeason == 0 && previous.TotalMinutes == day8 + 1440 + 721, "Earlier minute starts the next season");
    }

    static int Main(string[] args)
    {
        try
        {
            ValidateDepartureMinutes();
            var c = new HuntingCalendar(600);
            Check(c.SeasonIndex == 0 && c.DayWithinSeason == 0 && c.Hour == 10, "Initial spring/day/hour");
            c.Advance(480);
            Check(c.TotalMinutes == 1080 && c.Hour == 18, "Hunt minutes advance absolute and local clocks");
            Check(c.NextDepartureMinutes(10) == 2040 && c.TotalMinutes == 1080, "Preparation preview is pure and lower hour means next occurrence");
            for (int i = 0; i < 50; i++) c.NextDepartureMinutes(i % 24);
            Check(c.TotalMinutes == 1080, "Slider previews cannot repeatedly advance days");
            c.SelectDepartureHour(10);
            Check(c.TotalMinutes == 2040 && c.DayWithinSeason == 1, "Confirmed next hunt rolls one day exactly once");
            c.SelectDepartureHour(10);
            Check(c.TotalMinutes == 2040, "Same departure hour is idempotent");
            var fractional = new HuntingCalendar(600.75);
            fractional.SelectDepartureHour(10);
            Check(fractional.TotalMinutes == 600.75, "Minute-only selection cannot rewind seconds or accidentally add a day");
            var exact = new HuntingCalendar(11519.5);
            exact.Advance(.5);
            Check(exact.SeasonIndex == 1 && exact.DayWithinSeason == 0 && exact.Hour == 0, "Eight-day season boundary");
            var year = new HuntingCalendar(46079.5); year.Advance(.5);
            Check(year.SeasonIndex == 0 && year.DayWithinSeason == 0, "Four-season year wraps while absolute minutes persist");
            foreach (double invalid in new[] { -1d, double.NaN, double.PositiveInfinity, 1e13 })
            {
                Reject(() => new HuntingCalendar(invalid), "Invalid restore rejected");
                double before = c.TotalMinutes;
                Reject(() => c.Advance(invalid), "Invalid delta rejected");
                Check(c.TotalMinutes == before, "Invalid delta leaves calendar intact");
            }
            foreach (double invalid in new[] { -1d, 24d, double.NaN, double.PositiveInfinity })
                Reject(() => c.SelectDepartureHour(invalid), "Invalid selected hour rejected");
            foreach (int fps in new[] { 30, 60, 120, 144 })
            {
                var absolute = new HuntingCalendar(7 * 1440 + 600);
                var hunt = new HuntingSessionTimeline(); hunt.Start(10, 22);
                while (hunt.Phase == HuntingSessionPhase.Hunting)
                {
                    double before = hunt.ElapsedMinutes;
                    hunt.Advance(1d / fps);
                    absolute.Advance(hunt.ElapsedMinutes - before);
                }
                Check(Near(absolute.TotalMinutes, 7 * 1440 + 780) && absolute.SeasonIndex == 0, "Frame rate preserves exact hunt date " + fps);
                absolute.SelectDepartureHour(10);
                Check(absolute.SeasonIndex == 1 && absolute.DayWithinSeason == 0, "Reentry moves to next season only after midnight " + fps);
            }
            foreach (double minute in new[] { 600.5, 839.75, 840.5, 1319.5, 1439.99999 })
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    var saved = new HuntingCalendar(7 * 1440 + minute);
                    var hunt = new HuntingSessionTimeline();
                    double selected = Math.Floor(minute) / 60d;
                    Check(saved.NextDepartureMinutes(saved.DisplayHour) == saved.TotalMinutes, "Restored float does not skip midnight");
                    Check(saved.StartHunt(hunt, selected, 24), "Production calendar-start bridge accepts restored fractional minute");
                    Check(Near(hunt.DepartureHour * 60, minute), "Restored seconds survive the minute-only selection without a float conversion");
                    double started = saved.TotalMinutes;
                    Check(!saved.StartHunt(hunt, 1, 22) && saved.TotalMinutes == started, "Repeated departure cannot advance the date of a running hunt");
                    while (hunt.Phase == HuntingSessionPhase.Hunting)
                    {
                        double before = hunt.ElapsedMinutes;
                        hunt.Advance(1d / fps);
                        saved.Advance(hunt.ElapsedMinutes - before);
                    }
                    double expectedMinute = minute + 180;
                    Check(Near(saved.TotalMinutes, 7 * 1440 + expectedMinute)
                        && Near(saved.Hour, hunt.CurrentHour), "Saved calendar and timeline preserve fractional time across midnight");
                }
            var refused = new HuntingCalendar(600.5);
            Check(!refused.StartHunt(new HuntingSessionTimeline(), 22, 22) && refused.TotalMinutes == 600.5,
                "Closed departure does not modify persistent time");
            var catalog = NdsEncounterCatalog.Parse(File.ReadAllText(args[0]), text => JsonSerializer.Deserialize<NdsEncounterDocument>(text,
                new JsonSerializerOptions { IncludeFields = true }));
            int[] populations = { 12, 10, 8, 6 };
            for (int season = 0; season < 4; season++)
            {
                var row = catalog.GetRow(0, season * 11520L);
                Check(row.SeasonIndex == season && row.BasePopulation == populations[season], "Calendar selects verified first-map season row");
                foreach (uint roll in new uint[] { 0, 1, 2, 3, uint.MaxValue })
                {
                    int draws = 0;
                    var plan = NdsEncounterRules.BuildAdaptedPopulation(row.BasePopulation, () => new object(), () => { draws++; return roll; });
                    int expected = roll % 3 == 0 ? row.BasePopulation * 2 - 1 : row.BasePopulation;
                    Check(plan.Count == expected && draws == row.BasePopulation, "Boundary branch has correct total, including no extra after final base slot");
                    Check(plan.Count(p => !p.IsAdditional) == row.BasePopulation, "Extras do not replace base species draws");
                    for (int i = 0; i < plan.Count; i++)
                        if (plan[i].IsAdditional)
                            Check(i > 0 && !plan[i-1].IsAdditional && ReferenceEquals(plan[i].Value, plan[i-1].Value)
                                && plan[i].BaseSlot == plan[i-1].BaseSlot, "Extra duplicates exact preceding animal without a redraw");
                }
                for (int seed = 0; seed < 32; seed++)
                {
                    var random = new Random(seed); int speciesDraws = 0;
                    var rolls = new List<uint>();
                    var plan = NdsEncounterRules.BuildAdaptedPopulation(row.BasePopulation, () => ++speciesDraws,
                        () => { uint roll = (uint)random.Next(); rolls.Add(roll); return roll; });
                    int expectedExtras = rolls.Take(row.BasePopulation - 1).Count(value => value % 3 == 0);
                    Check(plan.Count == row.BasePopulation + expectedExtras && speciesDraws == row.BasePopulation,
                        "Controlled RNG sample preserves native population count contract");
                }
            }
            Console.WriteLine("PASS: " + checks + " production calendar/population assertions.");
            Console.WriteLine("Scope: actual C# calendar and same-species population adapter; no Unity placement or native species/probability mapping claim.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
    }
}
