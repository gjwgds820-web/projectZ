using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    public enum HabitatEnvironment { Grassland, Forest, Waterside, Ocean, Snow, Special }

    [DisallowMultipleComponent]
    [AddComponentMenu("Project Z/Map/Habitat Region")]
    public sealed class HabitatRegion : MonoBehaviour
    {
        [Tooltip("맵 안에서 중복되지 않는 고유 ID입니다. 저장 데이터 연결 후에는 변경하지 마세요.")]
        public string habitatId = "habitat_01";
        public string displayName = "새 서식지";
        public HabitatEnvironment environment;
        [Min(1), Tooltip("최대 동물 수입니다. 타일 수와 별도이며 샘플 숫자는 임시 값입니다.")]
        public int capacity = 5;
        [Tooltip("새 게임의 초기 설정입니다. 실제 해금 상태 저장과 구매 처리는 운영 시스템에서 연결합니다.")]
        public bool initiallyUnlocked = true;
        [Tooltip("부지 확장 시스템에서 사용할 식별자입니다. 비용이나 구매 처리를 실행하지 않습니다.")]
        public string expansionId;
        public Color editorColor = new Color(.45f, .8f, .25f, .6f);
        [Tooltip("자동 울타리에서 비워둘 외곽 변입니다. 출입구 타일 좌표와 Edge 0~5를 지정합니다.")]
        public List<HabitatGate> gates = new List<HabitatGate>();

        public ZooMap Map => GetComponentInParent<ZooMap>();
        public List<MapTile> GetTiles()
        {
            var result = new List<MapTile>();
            if (Map == null) return result;
            // The habitat footprint counts the top surface of each column, not stacked blocks.
            foreach (var tile in Map.GetSurfaceTiles())
                if (tile.kind == MapTileKind.Habitat && tile.habitat == this) result.Add(tile);
            return result;
        }

        public bool IsGate(Vector2Int cell, int edge)
        {
            return gates.Exists(g => g.coordinate == cell && g.edge == edge);
        }
    }

    [System.Serializable]
    public struct HabitatGate
    {
        public Vector2Int coordinate;
        [Range(0, 5)] public int edge;
    }
}
