using System;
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
        public NdsRopeState AttachedRope { get; private set; }
        // Native forced movement is 3 pixels per tick, independent of authored strength.
        public float PullSpeedMultiplier => 1;
        public NdsCaptureStage captureStage = NdsCaptureStage.InTraining;
        [Range(1, 3)] public int captureRank = 1;
        [SerializeField, Min(0), Tooltip("0 uses the most common NDS capacity cost for this capture stage.")]
        int captureCapacityCostOverride;
        public int CaptureCapacityCost => captureCapacityCostOverride > 0 ? captureCapacityCostOverride : captureStage switch
        {
            NdsCaptureStage.Champion => 14,
            NdsCaptureStage.Ultimate => 16,
            NdsCaptureStage.Mega => 18,
            _ => 12
        };
        public string CaptureDisplayName { get; private set; }
        // YDIK species record +0x72..+0x7D; explicit authored classes, independent of Strength.
        [Range(0, 3)] public int gunResistanceClass = 1;
        [Range(0, 3)] public int bombResistanceClass = 1;
        [Range(0, 3)] public int nativeResistance74 = 1;
        [Range(0, 3)] public int foodResistanceClass = 1;
        [Range(0, 3)] public int lightResistanceClass = 1;
        [Range(0, 3)] public int decoyResistanceClass = 1;
        [Range(0, 3)] public int mineResistanceClass = 1;
        [Range(0, 3)] public int sleepResistanceClass = 1;
        [Range(0, 3)] public int poisonResistanceClass = 1;
        [Range(0, 3)] public int stunResistanceClass = 1;
        [Range(0, 3)] public int blindResistanceClass = 1;
        [Range(0, 3)] public int magnetResistanceClass = 1;
        // Ordinary gun fire reads +0x72 directly, bypassing the vulnerability override.
        internal int GunResistanceClass => Mathf.Clamp(gunResistanceClass, 0, 3);
        // Compatibility for older callers; use a native family explicitly for field gear.
        internal int GearResistanceClass => GetGearResistanceClass(1);
        internal int GetGearResistanceClass(int nativeFamily)
        {
            if (nativeFamily < 0 || nativeFamily > 12) throw new ArgumentOutOfRangeException(nameof(nativeFamily));
            // Native getter0x02112618 returns1 for lure/blind vulnerability, not0.
            if (Agent != null && (Agent.IsFieldBlinded || Agent.IsLightLured)) return 1;
            int value = nativeFamily switch
            {
                0 => captureRank,
                1 => gunResistanceClass,
                2 => bombResistanceClass,
                3 => nativeResistance74,
                4 => foodResistanceClass,
                5 => lightResistanceClass,
                6 => decoyResistanceClass,
                7 => mineResistanceClass,
                8 => sleepResistanceClass,
                9 => poisonResistanceClass,
                10 => stunResistanceClass,
                11 => blindResistanceClass,
                12 => magnetResistanceClass,
                _ => 1
            };
            return Mathf.Clamp(value, 0, 3);
        }
        [Range(0, 2), Tooltip("Native species byte +0x71. Value 2 increases durability loss; other values use the base rate.")]
        public int ropeResistanceType = 1;
        public bool IsBracingAgainstRope => braceTicks > 0;
        public bool IsBeingDragged { get; private set; }
        public float RopeFleeSpeedMultiplier { get; private set; } = 1;
        public float Hp { get; private set; }
        // Capture readiness persists during early HP recovery.
        public bool IsExhausted { get; private set; }
        public bool IsTrapHeld { get; private set; }
        public bool IsReadyForCollection => !IsCollected && (IsExhausted || IsTrapHeld);
        public bool IsCollected { get; private set; }
        public bool IsBound => owner != null;
        public HuntingRopeReleaseReason LastReleaseReason { get; private set; }
        public bool RopeSnapped => LastReleaseReason == HuntingRopeReleaseReason.Overstretched
            || LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted;
        public float LastSnapLength { get; private set; }
        public HuntingWildlifeAgent Agent { get; private set; }
        internal bool IsAvailableForCapture => !IsCollected && isActiveAndEnabled
            && Agent != null && Agent.isActiveAndEnabled && !Agent.IsHidden;
        internal bool CanReceiveFieldEffects => IsAvailableForCapture && !IsReadyForCollection;
        HuntingRopeCapture owner;
        NdsRopeGrade attachedGrade;
        int braceTicks;
        double recoveryElapsed;
        System.Random resistanceRandom;

        void Awake()
        {
            Agent = GetComponent<HuntingWildlifeAgent>();
            Hp = maxHp;
        }

        public void Configure(WildlifeTable.Animal data)
        {
            maxHp = data.MaxHp;
            strength = data.Strength;
            captureResistance = data.CaptureResistance;
            fleeMultiplier = data.FleeMultiplier;
            captureStage = data.CaptureStage;
            captureRank = data.CaptureRank;
            gunResistanceClass = data.GunResistanceClass;
            bombResistanceClass = data.BombResistanceClass;
            nativeResistance74 = data.NativeResistance74;
            foodResistanceClass = data.FoodResistanceClass;
            lightResistanceClass = data.LightResistanceClass;
            decoyResistanceClass = data.DecoyResistanceClass;
            mineResistanceClass = data.MineResistanceClass;
            sleepResistanceClass = data.SleepResistanceClass;
            poisonResistanceClass = data.PoisonResistanceClass;
            stunResistanceClass = data.StunResistanceClass;
            blindResistanceClass = data.BlindResistanceClass;
            magnetResistanceClass = data.MagnetResistanceClass;
            CaptureDisplayName = data.Name;
            ropeResistanceType = data.RopeResistanceType;
            Hp = maxHp;
            IsExhausted = IsTrapHeld = false;
            recoveryElapsed = 0;
        }
        public NdsRopeState GetOrCreateRope()
        {
            if (!IsBound) return null;
            if (AttachedRope == null)
            {
                int rate = NdsRopeRules.DamageRate(attachedGrade, captureStage, captureRank, Mathf.RoundToInt(maxHp));
                AttachedRope = new NdsRopeState(attachedGrade, rate);
            }
            AttachedRope.BeginGrip();
            return AttachedRope;
        }
        void Update()
        {
            if (!IsBound) return;
            if (Agent != null && Agent.IsHidden) Release(HuntingRopeReleaseReason.Escaped);
            else if (!IsAvailableForCapture) Release(HuntingRopeReleaseReason.TargetUnavailable);
        }
        void OnDisable()
        {
            IsTrapHeld = false;
            if (IsBound) Release(HuntingRopeReleaseReason.TargetUnavailable);
        }
        public bool Bind(HuntingRopeCapture source)
        {
            if (source == null || !Application.isPlaying || Time.timeScale <= 0 || !CanReceiveFieldEffects
                || (IsBound && owner != source)) return false;
            if (!Agent.IsCaptureAttemptActive && !Agent.BeginCaptureAttempt()) return false;
            Agent.ClearShotStop();
            if (owner == source) return true;
            owner = source;
            attachedGrade = source.ropeGrade;
            braceTicks = 0;
            AttachedRope = null;
            LastReleaseReason = HuntingRopeReleaseReason.None;
            LastSnapLength = 0;
            source.RegisterMark(this);
            resistanceRandom ??= new System.Random(Agent.randomSeed ^ 0x52A9);
            return true;
        }
        public float Pull(HuntingRopeCapture source, float damage)
        {
            return source != null && owner == source ? ApplyDamage(damage) : 0;
        }
        public float ApplyFieldDamage(float damage)
        {
            if (!CanReceiveFieldEffects) return 0;
            float dealt = ApplyDamage(damage);
            if (dealt > 0 && !IsReadyForCollection && !Agent.IsCaptureAttemptActive)
                Agent.BeginCaptureAttempt();
            return dealt;
        }
        float ApplyDamage(float damage)
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !IsAvailableForCapture
                || !(damage > 0) || float.IsInfinity(damage)) return 0;
            float before = Hp;
            Hp = Mathf.Max(0, Hp - damage);
            if (Hp <= 0) IsExhausted = true;
            return before - Hp;
        }
        internal void Recover(float seconds)
        {
            if (seconds <= 0 || !IsAvailableForCapture) return;
            recoveryElapsed += seconds;
            double recoveries = Math.Floor(recoveryElapsed / NdsRopeRules.CaptureRecoveryInterval);
            if (recoveries < 1) return;
            recoveryElapsed -= recoveries * NdsRopeRules.CaptureRecoveryInterval;
            if (Hp >= maxHp || Agent.IsFieldPoisoned) return;

            // Preserve native integer division, including zero recovery below 100 HP.
            float increment = 5f * Mathf.Floor(maxHp / 100);
            float wakeAt = 5f * Mathf.Floor(maxHp / 10);
            Hp = (float)Math.Min(maxHp, Hp + increment * recoveries);
            if (Hp + .00001f >= wakeAt) IsExhausted = false;
        }
        public void Release(HuntingRopeReleaseReason reason = HuntingRopeReleaseReason.Manual, float snapLength = 0)
        {
            var previous = owner;
            owner = null;
            AttachedRope = null;
            LastReleaseReason = reason;
            LastSnapLength = snapLength;
            EndRopePull();
            if (RopeSnapped)
                Debug.Log($"[Wildlife][RopeBreak] {(Agent != null ? Agent.animalId : name)} | Reason={reason} | HP={Hp:F1}/{maxHp}", this);
            if (previous != null) previous.UnregisterMark(this);
        }

        public void EndRopePull()
        {
            braceTicks = 0;
            RopeFleeSpeedMultiplier = 1;
            SetRopeDragging(false);
        }
        public void SetRopeDragging(bool value)
        {
            if (value == IsBeingDragged) return;
            IsBeingDragged = value;
            if (!value && Agent != null) Agent.ResumeAfterRopePull();
        }
        public void TickRopeResistance(bool resisting)
        {
            if (!IsBound || IsExhausted)
            {
                braceTicks = 0;
                RopeFleeSpeedMultiplier = 1;
                return;
            }
            RopeFleeSpeedMultiplier = resisting ? .5f : 1;
            // YDIK's resistance command rolls 80 for a brace and sets 30 + roll(60) ticks.
            if (resisting && braceTicks == 0 && RollBrace(80) == 0)
                braceTicks = 30 + RollBrace(60);
            if (braceTicks > 0) braceTicks--;
        }
        int RollBrace(int range)
        {
            // Use ProjectZ's seeded stream with the ROM's bounded 0–102 conversion.
            int sample = (int)(resistanceRandom.NextDouble() * 103);
            return (range - 1) * sample / 102;
        }
        internal bool TryHoldInCaptureTrap()
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !CanReceiveFieldEffects) return false;
            IsTrapHeld = true;
            if (IsBound) Release();
            Agent.StopForCaptureTrap();
            return true;
        }
        internal void ReleaseCaptureTrap() => IsTrapHeld = false;

        public bool Collect()
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !IsAvailableForCapture || !IsReadyForCollection) return false;
            IsCollected = true;
            Release();
            gameObject.SetActive(false);
            return true;
        }
    }
}
