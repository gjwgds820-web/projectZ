using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    public sealed class HuntingWildlifeAgent : MonoBehaviour
    {
        public string animalId;
        public HuntingWildlifeArea area;
        public WildlifeHabitat habitat;
        public Animator animator;
        [Min(.1f)] public float moveSpeed = 1.1f;
        [Min(30)] public float turnSpeed = 180;
        [Min(.1f)] public float bodyRadius = .65f;
        public Vector2 restSeconds = new Vector2(2, 5);
        [Tooltip("Root height relative to the surface; marine bodies sit partly in water.")]
        public float surfaceOffset;
        public int randomSeed = 1;
        public bool IsMoving { get; private set; }
        public float DistanceTravelled { get; private set; }
        public int CompletedTrips { get; private set; }
        public int RemainingWaypoints => Mathf.Max(0, route.Count - waypoint);

        readonly List<Vector3> route = new List<Vector3>();
        System.Random random;
        Vector3 surfacePoint;
        int waypoint, currentAnimation;
        float wait, blockedTime, tripSpeed, phase;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Move = Animator.StringToHash("Base Layer.Move");
        static readonly int Blink = Animator.StringToHash("Eyes.Blink");

        void OnEnable() { if (area != null) area.Register(this); }
        void OnDisable() { if (area != null) area.Unregister(this); }
        void Start()
        {
            if (area == null || !area.TryGetNearest(transform.position, habitat, out surfacePoint))
            {
                Debug.LogError("Wildlife has no connected navigation surface: " + name, this);
                enabled = false; return;
            }
            random = new System.Random(randomSeed);
            phase = (float)random.NextDouble() * Mathf.PI * 2;
            wait = .2f + (float)random.NextDouble() * 1.4f;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                currentAnimation = habitat == WildlifeHabitat.Sea ? Move : Idle;
                animator.Play(currentAnimation, 0, (float)random.NextDouble());
                if (animator.layerCount > 1) animator.Play(Blink, 1, (float)random.NextDouble());
            }
            ApplyPosition();
        }
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .08f);
            IsMoving = false;
            if (wait > 0)
            {
                wait -= dt; SetAnimation(false); ApplyPosition(); return;
            }
            if (waypoint >= route.Count)
            {
                if (!area.TryCreateRoute(surfacePoint, habitat, random, route)) { wait = 1; return; }
                waypoint = 0;
                tripSpeed = moveSpeed * Mathf.Lerp(.85f, 1.15f, (float)random.NextDouble());
            }
            Vector3 target = route[waypoint];
            Vector3 direction = target - surfacePoint; direction.y = 0;
            if (direction.sqrMagnitude < .0025f)
            {
                waypoint++;
                if (waypoint >= route.Count)
                {
                    CompletedTrips++;
                    wait = Mathf.Lerp(restSeconds.x, restSeconds.y, (float)random.NextDouble());
                }
                SetAnimation(false); ApplyPosition(); return;
            }
            Quaternion facing = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, turnSpeed * dt);
            float angle = Quaternion.Angle(transform.rotation, facing);
            float speed = tripSpeed * Mathf.Clamp01(1 - angle / 85);
            Vector3 next = Vector3.MoveTowards(surfacePoint, target, speed * dt);
            bool blocked = false;
            foreach (var other in area.Animals)
            {
                if (other == null || other == this || !other.isActiveAndEnabled || other.habitat != habitat) continue;
                float clearance = bodyRadius + other.bodyRadius + .12f;
                float before = HuntingWildlifeArea.HorizontalDistanceSquared(surfacePoint, other.transform.position);
                float after = HuntingWildlifeArea.HorizontalDistanceSquared(next, other.transform.position);
                if (after < clearance * clearance && after < before) { blocked = true; break; }
            }
            if (blocked)
            {
                blockedTime += dt;
                if (blockedTime > .7f + (randomSeed % 7) * .12f)
                { route.Clear(); waypoint = 0; wait = .2f + (float)random.NextDouble(); blockedTime = 0; }
            }
            else
            {
                blockedTime = 0;
                float travelled = Vector3.Distance(surfacePoint, next);
                DistanceTravelled += travelled; IsMoving = travelled > .0001f;
                surfacePoint = next;
            }
            SetAnimation(IsMoving); ApplyPosition();
        }
        void SetAnimation(bool moving)
        {
            if (animator == null) return;
            int state = moving || habitat == WildlifeHabitat.Sea ? Move : Idle;
            if (currentAnimation != state)
            { animator.CrossFadeInFixedTime(state, .18f, 0); currentAnimation = state; }
            animator.speed = habitat == WildlifeHabitat.Sea ? (moving ? .8f : .4f) :
                moving ? Mathf.Clamp(tripSpeed / moveSpeed, .7f, 1.3f) : 1;
        }
        void ApplyPosition()
        {
            float bob = habitat == WildlifeHabitat.Sea ? Mathf.Sin(Time.time * 1.8f + phase) * .035f : 0;
            transform.position = surfacePoint + Vector3.up * (surfaceOffset + bob);
        }
        void OnDrawGizmosSelected()
        {
            Gizmos.color = habitat == WildlifeHabitat.Sea ? Color.cyan : Color.green;
            Gizmos.DrawWireSphere(transform.position, bodyRadius);
            if (!Application.isPlaying) return;
            Vector3 last = transform.position;
            for (int i = waypoint; i < route.Count; i++)
            { Gizmos.DrawLine(last, route[i]); last = route[i]; }
        }
    }
}
