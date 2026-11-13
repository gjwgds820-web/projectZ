using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    /// <summary>Compacts only unmodified solid KayKit grass surrounded above and on all six sides.
    /// Level zero is the sealed base of this ground map; the underside is outside the play area.
    /// A missing neighbour, shoreline, custom visual or cave opening prevents removal.</summary>
    public static class BuriedTileOptimizer
    {
        static Vector3Int Key(Vector2Int cell, int level) => new Vector3Int(cell.x, cell.y, level);

        static bool IsSolid(ZooMap map, MapTile tile)
        {
            if (tile.sourcePrefab == null || tile.sourcePrefab.name != "hex_grass" ||
                tile.kind != MapTileKind.Decoration || tile.habitat != null || !tile.gameObject.activeSelf ||
                tile.gameObject.layer != 0 || tile.gameObject.tag != "Untagged" ||
                tile.GetComponents<Component>().Length != 2 || tile.transform.childCount != 1 ||
                (map.transform.InverseTransformPoint(tile.transform.position) - map.TilePosition(tile)).sqrMagnitude > .000001f ||
                Quaternion.Angle(tile.transform.localRotation, Quaternion.identity) > .01f ||
                (tile.transform.localScale - Vector3.one).sqrMagnitude > .000001f) return false;
            var brush = map.tilePalette != null ? map.tilePalette.tiles.Find(b => b.prefab == tile.sourcePrefab) : null;
            if (brush == null) return false;
            var visual = tile.transform.GetChild(0);
            var rotation = Quaternion.Euler(0, tile.rotationSteps * 60 + (map.orientation == HexOrientation.PointyTop ? 30 : 0), 0);
            if ((visual.localPosition - rotation * brush.offset * map.hexRadius).sqrMagnitude > .000001f ||
                Quaternion.Angle(visual.localRotation, rotation * Quaternion.Euler(brush.euler)) > .01f ||
                (visual.localScale - brush.scale * map.hexRadius).sqrMagnitude > .000001f) return false;
            var filters = visual.GetComponentsInChildren<MeshFilter>(true);
            var sources = tile.sourcePrefab.GetComponentsInChildren<MeshFilter>(true);
            var renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
            var sourceRenderers = tile.sourcePrefab.GetComponentsInChildren<MeshRenderer>(true);
            if (filters.Length != 1 || sources.Length != 1 || filters[0].sharedMesh != sources[0].sharedMesh ||
                renderers.Length != 1 || sourceRenderers.Length != 1 || !renderers[0].enabled ||
                !renderers[0].sharedMaterials.SequenceEqual(sourceRenderers[0].sharedMaterials)) return false;
            if (visual.GetComponentsInChildren<Component>(true).Any(c => !(c is Transform) && !(c is MeshFilter) &&
                !(c is MeshRenderer) && !(c is MeshCollider))) return false;
            // The approved brush must really fill one regular hexagonal layer.
            var bounds = KayKitHexSetup.LocalMeshBounds(tile.sourcePrefab);
            if (Mathf.Abs(bounds.size.y * brush.scale.y * map.hexRadius - map.layerHeight) > .0001f) return false;
            return true;
        }

        public static int Optimize(ZooMap map, bool recordUndo = true)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Play 모드를 종료한 뒤 최적화하세요.");
            var all = map.GetTiles();
            var solid = all.Where(t => IsSolid(map, t)).ToArray();
            var occupied = new HashSet<Vector3Int>(solid.Select(t => Key(t.coordinate, t.level)));
            var store = map.GetComponent<BuriedMapTiles>();
            if (store != null) foreach (var t in store.tiles) occupied.Add(Key(t.coordinate, t.level));
            var candidates = solid.Where(t =>
                occupied.Contains(Key(t.coordinate, t.level + 1)) &&
                (t.level == 0 || occupied.Contains(Key(t.coordinate, t.level - 1))) &&
                HexGrid.Directions.All(d => occupied.Contains(Key(t.coordinate + d, t.level)))).ToArray();
            if (candidates.Length == 0) return 0;
            if (store == null) store = recordUndo ? Undo.AddComponent<BuriedMapTiles>(map.gameObject) : map.gameObject.AddComponent<BuriedMapTiles>();
            if (recordUndo) Undo.RegisterCompleteObjectUndo(store, "매립 타일 데이터 압축");
            foreach (var tile in candidates)
            {
                var visual = tile.transform.GetChild(0);
                store.tiles.Add(new BuriedMapTiles.Tile {
                    coordinate = tile.coordinate, level = tile.level, sourcePrefab = tile.sourcePrefab,
                    rotationSteps = tile.rotationSteps, parent = tile.transform.parent, name = tile.name,
                    visualName = visual.name, visualPosition = visual.localPosition,
                    visualRotation = visual.localRotation, visualScale = visual.localScale
                });
                if (recordUndo) Undo.DestroyObjectImmediate(tile.gameObject);
                else UnityEngine.Object.DestroyImmediate(tile.gameObject);
            }
            EditorUtility.SetDirty(store);
            MapAuthoringTools.Dirty(map);
            return candidates.Length;
        }

        // Restore newly exposed neighbours BEFORE deleting a surface block, so digging never opens a hole.
        public static int RestoreAround(ZooMap map, Vector2Int cell, int level, bool recordUndo = true)
        {
            return Restore(map, t => (t.coordinate == cell && t.level == level - 1) ||
                (t.level == level && HexGrid.Directions.Any(d => cell + d == t.coordinate)), recordUndo);
        }

        public static int RestoreAll(ZooMap map, bool recordUndo = true) => Restore(map, t => true, recordUndo);

        static int Restore(ZooMap map, Func<BuriedMapTiles.Tile, bool> predicate, bool recordUndo)
        {
            var store = map.GetComponent<BuriedMapTiles>();
            if (store == null) return 0;
            var records = store.tiles.Where(predicate).ToArray();
            if (records.Length == 0) return 0;
            if (records.Any(t => t.sourcePrefab == null)) throw new InvalidOperationException("복구용 타일 프리팹이 없습니다.");
            if (recordUndo) Undo.RegisterCompleteObjectUndo(store, "매립 타일 복구");
            foreach (var record in records)
            {
                var go = new GameObject(record.name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, map.gameObject.scene);
                go.transform.SetParent(record.parent != null ? record.parent : map.transform, false);
                var tile = go.AddComponent<MapTile>();
                tile.coordinate = record.coordinate; tile.level = record.level;
                tile.sourcePrefab = record.sourcePrefab; tile.rotationSteps = record.rotationSteps;
                tile.kind = MapTileKind.Decoration;
                go.transform.position = map.transform.TransformPoint(map.TilePosition(tile));
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(record.sourcePrefab, map.gameObject.scene);
                visual.name = record.visualName;
                visual.transform.SetParent(go.transform, false);
                visual.transform.localPosition = record.visualPosition;
                visual.transform.localRotation = record.visualRotation;
                visual.transform.localScale = record.visualScale;
                foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh != null && filter.GetComponent<Collider>() == null)
                        filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
                if (recordUndo) Undo.RegisterCreatedObjectUndo(go, "매립 타일 복구");
                store.tiles.Remove(record);
            }
            EditorUtility.SetDirty(store);
            MapAuthoringTools.Dirty(map);
            return records.Length;
        }
    }
}
