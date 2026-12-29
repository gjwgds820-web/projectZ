using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Persisted alongside the sales counters, separately from spendable gold.
    // A save from before hunt settlements deserializes to an empty receipt.
    [Serializable]
    public struct ZooHuntProceeds
    {
        public long Admissions, Tickets, Shops, Feed, Commission;
        public long Net => Total - Commission;
        [NonSerialized] public long ShelterPayment;
        public long Total => Tickets + Shops + Feed;

        internal bool Valid(ZooState data, long feedRevenue)
        {
            if (Admissions < 0 || Tickets < Admissions || Shops < 0 || Feed < 0 || Commission < 0 || Commission > Total) return false;
            if (Tickets == 0 && Shops == 0 && Feed == 0) return true;
            long capacity = (long.MaxValue - data.goldUnits) / 36000;
            return Tickets <= capacity && Shops <= capacity - Tickets && Feed <= capacity - Tickets - Shops &&
                data.visits != null && Admissions <= data.visits.admissions && Tickets <= data.visits.ticketRevenue &&
                Shops <= data.visits.ShopRevenue && Feed <= feedRevenue;
        }
    }

    // Value 0 preserves snack kiosks from saves before the other services were added.
    public enum ZooKioskKind { Snack, Juice, Gift, Rest }

    [Serializable]
    public sealed partial class ZooKiosk
    {
        public Vector2Int cell;
        public ZooKioskKind kind;
        // Local to the selected hex. Older saves have no preferred shoulder.
        public Vector2 counterOffset, stopOffset;
        public int level = 1;
        public long orders, revenue;
        public const int BuildCost = 100;
        public static int UpgradeCost(int level) => level == 1 ? 35 : level == 2 ? 90 : 0;
        public static int Chance(int level) => 5 + 3 * (level - 1);
        public static int Price(int level) => Price(ZooKioskKind.Snack, level);
        public static int Cost(ZooKioskKind type) => type switch
        {
            ZooKioskKind.Snack => BuildCost,
            ZooKioskKind.Juice => BuildCost,
            ZooKioskKind.Gift => BuildCost,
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
        public static int Rate(ZooKioskKind type, int level) =>
            type == ZooKioskKind.Rest ? 45 + 20 * (level - 1) : Chance(level);
        public static int Price(ZooKioskKind type, int level) => ProductPrice(type, 0, level);
        public int UnitPrice => SalePrice(0);
        public bool WillBuy(int roll) => roll >= 0 && roll < Rate(kind, level);
    }

    [Serializable]
    public sealed class ZooVisits
    {
        // The offline simulation changes only the itinerary and aggregate counters
        // on this copy. Service records are posted separately at commit.
        public ZooOperations ops = new();
        internal ZooVisits CopyTraffic()
        {
            var copy = (ZooVisits)MemberwiseClone();
            copy.ops = ops.Copy();
            return copy;
        }
        internal void RestoreTraffic(ZooVisits v)
        {
            ops = v.ops;
            playSeconds = v.playSeconds;
            pendingOpening = v.pendingOpening;
            sailingWhileAway = v.sailingWhileAway;
            elapsed = v.elapsed;
            voyage = v.voyage;
            ship = v.ship;
            issued = v.issued;
            vipSeat = v.vipSeat;
            emptySeats = v.emptySeats;
            admissions = v.admissions;
            vipAdmissions = v.vipAdmissions;
            ticketRevenue = v.ticketRevenue;
            setRevenue = v.setRevenue;
        }
        // Simulation ticks are shared by park services, staff, animals and construction.
        // The first day starts at 09:00. Both scenes share the same active-play clock.
        public const int Opens = 9 * 60, Closes = 20 * 60, MinutesPerDay = 24 * 60;
        public const int SecondsPerMinute = HuntingSessionTimeline.SecondsPerMinute;
        public const int SecondsPerHour = 60 * SecondsPerMinute;
        public const int SecondsPerDay = SecondsPerMinute * MinutesPerDay;
        public double playSeconds;
        public bool pendingOpening;
        public double sailingWhileAway;
        public double TotalMinutes => Opens + playSeconds / SecondsPerMinute;
        public int DayNumber => 1 + (int)(TotalMinutes / MinutesPerDay);
        // A kiosk's billing day starts at opening (09:00), not calendar midnight.
        public int KioskDay => 1 + (int)(playSeconds / SecondsPerDay);
        public int MinuteOfDay => (int)(TotalMinutes % MinutesPerDay);
        public static bool IsOpen(int minute) => minute >= Opens && minute < Closes;
        public bool OpenNow => IsOpen(MinuteOfDay);
        public void AdvanceClock(double seconds)
        {
            if (!(seconds > 0 && playSeconds + seconds < (int.MaxValue - 1d) * SecondsPerDay)) return;
            // A hunt can cross 09:00 with ZooMain unloaded. Retire the old manifest once on return.
            if ((int)((playSeconds + seconds) / SecondsPerDay) > (int)(playSeconds / SecondsPerDay))
                pendingOpening = true;
            playSeconds += seconds;
        }

        // Standalone field previews have no running park or guest graph.
        // Normal trips keep ZooMain loaded and use the real visitor simulation.
        internal void AdvanceOnHunt(double seconds)
        {
            double before = playSeconds;
            AdvanceClock(seconds);
            sailingWhileAway = voyage < 0 || !OpenNow ? 0 :
                Math.Min(playSeconds % SecondsPerDay, sailingWhileAway + (playSeconds - before));
        }

        public int port = 1, ship = 1, issued, vipSeat;
        // Zero empty seats preserves the full manifests of parks saved before opening hours.
        public int emptySeats;
        public int PassengerLimit => Capacity(ship) - emptySeats;
        public long voyage = -1, admissions, vipAdmissions, ticketRevenue, setRevenue;
        public double elapsed;
        public List<ZooKiosk> kiosks = new List<ZooKiosk>();
        // Returned copies keep their own upgrades and receipts, even for the same product.
        public List<ZooKiosk> storedKiosks = new();
        public long ShopRevenue
        {
            get
            {
                long total = 0;
                foreach (var kiosk in kiosks) total += kiosk.revenue;
                foreach (var kiosk in storedKiosks) total += kiosk.revenue;
                return total;
            }
        }
        public static int Capacity(int level) => level == 1 ? 4 : level == 2 ? 8 : 14;
        public static int UpgradeCost(int level) => level == 1 ? 40 : level == 2 ? 160 : 0;
        public bool IsVip(int seat) => vipSeat > 0 && vipSeat == seat;
        static bool ValidManifest(int level, int count, int vip) =>
            count >= 0 && count <= Capacity(level) && count % 4 != 1 &&
            (vip == 0 || vip > 0 && vip < count && vip % 4 == 3);

        public bool Valid()
        {
            if (ops == null || !ops.Valid() || port < 1 || port > 3 || ship < 1 || ship > port || voyage < -1 ||
                !(playSeconds >= 0 && playSeconds < (int.MaxValue - 1d) * SecondsPerDay) ||
                !(sailingWhileAway >= 0 && sailingWhileAway < SecondsPerDay) ||
                !ValidManifest(ship, PassengerLimit, vipSeat) || vipAdmissions < 0 || vipAdmissions > admissions ||
                elapsed < 0 || double.IsNaN(elapsed) || double.IsInfinity(elapsed) ||
                issued < 0 || issued > PassengerLimit || admissions < issued || ticketRevenue < 0 ||
                setRevenue < 0 || setRevenue > ticketRevenue || kiosks == null || storedKiosks == null)
                return false;
            var cells = new HashSet<Vector2Int>();
            var copies = new HashSet<ZooKiosk>();
            long total = 0;
            bool Accept(ZooKiosk k)
            {
                if (k == null || !copies.Add(k) || ZooKiosk.Cost(k.kind) < 0 || k.level < 1 || k.level > 3 || k.orders < 0 ||
                    !k.ValidRetail() || !k.ValidStock() ||
                    (k.kind == ZooKioskKind.Rest ? k.revenue != 0 : k.revenue < k.orders) ||
                    k.orders == 0 && k.revenue != 0 || k.revenue > long.MaxValue - total)
                    return false;
                total += k.revenue;
                return true;
            }
            foreach (var k in kiosks)
                if (!Accept(k) || !cells.Add(k.cell)) return false;
            foreach (var k in storedKiosks)
                if (!Accept(k)) return false;
            return true;
        }

        // Each voyage owns a contiguous manifest. Reloads resume at the first unissued ticket.
        public void Arrive(long trip, int level, int eventSeat = 0, int? passengers = null)
        {
            int count = passengers ?? Capacity(level);
            if (trip <= voyage || level < 1 || level > port || !ValidManifest(level, count, eventSeat)) return;
            voyage = trip;
            issued = 0;
            ship = level;
            emptySeats = Capacity(level) - count;
            vipSeat = eventSeat;
        }
    }

    public sealed partial class ZooStore
    {
        internal bool DeferHuntSales { get; set; }

        bool Sale(ZooHuntProceeds amount, Action apply, Action revert)
        {
            if (!DeferHuntSales && !SettleShelterFees()) return false;
            var op = Data.visits.ops;
            var before = op.fees;
            var posted = before;
            amount.Commission = posted.Post(amount.Tickets, amount.Shops, amount.Feed);
            if (!DeferHuntSales)
                return Trade((int)amount.Net, () => { op.fees = posted; apply(); },
                    () => { revert(); op.fees = before; }, operatingIncome: true);
            ref var due = ref Data.pendingHunt;
            if (Data.NeedsLand || amount.Total > (long.MaxValue - Data.goldUnits) / 36000 - due.Total)
                return false;
            // Batch the order and its unpaid proceeds into the same hunt checkpoint.
            // Do not write a full save or increase spendable gold for each visitor.
            apply();
            op.fees = posted;
            due.Commission += amount.Commission;
            due.Admissions += amount.Admissions;
            due.Tickets += amount.Tickets;
            due.Shops += amount.Shops;
            due.Feed += amount.Feed;
            Data.Settle(Now);
            return true;
        }

        public bool SettleHunt(out ZooHuntProceeds receipt)
        {
            receipt = default;
            var due = Data.pendingHunt;
            // The hunt receipt is independent. Do not collect overnight renewals
            // when importing a saved hunt before the park settles its absence.
            if (DeferHuntSales || (!AwayPending && !SettleShelterFees()) || !due.Valid(Data, Data.FeedRevenue)) return false;
            if (due.Total == 0) return true;
            long units = due.Net * 36000L;
            Data.goldUnits += units;
            Data.pendingHunt = default;
            // Both changes must be published together, including on recovery after a quit.
            if (SaveOperatingIncome(due.Net, out var payment))
            {
                receipt = due;
                receipt.ShelterPayment = payment;
                return true;
            }
            Data.goldUnits -= units;
            Data.pendingHunt = due;
            return false;
        }

        bool Trade(int delta, Action apply, Action revert, bool operatingIncome = false)
        {
            if (Data.NeedsLand) return false;
            long units = delta * 36000L;
            if (units < -Data.goldUnits || units > long.MaxValue - Data.goldUnits) return false;
            long previousTime = Data.settledAt;
            Data.goldUnits += units;
            apply();
            Data.Settle(Now);
            if (operatingIncome ? SaveOperatingIncome(delta, out _) : Save()) return true;
            revert();
            Data.settledAt = previousTime;
            Data.goldUnits -= units;
            return false;
        }

        public bool Issue(long trip, int start, int count, out int paid)
        {
            paid = 0;
            var v = Data.visits;
            if (!v.OpenNow || trip < 0 || trip != v.voyage || start != v.issued || count < 1 ||
                count > v.PassengerLimit - start) return false;
            // The VIP always travels solo. Never apply a premium to an entire family.
            if (count > 1 && v.vipSeat > 0 && start <= v.vipSeat && v.vipSeat < start + count) return false;
            int vip = v.IsVip(start) ? 1 : 0;
            long price = (long)Data.TicketAt(Now) * (vip > 0 ? ZooVisitorRules.Current.vipMultiplier : count);
            if (price <= 0 || price > int.MaxValue) return false;
            int total = (int)price;
            if (v.ticketRevenue > long.MaxValue - total || v.admissions > long.MaxValue - count) return false;
            if (!Sale(new ZooHuntProceeds { Admissions = count, Tickets = total },
                () => { v.issued += count; v.admissions += count; v.ops.pendingReviews += count; v.vipAdmissions += vip; v.ticketRevenue += total; },
                () => { v.issued -= count; v.admissions -= count; v.ops.pendingReviews -= count; v.vipAdmissions -= vip; v.ticketRevenue -= total; })) return false;
            paid = total;
            return true;
        }

        public string RenovatedOnLoad { get; private set; }

        public bool SellFeed(string habitatId, ZooAnimal target, out int paid, ZooSetPass pass = null)
        {
            paid = 0;
            if (!Data.visits.OpenNow || target == null || !target.Exhibited || target.habitatId != habitatId ||
                !Data.animals.Contains(target) || !habitats.TryGetValue(habitatId, out var region) ||
                !Data.IsOpen(region) || Data.Management(Now).FeedLimit == 0) return false;
            long cost = (long)target.feedPrice * (pass?.Multiplier ?? 1);
            if (cost <= 0 || cost > int.MaxValue || Data.FeedRevenue > long.MaxValue - cost) return false;
            int price = (int)cost;
            int before = Data.care.Count;
            var c = Data.Care(habitatId);
            if (!Sale(new ZooHuntProceeds { Feed = price }, () => { c.feedOrders++; c.feedRevenue += price; },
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
            if (cost <= 0 || Data.HasWork || !Data.care.Contains(care) || Data.Gold < cost) return false;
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
            return cost > 0 && Book(cost, Order(ZooWorkKind.PortUpgrade));
        }

        public bool UpgradeKiosk(ZooKiosk kiosk)
        {
            if (kiosk == null || !Data.visits.kiosks.Contains(kiosk) || kiosk.rent.debt != 0) return false;
            int cost = ZooKiosk.UpgradeCost(kiosk.level);
            return cost > 0 && Book(cost, Order(ZooWorkKind.KioskUpgrade,cell:kiosk.cell));
        }

        public bool Sell(ZooKiosk kiosk, int buyers = 1) => Sell(kiosk, buyers, null, out _);

        public bool Sell(ZooKiosk kiosk, int buyers, ZooSetPass pass, out int paid)
        {
            paid = 0;
            if (!Data.visits.OpenNow || kiosk == null || !Data.visits.kiosks.Contains(kiosk) || buyers < 1 || buyers > 2) return false;
            if (pass != null && buyers > pass.guests) return false;
            if (kiosk.kind != ZooKioskKind.Rest && kiosk.rent.day < Data.visits.KioskDay && !SettleKioskRent()) return false;
            if (kiosk.Servings < buyers) return false;
            var original = kiosk.inventory;
            if (kiosk.kind != ZooKioskKind.Rest) kiosk.inventory = (int[])original.Clone();
            long price = kiosk.Fulfill(retailRandom, buyers, false, out long served) * (pass?.Multiplier ?? 1);
            var remaining = kiosk.inventory;
            kiosk.inventory = original;
            if (served != buyers || price > int.MaxValue || kiosk.orders > long.MaxValue - buyers ||
                Data.visits.ShopRevenue > long.MaxValue - price) return false;
            if (!Sale(new ZooHuntProceeds { Shops = price },
                () => { kiosk.inventory = remaining; kiosk.orders += buyers; kiosk.revenue += price; },
                () => { kiosk.inventory = original; kiosk.orders -= buyers; kiosk.revenue -= price; })) return false;
            paid = (int)price;
            return true;
        }
    }
}
