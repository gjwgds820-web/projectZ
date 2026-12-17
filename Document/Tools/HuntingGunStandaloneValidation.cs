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
            var privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            var bag = (HuntingInventory)typeof(HuntingInventory).GetMethod("Starter", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            bool writable = false;
            int saves = 0;
            typeof(HuntingInventory).GetField("persist", privateInstance).SetValue(bag, (Func<bool>)(() => { saves++; return writable; }));
            var owned = new HuntingGunKit(0);
            typeof(HuntingGunKit).GetMethod("BindInventory", privateInstance).Invoke(owned, new object[] { bag });
            int before = owned.Ammo;
            Check(before > 0 && Spend(owned, 1) == HuntingGunFireState.Unavailable && saves == 1 &&
                owned.Ammo == before && owned.CooldownRemaining(1) == 0, "A failed save spends neither ammo nor cooldown");
            writable = true;
            Check(Spend(owned, 1.01) == HuntingGunFireState.Fired && saves == 2 && owned.Ammo == before - 1,
                "Immediate retry after a failed save spends exactly one cartridge");
            Check(Spend(owned, 1.02) == HuntingGunFireState.CoolingDown && saves == 2 && owned.Ammo == before - 1,
                "Retry starts the usual shared cooldown only on success");

            foreach (var id in HuntingGunKit.All)
            {
                var kit = new HuntingGunKit(2);
                Check(kit.Select(id) && kit.Selected == id, id + " selection");
                double interval = HuntingGunKit.RetryIntervalTicks(id) / 60d;
                Check(Spend(kit, 10) == HuntingGunFireState.Fired && kit.Ammo == 1, id + " spends one cartridge");
                Check(Spend(kit, 10 + interval - .0001) == HuntingGunFireState.CoolingDown && kit.Ammo == 1, id + " rejects early retry without consumption");
                Check(Math.Abs(kit.CooldownRemaining(10) - interval) < .000001, id + " cooldown display");
                Check(Spend(kit, 10 + HuntingGunKit.CooldownTicks(id) / 60d) == HuntingGunFireState.CoolingDown, id + " decrement-to-zero still returns");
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
            Check(separate.Ammo == 3 && Spend(separate, 0) == HuntingGunFireState.CoolingDown, "Separate stock does not bypass shared cooldown");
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
            Check(HuntingGunKit.CooldownTicks(HuntingGunId.ScatterAlpha) == 60, "Scatter retry counter is 60 ticks");
            Check(HuntingGunKit.RetryIntervalTicks(HuntingGunId.HandAlpha) == 31
                && HuntingGunKit.RetryIntervalTicks(HuntingGunId.RapidAlpha) == 6
                && HuntingGunKit.RetryIntervalTicks(HuntingGunId.ScatterAlpha) == 61,
                "The next handler call fires after 30/5/60 decrement-and-return calls");
            foreach (var from in HuntingGunKit.All)
                foreach (var to in HuntingGunKit.All)
                {
                    var switched = new HuntingGunKit(3);
                    switched.Select(from); Spend(switched, 5); switched.Select(to);
                    int expectedAmmo = from == to ? 2 : 3;
                    Check(Spend(switched, 5) == HuntingGunFireState.CoolingDown && switched.Ammo == expectedAmmo,
                        from + " to " + to + " keeps shared gate and selected stock");
                    double retry = 5 + HuntingGunKit.RetryIntervalTicks(from) / 60d;
                    Check(Spend(switched, retry - 1d / 60) == HuntingGunFireState.CoolingDown,
                        from + " to " + to + " cannot fire on decrement-to-zero update");
                    Check(Spend(switched, retry) == HuntingGunFireState.Fired && switched.Ammo == expectedAmmo - 1,
                        from + " to " + to + " fires after original weapon delay");
                }
            // An independent integer reference follows the original counter branches.
            // These are traced-reference checks, not ARM-emulator execution.
            foreach (var id in HuntingGunKit.All)
            {
                var held = new HuntingGunKit(3); held.Select(id);
                int counter = 0, ammo = 3;
                for (int tick = 0; tick < 200; tick++)
                {
                    HuntingGunFireState expected;
                    if (counter > 0) { counter--; expected = HuntingGunFireState.CoolingDown; }
                    else
                    {
                        counter = HuntingGunKit.CooldownTicks(id);
                        expected = ammo == 0 ? HuntingGunFireState.Empty : HuntingGunFireState.Fired;
                        if (ammo > 0) ammo--;
                    }
                    Check(Spend(held, 20 + tick / 60d) == expected && held.Ammo == ammo,
                        id + " held input integer-counter trace tick " + tick);
                }
            }
            var empty = new HuntingGunKit(0);
            Check(Spend(empty, 0) == HuntingGunFireState.Empty, "Empty cartridge starts a native retry attempt");
            empty.SetAmmo(HuntingGunId.RapidAlpha, 1); empty.Select(HuntingGunId.RapidAlpha);
            Check(Spend(empty, .5) == HuntingGunFireState.CoolingDown && empty.Ammo == 1,
                "Empty attempt shares cooldown with a newly selected loaded weapon");
            Check(Spend(empty, 31d / 60) == HuntingGunFireState.Fired && empty.Ammo == 0,
                "Empty attempt delay expires at its original family boundary");
            Console.WriteLine("PASS: " + checks + " production gun inventory, cadence and native rule assertions.");
            Console.WriteLine("Scope: managed cartridge and native-rule formulas. Native effects were traced statically; Unity targeting/visuals were not executed.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
    }
}
