using System;
using System.Reflection;
using ProjectZ.MapEdit;
static class HuntingGunStandaloneValidation
{
    static int checks;
    static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }
    static readonly MethodInfo SpendMethod = typeof(HuntingGunKit).GetMethod("TrySpendCartridge", BindingFlags.Instance | BindingFlags.NonPublic);
    static HuntingGunFireState Spend(HuntingGunKit kit, double time) => (HuntingGunFireState)SpendMethod.Invoke(kit, new object[] { time });
    static int Main()
    {
        try
        {
            foreach (var id in HuntingGunKit.All)
            {
                var kit = new HuntingGunKit(2);
                Check(kit.Select(id) && kit.Selected == id, id + " selection");
                double interval = HuntingGunKit.CooldownTicks(id) / 60d;
                Check(Spend(kit, 10) == HuntingGunFireState.Fired && kit.Ammo == 1, id + " spends one cartridge");
                Check(Spend(kit, 10 + interval - .0001) == HuntingGunFireState.CoolingDown && kit.Ammo == 1, id + " rejects early retry without consumption");
                Check(Math.Abs(kit.CooldownRemaining(10) - interval) < .000001, id + " cooldown display");
                Check(Spend(kit, 10 + interval) == HuntingGunFireState.Fired && kit.Ammo == 0, id + " exact cooldown boundary");
                Check(Spend(kit, 100) == HuntingGunFireState.Empty && kit.Ammo == 0, id + " no negative stock");
            }
            foreach (var id in HuntingGunKit.All)
                for (int nativeClass = 0; nativeClass < 4; nativeClass++)
                    Check(HuntingGunKit.StopTicks(id, nativeClass) == (1 + (int)id % 2) * 60 * Math.Max(1, nativeClass),
                        id + " native stop class " + nativeClass);
            for (int nativeClass = 0; nativeClass < 4; nativeClass++)
                for (int coin = 0; coin < 2; coin++)
                    Check(HuntingGunKit.StatusApplies(nativeClass, coin) == (nativeClass <= 1 || nativeClass == 2 && coin == 0),
                        "Native status class " + nativeClass + " coin " + coin);
            Check(HuntingGunKit.PelletCount(HuntingGunId.ScatterAlpha) == 7 && HuntingGunKit.PelletCount(HuntingGunId.StunScatterBeta) == 7,
                "Native scatter loop center plus six jitter samples");
            var separate = new HuntingGunKit(3);
            Spend(separate, 0);
            separate.Select(HuntingGunId.RapidAlpha);
            Check(separate.Ammo == 3 && Spend(separate, 0) == HuntingGunFireState.Fired, "Inventory is independent per weapon");
            separate.Select(HuntingGunId.HandAlpha);
            Check(separate.Ammo == 2 && Spend(separate, .1) == HuntingGunFireState.CoolingDown, "Switching does not reset original cooldown");
            Check(!separate.Select((HuntingGunId)999) && separate.Selected == HuntingGunId.HandAlpha, "Invalid selection preserves equipment");
            Check(Spend(separate, double.NaN) == HuntingGunFireState.Unavailable && separate.Ammo == 2, "NaN rejected");
            Check(Spend(separate, double.PositiveInfinity) == HuntingGunFireState.Unavailable && separate.Ammo == 2, "Infinity rejected");
            separate.SetAmmo(HuntingGunId.HandAlpha, -1);
            Check(separate.Ammo == 0, "Negative configured ammunition clamps at zero");
            Check(new HuntingGunKit(-1).Ammo == 0, "Negative initial ammunition clamps at zero");
            Check(HuntingGunKit.CooldownTicks(HuntingGunId.HandAlpha) == 30, "Hand retry is 30 ticks");
            Check(HuntingGunKit.CooldownTicks(HuntingGunId.RapidAlpha) == 5, "Rapid retry is 5 ticks");
            Check(HuntingGunKit.CooldownTicks(HuntingGunId.ScatterAlpha) == 60, "Scatter retry is 60 ticks");
            Console.WriteLine("PASS: " + checks + " production gun inventory, cadence and native rule assertions.");
            Console.WriteLine("Scope: managed cartridge and native-rule formulas. Native effects were traced statically; Unity targeting/visuals were not executed.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
    }
}
