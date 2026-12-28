using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooKiosk
    {
        public bool constructing;
        public const int MaxStock = 9999;
        public int[] inventory = new int[ProductOptions];
        public long suppliesPaid;
        public int currentSite;
        public KioskRent rent;

        [Serializable]
        public struct KioskRent
        {
            public int day, assessed;
            public long debt, paid;
        }

        public static int RentFor(int sitePrice) => sitePrice / 10;
        public int DailyRent => kind == ZooKioskKind.Rest ? 0 : RentFor(Math.Max(currentSite, BuildCost));
        public int OnHand(int product) => inventory?.Length == ProductOptions ? inventory[product] : 0;
        public int StockedMenu => Available(Products);
        public bool Serving => !constructing && (kind == ZooKioskKind.Rest || rent.debt == 0 && StockedMenu != 0);
        public int Available(int menu)
        {
            int result = 0;
            for (int i = 0; i < ProductOptions; ++i)
                if ((menu & 1 << i) != 0 && OnHand(i) > 0) result |= 1 << i;
            return result;
        }
        public int Servings
        {
            get
            {
                if (constructing) return 0;
                if (kind == ZooKioskKind.Rest) return int.MaxValue;
                if (rent.debt != 0) return 0;
                int total = 0;
                for (int i = 0; i < ProductOptions; ++i)
                    if ((Products & 1 << i) != 0) total += OnHand(i);
                return total;
            }
        }

        internal bool ValidStock()
        {
            if (currentSite < 0 || currentSite > TopSitePrice || currentSite % BuildCost != 0 ||
                suppliesPaid < 0 || rent.day < 0 || rent.assessed < 0 || rent.assessed > RentFor(TopSitePrice) ||
                rent.paid < 0 || rent.debt < 0 || rent.debt > (long)rent.day * RentFor(TopSitePrice)) return false;
            if (kind == ZooKioskKind.Rest && (currentSite != 0 || suppliesPaid != 0 || rent.day != 0 ||
                rent.debt != 0 || rent.paid != 0 || rent.assessed != 0)) return false;
            // Saves from before stock management start empty, without retroactive billing.
            if (inventory == null || inventory.Length == 0) return true;
            if (inventory.Length != ProductOptions) return false;
            for (int i = 0; i < ProductOptions; ++i)
                if ((uint)inventory[i] > MaxStock || inventory[i] > 0 && (kind == ZooKioskKind.Rest || i >= level + 2))
                    return false;
            return true;
        }

        internal void InitializeRetail(int day)
        {
            if (kind == ZooKioskKind.Rest) return;
            if (inventory == null || inventory.Length == 0) inventory = new int[ProductOptions];
            // The initial site purchase covers the day of installation, including relocations.
            if (rent.day == 0) { rent.day = day; rent.assessed = RentFor(TopSitePrice); }
        }

        internal long BillThrough(int day, long available)
        {
            if (kind == ZooKioskKind.Rest || day <= rent.day) return 0;
            if (rent.day == 0) { InitializeRetail(day); return 0; }
            long days = day - rent.day;
            int rate = DailyRent;
            // Existing arrears must be paid explicitly. Never take part of one day's bill.
            long paid = rent.debt == 0 ? Math.Min(days, Math.Max(0, available) / rate) * rate : 0;
            rent.day = day;
            rent.assessed = rate;
            rent.paid += paid;
            rent.debt += days * rate - paid;
            return paid;
        }

        public int RelocationRent(int day, int site)
        {
            if (kind == ZooKioskKind.Rest || rent.day == 0) return 0;
            // Storage pauses billing. Reopening on a later date pays just that date's fee.
            return Math.Max(0, RentFor(site) - (rent.day == day ? rent.assessed : 0));
        }

        internal void Relocate(int day, int site)
        {
            if (kind == ZooKioskKind.Rest) return;
            InitializeRetail(day);
            rent.paid += RelocationRent(day, site);
            rent.assessed = Math.Max(RentFor(site), rent.day == day ? rent.assessed : 0);
            rent.day = day;
            currentSite = site;
        }

        // A real order draws once per buyer. Repeated offline samples consume at most
        // the remaining stock, then switch to another stocked product in the display.
        internal long Fulfill(Random rng, long requested, bool batched, out long served)
        {
            served = 0;
            if (kind == ZooKioskKind.Rest) { served = requested; return 0; }
            if (rent.debt != 0) return 0;
            long amount = 0;
            while (served < requested)
            {
                int bits = StockedMenu;
                int count = CountProducts(bits);
                if (count == 0) break;
                int slot = count == 1 ? 0 : rng.Next(count);
                int id = 0;
                for (; id < ProductOptions; ++id)
                    if ((bits & 1 << id) != 0 && slot-- == 0) break;
                int qty = batched ? (int)Math.Min(requested - served, inventory[id]) : 1;
                inventory[id] -= qty;
                served += qty;
                amount += (long)qty * ProductPrice(kind, id, level);
            }
            return amount;
        }
    }

    public sealed partial class ZooStore
    {
        public bool BuyKioskStock(ZooKiosk kiosk, int index, int amount)
        {
            if (kiosk == null || kiosk.constructing || kiosk.kind == ZooKioskKind.Rest || !Data.visits.kiosks.Contains(kiosk) ||
                kiosk.rent.debt != 0 || index < 0 || index >= kiosk.level + 2 ||
                amount <= 0 || amount > ZooKiosk.MaxStock - kiosk.OnHand(index)) return false;
            int price = ZooKiosk.Item(kiosk.kind, index).cost * amount;
            if (kiosk.suppliesPaid > long.MaxValue - price) return false;
            return Trade(-price, () => { kiosk.inventory[index] += amount; kiosk.suppliesPaid += price; },
                () => { kiosk.inventory[index] -= amount; kiosk.suppliesPaid -= price; });
        }

        public bool SettleKioskRent()
        {
            int day = Data.visits.KioskDay;
            var active = Data.visits.kiosks;
            List<(ZooKiosk kiosk, ZooKiosk.KioskRent before)> changed = null;
            long paid = 0;
            foreach (var kiosk in active)
            {
                if (kiosk.kind == ZooKioskKind.Rest || kiosk.rent.day >= day) continue;
                changed ??= new();
                changed.Add((kiosk, kiosk.rent));
                paid += kiosk.BillThrough(day, Data.Gold - paid);
            }
            if (changed == null) return true;
            Data.goldUnits -= paid * 36000L;
            if (Save()) return true;
            Data.goldUnits += paid * 36000L;
            foreach (var row in changed) row.kiosk.rent = row.before;
            return false;
        }

        public bool PayKioskRent(ZooKiosk kiosk)
        {
            if (kiosk == null || !Data.visits.kiosks.Contains(kiosk) || !SettleKioskRent()) return false;
            long due = kiosk.rent.debt;
            if (due <= 0 || due > Data.Gold) return false;
            var before = kiosk.rent;
            Data.goldUnits -= due * 36000L;
            kiosk.rent.paid += due;
            kiosk.rent.debt = 0;
            if (Save()) return true;
            kiosk.rent = before;
            Data.goldUnits += due * 36000L;
            return false;
        }
    }

    public sealed partial class ZooState
    {
        public (long supplies, long rent, long debt) KioskExpenses()
        {
            long supplies = 0, paid = 0, debt = 0;
            void Add(ZooKiosk k)
            {
                supplies += k.suppliesPaid;
                paid += k.rent.paid;
                debt += k.rent.debt;
            }
            foreach (var k in visits.kiosks) Add(k);
            foreach (var k in storedKiosks) Add(k);
            return (supplies, paid, debt);
        }
    }
}
