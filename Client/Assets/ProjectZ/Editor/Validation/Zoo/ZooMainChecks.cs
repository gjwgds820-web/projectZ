using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooMainChecks
    {
        public const string ScenePath = "Assets/ProjectZ/Scenes/ZooMain.unity";

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("ZooMain: " + message);
        }

        [MenuItem("Tools/Project Z/Map/Validate Zoo Main")]
        public static void Run()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var map = roots.SelectMany(g => g.GetComponentsInChildren<ZooMap>()).Single();
                var view = roots.SelectMany(g => g.GetComponentsInChildren<ZooMapView>()).Single();
                Require(view.map == map && view.GetComponent<Camera>().orthographic, "지도와 카메라 연결");
                Require(view.GetComponent<HuntingCameraController>().allowMapOverview, "전체 보기 카메라 설정");
                Require(Mathf.Abs(view.transform.eulerAngles.x - 45) < .01f, "카메라 각도");
                Require(roots.Any(g => g.GetComponent<EventSystem>() && g.GetComponent<InputSystemUIInputModule>()), "터치 이벤트 시스템");
                Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == ScenePath), "빌드 장면 등록");
                foreach (var tr in roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
                    Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject) == 0, tr.name + " 스크립트 누락");
                foreach (var renderer in map.GetComponentsInChildren<MeshRenderer>(true))
                    Require(renderer.GetComponent<MeshFilter>().sharedMesh && renderer.sharedMaterials.All(m => m && m.shader && m.shader.isSupported),
                        renderer.name + " 메시 또는 재질 누락");
                ValidateMap(map, view.transform.forward);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        static void ValidateMap(ZooMap map, Vector3 cameraDirection)
        {
            var issues = map.ValidateMap();
            Require(issues.Count == 0, string.Join("\n", issues.Select(i => i.message)));
            var tiles = map.GetSurfaceTiles();
            Require(tiles.Length >= 664 && HexGrid.IsConnected(tiles.Select(t => t.coordinate).ToHashSet()), "동물원 대지 크기 또는 연결 상태");
            Require(tiles.Max(t => t.coordinate.y) >= 22 && tiles.Max(t => t.level) >= 4, "북쪽 산악 지형");
            var layout = map.GetComponent<ZooLayout>();
            Require(layout && map.transform.childCount == 9, "메인 맵 분류 개수");
            int ordinal = 0;
            foreach (var group in new[] { layout.harbor, layout.entrance, layout.buildings, layout.habitats,
                         layout.paths, layout.decorations, layout.ocean, layout.terrain, layout.expansion })
            {
                Require(group && group.parent == map.transform && group.GetSiblingIndex() == ordinal &&
                    group.name.StartsWith((ordinal + 1).ToString("00") + "_", StringComparison.Ordinal), "맵 분류 " + ordinal);
                ordinal++;
            }
            Require(layout.pathSurface && layout.pathEdge && layout.allowed && layout.blocked && layout.route && layout.meadow,
                "배치 미리보기 재질");
            Require(layout.entrance.GetComponent<MapFacility>().kind == MapFacilityKind.Entrance &&
                layout.buildings.GetComponentsInChildren<MapFacility>(true)
                    .Count(f => f.kind != MapFacilityKind.Transport) == 3, "고정 정문 및 운영 건물 분리");
            Require(layout.paths.Find("MainRoad") && layout.paths.Find("Walkway") && layout.paths.Find("Plaza") &&
                layout.decorations.Find("Fountain") && layout.terrain.Find("Mountains"), "경로 및 지형 분리");
            var ocean = layout.ocean.Find("WaterTiles");
            Require(ocean && ocean.GetComponent<MeshFilter>().sharedMesh.vertexCount > 6000 &&
                ocean.GetComponent<MeshRenderer>().sharedMaterial.shader.name == "ProjectZ/Zoo/HexSea", "육각형 바다");
            var harbor = map.GetComponentInChildren<ZooHarbor>();
            Require(harbor && harbor.fleet.Length >= 3 && harbor.transform.Find("Pier"), "항구 또는 선박 누락");
            Require(harbor.fleet[0].portOar && harbor.fleet[0].starboardOar, "첫 나룻배");
            Require(Mathf.Approximately(30, harbor.dockSeconds) && harbor.sailingSeconds > 0 && harbor.gapSeconds >= 0, "정박 시간 및 출항 간격");
            var top = harbor.transform.Find("Pier").GetComponents<BoxCollider>();
            Require(top.Any(c => c.size.z >= 22f), "정문부터 이어지는 부두");
            var quay = top.Single(c => c.size.x > 30f);
            Require(Mathf.Abs(quay.center.z - quay.size.z * .5f - harbor.berth.z) < .1f, "부두 끝 정박 위치");
            Require(map.GetComponentsInChildren<ZooHarbor>(true).Length == 1, "항구 중복");
            foreach (var boat in harbor.fleet)
                Require(boat.root && boat.hull && boat.wake && boat.halfWidth > 0 && boat.root.parent == harbor.transform.Find("Ships"), "선박 구성");
            if (!Application.isPlaying)
            {
                var first = harbor.fleet[0];
                Require(first.root.gameObject.activeSelf && !first.wake.gameObject.activeSelf &&
                    harbor.fleet.Skip(1).All(b => !b.root.gameObject.activeSelf), "부두 밖 선박 또는 물살 노출");
                var ramp = harbor.transform.InverseTransformPoint(harbor.Landing);
                var stop = new Vector3(ramp.x, harbor.berth.y, harbor.berth.z - first.halfWidth - .34f);
                Require(ramp.x < 0 && Mathf.Abs(harbor.berth.x - ramp.x) < .01f &&
                    Vector3.Distance(first.root.localPosition, stop) < .01f, "서쪽 여객선 정박 위치");
                Require(harbor.CarrierStop.x > 0 && harbor.CarrierStop.x - ramp.x > 12f, "동쪽 동물 수송선 전용 부두");
            }
            var expansion = layout.expansion;
            Require(expansion && expansion.childCount == 4, "확장 예정 구역 수");
            var reserved = tiles.Where(t => t.kind == MapTileKind.Reserved).ToHashSet();
            var remaining = new HashSet<MapTile>(reserved);
            int plotIndex = 0;
            float lastX = float.NegativeInfinity;
            foreach (Transform plot in expansion)
            {
                var ground = plot.GetComponentsInChildren<MapTile>(true);
                Require(plot.name == "ABCD"[plotIndex++].ToString() && plot.localPosition.x > lastX, "확장 구역 순서");
                lastX = plot.localPosition.x;
                Require(plot.Find("Trees") && ground.Length > 0 && ground.All(t => remaining.Remove(t)),
                    plot.name + " 식재 위치 또는 예약 타일");
                Require(plot.Find("Trees").childCount == ground.Length, plot.name + " 식재 누락");
                Require(HexGrid.IsConnected(ground.Select(t => t.coordinate).ToHashSet()), plot.name + " 구역 단절");
            }
            Require(remaining.Count == 0, "확장 구역에 속하지 않은 타일");
            Require(reserved.Count == 95, "확장 면적");
            // At 45 degrees a raised neighbour can hide the centre of a lower tile.
            // Test terrain only so trees added to the plot can have their own colliders.
            Physics.SyncTransforms();
            foreach (var tile in reserved)
            {
                var origin = tile.transform.position - cameraDirection * 30f;
                var first = Physics.RaycastAll(origin, cameraDirection, 31f)
                    .OrderBy(hit => hit.distance)
                    .Select(hit => hit.collider.GetComponentInParent<MapTile>())
                    .FirstOrDefault(t => t && t.Map == map);
                Require(first == tile, tile.name + " 확장 예정지 중심이 가려졌거나 선택 영역이 없습니다.");
            }
            if (!Application.isPlaying)
            {
                var modules = new[] { layout.harbor, layout.entrance }.Concat(layout.buildings.Cast<Transform>())
                    .Concat(layout.habitats.GetComponentsInChildren<HabitatRegion>().Select(h => h.transform))
                    .Concat(expansion.Cast<Transform>()).Concat(harbor.fleet.Select(b => b.root));
                foreach (var module in modules)
                    Require(PrefabUtility.IsAnyPrefabInstanceRoot(module.gameObject), module.name + " 독립 프리팹 누락");
            }
            var paths = new HashSet<Vector2Int>(tiles.Where(t => t.kind == MapTileKind.Path).Select(t => t.coordinate));
            Require(HexGrid.IsConnected(paths), "관람로 단절");
            var facilities = map.GetFacilities();
            Require(facilities.Length == 4 && !facilities.Any(f => f.kind == MapFacilityKind.Transport) &&
                !map.GetComponentsInChildren<MapFacility>().Any(f => f.kind == MapFacilityKind.Transport),
                "수송소는 이전 지도 복원용으로만 보존");
            foreach (var expected in new[] {
                (MapFacilityKind.Entrance, 0), (MapFacilityKind.StaffOffice, 2), (MapFacilityKind.RestRoom, 2),
                (MapFacilityKind.Shelter, 5) })
            {
                var f = facilities.Single(v => v.kind == expected.Item1);
                Require(f.capacity == expected.Item2 && f.accessPoint, f.facilityId + " 정원 또는 접근점");
                var pos = map.transform.InverseTransformPoint(f.accessPoint.position);
                Require(paths.Contains(HexGrid.Cell(pos, map.hexRadius, map.orientation)), f.facilityId + " 접근점이 길 밖에 있습니다.");
                Require(f.GetComponentInChildren<Collider>(), f.facilityId + " 선택 영역");
            }

            var habitats = map.GetHabitats();
            Require(habitats.Length == 3, "사육장 수");
            var fences = map.GetComponentInChildren<GeneratedMapFences>().transform;
            var edges = new HashSet<Vector3Int>();
            var perimeter = new HashSet<Vector3Int>();
            Vector3Int Key(Vector3 v) => Vector3Int.RoundToInt(v * 1000);
            foreach (Transform f in fences) Require(edges.Add(Key(f.localPosition)), "울타리 중복");
            foreach (var spec in new[] {
                (HabitatEnvironment.Grassland, 4, 5, ""), (HabitatEnvironment.Forest, 7, 6, "land_forest"),
                (HabitatEnvironment.Waterside, 9, 8, "land_water") })
            {
                var region = habitats.Single(h => h.environment == spec.Item1);
                var cells = new HashSet<Vector2Int>(region.GetTiles().Select(t => t.coordinate));
                Require(cells.Count == spec.Item2 && region.capacity == spec.Item3, region.name + " 타일 또는 정원");
                Require(region.initiallyUnlocked == (spec.Item4 == "") && region.expansionId == spec.Item4, region.name + " 해금 기준");
                Require(region.gates.Count == 1, region.name + " 출입문 수");
                if (!region.initiallyUnlocked)
                {
                    var trees = region.transform.Find("Trees");
                    Require(trees && trees.childCount >= cells.Count && trees.gameObject.activeSelf, region.name + " 개간 전 수목");
                }
                foreach (var tile in region.GetTiles())
                for (int edge = 0; edge < 6; edge++)
                {
                    var next = map.NeighbourAcrossEdge(tile.coordinate, edge);
                    if (cells.Contains(next)) continue;
                    if (region.IsGate(tile.coordinate, edge))
                    {
                        Require(paths.Contains(next), region.name + " 출입문 앞 관람로");
                        continue;
                    }
                    // Two neighbouring habitats share a single fence segment.
                    var mid = map.TilePosition(tile) + (map.CellPosition(next) - map.CellPosition(tile.coordinate)) * .5f;
                    perimeter.Add(Key(mid + Vector3.up * map.fenceHeightOffset));
                }
            }
            Require(perimeter.SetEquals(edges), "울타리 누락 또는 출입문과 내부 경계에 잘못 배치된 울타리");
            Debug.Log($"ZOO_MAP PASS: {map.GetTiles().Length} tiles, {tiles.Length} columns, {reserved.Count} reserved, {paths.Count} connected path cells, " +
                $"{fences.childCount} rails, 3 gates, 5 facility access points, {harbor.fleet.Length} passenger vessels, separate west and east berths");
        }
    }
}
