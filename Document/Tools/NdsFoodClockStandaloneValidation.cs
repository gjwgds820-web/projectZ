using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ProjectZ.MapEdit;
static class NdsFoodClockStandaloneValidation
{
    static int checks;
    static void Assert(bool value, string message) { ++checks; if (!value) throw new Exception(message); }
    static void Main(string[] args)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(args[0]));
        foreach (var trace in document.RootElement.GetProperty("animationTraces").EnumerateArray())
        {
            int[] durations = trace.GetProperty("durations").EnumerateArray().Select(v => v.GetInt32()).ToArray();
            int[] frames = trace.GetProperty("frames").EnumerateArray().Select(v => v.GetInt32()).ToArray();
            int[] entries = trace.GetProperty("biteEntries").EnumerateArray().Select(v => v.GetInt32()).ToArray();
            foreach (int fps in new[] { 30, 60, 120, 144 })
            {
                var clock = new NdsFoodAnimationClock(durations[0], durations.Length == 1 ? 0 : durations[1], durations.Length > 1);
                int bites = 0;
                for (int frame = 1; frame <= fps * 5; ++frame)
                {
                    bites += clock.Advance(1.0 / fps);
                    int tick = (int)Math.Floor(frame * 60.0 / fps + 1e-9);
                    Assert(clock.ElapsedTicks == tick, "fractional tick carry");
                    Assert(clock.CurrentFrameIndex == (tick == 0 ? 0 : frames[tick - 1]), "native SDK frame");
                    Assert(bites == entries.Count(e => e <= tick), "native bite latch count");
                    Assert(clock.TimeUntilNextBiteSeconds > 0.0, "next bite strictly later");
                }
                clock.Reset();
                Assert(clock.ElapsedTicks == 0 && clock.CurrentFrameIndex == 0, "reset native frame0");
                Assert(clock.Advance(0) == 0, "zero delta");
            }
            var split = new NdsFoodAnimationClock(durations[0], durations.Length == 1 ? 0 : durations[1], durations.Length > 1);
            if (durations.Length == 1)
            {
                Assert(double.IsPositiveInfinity(split.TimeUntilNextBiteSeconds), "single frame never bites");
                Assert(split.Advance(600.0) == 0, "single frame long duration");
            }
            else
            {
                Assert(Math.Abs(split.TimeUntilNextBiteSeconds - durations[0] / 60.0) < 1e-12, "first boundary seconds");
                Assert(split.Advance((durations[0] - .5) / 60.0) == 0, "half tick before first frame1");
                Assert(Math.Abs(split.TimeUntilNextBiteSeconds - .5 / 60.0) < 1e-12, "remaining fractional boundary");
                Assert(split.Advance(split.TimeUntilNextBiteSeconds) == 1, "exact split consumes one bite");
                Assert(split.Advance(0) == 0, "duplicate frame1 no bite");
                Assert(Math.Abs(split.TimeUntilNextBiteSeconds - durations.Sum() / 60.0) < 1e-12, "cycle boundary");
                Assert(split.Advance(durations.Sum() * 5.0 / 60.0) == 5, "five cycles in one hitch");
            }
        }
        Console.WriteLine("PASS " + checks + " actual production food clock checks against original ARM SDK/food latch vectors; FPS30/60/120/144, exact boundary, reset, fractional carry, single-frame no-bite, multi-cycle hitch.");
    }
}