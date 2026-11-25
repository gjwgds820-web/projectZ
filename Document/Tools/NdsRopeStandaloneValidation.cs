// Compiled together with the unmodified production NdsRopeRules.cs.
// No Unity substitute types and no copied rope arithmetic are used here.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ProjectZ.MapEdit;

internal static class NdsRopeStandaloneValidation
{
    public sealed class Oracle
    {
        public StateCase[] cases { get; set; }
        public DamageCase[] damageCases { get; set; }
    }
    public sealed class StateCase
    {
        public int maximum { get; set; }
        public int capacity { get; set; }
        public int remaining { get; set; }
        public int state { get; set; }
        public int dx { get; set; }
        public int dy { get; set; }
        public int resistanceType { get; set; }
        public int bracing { get; set; }
        public int damageRate { get; set; }
        public int damageCarry { get; set; }
        public int expectedRemaining { get; set; }
        public int expectedCapacity { get; set; }
        public int expectedCarry { get; set; }
        public int expectedDamage { get; set; }
        public int expectedState { get; set; }
    }
    public sealed class DamageCase
    {
        public int grade { get; set; }
        public int stage { get; set; }
        public int rank { get; set; }
        public int hp { get; set; }
        public int expectedRate { get; set; }
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length != 3) throw new ArgumentException("Expected oracle JSON, production rope source and production timeline source paths.");
            Console.WriteLine("UTC: " + DateTime.UtcNow.ToString("O"));
            Console.WriteLine("Production source: " + Path.GetFullPath(args[1]));
            Console.WriteLine("Production SHA-256: " + Hash(args[1]));
            Console.WriteLine("Saved ARM oracle: " + Path.GetFullPath(args[0]));
            Console.WriteLine("Oracle SHA-256: " + Hash(args[0]));
            Console.WriteLine("Production timeline: " + Path.GetFullPath(args[2]));
            Console.WriteLine("Timeline SHA-256: " + Hash(args[2]));
            var data = JsonSerializer.Deserialize<Oracle>(File.ReadAllText(args[0]));
            Require(data != null && data.cases != null && data.cases.Length == 1800 &&
                data.damageCases != null && data.damageCases.Length == 360, "Oracle must contain exactly 1800 state and 360 damage-rate cases.");

            int highDamage = 0;
            for (int i = 0; i < data.cases.Length; i++)
            {
                var c = data.cases[i];
                var coordinate = From(c);
                var world = From(c);
                int coordinateDamage = coordinate.Step(c.dx, c.dy, c.resistanceType, c.bracing != 0);
                int worldDamage = world.StepAtWorldDistance(NdsRopeRules.SquaredLength(c.dx, c.dy), c.resistanceType, c.bracing != 0);
                AssertExpected(coordinate, coordinateDamage, c, "Step", i);
                AssertExpected(world, worldDamage, c, "StepAtWorldDistance", i);
                if (c.expectedDamage > 1) highDamage++;
            }
            Console.WriteLine("PASS: 1800 production Step cases match saved native ARM outputs (damage, remaining, capacity, carry, phase).");
            Console.WriteLine("PASS: 1800 production StepAtWorldDistance cases match the same saved native ARM outputs.");
            Console.WriteLine("Coverage: " + highDamage + " oracle cases produce damage > 1, exercising native single-unit Q12 carry subtraction.");

            for (int i = 0; i < data.damageCases.Length; i++)
            {
                var c = data.damageCases[i];
                int actual = NdsRopeRules.DamageRate((NdsRopeGrade)c.grade, (NdsCaptureStage)c.stage, c.rank, c.hp);
                Require(actual == c.expectedRate, "DamageRate case " + i + ": expected " + c.expectedRate + ", actual " + actual);
            }
            Console.WriteLine("PASS: 360 production DamageRate initializations match saved native ARM outputs.");

            int[] distances = { 39, 40, 80, 160, 161 };
            int[] lifetimes = { -1, 292, 195, 195, 1 };
            for (int i = 0; i < distances.Length; i++)
            {
                foreach (bool world in new[] { false, true })
                {
                    var s = new NdsRopeState(NdsRopeGrade.DigiAlpha, 0);
                    int ticks = 0;
                    while (!s.IsBroken && ticks < 1200)
                    {
                        int x = distances[i] * 4096;
                        if (world) s.StepAtWorldDistance(NdsRopeRules.SquaredLength(x, 0), 1, false);
                        else s.Step(x, 0, 1, false);
                        ticks++;
                    }
                    Require((s.IsBroken ? ticks : -1) == lifetimes[i], "Sustained lifetime mismatch at " + distances[i] + "px, world=" + world);
                }
            }
            Console.WriteLine("PASS: 10 sustained boundary traces (5 distances through both production entry points).");

            for (int grade = 0; grade < 12; grade++)
                Require(NdsRopeRules.Maximum((NdsRopeGrade)grade) == new[] { 360, 720, 1020 }[grade % 3], "Grade capacity " + grade);
            Console.WriteLine("PASS: 12 grade capacity initializations.");

            // This is an entry-point regression check, not additional independent ARM evidence.
            // Mixed distance/brace/resistance input preserves accumulated state over many ticks.
            var random = new Random(20261125);
            int sequenceTicks = 0;
            for (int grade = 0; grade < 12; grade++)
            {
                var a = new NdsRopeState((NdsRopeGrade)grade, 17067);
                var b = new NdsRopeState((NdsRopeGrade)grade, 17067);
                for (int tick = 0; tick < 1000; tick++)
                {
                    if (a.IsBroken)
                    {
                        a = new NdsRopeState((NdsRopeGrade)grade, 17067);
                        b = new NdsRopeState((NdsRopeGrade)grade, 17067);
                    }
                    int x = random.Next(-110 * 4096, 110 * 4096);
                    int y = random.Next(-110 * 4096, 110 * 4096);
                    int resistance = random.Next(3);
                    bool brace = random.Next(2) == 1;
                    int da = a.Step(x, y, resistance, brace);
                    int db = b.StepAtWorldDistance(NdsRopeRules.SquaredLength(x, y), resistance, brace);
                    Require(da == db && a.remaining == b.remaining && a.capacity == b.capacity &&
                        a.damageCarry == b.damageCarry && a.phase == b.phase,
                        "Entry-point sequence mismatch grade=" + grade + ", tick=" + tick);
                    sequenceTicks++;
                }
            }
            Console.WriteLine("PASS: " + sequenceTicks + " additional stateful entry-point agreement ticks (not extra native oracle cases).");
            ValidateTimeline();
            Console.WriteLine("RESULT: PASS. No Unity Editor, scene, input, physics, animation or full NDS emulator was executed.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("RESULT: FAIL. " + error.Message);
            return 1;
        }
    }

    static NdsRopeState From(StateCase c) => new NdsRopeState(NdsRopeGrade.DigiAlpha, c.damageRate)
    {
        maximum = c.maximum, capacity = c.capacity, remaining = c.remaining,
        phase = (NdsRopePhase)c.state, damageCarry = c.damageCarry
    };
    static void AssertExpected(NdsRopeState s, int damage, StateCase c, string path, int index)
    {
        Require(damage == c.expectedDamage && s.remaining == c.expectedRemaining &&
            s.capacity == c.expectedCapacity && s.damageCarry == c.expectedCarry && (int)s.phase == c.expectedState,
            path + " oracle case " + index + ": expected damage/remaining/capacity/carry/phase=" +
            c.expectedDamage + "/" + c.expectedRemaining + "/" + c.expectedCapacity + "/" + c.expectedCarry + "/" + c.expectedState +
            ", actual=" + damage + "/" + s.remaining + "/" + s.capacity + "/" + s.damageCarry + "/" + (int)s.phase);
    }
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    static void ValidateTimeline()
    {
        int checks = 0;
        void Check(bool ok, string label) { Require(ok, "Timeline: " + label); checks++; }
        bool Near(double a, double b) => Math.Abs(a - b) < 1e-7;
        foreach (var row in new[] { (0d, 8d), (6d, 14d), (8d, 16d), (12d, 20d), (14d, 22d), (15d, 22d), (21.5d, 22d) })
            Check(Near(HuntingSessionTimeline.DeadlineFor(row.Item1), row.Item2), "Native departure/deadline boundary " + row.Item1);
        Check(Near(HuntingSessionTimeline.DeadlineFor(8.008d), 16d), "Native deadline uses whole departure minutes.");

        var t = new HuntingSessionTimeline();
        Check(t.Phase == HuntingSessionPhase.Preparing && t.Advance(100, 600) == 0, "preparation consumes no time");
        Check(!t.End(HuntingEndReason.Returned), "unstarted return rejected");
        foreach (double hour in new[] { -1d, 22d, 23.9d, double.NaN, double.PositiveInfinity })
            Check(!t.Start(hour, 22), "invalid departure rejected: " + hour);
        Check(!HuntingSessionTimeline.CanDepart(1, 25) && !HuntingSessionTimeline.CanDepart(0, double.NaN), "invalid closing hour rejected");
        Check(t.Start(12, 22) && Near(t.RemainingMinutes, 480), "native eight-hour noon-to20 period starts");
        Check(!t.Start(13, 22), "second start cannot reset clock");
        Check(Near(t.Advance(25, 600), 25) && Near(t.CurrentHour, 13) && Near(t.RemainingMinutes, 420), "600-second day conversion");
        foreach (double delta in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Check(t.Advance(delta, 600) == 0 && Near(t.CurrentHour, 13), "invalid delta ignored: " + delta);
        Check(t.Advance(1, 0) == 0 && t.Advance(1, double.NaN) == 0, "invalid day duration ignored");
        Check(Near(t.Advance(1000, 600), 175) && Near(t.CurrentHour, 20), "long frame clamps to deadline");
        Check(t.Phase == HuntingSessionPhase.Finished && t.EndReason == HuntingEndReason.Deadline && t.RemainingMinutes == 0, "deadline ends session");
        Check(!t.End(HuntingEndReason.Returned) && t.Advance(1, 600) == 0 && t.EndReason == HuntingEndReason.Deadline, "finished state is stable");
        var manual = new HuntingSessionTimeline();
        Check(manual.Start(8, 22), "manual-return fixture starts");
        manual.Advance(12.5, 600);
        Check(manual.End(HuntingEndReason.Returned) && Near(manual.CurrentHour, 8.5) && Near(manual.RemainingMinutes, 450), "manual return preserves actual time");
        foreach (int fps in new[] { 30, 60, 120, 144 })
        {
            var trace = new HuntingSessionTimeline(); trace.Start(12, 22);
            int frames = 0;
            while (trace.Phase == HuntingSessionPhase.Hunting && frames <= 210 * fps)
            { trace.Advance(1d / fps, 600); frames++; }
            Check(trace.EndReason == HuntingEndReason.Deadline && Near(trace.CurrentHour, 20) &&
                Math.Abs(frames / (double)fps - 200) <= 1d / fps + 1e-6, fps + " FPS deadline conversion");
        }
        var midnight = new HuntingSessionTimeline(); midnight.Start(23.5, 24); midnight.Advance(100, 600);
        Check(midnight.CurrentHour == 24 && midnight.RemainingMinutes == 0, "configured midnight clamp");
        Console.WriteLine("PASS: " + checks + " production session-timeline checks, including 30/60/120/144 FPS.");
        Console.WriteLine("Timeline: native deadline statically verified at YDIK 0x0211A238; scene integration and persistent storage were not executed by this suite.");
    }
    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
