using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ProjectZ.MapEdit;
static class Program
{
    static int checks, nativeFrames;
    static void Check(bool ok, string label) { checks++; if (!ok) throw new Exception(label); }
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-8;
    static void Invalid(Action f, string label)
    {
        bool rejected = false;
        try { f(); } catch (ArgumentException) { rejected = true; }
        Check(rejected, label);
    }
    static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();
    static void State(NdsWildlifePoison p, JsonElement row, int hp, string label)
    {
        Check(p.DelayTicks == row[1].GetInt32(), label + " pending delay");
        Check(p.ActiveTicks == row[2].GetInt32(), label + " active counter");
        Check(p.DurationTicks == row[3].GetInt32(), label + " duration counter");
        Check(p.IsActive == (row[4].GetInt32() != 0), label + " active flag");
        Check(hp == row[5].GetInt32(), label + " damage/HP");
        nativeFrames++;
    }
    static void Timeline(JsonElement timeline, bool overlap)
    {
        int raw = Int(timeline, overlap ? "newDurationRaw" : "durationRaw");
        var poison = overlap ? new NdsWildlifePoison(240, 179, 600, true) : new NdsWildlifePoison();
        if (!overlap) { Check(poison.Schedule(), "First schedule accepted"); Check(!poison.Schedule(), "Second pending schedule rejected"); }
        int hp = 10000, frame = 0, rolls = 0;
        var drawFrames = new List<int>(); var damageFrames = new List<int>();
        foreach (var row in timeline.GetProperty("nativeStates").EnumerateArray())
        {
            frame++;
            Check(frame == row[0].GetInt32(), "Native trace has contiguous frames");
            int events = poison.Advance(1d / 60, () => { rolls++; drawFrames.Add(frame); return NdsHuntingRandom.ScaleRaw(raw, 50); });
            hp -= events * 300;
            for (int i = 0; i < events; i++) damageFrames.Add(frame);
            State(poison, row, hp, (overlap ? "overlap" : "raw=" + raw) + " frame=" + frame);
        }
        Check(rolls == 1 && drawFrames.SequenceEqual(new[] { 240 }), "Duration RNG drawn only at pending expiration");
        Check(damageFrames.SequenceEqual(timeline.GetProperty("damageFrames").EnumerateArray().Select(e => e.GetInt32())), "Damage frame sequence equals native trace");
        // Partition independence: a large step has the same final state and event count.
        var batched = overlap ? new NdsWildlifePoison(240, 179, 600, true) : new NdsWildlifePoison();
        if (!overlap) batched.Schedule();
        int batchedDamage = batched.Advance(frame / 60d, () => NdsHuntingRandom.ScaleRaw(raw, 50));
        Check(batched.DelayTicks == poison.DelayTicks && batched.ActiveTicks == poison.ActiveTicks && batched.DurationTicks == poison.DurationTicks
            && batched.IsActive == poison.IsActive && batchedDamage == damageFrames.Count && Near(batched.TickCarry, poison.TickCarry), "Batched advance disagrees with native final state");
    }
    static void Main(string[] args)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(args[0]));
        Check(doc.RootElement.GetProperty("status").GetString() == "PASS", "Native oracle was not successful");
        int durationVectors = 0;
        foreach (var v in doc.RootElement.GetProperty("durationVectors").EnumerateArray())
        {
            var p = new NdsWildlifePoison(1, 0, 0, false); int calls = 0;
            int events = p.Advance(1d / 60, () => { calls++; return NdsHuntingRandom.ScaleRaw(Int(v, "durationRaw"), 50); });
            Check(events == 0 && calls == 1 && p.IsActive && p.DelayTicks == 0, "Activation state/RNG count");
            Check(p.ActiveTicks == Int(v, "firstActiveCounter") && p.DurationTicks == Int(v, "durationTicks"), "Original ARM duration vector " + durationVectors);
            durationVectors++;
        }
        Check(durationVectors == 206, "All 206 native duration/stream-choice vectors consumed");
        foreach (var timeline in doc.RootElement.GetProperty("timelines").EnumerateArray()) Timeline(timeline, false);
        Timeline(doc.RootElement.GetProperty("overlap"), true);

        var fraction = new NdsWildlifePoison(0, 179, 600, true);
        Check(fraction.Advance(.01, () => 0) == 0 && fraction.ActiveTicks == 179 && Near(fraction.TickCarry, .01), "Subtick time retained");
        Check(fraction.Advance(.01, () => 0) == 1 && fraction.ActiveTicks == 180 && Near(fraction.TickCarry, .02 - 1d / 60), "Fractional time combined into one damage tick");
        double before = fraction.TickCarry;
        foreach (double dt in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Check(fraction.Advance(dt, () => 49) == 0 && fraction.ActiveTicks == 180 && fraction.TickCarry == before, "Invalid/paused time must freeze state");
        Check(fraction.Schedule() && fraction.IsActive && fraction.ActiveTicks == 180 && fraction.DurationTicks == 600 && fraction.TickCarry == before, "Scheduling preserves active poison and fractional time");
        Check(!fraction.Schedule() && fraction.DelayTicks == 240, "Pending poison cannot be scheduled twice");
        fraction.Clear();
        Check(!fraction.IsActive && fraction.DelayTicks == 0 && fraction.ActiveTicks == 0 && fraction.DurationTicks == 0 && fraction.TickCarry == 0, "Clear removes every pending/active counter");
        var last = new NdsWildlifePoison(0, 719, 720, true);
        Check(last.Advance(1d / 60, () => 0) == 1 && last.IsActive && last.ActiveTicks == 720, "Last allowed duration tick can deal damage");
        Check(last.Advance(1d / 60, () => 0) == 0 && !last.IsActive && last.ActiveTicks == 0 && last.DurationTicks == 0, "Strict greater-than expiration skips damage");
        Invalid(() => new NdsWildlifePoison(-1, 0, 0, false), "Negative delay rejected");
        Invalid(() => new NdsWildlifePoison(0, -1, 0, false), "Negative active counter rejected");
        Invalid(() => new NdsWildlifePoison(0, 0, -1, false), "Negative duration rejected");
        Invalid(() => new NdsWildlifePoison(0, 0, 0, false, double.NaN), "NaN carry rejected");
        Invalid(() => new NdsWildlifePoison(0, 0, 0, false, 1d / 60), "Whole tick carry rejected");
        Invalid(() => new NdsWildlifePoison(1, 0, 0, false).Advance(1d / 60, () => 50), "Out-of-range duration draw rejected");
        Invalid(() => new NdsWildlifePoison().Advance(1, null), "Missing duration draw rejected");
        Console.WriteLine("PASS: " + checks + " assertions; " + durationVectors + " native duration vectors and " + nativeFrames + " original ARM frame snapshots.");
        Console.WriteLine("Scope: production poison counters/ordering and scaled duration helper. Agent HP/update order and hidden freeze require Unity integration checks.");
    }
}
