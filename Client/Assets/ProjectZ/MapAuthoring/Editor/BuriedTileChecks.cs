using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class BuriedTileChecks
    {
        static readonly StringBuilder Report = new StringBuilder();
        static int checks;
        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            checks++;
        }
        static string Key(MapTile t) => t.coordinate.x + "," + t.coordinate.y + "," + t.level;
        static string[] Surface(ZooMap map) => map.GetSurfaceTiles().Select(t => Key(t) + ":" +
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(t.sourcePrefab)) + ":" + t.rotationSteps).OrderBy(x => x).ToArray();
        static string[] Tiles(ZooMap map) => map.GetTiles().Select(t => Key(t) + ":" +
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(t.sourcePrefab))).OrderBy(x => x).ToArray();
        static string[] Cave(ZooMap map) => map.transform.Find("Cave_Natural").GetComponentsInChildren<Transform>(true)
            .Select(t => t.name + ":" + t.localPosition.ToString("R") + ":" + t.localRotation.ToString("R") + ":" + t.localScale.ToString("R"))
            .OrderBy(x => x).ToArray();
        static Ray[] Rays(ZooMap map)
        {
            var result = new List<Ray>();
            foreach (var tile in map.GetSurfaceTiles())
            {
                var p = map.CellPosition(tile.coordinate);
                result.Add(new Ray(p + Vector3.up * 30, Vector3.down));
            }
            for (int y = 0; y <= 20; y++)
            for (int x = -49; x <= 49; x += 2)
            {
                float h = .05f + y * .5f;
                result.Add(new Ray(new Vector3(x, h, -55), Vector3.forward));
                result.Add(new Ray(new Vector3(x, h, 55), Vector3.back));
                result.Add(new Ray(new Vector3(-55, h, x), Vector3.right));
                result.Add(new Ray(new Vector3(55, h, x), Vector3.left));
            }
            // Rays from inside the cave verify its roof, walls and floor as well as the entrance.
            for (int z = 17; z <= 25; z++)
            foreach (var d in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                result.Add(new Ray(new Vector3(0, 2.3f, z), d));
            return result.Select(r => new Ray(map.transform.TransformPoint(r.origin), map.transform.TransformDirection(r.direction))).ToArray();
        }
        static float[] Hits(PhysicsScene physics, Ray[] rays)
        {
            Physics.SyncTransforms();
            return rays.Select(r => physics.Raycast(r.origin, r.direction, out var hit, 200) ? hit.distance : -1).ToArray();
        }
        public static void RunAndApply()
        {
            string output = Path.GetFullPath("TerrainValidation");
            Directory.CreateDirectory(output);
            try
            {
                Run();
                File.WriteAllText(Path.Combine(output, "result.txt"), "PASS checks=" + checks + "\n" + Report);
                Debug.Log("Terrain optimization PASS: " + checks + " checks. " + Report);
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL\n" + error + "\n" + Report);
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }
        public static void RunInEditor()
        {
            checks = 0; Report.Clear();
            string output = Path.GetFullPath("../Document/Validation/TerrainOptimization_Result.txt");
            try
            {
                Run();
                File.WriteAllText(output, "PASS checks=" + checks + "\n" + Report);
                Debug.Log("Terrain optimization PASS: " + checks + " checks. " + Report);
            }
            catch (Exception error)
            {
                File.WriteAllText(output, "FAIL\n" + error + "\n" + Report);
                Debug.LogException(error);
            }
            finally
            {
                var temporary = SceneManager.GetSceneByName("TerrainOptimizationChecks");
                if (temporary.IsValid()) EditorSceneManager.CloseScene(temporary, true);
            }
        }
        static void Run()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            scene.name = "TerrainOptimizationChecks";
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(KayKitHexSetup.StarterPath), scene);
            root.transform.position = new Vector3(1000, 0, 1000);
            var map = root.GetComponent<ZooMap>();
            // Work on a regular editable hierarchy; never edit the source during the regression checks.
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            BuriedTileOptimizer.RestoreAll(map, false);
            var originalTiles = Tiles(map); var originalSurface = Surface(map); var originalCave = Cave(map);
            int before = map.GetTiles().Length;
            int renderersBefore = root.GetComponentsInChildren<Renderer>(true).Length;
            int collidersBefore = root.GetComponentsInChildren<Collider>(true).Length;
            var rays = Rays(map); var hits = Hits(scene.GetPhysicsScene(), rays);
            Check(hits.Count(h => h >= 0) >= originalSurface.Length, "Baseline raycasts did not hit the map.");
            int removed = BuriedTileOptimizer.Optimize(map, false);
            Check(removed > 0, "No buried blocks removed.");
            Check(map.GetTiles().Length == before - removed, "Block count mismatch.");
            Check(map.GetComponent<BuriedMapTiles>().tiles.Count == removed, "Compressed record count mismatch.");
            Check(Surface(map).SequenceEqual(originalSurface), "Surface coordinates, height or visual changed.");
            Check(Cave(map).SequenceEqual(originalCave), "Cave geometry changed.");
            Check(map.ValidateMap().Count == 0, "Map validation failed.");
            Check(BuriedTileOptimizer.Optimize(map, false) == 0, "Optimization is not idempotent.");
            var afterHits = Hits(scene.GetPhysicsScene(), rays);
            for (int i = 0; i < rays.Length; i++) Check(Mathf.Abs(hits[i] - afterHits[i]) < .001f, "Visible collision changed at ray " + i);
            Report.AppendLine("Tiles: " + before + " -> " + map.GetTiles().Length + "; removed=" + removed);
            Report.AppendLine("Renderers: " + renderersBefore + " -> " + root.GetComponentsInChildren<Renderer>(true).Length);
            Report.AppendLine("Colliders: " + collidersBefore + " -> " + root.GetComponentsInChildren<Collider>(true).Length);
            Report.AppendLine("Surface columns preserved=" + originalSurface.Length + "; matching terrain/cave rays=" + rays.Length);
            var record = map.GetComponent<BuriedMapTiles>().tiles.First(t => t.level == 0);
            var cell = record.coordinate;
            int previousLevel = map.FindTile(cell).level;
            MapAuthoringTools.GroupUndo("Check terrain digging", () => MapAuthoringTools.RemoveTopTile(map, cell));
            Check(map.FindTile(cell) != null && map.FindTile(cell).level == previousLevel - 1, "Digging did not restore the next layer.");
            Check(map.ValidateMap().Count == 0, "Digging produced invalid tiles.");
            Undo.PerformUndo();
            Check(Surface(map).SequenceEqual(originalSurface), "Undo did not restore the surface.");
            Check(map.GetComponent<BuriedMapTiles>().tiles.Count == removed, "Undo did not restore compressed records.");
            Check(BuriedTileOptimizer.RestoreAll(map, false) == removed, "Full restore count mismatch.");
            Check(Tiles(map).SequenceEqual(originalTiles), "Full restore did not reproduce original coordinates and prefabs.");
            Check(map.ValidateMap().Count == 0, "Restored map validation failed.");
            // Leave a gap beside a previously buried cell: it must now stay visible.
            var testTile = map.GetTiles().First(t => t.coordinate == cell && t.level == 0);
            var neighbour = map.GetTiles().First(t => t.coordinate == cell + HexGrid.Directions[0] && t.level == 0);
            UnityEngine.Object.DestroyImmediate(neighbour.gameObject);
            BuriedTileOptimizer.Optimize(map, false);
            Check(testTile != null, "An exposed boundary block was removed.");
            UnityEngine.Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(scene, true);
            // Save only after the regression checks have passed.
            var contents = PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                int added = BuriedTileOptimizer.Optimize(contents.GetComponent<ZooMap>(), false);
                Check(contents.GetComponent<BuriedMapTiles>().tiles.Count == removed, "Saved prefab removal count mismatch.");
                if (added > 0) PrefabUtility.SaveAsPrefabAsset(contents, KayKitHexSetup.StarterPath);
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            contents = PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                var saved = contents.GetComponent<ZooMap>();
                Check(Surface(saved).SequenceEqual(originalSurface), "Saved prefab surface changed.");
                Check(saved.ValidateMap().Count == 0, "Saved prefab validation failed.");
                Check(saved.GetComponent<BuriedMapTiles>().tiles.All(t => t.parent != null && t.sourcePrefab != null), "Broken compressed references.");
                Check(BuriedTileOptimizer.RestoreAll(saved, false) == removed, "Saved prefab restore count mismatch.");
                Check(Tiles(saved).SequenceEqual(originalTiles), "Saved prefab restore changed data.");
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            Report.AppendLine("PASS: cave preserved, exposed boundary preserved, idempotence, dig/undo, full restore, save/reload.");
            Report.AppendLine("The inaccessible underside of level zero is intentionally excluded. FPS was not benchmarked.");
        }
    }
}
