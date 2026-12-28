using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooExpansionChecks
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Park expansion: " + detail);
        }

        public static void Run(Func<ZooMap> freshMap, ZooSpecies catalog, string path)
        {
            const long unit = 36000;
            long clock = ZooState.Now;
            (ZooMap, ZooStore, ZooHerd, ZooPlacement) Load()
            {
                var scene = freshMap();
                ZooPlacement.PrepareLand(scene);
                var save = new ZooStore(path, catalog, scene.GetHabitats(), () => clock);
                save.Load();
                Check(!save.Recovered, "load without recovery");
                var animals = new ZooHerd(save, catalog, scene);
                var layout = new ZooPlacement(scene);
                layout.Restore(save);
                layout.SetExhibits(animals);
                return (scene, save, animals, layout);
            }

            var (map, store, herd, plan) = Load();
            var state = store.Data;
            var ids = Enumerable.Range(0, ZooExpansion.Count).ToArray();
            var original = map.GetSurfaceTiles();
            var heights = original.Where(t => t.level > 0).Select(t => t.coordinate).ToHashSet();
            var locked = original.Where(t => t.kind == MapTileKind.Reserved || t.level > 0)
                .Select(t => t.coordinate).ToHashSet();
            Check(ids.Length == 9 && original.Length == 664 && locked.Count == 373 &&
                ids.All(i => plan.AreaCells(i).Count > 0 && plan.AreaCells(i).All(c => plan.AreaAt(c) == i)) &&
                ids.Sum(i => plan.AreaCells(i).Count) == locked.Count && locked.SetEquals(ids.SelectMany(plan.AreaCells)) &&
                plan.AreaAt(plan.EntryCell) == -1, "unique terrain coverage");

            var doc = new HuntingCaptureArchive.Document { version = 1, hunts = new()
                { new HuntingCaptureArchive.Hunt { id = "first", animals = new() } } };
            Check(store.Import(doc, out _) && state.NeedsLand, "first hunt");
            int maxLevel = ids.Max(ZooExpansion.Level);
            state.zooLevel = maxLevel;
            state.goldUnits = 1000000 * unit + 17;
            Check(!state.CanExpand(0) && !plan.UnlockArea(0), "requires an installed exhibit");
            var grass = herd.Pens.Where(p => p.Region.environment == HabitatEnvironment.Grassland)
                .OrderBy(p => ZooStore.LandNumber(p.Region.habitatId)).Take(2).ToArray();
            var first = plan.Items.Single(i => i.habitat == grass[0].Region);
            Check(herd.PurchaseLand(grass[0]) && !state.CanExpand(0) &&
                plan.SuggestLand(first, Vector3.zero, out var start) && plan.InstallFinished(store, first, start, 0) == Problem.None,
                "install first plot before expanding");
            plan.SetExhibits(herd);
            Check(locked.All(c => plan.CheckGround(c) != Problem.None), "locked terrain blocks placement");
            var route = new List<Vector2Int>();
            var branch = original.Select(t => t.coordinate).First(c => plan.PlanRoad(c, route) == Problem.None && route.Count > 1);
            Check(plan.LayRoute(branch) == Problem.None && plan.CanUndo, "road before expansion");

            long budget = state.goldUnits;
            state.zooLevel = ZooExpansion.Level(0) - 1;
            Check(!state.CanExpand(0) && !plan.UnlockArea(0), "level gate");
            state.zooLevel = maxLevel;
            Check(ids.Skip(4).All(i => !state.CanExpand(i) && !plan.UnlockArea(i)) &&
                !plan.UnlockArea(-1) && !plan.UnlockArea(ids.Length) && state.goldUnits == budget, "prerequisites and invalid IDs");
            state.goldUnits = ZooExpansion.Price(0) * unit - 1;
            Check(state.CanExpand(0) && !plan.UnlockArea(0) && state.goldUnits == ZooExpansion.Price(0) * unit - 1,
                "insufficient gold");
            state.goldUnits = budget;
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!plan.UnlockArea(0), "failed save");
            Check(state.goldUnits == budget && state.expansions.Count == 0 && plan.CanUndo &&
                locked.All(c => plan.CheckGround(c) != Problem.None), "save rollback preserves terrain and history");

            void Open(int id)
            {
                int boundary = state.edits.Count;
                int count = state.expansions.Count;
                long paid = ZooExpansion.Price(id) * unit;
                long before = state.goldUnits;
                Check(paid > 0 && state.CanExpand(id) && plan.UnlockArea(id) && state.AreaOpen(id) &&
                    !state.CanExpand(id) && !plan.UnlockArea(id) && state.goldUnits == before - paid &&
                    state.expansions.Count == count + 1 && state.expansions.Last().id == id &&
                    state.expansions.Last().editCount == boundary && !plan.CanUndo && !plan.Undo() &&
                    state.edits.Count == boundary && plan.AreaCells(id).All(c => plan.CheckGround(c) == Problem.None),
                    "single payment, usable land and undo boundary " + id);
            }

            Open(0);
            var previous = plan.Roads.ToHashSet();
            var west = plan.AreaCells(0).First(c => plan.PlanRoad(c, route) == Problem.None && route.Count > 1);
            Check(plan.LayRoute(west) == Problem.None && plan.IsRoad(west) && plan.Undo() &&
                previous.SetEquals(plan.Roads) && !plan.CanUndo && plan.LayRoute(west) == Problem.None,
                "undo only new roads on purchased land");
            foreach (int id in new[] { 4, 1, 5, 2, 6 }) Open(id);
            Check(!state.CanExpand(8) && !plan.UnlockArea(8), "summit requires both plateaus");
            foreach (int id in new[] { 3, 7, 8 }) Open(id);

            void CheckTerrain()
            {
                var surface = map.GetSurfaceTiles();
                Check(surface.Length == 664 && surface.All(t => t.level == 0 && t.kind != MapTileKind.Reserved) &&
                    surface.Where(t => heights.Contains(t.coordinate)).All(t =>
                        (t.transform.position - plan.Centre(t.coordinate)).sqrMagnitude < .0001f) &&
                    ids.All(id => state.AreaOpen(id) && plan.AreaCells(id).All(c => plan.AreaAt(c) == id)),
                    "all 373 expansion cells lowered and indexed");
            }

            void Reload()
            {
                var roads = plan.Roads.ToHashSet();
                long balance = state.goldUnits;
                (map, store, herd, plan) = Load();
                state = store.Data;
                CheckTerrain();
                Check(roads.SetEquals(plan.Roads) && plan.IsRoad(west) && !plan.CanUndo && !plan.Undo() &&
                    ids.All(i => !plan.UnlockArea(i)) && state.goldUnits == balance, "replay roads, balance and purchases");
            }

            CheckTerrain();
            Reload(); // Several purchases share the final edit boundary.
            var north = herd.Pen(grass[1].Region.habitatId);
            var next = plan.Items.Single(i => i.habitat == north.Region);
            Check(herd.PurchaseLand(north), "buy second plot");
            var target = new[] { 8, 6, 7 }.SelectMany(plan.AreaCells).First(c => plan.Preview(next, c, 0).valid);
            var preview = plan.Preview(next, target, 0);
            Check(preview.cells.Any(c => plan.AreaAt(c) >= 6) && plan.InstallFinished(store, next, target, 0) == Problem.None,
                "install on lowered northern terrain");
            plan.SetExhibits(herd);
            void CheckVisit()
            {
                var pen = herd.Pen(north.Region.habitatId);
                var walk = new ZooWalkways(map, plan);
                Check(herd.IsOpen(pen) && walk.CanVisit(pen) && plan.PenAccess(pen) == preview.access &&
                    preview.cells.SetEquals(pen.Region.GetTiles().Select(t => t.coordinate)) &&
                    walk.Route(walk.Gate, plan.Centre(preview.access)).Count >= 2, "connected northern exhibit");
            }
            CheckVisit();
            Reload();
            CheckVisit();

            // A receipt inside the first multi-cell road must not partially replay the purchase.
            int firstBoundary = state.expansions[0].editCount;
            state.expansions[0].editCount--;
            Check(store.Save(), "write malformed expansion fixture");
            store.Load();
            Check(store.Recovered && store.Data.expansions[0].editCount == firstBoundary && store.Save(),
                "recover the last complete road and purchase from backup");
            Debug.Log("ZL_EXPANSIONS PASS | 9 areas, 373 cells, transactions, roads, undo, northern exhibit and replay");
            ZooDistrictChecks.Run(freshMap, catalog, path + ".districts");
        }
    }
}
