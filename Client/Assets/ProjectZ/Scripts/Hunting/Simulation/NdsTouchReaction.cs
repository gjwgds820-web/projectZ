using System;

namespace ProjectZ.MapEdit
{
    // Native state6 shake and event16 destination arithmetic. The caller owns
    // actor state/event ordering and the 3D map/obstacle adapter.
    public sealed class NdsTouchReaction
    {
        public int Amplitude { get; private set; }
        public int Counter { get; private set; }
        public int HeightQ12 { get; private set; }
        public int FollowupState { get; private set; } = 8;
        public bool IsActive => Amplitude > 0;
        public void Begin(int followupState = 8)
        { Amplitude = Counter = 4; HeightQ12 = 0; FollowupState = followupState; }
        public void Clear() { Amplitude = Counter = HeightQ12 = 0; }
        // Parent/common runs after the actor FSM, including the entry tick.
        // Zero amplitude is observed by the NEXT state6 transition; the caller
        // retains logical state6 until that expiry-priority transition.
        public bool AdvanceCommonTick()
        {
            if (!IsActive) return false;
            Counter--;
            if (Counter <= 0)
            {
                Amplitude /= 2; Counter = Amplitude;
                if (Amplitude == 0) HeightQ12 = 0;
            }
            HeightQ12 = unchecked(HeightQ12 + (Counter << 12));
            return !IsActive;
        }
        public static bool AcceptsDisturbance(int nativeState) => nativeState >= 1 && nativeState <= 5;
        public static bool AcceptsMark(int nativeState) => nativeState == 1 || nativeState == 2 || nativeState == 3
            || nativeState == 4 || nativeState == 5 || nativeState == 7 || nativeState == 8 || nativeState == 9
            || nativeState == 13 || nativeState == 14 || nativeState == 17 || nativeState == 18 || nativeState == 19;
        public static int DisturbedSleepingFatigue(int fatigue, int maximum) => Math.Min(fatigue, 7 * (maximum / 10));
        public static int DisturbanceRadius(int strength, bool drowsy)
        {
            if (drowsy) strength = Math.Max(0, strength - 1);
            return strength == 0 ? 40 : strength == 1 ? 80 : strength == 2 ? 256 : 0;
        }
        // Pointer is integer native screen/world-plane pixels, as saved by212148C.
        // Return -1 for no transition, otherwise native walk2/fast3/retreat7.
        public static int GetDisturbanceDestinationQ12(int currentX, int currentY, int pointerX,
            int pointerY, int strength, bool drowsy, out int destinationX, out int destinationY)
        {
            unchecked
            {
                destinationX = currentX; destinationY = currentY;
                if (drowsy) strength = Math.Max(0, strength - 1);
                int radius = DisturbanceRadius(strength, false) << 12;
                int dx = currentX - (pointerX << 12), dy = currentY - (pointerY << 12);
                ulong square = (ulong)((long)dx * dx + (long)dy * dy);
                int distance = (int)((IntegerSqrt(square << 2) + 1) >> 1);
                if (distance >= radius) return -1;
                NormalizeDirectionQ12(dx, dy, out int nx, out int ny);
                int remaining = radius - distance;
                destinationX += (int)(((long)nx * remaining + 2048) >> 12);
                destinationY += (int)(((long)ny * remaining + 2048) >> 12);
                return strength == 0 ? 2 : strength == 1 ? 3 : strength == 2 ? 7 : -1;
            }
        }
        public static bool ReachedDestinationQ12(int currentX, int currentY, int destinationX, int destinationY)
        {
            int x = unchecked((destinationX >> 12) - (currentX >> 12));
            int y = unchecked((destinationY >> 12) - (currentY >> 12));
            return unchecked(x * x + y * y) < 25;
        }
        // State7 passes movement MODE1, not a one-pixel speed: species base*2.
        public static void ScaleRetreatStepQ12(int directionX, int directionY, int baseSpeedQ12,
            bool resisting, out int x, out int y)
        {
            unchecked
            {
                x = (int)(((long)directionX * baseSpeedQ12 + 2048) >> 12) << 1;
                y = (int)(((long)directionY * baseSpeedQ12 + 2048) >> 12) << 1;
                if (resisting) { x /= 2; y /= 2; }
            }
        }
        public static void NormalizeDirectionQ12(int x, int y, out int nx, out int ny)
        {
            if (x == 0 && y == 0) { nx = ny = 0; return; }
            unchecked
            {
                ulong square = (ulong)((long)x * x + (long)y * y);
                long quotient = (1L << 56) / (long)square;
                int root = (int)IntegerSqrt(square << 2);
                long factor = quotient * root;
                int highX = (int)((factor * x) >> 32), highY = (int)((factor * y) >> 32);
                nx = (highX + 4096) >> 13; ny = (highY + 4096) >> 13;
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
