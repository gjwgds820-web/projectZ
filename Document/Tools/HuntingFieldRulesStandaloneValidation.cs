using System;
using ProjectZ.MapEdit;
static class HuntingFieldRulesStandaloneValidation
{
    static int checks;
    static void Check(bool ok, string label)
    { if (!ok) throw new Exception(label); checks++; }
    static int Main()
    {
        try
        {
            Check(Enum.GetValues(typeof(HuntingFieldItemKind)).Length == 22, "Native catalog has 22 kinds");
            int[] expectedRanges = {128,128,0,0,0,0,0,0,0,0,0,0,0,0,256,128,0,0,0,0,0,0};
            for (int id = 0; id < expectedRanges.Length; id++)
                Check(HuntingFieldGear.FoodRadiusUnits((HuntingFieldItemKind)id) == expectedRanges[id], "Native food range " + id);
            Check(HuntingFieldGear.FoodRadiusUnits((HuntingFieldItemKind)999) == 0, "Unknown items have no food range");
            Check(HuntingFieldGear.NativeFoodCapacity == 10, "Native food pool has10 slots");
            Check(HuntingFieldGear.NativeMineTriggerTicks == 2, "Mine contact advances two controller updates before broadcasting damage");
            foreach (var kind in new[] {HuntingFieldItemKind.NormalMine, HuntingFieldItemKind.HugeMine})
                Check(HuntingFieldGear.PlacementCapacity(kind) == 10 && HuntingFieldGear.PersistsUntilConsumed(kind), "Native mine capacity and persistence " + kind);
            foreach (var kind in new[] {HuntingFieldItemKind.CaptureTrap, HuntingFieldItemKind.DigiPrison})
                Check(HuntingFieldGear.PlacementCapacity(kind) == 1 && HuntingFieldGear.PersistsUntilConsumed(kind), "Single persistent capture controller " + kind);

            foreach (HuntingFieldItemKind kind in Enum.GetValues(typeof(HuntingFieldItemKind)))
            {
                bool food = kind is HuntingFieldItemKind.Meat or HuntingFieldItemKind.LargeMeat
                    or HuntingFieldItemKind.PoisonMeat or HuntingFieldItemKind.ParalysisMeat;
                Check(HuntingFieldGear.FoodPortions(kind) == (kind == HuntingFieldItemKind.LargeMeat ? 32 : food ? 16 : 0),
                    "Native food portions " + kind);
                Check(food ? float.IsPositiveInfinity(HuntingFieldGear.FoodLifetimeSeconds(kind))
                    : HuntingFieldGear.FoodLifetimeSeconds(kind) == 0, "Food lifetime is consumption-based " + kind);
            }

            for (int resistance = 0; resistance < 4; resistance++)
            {
                int accepted = 0;
                for (int roll = 0; roll < 100; roll++)
                {
                    bool expected = resistance < 2 && roll < 70;
                    bool actual = HuntingFieldGear.FlashApplies(resistance, roll);
                    Check(actual == expected, "Flash resistance/roll boundary " + resistance + "/" + roll);
                    if (actual) accepted++;
                }
                Check(accepted == (resistance < 2 ? 70 : 0), "Flash table frequency class " + resistance);
            }
            Check(!HuntingFieldGear.FlashApplies(-1, 0) && !HuntingFieldGear.FlashApplies(4, 0)
                && !HuntingFieldGear.FlashApplies(1, -1) && !HuntingFieldGear.FlashApplies(1, 100), "Invalid flash inputs cannot pass");
            foreach (HuntingFieldItemKind kind in Enum.GetValues(typeof(HuntingFieldItemKind)))
            {
                int radius = kind == HuntingFieldItemKind.FlashBomb ? 256
                    : kind is HuntingFieldItemKind.BlastTrap or HuntingFieldItemKind.SleepTrap or HuntingFieldItemKind.StunTrap ? 96 : 0;
                Check(HuntingFieldGear.BombRadiusUnits(kind) == radius, "Native event radius " + kind);
                foreach (float scale in new[] {.01f, .1f, 1f})
                {
                    float edge = radius * scale;
                    Check(!HuntingFieldGear.InsideBombRadius(kind, edge * edge, scale), "Exclusive radius edge " + kind);
                    if (radius > 0)
                    {
                        Check(HuntingFieldGear.InsideBombRadius(kind, (edge - .001f) * (edge - .001f), scale), "Inside radius " + kind);
                        Check(!HuntingFieldGear.InsideBombRadius(kind, (edge + .001f) * (edge + .001f), scale), "Outside radius " + kind);
                    }
                }
            }
            Check(!HuntingFieldGear.InsideBombRadius(HuntingFieldItemKind.FlashBomb, float.NaN, 1)
                && !HuntingFieldGear.InsideBombRadius(HuntingFieldItemKind.FlashBomb, 0, float.PositiveInfinity)
                && !HuntingFieldGear.InsideBombRadius(HuntingFieldItemKind.FlashBomb, -1, 1), "Invalid radius inputs rejected");
            foreach (var kind in new[] {HuntingFieldItemKind.NormalMine, HuntingFieldItemKind.HugeMine, HuntingFieldItemKind.CaptureTrap, HuntingFieldItemKind.DigiPrison})
            {
                int x = kind == HuntingFieldItemKind.DigiPrison ? 28 : 16;
                int y = kind == HuntingFieldItemKind.NormalMine ? 8 : kind == HuntingFieldItemKind.DigiPrison ? 16 : 12;
                Check(HuntingFieldGear.InsideNativeContact(kind, x - .01f, y - .01f, 1), "Native sprite rectangle inside " + kind);
                Check(!HuntingFieldGear.InsideNativeContact(kind, x, 0, 1)
                    && !HuntingFieldGear.InsideNativeContact(kind, 0, y, 1)
                    && !HuntingFieldGear.InsideNativeContact(kind, -x, 0, 1)
                    && !HuntingFieldGear.InsideNativeContact(kind, 0, -y, 1), "Native sprite contact excludes all four edges " + kind);
            }
            float[] health = { 0, 1, 90, 99, 100, 199, 200, 240, 1000 };
            foreach (HuntingFieldItemKind kind in Enum.GetValues(typeof(HuntingFieldItemKind)))
                for (int resistance = 0; resistance < 4; resistance++)
                    foreach (var hp in health)
                    {
                        int column = Math.Max(0, resistance - 1);
                        int percent = kind switch
                        {
                            HuntingFieldItemKind.BlastTrap or HuntingFieldItemKind.SleepTrap
                                or HuntingFieldItemKind.StunTrap => new[] {40,20,10}[column],
                            HuntingFieldItemKind.NormalMine => new[] {50,30,10}[column],
                            HuntingFieldItemKind.HugeMine => new[] {70,40,10}[column],
                            HuntingFieldItemKind.SparkAlpha or HuntingFieldItemKind.SparkBeta => new[] {20,10,0}[column],
                            _ => 0
                        };
                        float expected = (int)(hp / 100) * percent;
                        Check(HuntingFieldGear.NativeDamage(kind, hp, resistance) == expected,
                            "Native integer damage " + kind + " HP " + hp + " class " + resistance);
                    }
            Check(HuntingFieldGear.NativeDamage(HuntingFieldItemKind.BlastTrap, float.NaN, 1) == 0
                && HuntingFieldGear.NativeDamage(HuntingFieldItemKind.BlastTrap, float.PositiveInfinity, 1) == 0,
                "Non-finite HP cannot produce field damage");
            Console.WriteLine("PASS: " + checks + " production field catalog/range/flash/damage assertions.");
            Console.WriteLine("Scope: pure rules against statically traced tables, not Unity trigger/state/physics or native full-game execution.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
    }
}
