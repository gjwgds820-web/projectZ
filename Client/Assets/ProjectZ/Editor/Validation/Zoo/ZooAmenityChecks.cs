using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooAmenityChecks
    {
        static readonly string[] Garden =
        {
            "PlazaFountain", "CranePair", "TrailMap", "Gazebo", "RoseArch", "PicnicTable", "FlowerCart",
            "Pennants", "LilyPond", "PawHedge", "BambooGrove", "BirchGrove", "IslandPalms", "CherryTree", "Cascade"
        };

        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Park services: " + detail);
        }

        public static void Run(Func<ZooMap> freshMap, ZooSpecies species, string path)
        {
            const long unit = 36000;
            var map = freshMap();
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            store.Data.customPark = false;
            store.Data.animals.Add(species.Starter());
            store.Data.goldUnits = 5000 * unit + 99;
            var layout = new ZooPlacement(map);
            layout.Restore(store);
            long expected = store.Data.goldUnits;
            var kinds = new[] { ZooKioskKind.Gift, ZooKioskKind.Rest, ZooKioskKind.Juice, ZooKioskKind.Snack };
            foreach (var kind in kinds)
            {
                expected -= ZooKiosk.Cost(kind) * unit;
                Check(store.PurchaseKiosk(kind) && !store.PurchaseKiosk(kind) && store.Data.goldUnits == expected,
                    "one receipt per service type " + kind);
            }
            Check(!store.PurchaseKiosk((ZooKioskKind)123), "invalid service type");
            store.Load();
            Check(!store.Recovered && store.Data.KioskStock == 4 && store.Data.visits.kiosks.Count == 0 &&
                store.Data.visits.ShopRevenue == 0, "stock is inert");
            var paths = new ZooWalkways(map, layout);
            CheckSites(layout);
            long shopTotal = 0;
            int fee = ZooOperatingRules.Current.shopFeePercent;
            foreach (var kind in kinds)
            {
                store.Data.pendingKioskKind = kind;
                var cell = paths.Sites.First(c => layout.CanHostKiosk(c, paths));
                expected -= layout.SiteBalance(cell, kind) * unit;
                Check(store.InstallKioskFinished(layout, paths, cell) && !store.Data.HasKioskOrder(kind) &&
                    !store.InstallKiosk(layout, paths, cell) && store.Data.goldUnits == expected, "place once " + kind);
                var service = store.Data.visits.kiosks.Last();
                var active = store.Data.visits.kiosks;
                void Buy(int id, int amount)
                {
                    expected -= amount * ZooKiosk.Item(kind, id).cost * unit;
                    Check(store.BuyKioskStock(service, id, amount) && store.Data.goldUnits == expected &&
                        service.OnHand(id) == amount, "restock at material unit cost");
                }
                if (kind != ZooKioskKind.Rest)
                {
                    Check(!store.SetKioskMenu(service, 1) && !service.Serving && !store.Sell(service) &&
                        !store.BuyKioskStock(service, 0, -1) && !store.BuyKioskStock(service, 0, ZooKiosk.MaxStock + 1) &&
                        !store.BuyKioskStock(service, 3, 1), "reject empty displays, invalid purchases and locked items");
                    using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                        Check(!store.BuyKioskStock(service, 0, 1) && service.OnHand(0) == 0 && service.suppliesPaid == 0 &&
                            store.Data.goldUnits == expected, "restock rollback");
                    Buy(0, kind == ZooKioskKind.Snack ? 1 : kind == ZooKioskKind.Gift ? 7 : 6);
                    Check(!store.Sell(service) && store.SetKioskMenu(service, 1), "stock stays private until displayed");
                }
                Check(service.kind == kind && layout.PreviewServiceRate(active, cell, kind, 1, service)
                    == ZooPlacement.ServiceRate(active, service), "preview matches active service");
                if (kind == ZooKioskKind.Snack)
                {
                    Buy(1, 6);
                    Check(!store.SetKioskMenu(service, 0) && !store.SetKioskMenu(service, 3) &&
                        !store.SetKioskMenu(service, 8), "nonempty menu, tier capacity and unlock");
                    using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                        Check(!store.SetKioskMenu(service, 2) && service.Products == 1, "menu rollback");
                    int firstPrice = service.UnitPrice, baseRate = ZooPlacement.ServiceRate(active, service);
                    Check(store.SetKioskMenu(service, 2) && service.UnitPrice < firstPrice &&
                        ZooPlacement.ServiceRate(active, service) > baseRate, "menu changes price and demand");
                }
                for(int level = 1; level <= 3; level++)
                {
                    int chance = ZooKiosk.Rate(kind, level);
                    Check(service.level == level && service.WillBuy(chance-1) && !service.WillBuy(chance) &&
                        (service.UnitPrice == 0) == (kind == ZooKioskKind.Rest), "chance and price " + kind);
                    if (level == 1)
                        using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                            Check(!store.Sell(service) && service.orders == 0 && store.Data.goldUnits == expected,
                                "rollback " + kind);
                    int income = 2 * service.UnitPrice;
                    long charge = (shopTotal + income) * fee / 100 - shopTotal * fee / 100;
                    expected += (income - charge) * unit;
                    shopTotal += income;
                    Check(store.Sell(service,2) && store.Data.goldUnits == expected &&
                        service.orders == 2*level && store.Data.visits.ShopRevenue == shopTotal, "service income " + kind);
                    int upgrade = ZooKiosk.UpgradeCost(level);
                    expected -= upgrade * unit;
                    Check(store.UpgradeKioskFinished(service) == (upgrade > 0) && store.Data.goldUnits == expected,
                        "upgrade cap " + kind);
                    if (kind == ZooKioskKind.Gift && level == 1)
                        Check(service.AllowsProducts(9) && !service.AllowsProducts(17) && !service.AllowsProducts(7),
                            "second tier opens fourth option and two slots");
                }
                if (kind == ZooKioskKind.Gift)
                {
                    Buy(2, 1);
                    Buy(4, 1);
                    Check(store.SetKioskMenu(service, 21) && service.ProductCount == 3 &&
                        service.SalePrice(2) == ZooKiosk.ProductPrice(kind, 4, 3), "three products per upgraded counter");
                }
                if (kind == ZooKioskKind.Snack || kind == ZooKioskKind.Juice)
                    Check(!service.Serving && !store.Sell(service) && service.orders == 6 &&
                        store.Data.goldUnits == expected, "a sold out display stops sales");
                if (kind == ZooKioskKind.Rest) Check(!store.SetKioskMenu(service, 1), "free rest area has no retail stock");
            }

            foreach (var sku in Garden)
            {
                expected -= ZooStore.DecorationPrice(sku) * unit;
                Check(store.PurchaseDecoration(sku) && store.Data.goldUnits == expected, "buy " + sku);
            }
            store.Load();
            Check(!store.Recovered && store.Data.visits.kiosks.All(s => s.level == 3 && s.orders == 6) &&
                store.Data.visits.ShopRevenue == shopTotal && store.Data.KioskStock == 0 &&
                store.Data.visits.kiosks.Single(k => k.kind == ZooKioskKind.Snack).Products == 2 &&
                store.Data.visits.kiosks.Single(k => k.kind == ZooKioskKind.Gift).Products == 21 &&
                store.Data.decorations.All(d => !d.installed), "services and stock persist");
            var cells = map.GetSurfaceTiles().Where(t => t.level == 0 && t.kind == MapTileKind.Decoration)
                .OrderBy(t => t.transform.position.sqrMagnitude).Select(t => t.coordinate).ToArray();
            int turns = 0;
            foreach (var order in store.Data.decorations)
            {
                var item = layout.Decoration(order.id);
                Check(item != null && !item.Installed, "inactive model " + order.sku);
                var cell = cells.First(c => layout.Preview(item,c,turns).valid);
                Check(layout.Install(item,cell,turns) == Problem.None && item.Installed, "install " + order.sku);
                var model = item.root.GetComponentInChildren<MeshFilter>();
                Check(model && model.sharedMesh && model.sharedMesh.vertexCount > 50 &&
                    model.sharedMesh.bounds.size.y > .2f, "renderable " + order.sku);
                turns = (turns + 1) % 6;
            }
            store.Load();
            var replayMap = freshMap();
            var replay = new ZooPlacement(replayMap);
            replay.Restore(store);
            Check(!store.Recovered && store.Data.goldUnits == expected &&
                replay.Items.Count(i => i.Installed && i.IsDecoration) == Garden.Length &&
                store.Data.visits.kiosks.Count == 4, "restore services and decor");
            CheckRelocation(store, replayMap, replay, path, shopTotal);
            CheckHuntSettlement(replayMap, species, path);
            CheckRent(store, replayMap, replay, path);
            Debug.Log("ZL_AMENITIES PASS | 15 garden models, 4 services, free visits, upgrades, sales, moves, storage, rollback and reload");
        }

        static void CheckRent(ZooStore store, ZooMap map, ZooPlacement layout, string path)
        {
            const long unit = 36000L;
            var data = store.Data;
            var visits = data.visits;
            var gift = visits.kiosks.Single(k => k.kind == ZooKioskKind.Gift);
            int daily = visits.kiosks.Sum(k => k.DailyRent);
            int rent = gift.DailyRent;
            var origin = gift.cell;
            Check(rent == layout.SitePrice(origin, gift.kind) / 10 &&
                visits.kiosks.Single(k => k.kind == ZooKioskKind.Rest).DailyRent == 0, "location rent and free shade");
            long gold = data.goldUnits;
            visits.playSeconds = ZooVisits.SecondsPerDay - 1;
            Check(visits.DayNumber == 2 && visits.KioskDay == 1 && store.SettleKioskRent() &&
                data.goldUnits == gold, "midnight does not end first-day waiver");
            visits.AdvanceClock(1);
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.SettleKioskRent() && gift.rent.day == 1 && gift.rent.paid == 0 &&
                    data.goldUnits == gold, "opening bill rollback");
            Check(store.SettleKioskRent() && store.SettleKioskRent() && data.goldUnits == gold - daily * unit &&
                gift.rent.paid == rent, "charge all installed shops once at 09:00, even when sold out");
            data.goldUnits = 0;
            visits.AdvanceClock(ZooVisits.SecondsPerDay);
            Check(store.SettleKioskRent() && gift.rent.debt == rent && !gift.Serving &&
                !store.Sell(gift) && !store.StoreKiosk(gift) && !store.PayKioskRent(gift),
                "arrears stop trading and cannot be cleared by storage");
            data.goldUnits = 4000 * unit;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.PayKioskRent(gift) && gift.rent.debt == rent && data.Gold == 4000, "repayment rollback");
            Check(store.PayKioskRent(gift) && gift.Serving && !store.PayKioskRent(gift) &&
                data.Gold == 4000 - rent && store.StoreKiosk(gift), "repayment reopens a stocked counter");
            visits.AdvanceClock(ZooVisits.SecondsPerDay * 2);
            Check(store.SettleKioskRent() && gift.rent.debt == 0 && gift.rent.paid == 2L * rent,
                "storage pauses subsequent daily fees");
            var roads = new ZooWalkways(map, layout);
            Check(layout.SiteBalance(origin, gift.kind, gift) == rent &&
                store.RestoreKioskFinished(layout, roads, gift, origin) && data.Gold == 4000 - 2 * rent &&
                layout.SiteBalance(origin, gift.kind, gift) == 0 &&
                gift.RelocationRent(visits.KioskDay, ZooKiosk.TopSitePrice) == 50 - rent,
                "reopening pays today only and more expensive locations charge the difference");
            store.Load();
            var restored = store.Data.visits.kiosks.Single(k => k.kind == ZooKioskKind.Gift);
            Check(!store.Recovered && restored.Servings == 3 && restored.rent.paid == 3L * rent &&
                store.SettleKioskRent() && store.Data.Gold == 4000 - 2 * rent, "rent and stock survive reload");
        }

        static void CheckSites(ZooPlacement layout)
        {
            var entry = layout.EntryCell;
            var far = entry + new Vector2Int(16, 0);
            var middle = entry + new Vector2Int(8, 0);
            var shops = Array.Empty<ZooKiosk>();
            const ZooKioskKind kind = ZooKioskKind.Juice;
            Check(layout.SitePrice(entry, kind) == 500 && layout.SitePrice(far, kind) == 100 &&
                layout.SiteBalance(entry, kind) == 400 && layout.SiteBalance(far, kind) == 0,
                "first payment counts toward location price");
            Check(layout.PreviewServiceRate(shops, middle, kind, 1) == 5 &&
                layout.PreviewServiceRate(shops, far, kind, 1) < 5 &&
                layout.PreviewServiceRate(shops, entry, kind, 1) > 5 &&
                layout.PreviewServiceRate(shops, entry, kind, 2) > layout.PreviewServiceRate(shops, entry, kind, 1),
                "five percent base with distance and upgrade effects");
        }

        static void CheckHuntSettlement(ZooMap map, ZooSpecies species, string source)
        {
            string path = source + ".settlement";
            File.Copy(source, path);
            try
            {
                var store = new ZooStore(path, species, map.GetHabitats());
                store.Load();
                // Withhold 5 G of the recorded kiosk sales until the player returns.
                long settled = store.Data.goldUnits, sales = store.Data.visits.ShopRevenue;
                long before = settled - 5 * 36000L;
                var due = new ZooHuntProceeds { Shops = 5 };
                store.Data.goldUnits = before;
                store.Data.pendingHunt = due;
                Check(sales >= 5 && before % 36000 == 99 && store.Save(), "save outstanding hunt proceeds");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.SettleHunt(out var failed) && failed.Equals(default(ZooHuntProceeds)) &&
                        store.Data.goldUnits == before && store.Data.pendingHunt.Equals(due), "settlement rollback");
                store.Load();
                Check(!store.Recovered && store.Data.goldUnits == before && store.Data.pendingHunt.Equals(due) &&
                    store.SettleHunt(out var paid) && paid.Equals(due) && paid.Total == 5 &&
                    store.Data.goldUnits == settled && store.Data.pendingHunt.Total == 0, "retry after reload keeps fractions");
                store.Load();
                Check(!store.Recovered && store.SettleHunt(out var duplicate) && duplicate.Equals(default(ZooHuntProceeds)) &&
                    store.Data.goldUnits == settled && store.Data.visits.ShopRevenue == sales, "no duplicate settlement or sales");
                store.Data.goldUnits = before;
                store.Data.pendingHunt = due;
                store.Data.shelterDebt = 10;
                Check(store.Save(), "save revenue with unpaid fees");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.SettleHunt(out _) && store.Data.goldUnits == before && store.Data.shelterDebt == 10 &&
                        !store.Data.shelterHalfGold && store.Data.pendingHunt.Equals(due), "withholding rollback");
                Check(store.SettleHunt(out var net) && net.ShelterPayment == 2 && store.Data.shelterDebt == 8 &&
                    store.Data.shelterHalfGold && store.Data.goldUnits == before + 3 * 36000L, "split the deferred sale once");
                store.Load();
                Check(store.SettleHunt(out net) && net.Total == 0 && net.ShelterPayment == 0 &&
                    store.Data.shelterDebt == 8 && store.Data.shelterHalfGold, "no repeated deduction on reload");
                store.Data.shelterDebt = 1;
                store.Data.pendingHunt = due;
                store.Data.goldUnits = before;
                Check(store.SettleHunt(out net) && net.ShelterPayment == 1 && store.Data.shelterDebt == 0 &&
                    !store.Data.shelterHalfGold && store.Data.goldUnits == before + 4 * 36000L, "cap at actual outstanding fees");
                Debug.Log("ZL_HUNT_SETTLEMENT PASS | write failure, reload, retry, fractional balance and single payout");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }

        static void CheckRelocation(ZooStore store, ZooMap map, ZooPlacement layout, string path, long total)
        {
            const ZooKioskKind kind = ZooKioskKind.Gift;
            var gift = store.Data.visits.kiosks.Single(k => k.kind == kind);
            var origin = gift.cell;
            var occupied = store.Data.visits.kiosks.First(k => k != gift).cell;
            var counter = gift.counterOffset;
            var stop = gift.stopOffset;
            long balance = store.Data.goldUnits, earned = gift.revenue;

            // Use player paving so both road deletion and undo can be tested.
            (Vector2Int cell, ZooWalkways paths) Extend()
            {
                foreach (var tile in map.GetSurfaceTiles().Where(t => t.kind == MapTileKind.Decoration))
                {
                    var cell = tile.coordinate;
                    if (layout.CheckRoad(cell, false) != Problem.None) continue;
                    Check(layout.Road(cell, false) == Problem.None, "extend road for a service");
                    var paths = new ZooWalkways(map, layout);
                    if (layout.CanHostKiosk(cell, paths) && layout.CheckRoad(cell, true) == Problem.None)
                        return (cell, paths);
                    Check(layout.Undo(), "discard unsuitable extension");
                }
                throw new InvalidOperationException("No free roadside extension for kiosk movement");
            }

            var (target, roads) = Extend();
            int credit = gift.siteCredit, surcharge = layout.SiteBalance(target, kind, gift);
            Check(!store.MoveKiosk(layout, roads, gift, origin) && !store.MoveKiosk(layout, roads, gift, occupied),
                "reject unchanged and occupied sites");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.MoveKiosk(layout, roads, gift, target) && !store.StoreKiosk(gift) &&
                    gift.cell == origin && gift.counterOffset == counter && gift.stopOffset == stop &&
                    gift.siteCredit == credit && store.Data.goldUnits == balance &&
                    store.Data.visits.kiosks.First() == gift && store.Data.KioskStock == 0, "move and storage rollback");
            Check(store.MoveKiosk(layout, roads, gift, target) && layout.CanHostKiosk(origin, roads) &&
                layout.CheckRoad(target, true) == Problem.Fixed && !layout.CanUndo, "move transfers road protection");
            balance -= surcharge * 36000L;
            store.Load();
            gift = store.Data.visits.kiosks.Single(k => k.kind == kind);
            Check(!store.Recovered && gift.cell == target && store.Data.goldUnits == balance && gift.siteCredit == credit + surcharge &&
                store.MoveKiosk(layout, roads, gift, origin) && layout.CanUndo &&
                layout.CheckRoad(target, true) == Problem.None && store.Data.goldUnits == balance, "paid site credit persists on return");

            Check(store.PurchaseKiosk(kind) && store.InstallKioskFinished(layout, roads, target) &&
                store.PurchaseKiosk(kind), "two counters plus an unplaced purchase of the same kind");
            balance -= (2L * ZooKiosk.Cost(kind) + layout.SiteBalance(target, kind)) * 36000;
            var other = store.Data.visits.kiosks.Single(k => k.cell == target);
            Check(store.StoreKiosk(gift) && store.StoreKiosk(other) && !store.StoreKiosk(gift) &&
                !store.Sell(gift) && !store.UpgradeKiosk(other) && layout.Undo() && !layout.IsRoad(target),
                "stored counters are inactive and release paving");
            store.Load();
            roads = new ZooWalkways(map, layout);
            gift = store.Data.storedKiosks.Single(k => k.level == 3);
            Check(!store.Recovered && store.Data.KioskStock == 3 && store.Data.HasKioskOrder(kind) &&
                store.Data.storedKiosks.Count == 2 && gift.orders == 6 && gift.revenue == earned && gift.Products == 21 &&
                store.Data.visits.ShopRevenue == total && store.Data.goldUnits == balance, "stored copies keep receipts and sales");
            Check(!store.RestoreKiosk(layout, roads, gift, occupied), "reject occupied restore");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.RestoreKiosk(layout, roads, gift, origin) && store.Data.storedKiosks.First() == gift &&
                    store.Data.KioskStock == 3 && layout.CanHostKiosk(origin, roads), "restore rollback");
            Check(store.RestoreKioskFinished(layout, roads, gift, origin) && !store.RestoreKiosk(layout, roads, gift, origin),
                "restore exactly once");
            store.Load();
            gift = store.Data.visits.kiosks.Single(k => k.kind == kind);
            Check(!store.Recovered && gift.cell == origin && gift.level == 3 && gift.orders == 6 && gift.revenue == earned &&
                store.Data.visits.ShopRevenue == total && store.Data.goldUnits == balance && store.Data.KioskStock == 2 &&
                store.Data.storedKiosks.Single().level == 1 && store.Data.storedKiosks.Single().Products == 0 &&
                gift.Products == 21 && gift.Servings == 3 && gift.siteCredit == credit + surcharge && store.Data.HasKioskOrder(kind),
                "free restore preserves level, lifetime sales, second copy and unplaced order");
        }
    }
}
