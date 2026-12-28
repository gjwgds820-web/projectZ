using System;
using System.IO;
using System.Linq;
using UnityEngine;
using ProjectZ.MapAuthoring;
using Habitat = ProjectZ.MapAuthoring.HabitatEnvironment;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooDistrictChecks
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Zoo layout: " + message);
        }

        public static void Run(Func<ZooMap> freshMap, ZooSpecies catalog, string path)
        {
            try { Validate(freshMap, catalog, path); }
            finally
            {
                foreach (var suffix in new[] { "", ".bak", ".damaged", ".tmp" }) File.Delete(path + suffix);
            }
        }

        static void Validate(Func<ZooMap> freshMap, ZooSpecies catalog, string path)
        {
            const Habitat G = Habitat.Grassland, F = Habitat.Forest, W = Habitat.Waterside;
            // A physical fixture in ZooMap_Main axial coordinates, not part of game saves.
            // Keep the centre free of habitat footprints. All gates are connected
            // by normal auto-paving and no adjacent enclosures share a wall.
            var sites = new (Habitat kind, int q, int r)[]
            {
                (G,3,-4), (W,5,-4), (G,0,-4), (G,0,-7), (G,-3,-3),
                (W,9,-4), (F,-4,-7), (F,-5,0), (G,-7,-1), (F,-9,2),
                (G,-7,-4), (F,-6,4), (F,-10,6),
                (G,-12,5), // Geometrically legal fourteenth site, beyond the shared cap.
            };
            var map = freshMap();
            ZooPlacement.PrepareLand(map);
            var store = new ZooStore(path, catalog, map.GetHabitats());
            store.Load();
            var herd = new ZooHerd(store, catalog, map);
            var layout = new ZooPlacement(map);
            layout.Restore(store);
            var plots = herd.Pens.GroupBy(p => p.Region.environment).ToDictionary(g => g.Key,
                g => g.OrderBy(p => ZooStore.LandNumber(p.Region.habitatId)).ToArray());
            Check(catalog.SpeciesCount == 45 && plots[G].Length == 22 && plots[F].Length == 15 &&
                plots[W].Length == 8, "the species catalogue remains independent from installed capacity");
            Check(herd.PurchaseLand(plots[G][0]) && store.Import(new HuntingCaptureArchive.Document { version = 1,
                hunts = new() { new HuntingCaptureArchive.Hunt { id = "first", animals = new() } } }, out _), "first hunt");
            store.Data.zooLevel = 10;
            store.Data.goldUnits = 100000L * 36000;
            Check(store.Data.HabitatCapacity == 4 && store.PlacedHabitats == 0 &&
                store.LandAvailable(G) == 4 && store.LandAvailable(F) == 4 && store.LandAvailable(W) == 4 &&
                herd.PurchaseLand(plots[G][1]) && herd.PurchaseLand(plots[G][2]) && herd.PurchaseLand(plots[G][3]) &&
                !herd.PurchaseLand(plots[G][4]) && store.NextLandExpansion(G) == 1 && store.HabitatRoom,
                "stored plots consume purchase allowance but no installed slots");
            int[] used = {0,0,0};
            foreach (var (kind, q, r) in sites)
            {
                var pen = plots[kind][used[(int)kind]++];
                if (!store.Data.IsLandPurchased(pen.Region))
                    Check(herd.PurchaseLand(pen), "buy " + pen.Region.habitatId);
                var item = layout.Items.Single(x => x.habitat == pen.Region);
                var cell = new Vector2Int(q,r);
                if (layout.OpenPens.Count == 4 || layout.OpenPens.Count == 13)
                {
                    int before = store.PlacedHabitats, edits = store.Data.edits.Count;
                    long balance = store.Data.goldUnits;
                    Check(before == store.Data.HabitatCapacity && !store.HabitatRoom &&
                        layout.Preview(item,cell,0).valid && layout.Install(item,cell,0) == Problem.Locked &&
                        !item.Installed && !store.Data.HasWork && store.Data.IsLandPurchased(pen.Region) &&
                        store.PlacedHabitats == before && store.Data.edits.Count == edits && store.Data.goldUnits == balance,
                        "shared capacity rejects installation " + (before + 1) + " and preserves the order");
                    if (before == 13) break;
                    for (int i = 0; i < ZooExpansion.Count; i++)
                        Check(layout.UnlockArea(i) && store.HabitatRoom && store.Data.HabitatCapacity == 5+i &&
                            store.LandAvailable(G) == 5+i && store.LandAvailable(F) == 5+i &&
                            store.LandAvailable(W) == Math.Min(8,5+i), "unlock district " + i);
                }
                var result = layout.InstallFinished(store, item, cell, 0);
                Check(result == Problem.None, $"install {pen.Region.habitatId} at {q},{r} ({result})");
                if (layout.OpenPens.Count == 2)
                {
                    var ponds = new ZooPlacement.Item[3];
                    var planted = new Vector2Int[ponds.Length];
                    for (int i = 0; i < ponds.Length; ++i)
                    {
                        Check(store.PurchaseDecoration("LilyPond"), "purchase lily pond");
                        ponds[i] = layout.Decoration(store.Data.decorations.Last().id);
                        // An empty axial coordinate can still be blocked by scenery.
                        // Use the same neighbour and placement checks as the editor.
                        var choices = i == 0 ? new[] { new Vector2Int(4,0) } :
                            planted.Take(i).SelectMany(c => HexGrid.Directions.Select(d => c + d))
                                .Distinct().OrderBy(c => c.y < 0 ? 1 : 0).ToArray();
                        var legal = choices.Where(c => layout.Preview(ponds[i],c,0).valid).ToArray();
                        Check(legal.Length > 0, "no adjacent site for pond " + i);
                        planted[i] = legal[0];
                        var placed = layout.Install(ponds[i],planted[i],0);
                        Check(placed == Problem.None, $"place pond {i} at {planted[i]} ({placed})");
                        Check((pen.District & ZooDistrict.Pond) != 0 &&
                            ((pen.District & ZooDistrict.Garden) != 0) == (i == 2), "waterside and garden thresholds");
                    }
                    foreach (var pond in ponds)
                        Check(layout.StoreDecoration(pond) == Problem.None, "store pond");
                    Check((pen.District & (ZooDistrict.Garden | ZooDistrict.Pond)) == 0, "pond effects cleared");
                }
                if (layout.OpenPens.Count != 1) continue;
                Check(store.PurchaseHunting(HuntingShop.Ground(2).Key) &&
                    store.PurchaseHunting(HuntingShop.Ground(4).Key), "purchase the two hunting grounds");
            }

            void Verify()
            {
                var walk = new ZooWalkways(map,layout);
                Check(layout.OpenPens.Count == 13 && layout.OpenPens.All(walk.CanVisit), "all gates reachable");
                Check(store.Data.HabitatCapacity == 13 && store.PlacedHabitats == 13 && !store.HabitatRoom &&
                    store.Data.landOrders.Count == 1 && !store.Data.HasWork, "full park and one stored plot");
                var multi = ZooDistrict.Loop | ZooDistrict.Access;
                Check(layout.PlazaCount > 0 && layout.OpenPens.Any(p => (p.District & multi) == multi),
                    "shared plazas and multi-sided paths");
            }
            Verify();
            var saved = layout.OpenPens.ToDictionary(p => p.Region.habitatId,p => p.District);
            map = freshMap();
            ZooPlacement.PrepareLand(map);
            store = new ZooStore(path,catalog,map.GetHabitats());
            store.Load();
            Check(!store.Recovered, "restore full park");
            layout = new ZooPlacement(map);
            layout.Restore(store);
            Verify();
            Check(layout.OpenPens.All(p => saved[p.Region.habitatId] == p.District), "effects survive replay");
            var stop = new ZooKiosk { cell = Vector2Int.zero, kind = ZooKioskKind.Rest };
            var snack = new ZooKiosk { cell = Vector2Int.right, kind = ZooKioskKind.Snack };
            var pair = new[] {stop, snack};
            Check(ZooPlacement.ServiceRate(pair,snack.cell,snack.kind,1) == ZooKiosk.Rate(snack.kind,1)+10 &&
                ZooPlacement.ServiceRate(pair,stop.cell,stop.kind,1) == ZooKiosk.Rate(stop.kind,1)+10 &&
                ZooPlacement.ServiceRate(pair,new Vector2Int(2,0),snack.kind,1,snack) == ZooKiosk.Rate(snack.kind,1),
                "paired service bonus and removal");
            Debug.Log("ZL_DISTRICTS PASS | 4 to 13 habitats, blocked 5th/14th, 9 expansions, shared roads, service pairs and reload");
        }
    }
}
