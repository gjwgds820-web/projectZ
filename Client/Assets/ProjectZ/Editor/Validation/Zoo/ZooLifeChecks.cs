using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Kind = ProjectZ.MapAuthoring.MapFacilityKind;
using Reject = ProjectZ.MapEdit.ZooHerd.Reject;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;
using Tool = ProjectZ.MapEdit.HuntingCaptureTool;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooLifeChecks
    {
        static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Zoo life: " + detail);
        }

        [MenuItem("Tools/Project Z/Map/Validate Zoo Life")]
        public static void Run()
        {
            ZooMainChecks.Run();
            HuntingGroundChecks.CheckBalanceTable();
            ZooPlacementChecks.Run();
            var scene = SceneManager.GetSceneByPath(ZooMainChecks.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ZooMainChecks.ScenePath, OpenSceneMode.Additive);
            var sandbox = EditorSceneManager.NewPreviewScene();
            string path = Path.Combine(Application.temporaryCachePath, "ZooLifeChecks-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var camera = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ZooMapView>()).Single();
                var fields = new SerializedObject(camera);
                T Get<T>(string field) where T : UnityEngine.Object
                {
                    var value = fields.FindProperty(field).objectReferenceValue as T;
                    Require(value, field);
                    return value;
                }
                var species = new ZooSpecies(Get<WildlifeCatalog>("zooCatalog"), Get<TextAsset>("zooTable"));
                Require(Get<AnimationClip>("rabbitEat").length > 0 && Get<AnimationClip>("rabbitGreet").length > 0, "rabbit actions");
                Require(Get<Texture2D>("rabbitPicture").width >= 256, "portrait");
                Require(species.ProfileCount == 142 && species.SpeciesCount == 45 && species.ModelCount == 45, "species and models");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectZ/Maps/ZooMap_Main.prefab");
                ZooMap FreshMap() => ((GameObject)PrefabUtility.InstantiatePrefab(prefab, sandbox)).GetComponent<ZooMap>();
                var map = FreshMap();
                ZooWalkwayChecks.Run(map);
                ZooConstructionChecks.Run(FreshMap(), species, path + ".timed");
                ZooSpeciesChecks.Run(FreshMap(), species, path + ".single");
                ZooModelChecks.Run();
                ZooParkTimeChecks.Run(FreshMap(), species, path + ".parkTime");
                ZooBondChecks.Run();
                ZooSetChecks.Run(FreshMap(), species, path + ".sets");
                ZooOpeningChecks.Run(FreshMap, species, path + ".open");
                ZooOperationsChecks.Run(FreshMap(), species, path + ".operations");
                ZooExpansionChecks.Run(FreshMap, species, path + ".expansions");
                TestShop(FreshMap, species, path + ".shop");
                TestStaffMigration(FreshMap, species, path + ".staff");
                TestHuntingShop(map, species, path + ".hunting");
                HuntingSessionValidation.ValidateCaptureUpgrades(map, species, path + ".capture");
                TestDecorations(FreshMap, species, path + ".decor");
                ZooAmenityChecks.Run(FreshMap, species, path + ".amenities");
                ZooPopularityChecks.Run();
                TestTickets(map, species, path + ".tickets");
                ZooVisitorChecks.Run(FreshMap(), species, path + ".visitors", MigrateBuiltPark);
                TestManagement(map, species, path + ".management");
                TestAnimalSex(species);
                ZooIncubationChecks.Run(FreshMap(), species, path + ".eggs");
                TestIndividualCare(map, species, path + ".care");
                TestKeepers(map, species, path + ".keepers");
                KeeperAutomationChecks.Run(FreshMap(), species, path + ".auto");
                TestFeed(map, species, path + ".feed");
                TestRenovations(map, species, path + ".exhibits");
                TestPark(map, species, path);
                TestClock(species);
                TestShelter(map, species, path + ".shelter");
                TestReturns(map, species, path + ".returns");
                TestGiftHistory(map, species, path + ".gift");
                TestArrivalManifest(map, FreshMap());
                Require(Resources.Load<Texture2D>("ZooPortraits"), "animal portraits");
                Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == "Assets/ProjectZ/Scenes/HuntingGround.unity"), "hunting scene");
                Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == ZooShopScene.Path), "shop scene");
                TestOfficeScene();
                foreach (string sku in new[] { "Kiosk", "StaffOffice", "Shelter", "Bench",
                    "StreetLight", "FlowerBed_01", "FlowerBed_02", "FlowerBed_03", "FlowerBed_09", "FlowerBed_12" })
                    Require(Resources.Load<Texture2D>("ZooShop/"+sku), "shop art " + sku);
                ProjectZAccountReset.Check();
                Debug.Log("Zoo life PASS | 142 profiles, 45 distinct species and models, new and legacy parks, placement, obstacles, save recovery, edits, income, shifts & hunt transfer");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(sandbox);
                if (opened) EditorSceneManager.CloseScene(scene, true);
                foreach (var suffix in new[] { "", ".bak", ".damaged", ".tmp" })
                {
                    File.Delete(path + suffix);
                    File.Delete(path + ".parkTime" + suffix);
                    File.Delete(path + ".open" + suffix);
                    File.Delete(path + ".expansions" + suffix);
                    File.Delete(path + ".open.catch" + suffix);
                    File.Delete(path + ".capture" + suffix);
                    File.Delete(path + ".returns" + suffix);
                    File.Delete(path + ".gift" + suffix);
                    File.Delete(path + ".shelter" + suffix);
                    File.Delete(path + ".tickets" + suffix);
                    File.Delete(path + ".visitors" + suffix);
                    File.Delete(path + ".management" + suffix);
                    File.Delete(path + ".care" + suffix);
                    File.Delete(path + ".keepers" + suffix);
                    File.Delete(path + ".feed" + suffix);
                    File.Delete(path + ".exhibits" + suffix);
                    File.Delete(path + ".shop" + suffix);
                    File.Delete(path + ".staff" + suffix);
                    File.Delete(path + ".hunting" + suffix);
                    File.Delete(path + ".decor" + suffix);
                    File.Delete(path + ".amenities" + suffix);
                }
            }
        }

        static void TestOfficeScene()
        {
            const string path = ZooOfficeScene.Path;
            Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == path), "office scene in build");
            var office = SceneManager.GetSceneByPath(path);
            bool opened = !office.isLoaded;
            if (opened) office = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var roots = office.GetRootGameObjects();
                var host = roots.Select(r => r.GetComponent<ZooOfficeScene>()).Single(h => h);
                var camera = roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).Single();
                Require(host.enabled && camera.gameObject == host.gameObject && camera.orthographic &&
                    camera.cullingMask == 1 << 30 && !camera.targetTexture, "office scene camera");
                Require(!roots.Any(r => r.GetComponentInChildren<AudioListener>(true) ||
                    r.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) ||
                    r.GetComponentInChildren<ZooMapView>(true)), "office shares park input, audio and save");
                Debug.Log("ZL_OFFICE_SCENE PASS | active build entry, dedicated camera and shared park services");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(office, true);
            }
        }

        // Recreate the original map and its one rabbit only in the legacy fixtures.
        // Never seed during a reload: a broken migration must fail the corresponding test.
        static void SeedLegacyPark(ZooState data, ZooSpecies species)
        {
            data.customPark = false;
            data.goldUnits = 0;
            data.animals.Add(species.Starter());
        }

        static void SeedLegacyPark(ZooStore store, ZooSpecies species)
        {
            SeedLegacyPark(store.Data, species);
            Require(store.Save(), "write pre-opening park fixture");
        }

        // Existing gameplay fixtures rely on the four buildings that shipped with every v5 park.
        static void MigrateBuiltPark(ZooStore store, ZooSpecies species)
        {
            SeedLegacyPark(store.Data, species);
            store.Data.version = 5;
            Require(store.Save(), "write v5 park fixture");
            store.Load();
            Require(!store.Recovered && store.Data.version == ZooState.CurrentVersion &&
                store.Data.goldUnits == 0 && store.Data.edits.Count == 0, "migrate existing park without charging");
            Require(!store.Data.IsPurchased(Kind.Transport), "retire the original transport building");
            foreach (var kind in new[] { Kind.StaffOffice, Kind.Shelter, Kind.RestRoom })
                Require(store.Data.IsInstalled(kind) && store.Data.IsPurchased(kind) &&
                    !store.PurchaseBuilding(kind), "keep v5 facility " + kind);
        }

        // Simulate a pre-v9 plot at its original location, without recording a placement edit.
        static bool OpenLegacyPlot(ZooHerd herd, ZooPen pen)
        {
            // Old parks could already own every biome at level one. Preserve
            // that starting level for staff and admission tests. New unlocks
            // are exercised through real purchases in ZooOpeningChecks.
            if(!herd.Data.hunting.HasHabitat(pen.Region.environment))
                JsonUtility.FromJsonOverwrite("{\"latestGround\":4}",herd.Data.hunting);
            if (!herd.PurchaseLand(pen)) return false;
            var data = herd.Data;
            Require(data.landOrders.Remove(pen.Region.habitatId), "remove purchased plot from legacy storage");
            switch (pen.Region.environment)
            {
                case HabitatEnvironment.Grassland: data.meadowOpen = true; break;
                case HabitatEnvironment.Forest: data.forestOpen = true; break;
                case HabitatEnvironment.Waterside: data.shoreOpen = true; break;
                default: throw new InvalidOperationException("Unknown legacy plot");
            }
            Require(herd.Store.Save(), "save legacy plot");
            return true;
        }

        static void TestStaffMigration(Func<ZooMap> freshMap, ZooSpecies species, string path)
        {
            var map = freshMap();
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            SeedLegacyPark(store, species);
            void Reload()
            {
                Require(store.Save(), "staff migration fixture");
                store.Load();
                Require(!store.Recovered, "staff ownership loads directly");
            }
            store.Data.orders.Add(Kind.RestRoom);
            Reload();
            Require(store.Data.orders.SequenceEqual(new[] { Kind.StaffOffice }) &&
                !store.Data.IsInstalled(Kind.StaffOffice), "unplaced rest room becomes a staff order");
            store.Data.orders.Add(Kind.RestRoom);
            Reload();
            Reload();
            Require(store.Data.Gold == 15 && store.Data.orders.SequenceEqual(new[] { Kind.StaffOffice }),
                "duplicate unplaced room refunded once");

            store.Data.orders.Clear();
            store.Data.installed.Add(Kind.RestRoom);
            Reload();
            var old = new ZooPlacement(map);
            old.Restore(store);
            var room = old.Items.Single(i => i.facility && i.facility.kind == Kind.RestRoom);
            Require(store.Data.IsInstalled(Kind.StaffOffice) && room.Installed &&
                !old.Items.Single(i => i.facility && i.facility.kind == Kind.StaffOffice).Installed &&
                store.KeeperSlots > 0, "a lone rest room keeps its location and provides all staff services");

            // Simulate an earlier paid room installation made alongside the office.
            var cell = old.CellAt(room.Position);
            store.Data.installed.Add(Kind.StaffOffice);
            store.Data.edits.Add(new ZooEdit { install = true, objectId = room.facility.facilityId, q = cell.x, r = cell.y });
            Reload();
            Reload();
            var upgraded = new ZooPlacement(freshMap());
            upgraded.Restore(store);
            Require(store.Data.Gold == 30 && upgraded.Items.Single(i => i.facility && i.facility.kind == Kind.StaffOffice).Installed &&
                !upgraded.Items.Single(i => i.facility && i.facility.kind == Kind.RestRoom).Installed &&
                !upgraded.CanUndo && upgraded.ItemAt(cell) == null, "duplicate room refunded once and footprint released");
            Debug.Log("ZL_STAFF_MIGRATION PASS | old orders, sole building, replay, duplicate refund and footprint");
        }

        static void TestShop(Func<ZooMap> freshMap, ZooSpecies species, string path)
        {
            const long unit = 36000;
            var kinds = new[] { Kind.Shelter, Kind.StaffOffice };
            var map = freshMap();
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            SeedLegacyPark(store, species);
            var layout = new ZooPlacement(map);
            layout.Restore(store);
            ZooPlacement.Item Building(Kind kind) => layout.Items.Single(i => i.facility && i.facility.kind == kind);
            string grass = map.GetHabitats().Single(h => h.initiallyUnlocked).habitatId;
            var outside = new Vector2Int(800, 800);
            foreach (var kind in kinds)
            {
                var item = Building(kind);
                var home = layout.CellAt(item.Position);
                Require(!store.Data.IsPurchased(kind) && !store.Data.IsInstalled(kind) &&
                    !item.Installed && !item.root.gameObject.activeSelf && layout.ItemAt(home) == null,
                    "unbuilt facilities leave the ground free " + kind);
                Require(layout.Install(item, home, 0) != Problem.None && layout.Move(item, home, 1) != Problem.None,
                    "cannot bypass checkout with a map edit " + kind);
            }
            Require(store.Data.edits.Count == 0 && !store.PurchaseBuilding(Kind.Entrance) &&
                !store.PurchaseBuilding(Kind.Decoration) && !store.PurchaseBuilding(Kind.StaffOffice) &&
                !store.PurchaseKiosk() && !store.Data.kioskPending && store.Data.goldUnits == 0,
                "invalid merchandise and insufficient funds");
            Require(!store.PurchaseBuilding(Kind.Transport) && !store.Data.IsPurchased(Kind.Transport),
                "no transport building on a new account");
            long balance = 1500 * unit + 123;
            store.Data.goldUnits = balance;
            Require(store.Save(), "shop fixture balance");
            Require(!store.PurchaseBuilding(Kind.RestRoom) && !store.PurchaseFurniture(StaffFurniture.Bed) &&
                !Building(Kind.RestRoom).Installed && store.Data.goldUnits == balance, "only a placed staff building permits furnishing");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.PurchaseBuilding(Kind.StaffOffice) && !store.Data.IsPurchased(Kind.StaffOffice) &&
                    store.Data.goldUnits == balance, "failed payment rolls back ownership and gold");
            foreach (var kind in kinds)
            {
                balance -= ZooStore.BuildingPrice(kind) * unit;
                Require(store.PurchaseBuilding(kind) && !store.PurchaseBuilding(kind) && store.Data.goldUnits == balance,
                    "single charge " + kind);
            }
            store.Load();
            Require(!store.Recovered && store.Data.goldUnits == balance && store.Data.edits.Count == 0 &&
                !store.OpenRecruitment(grass, 0) && !store.Admit(store.Data.animals.Single(), 5),
                "paid buildings cannot be used before placement");
            foreach (var kind in kinds)
            {
                var item = Building(kind);
                var cell = layout.CellAt(item.Position);
                int turns = 0;
                Require(store.Data.IsPurchased(kind) && !store.Data.IsInstalled(kind) &&
                    !store.PurchaseBuilding(kind) && layout.Preview(item, cell, 0).valid,
                    "resume placement at authored site " + kind);
                if (kind == Kind.StaffOffice)
                {
                    // The shared office has larger stairs. Check all orientations in preview,
                    // then actually install a turned office and replay its road from disk below.
                    var candidates = map.GetSurfaceTiles().Where(t => t.level == 0 && t.kind == MapTileKind.Decoration)
                        .OrderBy(t => t.transform.position.sqrMagnitude).Select(t => t.coordinate)
                        .Where(c => c != layout.CellAt(item.Position)).ToArray();
                    turns = 1;
                    for (int turn = 0; turn < 6; ++turn)
                    {
                        var plan = candidates.Select(c => layout.Preview(item, c, turn))
                            .First(p => p.valid && p.connection.Count > 0);
                        ZooPlacementChecks.CheckOfficeFront(layout, plan);
                        if (turn == turns) cell = layout.CellAt(plan.position);
                    }
                }
                int edits = store.Data.edits.Count;
                Require(layout.Install(item, outside, turns) != Problem.None, "reject invalid site " + kind);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(layout.Install(item, cell, turns) == Problem.Storage, "blocked installation save " + kind);
                Require(!item.Installed && !item.root.gameObject.activeSelf && !store.Data.IsInstalled(kind) &&
                    store.Data.IsPurchased(kind) && store.Data.edits.Count == edits && store.Data.goldUnits == balance,
                    "failed placement stays paid but inactive " + kind);
                Require(layout.InstallFinished(store, item, cell, turns) == Problem.None && item.Installed && item.root.gameObject.activeSelf &&
                    store.Data.IsInstalled(kind) && layout.ItemAt(cell) == item && store.Data.edits.Last().install &&
                    layout.IsRoad(layout.CellAt(item.facility.accessPoint.position)), "activate on placement " + kind);
                Require(!layout.Undo() && layout.Install(item, cell, turns) != Problem.None &&
                    !store.PurchaseBuilding(kind) && store.Data.edits.Count == edits + 1 && store.Data.goldUnits == balance,
                    "no duplicate placement or refund by undo " + kind);
            }
            var room = Building(Kind.StaffOffice);
            Require(store.Data.edits.Last().frontSteps, "new staff office uses front steps after reload");
            var at = room.Position;
            var roads = layout.Roads.ToHashSet();
            var road = map.GetSurfaceTiles().First(t => t.kind == MapTileKind.Decoration &&
                layout.CheckRoad(t.coordinate, false) == Problem.None).coordinate;
            Require(layout.Road(road, false) == Problem.None && layout.Undo() && !layout.CanUndo &&
                layout.Roads.ToHashSet().SetEquals(roads), "undo edits up to the last installation");
            Require(store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)) &&
                store.OpenRecruitment(grass, 0) && store.HireCandidate(store.Data.applicants[1]) &&
                store.Admit(store.Data.animals.Single(), 5),
                "office and shelter work immediately");
            balance -= (store.ShelterFee(store.Data.animals.Single()) + store.Data.keepers.Single().DailyWage) * unit;
            var restored = new ZooPlacement(freshMap());
            store.Load();
            restored.Restore(store);
            Require(!store.Recovered && store.Data.goldUnits == balance && store.Data.edits.Count == kinds.Length &&
                !restored.CanUndo && restored.Items.Where(i => i.facility).All(i => i.facility.kind == Kind.RestRoom
                    ? !i.Installed && !i.root.gameObject.activeSelf : i.Installed && i.root.gameObject.activeSelf) &&
                restored.Roads.ToHashSet().SetEquals(roads) && restored.ItemAt(restored.CellAt(at)) is { Turns: 1 } saved &&
                saved.Position == at && saved.facility.kind == Kind.StaffOffice, "restore installations, rotation and paths");
            Debug.Log("ZL_SHOP PASS | payment, deferred placement, rollback, activation, save replay and undo");
        }

        static void TestHuntingCatalog(UnityEngine.UI.RawImage art)
        {
            var keys = new HashSet<string>();
            var korean = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var english = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void CheckLabel(HuntingOffer offer, bool ko, HashSet<string> names)
            {
                string name = offer.Name(ko);
                string effect = offer.Effect(ko);
                string locale = ko ? "ko" : "en";
                Require(!string.IsNullOrWhiteSpace(name) && name == name.Trim() && names.Add(name) &&
                    !name.Any(c => c >= '\u0370' && c <= '\u03ff') &&
                    (offer.Shelf != HuntingShelf.Rope || !name.Any(char.IsDigit)),
                    $"unique hunting name without grade codes {locale} / {offer.Key} ({name})");
                Require(!string.IsNullOrWhiteSpace(effect) && effect.Trim() != name,
                    $"hunting effect {locale} / {offer.Key}");
            }
            void Shelf<T>(HuntingShelf shelf, Tool tool, IReadOnlyList<T> variants, string sheet, int columns)
            {
                var texture = Resources.Load<Texture2D>("ZooShop/" + sheet);
                int rows = variants.Count / columns;
                Require(texture && rows * columns == variants.Count && texture.width >= 128 * columns &&
                    texture.height >= 128 * rows, "hunting sheet " + sheet);
                for (int i = 0; i < variants.Count; i++)
                {
                    int id = Convert.ToInt32(variants[i]);
                    bool ground = shelf == HuntingShelf.Grounds;
                    var offer = ground ? HuntingShop.Ground(id) : HuntingShop.Item(tool, id);
                    Require(offer != null && offer.Shelf == shelf && offer.Tile == i && keys.Add(offer.Key) &&
                        HuntingShop.Find(offer.Key) == offer &&
                        offer.Consumable == (!ground && shelf != HuntingShelf.Rope), $"hunting catalog {shelf} / {id}");
                    CheckLabel(offer, true, korean);
                    CheckLabel(offer, false, english);
                    art.texture = null;
                    art.uvRect = Rect.zero;
                    if (ground) HuntingShop.GroundArt(art, id);
                    else HuntingShop.Art(art, tool, id);
                    var uv = art.uvRect;
                    Require(art.texture == texture && !art.raycastTarget &&
                        Mathf.Approximately(uv.xMin * columns, i % columns) &&
                        Mathf.Approximately((1f - uv.yMax) * rows, i / columns) &&
                        Mathf.Approximately(uv.width * columns, 1) && Mathf.Approximately(uv.height * rows, 1),
                        "hunting illustration " + offer.Key);
                }
            }
            Shelf(HuntingShelf.Grounds, Tool.Move, new[] { 0, 2, 4 }, "Grounds", 3);
            Shelf(HuntingShelf.Rope, Tool.Rope, NdsRopeRules.Grades, "Cord", 3);
            Shelf(HuntingShelf.Ammo, Tool.Gun, HuntingGunKit.All, "Charges", 4);
            Shelf(HuntingShelf.Lures, Tool.Bait, HuntingFieldGear.BaitKinds, "Lure", 4);
            Shelf(HuntingShelf.Traps, Tool.Bait, HuntingFieldGear.TrapKinds, "Pods", 4);
            Shelf(HuntingShelf.Wire, Tool.Wire, HuntingFieldGear.WireKinds, "Reels", 3);
            Require(keys.Count == HuntingShop.Offers.Count, "all hunting products have gameplay IDs and artwork");
        }

        static void TestHuntingShop(ZooMap map, ZooSpecies species, string path)
        {
            const long unit = 36000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => 1800000000L);
            store.Load();
            SeedLegacyPark(store, species);
            var second = HuntingShop.Ground(2);
            var third = HuntingShop.Ground(4);
            var rope = HuntingShop.Item(Tool.Rope, (int)NdsRopeGrade.DigiBeta);
            var ammo = HuntingShop.Item(Tool.Gun, (int)HuntingGunId.HandBeta);
            var lure = HuntingShop.Item(Tool.Bait, (int)HuntingFieldGear.BaitKinds[1]);
            var trap = HuntingShop.Item(Tool.Bait, (int)HuntingFieldGear.TrapKinds[0]);
            var wire = HuntingShop.Item(Tool.Wire, (int)HuntingFieldGear.WireKinds[1]);
            bool Starter(HuntingInventory initial) => initial.LatestGround == 0 && initial.HasGround(0) && !initial.HasGround(2) &&
                initial.HasItem(Tool.Rope, (int)NdsRopeGrade.DigiAlpha) &&
                HuntingShop.Offers.All(o => initial.Count(o) == (o.Price == 0 ? 1 : 0));
            store.Data.goldUnits = 0;
            Require(Starter(store.Data.hunting) && !store.PurchaseHunting(second.Key) && !store.PurchaseHunting(ammo.Key) &&
                store.Data.goldUnits == 0 && store.Data.hunting.Count(ammo) == 0, "basic rope only and insufficient funds");

            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var animal = store.Data.animals.Single();
            store.Data.goldUnits = 1000 * unit + 123;
            Require(herd.Place(animal, grass, herd.Suggest(animal, grass)) == Reject.None &&
                store.PurchaseDecoration("Bench"), "v7 park with an occupied exhibit and a stored bench");
            string bench = store.Data.decorations.Single().id;
            long balance = store.Data.goldUnits;
            var legacy = JObject.Parse(File.ReadAllText(path));
            legacy["version"] = 7;
            foreach (JObject resident in legacy["animals"]) resident.Remove("needs");
            legacy.Remove("hunting");
            File.WriteAllText(path, legacy.ToString());
            store.Load();
            var bag = store.Data.hunting;
            Require(!store.Recovered && store.Data.version == ZooState.CurrentVersion && Starter(bag) &&
                store.Data.goldUnits == balance && Starter(HuntingShop.ReadOwned(path)), "migrate v7 and publish starter inventory");
            Require(bag.HasHabitat(HabitatEnvironment.Grassland) && !bag.HasHabitat(HabitatEnvironment.Forest) &&
                !bag.HasHabitat(HabitatEnvironment.Waterside) && !bag.HasHabitat(HabitatEnvironment.Ocean), "only grassland initially");
            foreach (var item in HuntingShop.Offers.Where(o => o.Price > 0))
            {
                store.Data.zooLevel = item.RequiredLevel - 1;
                Require(item.RequiredLevel >= 2 && !bag.Unlocked(item, store.Data.zooLevel) &&
                    !store.PurchaseHunting(item.Key) && store.Data.goldUnits == balance && bag.Count(item) == 0,
                    "level blocks purchases before unlock " + item.Key);
                store.Data.zooLevel++;
                Require(bag.Unlocked(item, store.Data.zooLevel) == (item != third) && bag.Count(item) == 0,
                    "unlock never grants inventory " + item.Key);
            }
            store.Data.zooLevel = HuntingShop.Offers.Max(o => o.RequiredLevel);
            Require(!store.PurchaseHunting(null) && !store.PurchaseHunting("missing") && !store.PurchaseHunting(third.Key) &&
                !store.PurchaseHunting(HuntingShop.Ground(0).Key) && !store.PurchaseHunting(second.Key, 2) &&
                !store.PurchaseHunting(rope.Key, 2) && !store.PurchaseHunting(ammo.Key, 0) && !store.PurchaseHunting(ammo.Key, 100) &&
                !store.PurchaseHunting(lure.Key, 100) && bag.Count(ammo) == 0 &&
                bag.LatestGround == 0 && store.Data.goldUnits == balance, "reject skipped islands, duplicate licenses and invalid quantities");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.PurchaseHunting(second.Key) && !store.PurchaseHunting(ammo.Key, 3) &&
                    bag.LatestGround == 0 && bag.Count(ammo) == 0 && store.Data.goldUnits == balance, "failed hunting purchases roll back");

            void Buy(HuntingOffer item, int quantity = 1)
            {
                int before = bag.Count(item);
                balance -= item.Price * quantity * unit;
                Require(store.PurchaseHunting(item.Key, quantity) && bag.Count(item) == before + quantity &&
                    store.Data.goldUnits == balance, "hunting purchase " + item.Key);
            }
            Buy(second);
            Require(bag.HasGround(0) && bag.HasHabitat(HabitatEnvironment.Forest) &&
                !bag.HasHabitat(HabitatEnvironment.Waterside) && !store.PurchaseHunting(second.Key),
                "second island unlocks once");
            Buy(third);
            Require(bag.HasHabitat(HabitatEnvironment.Waterside) && HuntingShop.ReadOwned(path).HasHabitat(HabitatEnvironment.Forest),
                "both additional habitat purchases are now enabled");
            Buy(rope);
            var starterAmmo = HuntingShop.Item(Tool.Gun, (int)HuntingGunId.HandAlpha);
            Buy(starterAmmo, 10);
            Buy(ammo);
            Require(HuntingShop.ReadOwned(path).Count(ammo) == 1, "first ammo purchase persists exactly one unit");
            Buy(ammo);
            Buy(lure, 2);
            Buy(trap);
            Buy(wire);
            Require(!store.PurchaseHunting(rope.Key) && !store.PurchaseHunting(third.Key) &&
                store.Data.goldUnits == balance, "permanent products never charge twice");

            var field = HuntingShop.ReadOwned(path);
            var stale = HuntingShop.ReadOwned(path);
            Require(field.HasGround(4) && !field.HasGround(3) && !field.TrySpend(rope.Tool, rope.Variant) &&
                field.Count(rope) == 1 && field.Count(ammo) == 2, "permanent rope and two individual ammo purchases");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!field.TrySpend(trap.Tool, trap.Variant) && field.Count(trap) == 1 &&
                    HuntingShop.ReadOwned(path).Count(trap) == 1, "failed field save restores last unit");

            var fixture = new GameObject("HuntingShopChecks", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                TestHuntingCatalog(fixture.AddComponent<UnityEngine.UI.RawImage>());
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var kit = new HuntingGunKit(99);
                var gear = fixture.AddComponent<HuntingFieldGear>();
                foreach (var target in new object[] { kit, gear })
                    target.GetType().GetMethod("BindInventory", flags).Invoke(target, new object[] { field });
                Require(kit.Select((HuntingGunId)ammo.Variant) && kit.Ammo == 2 && kit.AmmoFor(HuntingGunId.HandAlpha) == 10 &&
                    gear.Remaining((HuntingFieldItemKind)lure.Variant) == 2 && gear.Remaining((HuntingFieldItemKind)wire.Variant) == 1,
                    "field adapters use purchased stock, not fixture defaults");
                var debit = typeof(HuntingGunKit).GetMethod("TrySpendCartridge", flags);
                var time = new object[] { 1d };
                Require((HuntingGunFireState)debit.Invoke(kit, time) == HuntingGunFireState.Fired &&
                    (HuntingGunFireState)debit.Invoke(kit, time) != HuntingGunFireState.Fired && kit.Ammo == 1 &&
                    kit.AmmoFor(HuntingGunId.HandAlpha) == 10, "one debit per accepted use, isolated by variant");
                var spend = typeof(HuntingFieldGear).GetMethod("TrySpend", flags);
                bool Use(HuntingOffer item) => (bool)spend.Invoke(gear, new object[] { (HuntingFieldItemKind)item.Variant });
                Require(Use(lure) && Use(trap) && !Use(trap) && Use(wire) && !Use(wire) &&
                    gear.Remaining((HuntingFieldItemKind)lure.Variant) == 1, "single-use gear cannot overspend");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
            Require(!stale.TrySpend(lure.Tool, lure.Variant) && stale.Count(lure) == 2, "old session cannot overwrite newer inventory");
            store.Load();
            bag = store.Data.hunting;
            Require(!store.Recovered && bag.Count(ammo) == 1 && bag.Count(lure) == 1 && bag.Count(wire) == 0 &&
                bag.Count(trap) == 0 && bag.Count(rope) == 1 && bag.HasGround(2) && bag.HasGround(4) &&
                store.Data.goldUnits == balance && store.Data.decorations.Single().id == bench &&
                store.Data.animals.Single().id == animal.id && store.Data.animals.Single().habitatId == grass.Region.habitatId,
                "reloading preserves depleted supplies, balance, exhibit and decoration");
            Buy(trap);
            Require(HuntingShop.ReadOwned(path).Count(trap) == 1, "restock a depleted consumable");
            field = HuntingShop.ReadOwned(path);
            Require(field.TrySpend(ammo.Tool, ammo.Variant) && !field.TrySpend(ammo.Tool, ammo.Variant),
                "last ammo unit can only be spent once");
            store.Load();
            bag = store.Data.hunting;
            Require(bag.Count(ammo) == 0 && bag.Count(starterAmmo) == 10, "reloading retains empty and existing ammo stocks");
            var ammoOffers = HuntingShop.Offers.Where(o => o.Shelf == HuntingShelf.Ammo).ToArray();
            Require(ammoOffers.Length == 12, "all twelve ammo variants are for sale");
            foreach (var offer in ammoOffers)
            {
                Buy(offer);
                Buy(offer, offer == starterAmmo ? 99 : 2);
            }
            store.Load();
            bag = store.Data.hunting;
            Require(!store.Recovered && store.Data.goldUnits == balance && ammoOffers.All(o => bag.Count(o) == (o == starterAmmo ? 110 : 3)),
                "single and bulk ammo purchases add exactly the requested units to existing stocks");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.PurchaseHunting(starterAmmo.Key, 2) && bag.Count(starterAmmo) == 110 &&
                    store.Data.goldUnits == balance && HuntingShop.ReadOwned(path).Count(starterAmmo) == 110,
                    "failed bulk purchase preserves existing ammo and balance");
            balance = store.Data.goldUnits = 2 * ammo.Price * unit - 1;
            Require(!store.PurchaseHunting(ammo.Key, 2) && bag.Count(ammo) == 3 && store.Data.goldUnits == balance,
                "insufficient balance rejects the entire quantity without a partial purchase");
            Buy(ammo);
            Require(HuntingShop.ReadOwned(path).Count(ammo) == 4, "a smaller affordable order persists after rejection");
            var profiles = HuntingSpeciesTable.Load();
            var found = new HashSet<string>();
            var grounds = HuntingGroundTable.Load();
            foreach (var region in HuntingShop.Offers.Where(o => o.Ground))
            for (int season = 0; season < NdsEncounterRules.SeasonsPerYear; season++)
            for (int time = 0; time < 2; time++)
            foreach (var ticket in grounds.For(region.Variant + time, season * 11520L).Entries)
            {
                var profile = profiles.Get(ticket.ProfileId);
                Require(profile.VisualPrefabKey == ticket.Model &&
                    bag.HasHabitat(ZooSpecies.EnvironmentFor(ticket.Model)), "available zoo habitat for " + ticket.Model);
                found.Add(profile.VisualPrefabKey);
            }
            Require(found.Count == 45 && found.Count == species.SpeciesCount, "all zoo species available after opening");
            Debug.Log("ZL_HUNTING_SHOP PASS | 45 species with independent habitats, initial rope only, level gates, v7 migration, island order, ammo quantities 1–99, consumption and rollback");
        }

        static void TestDecorations(Func<ZooMap> freshMap, ZooSpecies species, string path)
        {
            const long unit = 36000;
            var map = freshMap();
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            SeedLegacyPark(store, species);
            var layout = new ZooPlacement(map);
            layout.Restore(store);
            Require(!store.PurchaseDecoration("Bench"), "insufficient decoration funds");
            store.Data.goldUnits = (68 + ZooStore.BuildingPrice(Kind.StaffOffice) +
                ZooKiosk.BuildCost + ZooStore.BuildingPrice(Kind.Shelter)) * unit + 123;
            var shelter = layout.Items.Single(i => i.facility && i.facility.kind == Kind.Shelter);
            Require(store.PurchaseBuilding(Kind.Shelter) &&
                layout.InstallFinished(store, shelter, layout.CellAt(shelter.Position), 0) == Problem.None &&
                store.PurchaseBuilding(Kind.StaffOffice) && store.PurchaseKiosk(), "set up v6 orders");
            store.Data.version = 6;
            Require(store.Save(), "write v6 fixture");
            store.Load();
            long balance = 68 * unit + 123;
            Require(!store.Recovered && store.Data.version == ZooState.CurrentVersion &&
                store.Data.installed.SequenceEqual(new[] { Kind.Shelter }) &&
                store.Data.orders.SequenceEqual(new[] { Kind.StaffOffice }) &&
                store.Data.edits.Single().install && store.Data.kioskPending &&
                store.Data.decorations.Count == 0 && store.Data.goldUnits == balance,
                "v6 migration preserves exact inventory and installations");

            int score = store.Data.Management(store.Now).Score;
            Require(ZooStore.DecorationPrice(null) == -1 && !store.PurchaseDecoration("FlowerBed_07") &&
                !store.PurchaseDecoration("bench"), "reject unknown decoration");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.PurchaseDecoration("Bench") && store.Data.decorations.Count == 0 &&
                    store.Data.goldUnits == balance, "failed decoration purchase rolls back");
            var skus = new[] { "Bench", "StreetLight", "FlowerBed_01", "FlowerBed_02", "FlowerBed_03",
                "FlowerBed_09", "FlowerBed_12" };
            foreach (string sku in skus)
            {
                int price = sku == "Bench" ? 5 : sku == "StreetLight" ? 6 : 4;
                balance -= price * unit;
                Require(Resources.Load<GameObject>("ZooDecor/" + sku) && ZooStore.DecorationPrice(sku) == price &&
                    store.PurchaseDecoration(sku) &&
                    store.Data.goldUnits == balance, "one paid pending copy of " + sku);
            }
            string id = store.Data.decorations.Single(d => d.sku == "Bench").id;
            store.Load();
            Require(!store.Recovered && store.Data.decorations.Count == skus.Length &&
                store.Data.decorations.All(d => !d.installed) && store.Data.edits.Count == 1 &&
                store.Data.goldUnits == balance && store.Data.Management(store.Now).Score == score,
                "stored decorations have no map or management effects");
            var bench = layout.Decoration(id);
            Require(bench != null && !bench.Installed && !bench.root.gameObject.activeSelf, "held bench is hidden");
            var cells = map.GetSurfaceTiles().Where(t => t.level == 0 && t.kind == MapTileKind.Decoration)
                .OrderBy(t => t.transform.position.sqrMagnitude).Select(t => t.coordinate).ToArray();
            var first = cells.First(c => layout.Preview(bench, c, 0).valid);
            Require(layout.Move(bench, first, 0) != Problem.None &&
                layout.Install(bench, new Vector2Int(800, 800), 0) != Problem.None, "invalid decoration site");
            int roads = layout.Roads.Count;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(layout.Install(bench, first, 0) == Problem.Storage, "blocked decoration placement save");
            Require(!bench.Installed && !store.Data.decorations.Any(d => d.installed) &&
                store.Data.edits.Count == 1 && store.Data.goldUnits == balance &&
                layout.Install(bench, first, 0) == Problem.None && bench.Installed && bench.root.gameObject.activeSelf &&
                layout.ItemAt(first) == bench && !layout.CanUndo && store.Data.edits.Last().objectId == id &&
                store.Data.decorations.Single(d => d.installed).id == id, "activate decoration exactly once");
            Require(store.PurchaseDecoration("Bench"), "repeat after placement");
            balance -= 5 * unit;
            string held = store.Data.decorations.Single(d => d.sku == "Bench" && !d.installed).id;
            Require(held != id && layout.Install(layout.Decoration(held), first, 0) != Problem.None,
                "distinct decoration instances cannot overlap");
            var second = cells.First(c => c != first && layout.Preview(bench, c, 1).valid);
            Require(layout.Move(bench, second, 1) == Problem.None && layout.Undo() && layout.ItemAt(first) == bench &&
                layout.Move(bench, second, 1) == Problem.None && layout.Roads.Count == roads,
                "relocate and undo a decoration without adding paths");
            store.Load();
            var restored = new ZooPlacement(freshMap());
            restored.Restore(store);
            var placed = restored.Decoration(id);
            Require(!store.Recovered && placed.Installed && placed.root.gameObject.activeSelf &&
                restored.ItemAt(second) == placed && placed.Turns == 1 && !restored.Decoration(held).Installed &&
                store.Data.goldUnits == balance && store.Data.Management(store.Now).Score == score+ZooDecoration.FirstPlacementXp,
                "restore the correct bench and retain the unplaced copy");
            store.Data.decorations.Single(d => d.id == held).installed = true;
            Require(store.Save(), "write invalid decoration ownership fixture");
            store.Load();
            Require(store.Recovered && !store.Data.decorations.Single(d => d.id == held).installed &&
                store.Data.goldUnits == balance, "reject missing installation and recover valid inventory");
            store.Data.goldUnits = 1000*unit;
            for(int i=2;i<5;i++) Require(store.PurchaseDecoration("Bench"), "stock five benches");
            Require(!store.PurchaseDecoration("Bench") && store.Data.DecorationCount("Bench")==5,"sixth bench refused");
            var next=restored.Decoration(held);
            var free=cells.First(c=>restored.Preview(next,c,0).valid);
            Require(restored.Install(next,free,0)==Problem.None &&
                store.Data.DecorationXp==2*ZooDecoration.FirstPlacementXp,"two rewards for two copies");
            using(File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                Require(restored.StoreDecoration(placed)==Problem.Storage && placed.Installed,"failed return rolls back");
            Require(restored.StoreDecoration(placed)==Problem.None && restored.StoreDecoration(next)==Problem.None &&
                !restored.CanUndo && store.Data.DecorationXp==2*ZooDecoration.FirstPlacementXp,"storage retains both rewards");
            store.Load();
            restored=new ZooPlacement(freshMap());
            restored.Restore(store);
            Require(!store.Recovered && restored.Install(restored.Decoration(id),second,1)==Problem.None &&
                restored.Install(restored.Decoration(held),free,0)==Problem.None &&
                store.Data.DecorationXp==2*ZooDecoration.FirstPlacementXp,"replacing the same two grants zero");
            foreach(var order in store.Data.decorations.Where(d=>d.sku=="Bench" && !d.rewarded).ToArray())
            {
                var piece=restored.Decoration(order.id);
                var at=cells.First(c=>restored.Preview(piece,c,0).valid);
                Require(restored.Install(piece,at,0)==Problem.None,"first placement of stored copy");
            }
            for(int i=0;i<5;i++) Require(store.PurchaseDecoration("CherryTree"),"stock five landscape items");
            Require(!store.PurchaseDecoration("CherryTree") && store.Data.DecorationXp==5*ZooDecoration.FirstPlacementXp,
                "landscape purchase cap and no unplaced rewards");
            store.Load();
            new ZooPlacement(freshMap()).Restore(store);
            Require(!store.Recovered && store.Data.DecorationXp==5*ZooDecoration.FirstPlacementXp,"all five rewards persist once");
            Debug.Log("ZL_DECOR_XP PASS | 5 copies, place 2, recover 2, replace 2, 0 extra rewards, place remaining 3, saved total 5");
            Debug.Log("ZL_DECOR PASS | v6 migration, purchase, storage, rollback, installation, copies and replay");
        }

        static void TestRenovations(ZooMap map, ZooSpecies species, string path)
        {
            const int minute = ZooVisits.SecondsPerMinute;
            const long unit = 36000;
            long clock = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => clock);
            store.Load();
            SeedLegacyPark(store, species);
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var forest = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Forest);
            ZooCare Care(ZooPen pen) => store.Data.Care(pen.Region.habitatId);
            long Remaining() => store.Data.RenovationRemaining(store.Now);
            bool Idle() => !store.Data.HasRenovation && store.Data.renovationStarted == 0 &&
                store.Data.renovationUntil == 0 && Remaining() == 0;

            Require(Idle() && Care(grass).ExhibitLevel == 1 && Care(grass).RenovationCost == 25 &&
                Care(grass).RenovationSeconds == minute, "starter exhibit and quote");
            store.Data.goldUnits = 25 * unit - 1;
            Require(!herd.Renovate(grass, 1) && Idle() &&
                store.Data.goldUnits == 25 * unit - 1 && Care(grass).ExhibitLevel == 1, "insufficient renovation funds");

            // Preserve the fractional wallet of a legacy save through every transaction.
            long balance = 600 * unit + 123;
            store.Data.goldUnits = balance;
            store.Data.animals.Single().habitatId = grass.Region.habitatId;
            store.Data.animals.Single().lastMealAt = store.Now - ZooAnimal.SecondsPerPoint * 5;
            store.Data.feedStock[0] = 1;
            Require(store.Tend(store.Data.animals.Single(), true), "begin partial care before renovation");
            Require(!herd.Renovate(forest, 1) && !herd.IsOpen(forest) && Idle() &&
                store.Data.goldUnits == balance, "locked habitat cannot be renovated");
            balance -= herd.Cost(forest) * unit;
            Require(OpenLegacyPlot(herd, forest) && store.Data.goldUnits == balance, "open a second exhibit");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!herd.Renovate(grass, 1) && Idle() && Care(grass).ExhibitLevel == 1 &&
                    store.Data.goldUnits == balance, "failed start releases slot and refunds payment");
            store.Load();
            Require(!store.Recovered && Idle() && Care(grass).ExhibitLevel == 1 && store.Data.goldUnits == balance,
                "failed renovation preserves previous snapshot");

            long start = clock;
            balance -= 25 * unit;
            Require(herd.Renovate(grass, 1) && store.Data.HasRenovation &&
                store.Data.renovationHabitat == grass.Region.habitatId && store.Data.renovationStarted == start &&
                store.Data.renovationUntil == start + minute && Remaining() == minute && Care(grass).ExhibitLevel == 1 &&
                store.Data.goldUnits == balance, "pay at start and keep the basic exhibit");
            Require(store.Data.Management(clock).Facilities == 0, "no score for unfinished construction");
            Require(!herd.Renovate(grass, 1) && !herd.Renovate(forest, 1) && store.Data.goldUnits == balance,
                "duplicate and competing confirmations share one slot");
            clock += minute / 2;
            store.Load();
            Require(!store.Recovered && Remaining() == minute - minute / 2 && Care(grass).ExhibitLevel == 1 &&
                !herd.Renovate(forest, 1) && store.Data.goldUnits == balance, "resume the occupied slot");
            store.Data.Settle(clock);
            Require(store.Save(), "save elapsed construction time");
            clock = start - minute;
            store.Load();
            Require(Remaining() == minute - minute / 2, "clock regression cannot extend construction");
            clock = start + minute - 1;
            Require(Remaining() == 1 && store.CompleteRenovation(out var id) && id == null &&
                Care(grass).ExhibitLevel == 1 && !herd.Renovate(forest, 1) && store.Data.RushPrice(clock) == 1,
                "slot held through the final tick");
            clock++;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.CompleteRenovation(out _) && store.Data.HasRenovation &&
                    Care(grass).ExhibitLevel == 1 && store.Data.goldUnits == balance, "failed completion keeps paid job");
            Require(store.CompleteRenovation(out id) && id == grass.Region.habitatId &&
                Care(grass).ExhibitLevel == 2 && Idle() && store.Data.goldUnits == balance, "retry completion at deadline");
            Require(store.Data.Management(clock).Facilities == 10, "score once on construction completion");
            Require(store.CompleteRenovation(out id) && id == null && !herd.Renovate(grass, 1) &&
                Care(grass).ExhibitLevel == 2 && Idle() && store.Data.goldUnits == balance, "stale confirmation after completion");
            store.Load();
            Require(!store.Recovered && Care(grass).ExhibitLevel == 2 && store.Data.animals.Single().fed &&
                Care(grass).RenovationCost == 75 && Care(grass).RenovationSeconds == 5 * minute, "second quote and care state");

            balance -= 75 * unit;
            Require(herd.Renovate(grass, 2) && Remaining() == 5 * minute && store.Data.RushPrice(clock) == 5 &&
                store.Data.goldUnits == balance,
                "second upgrade reserves the released slot");
            clock += 5 * minute - 1;
            store.Load();
            Require(Remaining() == 1 && Care(grass).ExhibitLevel == 2 && !herd.Renovate(forest, 1),
                "offline construction does not finish early");
            clock += ZooVisits.SecondsPerDay;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                store.Load();
                Require(!store.Recovered && store.Data.HasRenovation && Remaining() == 0 &&
                    Care(grass).ExhibitLevel == 2 && store.Data.goldUnits == balance, "retry a blocked offline completion");
            }
            store.Load();
            Require(!store.Recovered && Idle() && store.RenovatedOnLoad == grass.Region.habitatId &&
                Care(grass).ExhibitLevel == 3 && Care(forest).ExhibitLevel == 1 &&
                store.Data.goldUnits == balance, "offline completion");
            store.Load();
            Require(Care(grass).RenovationCost == 0 && Care(grass).RenovationSeconds == 0 &&
                !herd.Renovate(grass, 3) && Idle() && Care(grass).ExhibitLevel == 3 && store.Data.goldUnits == balance,
                "maximum exhibit level persists without another charge");

            balance -= 25 * unit;
            Require(herd.Renovate(forest, 1) && store.Save(), "use slot at another habitat and back up");
            store.Data.renovationUntil = store.Data.renovationStarted - 1;
            store.Data.goldUnits = 0;
            File.WriteAllText(path, JsonUtility.ToJson(store.Data));
            store.Load();
            Require(store.Recovered && store.Data.renovationHabitat == forest.Region.habitatId &&
                Remaining() == minute && store.Data.goldUnits == balance, "corrupt timer restores paid job and wallet together");
            clock += minute;
            Require(store.CompleteRenovation(out id) && id == forest.Region.habitatId && store.Save(),
                "finish the restored job");

            // The old fourth tier is legal only in legacy snapshots.
            Care(grass).exhibitUpgrades = 3;
            store.Data.goldUnits = 0;
            File.WriteAllText(path, JsonUtility.ToJson(store.Data));
            store.Load();
            Require(store.Recovered && Care(grass).ExhibitLevel == 3 && Care(forest).ExhibitLevel == 2 &&
                store.Data.goldUnits == balance, "recover independent exhibit levels and wallet together");
            store.Data.version = 3;
            store.Data.animals.Single().needs = default;
            store.Data.animals.Single().fed = false;
            Care(grass).fed = true;
            Care(grass).exhibitUpgrades = 3;
            File.WriteAllText(path, JsonUtility.ToJson(store.Data));
            store.Load();
            Require(!store.Recovered && store.Data.version == ZooState.CurrentVersion && Idle() && Care(grass).exhibitUpgrades == 2 &&
                Care(forest).ExhibitLevel == 2 && store.Data.animals.Single().fed && store.Data.goldUnits == balance,
                "migrate previous top tier without changing wallet or care");
            Debug.Log("ZL_EXHIBITS PASS | three stages, single slot, timed and offline upgrades, rollback, migration and recovery");
        }

        static void TestPark(ZooMap map, ZooSpecies species, string path)
        {
            ZooStore Read()
            {
                var result = new ZooStore(path, species, map.GetHabitats());
                result.Load();
                return result;
            }
            var store = Read();
            SeedLegacyPark(store, species);
            var data = store.Data;
            var first = data.animals.Single();
            Require(data.Gold == 0 && data.starterGranted && first.prefabKey == "Rabbit" && !first.Exhibited, "starter");
            Require(Read().Data.animals.Single().id == first.id, "duplicate starter");
            var model = new ZooPlacement(map);
            model.Restore(store);
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var locked = herd.Pens.First(p => !p.Region.initiallyUnlocked);
            var spot = herd.Suggest(first, grass);
            var other = species.Create(first.speciesId, "보리", HabitatEnvironment.Forest);
            Require(other.id != first.id && other.name != first.name, "individual identity");
            Require(herd.Check(other, locked, spot) == Reject.Ownership, "ownership");
            Require(herd.Check(first, locked, spot) == Reject.Locked, "locked");
            data.animals.Add(other);
            Require(herd.Check(other, grass, spot) == Reject.Environment, "environment");
            other.allowed = first.allowed.ToArray();
            Require(herd.Check(first, grass, spot + Vector3.right * 45) == Reject.Space, "outside fence");
            Require(!grass.Fits(spot, 100), "body radius");
            Require(herd.Place(first, grass, spot) == Reject.None, "place");
            int cap = grass.Region.capacity;
            grass.Region.capacity = 1;
            Require(herd.Check(other, grass, spot) == Reject.Capacity, "capacity before collision");
            Require(herd.Check(first, grass, spot) == Reject.None, "own space");
            grass.Region.capacity = cap;
            Require(herd.Check(other, grass, spot) == Reject.Space, "body collision");
            data.animals.Remove(other);
            Require(store.Save(), "write");
            var tile = map.GetSurfaceTiles().First(t => t.level == 0 && t.kind == MapTileKind.Decoration &&
                model.CheckRoad(t.coordinate, false) == Problem.None);
            Require(model.Road(tile.coordinate, false) == Problem.None && Read().Data.edits.Single().Cell == tile.coordinate, "save path");
            Require(model.Undo() && Read().Data.edits.Count == 0, "save undo");
            // A simulated write error must leave the world and its history untouched.
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Require(model.Road(tile.coordinate, false) == Problem.Storage && !model.CanUndo &&
                    !model.IsRoad(tile.coordinate) && data.edits.Count == 0, "failed layout save");
                Require(herd.Place(other, grass, spot) == Reject.Ownership, "invalid animal");
                var newSpot = grass.Cells.First(c => (c-spot).magnitude > .4f && herd.Free(first, grass, c));
                Require(herd.Place(first, grass, newSpot) == Reject.Save && first.Offset == spot, "failed animal save");
            }
            Require(store.Save(), "restore writes");
            first.allowed = new[] { HabitatEnvironment.Forest };
            File.WriteAllText(path, JsonUtility.ToJson(data));
            Require(Read().Recovered, "reject incompatible resident before publishing the snapshot");
            first.allowed = new[] { HabitatEnvironment.Grassland };
            for (int i = 0; i < cap; i++)
            {
                var copy = species.Starter();
                copy.habitatId = grass.Region.habitatId;
                data.animals.Add(copy);
            }
            File.WriteAllText(path, JsonUtility.ToJson(data));
            Require(Read().Recovered, "reject too many residents in a single habitat");
            data.animals.RemoveRange(1, cap);
            File.WriteAllText(path, "{broken");
            var recovered = Read();
            var animal = recovered.Data.animals.Single();
            Require(recovered.Recovered && animal.id == first.id && animal.Offset == spot && animal.Exhibited, "corrupt snapshot recovery");
            Require(recovered.Save() && Read().Data.animals.Single().id == first.id, "republish backup");
            File.WriteAllText(path, "{}");
            File.WriteAllText(path + ".bak", "{}");
            bool failed = false;
            try { Read(); }
            catch (InvalidDataException) { failed = true; }
            Require(failed && File.ReadAllText(path) == "{}", "unreadable state preserved");
        }

        static void TestReturns(ZooMap map, ZooSpecies species, string path)
        {
            ZooStore Read()
            {
                var s = new ZooStore(path, species, map.GetHabitats());
                s.Load();
                return s;
            }
            var doc = new HuntingCaptureArchive.Document { version = 1, hunts = new() };
            var hunt = new HuntingCaptureArchive.Hunt { id = "first", animals = new() };
            doc.hunts.Add(hunt);
            foreach (var id in new[] { "nds_013", "nds_013", "nds_009", "nds_020", "animal_rabbit", "unknown" })
                hunt.animals.Add(new HuntingCaptureArchive.Animal { animalId = id, capacityCost = 8 });
            var store = Read();
            MigrateBuiltPark(store, species);
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.Import(doc, out _) && store.Data.animals.Count == 1, "rollback failed import");
            Require(store.Import(doc, out int skipped) && skipped == 1, "read current and earlier animal IDs");
            store = Read();
            var list = store.Data.animals;
            Require(list.Count == 6 && list.Count(a => a.pending) == 5, "restore arrivals");
            var sexes = list.Select(a => a.Female).ToArray();
            Require(list[1].id != list[2].id && list[1].speciesId == list[2].speciesId &&
                list[1].captureIndex == 0 && list[2].captureIndex == 1, "duplicate species in one hunt");
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var forest = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Forest);
            var shore = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Waterside);
            Require(!OpenLegacyPlot(herd, forest) && !herd.IsOpen(forest), "no auto purchase");
            Require(herd.Place(list[1], grass, grass.Centre + Vector3.right * 100) == Reject.Space && list[1].pending, "retain rejected catch");
            Require(herd.Place(list[1], grass, herd.Suggest(list[1], grass)) == Reject.None && !list[1].pending, "place directly");
            store.Data.goldUnits = (300L + store.ShelterFee(list[2])) * 36000L;
            Require(store.Admit(list[2], 1) && !store.Admit(list[3], 1) && list[3].pending &&
                store.Data.Gold == 300, "shelter capacity charges only the admitted animal");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Require(!OpenLegacyPlot(herd, shore) && !herd.IsOpen(shore) && store.Data.Gold == 300, "failed expansion");
                Require(!store.Admit(list[3], 5) && list[3].pending && store.Data.Gold == 300, "failed admission");
                Require(herd.Place(list[2], grass, herd.Suggest(list[2], grass)) == Reject.Save && list[2].Sheltered, "failed arrival placement");
                Require(herd.Place(list[5], grass, herd.Suggest(list[5], grass)) == Reject.Species && list[5].pending, "wrong species stays in arrivals");
            }
            Require(OpenLegacyPlot(herd, forest) && !OpenLegacyPlot(herd, forest) && OpenLegacyPlot(herd, shore) && store.Data.Gold == 0, "pay once for each habitat");
            Require(herd.Place(list[3], forest, herd.Suggest(list[3], forest)) == Reject.None, "place in forest");
            Require(herd.Place(list[4], shore, herd.Suggest(list[4], shore)) == Reject.None, "place on shore");
            store = Read();
            Require(store.Import(doc, out _) && store.Data.animals.Count == 6 && store.Data.animals.Count(a => a.pending) == 1 &&
                store.Data.animals[2].Sheltered && store.Data.animals[1].id == list[1].id, "idempotent import after placement and shelter");
            Require(store.Data.animals.Select(a => a.Female).SequenceEqual(sexes), "sex persists through placement, shelter, reload and replay");
            doc.hunts.Add(new HuntingCaptureArchive.Hunt { id = "second", animals = new() { hunt.animals[0] } });
            Require(store.Import(doc, out _) && Read().Data.animals.Count == 7, "same index on another hunt");
        }

        static void TestGiftHistory(ZooMap map, ZooSpecies species, string path)
        {
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new()
            {
                new HuntingCaptureArchive.Hunt { id = "empty", endedUtc = "2026-12-12T00:00:00Z", animals = new() }
            }};
            Require(store.Import(archive, out _), "welcome gift");
            var gift = store.Data.animals.Single();
            int id = gift.speciesId;
            var initial = store.Data.RecordFor(id);
            Require(!gift.IsCatch && !gift.firstCatch && initial.caught == 0 && initial.owned == 1 &&
                string.IsNullOrEmpty(initial.firstDate) && store.Offer(gift).ExtraCheck, "gift is protected but not a catch");
            var trip = new HuntingCaptureArchive.Hunt { id = "real", endedUtc = "2026-12-13T00:00:00Z", animals = new() };
            for (int i = 0; i < 2; i++) trip.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{id:D3}" });
            archive.hunts.Add(trip);
            Require(store.Import(archive, out _) && store.Data.animals[1].firstCatch && !store.Data.animals[2].firstCatch &&
                store.Data.RecordFor(id).caught == 2, "first real catch and repeat catch");
            Require(store.Adopt(store.Offer(store.Data.animals[1]), true) == ZooAdoptionResult.Completed,
                "first real catch leaves before migration");
            // Reproduce the old flag assignment with both live and retired animals.
            gift.firstCatch = true;
            store.Data.departures.Single().firstCatch = false;
            Require(store.Save(), "save old gift history");
            store.Load();
            var record = store.Data.RecordFor(id);
            Require(!store.Recovered && record.caught == 2 && record.owned == 2 && record.adopted == 1 &&
                record.firstDate == trip.endedUtc && store.Data.departures.Single().firstCatch &&
                !store.Data.animals.Any(a => a.firstCatch), "repair the departed rabbit's record");
            Require(store.Import(archive, out _) && store.Data.animals.Count == 2,
                "repair neither reimports catches nor duplicates the welcome gift");
        }

        static void TestShelter(ZooMap map, ZooSpecies species, string path)
        {
            const long day = ZooVisits.SecondsPerDay;
            const long hour = 60 * ZooVisits.SecondsPerMinute;
            int checks = 0;
            void Check(bool ok, string msg) { Require(ok, msg); checks++; }
            long clock = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => clock);
            store.Load();
            SeedLegacyPark(store, species);
            var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new() };
            var hunt = new HuntingCaptureArchive.Hunt { id = "shelter", endedUtc = "2026-12-12T00:00:00Z", animals = new() };
            foreach (int id in new[] { 8, 8, 8, 8, 8, 8, 8 })
                hunt.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{id:D3}" });
            archive.hunts.Add(hunt);
            Check(store.Import(archive, out _), "import");
            ZooAnimal Catch(int index) => store.Data.animals.Single(a => a.huntId == hunt.id && a.captureIndex == index);
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.First(p => p.Region.initiallyUnlocked);
            Check(Catch(0).firstCatch && !Catch(1).firstCatch, "first catch excludes starter");
            // Simulate the previous format, which had no admission dates.
            store.Data.version = 1;
            foreach (var animal in store.Data.animals) animal.needs = default;
            Catch(0).pending = false;
            Check(store.Save(), "save legacy fixture");
            clock += day;
            store.Load();
            Check(store.Data.version == ZooState.CurrentVersion && Catch(0).Sheltered, "legacy resident protected");
            Check(Catch(1).pending && !Catch(1).Sheltered, "arrival still waiting");
            clock += hour;
            var first = Catch(0);
            var point = herd.Suggest(first, pen);
            long beforePlacement = store.Data.settledAt;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(herd.Place(first, pen, point) == Reject.Save && first.Sheltered &&
                    store.Data.settledAt == beforePlacement, "rollback shelter transfer");
            Check(herd.Place(first, pen, point) == Reject.None && !first.Sheltered, "placed from shelter");
            clock += day;
            store.Load();
            Check(Catch(0).Exhibited, "placement survives restart");
            long before = store.Data.settledAt;
            long Fee(int index) => store.ShelterFee(Catch(index)) * 36000L;
            long initialFees = Fee(0) + Fee(1);
            Check(store.Data.goldUnits == 0, "legacy shelter and placement cost nothing");
            store.Data.goldUnits += initialFees;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Admit(Catch(1), 5) && Catch(1).pending && store.Data.settledAt == before &&
                    store.Data.goldUnits == initialFees, "failed admission restores shelter clock and wallet");
            Check(store.Admit(Catch(1), 5) && store.Data.goldUnits == Fee(0) && !store.Admit(Catch(1), 5) &&
                store.Admit(Catch(0), 5) && !store.Admit(Catch(0), 5), "readmission charges once per stay");
            Check(store.Data.ShelterQueue.Count() == 2, "both animals held");
            Check(store.Data.Gold == 0 && store.Data.Ticket == 0, "no passive revenue");
            Check(!store.Data.Tend(Catch(0), true, clock) && Catch(0).affection == 0, "shelter has no care or income");
            // Reserve one extra fee to distinguish a full shelter from a short wallet.
            long balance = Fee(5);
            store.Data.goldUnits += Fee(2) + Fee(3) + Fee(4) + balance;
            foreach (int i in new[] { 2, 3, 4 }) Check(store.Admit(Catch(i), 5), "shelter slot");
            Check(!store.Admit(Catch(5), 5) && Catch(5).pending && store.Data.goldUnits == balance,
                "full shelter preserves catch and fee");
            Check(store.SetAdoptionLock(Catch(1), true), "store lock");
            long daily = store.Data.ShelterQueue.Sum(store.ShelterFee);
            Check(store.DailyShelterTotal == daily, "locks are billed at the same rate");
            clock += day - 1;
            Check(store.SettleShelterFees() && store.Data.goldUnits == balance && store.Data.shelterDebt == 0, "first day prepaid");
            clock++;
            var preBill = JsonUtility.ToJson(store.Data);
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.SettleShelterFees() && JsonUtility.ToJson(store.Data) == preBill, "fee write failure rolls back");
            Check(store.SettleShelterFees() && store.Data.goldUnits == 0 &&
                store.Data.shelterDebt == daily - balance / 36000, "24 game hours collect available cash");
            clock -= 200;
            Check(store.SettleShelterFees() && store.Data.shelterDebt == daily - balance / 36000, "clock rollback");
            clock += 9 * day + 200;
            store.Load();
            Check(store.SettleAbsence(_ => false, _ => false, out _), "settle overnight protection");
            long debt = 10 * daily - balance / 36000;
            Check(store.Data.ShelterQueue.Count() == 5 && store.Data.departures.Count == 0 &&
                store.Data.shelterDebt == debt, "ten unpaid days never remove a resident");
            store.Load();
            Check(store.Data.shelterDebt == debt && !store.PayShelterDebt(), "no repeat charge, no gold");
            Check(herd.Place(Catch(5), pen, herd.Suggest(Catch(5), pen)) == Reject.ShelterDebt && Catch(5).pending,
                "new arrivals cannot be placed until paid");
            Check(herd.Place(Catch(0), pen, herd.Suggest(Catch(0), pen)) == Reject.None, "existing residents can move out");
            Check(Catch(1).locked && store.Offer(Catch(1)) == null, "locked resident stays");
            long earned = store.AdoptionGold(Catch(0));
            Check(store.Adopt(store.Offer(Catch(0)), true) == ZooAdoptionResult.Completed &&
                store.Data.Gold == earned && store.Data.shelterDebt == debt, "voluntary adoption is not business income");
            store.Data.goldUnits += Fee(5);
            Check(!store.Admit(Catch(5), 5) && Catch(5).pending, "debt blocks new registrations even with cash and space");
            var prePayment = JsonUtility.ToJson(store.Data);
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.PayShelterDebt() && JsonUtility.ToJson(store.Data) == prePayment, "manual payment rollback");
            debt -= store.Data.Gold;
            Check(store.PayShelterDebt() && store.Data.shelterDebt == debt && store.Data.Gold == 0, "partial manual payment");
            balance = Fee(5);
            store.Data.goldUnits = debt * 36000L + balance;
            Check(store.PayShelterDebt() && store.Data.shelterDebt == 0 && store.Data.goldUnits == balance, "cap final payment");
            Check(store.SetAdoptionLock(Catch(1), false), "unlock sheltered resident");
            foreach (int i in new[] { 1, 2, 3, 4 })
            {
                var selected = store.Offer(Catch(i));
                balance += selected.Rule.Gold * 36000L;
                Check(store.Adopt(selected, true) == ZooAdoptionResult.Completed &&
                    store.Adopt(selected, true) == ZooAdoptionResult.NotOwned, "explicit adoption, no duplicate payment");
            }
            store.Load();
            Check(!store.Recovered && store.Data.departures.Count == 5 && store.Data.goldUnits == balance &&
                store.Data.shelterDebt == 0, "manual adoption and payment saved");
            Check(store.Import(archive, out _) && store.Data.animals.Count == 3, "adopted animals stay gone");
            var record = store.Data.RecordFor(8);
            Check(record.firstDate == hunt.endedUtc && record.caught == 7 && record.escaped == 0 &&
                record.adopted == 5 && record.owned == 3, "history after adoption");
            var a = Catch(5);
            var offer = store.Offer(a);
            Check(store.SetAdoptionLock(a, true) && store.Offer(a) == null &&
                store.Adopt(offer) == ZooAdoptionResult.Locked, "lock even after opening offer");
            balance -= Fee(5);
            Check(store.SetAdoptionLock(a, false) && store.Admit(a, 5) && store.Data.goldUnits == balance &&
                store.Adopt(offer) == ZooAdoptionResult.NotOwned, "stale offer after transfer");
            offer = store.Offer(a);
            before = store.Data.settledAt;
            clock++;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(store.Adopt(offer) == ZooAdoptionResult.SaveFailed && a.Sheltered && store.Data.animals.Contains(a) &&
                    store.Data.goldUnits == balance && store.Data.departures.Count == 5 && store.Data.settledAt == before,
                    "rollback adoption and shelter clock");
            Check(store.Adopt(offer) == ZooAdoptionResult.Completed && store.Adopt(offer) == ZooAdoptionResult.NotOwned, "double confirm");
            Check(store.Data.goldUnits == balance + offer.Rule.Gold * 36000L, "one payment");
            Check(store.Adopt(store.Offer(Catch(6))) == ZooAdoptionResult.Completed, "adopt directly from pending");
            var starter = store.Data.animals.Single();
            var starterOffer = store.Offer(starter);
            Check(store.Adopt(starterOffer) == ZooAdoptionResult.NeedsConfirmation &&
                store.Adopt(starterOffer, true) == ZooAdoptionResult.Completed, "explicit consent for starter");
            store.Load();
            Check(store.Import(archive, out _) && store.Data.animals.Count == 0 && store.Data.starterGranted, "empty zoo is a valid save");
            Check(store.Data.RecordFor(8).caught == 7 && store.Data.RecordFor(8).owned == 0, "empty zoo history");
            var again = new HuntingCaptureArchive.Hunt { id = "next", endedUtc = "2026-12-14T00:00:00Z", animals = new() };
            var available = HuntingSpeciesTable.Load().Profiles.Keys.ToList();
            var rare = available.First(i => species.Rule(i).Rarity == ZooRarity.Rare);
            var epic = available.First(i => species.Rule(i).Rarity == ZooRarity.Epic);
            foreach (int id in new[] { 8, 13, rare, epic, epic })
                again.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{id:D3}" });
            archive.hunts.Add(again);
            Check(store.Import(archive, out _) && !store.Data.animals[0].firstCatch, "later hunt preserves first catch");
            var zebra = store.Data.animals[1];
            Check(herd.Place(zebra, pen, herd.Suggest(zebra, pen)) == Reject.None, "place returned resident");
            long previous = store.Data.Gold;
            clock += hour;
            var quote = store.Offer(zebra);
            Check(store.Adopt(quote) == ZooAdoptionResult.NeedsConfirmation && store.Adopt(quote, true) == ZooAdoptionResult.Completed, "first catch extra confirmation");
            Check(store.Data.Gold == previous + quote.Rule.Gold && store.Data.Ticket == 0, "last exhibit leaves at handoff");
            var special = store.Offer(store.Data.animals.Last());
            Check(!special.Animal.firstCatch && store.Adopt(special) == ZooAdoptionResult.NeedsConfirmation &&
                store.Adopt(special, true) == ZooAdoptionResult.Completed, "epic confirmation for repeat catch");
            store.Load();
            Check(store.Import(archive, out _) && store.Data.RecordFor(13).firstDate == again.endedUtc &&
                store.Data.RecordFor(13).adopted == 1 && store.Data.RecordFor(13).owned == 0, "adoptions stay final");
            // Each resident renews at their own admission time, not at midnight or opening.
            var common = store.Data.animals.First();
            var premium = store.Data.animals.Last();
            long dailyLow = store.ShelterFee(common), dailyHigh = store.ShelterFee(premium);
            store.Data.goldUnits = (dailyLow + dailyHigh) * 5 * 36000L + 17;
            Check(dailyHigh > dailyLow && store.Admit(common, 5), "low grade enters first");
            clock += hour;
            Check(store.Admit(premium, 5), "second grade enters one hour later");
            balance = store.Data.goldUnits;
            clock += day - hour;
            store.Load();
            Check(store.SettleAbsence(_ => false, _ => false, out _), "settle separate renewal boundaries");
            balance -= dailyLow * 36000L;
            Check(!store.Recovered && store.Data.goldUnits == balance && store.Data.shelterDebt == 0,
                "only the first animal renews");
            clock += hour + 2 * ZooVisits.SecondsPerMinute;
            balance -= dailyHigh * 36000L;
            Check(store.SettleShelterFees() && store.Data.goldUnits == balance, "second grade renews independently");
            clock += day - hour - 2 * ZooVisits.SecondsPerMinute;
            balance -= dailyLow * 36000L;
            Check(store.SettleShelterFees() && store.Data.goldUnits == balance, "late check preserves original renewal time");
            store.Data.version = 12;
            foreach (var animal in store.Data.animals) animal.needs = default;
            foreach (var animal in store.Data.ShelterQueue) animal.shelterBilledAt = 0;
            Check(store.Save(), "pre-billing save");
            clock += 30 * day;
            store.Load();
            Check(store.Data.version == ZooState.CurrentVersion && !store.Recovered && store.Data.goldUnits == balance &&
                store.Data.ShelterQueue.All(a => a.shelterBilledAt == clock), "no back charges on migration");
            clock += day;
            Check(store.SettleShelterFees() && store.Data.goldUnits == balance - (dailyLow + dailyHigh) * 36000L,
                "first renewal one day after migration");
            // Existing v13 residents already paid for the previous half of a 24-hour stay.
            store.Data.version = 13;
            foreach (var animal in store.Data.animals) animal.needs = default;
            foreach (var animal in store.Data.ShelterQueue) animal.shelterSince = animal.shelterBilledAt = clock - 12 * 3600;
            balance = store.Data.goldUnits;
            Check(store.Save(), "legacy half-day stay");
            store.Load();
            clock += day / 2 - 1;
            Check(!store.Recovered && store.SettleShelterFees() && store.Data.goldUnits == balance,
                "legacy residents keep their prepaid fraction");
            clock++;
            Check(store.SettleShelterFees() && store.Data.goldUnits == balance - (dailyLow + dailyHigh) * 36000L &&
                store.Data.shelterDebt == 0, "renew only after the remaining half game day");
            Debug.Log("ZL_SHELTER PASS " + checks + " lifecycle checks");
        }

        static void TestKeepers(ZooMap map, ZooSpecies species, string path)
        {
            const long shift = 12 * ZooVisits.SecondsPerHour, unit = 36000;
            long now = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            store.Load();
            MigrateBuiltPark(store, species);
            var s = store.Data;
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked).Region.habitatId;
            var woods = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Forest);
            var forest = woods.Region.habitatId;
            var shore = herd.Pens.Single(p => p.Region.environment == HabitatEnvironment.Waterside).Region.habitatId;
            foreach (int level in new[] { 1, 2, 4, 5, 8, 9, 10, 50 })
            {
                int bonus = Math.Min(8, level - 1);
                int chiefs = 1 + bonus / 4, skilled = 18 + 3 * bonus;
                var grades = Enumerable.Range(0, 100).Select(roll => ZooKeeper.GradeFor(level, roll)).ToArray();
                Require(grades.Take(chiefs).All(g => g == 3) &&
                    grades.Skip(chiefs).Take(skilled).All(g => g == 2) &&
                    grades.Skip(chiefs + skilled).All(g => g == 1), $"keeper probabilities at level {level}");
            }
            Require(!store.OpenRecruitment(grass, 0) && store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)) &&
                store.SaveRoomLayout(2, OfficeFloor.InitialBedroom(2)), "a furnished room per hire");
            Require(store.KeeperSlots == 2 && store.NextRecruitDraw == 0 && !store.OpenRecruitment(forest, 0) &&
                !store.OpenRecruitment(grass, -1) && !store.OpenRecruitment(grass, 1), "locked habitat and invalid draws");
            s.animals.Single().habitatId = grass;
            Require(store.OpenRecruitment(grass, 0) && s.applicants.Count == 3 && s.keepers.Count == 0 &&
                s.Management(now).Staff == 0, "applicants are not yet employees");
            var selected = s.applicants[2];
            selected.grade = 1;
            selected.specialty = HabitatEnvironment.Forest;
            Require(!store.HireCandidate(selected) && s.applicants.Contains(selected), "insufficient first wage keeps the offer");
            s.goldUnits += selected.DailyWage * unit;
            Require(store.HireCandidate(selected) && s.goldUnits == 0 && store.NextRecruitDraw == 1 &&
                s.applicants.Count == 0, "free first draw and explicit hire");
            var first = s.keepers.Single();
            long origin = first.shiftOrigin;
            Require(s.KeeperFor(grass) == first && first.name == selected.name && first.grade == 1 && first.Points == 5 &&
                s.Management(now).Staff == 5 && s.Management(now).Score == 15 && s.OnDuty(grass, now),
                "hire assigns the keeper and contributes grade points");
            s.goldUnits = 120 * unit - 1;
            Require(OpenLegacyPlot(herd, woods) && store.KeeperSlots == 2 && !store.OpenRecruitment(forest, 1) &&
                s.goldUnits == 60 * unit - 1 && s.keepers.Count == 1 && store.NextRecruitDraw == 1,
                "insufficient recruitment funds");
            s.goldUnits = 120 * unit + 123;
            s.animals.Single().affection = 5;
            Require(store.Save() && s.zooLevel == 2 && !store.OpenRecruitment(grass, 1), "one assignment per exhibit");
            now += 60;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.OpenRecruitment(forest, 1) && s.applicants.Count == 0 && store.NextRecruitDraw == 1 &&
                    s.goldUnits == 120 * unit + 123 && !store.AssignKeeper(first, forest) && s.KeeperFor(grass) == first,
                    "recruitment and move rollback");
            Require(store.OpenRecruitment(forest, 1) && s.goldUnits == 60 * unit + 123 &&
                store.NextRecruitDraw == 2, "only one 60 gold payment on opening");
            selected = s.applicants[0];
            selected.grade = 3;
            selected.specialty = HabitatEnvironment.Forest;
            s.goldUnits += selected.DailyWage * unit;
            Require(store.HireCandidate(selected) && s.goldUnits == 60 * unit + 123, "one first-day wage after recruitment");
            var chief = s.KeeperFor(forest);
            Require(chief != null && chief.grade == 3 && chief.Points == 15 && s.Management(now).Staff == 20 &&
                !store.AssignKeeper(first, forest) && !store.AssignKeeper(first, shore), "level-based hire and occupied destinations");
            now = origin + shift;
            Require(!first.OnDuty(now) && first.ShiftLeft(now) == shift && chief.OnDuty(now) && chief.ShiftLeft(now) == 60,
                "independent keeper shifts");
            Require(store.AssignKeeper(first, "") && !store.OpenRecruitment(grass, store.NextRecruitDraw) &&
                s.Management(now).Staff == 20 && s.KeeperFor(grass) == null, "off-duty and unassigned staff keep points and slots");
            Require(store.AssignKeeper(chief, grass) && store.AssignKeeper(first, forest) &&
                first.shiftOrigin == origin && chief.shiftOrigin == origin + 60 && !s.OnDuty(forest, now) &&
                s.OnDuty(grass, now), "moving staff does not reset shifts");
            store.Load();
            s = store.Data;
            Require(!store.Recovered && s.keepers.Count == 2 && s.KeeperFor(grass).grade == 3 &&
                s.KeeperFor(grass).name == selected.name && s.KeeperFor(grass).female == selected.female &&
                s.KeeperFor(grass).style == selected.style && s.KeeperFor(grass).specialty == HabitatEnvironment.Forest &&
                s.KeeperFor(forest).shiftOrigin == origin && s.goldUnits == 60 * unit + 123 &&
                !store.AssignKeeper(first, ""), "staff, assignments and wallet survive reload");
            s.version = 9;
            foreach (var employee in s.keepers)
            {
                employee.name = null;
                // Recreate the same shift phase using the old 60-second minutes.
                employee.shiftOrigin = now - (now - employee.shiftOrigin) * 60 / ZooVisits.SecondsPerMinute;
            }
            foreach (var animal in s.animals) animal.needs = default;
            File.WriteAllText(path, JsonUtility.ToJson(s));
            store.Load();
            s = store.Data;
            Require(!store.Recovered && s.version == ZooState.CurrentVersion && s.KeeperFor(grass).grade == 3 &&
                s.KeeperFor(forest).grade == 1 && s.KeeperFor(grass).shiftOrigin == origin + 60 &&
                s.KeeperFor(forest).shiftOrigin == origin && s.keepers.All(k => !string.IsNullOrWhiteSpace(k.name)) &&
                s.keepers.Select(k => k.name).Distinct().Count() == 2 && store.NextRecruitDraw == 0 &&
                s.applicants.Count == 0, "v9 staff receive unique identities without losing grades, assignments or shifts");
            var identities = s.keepers.Select(k => JsonUtility.ToJson(k)).ToArray();
            store.Load();
            s = store.Data;
            Require(!store.Recovered && identities.SequenceEqual(s.keepers.Select(k => JsonUtility.ToJson(k))),
                "migrated staff keep their identities");
            s.version = 4;
            s.keepers.Clear();
            // v4 had a single keeper record and no furniture slots for the two later hires.
            s.officePoses = null;
            s.officeStaffLayout = false;
            s.keeperHabitat = grass;
            s.shiftOrigin = now - 12 * 3600;
            foreach (var animal in s.animals) animal.needs = default;
            File.WriteAllText(path, JsonUtility.ToJson(s));
            store.Load();
            s = store.Data;
            Require(!store.Recovered && s.version == ZooState.CurrentVersion && s.keepers.Single().grade == 1 &&
                !string.IsNullOrWhiteSpace(s.KeeperFor(grass).name) &&
                s.KeeperFor(grass).shiftOrigin == origin && !s.OnDuty(grass, now) &&
                s.goldUnits == 60 * unit + 123, "legacy keeper preserves assignment and rest period");
            store.Load();
            Require(!store.Recovered && store.Data.keepers.Count == 1 && store.Data.Management(now).Staff == 5 &&
                store.Data.OfficeLayout().Length == ZooState.WorkstationIndex(1) &&
                store.Data.OfficeLayout()[ZooState.WorkstationIndex(0)].placed,
                "keeper migration is idempotent with one workstation");
            Debug.Log("ZL_KEEPERS PASS | grade odds, hiring, slots, shifts, rollback, reassignment and migration");
        }

        static int ExpectedTicket(int level, params ZooRarity[] residents)
        {
            var rules = ZooOperatingRules.Current;
            return residents.Length == 0 ? 0 : rules.baseTicket + (level - 1) * rules.ticketPerLevel +
                residents.Sum(grade => rules.ticketPerAnimal[(int)grade - 1]);
        }

        // Charges are rounded down on the cumulative gross for each source, not each transaction.
        static long NetTickets(long gross) => gross - gross * ZooOperatingRules.Current.ticketFeePercent / 100;

        static void TestManagement(ZooMap map, ZooSpecies species, string path)
        {
            long now = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            store.Load();
            MigrateBuiltPark(store, species);
            var s = store.Data;
            var grass = map.GetHabitats().Single(h => h.initiallyUnlocked).habitatId;
            var rabbit = s.animals.Single();
            var empty = s.Management(now);
            Require(empty.Score == 0 && empty.Level == 1 && s.zooLevel == 1 && empty.Ticket == 0 && empty.FeedLimit == 0,
                "empty park starts at level one with admission closed");
            rabbit.habitatId = grass;
            rabbit.affection = 9;
            int common = ExpectedTicket(1, ZooRarity.Common);
            int commonTwo = ExpectedTicket(2, ZooRarity.Common);
            int commonFive = ExpectedTicket(5, ZooRarity.Common);
            var first = s.Management(now);
            Require(first.Animals == 10 && first.Bond == 9 && first.Score == 19 && first.Level == 1 &&
                first.Ticket == common && first.FeedLimit == 0, "common resident at first level boundary");
            rabbit.lastMealAt = now - ZooAnimal.SecondsPerPoint * 5;
            s.feedStock[0] = 1;
            Require(s.Tend(rabbit, true, now, HabitatEnvironment.Grassland) && s.Management(now).Score == 19 && s.Tend(rabbit, false, now) &&
                s.Management(now).Score == 20 && s.Ticket == commonTwo && s.Management(now).FeedLimit == 1,
                "one point of affection from completing care crosses the level boundary");
            Require(store.Save() && s.zooLevel == 2, "save the first earned level");
            int rareId = HuntingSpeciesTable.Load().Profiles.Keys.First(i => species.Rule(i).Rarity == ZooRarity.Rare);
            var rare = species.Create(rareId, "rare", HabitatEnvironment.Forest);
            rare.affection = 40;
            s.animals.Add(rare);
            Require(s.Management(now).Score == 20, "unplaced affection is excluded");
            s.forestOpen = true;
            rare.habitatId = map.GetHabitats().First(h => h.environment == HabitatEnvironment.Forest).habitatId;
            var pair = s.Management(now);
            Require(pair.Animals == 30 && pair.Bond == 50 && pair.Score == 80 && pair.Level == 5 &&
                pair.Ticket == ExpectedTicket(5, ZooRarity.Common, ZooRarity.Rare) &&
                pair.FeedLimit == 4 && s.TicketAt(now, rare) == commonTwo,
                "rarity and affection include only displayed residents");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.Save() && s.zooLevel == 2, "failed save does not lock in a temporary level");
            Require(store.Save() && s.zooLevel == 5 && s.TicketAt(now, rare) == commonFive,
                "earned level also applies to the departure preview");
            Require(store.Adopt(store.Offer(rare), true) == ZooAdoptionResult.Completed &&
                s.Management(now).Score == 20 && s.Ticket == commonFive && s.Management(now).FeedLimit == 4,
                "adoption removes the rare surcharge while keeping level benefits");
            long cash = s.goldUnits;
            s.goldUnits += store.ShelterFee(rabbit) * 36000L;
            Require(store.Admit(rabbit, 5) && s.goldUnits == cash && s.Management(now).Score == 0 &&
                s.Ticket == 0 && s.zooLevel == 5, "empty park closes admission and retains its level");
            now += 3600;
            store.Load();
            s = store.Data;
            Require(!store.Recovered && s.zooLevel == 5 && s.Management(now).Level == 5 && s.Ticket == 0 &&
                s.goldUnits == cash && s.FeedRevenue == 0, "reload earned level without passive sales");
            rabbit = s.animals.Single();
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pen(grass);
            Require(herd.Place(rabbit, pen, herd.Suggest(rabbit, pen)) == Reject.None &&
                s.Management(now).Score == 20 && s.Ticket == commonFive, "returning resident restores admission at the earned level");
            s.visits.Arrive(0, 1);
            Require(store.Issue(0, 0, 2, out int paid) && paid == 2 * commonFive && s.visits.ticketRevenue == paid &&
                s.visits.ops.fees.tickets == paid - NetTickets(paid) &&
                s.goldUnits == cash + NetTickets(paid) * 36000L, "counter charges retained level and credits net proceeds");
            Debug.Log("ZL_MANAGEMENT PASS | score thresholds, peak level, adoption, empty park, recovery and admission");
        }

        static void TestFeed(ZooMap map, ZooSpecies species, string path)
        {
            const long unit = 36000;
            long clock = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => clock);
            store.Load();
            MigrateBuiltPark(store, species);
            var data = store.Data;
            string grass = map.GetHabitats().Single(h => h.initiallyUnlocked).habitatId;
            string forest = map.GetHabitats().Single(h => h.environment == HabitatEnvironment.Forest).habitatId;
            var starter = data.animals.Single();
            starter.habitatId = grass;
            var keys = HuntingSpeciesTable.Load().Profiles.Keys.ToArray();
            Require(keys.Length == 142 && keys.All(i => species.Rule(i).FeedPrice > 0), "all species carry a feed price");
            var epic = species.Create(keys.First(i => species.Rule(i).Rarity == ZooRarity.Epic), "special", HabitatEnvironment.Forest);
            data.animals.Add(epic);
            Require(starter.feedPrice == species.Rule(starter.speciesId).FeedPrice &&
                epic.feedPrice == species.Rule(epic.speciesId).FeedPrice && epic.feedPrice == 7, "feed prices follow species");
            data.goldUnits = 123;
            bool Rejected(string pen, ZooAnimal target) =>
                !store.SellFeed(pen, target, out var amount) && amount == 0;
            Require(data.Management(clock).Level == 1 && Rejected(grass, starter), "no feed sales at park level one");
            starter.affection = 10;
            Require(data.Management(clock).Level == 2, "feed counter unlocked");
            var foreign = species.Starter();
            foreign.habitatId = grass;
            Require(Rejected(grass, null) && Rejected(grass, foreign) && Rejected(forest, starter) &&
                Rejected(grass, epic), "feed requires the actual resident in the selected habitat");
            epic.habitatId = forest;
            Require(Rejected(forest, epic) && data.FeedRevenue == 0 && data.goldUnits == 123, "no feed sales at locked habitat");
            data.forestOpen = true;
            var pass = new ZooFeedPass();
            Require(!pass.TryBuy(grass, 1, 0) && pass.Purchases == 0, "no feed at level one");
            var firstVisitor = new ZooFeedPass();
            Require(!firstVisitor.TryBuy(grass, 2, 40) && !firstVisitor.TryBuy(grass, 2, 0) &&
                firstVisitor.TryBuy(forest, 2, 39) && firstVisitor.Purchases == 1, "one 40% roll per exhibit");
            string shore = map.GetHabitats().Single(h => h.environment == HabitatEnvironment.Waterside).habitatId;
            Require(!firstVisitor.TryBuy(shore, 2, 0) && firstVisitor.Purchases == 1, "level two limit");
            var secondVisitor = new ZooFeedPass();
            Require(secondVisitor.TryBuy(forest, 3, 0) && !secondVisitor.TryBuy(forest, 3, 0) &&
                secondVisitor.TryBuy(grass, 3, 39) && !secondVisitor.TryBuy(shore, 3, 0) &&
                secondVisitor.Purchases == 2 && data.FeedRevenue == 0, "level three personal limit, rolls do not credit gold");
            var meadow = data.Care(grass);
            var woods = data.Care(forest);
            data.goldUnits = long.MaxValue;
            Require(Rejected(grass, starter) && data.goldUnits == long.MaxValue && meadow.feedOrders == 0 &&
                data.FeedRevenue == 0, "no feed sale on wallet overflow");
            data.goldUnits = 123;
            woods.feedOrders = woods.feedRevenue = long.MaxValue;
            Require(Rejected(grass, starter) && meadow.feedOrders == 0 && data.goldUnits == 123,
                "cross-habitat feed revenue cannot overflow");
            woods.feedOrders = woods.feedRevenue = 0;
            Require(store.Save(), "feed fixture");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(Rejected(grass, starter) && meadow.feedOrders == 0 && data.FeedRevenue == 0 &&
                    data.goldUnits == 123, "feed rollback");
            Require(store.SellFeed(grass, starter, out var first) && first == starter.feedPrice &&
                meadow.feedOrders == 1 && meadow.feedRevenue == first && woods.feedOrders == 0,
                "single feed price and correct habitat ledger");
            Require(store.SellFeed(forest, epic, out var second) && second == epic.feedPrice &&
                woods.feedOrders == 1 && woods.feedRevenue == second, "epic feed receipt");
            long total = first + second;
            long fee = total * ZooOperatingRules.Current.feedFeePercent / 100;
            long expectedGold = (total - fee) * unit + 123;
            Require(data.FeedRevenue == total && data.goldUnits == expectedGold && data.visits.ops.fees.feed == fee &&
                data.visits.ticketRevenue == 0 && data.visits.ShopRevenue == 0 &&
                !starter.fed && !epic.fed && !starter.petted && !epic.petted && starter.affection == 10 && epic.affection == 0,
                "feed sales do not modify affection, care, admission or kiosks");
            clock += 86400;
            store.Load();
            data = store.Data;
            var actual = data.animals.Single(a => a.id == starter.id);
            Require(!store.Recovered && actual.feedPrice == first && data.Care(grass).feedOrders == 1 &&
                data.Care(forest).feedOrders == 1 && data.FeedRevenue == total &&
                data.visits.ops.fees.feedCarry == total * ZooOperatingRules.Current.feedFeePercent % 100 &&
                data.goldUnits == expectedGold, "reload feed ledgers with no offline sales");
            data.goldUnits += store.ShelterFee(actual) * unit;
            Require(Rejected(grass, starter) && store.Admit(actual, 5) && Rejected(grass, actual) &&
                data.FeedRevenue == total && data.goldUnits == expectedGold, "stale and sheltered feed targets");
            Debug.Log("ZL_FEED PASS | species prices, settlement, rollback, stale targets and persistence");
        }

        static void TestArrivalManifest(ZooMap first, ZooMap reloaded)
        {
            var harbor = first.GetComponentInChildren<ZooHarbor>(true);
            var visits = new ZooVisits();
            harbor.RestoreVisit(visits);
            harbor.SampleTraffic(harbor.VisitSeconds - harbor.sailingSeconds * .5);
            harbor.RecordVisit(visits);
            Require(visits.voyage == 1 && visits.ship == 1 && !harbor.Docked, "ship enters at the previous level");
            visits.port = 2;
            harbor.SetLevel(visits.port);
            var saved = JsonUtility.FromJson<ZooVisits>(JsonUtility.ToJson(visits));
            var resumed = reloaded.GetComponentInChildren<ZooHarbor>(true);
            resumed.RestoreVisit(saved);
            resumed.SampleTraffic(resumed.VisitSeconds + 1);
            resumed.RecordVisit(saved);
            Require(resumed.Docked && resumed.CurrentLevel == 1 && ZooVisits.Capacity(saved.ship) == 4,
                "reloading an inbound ship cannot upgrade its seats");
            saved.admissions = saved.issued = 2;
            resumed.RecordVisit(saved);
            Require(saved.issued == 2, "the current ship keeps its issued tickets");
            resumed.SampleTraffic(2 * resumed.VisitSeconds + 1);
            resumed.RecordVisit(saved);
            Require(saved.voyage == 2 && saved.issued == 0 && saved.admissions == 2 && ZooVisits.Capacity(saved.ship) == 8,
                "next voyage applies the pending upgrade once");
        }

        static void TestTickets(ZooMap map, ZooSpecies species, string path)
        {
            int checks = 0;
            void Check(bool ok, string why) { Require(ok, why); checks++; }
            long now = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            store.Load();
            MigrateBuiltPark(store, species);
            var s = store.Data;
            var v = s.visits;
            var a = s.animals.Single();
            Check(s.Ticket == 0 && s.Gold == 0, "admission closed until an animal is exhibited");
            v.Arrive(0, 1);
            Check(!store.Issue(0, 0, 2, out int free) && free == 0 && v.admissions == 0 &&
                v.issued == 0 && v.ticketRevenue == 0, "empty park cannot issue even a free family ticket");
            string grass = map.GetHabitats().First(h => h.initiallyUnlocked).habitatId;
            a.habitatId = grass;
            int firstFare = ExpectedTicket(1, ZooRarity.Common);
            Check(s.Ticket == firstFare && s.TicketAt(now, a) == 0, "first animal and removal preview");
            v.ticketRevenue = long.MaxValue - 2L * firstFare + 1;
            Check(!store.Issue(0, 0, 2, out _) && v.issued == 0 && s.Gold == 0, "ticket ledger overflow");
            v.ticketRevenue = 0;
            Check(store.Issue(0, 0, 2, out int family) && family == 2 * firstFare && s.Gold == NetTickets(family) &&
                v.admissions == 2 && v.issued == 2 && v.ticketRevenue == family, "two first-level tickets");
            var second = species.Starter();
            second.habitatId = grass;
            s.animals.Add(second);
            var keys = HuntingSpeciesTable.Load().Profiles.Keys.ToList();
            var epic = species.Create(keys.First(id => species.Rule(id).Rarity == ZooRarity.Epic), "special", HabitatEnvironment.Forest);
            s.animals.Add(epic);
            int twoCommon = ExpectedTicket(2, ZooRarity.Common, ZooRarity.Common);
            Check(s.Ticket == twoCommon, "two common residents reach level two, unplaced animals excluded");
            s.forestOpen = true;
            epic.habitatId = map.GetHabitats().First(h => h.environment == HabitatEnvironment.Forest).habitatId;
            Check(s.Management(now).Animals == 50 &&
                s.Ticket == ExpectedTicket(3, ZooRarity.Common, ZooRarity.Common, ZooRarity.Epic) &&
                s.TicketAt(now, epic) == twoCommon,
                "epic rarity adds thirty points before the level is saved");
            int fare = s.Ticket;
            long ticketGross = family + fare;
            long received = NetTickets(ticketGross);
            long paidAt = s.settledAt;
            now++;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Issue(0, 2, 1, out _) && v.issued == 2 && s.Gold == NetTickets(family) &&
                    v.ops.fees.tickets == family - NetTickets(family) &&
                    v.admissions == 2 && v.ticketRevenue == family && s.settledAt == paidAt, "ticket rollback");
            Check(store.Issue(0, 2, 1, out int paid) && paid == fare && s.Gold == received &&
                v.ops.fees.tickets == ticketGross - received &&
                s.settledAt == now, "counter payment and clock");
            Check(!store.Issue(0, 2, 1, out _) && !store.Issue(0, 3, 2, out _), "double and overbook");
            s.goldUnits += store.ShelterFee(epic) * 36000L;
            int singleFare = ExpectedTicket(3, ZooRarity.Common);
            Check(store.Admit(epic, 5) && s.Gold == received && s.Management(now).Animals == 20 &&
                s.Ticket == ExpectedTicket(3, ZooRarity.Common, ZooRarity.Common), "sheltered animal no longer scores");
            Check(store.Adopt(store.Offer(second), true) == ZooAdoptionResult.Completed &&
                s.Management(now).Animals == 10 && s.Ticket == singleFare, "adopted animal no longer scores");
            long cash = s.Gold;
            int dailyFee = store.DailyShelterFee(epic);
            s.goldUnits += dailyFee * 36000L;
            Check(store.Save(), "reserve one renewal without changing the ticket ledger");
            now += ZooVisits.SecondsPerDay;
            s.Settle(now);
            Check(s.Gold == cash + dailyFee && s.Ticket == singleFare, "no idle income");
            store.Load();
            s = store.Data; v = s.visits;
            Check(store.AwayPending && s.Gold == cash + dailyFee && s.shelterDebt == 0,
                "reloading keeps the shelter renewal pending until revenue is known");
            // No walkable exhibits in this fixture. Preserve the existing manifest while
            // posting the one renewal through the same receipt as a cold park return.
            Check(store.SettleAbsence(_ => false, _ => false, out var renewal) && !store.AwayPending &&
                renewal.Gross == 0 && renewal.shelterBilled == dailyFee && renewal.shelterPaid == dailyFee &&
                renewal.Total == -dailyFee && renewal.balance == cash, "renewal on the offline receipt");
            Check(s.Gold == cash && s.shelterDebt == 0 && v.issued == 3 && v.ticketRevenue == family + fare &&
                !store.Issue(0,2,1,out _), "renewal does not replay ticket sales");
            s.goldUnits = (ZooVisits.UpgradeCost(v.port) - 1L) * 36000;
            Check(!store.UpgradePort(), "insufficient balance");
            s.goldUnits = 500L * 36000;
            Check(store.UpgradePortFinished() && v.port == 2 && v.ship == 1 && s.Gold == 460, "port next voyage");
            v.Arrive(1, 2);
            Check(s.Management(now).Facilities == 10 && s.Ticket == singleFare, "one completed port upgrade");
            long secondShipNet = NetTickets(ticketGross + 8L * singleFare) - received;
            Check(!store.Issue(0,3,1,out _) && store.Issue(1,0,8,out int arrival) &&
                arrival == 8 * singleFare && s.Gold == 460 + secondShipNet, "second ship");
            Check(store.UpgradePortFinished() && !store.UpgradePort() && v.port == 3 &&
                s.Gold == 460 + secondShipNet - ZooVisits.UpgradeCost(2), "maximum port");
            long beforeShop = s.Gold;
            long afterPurchase = beforeShop - ZooKiosk.BuildCost;
            var layout = new ZooPlacement(map);
            layout.Restore(store);
            Check(layout.Items.Where(i => i.facility).All(i => i.facility.kind==Kind.RestRoom
                    ? !i.Installed && !i.root.gameObject.activeSelf : i.Installed && i.root.gameObject.activeSelf),
                "v5 facilities are active with a single staff room");
            var paths = new ZooWalkways(map, layout);
            var cell = paths.Sites.First(c => layout.CanHostKiosk(c, paths));
            Check(!store.InstallKiosk(layout, paths, cell), "no unpaid kiosk");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.PurchaseKiosk() && !s.kioskPending && s.Gold == beforeShop, "refund failed kiosk purchase");
            Check(store.PurchaseKiosk() && s.kioskPending && !store.PurchaseKiosk() && s.Gold == afterPurchase &&
                !store.InstallKiosk(layout, paths, new Vector2Int(800,800)), "buy once and reject off-road placement");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.InstallKiosk(layout, paths, cell) && s.kioskPending && v.kiosks.Count == 0,
                    "blocked kiosk placement stays paid");
            store.Load();
            s = store.Data; v = s.visits;
            Check(!store.Recovered && s.kioskPending && v.kiosks.Count == 0 && s.Gold == afterPurchase, "resume paid kiosk");
            long afterPlacement = afterPurchase - layout.SiteBalance(cell, ZooKioskKind.Snack);
            Check(store.InstallKioskFinished(layout, paths, cell) && !s.kioskPending && !layout.CanHostKiosk(cell, paths) &&
                !store.InstallKiosk(layout, paths, cell) && s.Gold == afterPlacement &&
                s.Management(now).Facilities == 20, "one shop per cell, no score for baseline kiosk");
            var k = v.kiosks.Single();
            Check(!k.Serving && !store.Sell(k) && store.BuyKioskStock(k, 0, 4) && !store.Sell(k) &&
                store.SetKioskMenu(k, 1), "supplies and display are both required before the first sale");
            afterPlacement -= 4 * ZooKiosk.Item(k.kind, 0).cost;
            long ShopNet(long gross) => gross - gross * ZooOperatingRules.Current.shopFeePercent / 100;
            long shopGross = k.UnitPrice;
            Check(k.WillBuy(4) && !k.WillBuy(5) && store.Sell(k) && k.revenue == shopGross, "level 1");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.UpgradeKiosk(k) && !store.Sell(k) && k.revenue == shopGross &&
                    s.Gold == afterPlacement + ShopNet(shopGross) && k.level == 1, "retail rollback");
            shopGross += 2 * ZooKiosk.Price(2);
            Check(store.UpgradeKioskFinished(k) && k.WillBuy(7) && !k.WillBuy(8) && store.Sell(k,2) &&
                s.Gold == afterPlacement + ShopNet(shopGross) - 35, "level 2");
            shopGross += ZooKiosk.Price(3);
            Check(store.UpgradeKioskFinished(k) && !store.UpgradeKiosk(k) && k.WillBuy(10) && !k.WillBuy(11) && store.Sell(k), "level 3");
            store.Load();
            long finalGold = afterPlacement + ShopNet(shopGross) - 35 - 90;
            Check(store.Data.Gold == finalGold && store.Data.Management(now).Facilities == 40 &&
                store.Data.visits.port == 3 && store.Data.visits.ShopRevenue == shopGross &&
                store.Data.visits.ops.fees.shops == shopGross - ShopNet(shopGross) &&
                store.Data.visits.kiosks.Single().cell == cell && store.Data.visits.kiosks.Single().orders == 4, "shop persistence");
            Check(store.Save(), "back up retail receipts");
            v = store.Data.visits;
            var full = new ZooKiosk { cell = cell + Vector2Int.right, orders = long.MaxValue - shopGross,
                revenue = long.MaxValue - shopGross, menuBits = 1, inventory = new[] { 1, 0, 0, 0, 0 },
                rent = new ZooKiosk.KioskRent { day = v.KioskDay } };
            v.kiosks.Add(full);
            Check(v.Valid() && v.ShopRevenue == long.MaxValue && !store.Sell(full) && store.Data.Gold == finalGold,
                "no sale past the combined revenue limit");
            full.revenue++;
            Check(!v.Valid(), "reject overflow across kiosks");
            File.WriteAllText(path, JsonUtility.ToJson(store.Data));
            store.Load();
            Check(store.Recovered && store.Data.visits.ShopRevenue == shopGross && store.Data.Gold == finalGold,
                "recover receipts together with the wallet");
            store.Data.version = 2;
            foreach (var animal in store.Data.animals) animal.needs = default;
            Check(store.Save(), "v2 fixture");
            now += 86400;
            store.Load();
            Check(store.Data.version == ZooState.CurrentVersion && store.Data.Gold == finalGold &&
                store.Data.Ticket == firstFare && store.Data.visits.port == 1, "v2 preserves wallet, no passive income");
            Debug.Log("ZL_TICKETS PASS " + checks);
        }

        static void TestAnimalSex(ZooSpecies species)
        {
            // Existing saves have no sex field. Pin the mapping of both kinds of identity.
            const string maleId = "00112233445566778899aabbccddeeff";
            const string femaleId = "99999999999999999999999999999999";
            var rabbit = species.Starter();
            rabbit.id = maleId;
            Require(!rabbit.Female, "unreceipted resident uses its saved id");
            rabbit.id = femaleId;
            Require(rabbit.Female, "residents of one species can differ");

            var hunt = new HuntingCaptureArchive.Hunt { id = maleId, animals = new() };
            for (int i = 0; i < 2; ++i)
                hunt.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{rabbit.speciesId:D3}" });
            var first = species.FromCapture(hunt, 0);
            var second = species.FromCapture(hunt, 1);
            var retry = species.FromCapture(hunt, 1);
            Require(!first.Female && second.Female && retry.id != second.id && retry.Female == second.Female,
                "capture order and stable transfer retry");
            second.name = "Dawn";
            second.locked = true;
            second.affection = 40;
            Require(JsonUtility.FromJson<ZooAnimal>(JsonUtility.ToJson(second)).Female, "renaming, locking and care preserve sex");

            var profiles = HuntingSpeciesTable.Load().Profiles.Values;
            var hen = species.Create(profiles.First(p => p.VisualPrefabKey == "Hen").SpeciesId, "Hen");
            var rooster = species.Create(profiles.First(p => p.VisualPrefabKey == "Rooster").SpeciesId, "Rooster");
            hen.id = maleId;
            rooster.id = femaleId;
            Require(hen.Female && !rooster.Female, "sex-specific poultry");
            Debug.Log("ZL_ANIMAL_SEX PASS | saved identities, transfer retry, capture order and poultry");
        }

        static void TestIndividualCare(ZooMap map, ZooSpecies species, string path)
        {
            long now = 1800000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            store.Load();
            MigrateBuiltPark(store, species);
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            int zebra = HuntingSpeciesTable.Load().Profiles.Values.First(p => p.VisualPrefabKey == "Zebra").SpeciesId;
            ZooAnimal PlaceZebra()
            {
                var animal = species.Create(zebra, "얼룩말");
                store.Data.animals.Add(animal);
                Require(herd.Place(animal, pen, herd.Suggest(animal, pen)) == Reject.None, "place zebra");
                return animal;
            }
            var a = PlaceZebra();
            var b = PlaceZebra();
            store.Data.feedStock[0] = 5;
            now += 5 * ZooAnimal.SecondsPerPoint;
            Require(!store.Tend(store.Data.animals.First(), true) && store.Tend(a, true) && !store.Tend(a, true) &&
                store.Tend(b, false) && !store.Tend(b, false) && a.fed && !a.petted && !b.fed && b.petted &&
                a.affection == 0 && b.affection == 0, "same species, individual actions only");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Require(!store.Tend(a, false) && a.fed && !a.petted && a.careUntil == 0 && a.affection == 0 &&
                    b.petted, "failed care rolls back the selected animal");
            Require(store.Tend(a, false) && a.affection == 1 && a.CareRemaining(now) == ZooCare.Duration &&
                b.CareRemaining(now) == 0 && b.affection == 0 && b.petted, "only the first zebra rests");

            now += 5;
            store.Load();
            Require(!store.Recovered && !store.Tend(b, true), "reject stale animal reference after load");
            a = store.Data.animals.Single(z => z.id == a.id);
            b = store.Data.animals.Single(z => z.id == b.id);
            Require(!store.Tend(a, true) && store.Tend(b, true) && a.affection == 1 && b.affection == 1 &&
                b.CareRemaining(now) == ZooCare.Duration, "persist cooldown and partial petting separately");
            now += ZooCare.Duration - 5;
            Require(a.CareRemaining(now) == 0 && !store.Tend(a, true) && a.Fullness(now) == 100 &&
                !store.Tend(b, false) && b.CareRemaining(now) == 5, "independent cooldowns do not force hunger");
            now += 5;
            b.affection = 100;
            Require(store.Tend(b, false) && !store.Tend(b, true), "second zebra may be petted before becoming hungry");
            now += ZooAnimal.SecondsPerPoint - ZooCare.Duration;
            Require(store.Tend(a, true) && store.Tend(b, true) && b.affection == 100 && a.fed,
                "individual meals after one park hour, bond capped");

            var former = store.Data.Care(pen.Region.habitatId);
            former.cleaned = true;
            store.Data.version = 8;
            var legacy = JObject.Parse(JsonUtility.ToJson(store.Data));
            foreach (JObject animal in legacy["animals"])
            {
                animal.Remove("fed");
                animal.Remove("petted");
                animal.Remove("careUntil");
                animal.Remove("needs");
            }
            File.WriteAllText(path, legacy.ToString());
            store.Load();
            var residents = store.Data.animals.Where(z => z.Exhibited).ToArray();
            Require(!store.Recovered && store.Data.version == ZooState.CurrentVersion && residents.Length == 2 &&
                residents.All(z => z.petted && !z.fed && z.careUntil == 0) &&
                !store.Data.animals.First().petted && !store.Data.Care(pen.Region.habitatId).cleaned,
                "old cleaning credit follows only the current residents");
            now += ZooAnimal.SecondsPerPoint;
            Require(store.Tend(residents[0], true) && residents[0].affection == 2 && residents[1].petted &&
                store.Data.feedStock[0] == 0,
                "care is independent immediately after migration");
            Debug.Log("ZL_CARE PASS | two zebras, feeding, petting, deadlines, rollback, reload and migration");
        }

        static void TestClock(ZooSpecies species)
        {
            const long now = 1000000;
            const string id = "grass";
            var s = ZooState.Start(species, now);
            SeedLegacyPark(s, species);
            var rabbit = s.animals.Single();
            rabbit.habitatId = id;
            int price = ExpectedTicket(1, ZooRarity.Common);
            rabbit.lastMealAt = now - ZooAnimal.SecondsPerPoint * 5;
            s.feedStock[0] = 1;
            Require(s.Ticket == price && s.Tend(rabbit, true, now, HabitatEnvironment.Grassland) &&
                !s.Tend(rabbit, true, now, HabitatEnvironment.Grassland), "first care");
            Require(s.Tend(rabbit, false, now) && s.Ticket == price && !s.Tend(rabbit, true, now + ZooCare.Duration - 1), "full care");
            Require(s.Ticket == price && s.animals.Single().affection == 1, "expiry");
            s.Settle(now + 3600);
            Require(s.Gold == 0, "care does not issue tickets");
            s.Settle(now);
            Require(s.Gold == 0 && s.settledAt == now + 3600, "clock regression");
            long origin = s.settledAt;
            s.keepers.Add(new ZooKeeper { grade = 1, habitatId = id, shiftOrigin = origin });
            rabbit.careUntil = origin + ZooCare.Duration;
            Require(!s.OnDuty(id, origin + ZooVisits.SecondsPerDay / 2) && s.OnDuty(id, origin + ZooVisits.SecondsPerDay), "shift boundaries");
            s.Settle(origin + 2 * ZooVisits.SecondsPerDay);
            Require(s.Gold == 0, "no income during offline duty");
        }
    }
}
