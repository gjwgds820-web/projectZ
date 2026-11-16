using UnityEngine;
namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    public sealed class WildlifeRefugeZone : MonoBehaviour
    {
        public HuntingWildlifeArea area;
        public WildlifeRefugeKind kind = WildlifeRefugeKind.Forest;
        public Transform entrance, hidePoint, exitPoint;
        [Min(.5f), Tooltip("Animals already inside can go directly to HidePoint when threatened.")]
        public float interiorRadius = 3;
        public string ValidationMessage { get; private set; }
        public bool TryResolve(out WildlifeRefuge refuge)
        {
            refuge = default; ValidationMessage = "";
            if (area == null || kind == WildlifeRefugeKind.None || entrance == null || hidePoint == null || exitPoint == null)
            { ValidationMessage = "Assign Area, Kind, Entrance, HidePoint and ExitPoint."; return false; }
            var habitat = kind == WildlifeRefugeKind.DeepSea ? WildlifeHabitat.Sea : WildlifeHabitat.Land;
            if (!area.TryResolveRefugePoint(entrance.position, habitat, out var entry)
                || !area.TryResolveRefugePoint(hidePoint.position, habitat, out var hidden)
                || !area.TryResolveRefugePoint(exitPoint.position, habitat, out var exit))
            { ValidationMessage = "A point is blocked, disconnected, or on the wrong habitat. Move it onto a safe surface."; return false; }
            if (kind == WildlifeRefugeKind.DeepSea && !area.IsDeepSeaPoint(hidden))
            { ValidationMessage = "HidePoint must be in deep sea (Deep Sea Distance)."; return false; }
            var route = new System.Collections.Generic.List<Vector3>();
            if (!area.TryCreateRouteTo(entry, hidden, route) || !area.TryCreateRouteTo(hidden, exit, route))
            { ValidationMessage = "Entrance, HidePoint and ExitPoint need connected routes."; return false; }
            if (HuntingWildlifeArea.HorizontalDistanceSquared(entry, hidden) < .64f)
            { ValidationMessage = "Keep Entrance and HidePoint at least 0.8 world units apart."; return false; }
            refuge = new WildlifeRefuge(name, kind, entry, hidden, exit, interiorRadius);
            return true;
        }
        void OnDrawGizmos()
        {
            Gizmos.color = kind == WildlifeRefugeKind.Cave ? Color.yellow : kind == WildlifeRefugeKind.DeepSea ? Color.cyan : Color.green;
            if (entrance != null) Gizmos.DrawWireCube(entrance.position + Vector3.up * .2f, Vector3.one * .4f);
            if (hidePoint != null) Gizmos.DrawWireSphere(hidePoint.position, .35f);
            if (exitPoint != null) Gizmos.DrawWireSphere(exitPoint.position + Vector3.up * .12f, .22f);
            if (entrance != null && hidePoint != null) Gizmos.DrawLine(entrance.position, hidePoint.position);
            if (hidePoint != null && exitPoint != null) Gizmos.DrawLine(hidePoint.position, exitPoint.position);
        }
        void OnDrawGizmosSelected()
        {
            if (hidePoint == null) return;
            Gizmos.color = new Color(1, 1, 1, .35f);
            Gizmos.DrawWireSphere(hidePoint.position, interiorRadius);
        }
    }
}
