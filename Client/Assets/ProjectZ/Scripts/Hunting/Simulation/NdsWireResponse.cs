using System;

namespace ProjectZ.MapEdit
{
    /// <summary>
    /// Native Normal-wire response 0x02126D48: away from the line, not an
    /// incidence-angle reflection. All inputs and outputs are signed Q12.
    /// </summary>
    public static class NdsWireResponse
    {
        public const int RetreatPixels = 32;

        public static void GetRepelDirectionQ12(int startXQ12, int startYQ12,
            int endXQ12, int endYQ12, int pointXQ12, int pointYQ12,
            out int directionXQ12, out int directionYQ12)
        {
            unchecked
            {
                int vx = endXQ12 - startXQ12, vy = endYQ12 - startYQ12;
                int ux = pointXQ12 - startXQ12, uy = pointYQ12 - startYQ12;
                int crossZ = FixedCross(vx, uy, vy, ux);
                int x = FixedCross(vy, crossZ, 0, 0);
                int y = FixedCross(0, 0, vx, crossZ);
                Normalize(x, y, out int nx, out int ny);
                directionXQ12 = -nx; directionYQ12 = -ny;
            }
        }

        public static void GetRetreatDestinationQ12(int currentXQ12, int currentYQ12,
            int directionXQ12, int directionYQ12, out int targetXQ12, out int targetYQ12)
        {
            targetXQ12 = unchecked(currentXQ12 + (directionXQ12 << 5));
            targetYQ12 = unchecked(currentYQ12 + (directionYQ12 << 5));
        }

        public static bool ShouldEnterFastState(int nativeState, int hp) => nativeState != 8 && hp > 0;

        static int FixedCross(int a, int b, int c, int d) =>
            unchecked((int)(((long)a * b - (long)c * d + 2048) >> 12));

        static void Normalize(int x, int y, out int nx, out int ny)
        {
            if (x == 0 && y == 0) { nx = ny = 0; return; }
            unchecked
            {
                // Literal SDK VEC_Normalize hardware divide/sqrt and Q12
                // rounding. Keep signed root/high-word arithmetic and wrapping.
                ulong square = (ulong)((long)x * x + (long)y * y);
                long quotient = (1L << 56) / (long)square;
                int root = (int)IntegerSqrt(square << 2);
                long factor = quotient * root;
                int highX = (int)((factor * x) >> 32);
                int highY = (int)((factor * y) >> 32);
                nx = (highX + 4096) >> 13;
                ny = (highY + 4096) >> 13;
            }
        }

        static ulong IntegerSqrt(ulong value)
        {
            ulong root = (ulong)Math.Sqrt(value);
            while (root > 0 && root > value / root) root--;
            while (root < uint.MaxValue && root + 1 <= value / (root + 1)) root++;
            return root;
        }
    }
}