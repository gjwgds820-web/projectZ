using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Project Z/Map/Zoo Map")]
    public sealed class ZooMap : MonoBehaviour
    {
        public string mapId = "zoo_01";
        [Min(.01f), Tooltip("중심에서 꼭짓점까지의 거리입니다. 타일 모델 크기에 맞추세요.")]
        public float hexRadius = 1;
        public HexOrientation orientation;
        [Header("타일 브러시")]
        public HexTilePalette tilePalette;
        [Min(.01f), Tooltip("한 층의 높이입니다. KayKit 팔레트 적용 시 모델 두께로 자동 설정됩니다.")]
        public float layerHeight = .2f;
        [Tooltip("씬 오브젝트가 아닌 Project 창의 프리팹을 지정하세요.")]
        public GameObject tilePrefab;
        public Vector3 tileVisualOffset;
        public Vector3 tileVisualEuler;
        public Vector3 tileVisualScale = Vector3.one;
        [Header("외곽 울타리")]
        [Tooltip("선택 사항입니다. 로컬 X축 방향으로 뻗은 울타리 프리팹을 사용하세요.")]
        public GameObject fencePrefab;
        [Min(.01f), Tooltip("울타리 프리팹의 원래 길이입니다. 각 육각 변의 길이에 맞춰 X축 배율을 조정합니다.")]
        public float fenceNativeLength = 1;
        public float fenceHeightOffset;
        [Header("편집 표시")]
        public bool showCoordinates = true;
        [Tooltip("배치된 육각 타일의 편집용 윤곽선만 표시합니다. 타일 외형과 글자에는 영향을 주지 않습니다.")]
        public bool showTileOutlines = true;
        [Tooltip("브러시 사용 중 마우스를 따라다니는 배치/삭제 윤곽선을 표시합니다.")]
        public bool showBrushOutline = true;
        public bool showGateEdges;

        // Runtime earthworks can lower a column that has several authored layers.
        // Keep its top collider and identity. Hidden support layers must never
        // become the new surface when GetTiles also includes inactive habitats.
        HashSet<MapTile> removedLayers;
        public void LowerToGround(IReadOnlyDictionary<Vector2Int,MapTile> columns)
        {
            if (columns.Count == 0) return;
            removedLayers ??= new HashSet<MapTile>();
            foreach (var tile in GetTiles())
            {
                if (!columns.TryGetValue(tile.coordinate, out var surface)) continue;
                if (tile == surface)
                {
                    tile.level = 0;
                    tile.transform.position = transform.TransformPoint(CellPosition(tile.coordinate));
                }
                else
                {
                    removedLayers.Add(tile);
                    tile.gameObject.SetActive(false);
                }
            }
        }

        public MapTile[] GetTiles()
        {
            var tiles = GetComponentsInChildren<MapTile>(true);
            return removedLayers == null ? tiles : System.Array.FindAll(tiles,t => !removedLayers.Contains(t));
        }
        public HabitatRegion[] GetHabitats() => GetComponentsInChildren<HabitatRegion>(true);
        public MapFacility[] GetFacilities() => System.Array.FindAll(GetComponentsInChildren<MapFacility>(true),
            facility => facility.kind != MapFacilityKind.Transport);

        public MapTile FindTile(Vector2Int coordinate)
        {
            MapTile top = null;
            foreach (var tile in GetTiles())
                if (tile.coordinate == coordinate && (top == null || tile.level > top.level)) top = tile;
            return top;
        }

        public MapTile[] GetSurfaceTiles()
        {
            var columns = new Dictionary<Vector2Int, MapTile>();
            foreach (var tile in GetTiles())
                if (!columns.TryGetValue(tile.coordinate, out var top) || tile.level > top.level)
                    columns[tile.coordinate] = tile;
            var result = new MapTile[columns.Count];
            columns.Values.CopyTo(result, 0);
            return result;
        }

        public HabitatRegion ResolveHabitat(Component hit)
        {
            if (hit == null) return null;
            var tile = hit.GetComponentInParent<MapTile>();
            if (tile != null && tile.Map == this) tile = FindTile(tile.coordinate);
            return tile != null && tile.Map == this && tile.kind == MapTileKind.Habitat ? tile.habitat : null;
        }

        public Vector3 CellPosition(Vector2Int coordinate) => HexGrid.Position(coordinate, hexRadius, orientation);

        public Vector3 TilePosition(MapTile tile) => CellPosition(tile.coordinate) + Vector3.up * (tile.level * layerHeight);

        public List<MapIssue> ValidateMap()
        {
            var issues = new List<MapIssue>();
            if (string.IsNullOrWhiteSpace(mapId)) issues.Add(new MapIssue(this, "Map Id가 비어 있습니다."));
            if (float.IsNaN(hexRadius) || float.IsInfinity(hexRadius) || hexRadius < .01f)
                issues.Add(new MapIssue(this, "Hex Radius는 0.01 이상이어야 합니다."));
            if (transform.lossyScale.x <= 0 || transform.lossyScale.y <= 0 || transform.lossyScale.z <= 0)
                issues.Add(new MapIssue(this, "맵 루트에는 양수 Scale을 사용하세요."));
            if (GetComponentsInChildren<ZooMap>(true).Length > 1)
                issues.Add(new MapIssue(this, "맵 루트 아래에 다른 Zoo Map을 중첩할 수 없습니다."));
            if (float.IsNaN(layerHeight) || float.IsInfinity(layerHeight) || layerHeight < .01f)
                issues.Add(new MapIssue(this, "Layer Height는 0.01 이상이어야 합니다."));
            var coordinates = new HashSet<Vector3Int>();
            var tiles = GetTiles();
            if (tiles.Length == 0) issues.Add(new MapIssue(this, "맵에 타일이 없습니다."));
            foreach (var tile in tiles)
            {
                if (!coordinates.Add(new Vector3Int(tile.coordinate.x, tile.coordinate.y, tile.level)))
                    issues.Add(new MapIssue(tile, "중복 타일 좌표/층: " + tile.coordinate + " / " + tile.level));
                if (tile.level < 0) issues.Add(new MapIssue(tile, "타일 층은 0 이상이어야 합니다."));
                if (!tile.gameObject.activeSelf) issues.Add(new MapIssue(tile, "타일이 비활성화되어 있습니다."));
                if ((transform.InverseTransformPoint(tile.transform.position) - TilePosition(tile)).sqrMagnitude > .0001f)
                    issues.Add(new MapIssue(tile, "좌표와 위치가 다릅니다. 맵 루트의 좌표에 맞춰 정렬을 실행하세요."));
                if (tile.kind == MapTileKind.Habitat && (tile.habitat == null || tile.habitat.Map != this))
                    issues.Add(new MapIssue(tile, "같은 맵의 서식지를 지정하세요."));
                if (tile.kind != MapTileKind.Habitat && tile.habitat != null)
                    issues.Add(new MapIssue(tile, "길/장식/예약 타일의 Habitat는 None이어야 합니다."));
            }
            var ids = new HashSet<string>();
            foreach (var habitat in GetHabitats())
            {
                if (string.IsNullOrWhiteSpace(habitat.habitatId) || !ids.Add(habitat.habitatId))
                    issues.Add(new MapIssue(habitat, "서식지 ID가 비어 있거나 중복되었습니다."));
                if (habitat.capacity < 1) issues.Add(new MapIssue(habitat, "수용량은 1 이상이어야 합니다."));
                var regionTiles = habitat.GetTiles();
                var cells = new HashSet<Vector2Int>();
                foreach (var tile in regionTiles) cells.Add(tile.coordinate);
                if (regionTiles.Count < 4 || regionTiles.Count > 9)
                    issues.Add(new MapIssue(habitat, "서식지는 4~9타일이어야 합니다. 현재: " + regionTiles.Count));
                if (cells.Count > 0 && !HexGrid.IsConnected(cells))
                    issues.Add(new MapIssue(habitat, "서식지 타일은 변끼리 연결되어야 합니다."));
                var gateKeys = new HashSet<string>();
                foreach (var gate in habitat.gates)
                {
                    if (gate.edge < 0 || gate.edge > 5 || !cells.Contains(gate.coordinate))
                        issues.Add(new MapIssue(habitat, "출입구 좌표/Edge가 서식지에 속하지 않습니다."));
                    else if (cells.Contains(NeighbourAcrossEdge(gate.coordinate, gate.edge)))
                        issues.Add(new MapIssue(habitat, "출입구는 내부 경계가 아닌 외곽 변에 지정하세요."));
                    if (!gateKeys.Add(gate.coordinate + ":" + gate.edge)) issues.Add(new MapIssue(habitat, "중복된 출입구입니다."));
                }
            }
            ids.Clear();
            foreach (var facility in GetFacilities())
            {
                if (string.IsNullOrWhiteSpace(facility.facilityId) || !ids.Add(facility.facilityId))
                    issues.Add(new MapIssue(facility, "시설 ID가 비어 있거나 중복되었습니다."));
                if (facility.capacity < 0) issues.Add(new MapIssue(facility, "시설 수용량은 음수일 수 없습니다."));
                if (facility.accessPoint != null && !facility.accessPoint.IsChildOf(transform))
                    issues.Add(new MapIssue(facility, "Access Point는 같은 맵 안에 있어야 합니다."));
            }
            return issues;
        }

        public Vector2Int NeighbourAcrossEdge(Vector2Int coordinate, int edge)
        {
            return HexGrid.NeighbourAcrossEdge(coordinate, edge, orientation);
        }
    }

    public sealed class MapIssue
    {
        public readonly Object context;
        public readonly string message;
        public MapIssue(Object context, string message) { this.context = context; this.message = message; }
    }
}
