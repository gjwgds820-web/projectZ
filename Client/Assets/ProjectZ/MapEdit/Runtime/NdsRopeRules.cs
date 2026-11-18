using System;

namespace ProjectZ.MapEdit
{
    public enum NdsRopeGrade { DigiAlpha, DigiBeta, DigiGamma, HardAlpha, HardBeta, HardGamma, CloneAlpha, CloneBeta, CloneGamma, UltimaAlpha, UltimaBeta, UltimaGamma }
    public enum NdsCaptureStage { Baby, InTraining, Rookie, Champion, Ultimate, Mega }
    public enum NdsRopePhase { Slack = 3, Taut = 4, Strong = 5, Broken = 6 }

    // Independently translated from YDIK overlay 0: 0x021184C8, 0x02119038,
    // 0x02119454 and 0x021195BC. Arithmetic is Q20.12 and integer, as on ARM9.
    // See Document/HuntingRope_OriginalResearch.md and the native ARM oracle.
    [Serializable]
    public sealed class NdsRopeState
    {
        public int maximum, capacity, remaining, damageRate, damageCarry;
        public NdsRopePhase phase = NdsRopePhase.Slack;
        public float DurabilityFraction => maximum > 0 ? (float)remaining / maximum : 0;
        public bool IsBroken => phase == NdsRopePhase.Broken;

        public NdsRopeState(NdsRopeGrade grade, int damagePerTickQ12)
        {
            maximum = capacity = remaining = NdsRopeRules.Maximum(grade);
            damageRate = damagePerTickQ12;
        }
        public int Step(int dxQ12, int dyQ12, int resistanceType, bool bracing)
            => StepAtDistance(NdsRopeRules.SquaredLength(dxQ12, dyQ12), resistanceType, bracing);

        internal int StepAtDistance(long squared, int resistanceType, bool bracing)
        {
            if (IsBroken) return 0;
            if (remaining > capacity) remaining -= (remaining - capacity) >> 4;
            var next = NdsRopePhase.Slack;
            int damage = 0;
            if (squared < NdsRopeRules.TautDistanceSquaredQ12)
                remaining = Math.Min(remaining + 10, capacity);
            else
            {
                bool strong = squared >= NdsRopeRules.StrongDistanceSquaredQ12;
                next = strong ? NdsRopePhase.Strong : NdsRopePhase.Taut;
                remaining -= 1 + (resistanceType == 2 ? (strong ? 2 : 1) : 0) + (strong && bracing ? 1 : 0);
                damageCarry += damageRate * (strong ? 2 : 1);
                if (damageCarry >= 4096)
                {
                    damage = damageCarry >> 12;
                    // The ROM subtracts ONE Q12 unit, not damage * 4096.
                    damageCarry -= 4096;
                }
            }
            if (squared > NdsRopeRules.BreakDistanceSquaredQ12) remaining = 0;
            if (remaining <= 0) { remaining = 0; next = NdsRopePhase.Broken; }
            if (next != phase)
            {
                if (next == NdsRopePhase.Slack) capacity = maximum;
                else if (next == NdsRopePhase.Taut) capacity = maximum / 10 * 7;
                else if (next == NdsRopePhase.Strong) capacity = maximum / 5 * 2;
                phase = next;
            }
            return damage;
        }
    }

    public static class NdsRopeRules
    {
        public const int TicksPerSecond = 60, TautDistance = 40, StrongDistance = 80, BreakDistance = 160;
        internal const long TautDistanceSquaredQ12 = (long)TautDistance * TautDistance * 4096;
        internal const long StrongDistanceSquaredQ12 = (long)StrongDistance * StrongDistance * 4096;
        internal const long BreakDistanceSquaredQ12 = (long)BreakDistance * BreakDistance * 4096;
        // Overlay 0: 0x02118704 (destination gap), 0x021114BC (movement per update).
        public const int PullDestinationGap = 56, PullPixelsPerTick = 3;
        // Overlay 0: 0x02117ECC, 0x02117F24 and 0x02111AD4.
        internal const int MissAlertDistance = 80, BindAlertDistance = 256, QuietAlertDistance = 40;
        static readonly int[] maximumByGrade = { 360, 720, 1020 };
        static readonly int[,] damageDivisors = {
            {80,130,250, 0,0,0, 0,0,0, 0,0,0},
            {50,100,150, 80,130,250, 0,0,0, 0,0,0},
            {50,50,50, 50,100,150, 80,130,250, 0,0,0},
            {50,50,50, 50,50,50, 50,100,150, 80,130,250}
        };
        public static int Maximum(NdsRopeGrade grade) => maximumByGrade[(int)grade % 3];
        public static long SquaredLength(int dxQ12, int dyQ12)
            => (((long)dxQ12 * dxQ12 + 2048) >> 12) + (((long)dyQ12 * dyQ12 + 2048) >> 12);
        public static int DamageRate(NdsRopeGrade grade, NdsCaptureStage stage, int rank, int maxHp)
        {
            int level = (int)stage;
            if (level < 1 || level > 5 || rank < 1 || rank > 3 || maxHp <= 0) return 0;
            int column = Math.Max(0, level - 2) * 3 + rank - 1;
            int divisor = damageDivisors[(int)grade / 3, column] * (level == 1 ? 3 : 6);
            // Native FX_Div with denominator zero rounds to zero for positive HP.
            if (divisor == 0) return 0;
            return (int)(((long)maxHp * 4096 + divisor / 2) / divisor);
        }
    }
}
