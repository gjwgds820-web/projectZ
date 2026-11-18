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
        public Vector2 restSeconds = new Vector2(2, 5);
        [Tooltip("Marine species' root offset while swimming. Land species use -0.18 in water.")]
        public float surfaceOffset;
        public int randomSeed = 1;
        public bool IsMoving { get; private set; }
        public bool IsShotStopped => Time.timeAsDouble < shotStoppedUntil;
        public Vector3 SurfacePosition => surfacePoint;
        public bool IsSleeping { get; private set; }
        public bool IsHidden { get; private set; }
        public bool IsCaptureAttemptActive { get; private set; }
        public int CaptureAttemptCount { get; private set; }
        public float FleeSpeedMultiplier => captureTarget != null ? captureTarget.fleeMultiplier : area.fleeSpeedMultiplier;
        public string CaptureState => captureTarget != null && captureTarget.IsCollected ? "Collected"
            : captureTarget != null && captureTarget.IsExhausted ? "ReadyToCollect"
            : captureTarget != null && captureTarget.IsBound ? "Roped"
            : IsHidden ? "Hidden" : IsCaptureAttemptActive ? "Escaping" : "None";
        public bool IsSeekingRefuge => seekingRefuge;
        public WildlifeRefugeKind RefugeKind => IsHidden || seekingRefuge ? currentRefuge.kind : WildlifeRefugeKind.None;
        public int HiddenCheckCount { get; private set; }
        public double LastReturnRoll { get; private set; }
        public float HiddenSecondsRemaining => IsHidden && area != null ? Mathf.Max(0, area.hiddenCheckSeconds - hiddenElapsed) : 0;
        public WildlifeHabitat CurrentHabitat { get; private set; }
        public bool IsSwimming => CurrentHabitat == WildlifeHabitat.Sea;
        public int SurfaceTransitions { get; private set; }
        public float DistanceTravelled { get; private set; }
        public int CompletedTrips { get; private set; }
        public int NavigationRecoveryCount { get; private set; }
        public bool IsYielding { get; private set; }
        public int RemainingWaypoints => Mathf.Max(0, route.Count - waypoint);

        readonly List<Vector3> route = new List<Vector3>();
        System.Random random, hidingRandom;
        WildlifeRefuge currentRefuge;
        bool seekingRefuge;
        HuntingWildlifeAgent blockingAnimal;
        HuntingCaptureTarget captureTarget;
        float hiddenElapsed, refugeRetry;
        Vector3 hiddenEntryPoint;
        WildlifeHabitat hiddenHabitat;
        Renderer[] hiddenRenderers;
        bool[] rendererVisibility;
        Collider[] hiddenColliders;
        bool[] colliderEnabled;
        Vector3 surfacePoint;
        double shotStoppedUntil;
        int waypoint, currentAnimation;
        float wait, blockedTime, tripSpeed, phase, displayedHeight, currentSpeed, stationaryTime;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Move = Animator.StringToHash("Base Layer.Move");
        static readonly int Swim = Animator.StringToHash("Base Layer.Swim");
        static readonly int Sleep = Animator.StringToHash("Base Layer.Sleep");
        static readonly int SleepEyes = Animator.StringToHash("Eyes.Sleep");
        static readonly int Blink = Animator.StringToHash("Eyes.Blink");
        static readonly int BodySpeed = Animator.StringToHash("BodySpeed");

        void OnEnable() { if (area != null) area.Register(this); }
        void OnDisable()
        {
            RestoreHiddenVisibility();
            ClearShotStop();
            IsHidden = false; IsCaptureAttemptActive = false; seekingRefuge = false; hiddenElapsed = 0;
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
            hidingRandom = new System.Random(randomSeed ^ 0x5F3759DF);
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
        void Update() => Tick(Time.deltaTime);

        // Deterministic time step shared by the player loop and editor regression checks.
        internal void Tick(float deltaTime)
        {
            if (random == null) return;
            // Read the clock even at timeScale=0 so manually scrubbing time updates sleep.
            UpdateSleepState(false);
            float elapsed = Mathf.Max(0, deltaTime);
            if (IsHidden) { TickHidden(elapsed); return; }
            if (IsSleeping) return; // Keep position AND facing, including sea bobbing, unchanged.
            if (captureTarget != null && captureTarget.IsExhausted)
            { IsMoving = false; currentSpeed = 0; SetAnimation(false); return; }
            if (IsShotStopped) return;
            // Strong rope commands own locomotion for this native tick. Fleeing
            // resumes when the rope slackens, the animal braces, or the grip ends.
            if (captureTarget != null && captureTarget.IsBeingDragged) return;
            float dt = Mathf.Clamp(deltaTime, 0, .08f);
            if (dt <= 0) return;
            IsMoving = false;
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
                    Mathf.Abs(next.y - surfacePoint.y) > area.maxStepHeight || BlockedByAnimal(next))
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
                if (blockedTime >= .6f) RecoverNavigation();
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
                : area.TryCreateRoute(surfacePoint, random, route, this);

        void RecoverNavigation()
        {
            route.Clear(); waypoint = 0; currentSpeed = blockedTime = stationaryTime = 0;
            IsYielding = false;
            // Replan around live bodies, not just the static trees/rocks.
            if (TryPlanRoute()) { NavigationRecoveryCount++; wait = 0; return; }
            var other = blockingAnimal;
            if (other == null || !other.isActiveAndEnabled || other.IsHidden)
            {
                other = null;
                float closest = float.PositiveInfinity;
                foreach (var candidate in area.Animals)
                {
                    if (candidate == null || candidate == this || !candidate.isActiveAndEnabled || candidate.IsHidden) continue;
                    float d = HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, candidate.transform.position);
                    float range = bodyRadius + candidate.bodyRadius + 2;
                    if (d < range * range && d < closest) { closest = d; other = candidate; }
                }
            }
            if (other != null && !other.IsYielding)
            {
                if (!other.CanYield && IsCaptureAttemptActive && FindEscapeRoute())
                { NavigationRecoveryCount++; return; }
                if (other.waypoint >= other.route.Count && !other.IsCaptureAttemptActive && other.TryYieldTo(this))
                { wait = .3f; return; }
                // Stable priority prevents both animals from mirroring the same retreat.
                // If the preferred side cannot move, the other side may yield instead.
                bool ownPriority = GetInstanceID() < other.GetInstanceID();
                if (ownPriority && TryYieldTo(other)) return;
                if (other.TryYieldTo(this)) { wait = .3f; return; }
                if (!ownPriority && TryYieldTo(other)) return;
            }
            if (other == null && IsCaptureAttemptActive && FindEscapeRoute())
            { NavigationRecoveryCount++; return; }
            // A sleeping/exhausted animal or temporarily occupied HidePoint may not move.
            // Retain the escape goal and retry; do not switch to a long wandering rest.
            wait = .3f;
        }

        bool CanYield => random != null && isActiveAndEnabled && !IsHidden && !IsSleeping && !IsYielding
            && (captureTarget == null || (!captureTarget.IsExhausted && !captureTarget.IsBeingDragged));

        bool TryYieldTo(HuntingWildlifeAgent other)
        {
            if (!CanYield) return false;
            var detour = new List<Vector3>();
            if (!area.TryCreateYieldRoute(surfacePoint, this, other, detour)) return false;
            route.Clear(); route.AddRange(detour); waypoint = 0;
            wait = blockedTime = stationaryTime = currentSpeed = 0;
            tripSpeed = moveSpeed * (IsCaptureAttemptActive ? FleeSpeedMultiplier : 1);
            IsYielding = true; NavigationRecoveryCount++;
            return true;
        }
        public bool ApplyRopePull(Vector3 requested, float dt)
        {
            if (captureTarget == null || !captureTarget.IsBound || !captureTarget.IsBeingDragged
                || IsHidden || !isActiveAndEnabled || dt <= 0 || Time.timeScale <= 0) return false;
            IsMoving = false;
            if (area.TrySampleSurface(requested, out var next, out var nextHabitat)
                && Mathf.Abs(next.y - surfacePoint.y) <= area.maxStepHeight
                && area.IsSegmentSafe(surfacePoint, next) && !BlockedByAnimal(next))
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
            route.Clear(); waypoint = 0; wait = currentSpeed = blockedTime = stationaryTime = 0;
            IsYielding = false; blockingAnimal = null;
            if (IsCaptureAttemptActive && captureTarget != null && !captureTarget.IsExhausted)
            { seekingRefuge = false; FindEscapeRoute(); refugeRetry = 1; }
        }
        void UpdateSleepState(bool immediate)
        {
            bool shouldSleep = dayNightCycle != null && dayNightCycle.IsWildlifeSleepTime && (!IsCaptureAttemptActive || IsHidden);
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
                + " | Hour=" + (dayNightCycle != null ? dayNightCycle.hour.ToString("F2") : "No clock") + " | Position=" + transform.position.ToString("F2"), this);
        }

        internal bool ApplyShotStop(float seconds)
        {
            if (!IsCaptureAttemptActive && !BeginCaptureAttempt()) return false;
            shotStoppedUntil = Time.timeAsDouble + seconds;
            IsMoving = false;
            currentSpeed = 0;
            SetAnimation(false);
            return true;
        }

        internal void ClearShotStop() => shotStoppedUntil = 0;

        // Shared by direct capture attempts and the nearby reaction to a rope loop.
        public bool BeginCaptureAttempt()
        {
            if (captureTarget != null && (captureTarget.IsExhausted || captureTarget.IsCollected)) return false;
            if (!Application.isPlaying || random == null || !isActiveAndEnabled || IsHidden || area == null || IsCaptureAttemptActive) return false;
            IsCaptureAttemptActive = true; CaptureAttemptCount++;
            UpdateSleepState(false);
            bool found = FindEscapeRoute(); refugeRetry = 1;
            Debug.Log("[Wildlife][Capture] Target=" + name + " | Attempt=" + CaptureAttemptCount
                + " | " + (found ? "Escaping to " + currentRefuge.id : "No reachable refuge; will retry"), this);
            return true;
        }
        bool FindEscapeRoute()
            => area.TryFindEscapeRefuge(surfacePoint, out var refuge, this) && BeginSeeking(refuge);

        public bool SeekRefuge(WildlifeRefugeKind kind)
        {
            if (!Application.isPlaying || random == null || IsHidden || area == null) return false;
            if (!area.TryGetNearestRefuge(surfacePoint, kind, out var refuge)) return false;
            IsCaptureAttemptActive = true;
            UpdateSleepState(false);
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
            hiddenEntryPoint = currentRefuge.exit; hiddenHabitat = CurrentHabitat;
            hiddenElapsed = 0; HiddenCheckCount = 0; LastReturnRoll = -1;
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
                + " | CheckEvery=" + area.hiddenCheckSeconds + "s | ReturnChance=" + area.hiddenReturnChance.ToString("P0"), this);
        }

        void TickHidden(float elapsed)
        {
            hiddenElapsed += elapsed;
            float interval = Mathf.Max(1, area.hiddenCheckSeconds);
            while (IsHidden && hiddenElapsed >= interval)
            {
                hiddenElapsed -= interval; HiddenCheckCount++;
                LastReturnRoll = hidingRandom.NextDouble();
                bool success = LastReturnRoll < area.hiddenReturnChance;
                Vector3 point = hiddenEntryPoint;
                bool returned = success && area.TryRevealPoint(hiddenEntryPoint, hiddenHabitat, this, out point);
                // Only a successful roll AND an unoccupied local surface can reveal an animal.
                if (returned)
                {
                    surfacePoint = point; CurrentHabitat = hiddenHabitat;
                    displayedHeight = TargetHeight();
                    ApplyPosition(0);
                    RestoreHiddenVisibility(); IsHidden = false;
                    IsCaptureAttemptActive = false; refugeRetry = 0;
                    UpdateSleepState(false);
                    hiddenElapsed = 0; wait = .45f; currentSpeed = 0; route.Clear(); waypoint = 0;
                    if (!IsSleeping) SetAnimation(false);
                }
                Debug.Log("[Wildlife][Return] " + name + " | Refuge=" + currentRefuge.id
                    + " | Check=" + HiddenCheckCount + " | Roll=" + LastReturnRoll.ToString("F3")
                    + " < " + area.hiddenReturnChance.ToString("F2") + " | "
                    + (returned ? "Returned" : (success ? "Exit occupied" : "Still hidden") + "; retry in " + interval.ToString("0.##") + "s"), this);
            }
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
        bool BlockedByAnimal(Vector3 next)
            => !area.IsAnimalSegmentClear(surfacePoint, next, this, out blockingAnimal);
        void SetAnimation(bool moving)
        {
            if (animator == null) return;
            // Reuse the body pose without changing the night-sleep state or eye layer.
            bool resting = IsShotStopped || (captureTarget != null && captureTarget.IsExhausted);
            int state = resting ? Sleep : IsSwimming ? Swim : moving ? Move : Idle;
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
