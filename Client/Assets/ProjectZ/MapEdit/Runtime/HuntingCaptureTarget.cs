using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum HuntingRopeReleaseReason { None, Manual, Overstretched, Escaped, TargetUnavailable, DurabilityDepleted }

    // Capture HP is independent of locomotion and of the spawn probability table.
    [DisallowMultipleComponent, RequireComponent(typeof(HuntingWildlifeAgent))]
    public sealed class HuntingCaptureTarget : MonoBehaviour
    {
        [Min(1)] public float maxHp = 100;
        [Min(.1f)] public float strength = 1;
        [Min(.25f)] public float captureResistance = 1;
        [Range(1, 5)] public float fleeMultiplier = 2;
        public HuntingRopeState AttachedRope { get; private set; }
        public float PullSpeedMultiplier => IsExhausted ? 1 : Mathf.Clamp(1 / Mathf.Sqrt(Mathf.Max(.1f, strength)), .5f, 1.25f);
        // Stage/rank remain for ROM damage-reference tooling; runtime HP uses the table stats.
        public NdsCaptureStage captureStage = NdsCaptureStage.InTraining;
        [Range(1, 3)] public int captureRank = 1;
        [Range(0, 2), Tooltip("Native species byte +0x71. Value 2 increases durability loss; other values use the base rate.")]
        public int ropeResistanceType = 1;
        public bool IsBracingAgainstRope => braceTicks > 0;
        public bool IsBeingDragged { get; private set; }
        public float RopeFleeSpeedMultiplier { get; private set; } = 1;
        public float Hp { get; private set; }
        public bool IsExhausted => Hp <= 0;
        public bool IsCollected { get; private set; }
        public bool IsBound => owner != null;
        public HuntingRopeReleaseReason LastReleaseReason { get; private set; }
        public bool RopeSnapped => LastReleaseReason == HuntingRopeReleaseReason.Overstretched
            || LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted;
        public float LastSnapLength { get; private set; }
        public HuntingWildlifeAgent Agent { get; private set; }
        HuntingRopeCapture owner;
        int braceTicks;
        System.Random resistanceRandom;

        void Awake() { Agent = GetComponent<HuntingWildlifeAgent>(); Hp = maxHp; }
        public void Configure(WildlifeTable.Animal data)
        {
            maxHp = data.MaxHp; strength = data.Strength;
            captureResistance = data.CaptureResistance; fleeMultiplier = data.FleeMultiplier;
            ropeResistanceType = data.RopeResistanceType;
            Hp = maxHp;
        }
        public HuntingRopeState GetOrCreateRope(NdsRopeGrade grade)
        {
            if (!IsBound) return null;
            if (AttachedRope == null) AttachedRope = new HuntingRopeState(grade, captureResistance);
            return AttachedRope;
        }
        void Update()
        {
            if (!IsBound) return;
            if (Agent.IsHidden) Release(HuntingRopeReleaseReason.Escaped);
            else if (!Agent.isActiveAndEnabled) Release(HuntingRopeReleaseReason.TargetUnavailable);
        }
        void OnDisable() { if (IsBound) Release(HuntingRopeReleaseReason.TargetUnavailable); }
        public bool Bind(HuntingRopeCapture source)
        {
            if (source == null || !Application.isPlaying || Time.timeScale <= 0 || IsCollected || IsExhausted
                || Agent.IsHidden || !Agent.isActiveAndEnabled || (owner != null && owner != source)) return false;
            if (!Agent.IsCaptureAttemptActive && !Agent.BeginCaptureAttempt()) return false;
            Agent.ClearShotStop();
            if (owner == source) return true;
            owner = source; braceTicks = 0; AttachedRope = null; LastReleaseReason = HuntingRopeReleaseReason.None;
            LastSnapLength = 0;
            source.RegisterMark(this);
            if (resistanceRandom == null) resistanceRandom = new System.Random(Agent.randomSeed ^ 0x52A9);
            return true;
        }
        public float Pull(HuntingRopeCapture source, float damage)
        {
            if (owner != source || source == null || Time.timeScale <= 0 || Agent.IsHidden || IsCollected
                || !isActiveAndEnabled || float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0) return 0;
            float before = Hp;
            Hp = Mathf.Max(0, Hp - damage);
            return before - Hp;
        }
        public void Release(HuntingRopeReleaseReason reason = HuntingRopeReleaseReason.Manual, float snapLength = 0)
        {
            EndRopePull(); var previous = owner; owner = null; AttachedRope = null; LastReleaseReason = reason;
            LastSnapLength = snapLength;
            if (RopeSnapped)
                Debug.Log($"[Wildlife][RopeBreak] {Agent.animalId} | Reason={reason} | HP={Hp:F1}/{maxHp}", this);
            if (previous != null) previous.UnregisterMark(this);
        }
        public void EndRopePull() { SetRopeDragging(false); braceTicks = 0; RopeFleeSpeedMultiplier = 1; }
        public void SetRopeDragging(bool value)
        {
            if (value == IsBeingDragged) return;
            IsBeingDragged = value;
            if (!value && Agent != null) Agent.ResumeAfterRopePull();
        }
        public void TickRopeResistance(bool resisting)
        {
            RopeFleeSpeedMultiplier = resisting ? .5f : 1;
            // Strength controls brace frequency and duration, using the animal's seeded stream.
            if (!IsBound || IsExhausted) { braceTicks = 0; return; }
            double chance = 1 - System.Math.Exp(-(.2 + .35 * strength) / NdsRopeRules.TicksPerSecond);
            if (resisting && braceTicks == 0 && resistanceRandom.NextDouble() < chance)
                braceTicks = Mathf.RoundToInt((.35f + .25f * strength + (float)resistanceRandom.NextDouble() * .45f) * NdsRopeRules.TicksPerSecond);
            if (braceTicks > 0) braceTicks--;
        }
        public bool Collect()
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !isActiveAndEnabled || !IsExhausted
                || IsCollected || Agent.IsHidden) return false;
            IsCollected = true; Release();
            gameObject.SetActive(false);
            return true;
        }
    }
}
