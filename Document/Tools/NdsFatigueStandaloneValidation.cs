using System;
using ProjectZ.MapEdit;

static class NdsFatigueStandaloneValidation
{
    static int assertions;
    static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }
    static void Throws(Action action, string message)
    {
        bool caught = false;
        try { action(); } catch (ArgumentOutOfRangeException) { caught = true; }
        Check(caught, message);
    }
    static void Same(NdsWildlifeFatigue a, NdsWildlifeFatigue b, string message)
    {
        Check(a.Maximum == b.Maximum && a.Value == b.Value && a.IsDrowsy == b.IsDrowsy
            && a.RestTicksRemaining == b.RestTicksRemaining, message);
    }
    static int Main()
    {
        try
        {
            int[] maxima = { 360, 2520, 3960, 6120, 7920, 7920, 7920 };
            for (int stage = 0; stage < maxima.Length; stage++)
            {
                var f = new NdsWildlifeFatigue(stage);
                Func<int> roll = () => 3;
                Check(f.Maximum == maxima[stage] && f.Value == 0 && !f.IsResting && !f.IsDrowsy, "Initial stage " + stage);
                f.Advance(f.Maximum / 60d, NdsFatigueActivity.Idle, false, roll);
                Check(f.Value == f.Maximum && !f.IsResting && f.IsDrowsy, "Maximum boundary " + stage);
                f.Advance(1d / 60, NdsFatigueActivity.Walk, false, roll);
                Check(f.IsResting && f.RestTicksRemaining == 780, "Rest entry " + stage);
                f.Advance(3.25, NdsFatigueActivity.Idle, false, roll);
                Check(f.RestTicksRemaining == 585 && f.Value == f.Maximum, "Rest countdown " + stage);
                f.Advance(100, NdsFatigueActivity.Paused, true, roll);
                Check(f.RestTicksRemaining == 585, "Paused rest " + stage);
                f.Advance(584d / 60, NdsFatigueActivity.Idle, false, roll);
                Check(f.RestTicksRemaining == 1 && f.IsResting, "Last rest tick " + stage);
                f.Advance(1d / 60, NdsFatigueActivity.Idle, false, roll);
                Check(!f.IsResting && f.Value == 0 && !f.IsDrowsy, "Wake reset " + stage);
                f.ApplySleepAmmunition();
                int sleepyValue = 8 * (f.Maximum / 10);
                Check(f.Value == sleepyValue && !f.IsResting, "Sleep ammo is fatigue, not instant rest " + stage);
                f.Step(NdsFatigueActivity.Idle, false, roll);
                Check(f.IsDrowsy && f.Value == sleepyValue + 1, "Sleep ammo drowsy callback " + stage);
                f.Step(NdsFatigueActivity.Flee, true, roll);
                Check(f.Value == sleepyValue, "Flee drains even when full " + stage);
                while (f.Value > f.Maximum / 2) f.Step(NdsFatigueActivity.Flee, false, roll);
                f.Step(NdsFatigueActivity.Idle, false, roll);
                Check(!f.IsDrowsy, "Drowsiness hysteresis reset " + stage);
                var full = new NdsWildlifeFatigue(stage);
                full.Advance(full.Maximum / 120d, NdsFatigueActivity.Walk, true, roll);
                Check(full.Value == full.Maximum && !full.IsResting, "Fullness double increment boundary " + stage);
                full.Step(NdsFatigueActivity.Walk, true, roll);
                Check(full.IsResting, "Fullness rest entry " + stage);
                full.InterruptRest();
                Check(!full.IsResting && !full.IsDrowsy && full.Value == 7 * (full.Maximum / 10), "Wake interruption clamp " + stage);
                for (int i = 0; i < full.Maximum; i++) full.Step(NdsFatigueActivity.Flee, false, roll);
                Check(full.Value == 0, "Flee counter clamps to zero " + stage);
            }
            for (int roll = 0; roll < 20; roll++)
                Check(NdsWildlifeFatigue.RestDurationTicks(roll) == (10 + roll) * 60, "Rest roll " + roll);
            Throws(() => new NdsWildlifeFatigue(-1), "Negative stage rejected");
            Throws(() => new NdsWildlifeFatigue(7), "Overflow stage rejected");
            Throws(() => NdsWildlifeFatigue.RestDurationTicks(-1), "Negative rest roll rejected");
            Throws(() => NdsWildlifeFatigue.RestDurationTicks(20), "Overflow rest roll rejected");
            foreach (int fps in new[] { 30, 60, 120, 144 })
                foreach (int stage in new[] { 0, 1, 5 })
                    foreach (bool full in new[] { false, true })
                    {
                        var reference = new NdsWildlifeFatigue(stage);
                        var framed = new NdsWildlifeFatigue(stage);
                        Func<int> roll = () => 7;
                        reference.Advance(120, NdsFatigueActivity.Walk, full, roll);
                        for (int frame = 0; frame < fps * 120; frame++) framed.Advance(1d / fps, NdsFatigueActivity.Walk, full, roll);
                        Same(reference, framed, "Frame rate invariance " + fps + "/" + stage + "/" + full);
                    }
            var partial = new NdsWildlifeFatigue(0);
            partial.Advance(1d / 120, NdsFatigueActivity.Idle, false, () => 0);
            partial.Advance(10, NdsFatigueActivity.Paused, false, null);
            partial.Advance(1d / 120, NdsFatigueActivity.Idle, false, () => 0);
            Check(partial.Value == 1, "Pause must not accumulate time or discard fractional active ticks");
            foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1d, 0d })
            {
                partial.Advance(invalid, NdsFatigueActivity.Idle, false, null);
                Check(partial.Value == 1, "Invalid elapsed is inert: " + invalid);
            }
            Console.WriteLine("PASS: " + assertions + " production fatigue contract assertions, including natural rest, interruptions and 30/60/120/144 FPS.");
            Console.WriteLine("Scope: compiled production pure-state contracts; not a new ARM oracle and not Unity animation/navigation integration.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
