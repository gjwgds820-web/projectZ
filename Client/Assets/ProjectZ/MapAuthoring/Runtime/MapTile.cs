using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    public enum MapTileKind { Habitat, Path, Decoration, Reserved }

    [DisallowMultipleComponent]
    [AddComponentMenu("Project Z/Map/Map Tile")]
    public sealed class MapTile : MonoBehaviour
    {
        [Tooltip("육각 격자의 Q, R 좌표입니다. 이동 후 맵 루트에서 좌표에 맞춰 정렬하세요.")]
        public Vector2Int coordinate;
        public MapTileKind kind;
        [Tooltip("Habitat 타일만 지정합니다. 같은 서식지 오브젝트를 지정한 타일들이 한 사육장입니다.")]
        public HabitatRegion habitat;

        public ZooMap Map => GetComponentInParent<ZooMap>();
    }
}
