using UnityEngine;
namespace ProjectZ.MapEdit
{
    public enum WildlifeRefugeKind { None, Cave, Forest, DeepSea }
    public struct WildlifeRefuge
    {
        public string id;
        public WildlifeRefugeKind kind;
        public Vector3 entrance, point, exit;
        public float radius;
        internal static double ReturnDelaySeconds(NdsCaptureStage stage)
        {
            // YDIK reads the species stage and resumes on the first tick above its threshold.
            int threshold = ((int)stage) switch
            {
                1 => 200,
                2 => 400,
                3 => 800,
                4 => 1600,
                5 => 2400,
                6 => 3200,
                _ => 0
            };
            return (threshold + 1d) / NdsRopeRules.TicksPerSecond;
        }

        public WildlifeRefuge(string id, WildlifeRefugeKind kind, Vector3 point, float radius)
            : this(id, kind, point, point, point, radius) { }
        public WildlifeRefuge(string id, WildlifeRefugeKind kind, Vector3 entrance, Vector3 point, Vector3 exit, float radius)
        { this.id = id; this.kind = kind; this.entrance = entrance; this.point = point; this.exit = exit; this.radius = radius; }
    }
}
