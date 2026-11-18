using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class KayKitIslandLayout
    {
        public static void Build()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            bool inStage = stage != null && stage.assetPath == KayKitHexSetup.StarterPath;
            var root = inStage ? stage.prefabContentsRoot : PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                var map = root.GetComponent<ZooMap>();
                // The saved starter is empty; never silently discard later edits.
                if (map.GetTiles().Length != 0) throw new InvalidOperationException("Target contains tiles; refusing to replace existing edits.");
                var grass = map.tilePalette.tiles.First(t => t.label == "hex_grass");
                var water = map.tilePalette.tiles.First(t => t.label == "hex_water");
                var container = new GameObject("Island_Tiles_100x100");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(container, root.scene);
                container.transform.SetParent(root.transform, false);
                int columns = 0, blocks = 0, sea = 0, maxLevel = 0;
                // Whole hexagons inside a 100 x 100 world-unit envelope.
                for (int q = -70; q <= 70; q++)
                for (int r = -70; r <= 70; r++)
                {
                    var cell = new Vector2Int(q, r);
                    Vector3 p = map.CellPosition(cell);
                    if (Mathf.Abs(p.x) > 49 || Mathf.Abs(p.z) > 49.13f) continue;
                    float angle = Mathf.Atan2(p.z, p.x);
                    float coast = 35 + 2.5f * Mathf.Sin(angle * 3) + 2 * Mathf.Cos(angle * 5);
                    float distance = new Vector2(p.x, p.z).magnitude;
                    bool ocean = distance > coast;
                    int top = 0;
                    if (!ocean)
                    {
                        float mountain = Mathf.Max(Peak(p, -15, 20, 11, 8), Peak(p, 0, 26, 12, 11), Peak(p, 17, 21, 10, 7));
                        top = 1 + Mathf.FloorToInt(mountain);
                    }
                    columns++; if (ocean) sea++; maxLevel = Mathf.Max(maxLevel, top);
                    for (int level = 0; level <= top; level++)
                    {
                        Add(map, container.transform, cell, level, ocean ? water : grass);
                        blocks++;
                    }
                }
                map.showCoordinates = false; map.showTileOutlines = false;
                var issues = map.ValidateMap();
                if (issues.Count > 0) throw new InvalidOperationException(string.Join("\n", issues.Select(i => i.message)));
                PrefabUtility.SaveAsPrefabAsset(root, KayKitHexSetup.StarterPath);
                AssetDatabase.SaveAssets();
                string report = "PASS: ZooMap_KayKit updated in place; original GUID retained.\n" +
                    "100x100 world-unit envelope using whole KayKit hexagons (edge is stepped).\n" +
                    $"Columns={columns}; blocks={blocks}; water columns={sea}; maximum level={maxLevel}; ValidateMap issues=0.\n" +
                    "All blocks retain MapTile coordinates, levels, source prefab, palette transforms and mesh colliders.\n";
                File.WriteAllText("../Document/Validation/KayKit_Island_Result.txt", report);
                if (!Application.isBatchMode)
                {
                    var opened = PrefabStageUtility.OpenPrefab(KayKitHexSetup.StarterPath);
                    Selection.activeGameObject = opened.prefabContentsRoot;
                    if (SceneView.lastActiveSceneView != null)
                        SceneView.lastActiveSceneView.LookAt(root.transform.position, Quaternion.Euler(55, 0, 0), 75);
                }
            }
            finally { if (!inStage) PrefabUtility.UnloadPrefabContents(root); }
        }

        static float Peak(Vector3 p, float x, float z, float radius, float height)
        { return Mathf.Max(0, 1 - Vector2.Distance(new Vector2(p.x, p.z), new Vector2(x, z)) / radius) * height; }

        static void Add(ZooMap map, Transform parent, Vector2Int cell, int level, HexTileBrush brush)
        {
            var go = new GameObject($"Tile_{cell.x}_{cell.y}_L{level}");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, map.gameObject.scene);
            go.transform.SetParent(parent, false);
            var tile = go.AddComponent<MapTile>();
            tile.coordinate = cell; tile.level = level; tile.kind = MapTileKind.Decoration;
            tile.sourcePrefab = brush.prefab;
            go.transform.localPosition = map.TilePosition(tile);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(brush.prefab, map.gameObject.scene);
            visual.transform.SetParent(go.transform, false);
            var rotation = Quaternion.Euler(0, map.orientation == HexOrientation.PointyTop ? 30 : 0, 0);
            visual.transform.localPosition = rotation * brush.offset * map.hexRadius;
            visual.transform.localRotation = rotation * Quaternion.Euler(brush.euler);
            visual.transform.localScale = brush.scale * map.hexRadius;
            foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.GetComponent<Collider>() == null)
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
        }
    }
}
