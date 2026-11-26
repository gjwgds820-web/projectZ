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
        public bool IsShotStopped => Time.timeAsDouble < shotStoppedUntil;
        public bool IsFieldSleeping => fieldSleep > 0;
        public bool IsFieldStunned => fieldStun > 0;
        public bool IsFieldHeld => fieldHold > 0 || (captureTarget != null && captureTarget.IsTrapHeld);
        public bool IsFieldBlinded => fieldBlind > 0;
        public bool IsFieldPoisoned => fieldPoison > 0 && poisonDelay <= 0;
        public bool IsFieldLured => fieldLure > 0;
        public bool IsImmobilized => IsShotStopped || IsFieldSleeping || IsFieldStunned || IsFieldHeld;
        public Vector3 SurfacePosition => surfacePoint;
        public bool IsSleeping { get; private set; }
        public bool IsDrowsy => fatigue != null && fatigue.IsDrowsy;
        public int FatigueTicks => fatigue != null ? fatigue.Value : 0;
        public int FatigueMaximumTicks => fatigue != null ? fatigue.Maximum : 0;
        public int RestTicksRemaining => fatigue != null ? fatigue.RestTicksRemaining : 0;
        public bool IsLightLured => IsFieldLured && wakingLightLure;
        public bool IsHidden { get; private set; }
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
        NdsWildlifeFatigue fatigue;
        float pendingGunStun;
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
        double shotStoppedUntil;
        float fieldSleep, fieldStun, fieldHold, fieldPoison, fieldLure, fieldBlind;
        bool wakingLightLure;
        const float PoisonTickInterval = 3f;
        float poisonDelay, poisonTickElapsed;
        static readonly int[] FullnessByStage = { 1, 6, 8, 10, 14, 18 };
        static readonly int[] BiteByStage = { 0, 1, 1, 1, 2, 3 };
        double hungerElapsed;
        int fullness;
        int FoodStage => Mathf.Clamp((int)(captureTarget?.captureStage ?? NdsCaptureStage.InTraining), 0, FullnessByStage.Length - 1);
        internal bool CanEatHuntingFood => fullness <= FullnessByStage[FoodStage] / 2;
        float capsuleRadius;
        Vector3 lurePoint;
        const float LureReplanDistance = .1f;
        const float LureArrivalDistance = .45f;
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
        }
        void OnDisable()
        {
            RestoreHiddenVisibility();
            ClearShotStop();
            ClearFieldEffects();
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
            CurrentHabitat = habitat;
            if (area.TrySampleSurface(surfacePoint, out var surface, out var current))
            { surfacePoint = surface; CurrentHabitat = current; }
            random = new System.Random(randomSeed);
            gearRandom = new System.Random(randomSeed ^ 0x35485A7);
            fatigueRandom = new System.Random(randomSeed ^ 0x6B5F1A3);
            fatigue = new NdsWildlifeFatigue((int)(captureTarget?.captureStage ?? NdsCaptureStage.InTraining));
            fullness = FullnessByStage[FoodStage] / 2;
            phase = (float)random.NextDouble() * Mathf.PI * 2;
            wait = .2f + (float)random.NextDouble() * 1.4f;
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
        void Update()
        {
            var session = dayNightCycle != null ? dayNightCycle.Session : null;
            Tick(session != null && session.isActiveAndEnabled && session.Phase != HuntingSessionPhase.Hunting ? 0f : Time.deltaTime);
        }

        // Deterministic time step shared by the player loop and editor regression checks.
        internal void Tick(float deltaTime)
        {
            if (random == null) return;
            float elapsed = Mathf.Max(0, deltaTime);
            if (IsHidden) { UpdateSleepState(false); TickHidden(elapsed); return; }
            if (captureTarget != null) captureTarget.Recover(elapsed);
            TickHunger(elapsed);
            TickFieldEffects(elapsed);
            var fatigueActivity = IsImmobilized || (captureTarget != null && captureTarget.IsExhausted)
                ? NdsFatigueActivity.Paused : IsCaptureAttemptActive ? NdsFatigueActivity.Flee
                : IsMoving ? NdsFatigueActivity.Walk : NdsFatigueActivity.Idle;
            fatigue.Advance(elapsed, fatigueActivity, fullness >= FullnessByStage[FoodStage], () => fatigueRandom.Next(20));
            UpdateSleepState(false);
            if (IsSleeping) { ClearFieldLure(); return; } // Keep position, facing and sea bobbing unchanged.
            if (IsImmobilized || (captureTarget != null && captureTarget.IsExhausted))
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
            if (IsFieldLured && !IsYielding && HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, lurePoint) <= LureArrivalDistance * LureArrivalDistance)
            {
                currentSpeed = 0;
                SetAnimation(false); ApplyPosition(dt); return;
            }
            if (IsCaptureAttemptActive && !seekingRefuge && !IsYielding)
            {
                refugeRetry -= dt;
                if (refugeRetry <= 0) { FindEscapeRoute(); refugeRetry = 1; }
            }
            if (seekingRefuge && AtRefuge()) { EnterHidden(); return; }
            if (wait > 0)
            {
                wait -= dt;
                currentSpeed = 0;
                stationaryTime = 0;
                SetAnimation(false); ApplyPosition(dt); return;
            }
            if (waypoint >= route.Count)
            {
                IsYielding = false;
                if (!TryPlanRoute())
                { RecoverNavigation(); SetAnimation(false); ApplyPosition(dt); return; }
                waypoint = 0;
                tripSpeed = moveSpeed * (IsCaptureAttemptActive ? FleeSpeedMultiplier : Mathf.Lerp(.85f, 1.15f, (float)random.NextDouble()));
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
            float budget = currentSpeed * dt * (captureTarget != null ? captureTarget.RopeFleeSpeedMultiplier : 1);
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
                    Mathf.Abs(next.y - surfacePoint.y) > area.maxStepHeight || BlockedByMovement(next))
                { blocked = true; break; }

                travelledThisFrame += step;
                budget -= step;
                surfacePoint = next;
                if (CurrentHabitat != nextHabitat) SurfaceTransitions++;
                CurrentHabitat = nextHabitat;
                if (step >= distance - .0001f) waypoint++;
            }
            DistanceTravelled += travelledThisFrame;
            if (seekingRefuge && AtRefuge()) { ApplyPosition(dt); EnterHidden(); return; }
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
                    wait = IsYielding ? .8f : IsCaptureAttemptActive ? 0
                        : Mathf.Lerp(restSeconds.x, restSeconds.y, (float)random.NextDouble());
                    currentSpeed = 0;
                }
            }
            bool keepWalking = IsMoving || (wait <= 0 && waypoint < route.Count && stationaryTime < .15f);
            SetAnimation(keepWalking); ApplyPosition(dt);
        }

        bool TryPlanRoute()
            => seekingRefuge ? area.TryCreateRefugeRoute(surfacePoint, currentRefuge, route, this)
                : IsFieldLured ? area.TryCreateRouteTo(surfacePoint, lurePoint, route, this)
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
            && (captureTarget == null || (!captureTarget.IsExhausted && !captureTarget.IsBeingDragged));

        bool TryYieldTo(HuntingWildlifeAgent other)
        {
            if (!CanYield || !area.TryGetYieldPoint(surfacePoint, this, other, out var detour)) return false;
            route.Clear(); route.Add(detour); waypoint = 0;
            wait = blockedTime = stationaryTime = currentSpeed = 0;
            tripSpeed = moveSpeed * (IsCaptureAttemptActive ? FleeSpeedMultiplier : 1);
            IsYielding = true; NavigationRecoveryCount++;
            return true;
        }
        public bool ApplyRopePull(Vector3 requested, float dt)
        {
            if (captureTarget == null || !captureTarget.IsBound || !captureTarget.IsBeingDragged
                || IsHidden || IsFieldHeld || !isActiveAndEnabled || dt <= 0 || Time.timeScale <= 0) return false;
            IsMoving = false;
            if (area.TrySampleSurface(requested, out var next, out var nextHabitat)
                && Mathf.Abs(next.y - surfacePoint.y) <= area.maxStepHeight
                && area.IsSegmentSafe(surfacePoint, next) && !BlockedByMovement(next))
            {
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
            if (!Application.isPlaying || random == null || !isActiveAndEnabled || IsHidden) return;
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
            if (!StartFieldCaptureAttempt(seconds)) return false;
            double now = Time.timeAsDouble;
            shotStoppedUntil = System.Math.Min(now + 15, System.Math.Max(shotStoppedUntil, now) + seconds);
            StopFieldMovement();
            return true;
        }

        internal void ClearShotStop() => shotStoppedUntil = 0;

        internal void ApplyNativeGunSleep()
        {
            if (CanAcceptFieldEffect(1)) fatigue?.ApplySleepAmmunition();
        }
        internal void ApplyNativeGunStun(float seconds)
        {
            if (!CanAcceptFieldEffect(seconds)) return;
            pendingGunStun = Mathf.Max(pendingGunStun, seconds);
            pendingGunReturnToIdle = true;
        }
        internal void ScheduleNativeGunReturnToIdle() => pendingGunReturnToIdle = true;

        void InterruptNaturalRest()
        {
            fatigue?.InterruptRest();
            UpdateSleepState(false);
        }
        void CancelGunFollowup()
        {
            pendingGunStun = 0;
            pendingGunReturnToIdle = false;
        }
        void TickGunFollowup(float elapsed)
        {
            if (IsShotStopped || !pendingGunReturnToIdle) return;
            if (captureTarget != null && (captureTarget.IsBound || captureTarget.IsCollected || captureTarget.IsExhausted))
            { CancelGunFollowup(); return; }
            if (pendingGunStun > 0)
            {
                // The preceding shot stop owns the first part of a boundary frame.
                float afterStop = Mathf.Min(elapsed, Mathf.Max(0, (float)(Time.timeAsDouble - shotStoppedUntil)));
                fieldStun = Mathf.Max(fieldStun, pendingGunStun - afterStop);
                pendingGunStun = 0;
                StopFieldMovement();
            }
            if (fieldStun > 0) return;
            pendingGunReturnToIdle = false;
            IsCaptureAttemptActive = false;
            seekingRefuge = false;
            ResetRoute();
        }

        public bool ApplyFieldSleep(float seconds) => ApplyFieldStop(ref fieldSleep, seconds);
        public bool ApplyFieldStun(float seconds) => ApplyFieldStop(ref fieldStun, seconds);
        public bool ApplyFieldHold(float seconds) => ApplyFieldStop(ref fieldHold, seconds);
        internal bool ApplyFieldBlind(float seconds)
        {
            if (!CanAcceptFieldEffect(seconds) || IsFieldBlinded) return false;
            fieldBlind = seconds;
            return true;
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

        internal void EatHuntingFood()
        {
            fullness = Mathf.Min(FullnessByStage[FoodStage], fullness + BiteByStage[FoodStage]);
            ClearFieldLure();
        }

        internal void FollowHuntingFood(Vector3 source, float seconds)
        {
            int chance = captureTarget != null && captureTarget.GetGearResistanceClass(4) >= 2 ? 50 : 90;
            if (IsFieldLured || RollGearEffect(100) < chance) ApplyFieldLure(source, seconds);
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
            if (captureTarget == null || fieldPoison > 0 || !CanAcceptFieldEffect(4)) return false;
            int resistance = captureTarget.GetGearResistanceClass(9);
            if (resistance >= 3 || (resistance == 2 && RollGearEffect(2) != 0)) return false;
            poisonDelay = 4;
            poisonTickElapsed = 0;
            fieldPoison = 10 + RollGearEffect(50);
            return true;
        }

        public bool ApplyFieldLure(Vector3 source, float seconds) => ApplySupportLure(source, seconds, false);

        internal bool ApplySupportLure(Vector3 source, float seconds, bool wakesFromRest)
        {
            float magnitude = source.sqrMagnitude;
            if (!CanAcceptFieldEffect(seconds) || IsCaptureAttemptActive || IsImmobilized || (IsSleeping && !wakesFromRest)
                || float.IsNaN(magnitude) || float.IsInfinity(magnitude)) return false;
            bool changed = !IsFieldLured || wakingLightLure != wakesFromRest
                || HuntingWildlifeArea.HorizontalDistanceSquared(lurePoint, source)
                >= LureReplanDistance * LureReplanDistance;
            if (!area.TrySampleSurface(source, out source, out _)) return false;
            fieldLure = Mathf.Max(fieldLure, seconds);
            wakingLightLure = wakesFromRest;
            if (!changed) return true;
            lurePoint = source;
            if (wakesFromRest) InterruptNaturalRest();
            ResetRoute();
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
            fieldStun = Mathf.Max(0, fieldStun - elapsed);
            fieldHold = Mathf.Max(0, fieldHold - elapsed);
            fieldBlind = Mathf.Max(0, fieldBlind - elapsed);
            TickGunFollowup(elapsed);
            if (fieldLure > 0)
            {
                if (elapsed >= fieldLure) ClearFieldLure();
                else fieldLure -= elapsed;
            }
            if (fieldPoison <= 0) return;
            if (captureTarget == null || !captureTarget.CanReceiveFieldEffects)
            {
                ClearPoison();
                return;
            }

            float delayed = Mathf.Min(elapsed, poisonDelay);
            poisonDelay -= delayed;
            float active = Mathf.Min(fieldPoison, elapsed - delayed);
            fieldPoison -= active;
            poisonTickElapsed += active;
            while (poisonTickElapsed >= PoisonTickInterval && captureTarget.CanReceiveFieldEffects)
            {
                poisonTickElapsed -= PoisonTickInterval;
                float maxHp = captureTarget.maxHp;
                captureTarget.ApplyFieldDamage(3 * Mathf.Floor(maxHp / 100));
            }
            if (fieldPoison <= 0 || !captureTarget.CanReceiveFieldEffects) ClearPoison();
        }

        void ResetRoute()
        {
            route.Clear(); waypoint = 0;
            wait = currentSpeed = blockedTime = stationaryTime = 0;
            IsYielding = false; blockingAnimal = null;
        }

        void ClearFieldLure()
        {
            wakingLightLure = false;
            if (!IsFieldLured) return;
            fieldLure = 0;
            ResetRoute();
        }

        void ClearFieldEffects()
        {
            fieldSleep = fieldStun = fieldHold = fieldBlind = 0;
            ClearPoison();
            CancelGunFollowup();
            ClearFieldLure();
        }

        void ClearPoison() => fieldPoison = poisonDelay = poisonTickElapsed = 0;

        // Shared by direct capture attempts and the nearby reaction to a rope loop.
        public bool BeginCaptureAttempt()
        {
            if (captureTarget != null && !captureTarget.CanReceiveFieldEffects) return false;
            if (!Application.isPlaying || random == null || !isActiveAndEnabled || IsHidden || area == null || IsCaptureAttemptActive) return false;
            ClearFieldLure();
            IsCaptureAttemptActive = true; CaptureAttemptCount++;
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
            currentRefuge = refuge; seekingRefuge = true;
            IsYielding = false; blockingAnimal = null;
            waypoint = 0; wait = 0; blockedTime = stationaryTime = 0; tripSpeed = moveSpeed * FleeSpeedMultiplier;
            return true;
        }
        bool AtRefuge() => HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, currentRefuge.point) <= .15f * .15f;

        void EnterHidden()
        {
            if (captureTarget != null && captureTarget.IsBound) captureTarget.Release(HuntingRopeReleaseReason.Escaped);
            ClearFieldEffects();
            fatigue?.InterruptRest();
            hiddenEntryPoint = currentRefuge.exit; hiddenHabitat = CurrentHabitat;
            var stage = captureTarget != null ? captureTarget.captureStage : NdsCaptureStage.InTraining;
            hiddenReturnTimeLeft = WildlifeRefuge.ReturnDelaySeconds(stage); HiddenCheckCount = 0;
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
            Debug.Log("[Wildlife][Hide] " + name + " | Hidden=" + currentRefuge.id
                + " | ReturnIn=" + hiddenReturnTimeLeft.ToString("0.##") + "s", this);
        }

        void TickHidden(float elapsed)
        {
            hiddenReturnTimeLeft -= elapsed;
            if (hiddenReturnTimeLeft > 0) return;
            HiddenCheckCount++;
            if (!area.TryRevealPoint(hiddenEntryPoint, hiddenHabitat, this, out var point))
            {
                // Occupied exits stay hidden and retry independently of the original delay.
                hiddenReturnTimeLeft = .5;
                return;
            }

            surfacePoint = point; CurrentHabitat = hiddenHabitat;
            displayedHeight = TargetHeight();
            ApplyPosition(0);
            RestoreHiddenVisibility(); IsHidden = false;
            IsCaptureAttemptActive = false; refugeRetry = 0;
            UpdateSleepState(false);
            hiddenReturnTimeLeft = 0; wait = .45f; currentSpeed = 0; route.Clear(); waypoint = 0;
            if (!IsSleeping) SetAnimation(false);
            Debug.Log("[Wildlife][Return] " + name + " | Refuge=" + currentRefuge.id + " | Attempts=" + HiddenCheckCount, this);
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
            if (animator == null) return;
            // Natural rest updates the eye layer separately; shot and equipment poses reuse the body.
            bool resting = IsSleeping || IsShotStopped || IsFieldSleeping || (captureTarget != null && captureTarget.IsExhausted);
            int state = resting ? Sleep : IsFieldStunned || IsFieldHeld ? Idle : IsSwimming ? Swim : moving ? Move : Idle;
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
