using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class KayKitCoastRefinement
    {
        public static void Apply()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            bool inStage = stage != null && stage.assetPath == KayKitHexSetup.StarterPath;
            var root = inStage ? stage.prefabContentsRoot : PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                var map = root.GetComponent<ZooMap>();
                var tiles = map.GetTiles();
                var surface = map.GetSurfaceTiles().ToDictionary(t => t.coordinate);
                var sea = surface.Values.Where(t => t.sourcePrefab != null && t.sourcePrefab.name == "hex_water").ToArray();
                var seaCells = sea.Select(t => t.coordinate).ToHashSet();
                var brushes = map.tilePalette.tiles.Where(b => b.label.StartsWith("hex_coast_") && !b.label.EndsWith("waterless")).ToArray();
                var profiles = new System.Collections.Generic.List<(HexTileBrush brush, int rotation, int wet)>();
                foreach (var brush in brushes)
                for (int rotation = 0; rotation < 6; rotation++)
                {
                    int wet = 0;
                    for (int edge = 0; edge < 6; edge++)
                    {
                        var p = (HexGrid.Corner(edge, 1, map.orientation)+HexGrid.Corner(edge+1, 1, map.orientation))*.49f;
                        if (Height(brush, rotation, p) < -.13f) wet |= 1 << edge;
                    }
                    profiles.Add((brush, rotation, wet));
                }
                var changes = new System.Collections.Generic.List<(MapTile tile, HexTileBrush brush, int rotation)>();
                foreach (var tile in surface.Values)
                {
                    if (tile.sourcePrefab == null || tile.sourcePrefab.name != "hex_grass") continue;
                    int wet = 0;
                    for (int edge = 0; edge < 6; edge++)
                        if (seaCells.Contains(map.NeighbourAcrossEdge(tile.coordinate, edge))) wet |= 1 << edge;
                    if (wet == 0) continue;
                    var coastTile = tiles.First(t => t.coordinate == tile.coordinate && t.level == 1);
                    var matches = profiles.Where(p => p.wet == wet).ToArray();
                    if (matches.Length == 0) throw new InvalidOperationException("Unsupported shoreline edge mask: " + wet);
                    changes.Add((coastTile, matches[0].brush, matches[0].rotation));
                }
                if (changes.Count == 0) throw new InvalidOperationException("No unrefined shoreline found.");
                // Match the water included in the coast assets; preserve every existing land level.
                foreach (var tile in sea)
                {
                    Undo.RecordObject(tile, "Align coastal water level");
                    Undo.RecordObject(tile.transform, "Align coastal water level");
                    tile.level = 1;
                    tile.gameObject.name = $"Tile_{tile.coordinate.x}_{tile.coordinate.y}_L1";
                    tile.transform.localPosition = map.TilePosition(tile);
                }
                foreach (var change in changes)
                {
                    var tile = change.tile;
                    foreach (var upper in tiles.Where(t => t != null && t.coordinate == tile.coordinate && t.level > 1))
                        Undo.DestroyObjectImmediate(upper.gameObject);
                    foreach (var child in tile.transform.Cast<Transform>().ToArray())
                        if (PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) == tile.sourcePrefab)
                            Undo.DestroyObjectImmediate(child.gameObject);
                    Undo.RecordObject(tile, "Refine KayKit coast");
                    tile.sourcePrefab = change.brush.prefab;
                    tile.rotationSteps = change.rotation;
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(change.brush.prefab, root.scene);
                    visual.transform.SetParent(tile.transform, false);
                    var rotation = Quaternion.Euler(0, change.rotation*60, 0);
                    visual.transform.localPosition = rotation * change.brush.offset * map.hexRadius;
                    visual.transform.localRotation = rotation * Quaternion.Euler(change.brush.euler);
                    visual.transform.localScale = change.brush.scale * map.hexRadius;
                    foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
                        if (filter.sharedMesh != null && filter.GetComponent<Collider>() == null)
                            filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
                    Undo.RegisterCreatedObjectUndo(visual, "Refine KayKit coast");
                    if (tile.GetComponentsInChildren<MeshFilter>().Length != 1)
                        throw new InvalidOperationException("Unexpected overlapping visual: " + tile.name);
                }
                var issues = map.ValidateMap();
                if (issues.Count != 0) throw new InvalidOperationException(string.Join("\n", issues.Select(i => i.message)));
                PrefabUtility.SaveAsPrefabAsset(root, KayKitHexSetup.StarterPath);
                AssetDatabase.SaveAssets();
                File.WriteAllText("../Document/Validation/KayKit_Coast_Result.txt", "PASS: shoreline edge masks match rotated KayKit coast meshes.\n" +
                    $"Coast tiles={changes.Count}; water level aligned={sea.Length}; total blocks={map.GetTiles().Length}; map issues=0.\n" +
                    string.Join("\n", changes.GroupBy(c => c.brush.label).Select(g => g.Key + ": " + g.Count())));
                Selection.activeGameObject = root;
                if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.LookAt(root.transform.position, Quaternion.Euler(55,0,0), 60);
            }
            finally { if (!inStage) PrefabUtility.UnloadPrefabContents(root); }
        }

        public static float Height(HexTileBrush brush, int rotation, Vector3 p)
        {
            float height = -100;
            var matrix = Matrix4x4.TRS(brush.offset, Quaternion.Euler(0, rotation * 60, 0) * Quaternion.Euler(brush.euler), brush.scale);
            foreach (var filter in brush.prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices; var triangles = mesh.triangles;
                var local = matrix * brush.prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int j = 0; j < triangles.Length; j += 3)
                {
                    var a = local.MultiplyPoint3x4(vertices[triangles[j]]);
                    var b = local.MultiplyPoint3x4(vertices[triangles[j+1]]);
                    var c = local.MultiplyPoint3x4(vertices[triangles[j+2]]);
                    float den = (b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
                    if (Mathf.Abs(den) < 1e-7f) continue;
                    float u = ((b.z-c.z)*(p.x-c.x)+(c.x-b.x)*(p.z-c.z))/den;
                    float v = ((c.z-a.z)*(p.x-c.x)+(a.x-c.x)*(p.z-c.z))/den;
                    if (u >= -.001f && v >= -.001f && u+v <= 1.001f) height = Mathf.Max(height, u*a.y+v*b.y+(1-u-v)*c.y);
                }
            }
            return height;
        }
    }
}
