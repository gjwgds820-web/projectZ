using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Value 0 preserves snack kiosks from saves before the other services were added.
    public enum ZooKioskKind { Snack, Juice, Gift, Rest }

    [Serializable]
    public sealed class ZooKiosk
    {
        public Vector2Int cell;
        public ZooKioskKind kind;
        // Local to the selected hex. Older saves have no preferred shoulder.
        public Vector2 counterOffset, stopOffset;
        public int level = 1;
        public long orders, revenue;
        public const int BuildCost = 12;
        public static int UpgradeCost(int level) => level == 1 ? 35 : level == 2 ? 90 : 0;
        public static int Chance(int level) => 25 + 20 * (level - 1);
        public static int Price(int level) => level;
        public static int Cost(ZooKioskKind type) => type switch
        {
            ZooKioskKind.Snack => BuildCost,
            ZooKioskKind.Juice => 18,
            ZooKioskKind.Gift => 30,
            ZooKioskKind.Rest => 10,
            _ => -1
        };

        public static string NameOf(ZooKioskKind type, bool ko = true) => type switch
        {
            ZooKioskKind.Juice => ko ? "생과일 음료점" : "Juice bar",
            ZooKioskKind.Gift => ko ? "기념품 가게" : "Gift shop",
            ZooKioskKind.Rest => ko ? "그늘 쉼터" : "Shade pavilion",
            _ => ko ? "간식 매점" : "Snack kiosk"
        };
        public string Title => NameOf(kind);
        public static int Rate(ZooKioskKind type, int level) => Chance(level) + (type switch
        {
            ZooKioskKind.Juice => 10,
            ZooKioskKind.Gift => -10,
            ZooKioskKind.Rest => 20,
            _ => 0
        });
        public static int Price(ZooKioskKind type, int level) => type switch
        {
            ZooKioskKind.Rest => 0,
            ZooKioskKind.Juice => level + 1,
            ZooKioskKind.Gift => level * 3 + 2,
            _ => Price(level)
        };
        public int UnitPrice => Price(kind, level);
        public bool WillBuy(int roll) => roll >= 0 && roll < Rate(kind, level);
    }

    [Serializable]
    public sealed class ZooVisits
    {
        public int port = 1, ship = 1, issued, vipSeat;
        public long voyage = -1, admissions, vipAdmissions, ticketRevenue, setRevenue;
        public double elapsed;
        public List<ZooKiosk> kiosks = new List<ZooKiosk>();
        public long ShopRevenue
        {
            get
            {
                long total = 0;
                foreach (var kiosk in kiosks) total += kiosk.revenue;
                return total;
            }
        }
        public static int Capacity(int level) => level == 1 ? 4 : level == 2 ? 8 : 14;
        public static int UpgradeCost(int level) => level == 1 ? 40 : level == 2 ? 160 : 0;
        public bool IsVip(int seat) => vipSeat > 0 && vipSeat == seat;
        static bool AllowedSeat(int seat, int level) => seat == 0 ||
            seat > 0 && seat < Capacity(level) && seat % 4 == 3;

        public bool Valid()
        {
            if (port < 1 || port > 3 || ship < 1 || ship > port || voyage < -1 ||
                !AllowedSeat(vipSeat, ship) || vipAdmissions < 0 || vipAdmissions > admissions ||
                elapsed < 0 || double.IsNaN(elapsed) || double.IsInfinity(elapsed) ||
                issued < 0 || issued > Capacity(ship) || admissions < issued || ticketRevenue < 0 ||
                setRevenue < 0 || setRevenue > ticketRevenue || kiosks == null)
                return false;
            var cells = new HashSet<Vector2Int>();
            long total = 0;
            foreach (var k in kiosks)
            {
                if (k == null || ZooKiosk.Cost(k.kind) < 0 || k.level < 1 || k.level > 3 || k.orders < 0 ||
                    (k.kind == ZooKioskKind.Rest ? k.revenue != 0 : k.revenue < k.orders) ||
                    k.orders == 0 && k.revenue != 0 || k.revenue > long.MaxValue - total || !cells.Add(k.cell))
                    return false;
                total += k.revenue;
            }
            return true;
        }

        // Each voyage owns a contiguous manifest. Reloads resume at the first unissued ticket.
        public void Arrive(long trip, int level, int eventSeat = 0)
        {
            if (trip <= voyage || level < 1 || level > port || !AllowedSeat(eventSeat, level)) return;
            voyage = trip;
            issued = 0;
            ship = level;
            vipSeat = eventSeat;
        }
    }

    public sealed partial class ZooStore
    {
        bool Trade(int delta, Action apply, Action revert)
        {
            if (Data.NeedsLand) return false;
            long units = delta * 36000L;
            if (units < -Data.goldUnits || units > long.MaxValue - Data.goldUnits) return false;
            long previousTime = Data.settledAt;
            Data.goldUnits += units;
            apply();
            Data.Settle(Now);
            if (Save()) return true;
            revert();
            Data.settledAt = previousTime;
            Data.goldUnits -= units;
            return false;
        }

        public bool Issue(long trip, int start, int count, out int paid)
        {
            paid = 0;
            var v = Data.visits;
            if (trip < 0 || trip != v.voyage || start != v.issued || count < 1 ||
                count > ZooVisits.Capacity(v.ship) - start) return false;
            // The VIP always travels solo. Never apply a premium to an entire family.
            if (count > 1 && v.vipSeat > 0 && start <= v.vipSeat && v.vipSeat < start + count) return false;
            int vip = v.IsVip(start) ? 1 : 0;
            long price = (long)Data.TicketAt(Now) * (vip > 0 ? ZooVisitorRules.Current.vipMultiplier : count);
            if (price <= 0 || price > int.MaxValue) return false;
            int total = (int)price;
            if (v.ticketRevenue > long.MaxValue - total || v.admissions > long.MaxValue - count) return false;
            if (!Trade(total,
                () => { v.issued += count; v.admissions += count; v.vipAdmissions += vip; v.ticketRevenue += total; },
                () => { v.issued -= count; v.admissions -= count; v.vipAdmissions -= vip; v.ticketRevenue -= total; })) return false;
            paid = total;
            return true;
        }

        public string RenovatedOnLoad { get; private set; }

        public bool SellFeed(string habitatId, ZooAnimal target, out int paid, ZooSetPass pass = null)
        {
            paid = 0;
            if (target == null || !target.Exhibited || target.habitatId != habitatId ||
                !Data.animals.Contains(target) || !habitats.TryGetValue(habitatId, out var region) ||
                !Data.IsOpen(region) || Data.Management(Now).FeedLimit == 0) return false;
            long cost = (long)species.Rule(target.speciesId).FeedPrice * (pass?.Multiplier ?? 1);
            if (cost <= 0 || cost > int.MaxValue || Data.FeedRevenue > long.MaxValue - cost) return false;
            int price = (int)cost;
            int before = Data.care.Count;
            var c = Data.Care(habitatId);
            if (!Trade(price, () => { c.feedOrders++; c.feedRevenue += price; },
                () => { c.feedOrders--; c.feedRevenue -= price; }))
            {
                if (Data.care.Count > before) Data.care.RemoveAt(before);
                return false;
            }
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

        public bool Sell(ZooKiosk kiosk, int buyers = 1) => Sell(kiosk, buyers, null, out _);

        public bool Sell(ZooKiosk kiosk, int buyers, ZooSetPass pass, out int paid)
        {
            paid = 0;
            if (kiosk == null || !Data.visits.kiosks.Contains(kiosk) || buyers < 1 || buyers > 2) return false;
            if (pass != null && buyers > pass.guests) return false;
            long price = (long)kiosk.UnitPrice * buyers * (pass?.Multiplier ?? 1);
            if (price > int.MaxValue || kiosk.orders > long.MaxValue - buyers || Data.visits.ShopRevenue > long.MaxValue - price) return false;
            if (!Trade((int)price, () => { kiosk.orders += buyers; kiosk.revenue += price; },
                () => { kiosk.orders -= buyers; kiosk.revenue -= price; })) return false;
            paid = (int)price;
            return true;
        }
    }
}
