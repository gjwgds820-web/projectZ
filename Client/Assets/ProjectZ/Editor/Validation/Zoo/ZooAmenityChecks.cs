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
            long shopTotal = 0;
            foreach (var kind in kinds)
            {
                store.Data.pendingKioskKind = kind;
                var cell = paths.Sites.First(c => layout.CanHostKiosk(c, paths));
                Check(store.InstallKiosk(layout, paths, cell) && !store.Data.HasKioskOrder(kind) &&
                    !store.InstallKiosk(layout, paths, cell), "place once " + kind);
                var service = store.Data.visits.kiosks.Last();
                Check(service.kind == kind, "correct service");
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
                    expected += income * unit;
                    shopTotal += income;
                    Check(store.Sell(service,2) && store.Data.goldUnits == expected &&
                        service.orders == 2*level && store.Data.visits.ShopRevenue == shopTotal, "service income " + kind);
                    int upgrade = ZooKiosk.UpgradeCost(level);
                    expected -= upgrade * unit;
                    Check(store.UpgradeKiosk(service) == (upgrade > 0) && store.Data.goldUnits == expected,
                        "upgrade cap " + kind);
                }
            }

            foreach (var sku in Garden)
            {
                expected -= ZooStore.DecorationPrice(sku) * unit;
                Check(store.PurchaseDecoration(sku) && store.Data.goldUnits == expected, "buy " + sku);
            }
            store.Load();
            Check(!store.Recovered && store.Data.visits.kiosks.All(s => s.level == 3 && s.orders == 6) &&
                store.Data.visits.ShopRevenue == shopTotal && store.Data.KioskStock == 0 &&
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
            var replay = new ZooPlacement(freshMap());
            replay.Restore(store);
            Check(!store.Recovered && store.Data.goldUnits == expected &&
                replay.Items.Count(i => i.Installed && i.IsDecoration) == Garden.Length &&
                store.Data.visits.kiosks.Count == 4, "restore services and decor");
            Debug.Log("ZL_AMENITIES PASS | 15 garden models, 4 services, free visits, upgrades, sales, rollback and reload");
        }
    }
}
