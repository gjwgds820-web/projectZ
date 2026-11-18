using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum HuntingRopeReleaseReason { None, Manual, Overstretched, Escaped, TargetUnavailable, DurabilityDepleted }

    // Capture HP is independent of locomotion and of the spawn probability table.
    [DisallowMultipleComponent, RequireComponent(typeof(HuntingWildlifeAgent))]
    public sealed class HuntingCaptureTarget : MonoBehaviour
    {
        [Min(1)] public float maxHp = 100;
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
            owner = source; braceTicks = 0; LastReleaseReason = HuntingRopeReleaseReason.None;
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
            EndRopePull(); var previous = owner; owner = null; LastReleaseReason = reason;
            LastSnapLength = snapLength;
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
            // Overlay 0: 0x02114274..0x0211432C; the game's random helper maps
            // a 0..102 sample through floor(sample * (range - 1) / 102).
            // ProjectZ uses its own seeded stream, not the NDS global save-state RNG.
            if (!IsBound || IsExhausted) { braceTicks = 0; return; }
            if (resisting && braceTicks == 0 && ResistanceRoll(80) == 0) braceTicks = 30 + ResistanceRoll(60);
            if (braceTicks > 0) braceTicks--;
        }
        int ResistanceRoll(int range) => resistanceRandom.Next(103) * (range - 1) / 102;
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
