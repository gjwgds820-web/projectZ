using System;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooKiosk
    {
        // Product bits belong to the counter, not the SKU in the park store.
        // An empty display never produces sales, even when supplies are in storage.
        public int menuBits;
        public int siteCredit;
        [NonSerialized] internal int gateBonus;
        public int Products => menuBits;
        public int ProductCount => CountProducts(Products);
        public const int ProductOptions = 5;
        public const int TopSitePrice = 500;

        public readonly struct Goods
        {
            readonly string ko, en;
            public readonly int price, demand;
            // One unit of supplies produces one sale. Upgrades raise the retail price only.
            public int cost => price * 2 / 5;
            public string Name(bool korean) => korean ? ko : en;
            internal Goods(string ko, string en, int price, int demand)
            {
                this.ko = ko;
                this.en = en;
                this.price = price;
                this.demand = demand;
            }
        }

        // Each row is specific to its stand. The order is part of the saved bit mask.
        static readonly Goods[,] catalog =
        {
            {
                new("버터 팝콘", "Butter popcorn", 100, 0),
                new("미니 핫도그", "Mini corn dog", 80, 1),
                new("치즈 나초", "Cheese nachos", 130, -1),
                new("솜사탕", "Cotton candy", 70, 2),
                new("동물 와플", "Animal waffles", 160, -2)
            },
            {
                new("오렌지 주스", "Orange juice", 120, 0),
                new("레몬에이드", "Lemonade", 100, 1),
                new("딸기 스무디", "Berry smoothie", 150, -1),
                new("수박 주스", "Watermelon juice", 80, 2),
                new("망고 셰이크", "Mango shake", 180, -2)
            },
            {
                new("동물 열쇠고리", "Animal key ring", 160, 0),
                new("발자국 자석", "Paw magnet", 130, 1),
                new("탐험 모자", "Safari hat", 200, -1),
                new("기념 엽서", "Postcard", 100, 2),
                new("동물 인형", "Plush animal", 250, -2)
            }
        };

        public static Goods Item(ZooKioskKind kind, int index) => catalog[(int)kind, index];
        public static int ProductPrice(ZooKioskKind kind, int index, int level) =>
            kind == ZooKioskKind.Rest ? 0 : Item(kind, index).price + (level - 1) * 20;
        public static int CountProducts(int bits)
        {
            int count = 0;
            for (int i = 0; i < ProductOptions; i++)
                if ((bits & 1 << i) != 0) count++;
            return count;
        }

        public bool AllowsProducts(int bits) => kind != ZooKioskKind.Rest && bits > 0 &&
            bits < 1 << (level + 2) && CountProducts(bits) <= level;

        internal bool ValidRetail() => kind == ZooKioskKind.Rest ? menuBits == 0 && siteCredit == 0 :
            (menuBits == 0 || AllowsProducts(menuBits)) && siteCredit >= 0 && siteCredit <= TopSitePrice &&
            siteCredit % BuildCost == 0;

        public int SalePrice(int selection)
        {
            if (kind == ZooKioskKind.Rest || Products == 0) return 0;
            int bits = Products;
            for (int i = 0; i < ProductOptions; i++)
                if ((bits & 1 << i) != 0 && selection-- == 0)
                    return ProductPrice(kind, i, level);
            throw new ArgumentOutOfRangeException(nameof(selection));
        }

        public static int MenuDemand(ZooKioskKind kind, int bits)
        {
            if (kind == ZooKioskKind.Rest || bits <= 1 || bits >= 1 << ProductOptions) return 0;
            int total = 0;
            for (int i = 0; i < ProductOptions; i++)
                if ((bits & 1 << i) != 0) total += Item(kind, i).demand;
            return (int)Math.Round((double)total / CountProducts(bits), MidpointRounding.AwayFromZero);
        }
    }

    public sealed partial class ZooStore
    {
        readonly Random retailRandom = new Random();

        public bool SetKioskMenu(ZooKiosk kiosk, int bits)
        {
            if (kiosk == null || kiosk.constructing || !Data.visits.kiosks.Contains(kiosk) || kiosk.rent.debt > 0 ||
                !kiosk.AllowsProducts(bits) || kiosk.Available(bits) != bits) return false;
            if (bits == kiosk.Products) return true;
            int previous = kiosk.menuBits;
            return Trade(0, () => kiosk.menuBits = bits, () => kiosk.menuBits = previous);
        }
    }
}
