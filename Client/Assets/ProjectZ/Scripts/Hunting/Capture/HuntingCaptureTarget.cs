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
        public int NativeSpeciesId { get; private set; } = -1;
        public int NativeAttribute { get; private set; }
        public int FoodFirstFrameTicks { get; private set; } = 25;
        public int FoodSecondFrameTicks { get; private set; } = 31;
        public int MarkedFoodFirstFrameTicks { get; private set; } = 25;
        public int MarkedFoodSecondFrameTicks { get; private set; } = 31;
        public int FoodFrameCount { get; private set; } = 2;
        public int MarkedFoodFrameCount { get; private set; } = 2;
        public bool FoodHasBiteFrame => FoodFrameCount > 1;
        public bool MarkedFoodHasBiteFrame => MarkedFoodFrameCount > 1;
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
        public ZooRarity Rarity { get; private set; } = ZooRarity.Common;
        public ZooPersonality Personality { get; private set; }
        // Ropes, field gear and poison normally scale with HP. Derive their rates
        // from the original profile so they cannot cancel out the extra capture HP.
        float profileHp;
        internal float DamageBasis => Rarity == ZooRarity.Common ? maxHp : profileHp;
        // HP depletion and the native +0x4F8 collection flag are independent.
        // IsExhausted retains the depletion/recovery diagnostic; it is not a READY gate.
        public bool IsExhausted { get; private set; }
        public bool NativeReadyFlag { get; private set; }
        public bool IsTrapHeld { get; private set; }
        public bool IsTrapApproaching { get; private set; }
        public bool IsReadyForCollection => !IsCollected && (NativeReadyFlag || IsTrapHeld);
        public bool IsCollected { get; private set; }
        public bool IsBound => owner != null;
        public HuntingRopeReleaseReason LastReleaseReason { get; private set; }
        public bool RopeSnapped => LastReleaseReason == HuntingRopeReleaseReason.Overstretched
            || LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted;
        public float LastSnapLength { get; private set; }
        public HuntingWildlifeAgent Agent { get; private set; }
        internal bool IsAvailableForCapture => !IsCollected && isActiveAndEnabled
            && Agent != null && Agent.isActiveAndEnabled && !Agent.IsHidden;
        internal bool CanReceiveFieldEffects => IsAvailableForCapture && !IsReadyForCollection && !IsTrapApproaching && !Agent.IsNativeBombReacting;
        // Original states10/11 accept events53/55/58 despite the READY flag.
        internal bool CanReceiveNativeBombEffects => IsAvailableForCapture && !IsTrapApproaching && !IsTrapHeld;
        HuntingRopeCapture owner;
        NdsRopeGrade attachedGrade;
        int braceTicks;
        double recoveryElapsed;


        void Awake()
        {
            Agent = GetComponent<HuntingWildlifeAgent>();
            Hp = maxHp;
        }

        internal static int InitialHp(float baseHp, ZooRarity grade)
            => Mathf.Max(1, Mathf.RoundToInt(baseHp * ZooGrades.CaptureMultiplier(grade)));

        public void Configure(WildlifeTable.Animal data, ZooRarity rarity = ZooRarity.Common)
        {
            if (!ZooGrades.Valid(rarity)) throw new ArgumentOutOfRangeException(nameof(rarity));
            Rarity = rarity;
            profileHp = data.MaxHp;
            maxHp = InitialHp(profileHp, rarity);
            NativeSpeciesId = data.NativeSpeciesId;
            NativeAttribute = data.NativeAttribute;
            Personality = NativeSpeciesId < 0 ? ZooPersonality.Unset : (ZooPersonality)(data.NativeTrait + 1);
            FoodFirstFrameTicks = data.FoodFirstFrameTicks;
            FoodSecondFrameTicks = data.FoodSecondFrameTicks;
            MarkedFoodFirstFrameTicks = data.MarkedFoodFirstFrameTicks;
            MarkedFoodSecondFrameTicks = data.MarkedFoodSecondFrameTicks;
            FoodFrameCount = data.FoodFrameCount;
            MarkedFoodFrameCount = data.MarkedFoodFrameCount;
            captureCapacityCostOverride = data.CapacityCost;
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
            IsExhausted = NativeReadyFlag = IsTrapHeld = IsTrapApproaching = false;
            recoveryElapsed = 0;
        }
        public NdsRopeState GetOrCreateRope()
        {
            if (!IsBound) return null;
            if (AttachedRope == null)
            {
                int rate = NdsRopeRules.DamageRate(attachedGrade, captureStage, captureRank, Mathf.RoundToInt(DamageBasis));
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
            ReleaseCaptureTrap();
            if (IsBound) Release(HuntingRopeReleaseReason.TargetUnavailable);
        }
        public bool QueueNativeEnclosure(HuntingRopeCapture source)
        {
            if (source == null || !source.isActiveAndEnabled || !Application.isPlaying || Time.timeScale <= 0
                || !IsAvailableForCapture || (IsBound && owner != source)) return false;
            if (source.Tutorial != null) return source.Tutorial.Enclose(this);
            return Agent.QueueNativeEnclosure(() =>
            {
                if (source != null && source.isActiveAndEnabled && IsAvailableForCapture && Bind(source))
                    source.AcceptNativeEnclosureMark(this);
            });
        }
        public bool QueueNativeRopeRelease(HuntingRopeCapture source)
        {
            if (source == null || owner != source || !IsAvailableForCapture) return false;
            EndRopePull(false);
            return Agent.QueueNativeRopeRelease();
        }
        public bool QueueNativeRopeBreak(HuntingRopeCapture source, HuntingRopeReleaseReason reason, float snapLength)
        {
            if (source == null || owner != source || !IsAvailableForCapture) return false;
            EndRopePull(false);
            return Agent.QueueNativeRopeBreak(() =>
            {
                if (this != null && owner == source) ReleaseCore(reason, snapLength, true);
            });
        }
        internal void ResetNativeRopeWaiting(HuntingRopeCapture source)
        {
            if (source == null || owner != source || AttachedRope == null) return;
            AttachedRope.maximum = AttachedRope.capacity = AttachedRope.remaining = NdsRopeRules.Maximum(source.ropeGrade);
        }
        internal void ApplyNativeRopeReleaseResistanceStep()
        {
            RopeFleeSpeedMultiplier = 1;
            if (braceTicks > 0) braceTicks--;
        }
        internal void ResetNativeRopeResistance()
        {
            braceTicks = 0; RopeFleeSpeedMultiplier = 1;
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
        // Native poison subtracts/clamps HP without creating a new threat event;
        // it also continues through the capture-trap approach state.
        internal float ApplyNativePoisonDamage(float damage) => ApplyDamage(damage);
        internal float ApplyNativeBombDamage(float damage) => ApplyDamage(damage);
        // State11 event17 calls 0x0210F888(parent,0) before its HP-half exit.
        internal void ApplyNativeReadyPullDamage() => ApplyDamage(1);
        // Damage0x0210F968 and state15 completion never write READY(+0x4F8).
        internal void CompleteNativeBombReaction() { }
        // Only the actual actor state11 entry calls this (0x02115428).
        internal void EnterNativeReadyState()
        {
            if (IsAvailableForCapture) NativeReadyFlag = true;
        }
        internal void ExitNativeReadyState() => NativeReadyFlag = false;
        internal void PrepareGuidedCatch()
        {
            Hp = maxHp = FirstHuntGuide.PracticeHp;
            IsExhausted = NativeReadyFlag = false;
            recoveryElapsed = 0;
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
            float increment = 5f * Mathf.Floor(DamageBasis / 100);
            float wakeAt = 5f * Mathf.Floor(maxHp / 10);
            Hp = (float)Math.Min(maxHp, Hp + increment * recoveries);
            if (Hp + .00001f >= wakeAt) IsExhausted = false;
        }
        public void Release(HuntingRopeReleaseReason reason = HuntingRopeReleaseReason.Manual, float snapLength = 0)
            => ReleaseCore(reason, snapLength, false);
        void ReleaseCore(HuntingRopeReleaseReason reason, float snapLength, bool nativeEvent)
        {
            var previous = owner;
            owner = null;
            AttachedRope = null;
            LastReleaseReason = reason;
            LastSnapLength = snapLength;
            EndRopePull(!nativeEvent);
            if (!nativeEvent) ResetNativeRopeResistance();
            if (RopeSnapped)
                Debug.Log($"[Wildlife][RopeBreak] {(Agent != null ? Agent.animalId : name)} | Reason={reason} | HP={Hp:F1}/{maxHp}", this);
            if (previous != null) previous.UnregisterMark(this);
        }

        public void EndRopePull(bool resumeAfterPull = true)
        {
            bool wasDragging = IsBeingDragged;
            IsBeingDragged = false;
            if (resumeAfterPull && wasDragging && Agent != null) Agent.ResumeAfterRopePull();
        }
        internal void SetNativeRopeDragging(bool value) => IsBeingDragged = value;
        public void SetRopeDragging(bool value)
        {
            if (value == IsBeingDragged) return;
            IsBeingDragged = value;
            if (!value && Agent != null) Agent.ResumeAfterRopePull();
        }
        public void TickRopeResistance(bool resisting)
        {
            // Only actor state8 processes brace event19/counter. Other states keep
            // the existing flag/counter; rope-controller HP and strong-wear still run.
            // Original4274..4330 precedes the state8 HP0 test at4424.
            if (Agent == null || Agent.NativeInteractionState != 8) return;
            RopeFleeSpeedMultiplier = resisting ? .5f : 1;
            // YDIK's resistance command rolls 80 for a brace and sets 30 + roll(60) ticks.
            if (resisting && braceTicks == 0 && RollBrace(80) == 0)
                braceTicks = 30 + RollBrace(60);
            if (braceTicks > 0) braceTicks--;
        }
        int RollBrace(int range)
        {
            return Agent.RollNativeScaled(range);
        }
        // Native state16 first walks one pixel per update toward the trap center.
        // Hand readiness (+0x4F8) is set only after distanceSquared<4.
        internal bool TryApproachCaptureTrap(Vector3 center)
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !CanReceiveFieldEffects
                || float.IsNaN(center.sqrMagnitude) || float.IsInfinity(center.sqrMagnitude)) return false;
            IsTrapApproaching = true; IsTrapHeld = false;
            if (IsBound) Release();
            Agent.BeginCaptureTrapApproach(center);
            return true;
        }
        internal void CompleteCaptureTrapApproach()
        {
            if (!IsTrapApproaching || !IsAvailableForCapture) return;
            IsTrapApproaching = false; IsTrapHeld = true;
            Agent.StopForCaptureTrap();
        }
        internal bool TryHoldInCaptureTrap()
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !CanReceiveFieldEffects) return false;
            IsTrapApproaching = false; IsTrapHeld = true;
            Agent.CancelCaptureTrapApproach();
            if (IsBound) Release();
            Agent.StopForCaptureTrap();
            return true;
        }
        internal void ReleaseCaptureTrap()
        {
            IsTrapHeld = IsTrapApproaching = false;
            if (Agent != null) Agent.CancelCaptureTrapApproach();
        }

        public bool Collect()
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || !IsAvailableForCapture || !IsReadyForCollection) return false;
            MarkCollected();
            return true;
        }

        internal void MarkCollected()
        {
            IsCollected = true;
            Release();
            gameObject.SetActive(false);
        }
    }
}
