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
            int total = checked(Data.TicketAt(Now) * count);
            if (v.ticketRevenue > long.MaxValue - total || v.admissions > long.MaxValue - count) return false;
            if (!Trade(total,
                () => { v.issued += count; v.admissions += count; v.ticketRevenue += total; },
                () => { v.issued -= count; v.admissions -= count; v.ticketRevenue -= total; })) return false;
            paid = total;
            return true;
        }

        public string RenovatedOnLoad { get; private set; }

        public bool SellFeed(string habitatId, ZooAnimal target, out int paid)
        {
            paid = 0;
            if (target == null || !target.Exhibited || target.habitatId != habitatId ||
                !Data.animals.Contains(target) || !habitats.TryGetValue(habitatId, out var region) ||
                !Data.IsOpen(region) || Data.Management(Now).FeedLimit == 0) return false;
            int price = species.Rule(target.speciesId).FeedPrice;
            if (Data.FeedRevenue > long.MaxValue - price) return false;
            var c = Data.Care(habitatId);
            if (!Trade(price, () => { c.feedOrders++; c.feedRevenue += price; },
                () => { c.feedOrders--; c.feedRevenue -= price; })) return false;
            paid = price;
            return true;
        }

        internal bool Renovate(ZooCare care)
        {
            int cost = care.RenovationCost;
            if (cost <= 0 || Data.HasRenovation || !Data.care.Contains(care) || Data.Gold < cost) return false;
            long started = Now;
            if (started > long.MaxValue - care.RenovationSeconds) return false;
            long previous = Data.settledAt;
            // Charge on booking. The existing design stays live until completion.
            return Trade(-cost, () =>
            {
                Data.Settle(started);
                Data.renovationHabitat = care.habitatId;
                Data.renovationStarted = started;
                Data.renovationUntil = started + care.RenovationSeconds;
            }, () =>
            {
                Data.settledAt = previous;
                Data.renovationHabitat = "";
                Data.renovationStarted = Data.renovationUntil = 0;
            });
        }

        public bool CompleteRenovation(out string habitatId)
        {
            habitatId = null;
            if (!Data.HasRenovation) return true;
            long now = Now;
            if (Data.RenovationRemaining(now) > 0) return true;
            var care = Data.Care(Data.renovationHabitat);
            long start = Data.renovationStarted, finish = Data.renovationUntil;
            Data.Settle(now);
            care.exhibitUpgrades++;
            Data.renovationHabitat = "";
            Data.renovationStarted = Data.renovationUntil = 0;
            if (Save())
            {
                habitatId = care.habitatId;
                return true;
            }
            // Keep the paid job due for a retry, without releasing the crew.
            care.exhibitUpgrades--;
            Data.renovationHabitat = care.habitatId;
            Data.renovationStarted = start;
            Data.renovationUntil = finish;
            return false;
        }

        public bool UpgradePort()
        {
            var v = Data.visits;
            int cost = ZooVisits.UpgradeCost(v.port);
            return cost > 0 && Trade(-cost, () => v.port++, () => v.port--);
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
