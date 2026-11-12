using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapAuthoring.Editor
{
    // Run in an isolated project: -executeMethod ProjectZ.MapAuthoring.Editor.KayKitHexChecks.RunBatch
    public static class KayKitHexChecks
    {
        static readonly List<string> results = new List<string>();
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("KAYKIT CHECK FAILED: " + name);
            results.Add("PASS: " + name);
            Debug.Log(results.Last());
        }

        public static void RunBatch()
        {
            MapAuthoringChecks.RunBatch();
            RunChecks(true);
        }

        public static void RunLive() => RunChecks(false);

        static void RunChecks(bool includeLegacy)
        {
            results.Clear();
            Undo.IncrementCurrentGroup();
            int validationGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("KayKit isolated preview checks");
            var palette = KayKitHexSetup.CreatePalette();
            int sourceCount = AssetDatabase.FindAssets("t:Prefab", new[] { KayKitHexSetup.Source })
                .Select(AssetDatabase.GUIDToAssetPath).Count(p => Path.GetFileName(p).StartsWith("hex_"));
            Check(palette.tiles.Count == sourceCount && sourceCount > 50, "All hex prefabs included exactly once");
            Check(palette.tiles.Select(t => t.prefab).Distinct().Count() == sourceCount, "No duplicate palette entries");
            Check(palette.tiles.All(t => t.prefab != null && t.prefab.name.StartsWith("hex_")), "Only hex floor prefabs");
            var grass = palette.tiles.First(t => t.label == "hex_grass");
            var water = palette.tiles.First(t => t.label == "hex_water");
            var road = palette.tiles.First(t => t.label == "hex_road_A");
            var scene = EditorSceneManager.NewPreviewScene();
            string saved = "Assets/ProjectZ/MapAuthoring/Samples/KayKit_StackTest.prefab";
            try
            {
                var root = new GameObject("StackTest");
                SceneManager.MoveGameObjectToScene(root, scene);
                var map = root.AddComponent<ZooMap>();
                map.tilePalette = palette;
                map.layerHeight = palette.layerHeight;
                var region = MapAuthoringTools.AddHabitat(map);
                var cells = new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(1, 1) };
                foreach (var cell in cells) MapAuthoringTools.AddTile(map, cell, MapTileKind.Habitat, region, grass);
                var first = map.FindTile(Vector2Int.zero);
                Check(map.ValidateMap().Count == 0, "Four-cell habitat validates");
                Check(first.level == 0 && first.transform.localPosition.y == 0, "First click starts at ground");
                MapTile top = null;
                MapAuthoringTools.GroupUndo("Raise", () => {
                    MapAuthoringTools.AddTile(map, Vector2Int.zero, MapTileKind.Path, null, water);
                    top = MapAuthoringTools.AddTile(map, Vector2Int.zero, MapTileKind.Path, null, road, 2);
                });
                Check(map.GetTiles().Length == 6 && top.level == 2, "Three clicks create three separate layers");
                Check(top.sourcePrefab == road.prefab && first.sourcePrefab == grass.prefab, "Each layer retains selected prefab");
                Check(top.habitat == region && top.kind == MapTileKind.Habitat, "Stacking preserves habitat assignment");
                Check(region.GetTiles().Count == 4 && map.GetSurfaceTiles().Length == 4, "Vertical blocks do not increase habitat footprint");
                Check(map.FindTile(Vector2Int.zero) == top, "Column lookup returns top layer");
                Check(Mathf.Abs(top.transform.localPosition.y - 2 * map.layerHeight) < .0001f, "Layer height is applied");
                Check(Quaternion.Angle(top.transform.GetChild(0).localRotation, Quaternion.Euler(0, 120, 0) * Quaternion.Euler(road.euler)) < .01f, "60-degree rotation");
                Check(map.ResolveHabitat(first.GetComponentInChildren<Collider>()) == region, "Any layer resolves surface habitat");
                Check(map.ValidateMap().Count == 0, "Distinct levels at the same Q/R are valid");
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Check(map.GetTiles().Length == 4, "Stack Undo removes only new layers");
                Undo.PerformRedo();
                Check(map.GetTiles().Length == 6 && map.FindTile(Vector2Int.zero).level == 2, "Stack Redo restores levels and visuals");
                MapAuthoringTools.GroupUndo("Lower", () => MapAuthoringTools.RemoveTopTile(map, Vector2Int.zero));
                Check(map.GetTiles().Length == 5 && map.FindTile(Vector2Int.zero).level == 1, "Delete removes only top layer");
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Check(map.FindTile(Vector2Int.zero).level == 2, "Delete Undo restores top layer");
                Undo.PerformRedo();
                Check(map.FindTile(Vector2Int.zero).level == 1, "Delete Redo restores lower surface");
                MapAuthoringTools.RemoveTopTile(map, new Vector2Int(99, 99));
                Check(map.GetTiles().Length == 5, "Delete on empty ground is harmless");
                top = map.FindTile(Vector2Int.zero);
                var duplicate = UnityEngine.Object.Instantiate(top.gameObject, map.transform).GetComponent<MapTile>();
                Check(map.ValidateMap().Any(i => i.message.Contains("중복 타일 좌표")), "Duplicate same-coordinate same-level blocks rejected");
                UnityEngine.Object.DestroyImmediate(duplicate.gameObject);
                root.transform.position = new Vector3(13, 7, -9);
                root.transform.rotation = Quaternion.Euler(8, 31, 2);
                root.transform.localScale = new Vector3(1.7f, 1.3f, 2.1f);
                foreach (var tile in map.GetTiles()) tile.transform.position += Vector3.up * .8f;
                MapAuthoringTools.SnapTiles(map);
                Check(map.ValidateMap().Count == 0, "Snap preserves layers under translated rotated nonuniformly scaled map");
                var localTarget = map.TilePosition(top);
                var worldOrigin = map.transform.TransformPoint(localTarget + new Vector3(5, 5, -3));
                var ray = new Ray(worldOrigin, map.transform.TransformPoint(localTarget) - worldOrigin);
                Check(MapAuthoringTools.PickCell(map, ray, out var picked) && picked == Vector2Int.zero, "Oblique picking hits elevated surface in transformed map");
                var emptyCell = new Vector2Int(-5, -5);
                worldOrigin = map.transform.TransformPoint(map.CellPosition(emptyCell) + Vector3.up * 10);
                Check(MapAuthoringTools.PickCell(map, new Ray(worldOrigin, -map.transform.up), out picked) && picked == emptyCell, "Empty ground picking");
                var nativeBounds = KayKitHexSetup.LocalMeshBounds(grass.prefab);
                Check(Mathf.Abs(nativeBounds.max.y * grass.scale.y + grass.offset.y) < .0001f &&
                    Mathf.Abs(nativeBounds.min.y * grass.scale.y + grass.offset.y + palette.layerHeight) < .0001f,
                    "Canonical grass top is zero and bottom meets the next layer without gaps");
                var fence = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectZ/MapAuthoring/Samples/Fence_Preview.prefab");
                map.fencePrefab = fence;
                MapAuthoringTools.RebuildFences(map);
                var boundary = map.GetComponentInChildren<GeneratedMapFences>().transform;
                var elevatedFences = boundary.Cast<Transform>().Where(t => t.name.StartsWith("Fence_0_0_")).ToArray();
                Check(elevatedFences.Length > 0 && elevatedFences.All(t => Mathf.Abs(t.localPosition.y - map.layerHeight) < .0001f), "Boundary fences follow top layer");
                PrefabUtility.SaveAsPrefabAsset(root, saved);
                var all = new List<MapTile>();
                int index = 0;
                foreach (var entry in palette.tiles)
                {
                    var tile = MapAuthoringTools.AddTile(map, new Vector2Int(20 + index++, 0), MapTileKind.Decoration, null, entry);
                    all.Add(tile);
                }
                Check(all.Count == sourceCount && all.All(t => t.GetComponentsInChildren<MeshRenderer>().Length > 0), "Every palette prefab can be placed");
                Check(all.All(t => t.GetComponentsInChildren<Collider>().Length > 0), "Every placed hex has picking colliders");
                Check(palette.tiles.All(t => t.prefab.GetComponentsInChildren<Collider>().Length == 0), "Original KayKit prefabs remain unchanged");
                map.orientation = HexOrientation.PointyTop;
                var pointy = MapAuthoringTools.AddTile(map, new Vector2Int(99, 0), MapTileKind.Decoration, null, grass);
                Check(Quaternion.Angle(pointy.transform.GetChild(0).localRotation, Quaternion.Euler(0, 30, 0) * Quaternion.Euler(grass.euler)) < .01f, "Pointy-top orientation rotates the visual");
                Undo.RevertAllDownToGroup(validationGroup);
            }
            finally { Undo.RevertAllDownToGroup(validationGroup); EditorSceneManager.ClosePreviewScene(scene); }
            var loaded = PrefabUtility.LoadPrefabContents(saved);
            try
            {
                var map = loaded.GetComponent<ZooMap>();
                Check(map.ValidateMap().Count == 0, "Saved stacked prefab reload validates");
                Check(map.FindTile(Vector2Int.zero).level == 1 && map.GetTiles().Length == 5, "Levels survive serialization");
                Check(map.FindTile(Vector2Int.zero).sourcePrefab == water.prefab && map.tilePalette == palette, "Source prefab and palette survive serialization");
                Check(map.GetTiles().All(t => t.habitat != null && t.habitat.Map == map), "Habitat references survive serialization");
            }
            finally { PrefabUtility.UnloadPrefabContents(loaded); }
            string starter = KayKitHexSetup.CreateStarter(palette);
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(starter).GetComponent<ZooMap>();
            Check(ready.ValidateMap().Count == 0 && ready.GetTiles().Length == 10 && ready.GetSurfaceTiles().Length == 7, "Ready-to-edit KayKit starter prefab");
            AssetDatabase.SaveAssets();
            File.WriteAllLines(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "kaykit-validation.txt"), new[] {
                "Unity " + Application.unityVersion, "Existing map checks: " + (includeLegacy ? "22 passed" : "not rerun in live editor"),
                "KayKit checks: " + results.Count, "Palette entries: " + palette.tiles.Count,
                "Layer height at radius 1: " + palette.layerHeight, "Starter: " + starter
            }.Concat(results));
            Debug.Log("PROJECT Z KAYKIT VALIDATION COMPLETE: " + results.Count);
        }
    }
}
