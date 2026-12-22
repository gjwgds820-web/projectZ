using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    // Saved parks and prefab references use these numbers. Transport is replay-only.
    public enum MapFacilityKind { Entrance = 0, RestRoom = 1, Shelter = 2, StaffOffice = 3, Transport = 4, Decoration = 5 }

    [DisallowMultipleComponent]
    [AddComponentMenu("Project Z/Map/Map Facility")]
    public sealed class MapFacility : MonoBehaviour
    {
        public string facilityId = "facility_01";
        public MapFacilityKind kind;
        [Min(0), Tooltip("휴게실 침상 수 / 보호소 개체 수 / 직원 시설 고용 상한 등 초기 설정 값입니다.")]
        public int capacity;
        [Tooltip("직원·방문객이 접근할 위치입니다. 필요하면 자식 빈 오브젝트를 만들어 지정하세요.")]
        public Transform accessPoint;
        [Tooltip("건물 문턱이나 계단 아래에 둡니다. 파란 축이 건물 밖을 향하도록 설정하세요.")]
        public Transform threshold;
    }
}
