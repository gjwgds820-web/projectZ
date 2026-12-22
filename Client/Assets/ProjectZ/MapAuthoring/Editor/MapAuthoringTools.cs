using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class MapAuthoringTools
    {
        public static void Dirty(ZooMap map)
        {
            EditorUtility.SetDirty(map);
            if (map.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            PrefabUtility.RecordPrefabInstancePropertyModifications(map);
        }

        static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, parent.gameObject.scene);
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, name);
            return go;
        }

        public static HabitatRegion AddHabitat(ZooMap map)
        {
            var used = new HashSet<string>();
            foreach (var h in map.GetHabitats()) used.Add(h.habitatId);
            int index = 1;
            while (used.Contains("habitat_" + index.ToString("00"))) index++;
            var layout = map.GetComponent<ZooLayout>();
            var go = Child("Habitat_" + index.ToString("00"), layout ? layout.habitats : map.transform);
            var region = Undo.AddComponent<HabitatRegion>(go);
            region.habitatId = "habitat_" + index.ToString("00");
            region.displayName = "서식지 " + index;
            Dirty(map);
            return region;
        }

        public static MapFacility AddFacility(ZooMap map, MapFacilityKind kind)
        {
            if (kind == MapFacilityKind.Transport)
                throw new InvalidOperationException("이전 지도 복원 전용 시설입니다.");
            var ids = new HashSet<string>();
            foreach (var f in map.GetFacilities()) ids.Add(f.facilityId);
            int index = 1;
            while (ids.Contains("facility_" + index.ToString("00"))) index++;
            var layout = map.GetComponent<ZooLayout>();
            var parent = map.transform;
            if (layout)
            {
                if (kind == MapFacilityKind.Entrance)
                    throw new InvalidOperationException("동물원 정문은 고정 시설입니다.");
                parent = kind == MapFacilityKind.Decoration ? layout.decorations : layout.buildings;
            }
            var go = Child(kind + "_" + index.ToString("00"), parent);
            var facility = Undo.AddComponent<MapFacility>(go);
            facility.facilityId = "facility_" + index.ToString("00");
            facility.kind = kind;
            facility.capacity = kind == MapFacilityKind.RestRoom || kind == MapFacilityKind.StaffOffice ? 2 : kind == MapFacilityKind.Shelter ? 5 : 0;
            facility.accessPoint = Child("AccessPoint", go.transform).transform;
            Dirty(map);
            return facility;
        }

        public static MapTile AddTile(ZooMap map, Vector2Int coordinate, MapTileKind kind, HabitatRegion habitat,
            HexTileBrush brush = null, int rotationSteps = 0)
        {
            var previous = map.FindTile(coordinate);
            // Raising ground keeps its logical habitat/path assignment.
            if (previous != null) { kind = previous.kind; habitat = previous.habitat; }
            if (kind == MapTileKind.Habitat && (habitat == null || habitat.Map != map))
                throw new InvalidOperationException("같은 맵의 서식지를 먼저 선택하세요.");
            var prefab = brush != null ? brush.prefab : map.tilePrefab;
            if (prefab == null || !PrefabUtility.IsPartOfPrefabAsset(prefab))
                throw new InvalidOperationException("타일 팔레트 또는 Tile Prefab에서 프리팹을 선택하세요.");
            if (float.IsNaN(map.layerHeight) || float.IsInfinity(map.layerHeight) || map.layerHeight < .01f)
                throw new InvalidOperationException("Layer Height는 0.01 이상이어야 합니다.");
            int level = previous != null ? checked(previous.level + 1) : 0;
            var layout = map.GetComponent<ZooLayout>();
            var parent = layout ? layout.TileParent(coordinate, level) : map.transform;
            if (layout && previous && previous.kind == MapTileKind.Reserved) parent = previous.transform.parent;
            var go = Child("Tile_" + coordinate.x + "_" + coordinate.y + "_L" + level, parent);
            var tile = Undo.AddComponent<MapTile>(go);
            tile.coordinate = coordinate;
            tile.level = level;
            tile.sourcePrefab = prefab;
            tile.rotationSteps = ((rotationSteps % 6) + 6) % 6;
            tile.kind = kind;
            tile.habitat = kind == MapTileKind.Habitat ? habitat : null;
            go.transform.position = map.transform.TransformPoint(map.TilePosition(tile));
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, map.gameObject.scene);
            visual.name = "Visual";
            visual.transform.SetParent(go.transform, false);
            var rotation = Quaternion.Euler(0, tile.rotationSteps * 60 +
                (brush != null && map.orientation == HexOrientation.PointyTop ? 30 : 0), 0);
            visual.transform.localPosition = rotation * (brush != null ? brush.offset * map.hexRadius : map.tileVisualOffset);
            visual.transform.localRotation = rotation * Quaternion.Euler(brush != null ? brush.euler : map.tileVisualEuler);
            visual.transform.localScale = brush != null ? brush.scale * map.hexRadius : map.tileVisualScale;
            // Add picking colliders only to instances; preserve original KayKit prefabs.
            foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.GetComponent<Collider>() == null)
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
            Undo.RegisterCreatedObjectUndo(visual, "타일 외형 배치");
            Dirty(map);
            return tile;
        }

        public static void RemoveTopTile(ZooMap map, Vector2Int coordinate)
        {
            var tile = map.FindTile(coordinate);
            if (tile == null) return;
            BuriedTileOptimizer.RestoreAround(map, coordinate, tile.level);
            Undo.DestroyObjectImmediate(tile.gameObject);
            Dirty(map);
        }

        // Top-face picking also works in Prefab Mode, without relying on Physics scene state.
        public static bool PickCell(ZooMap map, Ray worldRay, out Vector2Int cell)
        {
            cell = default;
            var ray = new Ray(map.transform.InverseTransformPoint(worldRay.origin),
                map.transform.InverseTransformVector(worldRay.direction));
            if (Mathf.Abs(ray.direction.y) < .00001f) return false;
            float nearest = float.PositiveInfinity;
            foreach (var tile in map.GetSurfaceTiles())
            {
                float distance = (tile.level * map.layerHeight - ray.origin.y) / ray.direction.y;
                if (distance < 0 || distance >= nearest) continue;
                if (HexGrid.Cell(ray.GetPoint(distance), map.hexRadius, map.orientation) != tile.coordinate) continue;
                nearest = distance;
                cell = tile.coordinate;
            }
            if (!float.IsPositiveInfinity(nearest)) return true;
            float ground = -ray.origin.y / ray.direction.y;
            if (ground < 0) return false;
            cell = HexGrid.Cell(ray.GetPoint(ground), map.hexRadius, map.orientation);
            return true;
        }

        public static void SnapTiles(ZooMap map)
        {
            foreach (var tile in map.GetTiles())
            {
                Undo.RecordObject(tile.transform, "타일 좌표 정렬");
                tile.transform.position = map.transform.TransformPoint(map.TilePosition(tile));
                PrefabUtility.RecordPrefabInstancePropertyModifications(tile.transform);
            }
            Dirty(map);
        }

        public static void RebuildFences(ZooMap map)
        {
            var issues = map.ValidateMap();
            if (issues.Count != 0) throw new InvalidOperationException("맵 검사 오류를 먼저 해결하세요: " + issues[0].message);
            if (map.fencePrefab == null || !PrefabUtility.IsPartOfPrefabAsset(map.fencePrefab))
                throw new InvalidOperationException("Fence Prefab에 울타리 프리팹을 지정하세요.");
            if (float.IsNaN(map.fenceNativeLength) || float.IsInfinity(map.fenceNativeLength) || map.fenceNativeLength < .01f)
                throw new InvalidOperationException("Fence Native Length는 0.01 이상이어야 합니다.");
            // A rebuild touches only explicitly generated fence containers, never user decoration.
            foreach (var marker in map.GetComponentsInChildren<GeneratedMapFences>(true))
                Undo.DestroyObjectImmediate(marker.gameObject);
            var layout = map.GetComponent<ZooLayout>();
            var root = layout ? Child("GeneratedFences", layout.habitats) : Child("Generated_Fences", map.transform);
            Undo.AddComponent<GeneratedMapFences>(root);
            var occupiedEdges = new HashSet<string>();
            foreach (var region in map.GetHabitats())
            {
                var cells = new HashSet<Vector2Int>();
                foreach (var tile in region.GetTiles()) cells.Add(tile.coordinate);
                foreach (var cell in cells)
                {
                    var top = map.FindTile(cell);
                    for (int edge = 0; edge < 6; edge++)
                    {
                        var neighbour = map.NeighbourAcrossEdge(cell, edge);
                        if (cells.Contains(neighbour) || region.IsGate(cell, edge)) continue;
                        var neighbourTile = map.FindTile(neighbour);
                        if (neighbourTile != null && neighbourTile.level == top.level && neighbourTile.habitat != null &&
                            neighbourTile.habitat.IsGate(neighbour, (edge + 3) % 6)) continue;
                        string first = cell.x + "," + cell.y, second = neighbour.x + "," + neighbour.y;
                        string key = (string.CompareOrdinal(first, second) < 0 ? first + "/" + second : second + "/" + first) + ":" + top.level;
                        if (!occupiedEdges.Add(key)) continue;
                        var a = map.TilePosition(top) + HexGrid.Corner(edge, map.hexRadius, map.orientation);
                        var b = map.TilePosition(top) + HexGrid.Corner(edge + 1, map.hexRadius, map.orientation);
                        var fence = (GameObject)PrefabUtility.InstantiatePrefab(map.fencePrefab, map.gameObject.scene);
                        fence.name = "Fence_" + cell.x + "_" + cell.y + "_E" + edge;
                        fence.transform.SetParent(root.transform, false);
                        if (layout && !region.initiallyUnlocked)
                        {
                            fence.SetActive(false);
                            PrefabUtility.RecordPrefabInstancePropertyModifications(fence);
                        }
                        fence.transform.localPosition = (a + b) * .5f + Vector3.up * map.fenceHeightOffset;
                        fence.transform.localRotation = Quaternion.FromToRotation(Vector3.right, (b - a).normalized);
                        var scale = map.fencePrefab.transform.localScale;
                        scale.x *= map.hexRadius / map.fenceNativeLength;
                        fence.transform.localScale = scale;
                        Undo.RegisterCreatedObjectUndo(fence, "외곽 울타리 생성");
                    }
                }
            }
            Dirty(map);
        }

        public static void GroupUndo(string label, Action action)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(label);
            try { action(); }
            finally { Undo.CollapseUndoOperations(group); }
        }
    }
}
