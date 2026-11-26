using System;

namespace ProjectZ.MapEdit
{
    /// <summary>
    /// Original wire contact math (0x02126C4C / 0x02065F50), independent of Unity.
    /// Coordinates/dimensions are signed Q12 native pixels. Mapping a 3D model's
    /// footprint into those dimensions is an explicit presentation adapter.
    /// </summary>
    public static class NdsWireContact
    {
        public const int FixedOne = 4096;

        public readonly struct Slot
        {
            public readonly int StartXQ12, StartYQ12, EndXQ12, EndYQ12;
            public readonly bool Active, Magnet;

            public Slot(int startXQ12, int startYQ12, int endXQ12, int endYQ12,
                bool active = true, bool magnet = false)
            {
                StartXQ12 = startXQ12; StartYQ12 = startYQ12;
                EndXQ12 = endXQ12; EndYQ12 = endYQ12;
                Active = active; Magnet = magnet;
            }
        }

        /// <summary>
        /// Returns native slot index 0/1, or -1. The original selected subtype is
        /// common to both slots. Per-slot Magnet permits ProjectZ's mixed loadout
        /// adapter; identical types reproduce the original two-slot behavior.
        /// </summary>
        public static int FindFirstContact(int actorXQ12, int actorYQ12,
            int widthQ12, int heightQ12, Slot slot0, Slot slot1)
        {
            if (Contact(actorXQ12, actorYQ12, ref widthQ12, ref heightQ12, slot0)) return 0;
            if (Contact(actorXQ12, actorYQ12, ref widthQ12, ref heightQ12, slot1)) return 1;
            return -1;
        }

        static bool Contact(int x, int y, ref int width, ref int height, Slot slot)
        {
            if (!slot.Active) return false;
            // Native r7/r6 are halved inside the active-slot loop. If the first
            // magnet misses, a second active magnet halves them again.
            if (slot.Magnet) { width >>= 1; height >>= 1; }
            unchecked
            {
                int right = x + (width >> 1), left = x - (width >> 1);
                if (right <= Math.Min(slot.StartXQ12, slot.EndXQ12)
                    || left >= Math.Max(slot.StartXQ12, slot.EndXQ12)
                    || y <= Math.Min(slot.StartYQ12, slot.EndYQ12)
                    || y - height >= Math.Max(slot.StartYQ12, slot.EndYQ12)) return false;
                return IntersectsNativeSegments(slot.StartXQ12 >> 12, slot.StartYQ12 >> 12,
                    slot.EndXQ12 >> 12, slot.EndYQ12 >> 12,
                    left >> 12, y >> 12, right >> 12, y >> 12);
            }
        }

        /// <summary>
        /// Literal signed 32-bit segment predicate. Retains the original integer
        /// division, collinear/degenerate branches and overflow behavior, rather
        /// than substituting an epsilon/capsule or general geometry library.
        /// </summary>
        public static bool IntersectsNativeSegments(int ax, int ay, int bx, int by,
            int cx, int cy, int dx, int dy)
        {
            unchecked
            {
                int dxA = dx - ax, cyA = cy - ay, dyA = dy - ay, cxA = cx - ax;
                int determinant = cxA * dyA - cyA * dxA;
                if (determinant != 0)
                {
                    int byA = by - ay, bxA = bx - ax;
                    int first = dyA * bxA - dxA * byA;
                    int second = cxA * byA - cyA * bxA;
                    if (determinant < 0 ? first > 0 || second > 0 : first < 0 || second < 0)
                        return false;
                    // Cast through long avoids the CLR's Int32.MinValue/-1 trap
                    // while preserving the original wrapped 32-bit quotient.
                    int quotient = (int)((long)(first + second) / determinant);
                    return quotient >= 1;
                }
                if (cyA * dyA + cxA * dxA <= 0) return true;
                if ((cy - by) * (dy - by) + (cx - bx) * (dx - bx) <= 0) return true;
                return (ay - cy) * (by - cy) + (ax - cx) * (bx - cx) <= 0;
            }
        }
    }
}