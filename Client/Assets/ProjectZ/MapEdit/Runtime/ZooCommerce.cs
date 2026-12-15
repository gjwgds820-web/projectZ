using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooKiosk
    {
        public Vector2Int cell;
        public int level = 1;
        public long orders, revenue;
        public const int BuildCost = 12;
        public static int UpgradeCost(int level) => level == 1 ? 35 : level == 2 ? 90 : 0;
        public static int Chance(int level) => 25 + 20 * (level - 1);
        public static int Price(int level) => level;
        public bool WillBuy(int roll) => roll >= 0 && roll < Chance(level);
    }

    [Serializable]
    public sealed class ZooVisits
    {
        public int port = 1, ship = 1, issued;
        public long voyage = -1, admissions, ticketRevenue;
        public double elapsed;
        public List<ZooKiosk> kiosks = new List<ZooKiosk>();
        public long ShopRevenue => kiosks.Sum(k => k.revenue);
        public static int Capacity(int level) => level == 1 ? 4 : level == 2 ? 8 : 14;
        public static int UpgradeCost(int level) => level == 1 ? 40 : level == 2 ? 160 : 0;

        public bool Valid()
        {
            return port >= 1 && port <= 3 && ship >= 1 && ship <= port && voyage >= -1 &&
                elapsed >= 0 && !double.IsInfinity(elapsed) && issued >= 0 && issued <= Capacity(ship) &&
                admissions >= issued && ticketRevenue >= 0 && kiosks != null &&
                kiosks.All(k => k != null && k.level >= 1 && k.level <= 3 && k.orders >= 0 && k.revenue >= 0) &&
                kiosks.Select(k => k.cell).Distinct().Count() == kiosks.Count;
        }

        // Each voyage owns a contiguous manifest. Reloads resume at the first unissued ticket.
        public void Arrive(long trip, int level)
        {
            if (trip <= voyage || level < 1 || level > port) return;
            voyage = trip;
            issued = 0;
            ship = level;
        }
    }

    public sealed partial class ZooStore
    {
        bool Trade(int delta, Action apply, Action revert)
        {
            long units = delta * 36000L;
            if (units < -Data.goldUnits || units > long.MaxValue - Data.goldUnits) return false;
            Data.goldUnits += units;
            apply();
            if (Save()) return true;
            revert();
            Data.goldUnits -= units;
            return false;
        }

        public bool Issue(long trip, int start, int count, out int paid)
        {
            paid = 0;
            var v = Data.visits;
            if (trip < 0 || trip != v.voyage || start != v.issued || count < 1 ||
                count > ZooVisits.Capacity(v.ship) - start) return false;
            int total = checked(Data.Ticket * count);
            if (!Trade(total,
                () => { v.issued += count; v.admissions += count; v.ticketRevenue += total; },
                () => { v.issued -= count; v.admissions -= count; v.ticketRevenue -= total; })) return false;
            paid = total;
            return true;
        }

        public bool UpgradePort()
        {
            var v = Data.visits;
            int cost = ZooVisits.UpgradeCost(v.port);
            return cost > 0 && Trade(-cost, () => v.port++, () => v.port--);
        }

        public bool BuildKiosk(ZooWalkways roads, Vector2Int cell)
        {
            var all = Data.visits.kiosks;
            if (!roads.CanBuild(cell) || all.Any(k => k.cell == cell ||
                (roads.KioskPosition(k.cell) - roads.KioskPosition(cell)).sqrMagnitude < 5)) return false;
            var kiosk = new ZooKiosk { cell = cell };
            return Trade(-ZooKiosk.BuildCost, () => all.Add(kiosk), () => all.Remove(kiosk));
        }

        public bool UpgradeKiosk(ZooKiosk kiosk)
        {
            if (!Data.visits.kiosks.Contains(kiosk)) return false;
            int cost = ZooKiosk.UpgradeCost(kiosk.level);
            return cost > 0 && Trade(-cost, () => kiosk.level++, () => kiosk.level--);
        }

        public bool Sell(ZooKiosk kiosk, int buyers = 1)
        {
            if (!Data.visits.kiosks.Contains(kiosk) || buyers < 1 || buyers > 2) return false;
            int price = ZooKiosk.Price(kiosk.level) * buyers;
            return Trade(price, () => { kiosk.orders += buyers; kiosk.revenue += price; },
                () => { kiosk.orders -= buyers; kiosk.revenue -= price; });
        }
    }
}
