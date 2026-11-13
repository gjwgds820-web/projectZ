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
        [Min(.1f)] public float moveSpeed = 1.1f;
        [Min(30)] public float turnSpeed = 180;
        [Min(.1f)] public float bodyRadius = .65f;
        public Vector2 restSeconds = new Vector2(2, 5);
        [Tooltip("Marine species' root offset while swimming. Land species use -0.18 in water.")]
        public float surfaceOffset;
        public int randomSeed = 1;
        public bool IsMoving { get; private set; }
        public WildlifeHabitat CurrentHabitat { get; private set; }
        public bool IsSwimming => CurrentHabitat == WildlifeHabitat.Sea;
        public int SurfaceTransitions { get; private set; }
        public float DistanceTravelled { get; private set; }
        public int CompletedTrips { get; private set; }
        public int RemainingWaypoints => Mathf.Max(0, route.Count - waypoint);

        readonly List<Vector3> route = new List<Vector3>();
        System.Random random;
        Vector3 surfacePoint;
        int waypoint, currentAnimation;
        float wait, blockedTime, tripSpeed, phase, displayedHeight, currentSpeed, stationaryTime;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Move = Animator.StringToHash("Base Layer.Move");
        static readonly int Swim = Animator.StringToHash("Base Layer.Swim");
        static readonly int Blink = Animator.StringToHash("Eyes.Blink");
        static readonly int BodySpeed = Animator.StringToHash("BodySpeed");

        void OnEnable() { if (area != null) area.Register(this); }
        void OnDisable() { if (area != null) area.Unregister(this); }
        void Start()
        {
            if (area == null || !area.TryGetNearest(transform.position, habitat, out surfacePoint))
            {
                Debug.LogError("Wildlife has no connected navigation surface: " + name, this);
                enabled = false; return;
            }
            CurrentHabitat = habitat;
            if (area.TrySampleSurface(surfacePoint, out var surface, out var current))
            { surfacePoint = surface; CurrentHabitat = current; }
            random = new System.Random(randomSeed);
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
        }
        void Update() => Tick(Time.deltaTime);

        // Deterministic time step shared by the player loop and editor regression checks.
        internal void Tick(float deltaTime)
        {
            float dt = Mathf.Clamp(deltaTime, 0, .08f);
            if (dt <= 0) return;
            IsMoving = false;
            if (wait > 0)
            {
                wait -= dt;
                currentSpeed = 0;
                stationaryTime = 0;
                SetAnimation(false); ApplyPosition(dt); return;
            }
            if (waypoint >= route.Count)
            {
                if (!area.TryCreateRoute(surfacePoint, random, route))
                { wait = 1; currentSpeed = 0; SetAnimation(false); ApplyPosition(dt); return; }
                waypoint = 0;
                tripSpeed = moveSpeed * Mathf.Lerp(.85f, 1.15f, (float)random.NextDouble());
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
            float budget = currentSpeed * dt;
            float travelledThisFrame = 0;
            bool blocked = false;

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
            IsMoving = travelledThisFrame > .00001f;
            stationaryTime = IsMoving ? 0 : stationaryTime + dt;
            if (blocked)
            {
                currentSpeed = 0;
                blockedTime += dt;
                if (blockedTime > .7f + (randomSeed % 7) * .12f)
                { route.Clear(); waypoint = 0; wait = .2f + (float)random.NextDouble(); blockedTime = 0; }
            }
            else
            {
                blockedTime = 0;
                if (waypoint >= route.Count)
                {
                    CompletedTrips++;
                    wait = Mathf.Lerp(restSeconds.x, restSeconds.y, (float)random.NextDouble());
                    currentSpeed = 0;
                }
            }
            bool keepWalking = IsMoving || (wait <= 0 && waypoint < route.Count && stationaryTime < .15f);
            SetAnimation(keepWalking); ApplyPosition(dt);
        }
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
        {
            foreach (var other in area.Animals)
            {
                if (other == null || other == this || !other.isActiveAndEnabled) continue;
                float clearance = bodyRadius + other.bodyRadius + .12f;
                float before = HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, other.transform.position);
                float after = HuntingWildlifeArea.HorizontalDistanceSquared(next, other.transform.position);
                if (after < clearance * clearance && after < before) return true;
            }
            return false;
        }
        void SetAnimation(bool moving)
        {
            if (animator == null) return;
            int state = IsSwimming ? Swim : moving ? Move : Idle;
            if (currentAnimation != state)
            { animator.CrossFadeInFixedTime(state, .18f, 0); currentAnimation = state; }
            // Slow only Walk/Idle by 0.2. The independent blink layer stays at normal speed.
            float playback = IsSwimming ? (moving ? .8f : .4f) :
                moving ? Mathf.Clamp(tripSpeed / moveSpeed, .7f, 1.3f) - .2f : .8f;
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