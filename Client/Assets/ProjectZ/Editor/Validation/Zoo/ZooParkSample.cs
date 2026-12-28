using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;
using Environment = ProjectZ.MapAuthoring.HabitatEnvironment;
using Kind = ProjectZ.MapAuthoring.MapFacilityKind;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    // Never enter Play Mode, reset an account, or import a real hunting archive
    // when preparing a park. All transactions use an isolated preview scene and save.
    public static class ZooParkSample
    {
        const string Prefab = "Assets/ProjectZ/Maps/ZooMap_Main.prefab";
        static string FreshPath() => Path.Combine(Application.temporaryCachePath,
            "ParkSample-" + Guid.NewGuid().ToString("N") + ".json");

        static void Check(bool ok, string operation)
        {
            if (!ok) throw new InvalidOperationException("Zoo park sample: " + operation);
        }

        public static void Run()
        {
            string sample = FreshPath();
            try { Create(sample); }
            finally { if (File.Exists(sample)) File.Delete(sample); }
        }

        public static void Create(string path)
        {
            path = Path.GetFullPath(path);
            string live = Path.GetFullPath(ZooStore.SavePath);
            Check(!path.StartsWith(live, StringComparison.OrdinalIgnoreCase) &&
                  !File.Exists(path) && !File.Exists(path + ".bak") && !File.Exists(path + ".tmp"),
                  "Choose a new, unused preview path outside the account.");
            var catalog = new ZooSpecies(
                AssetDatabase.LoadAssetAtPath<WildlifeCatalog>("Assets/ProjectZ/Data/WildlifeCatalog.asset"),
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/ProjectZ/Data/Tables/Wildlife.json"));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            string staging = FreshPath();
            var sandbox = EditorSceneManager.NewPreviewScene();
            try
            {
                ZooMap Fresh()
                {
                    var map = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, sandbox)).GetComponent<ZooMap>();
                    ZooPlacement.PrepareLand(map);
                    return map;
                }
                var source = Fresh();
                Populate(source, catalog, staging);
                UnityEngine.Object.DestroyImmediate(source.gameObject);
                Verify(Fresh(), catalog, staging);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.Copy(staging, path, false);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(sandbox);
                foreach (string suffix in new[] { "", ".tmp", ".bak", ".damaged" })
                    if (File.Exists(staging + suffix)) File.Delete(staging + suffix);
            }
        }

        static void Populate(ZooMap map, ZooSpecies catalog, string path)
        {
            var store = new ZooStore(path, catalog, map.GetHabitats());
            store.Load();
            var data = store.Data;
            data.firstHuntRewarded = true;
            data.parkOpened = true;
            data.goldUnits = (3200L + ZooExpansion.Price(0) + ZooExpansion.Price(1)) * 36000L;
            data.visits.port = 3;
            var herd = new ZooHerd(store, catalog, map);
            var plan = new ZooPlacement(map);
            plan.Restore(store);
            var profiles = HuntingSpeciesTable.Load().Profiles.Values;
            var tiles = map.GetSurfaceTiles().Where(t => t.level == 0)
                .Select(t => t.coordinate).OrderBy(c => c.y).ThenBy(c => c.x).ToArray();
            Vector3 Site(float x, float z) => map.transform.TransformPoint(new Vector3(x, 0, z));

            void Exhibit(Environment biome, int number, float x, float z, string model, int residents, int level)
            {
                var pen = herd.Pens.Single(p => p.Region.environment == biome &&
                    ZooStore.LandNumber(p.Region.habitatId) == number);
                var item = plan.Items.Single(i => i.habitat == pen.Region);
                Check(herd.PurchaseLand(pen), "land order " + model);
                Check(plan.SuggestLand(item, Site(x, z), out var cell) &&
                      plan.InstallFinished(store, item, cell, 0) == Problem.None, "install " + model);
                plan.SetExhibits(herd);
                data.Care(pen.Region.habitatId).exhibitUpgrades = level - 1;
                int id = profiles.Where(p => p.VisualPrefabKey == model)
                    .OrderByDescending(p => catalog.Rule(p.SpeciesId).Appeal).ThenBy(p => p.SpeciesId)
                    .First().SpeciesId;
                for (int n = 0; n < residents; ++n)
                {
                    var animal = catalog.Create(id, catalog.Visual(model).Name);
                    animal.affection = 12 + n * 3;
                    data.animals.Add(animal);
                    var position = herd.Suggest(animal, pen);
                    Check(herd.Place(animal, pen, position) == ZooHerd.Reject.None,
                        model + " resident " + n);
                    animal.yaw = 140 + (n * 61 + number * 17) % 119;
                }
            }

            Cell InstallNear(ZooPlacement.Item item, float x, float z)
            {
                Check(item != null, "missing shop model");
                var goal = Site(x,z);
                foreach (var cell in tiles.OrderBy(c => (plan.Centre(c) - goal).sqrMagnitude))
                {
                    if (!plan.Preview(item, cell, 0).valid) continue;
                    Check(plan.InstallFinished(store, item, cell, 0) == Problem.None, "install " + item.root.name);
                    return cell;
                }
                throw new InvalidOperationException("Park sample has no space for " + item.root.name);
            }

            Cell Decor(string sku, float x, float z)
            {
                Check(store.PurchaseDecoration(sku), "order " + sku);
                return InstallNear(plan.Decoration(data.decorations.Last().id), x, z);
            }

            void Building(Kind kind, float x, float z)
            {
                Check(store.PurchaseBuilding(kind), "building " + kind);
                InstallNear(plan.Items.Single(i => i.facility && i.facility.kind == kind), x, z);
            }

            // Two entrance meadows frame a central plaza. Reserve the fountain
            // before routing more gates so no auto-connection runs through it.
            Exhibit(Environment.Grassland, 1, -12, -8, "Zebra", 5, 3);
            data.zooLevel=Math.Max(3,data.zooLevel);
            Check(store.PurchaseHunting(HuntingShop.Ground(2).Key) && store.PurchaseHunting(HuntingShop.Ground(4).Key),"biome unlocks");
            Exhibit(Environment.Grassland, 2,  12, -8, "Rabbit", 3, 1);
            var fountain = Decor("PlazaFountain", 0, 7.8f);
            // A broad circular fountain can reserve more than its pivot hex
            // because placement also tests the corners of its bounding box.
            var plaza = plan.ItemAt(fountain);
            Check(plaza != null && plaza.IsDecoration, "fountain footprint");
            var border = tiles.Where(c => plan.ItemAt(c) == plaza)
                .SelectMany(c => HexGrid.Directions.Select(d => c + d))
                .Distinct().Where(c => plan.ItemAt(c) != plaza).OrderBy(c => c.y).ThenBy(c => c.x).ToArray();
            foreach (var cell in border)
            {
                if (plan.IsRoad(cell)) continue;
                Check(plan.LayRoute(cell) == Problem.None, "plaza walk " + cell);
            }

            Exhibit(Environment.Forest,    1, -20,  9, "Fox", 3, 3);
            Exhibit(Environment.Forest,    2,  20,  9, "Reindeer", 3, 2);
            Check(plan.UnlockArea(0) && plan.UnlockArea(1) && data.HabitatCapacity == 6,
                "expand to six habitats");
            Exhibit(Environment.Waterside, 1, -12, 26, "Flamingo", 5, 3);
            Exhibit(Environment.Waterside, 2,  12, 26, "Penguin", 3, 2);

            Building(Kind.StaffOffice, -26, -11);
            Building(Kind.Shelter, 26, -11);

            var roads = new ZooWalkways(map, plan);
            void Counter(ZooKioskKind kind, float x, float z)
            {
                var focus = Site(x,z);
                var spot = roads.Sites.Where(c => plan.CanHostKiosk(c, roads))
                    .OrderBy(c => (roads.KioskPosition(c)-focus).sqrMagnitude)
                    .ThenBy(c => c.y).ThenBy(c => c.x).First();
                Check(store.PurchaseKiosk(kind) && store.InstallKioskFinished(plan, roads, spot), "counter " + kind);
            }
            Counter(ZooKioskKind.Juice, -7, 6);
            Counter(ZooKioskKind.Rest, 7, 9);
            Counter(ZooKioskKind.Gift, 3, -16);
            Counter(ZooKioskKind.Snack, -4, -8);

            Decor("TrailMap", 4, -18);
            Decor("RoseArch", -6, -18);
            Decor("PawHedge", -7, -3);
            Decor("FlowerCart", 7, -2);
            Decor("CherryTree", -10, 6);
            Decor("Gazebo", 10, 8);
            Decor("PicnicTable", 8, 4);
            Decor("Pennants", -8, 11);
            Decor("LilyPond", 0, 17);
            Decor("CranePair", 4, 17);
            Decor("BambooGrove", 24, 18);
            Decor("BirchGrove", -24, 18);
            Decor("IslandPalms", -6, 24);
            Decor("Cascade", 5, 30);
            Decor("IslandPalms", 21, 25);
            Decor("CherryTree", 20, -5);
            Decor("FlowerCart", -22, -5);
            Check(store.Save(), store.Error);
        }

        static void Verify(ZooMap map, ZooSpecies catalog, string path)
        {
            var store = new ZooStore(path, catalog, map.GetHabitats());
            store.Load();
            var herd = new ZooHerd(store,catalog,map);
            var plan = new ZooPlacement(map);
            plan.Restore(store);
            plan.SetExhibits(herd);
            var roads = new ZooWalkways(map,plan);
            var open = herd.Pens.Where(herd.IsOpen).ToArray();
            var data = store.Data;
            Check(!store.Recovered && !data.FirstHunt && !data.NeedsLand && data.Ticket > 0,
                "reload and admission");
            Check(open.Length == 6 && open.All(p => roads.CanView(p,herd)) &&
                open.GroupBy(p => p.Region.environment).All(g => g.Count() == 2), "connected viewing routes");
            Check(data.animals.Count == 22 && data.animals.All(a => a.Exhibited &&
                herd.Free(a, herd.Pen(a.habitatId), a.Offset)), "resident clearance");
            Check(data.visits.kiosks.Select(k => k.kind).Distinct().Count() == 4 &&
                data.visits.kiosks.All(k => roads.CanBuild(k.cell)), "four reachable services");
            Check(data.installed.Count == 2 && data.installed.Contains(Kind.StaffOffice) &&
                data.installed.Contains(Kind.Shelter), "staff office and shelter");
            Check(data.decorations.Count == 18 && data.decorations.All(d => d.installed), "planting");
            Debug.Log($"[ZooParkSample] PASS | {open.Length} habitats, {data.animals.Count} animals, " +
                $"{plan.Roads.Count} roads, {data.installed.Count} buildings, {data.visits.kiosks.Count} kiosks, " +
                $"{data.decorations.Count} decorations, admission {data.Ticket} G");
        }
    }
}
