using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    public sealed class HuntingWildlifeAgent : MonoBehaviour
    {
        public string animalId;
        public HuntingWildlifeArea area;
        [Tooltip("Initial spawn habitat. Movement is allowed on both land and sea.")]
        public WildlifeHabitat habitat;
        public Animator animator;
        public HuntingDayNightCycle dayNightCycle;
        [Min(.1f)] public float moveSpeed = 1.1f;
        [Min(30)] public float turnSpeed = 180;
        [Min(.1f)] public float bodyRadius = .65f;
        internal float SeparationRadius => Mathf.Max(bodyRadius, capsuleRadius);
        public Vector2 restSeconds = new Vector2(2, 5);
        [Tooltip("Marine species' root offset while swimming. Land species use -0.18 in water.")]
        public float surfaceOffset;
        public int randomSeed = 1;
        public bool IsMoving { get; private set; }
        public bool IsFastWalking => !IsCaptureAttemptActive && roamingMode == NdsRoamingMode.FastWalk;
        public bool IsShotStopped => nativeShotStopped;
        public bool IsFieldSleeping => fieldSleep > 0;
        public bool IsFieldStunned => fieldStun > 0;
        public bool IsFieldShocked => nativeSparkShocked;
        public bool IsFieldHeld => fieldHold > 0 || (captureTarget != null && captureTarget.IsTrapHeld);
        public bool IsFieldBlinded => fieldBlind > 0;
        public bool IsFieldPoisoned => poison.IsActive;
        public bool IsNativeBombReacting => bombReaction.Active;
        internal NdsBombReaction NativeBombReaction => bombReaction;
        public bool IsNativeBombFollowupActive => bombFollowupStun && fieldStun > 0;
        public bool IsNativeTouchReacting => nativeTouchReacting;
        public bool IsNativeReadyTransitionActive => nativeReadyTransition;
        public bool IsNativeRetreating => nativeRetreating;
        internal NdsTouchReaction NativeTouchReaction => touchReaction;
        internal Vector3 NativeRetreatDestination => FromBombPlane(retreatDestinationX, retreatDestinationY);
        internal int NativeInteractionState => IsHidden ? 0 : IsNativeBombReacting ? 15 : IsNativeTouchReacting ? 6
            : IsNativeRetreating ? 7 : trapApproaching || (captureTarget != null && captureTarget.IsTrapHeld) ? 16
            : IsFieldShocked ? 14 : IsShotStopped ? 9 : IsFieldHeld ? 13 : IsFieldStunned ? 17
            : nativeReadyTransition ? 10 : captureTarget != null && captureTarget.IsReadyForCollection ? 11 : nativeEating ? 5
            : IsSleeping ? 4 : lightRestTicks > 0 ? 19 : IsCaptureAttemptActive ? 8
            : IsMoving || hasRoamingDestination || (IsFieldLured && !lightDestinationPending) ? (IsFastWalking ? 3 : 2) : 1;
        public bool IsFieldLured => fieldLure > 0;
        public bool IsImmobilized => IsShotStopped || IsFieldSleeping || IsFieldStunned || IsFieldShocked || IsFieldHeld || IsNativeBombReacting || IsNativeTouchReacting;
        public Vector3 SurfacePosition => surfacePoint;
        public bool IsSleeping { get; private set; }
        public bool IsDrowsy => fatigue != null && fatigue.IsDrowsy;
        public int FatigueTicks => fatigue != null ? fatigue.Value : 0;
        public int FatigueMaximumTicks => fatigue != null ? fatigue.Maximum : 0;
        public int RestTicksRemaining => fatigue != null ? fatigue.RestTicksRemaining : 0;
        public bool IsLightLured => nativeLightAttached;
        public bool IsHidden { get; private set; }
        internal FirstHuntGuide Guide { get; set; }
        Vector3 meadowStart;
        public Vector3 LastHideEntryPoint { get; private set; }
        public bool IsCaptureAttemptActive { get; private set; }
        public int CaptureAttemptCount { get; private set; }
        public float FleeSpeedMultiplier => captureTarget != null ? captureTarget.fleeMultiplier : area.fleeSpeedMultiplier;
        public string CaptureState => captureTarget != null && captureTarget.IsCollected ? "Collected"
            : captureTarget != null && captureTarget.IsReadyForCollection ? "ReadyToCollect"
            : IsHidden ? "Hidden"
            : captureTarget != null && captureTarget.IsBound ? "Roped"
            : IsFieldSleeping ? "SleepDart" : IsFieldStunned ? "Stunned" : IsFieldHeld ? "Held"
            : IsFieldPoisoned ? "Poisoned" : IsFieldLured ? "Lured" : IsCaptureAttemptActive ? "Escaping" : "None";
        public bool IsSeekingRefuge => seekingRefuge;
        public WildlifeRefugeKind RefugeKind => IsHidden || seekingRefuge ? currentRefuge.kind : WildlifeRefugeKind.None;
        public int HiddenCheckCount { get; private set; }
        public float HiddenSecondsRemaining => IsHidden ? Mathf.Max(0, (float)hiddenReturnTimeLeft) : 0;
        public WildlifeHabitat CurrentHabitat { get; private set; }
        public bool IsSwimming => CurrentHabitat == WildlifeHabitat.Sea;
        public int SurfaceTransitions { get; private set; }
        public float DistanceTravelled { get; private set; }
        public int CompletedTrips { get; private set; }
        public int NavigationRecoveryCount { get; private set; }
        public bool IsYielding { get; private set; }
        public int RemainingWaypoints => Mathf.Max(0, route.Count - waypoint);

        readonly List<Vector3> route = new List<Vector3>();
        System.Random random, gearRandom, fatigueRandom;
        System.Func<int> fatigueRoll;
        NdsWildlifeFatigue fatigue;
        NdsHuntingRandom nativeRandom;
        NdsRoamingMode roamingMode;
        double idleDecisionCarry;
        bool followingFood, nativeFoodSourceActive;
        bool wireResponseActive;
        Vector3 wireResponseDestination;
        internal bool IsRespondingToNormalWire => wireResponseActive;
        internal Vector3 NormalWireDestination => wireResponseDestination;
        Vector3 roamingDestination;
        bool hasRoamingDestination;
        HuntingWildlifeAgent roamingCompanion;
        double companionTicks, companionReplan;
        float nativeWorldUnit;
        internal HuntingWildlifeAgent RoamingCompanion => roamingCompanion;
        double foodDecisionCarry;
        int foodDecisionTicks;
        bool wantsHuntingFood;
        internal bool WantsHuntingFood => wantsHuntingFood;
        internal bool CanContinueEatingHuntingFood => fullness < FullnessByStage[FoodStage];
        internal int FoodBiteSize => BiteByStage[FoodStage];
        internal void SetNativeRandom(NdsHuntingRandom value) => nativeRandom = value;
        internal int RollNativeRaw(int stream) => nativeRandom.NextRaw(stream);
        internal int RollNativeScaled(int limit) => nativeRandom.NextScaled(limit);
        float pendingGunStun;
        bool pendingNativeStunRoll;
        double paralysisFoodDelay;
        float pendingFoodStun;
        int sparkShockTicks;
        bool nativeSparkShocked, nativeFoodExitedBeforeEvents;
        internal bool DidNativeFoodExitBeforeEvents => nativeFoodExitedBeforeEvents;
        bool pendingGunReturnToIdle;
        WildlifeRefuge currentRefuge;
        bool seekingRefuge;
        HuntingWildlifeAgent blockingAnimal;
        HuntingCaptureTarget captureTarget;
        double hiddenReturnTimeLeft;
        float refugeRetry;
        Vector3 hiddenEntryPoint;
        WildlifeHabitat hiddenHabitat;
        Renderer[] hiddenRenderers;
        bool[] rendererVisibility;
        Collider[] hiddenColliders;
        bool[] colliderEnabled;
        Vector3 surfacePoint;
        int nativeShotTicksRemaining, nativeShotAccumulatedTicks;
        double nativeActorEventCarry;
        int pendingNativeActorEventCode = -1;
        System.Action pendingNativeActorEvent;
        internal int PendingNativeActorEventCode => pendingNativeActorEventCode;
        bool pendingGunFastWalk;
        Vector3 pendingGunDestination;
        internal int GunStopTicksRemaining => nativeShotTicksRemaining;
        internal int GunStopAccumulatedTicks => nativeShotAccumulatedTicks;
        float fieldSleep, fieldStun, fieldHold, fieldLure, fieldBlind;
        bool wakingLightLure;
        bool nativeLightAttached, nativeDecoyAttached, supportDecoySourceActive, decoyMovementOverride;
        Vector3 supportDecoySource, foodApproachPoint;
        internal Vector3 NativeLureDestination => lurePoint;
        internal bool HasNativeFoodApproach => followingFood;
        internal Vector3 NativeFoodApproach => foodApproachPoint;
        internal void SetNativeFoodSourceActive(bool active) => nativeFoodSourceActive = active;
        internal bool AtNativeFoodApproach => followingFood && AtLureDestination()
            && HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, foodApproachPoint) < 25 * nativeWorldUnit * nativeWorldUnit;
        Vector3 supportLightSource;
        bool lightDestinationPending, lightFastDestination, supportLightSourceActive;
        int lightRestTicks, lightRestAnimation;
        double lightRestCarry;
        internal int LightRestTicks => lightRestTicks;
        internal int LightRestAnimation => lightRestAnimation;
        internal Vector3 SupportLightSource => supportLightSource;
        internal bool IsSupportLure(bool light) => light ? nativeLightAttached : nativeDecoyAttached;
        NdsWildlifePoison poison = new NdsWildlifePoison();
        readonly NdsBombReaction bombReaction = new NdsBombReaction();
        System.Action bombReactionCompleted;
        int bombReactionRevision;
        bool bombFollowupStun;
        readonly NdsTouchReaction touchReaction = new NdsTouchReaction();
        bool nativeRetreating, nativeTouchReacting, applyingNativeMark, nativeReadyTransition, nativeShotStopped;
        int nativeReadyTicks, nativeStunRevision, nativeSavedState = 8;
        readonly NdsRopeRecoil ropeRecoil = new NdsRopeRecoil();
        // Native initializer writes zero to actor+6C/+70. Covered original
        // movement/parent paths never refresh these stored coordinates.
        int nativeStoredRecoveryXQ12, nativeStoredRecoveryYQ12;
        internal int NativeRecoveryReturnState => nativeSavedState;
        internal NdsRopeRecoil NativeRopeRecoil => ropeRecoil;
        double nativeUpdateCarry;
        bool captureStateEnteredInDispatch, nativeIdleEnteredThisTick, nativeMovementEnteredThisTick;
        int retreatDestinationX, retreatDestinationY;
        double retreatTickCarry;
        bool trapApproaching;
        Vector3 trapCenter;
        double trapTickCarry;
        static readonly int[] FullnessByStage = { 1, 6, 8, 10, 14, 18 };
        static readonly int[] BiteByStage = { 0, 1, 1, 1, 2, 3 };
        double hungerElapsed, commonTickCarry;
        bool nativeEating;
        internal bool IsNativeEating => nativeEating;
        int fullness;
        int FoodStage => Mathf.Clamp((int)(captureTarget?.captureStage ?? NdsCaptureStage.InTraining), 0, FullnessByStage.Length - 1);
        internal bool CanEatHuntingFood => fullness <= FullnessByStage[FoodStage] / 2;
        float capsuleRadius;
        Vector3 lurePoint;
        const float LureReplanDistance = .1f;
        const float LureArrivalDistance = .45f;
        float CurrentLureArrivalDistance => followingFood ? 4 * nativeWorldUnit : LureArrivalDistance;
        int waypoint, currentAnimation;
        float wait, blockedTime, tripSpeed, phase, displayedHeight, currentSpeed, stationaryTime;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Move = Animator.StringToHash("Base Layer.Move");
        static readonly int Swim = Animator.StringToHash("Base Layer.Swim");
        static readonly int Sleep = Animator.StringToHash("Base Layer.Sleep");
        static readonly int SleepEyes = Animator.StringToHash("Eyes.Sleep");
        static readonly int Blink = Animator.StringToHash("Eyes.Blink");
        static readonly int BodySpeed = Animator.StringToHash("BodySpeed");

        void OnEnable()
        {
            // Prefab capsules extend forward of the root, especially on long-bodied animals.
            if (TryGetComponent<CapsuleCollider>(out var capsule))
            {
                Vector3 center = capsule.center; center.y = 0;
                Vector3 axis = capsule.direction == 0 ? Vector3.right
                    : capsule.direction == 2 ? Vector3.forward : Vector3.zero;
                Vector3 end = axis * Mathf.Max(0, capsule.height * .5f - capsule.radius);
                float reach = Mathf.Max(transform.TransformVector(center - end).magnitude,
                    transform.TransformVector(center + end).magnitude);
                var scale = transform.lossyScale;
                capsuleRadius = reach + capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            }
            if (area != null) area.Register(this);
            if (random != null)
            {
                SetAnimation(false);
                if (animator != null && animator.layerCount > 1) animator.Play(Blink, 1, 0);
            }
        }
        void OnDisable()
        {
            RestoreHiddenVisibility();
            ClearNativeActorEvent(); nativeActorEventCarry = nativeUpdateCarry = 0;
            trapApproaching = false; trapTickCarry = 0;
            ClearShotStop();
            ClearFieldEffects();
            fatigue?.InterruptRest();
            IsSleeping = IsMoving = false;
            currentAnimation = 0;
            ResetRoute();
            IsHidden = false; IsCaptureAttemptActive = false; seekingRefuge = false; hiddenReturnTimeLeft = 0;
            IsYielding = false; blockingAnimal = null;
            if (area != null) area.Unregister(this);
        }
        void Start()
        {
            captureTarget = GetComponent<HuntingCaptureTarget>();
            if (area == null || !area.TryGetNearest(transform.position, habitat, out surfacePoint))
            {
                Debug.LogError("Wildlife has no connected navigation surface: " + name, this);
                enabled = false; return;
            }
            if (dayNightCycle == null)
                foreach (var root in gameObject.scene.GetRootGameObjects())
                {
                    dayNightCycle = root.GetComponentInChildren<HuntingDayNightCycle>();
                    if (dayNightCycle != null) break;
                }
            var ropeScale = FindFirstObjectByType<HuntingRopeCapture>();
            nativeWorldUnit = ropeScale != null ? ropeScale.WorldDistance(1) : 5.1961524f / NdsRopeRules.BreakDistance;
            CurrentHabitat = habitat;
            if (area.TrySampleSurface(surfacePoint, out var surface, out var current))
            { surfacePoint = surface; CurrentHabitat = current; }
            random = new System.Random(randomSeed);
            gearRandom = new System.Random(randomSeed ^ 0x35485A7);
            fatigueRandom = new System.Random(randomSeed ^ 0x6B5F1A3);
            nativeRandom ??= new NdsHuntingRandom(randomSeed);
            fatigueRoll = RollFatigue;
            fatigue = new NdsWildlifeFatigue((int)(captureTarget?.captureStage ?? NdsCaptureStage.InTraining));
            fullness = FullnessByStage[FoodStage] / 2;
            phase = (float)random.NextDouble() * Mathf.PI * 2;
            wait = 0; idleDecisionCarry = 0; roamingMode = NdsRoamingMode.Walk;
            tripSpeed = moveSpeed;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = 1;
                currentAnimation = IsSwimming ? Swim : Idle;
                animator.SetFloat(BodySpeed, IsSwimming ? .4f : .8f);
                animator.Play(currentAnimation, 0, (float)random.NextDouble());
                if (animator.layerCount > 1) animator.Play(Blink, 1, (float)random.NextDouble());
            }
            displayedHeight = TargetHeight();
            ApplyPosition(0);
            UpdateSleepState(true);
        }
        void Update() => AdvanceFromUnity(Time.deltaTime);
        internal void AdvanceFromUnity(float seconds)
        {
            if (area != null && area.DrivesNativeTicks) return;
            TickForSession(seconds);
        }
        internal void TickForSession(float seconds)
        {
            var session = dayNightCycle != null ? dayNightCycle.Session : null;
            Tick(session != null && session.isActiveAndEnabled && session.Phase != HuntingSessionPhase.Hunting ? 0f : seconds);
        }

        internal bool CanAdvanceNativeSession
        {
            get
            {
                var session = dayNightCycle != null ? dayNightCycle.Session : null;
                return random != null && Time.timeScale > 0 && (session == null || !session.isActiveAndEnabled || session.Phase == HuntingSessionPhase.Hunting);
            }
        }
        internal void TickNativeForSession()
        {
            if (!CanAdvanceNativeSession) { UpdateSleepState(false); return; }
            TickNativeUpdate(1f / 60f);
        }

        // Deterministic time step shared by the player loop and editor regression checks.
        internal void Tick(float deltaTime)
        {
            if (random == null || deltaTime < 0 || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) return;
            // Synchronize presentation after an explicit state edit without advancing clocks.
            if (deltaTime == 0 || Time.timeScale <= 0) { UpdateSleepState(false); return; }
            double updates = deltaTime * 60d, integral = System.Math.Round(updates);
            if (System.Math.Abs(updates - integral) < 1e-6) updates = integral;
            nativeUpdateCarry += updates;
            int ticks = (int)System.Math.Floor(nativeUpdateCarry + 1e-6);
            nativeUpdateCarry = System.Math.Max(0, nativeUpdateCarry - ticks);
            for (int i = 0; i < ticks; i++) TickNativeUpdate(1f / 60f);
        }
        void TickNativeUpdate(float deltaTime)
        {
            if (random == null) return;
            float elapsed = Mathf.Max(0, deltaTime);
            if (Guide != null) { TickMeadow(elapsed); return; }
            if (IsHidden)
            {
                UpdateSleepState(false);
                elapsed = TickHidden(elapsed);
                if (IsHidden || elapsed <= 0) return;
                // The reveal update itself skips common logic. Any later native
                // updates contained in this render frame resume exactly once.
                deltaTime = elapsed;
            }
            try
            {
            captureStateEnteredInDispatch = nativeIdleEnteredThisTick = false;
            TickFieldEffects(elapsed);
            if (IsNativeBombReacting)
            {
                // State15 has no ordinary movement/fatigue update. A completed
                // phase4 transition runs its new idle/stun update in this same tick.
                StopFieldMovement(); UpdateSleepState(false); ApplyBombReactionPosition(); return;
            }
            if (IsNativeTouchReacting)
            { StopFieldMovement(); return; }
            if (NativeInteractionState == 8 && !captureStateEnteredInDispatch && captureTarget != null && captureTarget.Hp <= 0)
                EnterNativeReadyTransition();
            if (nativeReadyTransition) { TickNativeRopeRecovery(elapsed); return; }
            if (IsNativeRetreating)
            { TickNativeRetreat(elapsed); return; }
            // Native state-3 transition 0x02113738: high fatigue returns to mode 0.
            if (IsFastWalking && fatigue.MustLeaveFastWalk)
            { SetRoamingMode(NdsRoamingMode.Walk); lightFastDestination = false; tripSpeed = moveSpeed; }
            bool nativeRestUpdate = false;
            if (fatigue.IsResting)
            {
                if (fatigue.AdvanceRestTransition())
                { nativeIdleEnteredThisTick = true; UpdateSleepState(false); }
                else nativeRestUpdate = true;
            }
            bool restedAtLight = TickLightRest(elapsed);
            // Idle food queries follow native events and precede ordinary roaming.
            if (!nativeIdleEnteredThisTick && NativeInteractionState == 1)
                area.TickNativeFoodIdle(this);
            // Idle transition selects state2/3 before the new state's update. A
            // destination already assigned by an input event must not be rerolled.
            bool roamingChoiceAttempted = !nativeIdleEnteredThisTick && !nativeEating && !restedAtLight && !trapApproaching
                && !IsImmobilized && !IsSleeping && !IsCaptureAttemptActive && !wireResponseActive && wait <= 0
                && waypoint >= route.Count && !hasRoamingDestination && roamingCompanion == null
                && (!IsFieldLured || lightDestinationPending) && fatigue.Value < fatigue.Maximum
                && (captureTarget == null || !captureTarget.IsReadyForCollection);
            bool roamingChoiceSelected = roamingChoiceAttempted && ChooseRoamingState(elapsed);
            bool lureArrived = !nativeMovementEnteredThisTick && !nativeEating && !restedAtLight
                && !IsImmobilized && !IsSleeping && !wireResponseActive && !IsCaptureAttemptActive
                && IsFieldLured && !lightDestinationPending && !IsYielding && AtLureDestination();
            if (lureArrived)
            {
                // Arrival is a transition before the resulting state update; the
                // decoy movement-prefix override occurs later in Update2/3.
                StopFieldMovement(); hasRoamingDestination = false;
                if (followingFood)
                {
                    if (!nativeFoodSourceActive || !AtNativeFoodApproach)
                    { ClearFieldLure(); ResetRoute(); nativeIdleEnteredThisTick = true; }
                }
                else if (nativeLightAttached)
                {
                    wakingLightLure = true; CompleteLightDestination();
                    restedAtLight = lightRestTicks > 0;
                    if (!restedAtLight) nativeIdleEnteredThisTick = true;
                }
                else { ClearFieldLure(); ResetRoute(); nativeIdleEnteredThisTick = true; }
            }
            var fatigueActivity = nativeRestUpdate || nativeEating || restedAtLight || trapApproaching || IsImmobilized || (captureTarget != null && captureTarget.IsReadyForCollection)
                ? NdsFatigueActivity.Paused : IsCaptureAttemptActive ? NdsFatigueActivity.Flee
                : NativeInteractionState == 3 ? NdsFatigueActivity.FastWalk
                : NativeInteractionState == 2 ? NdsFatigueActivity.Walk : NdsFatigueActivity.Idle;
            fatigue.Advance(elapsed, fatigueActivity, fullness >= FullnessByStage[FoodStage], fatigueRoll);
            UpdateSleepState(false);
            if (trapApproaching) { TickCaptureTrapApproach(elapsed); return; }
            if (nativeEating || restedAtLight || lureArrived) { StopFieldMovement(); ApplyPosition(elapsed); return; }
            if (IsSleeping) { ClearFieldLure(); return; } // Keep position, facing and sea bobbing unchanged.
            if (IsImmobilized || (captureTarget != null && captureTarget.IsReadyForCollection))
            {
                StopFieldMovement();
                return;
            }
            // Strong rope commands own locomotion for this native tick. Fleeing
            // resumes when the rope slackens, the animal braces, or the grip ends.
            if (captureTarget != null && captureTarget.IsBeingDragged) return;
            float dt = Mathf.Clamp(deltaTime, 0, .08f);
            if (dt <= 0) return;
            IsMoving = false;
            UpdateRoamingCompanion(dt);
            ApplyNativeDecoyMovementOverride();
            if (wireResponseActive && HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, wireResponseDestination) < 25 * nativeWorldUnit * nativeWorldUnit)
            {
                wireResponseActive = false; route.Clear(); waypoint = 0;
                if (!IsCaptureAttemptActive) SetRoamingMode(NdsRoamingMode.Walk);
            }
            if (IsCaptureAttemptActive && !wireResponseActive && !seekingRefuge && !IsYielding)
            {
                refugeRetry -= dt;
                if (refugeRetry <= 0) { FindEscapeRoute(); refugeRetry = 1; }
            }
            if (seekingRefuge && !wireResponseActive && AtRefuge()) { EnterHidden(); return; }
            if (wait > 0)
            {
                wait -= dt;
                currentSpeed = 0;
                stationaryTime = 0;
                SetAnimation(false); ApplyPosition(dt); return;
            }
            if (waypoint >= route.Count)
            {
                if (nativeIdleEnteredThisTick) { SetAnimation(false); ApplyPosition(dt); return; }
                IsYielding = false;
                if (!wireResponseActive && !IsCaptureAttemptActive && !hasRoamingDestination && roamingCompanion == null
                    && (!IsFieldLured || lightDestinationPending) && (roamingChoiceAttempted ? !roamingChoiceSelected : !ChooseRoamingState(dt)))
                { currentSpeed = 0; SetAnimation(false); ApplyPosition(dt); return; }
                if (!wireResponseActive && IsFieldLured && !wakingLightLure) SetRoamingMode(followingFood
                    ? NdsRoamingRules.FoodMode(fullness, FullnessByStage[FoodStage]) : NdsRoamingMode.Walk);
                if (!TryPlanRoute())
                { RecoverNavigation(); SetAnimation(false); ApplyPosition(dt); return; }
                waypoint = 0;
                tripSpeed = moveSpeed * (IsCaptureAttemptActive ? FleeSpeedMultiplier : IsFastWalking ? 2f : 1f);
            }

            // Facing is visual only: a heading change must not repeatedly brake locomotion.
            // Look ahead along the safe path so the body starts turning before a corner.
            Vector3 facingDirection = FacingPoint(.65f) - surfacePoint;
            facingDirection.y = 0;
            if (facingDirection.sqrMagnitude > .000001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(facingDirection), turnSpeed * dt);

            float acceleration = moveSpeed * 5;
            float desiredSpeed = tripSpeed;
            if (waypoint == route.Count - 1)
            {
                float distance = Mathf.Sqrt(HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, route[waypoint]));
                desiredSpeed = Mathf.Min(desiredSpeed, Mathf.Sqrt(2 * acceleration * distance));
            }
            currentSpeed = Mathf.MoveTowards(currentSpeed, desiredSpeed, acceleration * dt);
            // Native movement flag +0x58 halves fleeing displacement on event 0x13.
            // Native mode0 divides displacement by3 while drowsy or poisoned.
            // Flee mode3 and rope pull mode2 bypass that branch (0x02111564..A0).
            float statusSpeed = !IsCaptureAttemptActive && !IsFastWalking && (IsDrowsy || IsFieldPoisoned) ? 1f / 3f : 1;
            float budget = currentSpeed * dt * statusSpeed * (captureTarget != null ? captureTarget.RopeFleeSpeedMultiplier : 1);
            float travelledThisFrame = 0;
            bool blocked = false;
            blockingAnimal = null;

            // Spend the remaining frame distance on the next segment. Intermediate nodes
            // never insert a stopped frame or restart the walking cycle.
            while (waypoint < route.Count)
            {
                Vector3 direction = route[waypoint] - surfacePoint;
                direction.y = 0;
                float distance = direction.magnitude;
                if (distance <= .0001f) { waypoint++; continue; }
                if (budget <= .000001f) break;
                float step = Mathf.Min(distance, budget);
                Vector3 next = surfacePoint + direction * (step / distance);
                if (!area.TrySampleSurface(next, out next, out var nextHabitat) ||
                    Mathf.Abs(next.y - surfacePoint.y) > area.maxStepHeight
                    || !area.IsSegmentSafe(surfacePoint, next) || BlockedByMovement(next))
                { blocked = true; break; }

                if (area.TryNativeWireContact(this, next))
                {
                    // Native 0x02111884 branches return before candidate position commit.
                    DistanceTravelled += travelledThisFrame;
                    IsMoving = travelledThisFrame > .00001f;
                    SetAnimation(IsMoving); ApplyPosition(dt); return;
                }
                travelledThisFrame += step;
                budget -= step;
                surfacePoint = next;
                if (CurrentHabitat != nextHabitat) SurfaceTransitions++;
                CurrentHabitat = nextHabitat;
                if (step >= distance - .0001f) waypoint++;
            }
            DistanceTravelled += travelledThisFrame;
            if (seekingRefuge && !wireResponseActive && AtRefuge()) { ApplyPosition(dt); EnterHidden(); return; }
            IsMoving = travelledThisFrame > .00001f;
            stationaryTime = IsMoving ? 0 : stationaryTime + dt;
            if (blocked)
            {
                currentSpeed = 0;
                blockedTime += dt;
                if (blockedTime >= (blockingAnimal != null ? .15f : .6f)) RecoverNavigation();
            }
            else
            {
                blockedTime = 0;
                if (waypoint >= route.Count)
                {
                    CompletedTrips++;
                    wireResponseActive = false;
                    wait = IsYielding ? .8f : 0;
                    idleDecisionCarry = 0;
                    if (roamingCompanion == null) { roamingMode = NdsRoamingMode.Walk; hasRoamingDestination = false; }
                    currentSpeed = 0;
                }
            }
            bool keepWalking = IsMoving || (wait <= 0 && waypoint < route.Count && stationaryTime < .15f);
            SetAnimation(keepWalking); ApplyPosition(dt);
            }
            finally
            {
                // Original parent210EDFC: inner FSM transition/new-state update,
                // then inner211097C poison/HP/hunger, then parent210F288 timers.
                // Hidden state skips the inner/common update entirely.
                if (!IsHidden) AdvanceNativeCommon(elapsed);
                TickNativeParentCounters();
                nativeMovementEnteredThisTick = false;
            }
        }
        void TickNativeParentCounters()
        {
            if (nativeShotStopped && nativeShotTicksRemaining > 0) nativeShotTicksRemaining--;
            if (nativeReadyTransition && nativeReadyTicks > 0) nativeReadyTicks--;
            if (nativeSparkShocked && sparkShockTicks > 0) sparkShockTicks--;
            if (nativeTouchReacting)
            { touchReaction.AdvanceCommonTick(); ApplyTouchReactionPosition(); }
        }
        internal void EnterNativeReadyTransition() => EnterNativeRopeRecovery(11);
        void EnterNativeRopeRecovery(int savedState)
        {
            if (nativeReadyTransition || captureTarget == null || captureTarget.IsCollected) return;
            nativeSavedState = savedState;
            IsCaptureAttemptActive = seekingRefuge = false;
            ClearNativeMovementReaction(); ResetRoute(); StopFieldMovement();
            nativeReadyTransition = true; nativeReadyTicks = 15;
            ropeRecoil.Begin(ToBombQ12(surfacePoint.x), ToBombQ12(surfacePoint.z),
                nativeStoredRecoveryXQ12, nativeStoredRecoveryYQ12);
        }
        void TickNativeRopeRecovery(float elapsed)
        {
            ropeRecoil.Step(BombCandidateBlocked);
            Vector3 next = FromBombPlane(ropeRecoil.XQ12, ropeRecoil.YQ12);
            if (area.TrySampleSurface(next, out var sampled, out var nextHabitat))
            {
                next = sampled;
                if (CurrentHabitat != nextHabitat) SurfaceTransitions++;
                CurrentHabitat = nextHabitat;
            }
            float distance = Mathf.Sqrt(HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, next));
            surfacePoint = next; DistanceTravelled += distance; IsMoving = distance > .000001f;
            SetAnimation(false); ApplyPosition(elapsed);
        }
        void CompleteNativeRopeRecovery()
        {
            nativeReadyTransition = false; ropeRecoil.Clear();
            if (nativeSavedState == 11) captureTarget?.EnterNativeReadyState();
            else if (nativeSavedState == 8)
            { BeginCaptureAttempt(); captureStateEnteredInDispatch = true; }
            else
            { IsCaptureAttemptActive = seekingRefuge = false; ResetRoute(); nativeIdleEnteredThisTick = true; }
        }
        internal bool QueueNativeRopeRelease()
            => QueueNativeActorEvent(18, () =>
            {
                if (NativeInteractionState != 8 || captureTarget == null) return;
                EnterNativeRopeRecovery(captureTarget.Hp <= 0 ? 11 : 8);
            });
        internal bool QueueNativeRopeBreak(System.Action clearMark)
            => QueueNativeActorEvent(20, () =>
            {
                if (NativeInteractionState != 8 || captureTarget == null) return;
                int savedState = nativeSavedState;
                // Enter first so lifecycle mark cleanup cannot restart native8.
                EnterNativeRopeRecovery(savedState); clearMark?.Invoke();
            });

        bool ChooseRoamingState(float elapsed)
        {
            if (roamingCompanion != null) return true;
            idleDecisionCarry += elapsed * 60d;
            int ticks = (int)System.Math.Floor(idleDecisionCarry + 1e-7);
            idleDecisionCarry -= ticks;
            for (int tick = 0; tick < ticks; tick++)
            {
                if (!NdsRoamingRules.SelectDestination(RollNativeScaled(32767))) continue;
                int modeRoll = RollNativeScaled(32767);
                if (nativeLightAttached)
                {
                    if (!supportLightSourceActive || !InsideLightSourceRange())
                    {
                        // Native2D34..2DD0 clears only the light flag and keeps
                        // destination48/4C. It does not draw a replacement goal.
                        nativeLightAttached = false; wakingLightLure = false;
                        lightDestinationPending = false; fieldLure = 0;
                        roamingDestination = lurePoint; hasRoamingDestination = true;
                    }
                    else
                    {
                        wakingLightLure = true; fieldLure = 1;
                        SelectLightDestination();
                    }
                    SetRoamingMode(NdsRoamingRules.SelectMode(modeRoll, IsDrowsy, false));
                    lightFastDestination = IsFastWalking;
                    return true;
                }
                int kind = NdsRoamingRules.DestinationKind(RollNativeScaled(32767));
                hasRoamingDestination = false; roamingCompanion = null;
                if (kind == 1)
                {
                    // Native iterates actor slots, retains the last matching follow target,
                    // and ignores hidden/nonmatching attributes and distances >=96 pixels.
                    int attribute = captureTarget != null ? captureTarget.NativeAttribute : 0;
                    foreach (var other in area.Animals)
                    {
                        if (other == null || other == this || !other.isActiveAndEnabled || other.IsHidden || other.captureTarget == null ||
                            other.captureTarget.IsCollected || other.captureTarget.NativeAttribute != attribute ||
                            HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, other.surfacePoint) >= 96 * 96 * nativeWorldUnit * nativeWorldUnit) continue;
                        if (NdsRoamingRules.FollowCompanion(RollNativeScaled(32767)))
                        { roamingCompanion = other; companionTicks = RollNativeScaled(300); }
                        else
                        {
                            int x = RollNativeRaw(179), y = RollNativeRaw(179);
                            int dx = NdsRoamingRules.SignedJitter(x, RollNativeRaw(179));
                            int dy = NdsRoamingRules.SignedJitter(y, RollNativeRaw(179));
                            roamingDestination = other.surfacePoint + new Vector3(dx, 0, dy) * nativeWorldUnit;
                            hasRoamingDestination = true;
                        }
                    }
                    if (roamingCompanion != null)
                    { roamingDestination = CompanionApproachPoint(); hasRoamingDestination = true; companionReplan = 0; }
                }
                else
                {
                    NdsRoamingRules.DestinationOffset(RollNativeScaled(32767) % 360, kind == 0 ? 64 : 32, out float x, out float y);
                    roamingDestination = surfacePoint + new Vector3(x, 0, y) * nativeWorldUnit;
                    hasRoamingDestination = true;
                }
                SetRoamingMode(NdsRoamingRules.SelectMode(modeRoll, IsDrowsy, roamingCompanion != null));
                return hasRoamingDestination;
            }
            return false;
        }
        void UpdateRoamingCompanion(float elapsed)
        {
            if (roamingCompanion == null || IsCaptureAttemptActive || IsFieldLured) return;
            companionTicks -= elapsed * 60d;
            if (companionTicks <= 0 || !roamingCompanion.isActiveAndEnabled || roamingCompanion.IsHidden ||
                (roamingCompanion.captureTarget != null && roamingCompanion.captureTarget.IsCollected))
            { roamingCompanion = null; hasRoamingDestination = false; route.Clear(); waypoint = 0; return; }
            companionReplan -= elapsed;
            if (companionReplan > 0) return;
            companionReplan = .2; // 3D collision-safe path refresh; original steers towards its peer every tick.
            roamingDestination = CompanionApproachPoint();
            if (area.TryCreateRouteTo(surfacePoint, roamingDestination, route, this)) waypoint = 0;
        }
        Vector3 CompanionApproachPoint()
        {
            // Peer roots are occupied collision surfaces in 3D. Stop outside its body;
            // aiming directly at the peer would make every otherwise-safe route fail.
            Vector3 away = surfacePoint - roamingCompanion.surfacePoint; away.y = 0;
            float clearance = SeparationRadius + roamingCompanion.SeparationRadius + .17f;
            if (away.sqrMagnitude <= clearance * clearance) return surfacePoint;
            return roamingCompanion.surfacePoint + away.normalized * clearance;
        }
        void SetRoamingMode(NdsRoamingMode mode)
        {
            nativeMovementEnteredThisTick = true;
            roamingMode = mode;
            if (mode == NdsRoamingMode.FastWalk) fatigue.EnterFastWalk();
        }

        bool TryPlanRoute()
            => wireResponseActive ? area.TryCreateRouteTo(surfacePoint, wireResponseDestination, route, this)
                : decoyMovementOverride ? area.TryCreateRouteTo(surfacePoint, lurePoint, route, this)
                : seekingRefuge ? area.TryCreateRefugeRoute(surfacePoint, currentRefuge, route, this)
                : IsFieldLured ? area.TryCreateRouteTo(surfacePoint, lurePoint, route, this)
                : hasRoamingDestination ? area.TryCreateRouteTo(surfacePoint, roamingDestination, route, this)
                : area.TryCreateRoute(surfacePoint, random, route, this);

        void RecoverNavigation()
        {
            route.Clear(); waypoint = 0; currentSpeed = blockedTime = stationaryTime = 0;
            IsYielding = false;
            var other = blockingAnimal;
            if (other != null && TryResolveAnimalBlock(other)) return;
            if (TryPlanRoute()) { NavigationRecoveryCount++; wait = 0; return; }
            if (other == null || !other.isActiveAndEnabled || other.IsHidden)
            {
                other = null;
                float closest = float.PositiveInfinity;
                foreach (var candidate in area.Animals)
                {
                    if (candidate == null || candidate == this || !candidate.isActiveAndEnabled || candidate.IsHidden) continue;
                    float d = HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, candidate.transform.position);
                    float range = SeparationRadius + candidate.SeparationRadius + 2;
                    if (d < range * range && d < closest) { closest = d; other = candidate; }
                }
                if (other != null && TryResolveAnimalBlock(other)) return;
            }
            if (IsCaptureAttemptActive && FindEscapeRoute())
            { NavigationRecoveryCount++; return; }
            // A sleeping/exhausted animal or temporarily occupied HidePoint may not move.
            // Retain the escape goal and retry; do not switch to a long wandering rest.
            wait = .3f;
        }

        bool TryResolveAnimalBlock(HuntingWildlifeAgent other)
        {
            if (!other.isActiveAndEnabled || other.IsHidden || other.IsYielding) return false;
            // Give escape routes priority. Stable ordering breaks ties in head-on encounters.
            bool yieldFirst = IsCaptureAttemptActive != other.IsCaptureAttemptActive
                ? !IsCaptureAttemptActive : GetInstanceID() < other.GetInstanceID();
            if (yieldFirst && TryYieldTo(other)) return true;
            if (other.TryYieldTo(this)) { wait = .3f; return true; }
            return !yieldFirst && TryYieldTo(other);
        }

        bool CanYield => random != null && isActiveAndEnabled && !IsHidden && !IsSleeping && !IsImmobilized && !IsYielding
            && (captureTarget == null || (!captureTarget.IsReadyForCollection && !captureTarget.IsBeingDragged));

        bool TryYieldTo(HuntingWildlifeAgent other)
        {
            if (!CanYield || !area.TryGetYieldPoint(surfacePoint, this, other, out var detour)) return false;
            route.Clear(); route.Add(detour); waypoint = 0;
            wait = blockedTime = stationaryTime = currentSpeed = 0;
            tripSpeed = moveSpeed * (IsCaptureAttemptActive ? FleeSpeedMultiplier : 1);
            IsYielding = true; NavigationRecoveryCount++;
            return true;
        }
        internal void ApplyNativeWireResponse(Vector3 destination)
        {
            int previousState = NativeInteractionState;
            bool enterFast = (captureTarget == null || captureTarget.Hp > 0) && previousState != 8;
            if (enterFast) ClearNativeMovementReaction();
            float magnitude = destination.sqrMagnitude;
            if (IsHidden || float.IsNaN(magnitude) || float.IsInfinity(magnitude)) return;
            // Original normal wire sets current position + normalized repulsion*32,
            // never the position itself. State8 and HP0 retain their existing state.
            wireResponseDestination = destination;
            wireResponseActive = enterFast || previousState == 2 || previousState == 3 || previousState == 8;
            if (previousState == 7 && !enterFast)
            { retreatDestinationX = ToBombQ12(destination.x); retreatDestinationY = ToBombQ12(destination.z); }
            route.Clear(); waypoint = 0; wait = 0; idleDecisionCarry = 0;
            blockedTime = stationaryTime = 0; IsYielding = false; blockingAnimal = null;
            if (captureTarget == null || captureTarget.Hp > 0)
            {
                if (!IsCaptureAttemptActive) SetRoamingMode(NdsRoamingMode.FastWalk);
                tripSpeed = moveSpeed * (IsCaptureAttemptActive ? FleeSpeedMultiplier : 2f);
            }
        }
        internal void ApplyNativeWireIdle()
        {
            if (IsHidden || (captureTarget != null && captureTarget.Hp <= 0)) return;
            ClearNativeMovementReaction();
            // Resistance3 returns to native idle immediately, while retaining any
            // attached rope mark. The colliding movement proposal is still rejected.
            IsCaptureAttemptActive = false; seekingRefuge = false;
            ResetRoute(); StopFieldMovement();
            if (IsLightLured) { lightDestinationPending = true; lightRestTicks = 0; }
        }

        internal bool QueueNativeRopePull(Vector3 requested, float dt)
        {
            if (float.IsNaN(requested.sqrMagnitude) || float.IsInfinity(requested.sqrMagnitude) || !PositiveFinite(dt)) return false;
            return QueueNativeActorEvent(17, () =>
            {
                int state = NativeInteractionState;
                if (state == 8 || state == 11) ApplyRopePull(requested, dt);
                else if (state == 1 || state == 13 || state == 14 || state == 17 || state == 18 || state == 19)
                    EnterNativeTouchReaction();
            });
        }
        public bool ApplyRopePull(Vector3 requested, float dt)
        {
            if (captureTarget == null || !captureTarget.IsBound || !captureTarget.IsBeingDragged
                || IsHidden || IsNativeBombReacting || IsNativeTouchReacting || IsNativeRetreating || !isActiveAndEnabled || dt <= 0 || Time.timeScale <= 0) return false;
            int inputState = NativeInteractionState;
            if (inputState != 8 && inputState != 11)
            { QueueNativeRopeReaction(17); return false; }
            IsMoving = false;
            if (area.TrySampleSurface(requested, out var next, out var nextHabitat)
                && Mathf.Abs(next.y - surfacePoint.y) <= area.maxStepHeight
                && area.IsSegmentSafe(surfacePoint, next) && !BlockedByMovement(next))
            {
                if (area.TryNativeWireContact(this, next)) return false;
                var direction = next - surfacePoint; direction.y = 0;
                float distance = direction.magnitude;
                if (distance > .00001f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(direction), turnSpeed * dt);
                    surfacePoint = next;
                    if (CurrentHabitat != nextHabitat) SurfaceTransitions++;
                    CurrentHabitat = nextHabitat;
                    DistanceTravelled += distance; IsMoving = true;
                    tripSpeed = currentSpeed = distance / dt;
                }
            }
            if (!IsMoving) currentSpeed = 0;
            route.Clear(); waypoint = 0; wait = blockedTime = stationaryTime = 0;
            IsYielding = false; blockingAnimal = null;
            SetAnimation(IsMoving); ApplyPosition(dt);
            return IsMoving;
        }
        public void ResumeAfterRopePull()
        {
            if (!Application.isPlaying || random == null || !isActiveAndEnabled || IsHidden
                || (NativeInteractionState != 8 && NativeInteractionState != 11)) return;
            CancelGunFollowup();
            ResetRoute();
            if (IsCaptureAttemptActive && captureTarget != null && captureTarget.CanReceiveFieldEffects)
            { seekingRefuge = false; FindEscapeRoute(); refugeRetry = 1; }
        }
        void UpdateSleepState(bool immediate)
        {
            bool shouldSleep = fatigue != null && fatigue.IsResting && !IsHidden;
            if (shouldSleep == IsSleeping) return;
            IsSleeping = shouldSleep;
            if (shouldSleep) seekingRefuge = false;
            IsMoving = false;
            currentSpeed = blockedTime = stationaryTime = 0;
            IsYielding = false; blockingAnimal = null;
            route.Clear();
            waypoint = 0;
            // Allow the wake-up blend to finish before choosing a fresh route.
            wait = shouldSleep ? 0 : .45f;
            currentAnimation = shouldSleep ? Sleep : IsSwimming ? Swim : Idle;
            if (animator != null)
            {
                animator.SetFloat(BodySpeed, IsSwimming ? .4f : .8f);
                if (immediate) animator.Play(currentAnimation, 0, 0);
                else animator.CrossFadeInFixedTime(currentAnimation, .35f, 0, 0);
                if (animator.layerCount > 1)
                {
                    int eyes = shouldSleep ? SleepEyes : Blink;
                    if (immediate) animator.Play(eyes, 1, 0);
                    else animator.CrossFadeInFixedTime(eyes, .25f, 1, 0);
                }
            }
            Debug.Log("[Wildlife][Sleep] " + (string.IsNullOrEmpty(animalId) ? name : animalId)
                + " | " + (shouldSleep ? "Sleeping" : "Awake")
                + " | Fatigue=" + FatigueTicks + "/" + FatigueMaximumTicks
                + " | RestTicks=" + RestTicksRemaining + " | Position=" + transform.position.ToString("F2"), this);
        }

        internal bool ApplyShotStop(float seconds)
        {
            // Native event46 is ignored by shock state14 and capture-trap state16.
            if (!CanAcceptFieldEffect(seconds) || IsFieldShocked || IsNativeBombReacting || IsNativeTouchReacting || IsNativeRetreating || trapApproaching) return false;
            if (!IsShotStopped) nativeShotAccumulatedTicks = 0;
            int addedTicks = Mathf.RoundToInt(seconds * 60f);
            // actor+0x1B4 is an accumulated setting, not the remaining timer.
            // Re-entering state9 resets parent+0x11C to that complete setting.
            nativeShotAccumulatedTicks = Mathf.Min(900, nativeShotAccumulatedTicks + addedTicks);
            nativeShotTicksRemaining = nativeShotAccumulatedTicks; nativeShotStopped = true;
            // The shared actor tick phase is independent of the restarted shot timer.
            nativeEating = false;
            ClearFieldLure(); InterruptNaturalRest();
            IsCaptureAttemptActive = false; seekingRefuge = false;
            fieldSleep = 0;
            ResetRoute(); StopFieldMovement();
            return true;
        }

        internal void ClearShotStop()
        {
            nativeShotTicksRemaining = nativeShotAccumulatedTicks = 0; nativeShotStopped = false;
        }

        internal bool ApplyNativeGunSleep()
        {
            if (!CanAcceptFieldEffect(1) || fatigue == null) return false;
            ClearNativeMovementReaction(); InterruptNaturalRest();
            fatigue.ApplySleepAmmunition();
            pendingGunReturnToIdle = true;
            if (!IsShotStopped) TickGunFollowup(0);
            return true;
        }
        internal bool ApplyNativeGunStun()
        {
            if (!CanAcceptFieldEffect(1)) return false;
            ClearNativeMovementReaction(); InterruptNaturalRest();
            pendingNativeStunRoll = true; pendingGunReturnToIdle = true;
            if (!IsShotStopped) { TickGunFollowup(0); return IsFieldStunned; }
            return true;
        }
        internal bool ApplyNativeGunStun(float seconds)
        {
            if (!CanAcceptFieldEffect(seconds)) return false;
            ClearNativeMovementReaction(); InterruptNaturalRest();
            pendingGunStun = seconds;
            pendingGunReturnToIdle = true;
            if (!IsShotStopped)
            {
                TickGunFollowup(0);
                return IsFieldStunned;
            }
            return true;
        }
        internal void CancelNativeGunOutcome()
        {
            CancelGunFollowup(); ClearNativeMovementReaction(); LeaveNativeReadyForFieldTransition(); fieldStun = 0; bombFollowupStun = false; ReleaseNativeWireHold(); area?.ReleaseNativeMagnetHold(this);
        }
        internal void ScheduleNativeGunReturnToIdle() => pendingGunReturnToIdle = true;
        internal void ScheduleNativeGunFastWalk()
        {
            // 0x02111D40..1DB4: replace the follow-up and select its destination now.
            pendingGunReturnToIdle = pendingGunFastWalk = true;
            pendingGunDestination = surfacePoint + new Vector3(
                RollNativeScaled(32767) % 256 - 128, 0,
                RollNativeScaled(32767) % 256 - 128) * nativeWorldUnit;
        }

        internal void ClampNativeRestReactionFatigue() => fatigue?.ApplySleepingDisturbance();
        void InterruptNaturalRest(bool clampFatigue = true)
        {
            fatigue?.InterruptRest(true, clampFatigue);
            UpdateSleepState(false);
        }
        void CancelGunFollowup()
        {
            pendingGunStun = 0; pendingNativeStunRoll = false;
            pendingGunReturnToIdle = pendingGunFastWalk = false;
        }
        internal bool QueueNativeActorEvent(int eventCode, System.Action apply)
        {
            // Native event slot 0x02043424: greater code replaces; same code keeps
            // its first payload. Actor spatial/state eligibility is tested later.
            if (apply == null || eventCode < 0 || !isActiveAndEnabled
                || (captureTarget != null && captureTarget.IsCollected)
                || (pendingNativeActorEvent != null && eventCode <= pendingNativeActorEventCode)) return false;
            pendingNativeActorEventCode = eventCode; pendingNativeActorEvent = apply;
            return true;
        }
        internal void ClearNativeActorEvent()
        {
            pendingNativeActorEventCode = -1; pendingNativeActorEvent = null;
        }
        void TickGunFollowup(float elapsed)
        {
            nativeActorEventCarry += elapsed * 60d;
            int ticks = (int)System.Math.Floor(nativeActorEventCarry + 1e-7);
            nativeActorEventCarry = System.Math.Max(0, nativeActorEventCarry - ticks);
            if (ticks == 0)
            {
                // Direct status APIs may enter a follow-up without a shot stop;
                // queued actor events still wait for an actual native tick.
                if (!IsShotStopped) ResolveGunFollowup(0);
                return;
            }
            for (int tick = 0; tick < ticks; tick++)
            {
                var pending = pendingNativeActorEvent;
                int eventCode = pendingNativeActorEventCode;
                ClearNativeActorEvent();
                //17 has no54/56 query, including the update where its counter is1.
                if (IsFieldStunned && (eventCode == 54 || eventCode == 56)) pending = null;
                if (nativeFoodExitedBeforeEvents)
                { nativeFoodExitedBeforeEvents = false; nativeIdleEnteredThisTick = true; continue; }
                if (nativeSparkShocked)
                {
                    if (sparkShockTicks == 0)
                    { nativeSparkShocked = false; ApplyNativeBombStun(); continue; }
                    if (captureTarget != null && captureTarget.Hp <= 0)
                    { nativeSparkShocked = false; sparkShockTicks = 0; EnterNativeReadyTransition(); continue; }
                }
                if (NativeInteractionState == 8 && captureTarget != null)
                {
                    // Original8: new35 mark, then19/brace,17 drag flag,18/20,
                    // HP0, and only then gun/field transitions. Movement17 belongs
                    // to Update8 and is skipped if this transition selects10.
                    if (eventCode == 35 && !captureTarget.IsBound)
                    { pending?.Invoke(); if (IsNativeTouchReacting) continue; }
                    captureTarget.TickRopeResistance(eventCode == 19);
                    captureTarget.SetNativeRopeDragging(eventCode == 17);
                    if (eventCode == 18 || eventCode == 20)
                    { pending?.Invoke(); if (nativeReadyTransition) continue; }
                    if (captureTarget.Hp <= 0) { EnterNativeReadyTransition(); continue; }
                }
                if (IsNativeBombReacting)
                {
                    // State15 checks only53 before its phase transition. Accepted53
                    // re-enters, preserving airborne height, without executing phase0
                    // again on that same update. Other events are consumed and ignored.
                    int revision = bombReactionRevision;
                    if (eventCode == 53) pending?.Invoke();
                    if (revision == bombReactionRevision) StepNativeBombReaction();
                    continue;
                }
                if (IsNativeTouchReacting)
                {
                    if (!touchReaction.IsActive)
                    {
                        nativeTouchReacting = false;
                        // State6 expiry wins over the consumed event slot. The new
                        // state8 update still runs in this same native update.
                        BeginCaptureAttempt(); captureStateEnteredInDispatch = true;
                    }
                    else if (eventCode == 53 || eventCode == 55 || eventCode == 58)
                    { pending?.Invoke(); if (!IsShotStopped && !IsNativeBombReacting) ResolveGunFollowup(0); }
                    continue;
                }
                if (IsNativeRetreating)
                {
                    if (eventCode == 35 || eventCode == 53 || eventCode == 55 || eventCode == 58)
                    { pending?.Invoke(); if (!IsShotStopped && !IsNativeBombReacting) ResolveGunFollowup(0); }
                    continue;
                }
                if (nativeReadyTransition)
                {
                    if (nativeReadyTicks == 0)
                    { CompleteNativeRopeRecovery(); }
                    else if (eventCode == 53 || eventCode == 55 || eventCode == 58)
                    {
                        // A no-op callback (outside radius) must retain state10/timer.
                        pending?.Invoke();
                        if (!nativeReadyTransition && !IsNativeBombReacting) ResolveGunFollowup(0);
                    }
                    continue;
                }
                if (captureTarget != null && captureTarget.NativeReadyFlag)
                {
                    //17 sets the drag flag before53/58/55/HP-half queries; its
                    // forced motion runs only if the selected new state remains11.
                    captureTarget.SetNativeRopeDragging(eventCode == 17);
                    // 0x02114E78 -> 0x0210F888(parent,0) subtracts1 HP before
                    // testing recovery, even when collision later prevents motion.
                    if (eventCode == 17) captureTarget.ApplyNativeReadyPullDamage();
                    // Original state11 checks53/58/55 before its recovery exit.
                    if (eventCode == 53 || eventCode == 55 || eventCode == 58)
                    {
                        pending?.Invoke();
                        if (!captureTarget.NativeReadyFlag)
                        { if (!IsNativeBombReacting) ResolveGunFollowup(0); continue; }
                    }
                    // State11 transitions before this tick's common HP recovery.
                    // The flag belongs to state11 entry/exit, not the HP helper.
                    if (captureTarget.Hp >= 5 * Mathf.Floor(captureTarget.maxHp / 10))
                    { captureTarget.ExitNativeReadyState(); ResetRoute(); nativeIdleEnteredThisTick = true; }
                    else if (eventCode == 17) pending?.Invoke();
                    continue;
                }
                if (IsShotStopped && eventCode == 35)
                {
                    pending?.Invoke();
                    if (!IsShotStopped) continue;
                }
                bool expired = IsShotStopped && nativeShotTicksRemaining == 0;
                if (expired) ClearShotStop();
                // State9 handles timer expiry before event46/53/55/58. The event
                // slot is consumed even when that transition ignores its event.
                if (!expired && !(IsShotStopped && eventCode == 35)) pending?.Invoke();
                if (!IsShotStopped) ResolveGunFollowup((ticks - tick - 1) / 60f);
            }
        }
        void ResolveGunFollowup(float afterStop)
        {
            if (!pendingGunReturnToIdle) return;
            // A rope mark survives event46 and does not cancel its follow-up.
            if (captureTarget != null && (captureTarget.IsCollected || captureTarget.IsReadyForCollection || captureTarget.IsTrapHeld))
            { CancelGunFollowup(); return; }
            if (pendingNativeStunRoll)
            { pendingGunStun = 20 + RollNativeRaw(178) % 10; pendingNativeStunRoll = false; }
            if (pendingGunStun > 0)
            {
                fieldStun = Mathf.Max(0, pendingGunStun - afterStop); nativeStunRevision++;
                pendingGunStun = 0;
                StopFieldMovement();
            }
            if (fieldStun > 0) return;
            bool fastWalk = pendingGunFastWalk;
            pendingGunReturnToIdle = pendingGunFastWalk = false;
            IsCaptureAttemptActive = false;
            seekingRefuge = false;
            InterruptNaturalRest(false);
            ResetRoute();
            if (!fastWalk) nativeIdleEnteredThisTick = true;
            if (fastWalk)
            {
                SetRoamingMode(NdsRoamingMode.FastWalk);
                roamingDestination = pendingGunDestination;
                hasRoamingDestination = true;
                area.TryCreateRouteTo(surfacePoint, roamingDestination, route, this);
                waypoint = 0; tripSpeed = moveSpeed * 2f;
            }
        }

        internal bool QueueNativeDisturbance(Vector3 pointer, int strength)
        {
            if (float.IsNaN(pointer.sqrMagnitude) || float.IsInfinity(pointer.sqrMagnitude) || strength < 0 || strength > 2) return false;
            return QueueNativeActorEvent(16, () =>
            {
                if (!NdsTouchReaction.AcceptsDisturbance(NativeInteractionState)) return;
                if (IsSleeping) fatigue.ApplySleepingDisturbance();
                bool drowsy = IsDrowsy;
                int state = NdsTouchReaction.GetDisturbanceDestinationQ12(ToBombQ12(surfacePoint.x), ToBombQ12(surfacePoint.z),
                    Mathf.FloorToInt(pointer.x / nativeWorldUnit), Mathf.FloorToInt(pointer.z / nativeWorldUnit),
                    strength, drowsy, out int x, out int y);
                if (state < 0) return;
                ClearNativeMovementReaction();
                nativeEating = false; ClearFieldLure(); InterruptNaturalRest();
                IsCaptureAttemptActive = seekingRefuge = false;
                ResetRoute();
                if (state == 7)
                {
                    nativeRetreating = true; retreatDestinationX = x; retreatDestinationY = y; retreatTickCarry = 0;
                    tripSpeed = moveSpeed * 2;
                }
                else
                {
                    SetRoamingMode(state == 3 ? NdsRoamingMode.FastWalk : NdsRoamingMode.Walk);
                    roamingDestination = FromBombPlane(x, y); hasRoamingDestination = true;
                    area.TryCreateRouteTo(surfacePoint, roamingDestination, route, this);
                    tripSpeed = moveSpeed * (state == 3 ? 2 : 1);
                }
            });
        }
        internal bool QueueNativeEnclosure(System.Action mark)
        {
            if (mark == null) return false;
            return QueueNativeActorEvent(35, () =>
            {
                if (!NdsTouchReaction.AcceptsMark(NativeInteractionState)
                    || (NativeInteractionState == 8 && captureTarget != null && captureTarget.IsBound)) return;
                applyingNativeMark = true;
                try { mark(); } finally { applyingNativeMark = false; }
                if (captureTarget != null && !captureTarget.IsBound) return;
                EnterNativeTouchReaction();
            });
        }
        void EnterNativeTouchReaction()
        {
            ClearShotStop(); CancelNativeGunOutcome();
            nativeEating = false; fieldSleep = 0; sparkShockTicks = 0; nativeSparkShocked = false;
            ClearFieldLure(); InterruptNaturalRest(false); // Native35 preserves the existing fatigue value.
            nativeRetreating = false; retreatTickCarry = 0;
            IsCaptureAttemptActive = seekingRefuge = false;
            ResetRoute(); StopFieldMovement();
            nativeSavedState = 8;
            touchReaction.Begin(8); nativeTouchReacting = true; ApplyTouchReactionPosition();
        }
        internal bool QueueNativeRopeResistance(bool resisting) => QueueNativeRopeReaction(resisting ? 19 : 37);
        internal bool QueueNativeRopeReaction(int eventCode)
        {
            if (eventCode != 17 && eventCode != 19 && eventCode != 37) return false;
            return QueueNativeActorEvent(eventCode, () =>
            {
                int state = NativeInteractionState;
                if (state == 1 || state == 13 || state == 14 || state == 17 || state == 18 || state == 19)
                    EnterNativeTouchReaction();
            });
        }
        internal void FinishNativeFoodBeforeEvents()
        {
            nativeFoodExitedBeforeEvents = true; nativeEating = false;
            ClearFieldLure(); IsCaptureAttemptActive = seekingRefuge = false;
            ResetRoute(); StopFieldMovement();
        }
        void ApplyTouchReactionPosition()
        {
            displayedHeight = TargetHeight();
            transform.position = new Vector3(surfacePoint.x, displayedHeight + touchReaction.HeightQ12 / 4096f * nativeWorldUnit, surfacePoint.z);
        }
        void ClearNativeMovementReaction()
        {
            touchReaction.Clear(); nativeTouchReacting = nativeRetreating = false; retreatTickCarry = 0;
        }
        void TickNativeRetreat(float elapsed)
        {
            retreatTickCarry += elapsed * 60d;
            int ticks = (int)System.Math.Floor(retreatTickCarry + 1e-7);
            retreatTickCarry = System.Math.Max(0, retreatTickCarry - ticks);
            bool moved = false;
            for (int i = 0; i < ticks && nativeRetreating; i++)
            {
                int x = ToBombQ12(surfacePoint.x), y = ToBombQ12(surfacePoint.z);
                if (NdsTouchReaction.ReachedDestinationQ12(x, y, retreatDestinationX, retreatDestinationY))
                {
                    nativeRetreating = false; ResetRoute(); StopFieldMovement();
                    fatigue.Step(NdsFatigueActivity.Idle, fullness >= FullnessByStage[FoodStage], fatigueRoll);
                    break;
                }
                // Native state7 updates fatigue once and uses movement mode1:
                // species speed*2; the normal-walk poison/drowsiness divisor is absent.
                fatigue.Step(NdsFatigueActivity.Flee, fullness >= FullnessByStage[FoodStage], fatigueRoll);
                NdsTouchReaction.NormalizeDirectionQ12(unchecked(retreatDestinationX - x), unchecked(retreatDestinationY - y), out int nx, out int ny);
                int speed = Mathf.RoundToInt(moveSpeed / nativeWorldUnit / 60f * 4096f);
                NdsTouchReaction.ScaleRetreatStepQ12(nx, ny, speed, captureTarget != null && captureTarget.RopeFleeSpeedMultiplier < 1, out int dx, out int dy);
                Vector3 next = FromBombPlane(unchecked(x + dx), unchecked(y + dy));
                if (!area.TrySampleSurface(next, out next, out var nextHabitat)
                    || Mathf.Abs(next.y - surfacePoint.y) > area.maxStepHeight
                    || !area.IsSegmentSafe(surfacePoint, next) || BlockedByMovement(next)) continue;
                if (area.TryNativeWireContact(this, next)) break;
                Vector3 direction = next - surfacePoint; direction.y = 0;
                float distance = direction.magnitude;
                if (distance > .000001f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), turnSpeed / 60f);
                    DistanceTravelled += distance; moved = true;
                }
                surfacePoint = next;
                if (CurrentHabitat != nextHabitat) SurfaceTransitions++;
                CurrentHabitat = nextHabitat;
            }
            IsMoving = moved; SetAnimation(moved); ApplyPosition(elapsed);
        }
        void LeaveNativeReadyForFieldTransition()
        {
            nativeReadyTransition = false; nativeReadyTicks = 0; ropeRecoil.Clear();
            if (captureTarget != null && captureTarget.NativeReadyFlag) captureTarget.ExitNativeReadyState();
        }
        internal bool ApplyNativeBombSleep()
        {
            if (fatigue == null || captureTarget == null || captureTarget.IsCollected) return false;
            LeaveNativeReadyForFieldTransition(); ClearNativeMovementReaction(); InterruptNaturalRest(); fatigue.ApplySleepAmmunition();
            IsCaptureAttemptActive = seekingRefuge = false; ResetRoute(); return true;
        }
        internal bool ApplyNativeBombStun()
        {
            if (captureTarget == null || captureTarget.IsCollected) return false;
            LeaveNativeReadyForFieldTransition(); ClearNativeMovementReaction(); InterruptNaturalRest();
            fieldStun = 20 + RollNativeRaw(178) % 10; nativeStunRevision++; bombFollowupStun = true;
            IsCaptureAttemptActive = seekingRefuge = false; ResetRoute(); StopFieldMovement(); return true;
        }
        internal bool ApplyNativeBombBlind(float seconds)
        {
            if (!PositiveFinite(seconds) || captureTarget == null || captureTarget.IsCollected || IsFieldBlinded) return false;
            LeaveNativeReadyForFieldTransition(); ClearNativeMovementReaction(); fieldBlind = seconds; return true;
        }

        internal bool BeginNativeBombReaction(Vector3 origin, System.Action onCompleted)
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || area == null || random == null || !isActiveAndEnabled || IsHidden
                || float.IsNaN(origin.sqrMagnitude) || float.IsInfinity(origin.sqrMagnitude)
                || (captureTarget != null && (captureTarget.IsCollected || captureTarget.IsTrapHeld || captureTarget.IsTrapApproaching))) return false;
            ClearNativeMovementReaction();
            int resistance = captureTarget != null ? captureTarget.GetGearResistanceClass(2) : 1;
            int height = IsNativeBombReacting ? bombReaction.HeightQ12 : 0;
            ClearShotStop(); CancelNativeGunOutcome();
            nativeEating = false; sparkShockTicks = 0; nativeSparkShocked = false;
            ClearFieldLure(); InterruptNaturalRest();
            IsCaptureAttemptActive = false; seekingRefuge = false;
            ResetRoute(); StopFieldMovement();
            bombReaction.Begin(ToBombQ12(surfacePoint.x), ToBombQ12(surfacePoint.z),
                ToBombQ12(origin.x), ToBombQ12(origin.z), resistance, height);
            bombReactionCompleted = onCompleted;
            unchecked { bombReactionRevision++; }
            ApplyBombReactionPosition();
            return true;
        }
        int ToBombQ12(float value) => Mathf.RoundToInt(value / nativeWorldUnit * 4096f);
        Vector3 FromBombPlane(int x, int y) => new Vector3(x / 4096f * nativeWorldUnit, surfacePoint.y, y / 4096f * nativeWorldUnit);
        bool BombCandidateBlocked(int x, int y)
        {
            Vector3 candidate = FromBombPlane(x, y);
            return !area.TrySampleSurface(candidate, out var sampled, out _)
                || Mathf.Abs(sampled.y - surfacePoint.y) > area.maxStepHeight
                || !area.IsSegmentSafe(surfacePoint, sampled) || BlockedByMovement(sampled);
        }
        void StepNativeBombReaction()
        {
            bool completed = bombReaction.Step(BombCandidateBlocked);
            Vector3 next = FromBombPlane(bombReaction.XQ12, bombReaction.YQ12);
            if (area.TrySampleSurface(next, out var sampled, out var habitatAtPoint))
            {
                next = sampled;
                if (CurrentHabitat != habitatAtPoint) SurfaceTransitions++;
                CurrentHabitat = habitatAtPoint;
            }
            DistanceTravelled += Mathf.Sqrt(HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, next));
            surfacePoint = next;
            ApplyBombReactionPosition();
            if (!completed) return;
            var callback = bombReactionCompleted; bombReactionCompleted = null;
            ResetRoute(); StopFieldMovement(); nativeIdleEnteredThisTick = true;
            callback?.Invoke();
        }
        void ApplyBombReactionPosition()
        {
            displayedHeight = TargetHeight();
            float elevation = IsNativeBombReacting ? bombReaction.HeightQ12 / 4096f * nativeWorldUnit : 0;
            transform.position = new Vector3(surfacePoint.x, displayedHeight + elevation, surfacePoint.z);
        }
        void ClearNativeBombReaction()
        {
            bombReaction.Clear(); bombReactionCompleted = null;
        }

        internal bool ApplyNativeSparkShock()
        {
            if (!StartFieldCaptureAttempt(.5f)) return false;
            InterruptNaturalRest(); ClearFieldLure(); CancelGunFollowup();
            sparkShockTicks = 30; nativeSparkShocked = true;
            StopFieldMovement(); return true;
        }
        internal bool RefreshNativeWireHold(float seconds)
        {
            if (!StartFieldCaptureAttempt(seconds)) return false;
            fieldHold = seconds; StopFieldMovement(); return true;
        }
        internal void ReleaseNativeWireHold() => fieldHold = 0;

        public bool ApplyFieldSleep(float seconds) => ApplyFieldStop(ref fieldSleep, seconds);
        public bool ApplyFieldStun(float seconds)
        { bool accepted = ApplyFieldStop(ref fieldStun, seconds); if (accepted) nativeStunRevision++; return accepted; }
        public bool ApplyFieldHold(float seconds) => ApplyFieldStop(ref fieldHold, seconds);
        internal bool ApplyFieldBlind(float seconds)
        {
            if (!CanAcceptFieldEffect(seconds) || IsFieldBlinded) return false;
            ClearNativeMovementReaction(); fieldBlind = seconds;
            return true;
        }
        internal void BeginCaptureTrapApproach(Vector3 center)
        {
            nativeEating = false;
            ClearFieldLure(); InterruptNaturalRest(); CancelGunFollowup(); ClearShotStop();
            ResetRoute(); seekingRefuge = false; IsCaptureAttemptActive = false;
            trapApproaching = true; trapCenter = center; trapTickCarry = 0;
            area.TryCreateRouteTo(surfacePoint, trapCenter, route, this);
        }
        internal void CancelCaptureTrapApproach()
        {
            trapApproaching = false; trapTickCarry = 0;
            ResetRoute(); StopFieldMovement();
        }
        void TickCaptureTrapApproach(float elapsed)
        {
            if (captureTarget == null || captureTarget.IsCollected)
            { CancelCaptureTrapApproach(); return; }
            trapTickCarry += elapsed * 60d;
            int ticks = (int)System.Math.Floor(trapTickCarry + 1e-7); trapTickCarry -= ticks;
            IsMoving = false;
            for (int tick = 0; tick < ticks; tick++)
            {
                if (waypoint >= route.Count)
                { area.TryCreateRouteTo(surfacePoint, trapCenter, route, this); waypoint = 0; }
                float budget = nativeWorldUnit; // state16: normalizedQ12 vector, exactly1 pixel per update.
                while (waypoint < route.Count && budget > .000001f)
                {
                    Vector3 direction = route[waypoint] - surfacePoint; direction.y = 0;
                    float distance = direction.magnitude;
                    if (distance < .000001f) { waypoint++; continue; }
                    float step = Mathf.Min(distance, budget);
                    Vector3 next = surfacePoint + direction * (step / distance);
                    if (!area.TrySampleSurface(next, out next, out var nextHabitat) ||
                        !area.IsSegmentSafe(surfacePoint, next) || BlockedByMovement(next)) break;
                    if (CurrentHabitat != nextHabitat) SurfaceTransitions++;
                    CurrentHabitat = nextHabitat; surfacePoint = next;
                    DistanceTravelled += step; budget -= step; IsMoving = true;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), turnSpeed / 60f);
                    if (step >= distance - .000001f) waypoint++;
                }
                if (HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, trapCenter) < 4 * nativeWorldUnit * nativeWorldUnit)
                {
                    trapApproaching = false; trapTickCarry = 0; route.Clear(); waypoint = 0;
                    IsMoving = false; currentSpeed = 0;
                    captureTarget.CompleteCaptureTrapApproach(); break;
                }
            }
            tripSpeed = nativeWorldUnit * 60;
            SetAnimation(IsMoving); ApplyPosition(elapsed);
        }

        internal void StopForCaptureTrap()
        {
            ClearFieldLure();
            InterruptNaturalRest();
            CancelGunFollowup();
            StopFieldMovement();
        }

        bool ApplyFieldStop(ref float remaining, float seconds)
        {
            if (!StartFieldCaptureAttempt(seconds)) return false;
            remaining = Mathf.Max(remaining, seconds);
            StopFieldMovement();
            return true;
        }

        void StopFieldMovement()
        {
            IsMoving = false;
            currentSpeed = 0;
            SetAnimation(false);
        }

        internal int RollGearEffect(int upperExclusive) => gearRandom.Next(upperExclusive);
        int RollFatigue() => RollNativeScaled(20);

        internal void SetNativeEating(bool active)
        {
            nativeEating = active;
            if (active) StopFieldMovement();
            else { ClearFieldLure(); ResetRoute(); }
        }

        internal int EatHuntingFood(int availablePortions = int.MaxValue)
        {
            int bite = Mathf.Max(0, Mathf.Min(availablePortions, FoodBiteSize));
            fullness += bite; // Native food state permits the final bite to exceed maximum fullness.
            if (availablePortions > FoodBiteSize) fatigue?.AddEatingFatigue();
            if (fullness >= FullnessByStage[FoodStage]) { wantsHuntingFood = false; ClearFieldLure(); }
            return bite;
        }

        internal void TickHuntingFoodDecision(float seconds, bool anyFoodAvailable)
        {
            if (NativeInteractionState != 1) return; // Original idle1 owns the61-tick food decision.
            if (IsHidden || IsCaptureAttemptActive || IsImmobilized || IsSleeping || nativeEating || lightRestTicks > 0 || trapApproaching ||
                IsMoving || waypoint < route.Count || (captureTarget != null && (captureTarget.IsCollected || captureTarget.IsReadyForCollection))) return;
            if (fullness > FullnessByStage[FoodStage] / 2) wantsHuntingFood = false;
            foodDecisionCarry += Mathf.Max(0, seconds) * 60d;
            int ticks = (int)System.Math.Floor(foodDecisionCarry + 1e-7);
            foodDecisionCarry -= ticks;
            for (int i = 0; i < ticks; i++)
            {
                if (++foodDecisionTicks <= 60) continue;
                foodDecisionTicks = 0;
                if (!anyFoodAvailable || fullness > FullnessByStage[FoodStage] / 2) continue;
                int resistance = captureTarget != null ? captureTarget.GetGearResistanceClass(4) : 1;
                int chance = resistance >= 3 ? 0 : resistance == 2 ? 50 : 90;
                // 0x021129A8..2A54: failures retain the previous interest flag.
                if (RollNativeRaw(178) % 100 < chance) wantsHuntingFood = true;
            }
        }

        bool SetNativeFoodApproach(Vector3 source, float seconds)
        {
            if (!CanAcceptFieldEffect(seconds) || IsCaptureAttemptActive || IsImmobilized || IsSleeping
                || !area.TrySampleSurface(source, out source, out _)) return false;
            bool changed = !followingFood || HuntingWildlifeArea.HorizontalDistanceSquared(foodApproachPoint, source)
                >= LureReplanDistance * LureReplanDistance;
            followingFood = true; nativeFoodSourceActive = true; foodApproachPoint = source;
            fieldLure = Mathf.Max(fieldLure, seconds); wakingLightLure = false;
            lightDestinationPending = false; lightRestTicks = 0;
            if (changed)
            {
                lurePoint = source; ResetRoute();
                SetRoamingMode(NdsRoamingRules.FoodMode(fullness, FullnessByStage[FoodStage]));
            }
            return true;
        }
        internal void ContinueEatingHuntingFood(Vector3 source, float seconds)
            => SetNativeFoodApproach(source, seconds);

        internal void FollowHuntingFood(Vector3 source, float seconds)
        {
            if (wantsHuntingFood && NativeInteractionState == 1) SetNativeFoodApproach(source, seconds);
        }

        void TickHunger(float elapsed)
        {
            hungerElapsed += elapsed;
            var interval = NdsRopeRules.CaptureRecoveryInterval;
            double ticks = System.Math.Floor(hungerElapsed / interval);
            if (ticks < 1) return;
            hungerElapsed -= ticks * interval;
            fullness = (int)System.Math.Max(0, fullness - ticks);
        }

        public bool EatPoisonMeat()
        {
            if (captureTarget == null || poison.DelayTicks > 0 || !CanAcceptFieldEffect(4)) return false;
            int resistance = captureTarget.GetGearResistanceClass(9);
            if (RollNativeRaw(179) % 100 >= (resistance >= 3 ? 0 : resistance == 2 ? 50 : 100)) return false;
            return poison.Schedule(); // Existing active poison continues during a new pending delay.
        }

        // Native paralysis meat waits 120 ticks before a 20..29 second stun.
        // Food/fullness consumption is owned by the field item, as with poison meat.
        public bool EatParalysisMeat()
        {
            if (captureTarget == null || pendingFoodStun > 0 || !CanAcceptFieldEffect(2)) return false;
            int resistance = captureTarget.GetGearResistanceClass(10);
            if (resistance >= 3) return false;
            paralysisFoodDelay = 2;
            pendingFoodStun = 1; // Pending state marker; draw duration on state17 entry after120 ticks.
            return true;
        }

        public bool ApplyFieldLure(Vector3 source, float seconds) => ApplySupportLure(source, seconds, false);

        internal bool ApplySupportLure(Vector3 source, float seconds, bool light)
        {
            float magnitude = source.sqrMagnitude;
            if (!CanAcceptFieldEffect(seconds) || IsCaptureAttemptActive || IsImmobilized || IsSleeping
                || float.IsNaN(magnitude) || float.IsInfinity(magnitude)) return false;
            if (!area.TrySampleSurface(source, out source, out _)) return false;
            if (IsSupportLure(light))
            {
                if (!light) SetNativeDecoySource(source, true);
                return true; // Persistent flags do not repeat the attachment draw/goal.
            }
            roamingCompanion = null; hasRoamingDestination = false;
            fieldLure = Mathf.Max(fieldLure, seconds);
            lightRestTicks = 0; lightRestCarry = 0; lightDestinationPending = false;
            if (light)
            {
                nativeLightAttached = true; wakingLightLure = true;
                supportLightSource = source; supportLightSourceActive = true;
                SelectLightDestination(); lightFastDestination = false;
            }
            else
            {
                nativeDecoyAttached = true; supportDecoySourceActive = true;
                supportDecoySource = source; lurePoint = source; wakingLightLure = false;
            }
            // Event54/56 enters walk2 without clearing the independent food pointer.
            ResetRoute(); SetRoamingMode(NdsRoamingMode.Walk);
            return true;
        }

        internal void ClearSupportLure(bool light)
        {
            if (light)
            {
                nativeLightAttached = false; supportLightSourceActive = false;
                if (wakingLightLure) ClearFieldLure();
            }
            else
            {
                nativeDecoyAttached = false; supportDecoySourceActive = false;
                if (!followingFood && !wakingLightLure) ClearFieldLure();
            }
        }
        internal void SetNativeLightSourceActive(bool active) => supportLightSourceActive = active;
        internal void SetNativeDecoySource(Vector3 source, bool active)
        { supportDecoySource = source; supportDecoySourceActive = active; }

        internal void ApplyNativeDecoyMovementOverride()
        {
            decoyMovementOverride = nativeDecoyAttached;
            if (!nativeDecoyAttached) return;
            Vector3 goal = supportDecoySourceActive ? supportDecoySource : surfacePoint;
            if (!supportDecoySourceActive) nativeDecoyAttached = false;
            bool changed = HuntingWildlifeArea.HorizontalDistanceSquared(lurePoint, goal) > .00000001f;
            lurePoint = goal; lightDestinationPending = false;
            fieldLure = Mathf.Max(fieldLure, 1);
            // Mode2 is excluded by the caller; modes0/1/3 all use this prefix.
            // Food pointer and light flag survive even when the decoy ends.
            if (changed) { route.Clear(); waypoint = 0; }
        }

        bool InsideLightSourceRange()
        {
            long dx = Mathf.FloorToInt(surfacePoint.x / nativeWorldUnit) - Mathf.FloorToInt(supportLightSource.x / nativeWorldUnit);
            long dz = Mathf.FloorToInt(surfacePoint.z / nativeWorldUnit) - Mathf.FloorToInt(supportLightSource.z / nativeWorldUnit);
            return dx * dx + dz * dz <= 128 * 128; // Unlike the initial strict entrance test, equality remains attached.
        }
        void SelectLightDestination()
        {
            // Native light source is separate from its roaming goal. Refreshing
            // an attached source must not draw a new destination every frame.
            lurePoint = supportLightSource + new Vector3(RollNativeScaled(200) - 100, 0,
                RollNativeScaled(200) - 100) * nativeWorldUnit;
            if (area.TrySampleSurface(lurePoint, out var sampled, out _)) lurePoint = sampled;
            lightDestinationPending = false;
            route.Clear(); waypoint = 0; idleDecisionCarry = 0;
        }

        bool AtLureDestination()
        {
            if (!wakingLightLure)
                return HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, lurePoint)
                    <= CurrentLureArrivalDistance * CurrentLureArrivalDistance;
            // 0x02111EFC compares integer pixel positions, strictly distance^2<25.
            int dx = Mathf.FloorToInt(surfacePoint.x / nativeWorldUnit) - Mathf.FloorToInt(lurePoint.x / nativeWorldUnit);
            int dz = Mathf.FloorToInt(surfacePoint.z / nativeWorldUnit) - Mathf.FloorToInt(lurePoint.z / nativeWorldUnit);
            return (long)dx * dx + (long)dz * dz < 25;
        }

        void CompleteLightDestination()
        {
            route.Clear(); waypoint = 0; idleDecisionCarry = 0;
            lightDestinationPending = true;
            if (lightFastDestination) return; // State3 arrival goes directly to idle1.
            lightRestTicks = (RollNativeRaw(178) % 8 + 3) * 60;
            lightRestAnimation = new[] { 13, 14, 28 }[RollNativeRaw(178) % 3];
            lightRestCarry = 0;
        }

        bool TickLightRest(float elapsed)
        {
            if (!IsLightLured || lightRestTicks <= 0) return false;
            lightRestCarry += elapsed * 60d;
            int ticks = (int)System.Math.Floor(lightRestCarry + 1e-7);
            lightRestCarry -= ticks;
            lightRestTicks = System.Math.Max(0, lightRestTicks - ticks);
            // Expiry transitions to1 and executes Update1 now; a second idle
            // transition/RNG choice is deferred to the next native update.
            if (lightRestTicks == 0) { nativeIdleEnteredThisTick = true; return false; }
            return true;
        }

        bool CanAcceptFieldEffect(float seconds)
            => Application.isPlaying && Time.timeScale > 0 && random != null && area != null && isActiveAndEnabled
                && !IsHidden && PositiveFinite(seconds) && (captureTarget == null || captureTarget.CanReceiveFieldEffects);

        bool StartFieldCaptureAttempt(float seconds)
            => CanAcceptFieldEffect(seconds) && (IsCaptureAttemptActive || BeginCaptureAttempt());

        static bool PositiveFinite(float value) => value > 0 && !float.IsInfinity(value);

        void TickFieldEffects(float elapsed)
        {
            if (elapsed <= 0) return;
            fieldSleep = Mathf.Max(0, fieldSleep - elapsed);
            float oldStun = fieldStun; int stunRevision = nativeStunRevision;
            fieldHold = Mathf.Max(0, fieldHold - elapsed);
            fieldBlind = Mathf.Max(0, fieldBlind - elapsed);
            TickGunFollowup(elapsed);
            // State17 checks its event before decrementing its own counter. A new
            // state17 entry starts its full duration; it does not decrement on entry.
            if (stunRevision == nativeStunRevision && oldStun > 0 && fieldStun > 0)
            {
                fieldStun = Mathf.Max(0, Mathf.Round(fieldStun * 60f) - elapsed * 60f) / 60f;
                if (fieldStun == 0)
                { ResolveGunFollowup(0); nativeIdleEnteredThisTick = true; ResetRoute(); }
            }
            // Spark state14 timer is decremented by the parent common phase;
            // its expiry/HP0 transition is evaluated before the queued event.
            if (pendingFoodStun > 0)
            {
                if (captureTarget == null || !captureTarget.CanReceiveFieldEffects)
                    ClearParalysisFood();
                else
                {
                    double waiting = System.Math.Min(elapsed, paralysisFoodDelay);
                    paralysisFoodDelay -= waiting;
                    if (paralysisFoodDelay <= 1e-7)
                    {
                        float remainder = elapsed - (float)waiting;
                        ClearParalysisFood();
                        if (ApplyNativeGunStun()) fieldStun = Mathf.Max(0, fieldStun - remainder);
                    }
                }
            }
            if (fieldLure > 0 && !nativeLightAttached && !nativeDecoyAttached && !followingFood)
            {
                if (elapsed >= fieldLure) ClearFieldLure();
                else fieldLure -= elapsed;
            }
        }
        void AdvanceNativeCommon(float elapsed)
        {
            commonTickCarry += elapsed;
            int ticks = (int)System.Math.Floor(commonTickCarry * 60d + 1e-7);
            commonTickCarry = System.Math.Max(0, commonTickCarry - ticks / 60d);
            for (int tick = 0; tick < ticks; tick++)
            {
                if (captureTarget == null || captureTarget.IsCollected) poison.Clear();
                else
                {
                    int poisonHits = poison.Advance(1d / 60d, RollPoisonDuration);
                    if (poisonHits > 0)
                        captureTarget.ApplyNativePoisonDamage(poisonHits * 3 * Mathf.Floor(captureTarget.DamageBasis / 100));
                    // Original 0x0211097C: poison activation/damage/expiry precedes
                    // this tick's361-counter HP recovery, even within a30FPS frame.
                    captureTarget.Recover(1f / 60f);
                }
                TickHunger(1f / 60f);
            }
        }
        int RollPoisonDuration() => RollNativeScaled(50);

        void ResetRoute()
        {
            wireResponseActive = false;
            route.Clear(); waypoint = 0;
            roamingMode = NdsRoamingMode.Walk; idleDecisionCarry = 0; roamingCompanion = null; hasRoamingDestination = false;
            wait = currentSpeed = blockedTime = stationaryTime = 0;
            IsYielding = false; blockingAnimal = null;
        }

        void ClearFieldLure()
        {
            wakingLightLure = false; followingFood = false;
            lightRestTicks = 0; lightRestCarry = 0;
            lightDestinationPending = nativeLightAttached;
            if (!IsFieldLured) return;
            fieldLure = 0;
            ResetRoute();
        }

        void ClearFieldEffects()
        {
            ClearNativeBombReaction(); ClearNativeMovementReaction(); bombFollowupStun = false; nativeReadyTransition = false; nativeReadyTicks = 0; nativeSavedState = 8; ropeRecoil.Clear();
            nativeEating = false; nativeLightAttached = nativeDecoyAttached = false;
            supportLightSourceActive = supportDecoySourceActive = false;
            fieldSleep = fieldStun = fieldHold = fieldBlind = 0;
            sparkShockTicks = 0; nativeSparkShocked = nativeFoodExitedBeforeEvents = false;
            ClearPoison();
            ClearParalysisFood();
            CancelGunFollowup();
            ClearFieldLure();
        }

        void ClearPoison() => poison.Clear();
        void ClearParalysisFood() { paralysisFoodDelay = 0; pendingFoodStun = 0; }

        // Shared by direct capture attempts and the nearby reaction to a rope loop.
        public bool BeginCaptureAttempt()
        {
            if (applyingNativeMark) return true;
            if (IsNativeTouchReacting || IsNativeRetreating) return false;
            if (IsNativeBombReacting) return false;
            if (captureTarget != null && !captureTarget.CanReceiveFieldEffects) return false;
            if (!Application.isPlaying || random == null || !isActiveAndEnabled || IsHidden || area == null || IsCaptureAttemptActive) return false;
            if (Guide != null)
            {
                if (Guide.Target != this || !Guide.AllowsInput) return false;
                CaptureAttemptCount++;
                if (nativeEating)
                {
                    SetNativeEating(false);
                    transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
                }
                return true;
            }
            nativeEating = false;
            ClearFieldLure();
            roamingCompanion = null; hasRoamingDestination = false;
            IsCaptureAttemptActive = true; CaptureAttemptCount++;
            captureTarget?.ResetNativeRopeResistance();
            CancelGunFollowup();
            InterruptNaturalRest();
            bool found = FindEscapeRoute(); refugeRetry = 1;
            Debug.Log("[Wildlife][Capture] Target=" + name + " | Attempt=" + CaptureAttemptCount
                + " | " + (found ? "Escaping to " + currentRefuge.id : "No reachable refuge; will retry"), this);
            return true;
        }
        bool FindEscapeRoute()
            => area.TryFindEscapeRefuge(surfacePoint, out var refuge, this) && BeginSeeking(refuge);

        public bool SeekRefuge(WildlifeRefugeKind kind)
        {
            if (!Application.isPlaying || random == null || IsHidden || area == null || !isActiveAndEnabled
                || (captureTarget != null && !captureTarget.CanReceiveFieldEffects)) return false;
            if (!area.TryGetNearestRefuge(surfacePoint, kind, out var refuge)) return false;
            ClearFieldLure();
            IsCaptureAttemptActive = true;
            CancelGunFollowup();
            InterruptNaturalRest();
            if (BeginSeeking(refuge)) return true;
            IsCaptureAttemptActive = false; UpdateSleepState(false); return false;
        }
        bool BeginSeeking(WildlifeRefuge refuge)
        {
            if (!area.TryCreateRefugeRoute(surfacePoint, refuge, route, this)) return false;
            roamingCompanion = null; hasRoamingDestination = false;
            currentRefuge = refuge; seekingRefuge = true;
            IsYielding = false; blockingAnimal = null;
            waypoint = 0; wait = 0; blockedTime = stationaryTime = 0; tripSpeed = moveSpeed * FleeSpeedMultiplier;
            return true;
        }
        bool AtRefuge() => HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, currentRefuge.point) <= .15f * .15f;

        internal void RunToGuidedCave()
        {
            meadowStart = surfacePoint;
            currentRefuge = Guide.Cave;
            IsCaptureAttemptActive = seekingRefuge = true;
            route.Clear();
            route.AddRange(Guide.Escape);
            waypoint = 0;
        }

        // The tutorial pair stays within reach. Only the highlighted animal moves,
        // along a route checked against the terrain and its stationary companion.
        void TickMeadow(float dt)
        {
            if (Guide.Target != this) return;
            if (Guide.Phase == FirstHuntStep.Waiting)
            {
                TickHidden(dt);
                if (IsHidden) return;
                captureTarget.PrepareGuidedCatch();
                Guide.ReturnRoute(route, meadowStart);
                return;
            }
            if (Guide.Phase == FirstHuntStep.Eating)
            {
                // Keep the bait opportunity available until the player closes a loop.
                var forward = Vector3.ProjectOnPlane(Guide.BaitPoint - surfacePoint, Vector3.up);
                if (forward.sqrMagnitude > .001f)
                    transform.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(9 + 5 * Mathf.Sin(Time.time * 7), 0, 0);
                return;
            }
            bool fleeing = Guide.Phase == FirstHuntStep.Fleeing;
            if (!fleeing && Guide.Phase != FirstHuntStep.Returning)
            {
                if (!IsHidden && captureTarget.IsReadyForCollection) SetAnimation(false);
                return;
            }
            tripSpeed = fleeing ? 5.5f : 4.2f;
            currentSpeed = Mathf.MoveTowards(currentSpeed, tripSpeed, dt * 24f);
            float budget = currentSpeed * dt;
            while (waypoint < route.Count && budget > 0)
            {
                var destination = route[waypoint];
                var direction = destination - surfacePoint;
                direction.y = 0;
                float distance = direction.magnitude;
                if (distance <= .001f) { ++waypoint; continue; }
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), dt * 620);
                float step = Mathf.Min(distance, budget);
                var next = Vector3.Lerp(surfacePoint, destination, step / distance);
                if (area.TrySampleSurface(next, out var ground, out var habitatAtPoint))
                {
                    next = ground;
                    CurrentHabitat = habitatAtPoint;
                }
                surfacePoint = next;
                DistanceTravelled += step;
                budget -= step;
                if (step >= distance) ++waypoint;
            }
            ApplyPosition(dt);
            IsMoving = waypoint < route.Count;
            SetAnimation(IsMoving);
            if (IsMoving) return;
            if (fleeing)
            {
                EnterHidden();
                Guide.Hidden();
            }
            else
            {
                ResetRoute();
                if (Guide.SecondAnimal) Guide.StartMeal();
                Guide.Returned();
            }
        }

        void EnterHidden()
        {
            LastHideEntryPoint = surfacePoint;
            if (captureTarget != null && captureTarget.IsBound) captureTarget.Release(HuntingRopeReleaseReason.Escaped);
            // Native hide skips the common update; poison counters are frozen rather
            // than removed (actor+0x4F0 gate, 0x0210EE48..74 / 0x0210FF5C).
            var savedPoison = poison;
            poison = new NdsWildlifePoison();
            ClearFieldEffects();
            poison = savedPoison;
            fatigue?.InterruptRest();
            hiddenEntryPoint = surfacePoint; hiddenHabitat = CurrentHabitat;
            var stage = captureTarget != null ? captureTarget.captureStage : NdsCaptureStage.InTraining;
            hiddenReturnTimeLeft = Guide == null ? WildlifeRefuge.ReturnDelaySeconds(stage)
                : Guide.SecondAnimal ? .4 : FirstHuntGuide.HideSeconds;
            HiddenCheckCount = 0;
            IsHidden = true; IsMoving = false; seekingRefuge = false;
            IsYielding = false; blockingAnimal = null;
            currentSpeed = 0; route.Clear(); waypoint = 0;
            UpdateSleepState(false);
            if (!IsSleeping) SetAnimation(false);
            hiddenRenderers = GetComponentsInChildren<Renderer>(true);
            rendererVisibility = new bool[hiddenRenderers.Length];
            for (int i = 0; i < hiddenRenderers.Length; i++)
            { rendererVisibility[i] = hiddenRenderers[i].forceRenderingOff; hiddenRenderers[i].forceRenderingOff = true; }
            hiddenColliders = GetComponentsInChildren<Collider>(true);
            colliderEnabled = new bool[hiddenColliders.Length];
            for (int i = 0; i < hiddenColliders.Length; i++)
            { colliderEnabled[i] = hiddenColliders[i].enabled; hiddenColliders[i].enabled = false; }
            // Native selects the next hidden cell before the hidden interval. Disable every visual
            // and collider first so the 3D adaptation cannot expose the relocation for one frame.
            if (Guide == null && area.TryChooseHiddenRelocation(surfacePoint, RollNativeRaw(179), RollNativeRaw(179), out var relocated, out var relocatedHabitat))
            { hiddenEntryPoint = relocated; hiddenHabitat = relocatedHabitat; }
            surfacePoint = hiddenEntryPoint; CurrentHabitat = hiddenHabitat;
            displayedHeight = TargetHeight(); ApplyPosition(0);
            Debug.Log("[Wildlife][Hide] " + name + " | Hidden=" + currentRefuge.id
                + " | ReturnIn=" + hiddenReturnTimeLeft.ToString("0.##") + "s", this);
        }

        float TickHidden(float elapsed)
        {
            double remaining = elapsed;
            double tickMultiple = System.Math.Round(remaining * 60d);
            if (System.Math.Abs(remaining * 60d - tickMultiple) < 1e-6)
                remaining = tickMultiple / 60d; // Remove float1/60 accumulation drift only.
            Vector3 point;
            while (true)
            {
                double consumed = System.Math.Min(remaining, System.Math.Max(0, hiddenReturnTimeLeft));
                remaining -= consumed; hiddenReturnTimeLeft -= consumed;
                if (hiddenReturnTimeLeft > 1e-7) return 0;
                HiddenCheckCount++;
                if (area.TryRevealPoint(hiddenEntryPoint, hiddenHabitat, this, out point)) break;
                // Occupied destinations remain hidden, including the remaining
                // portion of a render frame. No other cell is substituted.
                hiddenReturnTimeLeft = .5;
                if (remaining <= 1e-7) return 0;
            }

            surfacePoint = point; CurrentHabitat = hiddenHabitat;
            displayedHeight = TargetHeight();
            ApplyPosition(0);
            RestoreHiddenVisibility(); IsHidden = false;
            IsCaptureAttemptActive = false; refugeRetry = 0;
            UpdateSleepState(false);
            hiddenReturnTimeLeft = 0; wait = 0; currentSpeed = 0; route.Clear(); waypoint = 0;
            if (!IsSleeping) SetAnimation(false);
            Debug.Log("[Wildlife][Return] " + name + " | Refuge=" + currentRefuge.id + " | Attempts=" + HiddenCheckCount, this);
            return remaining > 1e-7 ? (float)remaining : 0;
        }
        void RestoreHiddenVisibility()
        {
            if (hiddenRenderers != null)
                for (int i = 0; i < hiddenRenderers.Length; i++) if (hiddenRenderers[i] != null) hiddenRenderers[i].forceRenderingOff = rendererVisibility[i];
            if (hiddenColliders != null)
                for (int i = 0; i < hiddenColliders.Length; i++) if (hiddenColliders[i] != null) hiddenColliders[i].enabled = colliderEnabled[i];
            hiddenRenderers = null; rendererVisibility = null; hiddenColliders = null; colliderEnabled = null;
        }
        [ContextMenu("Capture/Start Capture Attempt")] void TestCapture() { BeginCaptureAttempt(); }
        [ContextMenu("Refuge/Seek Cave")] void SeekCave() { SeekRefuge(WildlifeRefugeKind.Cave); }
        [ContextMenu("Refuge/Seek Forest")] void SeekForest() { SeekRefuge(WildlifeRefugeKind.Forest); }
        [ContextMenu("Refuge/Seek Deep Sea")] void SeekDeepSea() { SeekRefuge(WildlifeRefugeKind.DeepSea); }

        Vector3 FacingPoint(float lookAhead)
        {
            Vector3 from = surfacePoint;
            for (int i = waypoint; i < route.Count; i++)
            {
                float distance = Mathf.Sqrt(HuntingWildlifeArea.HorizontalDistanceSquared(from, route[i]));
                if (distance > lookAhead) return Vector3.Lerp(from, route[i], lookAhead / distance);
                lookAhead -= distance;
                from = route[i];
            }
            return from;
        }
        bool BlockedByMovement(Vector3 next)
            => !area.IsTravelSegmentClear(surfacePoint, next, this, out blockingAnimal);
        void SetAnimation(bool moving)
        {
            // Releasing traps during the return to the zoo can outlive the animator.
            if (animator == null || !animator.isActiveAndEnabled) return;
            // Natural rest updates the eye layer separately; shot and equipment poses reuse the body.
            bool resting = IsSleeping || IsShotStopped || IsFieldSleeping || (captureTarget != null && captureTarget.IsReadyForCollection);
            int state = IsNativeBombReacting || IsNativeTouchReacting ? Idle : resting ? Sleep : IsFieldStunned || IsFieldHeld ? Idle : IsSwimming ? Swim : moving ? Move : Idle;
            if (currentAnimation != state)
            { animator.CrossFadeInFixedTime(state, .18f, 0); currentAnimation = state; }
            // Slow only Walk/Idle by 0.2. The independent blink layer stays at normal speed.
            float playback = IsSwimming ? (moving ? .8f * (IsCaptureAttemptActive ? FleeSpeedMultiplier : 1) : .4f) :
                moving ? Mathf.Clamp(tripSpeed / moveSpeed, .7f, Mathf.Max(1.3f, FleeSpeedMultiplier)) - .2f : .8f;
            animator.SetFloat(BodySpeed, playback);
        }
        float TargetHeight()
        {
            float immersion = IsSwimming ? (habitat == WildlifeHabitat.Sea ? surfaceOffset : -.18f) : 0;
            return surfacePoint.y + immersion;
        }
        void ApplyPosition(float dt)
        {
            // Ease the small shoreline height/immersion change instead of snapping the model.
            displayedHeight = Mathf.MoveTowards(displayedHeight, TargetHeight(), dt * 1.5f);
            float bob = IsSwimming ? Mathf.Sin(Time.time * 1.8f + phase) * .035f : 0;
            transform.position = new Vector3(surfacePoint.x, displayedHeight + bob, surfacePoint.z);
        }
        void OnDrawGizmosSelected()
        {
            Gizmos.color = Application.isPlaying && IsSwimming ? Color.cyan : Color.green;
            Gizmos.DrawWireSphere(transform.position, bodyRadius);
            if (!Application.isPlaying) return;
            Vector3 last = transform.position;
            for (int i = waypoint; i < route.Count; i++)
            { Gizmos.DrawLine(last, route[i]); last = route[i]; }
        }
    }
}
