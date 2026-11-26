using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;

internal static class NdsEnclosureStandaloneValidation
{
    static int checks;
    static void Equal<T>(T expected, T actual, string name)
    {
        checks++;
        if (!object.Equals(expected, actual)) throw new Exception(name + ": expected " + expected + ", got " + actual);
    }
    static int Active(NdsEnclosureStroke stroke)
    {
        int count = 0;
        foreach (var slot in stroke.Slots) if (slot.Active) count++;
        return count;
    }
    public static int Main(string[] args)
    {
        try
        {
            using var evidence = JsonDocument.Parse(File.ReadAllText(args[0]));
            int cases = 0, accepted = 0;
            foreach (var item in evidence.RootElement.GetProperty("cases").EnumerateArray())
            {
                var slots = new NdsEnclosureSlot[NdsEnclosureRules.SlotCount];
                int index = 0;
                foreach (var point in item.GetProperty("slots").EnumerateArray())
                {
                    if (point.ValueKind != JsonValueKind.Null)
                        slots[index] = new NdsEnclosureSlot(new NdsEnclosurePoint(point[0].GetInt32(), point[1].GetInt32()));
                    index++;
                }
                bool result = NdsEnclosureRules.Classify(slots, item.GetProperty("counter").GetInt32(), out var center);
                Equal(item.GetProperty("accepted").GetBoolean(), result, "ARM classifier case " + cases);
                Equal(item.GetProperty("centerX").GetInt32(), center.X, "ARM center X case " + cases);
                Equal(item.GetProperty("centerY").GetInt32(), center.Y, "ARM center Y case " + cases);
                cases++;
                if (result) accepted++;
            }
            Equal(1004, cases, "Stored oracle coverage");
            Console.WriteLine("PASS: " + cases + " production classifier cases vs stored limited-ISA ARM oracle; accepted=" + accepted + ".");

            int before = checks;
            var stroke = new NdsEnclosureStroke();
            stroke.Sample(100, 100);
            Equal(1, stroke.SampleCounter, "Native first sample initializes idle counter to 60 then emits");
            stroke.Sample(105, 100);
            Equal(1, stroke.SampleCounter, "Exactly 5 pixels does not sample");
            stroke.Sample(106, 100);
            Equal(2, stroke.SampleCounter, "More than 5 pixels samples");
            Equal(106 << 12, stroke.Slots[1].Point.X, "Short movement reaches pointer");
            stroke = new NdsEnclosureStroke(); stroke.Sample(10, 10); stroke.Sample(30, 10);
            Equal(30 << 12, stroke.Slots[1].Point.X, "Exactly 20 pixels uses short branch");
            stroke = new NdsEnclosureStroke(); stroke.Sample(10, 10); stroke.Sample(31, 10);
            Equal(20 << 12, stroke.Slots[1].Point.X, "21 pixels inserts one 10-pixel step");
            Equal(2, stroke.SampleCounter, "Long branch does not append endpoint");
            stroke = new NdsEnclosureStroke(); stroke.Sample(10, 10); stroke.Sample(70, 10);
            Equal(3, stroke.SampleCounter, "60-pixel motion creates two steps after initial sample");
            Equal(30 << 12, stroke.Slots[2].Point.X, "Native subtracts 20 per 10-pixel step");
            stroke = new NdsEnclosureStroke(); stroke.Sample(100, 100);
            for (int i = 0; i < 60; i++) stroke.Sample(100, 100);
            Equal(1, stroke.SampleCounter, "Stationary re-sample waits more than 60 calls");
            stroke.Sample(100, 100);
            Equal(2, stroke.SampleCounter, "Stationary re-sample at call 61");
            stroke = new NdsEnclosureStroke();
            for (int i = 0; i < 21; i++) stroke.Sample(10 + i * 6, 10);
            Equal(21, stroke.SampleCounter, "Native counter increments even when overwriting live slot");
            Equal(20, Active(stroke), "Ring retains 20 slots");
            Equal(1, stroke.NextSlot, "Ring slot wraps at 20");
            stroke.Expire(0);
            Equal(20, stroke.SampleCounter, "Only active expiry decrements counter");
            stroke.Expire(0);
            Equal(20, stroke.SampleCounter, "Repeated expiry does not decrement twice");
            stroke.Clear();
            Equal(1, stroke.NextSlot, "New gesture preserves physical write cursor");
            Equal(0, Active(stroke), "New gesture clears old samples");
            Equal(0, stroke.SampleCounter, "New gesture clears native count");
            stroke.Sample(50, 50);
            Equal(50 << 12, stroke.Slots[1].Point.X, "Next gesture resumes at retained slot");
            Equal(2, stroke.NextSlot, "New gesture advances retained cursor");
            stroke = new NdsEnclosureStroke(); stroke.AdvanceFrame(100, 100);
            for (int i = 0; i < 18; i++) stroke.AdvanceFrame(100, 100);
            Equal(1, Active(stroke), "Sample lives through age 19");
            stroke.AdvanceFrame(100, 100);
            Equal(0, Active(stroke), "Sample expires at age 20, including creation frame");
            Equal(0, stroke.SampleCounter, "Animation expiry updates native counter");
            Equal(true, NdsEnclosureRules.Overlaps(100, 100, 148, 148, 149, 149), "Query includes touching boundary");
            Equal(false, NdsEnclosureRules.Overlaps(100, 100, 149, 148, 150, 149), "Query excludes separated edge");
            Equal(true, NdsEnclosureRules.Overlaps(100, 100, 0, 0, 52, 52), "Negative-direction touching boundary");
            Equal(false, NdsEnclosureRules.Overlaps(100, 100, 0, 0, 51, 52), "Negative-direction separated edge");
            Console.WriteLine("PASS: " + (checks - before) + " sampling, trail lifetime and geometric boundary assertions (static native-contract regressions, not ARM execution).");
            Console.WriteLine("Total assertions: " + checks + ". Scope: pure rules only; Unity pointer delivery, projection and actor dispatch require Play Mode.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
