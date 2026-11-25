using System;

namespace ProjectZ.MapEdit
{
    // Compatibility adapter for the first prototype. Production capture uses
    // NdsRopeState directly. The retired 18 HP/sec and slow-refill rules no longer apply.
    [Obsolete("Use NdsRopeState with the animal's native stage, rank and HP damage rate.")]
    public sealed class HuntingRopeState
    {
        readonly NdsRopeState state;
        public float maximum => state.maximum;
        public float capacity => state.capacity;
        public float remaining => state.remaining;
        public NdsRopePhase phase => state.phase;
        public bool IsBroken => state.IsBroken;
        public float DurabilityFraction => state.DurabilityFraction;
        public readonly float damageRate;

        // The legacy signature lacks species data: its fallback is a documented
        // 100 HP, rank-1 In-Training fixture. Actual animals must supply their profile.
        public HuntingRopeState(NdsRopeGrade grade, float captureResistance)
            : this(grade, NdsCaptureStage.InTraining, 1, 100, captureResistance) { }

        public HuntingRopeState(NdsRopeGrade grade, NdsCaptureStage stage, int rank,
            int maximumHp, float captureResistance = 1)
        {
            if (float.IsNaN(captureResistance) || float.IsInfinity(captureResistance) || captureResistance <= 0)
                throw new ArgumentOutOfRangeException(nameof(captureResistance));
            // captureResistance remains in the old API, but is not a native rope input.
            int rate = NdsRopeRules.DamageRate(grade, stage, rank, maximumHp);
            state = new NdsRopeState(grade, rate);
            damageRate = rate * (NdsRopeRules.TicksPerSecond / 4096f);
        }

        // Kept for source compatibility only. Native damage depends on tension,
        // including a held stylus that does not move.
        public float Step(int dxQ12, int dyQ12, int resistanceType, bool bracing,
            bool playerPulling = true)
            => state.Step(dxQ12, dyQ12, resistanceType, bracing);
    }
}
