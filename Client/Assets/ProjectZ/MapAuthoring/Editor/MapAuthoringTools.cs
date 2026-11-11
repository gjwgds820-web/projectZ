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
            var go = Child("Habitat_" + index.ToString("00"), map.transform);
            var region = Undo.AddComponent<HabitatRegion>(go);
            region.habitatId = "habitat_" + index.ToString("00");
            region.displayName = "서식지 " + index;
            Dirty(map);
            return region;
        }

        public static MapFacility AddFacility(ZooMap map, MapFacilityKind kind)
        {
            var ids = new HashSet<string>();
            foreach (var f in map.GetFacilities()) ids.Add(f.facilityId);
            int index = 1;
            while (ids.Contains("facility_" + index.ToString("00"))) index++;
            var go = Child(kind + "_" + index.ToString("00"), map.transform);
            var facility = Undo.AddComponent<MapFacility>(go);
            facility.facilityId = "facility_" + index.ToString("00");
            facility.kind = kind;
            facility.capacity = kind == MapFacilityKind.RestRoom || kind == MapFacilityKind.StaffOffice ? 2 : kind == MapFacilityKind.Shelter ? 5 : 0;
            facility.accessPoint = Child("AccessPoint", go.transform).transform;
            Dirty(map);
            return facility;
        }

        public static MapTile AddTile(ZooMap map, Vector2Int coordinate, MapTileKind kind, HabitatRegion habitat)
        {
            if (map.FindTile(coordinate) != null) throw new InvalidOperationException("이미 타일이 있는 좌표입니다: " + coordinate);
            if (kind == MapTileKind.Habitat && (habitat == null || habitat.Map != map))
                throw new InvalidOperationException("같은 맵의 서식지를 먼저 선택하세요.");
            if (map.tilePrefab == null || !PrefabUtility.IsPartOfPrefabAsset(map.tilePrefab))
                throw new InvalidOperationException("Tile Prefab에 Project 창의 프리팹을 지정하세요.");
            var go = Child("Tile_" + coordinate.x + "_" + coordinate.y, map.transform);
            go.transform.localPosition = map.CellPosition(coordinate);
            var tile = Undo.AddComponent<MapTile>(go);
            tile.coordinate = coordinate;
            tile.kind = kind;
            tile.habitat = kind == MapTileKind.Habitat ? habitat : null;
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(map.tilePrefab, map.gameObject.scene);
            visual.name = "Visual";
            visual.transform.SetParent(go.transform, false);
            visual.transform.localPosition = map.tileVisualOffset;
            visual.transform.localRotation = Quaternion.Euler(map.tileVisualEuler);
            visual.transform.localScale = map.tileVisualScale;
            Undo.RegisterCreatedObjectUndo(visual, "타일 외형 배치");
            Dirty(map);
            return tile;
        }

        public static void SnapTiles(ZooMap map)
        {
            foreach (var tile in map.GetTiles())
            {
                Undo.RecordObject(tile.transform, "타일 좌표 정렬");
                tile.transform.position = map.transform.TransformPoint(map.CellPosition(tile.coordinate));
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
            var root = Child("Generated_Fences", map.transform);
            Undo.AddComponent<GeneratedMapFences>(root);
            var occupiedEdges = new HashSet<string>();
            foreach (var region in map.GetHabitats())
            {
                var cells = new HashSet<Vector2Int>();
                foreach (var tile in region.GetTiles()) cells.Add(tile.coordinate);
                foreach (var cell in cells)
                {
                    for (int edge = 0; edge < 6; edge++)
                    {
                        var neighbour = map.NeighbourAcrossEdge(cell, edge);
                        if (cells.Contains(neighbour) || region.IsGate(cell, edge)) continue;
                        var neighbourTile = map.FindTile(neighbour);
                        if (neighbourTile != null && neighbourTile.habitat != null &&
                            neighbourTile.habitat.IsGate(neighbour, (edge + 3) % 6)) continue;
                        string first = cell.x + "," + cell.y, second = neighbour.x + "," + neighbour.y;
                        string key = string.CompareOrdinal(first, second) < 0 ? first + "/" + second : second + "/" + first;
                        if (!occupiedEdges.Add(key)) continue;
                        var a = map.CellPosition(cell) + HexGrid.Corner(edge, map.hexRadius, map.orientation);
                        var b = map.CellPosition(cell) + HexGrid.Corner(edge + 1, map.hexRadius, map.orientation);
                        var fence = (GameObject)PrefabUtility.InstantiatePrefab(map.fencePrefab, map.gameObject.scene);
                        fence.name = "Fence_" + cell.x + "_" + cell.y + "_E" + edge;
                        fence.transform.SetParent(root.transform, false);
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
