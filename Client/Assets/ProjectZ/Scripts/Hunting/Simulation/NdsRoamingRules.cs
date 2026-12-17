namespace ProjectZ.MapEdit
{
    public enum NdsRoamingMode { Walk = 0, FastWalk = 1 }
    // Decisions, independent of the 3D navigation destination adapter.
    public static class NdsRoamingRules
    {
        public static int DestinationKind(int scaledRoll) => scaledRoll % 3;
        public static bool FollowCompanion(int scaledRoll) => scaledRoll % 3 == 0;
        public static int SignedJitter(int rawMagnitude, int rawSign)
            => (rawMagnitude % 32) * (rawSign % 2 == 0 ? 1 : -1);
        // 0x02112E3C / 0x0211303C quantise degrees to the Nitro 4096-entry trig table.
        // Reconstructed mathematically; all 360 used entries match the supplied ROM table.
        public static void DestinationOffset(int degrees, int radius, out float x, out float y)
        {
            int index = (degrees * 65535 / 360) >> 4;
            double angle = index * (2 * System.Math.PI / 4096);
            x = (float)(System.Math.Round(System.Math.Cos(angle) * 4096) * radius / 4096);
            y = (float)(System.Math.Round(System.Math.Sin(angle) * 4096) * radius / 4096);
        }
        public static bool SelectDestination(int scaledRoll) => scaledRoll % 50 == 0;
        public static NdsRoamingMode SelectMode(int scaledRoll, bool drowsy, bool followCompanion = false)
            => !drowsy && (followCompanion || scaledRoll % 5 == 0) ? NdsRoamingMode.FastWalk : NdsRoamingMode.Walk;
        public static NdsRoamingMode FoodMode(int fullness, int maximumFullness)
            => fullness <= maximumFullness / 4 ? NdsRoamingMode.FastWalk : NdsRoamingMode.Walk;
        public static float SpeedMultiplier(NdsRoamingMode mode, bool drowsy, bool poisoned)
            => mode == NdsRoamingMode.FastWalk ? 2f : drowsy || poisoned ? 1f / 3f : 1f;
    }
}
