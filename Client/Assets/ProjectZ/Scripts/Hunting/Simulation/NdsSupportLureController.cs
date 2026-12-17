using System;

namespace ProjectZ.MapEdit
{
    // Native light 0x021276AC..27964; decoy 0x0212B114..B790.
    // Coordinates are signed Q12 native pixels. Caller owns stock/map and event dispatch.
    public sealed class NdsSupportLureController
    {
        public const int LightLifetime = 4860, LightEvent = 56, DecoyEvent = 54;
        public int LightState { get; private set; }
        public int LightSubtype { get; private set; }
        public int LightLifetimeTicks { get; private set; }
        public int LightXQ12 { get; private set; }
        public int LightYQ12 { get; private set; }
        public int LightCounter { get; private set; }
        public int LightThreshold { get; private set; }
        public int DecoyState { get; private set; }
        public int DecoySubtype { get; private set; }
        public int DecoyXQ12 { get; private set; }
        public int DecoyYQ12 { get; private set; }
        public int DecoyStepXQ12 { get; private set; }
        public int DecoyStepYQ12 { get; private set; }
        public int DecoyCounter { get; private set; }
        public int DecoyThreshold { get; private set; }
        public bool DecoyVisible { get; private set; }
        public int DecoyCleanupPhase { get; private set; }
        public int DecoyBlinkPeriod { get; private set; }
        public int DecoyAnimationAge { get; private set; }
        bool hasDirectionInput;
        int aimX, aimY;

        // Completes the original placement transition. Next Tick is the following update.
        // Caller must validate inventory/map first; successful light placement consumes stock now.
        public bool TryPlaceLight(int subtype, int xQ12, int yQ12, Func<int> nextRaw178)
        {
            if (LightState != 0) return false;
            LightSubtype = subtype; LightXQ12 = xQ12; LightYQ12 = yQ12;
            LightState = 1; LightLifetimeTicks = LightLifetime; LightCounter = 0;
            LightThreshold = nextRaw178() % 10 + 25; return true;
        }
        public void TickLight(bool nativeLightEnabled, Func<int> nextRaw178, Action<int> emit = null)
        {
            if (LightState == 0) return;
            if (nativeLightEnabled)
            {
                LightCounter = (ushort)(LightCounter + 1);
                if (LightCounter > LightThreshold)
                {
                    LightCounter = 0; LightThreshold = nextRaw178() % 10 + 25;
                    emit?.Invoke(LightEvent);
                }
            }
            if (--LightLifetimeTicks <= 0) { LightLifetimeTicks = 0; LightState = 0; }
        }
        // Preview reserves the sole controller but does not consume stock.
        public bool TryPlaceDecoy(int subtype, int xQ12, int yQ12)
        {
            if (DecoyState != 0) return false;
            DecoySubtype = subtype; DecoyXQ12 = xQ12; DecoyYQ12 = yQ12;
            DecoyState = 1; DecoyVisible = true; DecoyCounter = 0;
            DecoyStepXQ12 = DecoyStepYQ12 = 0; hasDirectionInput = false;
            DecoyCleanupPhase = DecoyBlinkPeriod = DecoyAnimationAge = 0;
            return true;
        }
        // Input comes from a new touch-down, not held/released touch. The Tick commits it.
        public bool TryCommitDecoyDirection(int aimXQ12, int aimYQ12)
        {
            if (DecoyState != 1 || hasDirectionInput) return false;
            aimX = aimXQ12; aimY = aimYQ12; hasDirectionInput = true; return true;
        }
        public static void DirectionHalfStep(int fromXQ12, int fromYQ12, int toXQ12, int toYQ12,
            out int stepXQ12, out int stepYQ12)
        {
            long x = unchecked(toXQ12 - fromXQ12), y = unchecked(toYQ12 - fromYQ12);
            ulong square = (ulong)(x * x + y * y);
            if (square == 0) { stepXQ12 = stepYQ12 = 0; return; }
            // Original VEC_Normalize 0x02002A74, then fixed multiply by2048 at0x0212B3C8.
            long factor = unchecked((long)(((1UL << 56) / square) * IntegerSqrt(square * 4)));
            int nx = (int)(((unchecked(factor * x) >> 32) + 4096) >> 13);
            int ny = (int)(((unchecked(factor * y) >> 32) + 4096) >> 13);
            stepXQ12 = (int)(((long)nx * 2048 + 2048) >> 12);
            stepYQ12 = (int)(((long)ny * 2048 + 2048) >> 12);
        }
        static ulong IntegerSqrt(ulong value)
        {
            ulong root = (ulong)Math.Sqrt(value);
            while (root > 0 && root > value / root) root--;
            while (root < uint.MaxValue && root + 1 <= value / (root + 1)) root++;
            return root;
        }
        void Commit(int x, int y, Func<int> random, Action onCommitted)
        {
            DirectionHalfStep(DecoyXQ12, DecoyYQ12, x, y, out int dx, out int dy);
            DecoyStepXQ12 = dx; DecoyStepYQ12 = dy;
            DecoyState = 2; DecoyCounter = 0; DecoyThreshold = random() % 10 + 55;
            hasDirectionInput = false; onCommitted?.Invoke();
        }
        // mineOrBlocked receives the proposed next Q12 coordinates; mine must be checked first.
        // Returning true enters cleanup without advancing into the blocked point.
        public void TickDecoy(int viewportX, int viewportY, Func<int> nextRaw178,
            Func<int, int, bool> mineOrBlocked, Action<int> emit = null,
            Action onCommitted = null, Action onReleased = null)
        {
            if (DecoyState == 1)
            {
                DecoyCounter = (ushort)(DecoyCounter + 1);
                if (DecoyCounter > 180)
                {
                    int x = unchecked((viewportX + nextRaw178() * 255 / 102) << 12);
                    int y = unchecked((viewportY + nextRaw178() * 191 / 102) << 12);
                    Commit(x, y, nextRaw178, onCommitted);
                }
                else if (hasDirectionInput) Commit(aimX, aimY, nextRaw178, onCommitted);
            }
            else if (DecoyState == 2)
            {
                DecoyCounter = (ushort)(DecoyCounter + 1);
                if (DecoyCounter > DecoyThreshold)
                {
                    DecoyCounter = 0; DecoyThreshold = nextRaw178() % 10 + 55;
                    emit?.Invoke(DecoyEvent); // source position before this update's movement
                }
                int x = unchecked(DecoyXQ12 + DecoyStepXQ12), y = unchecked(DecoyYQ12 + DecoyStepYQ12);
                if (mineOrBlocked != null && mineOrBlocked(x, y))
                {
                    DecoyState = 3; DecoyCleanupPhase = 0; DecoyBlinkPeriod = 20;
                    DecoyAnimationAge = 0;
                }
                else { DecoyXQ12 = x; DecoyYQ12 = y; }
            }
            else if (DecoyState == 3)
            {
                if (DecoyCleanupPhase == 0)
                {
                    if (DecoyAnimationAge >= 30) { DecoyCleanupPhase = 1; DecoyCounter = 0; }
                }
                else
                {
                    DecoyCounter = (ushort)(DecoyCounter + 1);
                    if (DecoyCounter % DecoyBlinkPeriod == 0)
                    {
                        DecoyBlinkPeriod -= 2; DecoyCounter = 0;
                        if (DecoyBlinkPeriod == 0)
                        {
                            DecoyState = 0; DecoyVisible = false; onReleased?.Invoke(); return;
                        }
                    }
                    int phase = DecoyCounter % DecoyBlinkPeriod;
                    if (phase == 0) DecoyVisible = true;
                    else if (phase == DecoyBlinkPeriod / 2) DecoyVisible = false;
                }
            }
            // Original controller updates the main NANR only after its FSM, while visible.
            if (DecoyState == 3 && DecoyCleanupPhase == 0 && DecoyVisible && DecoyAnimationAge < 30)
                DecoyAnimationAge++;
        }
        public void Clear()
        {
            LightState = LightLifetimeTicks = LightCounter = 0;
            DecoyState = DecoyCounter = 0; DecoyVisible = false; hasDirectionInput = false;
            DecoyCleanupPhase = DecoyBlinkPeriod = DecoyAnimationAge = 0;
        }
    }
}
