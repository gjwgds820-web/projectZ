using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectZ.MapEdit
{
    public enum HuntingCaptureTool { Hand, Rope, Move, Gun }

    [DefaultExecutionOrder(20), DisallowMultipleComponent, RequireComponent(typeof(HuntingCaptureInput))]
    public sealed class HuntingRopeCapture : MonoBehaviour
    {
        [Serializable] public sealed class CaptureRecord
        {
            public string animalId, name;
            public WildlifeHabitat habitat;
        }
        public HuntingCaptureTool tool = HuntingCaptureTool.Rope;
        public NdsRopeGrade ropeGrade = NdsRopeGrade.DigiAlpha;
        public Sprite ropeIcon, handIcon;
        [SerializeField, Min(.01f)] float ropeBreakDistance = 5.1961524f;
        [SerializeField, Min(0)] int startingGunAmmo = 10;
        // Preserve the authored movement speed and alert radius when tuning rope length.
        const float WorldUnitsPerNativePixel = 12f / NdsRopeRules.BreakDistance;
        const float GunCooldownSeconds = 1f;
        const float GunStopSeconds = 1f;
        double nextGunShotTime;
        public int GunAmmo { get; private set; }
        public float GunCooldownRemaining => (float)Math.Max(0, nextGunShotTime - Time.timeAsDouble);
        public HuntingCaptureTarget BoundTarget { get; private set; }
        public HuntingCaptureTarget SelectedTarget { get; private set; }
        public IReadOnlyList<CaptureRecord> Collected => collected;
        public IReadOnlyList<HuntingCaptureTarget> MarkedTargets => marked;
        public IReadOnlyList<Vector2> Stroke => points;
        public bool OwnsPointer { get; private set; }
        public bool IsPulling { get; private set; }
        public bool IsApplyingPull => IsPulling && pullInputSeconds > .0001f;
        public bool IsRecovering => IsPulling && RopeState != null && RopeState.phase == NdsRopePhase.Slack;
        public Vector2 PointerPosition { get; private set; }
        public Vector2 RopeAnchor => BoundTarget == null ? PointerPosition
            : input.ProjectCapturePoint(BoundTarget.Agent.transform.position) + anchorOffset * input.targetCamera.pixelHeight;
        public float RopeLength { get; private set; }
        public float RopeBreakDistance => Mathf.Max(.01f, ropeBreakDistance);
        public float WorldDistance(float nativeDistance) => RopeBreakDistance * (nativeDistance / NdsRopeRules.BreakDistance);
        public float RopePullSpeed => NdsRopeRules.PullPixelsPerTick * NdsRopeRules.TicksPerSecond * WorldUnitsPerNativePixel;
        public HuntingRopeState RopeState { get; private set; }
        public string Message { get; private set; } = "Circle and release. Then touch the roped animal again and drag.";
        public event Action<CaptureRecord> Captured;
        readonly List<Vector2> points = new List<Vector2>();
        readonly List<CaptureRecord> collected = new List<CaptureRecord>();
        readonly List<HuntingCaptureTarget> marked = new List<HuntingCaptureTarget>();
        HuntingCaptureInput input;
        double tickSecondsRemaining;
        Vector2 anchorOffset;
        Vector2 lastMotionPointer;
        // Bridge input samples without turning a stationary hold into an automatic pull.
        const float PullInputGraceSeconds = .1f, PointerMotionThreshold = .5f;
        float pullInputSeconds;
        Vector3 worldPointer;
        long squaredReachQ12;
        bool tooLong;
        float PixelScale => Mathf.Max(.5f, Screen.height / 720f);

        void Awake()
        {
            input = GetComponent<HuntingCaptureInput>();
            GunAmmo = Mathf.Max(0, startingGunAmmo);
        }
        void OnDisable() { CancelGesture(); ReleaseRope(); }
        void OnApplicationFocus(bool focus) { if (!focus) CancelGesture(); }
        void Update()
        {
            if (BoundTarget != null && (!BoundTarget.IsBound || !BoundTarget.isActiveAndEnabled || BoundTarget.Agent.IsHidden))
            {
                bool escaped = BoundTarget.Agent.IsHidden || BoundTarget.LastReleaseReason == HuntingRopeReleaseReason.Escaped;
                CancelGesture(); BoundTarget = null;
                Message = escaped ? "The animal reached an escape route. Rope released." : "The target is unavailable. Rope released.";
            }
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.digit1Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Hand);
            if (keys.digit2Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Rope);
            if (keys.digit3Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Move);
            if (keys.digit4Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Gun);
            if (keys.escapeKey.wasPressedThisFrame) { input.CancelPointer(); ReleaseRope(); }
        }
        void LateUpdate() => TickRope(Time.deltaTime);
        public void SelectTool(HuntingCaptureTool value)
        {
            input.CancelPointer(); tool = value;
            Message = value switch
            {
                HuntingCaptureTool.Rope => "Circle and release. Then touch the roped animal again and drag.",
                HuntingCaptureTool.Hand => "Tap an animal with 0 HP to collect it.",
                HuntingCaptureTool.Gun => GunAmmo > 0 ? "Tap an animal to briefly stop it. Switch to ROPE to capture." : "No ammo left.",
                _ => "Drag to move. Pinch or scroll to zoom."
            };
        }
        internal void FireGun(Vector2 position)
        {
            if (GunAmmo == 0)
            {
                Message = "No ammo left.";
                return;
            }
            if (GunCooldownRemaining > 0)
            {
                Message = "Wait for the gun to be ready.";
                return;
            }

            GunAmmo--;
            nextGunShotTime = Time.timeAsDouble + GunCooldownSeconds;
            var animal = input.FindTarget(position);
            var target = animal != null ? animal.GetComponent<HuntingCaptureTarget>() : null;
            bool hit = target != null && !target.IsExhausted && !target.IsCollected && animal.ApplyShotStop(GunStopSeconds);
            SelectedTarget = hit ? target : null;
            Message = hit ? "Hit! Switch to ROPE to capture." : "Missed.";
        }
        public void ReleaseRope()
        {
            CancelGesture();
            for (int i = marked.Count - 1; i >= 0; i--) if (marked[i] != null) marked[i].Release();
            marked.Clear(); BoundTarget = null;
        }
        internal void RegisterMark(HuntingCaptureTarget target) { if (!marked.Contains(target)) marked.Add(target); }
        internal void UnregisterMark(HuntingCaptureTarget target)
        {
            marked.Remove(target);
            if (BoundTarget == target)
            {
                CancelGesture(); BoundTarget = null;
                if (target.LastReleaseReason == HuntingRopeReleaseReason.Escaped)
                    Message = "The animal reached an escape route. Rope released.";
            }
        }
        public bool BeginGesture(Vector2 position)
        {
            CancelGesture();
            if (tool != HuntingCaptureTool.Rope || Time.timeScale <= 0 || !input.targetCamera.pixelRect.Contains(position)) return false;
            OwnsPointer = true; PointerPosition = lastMotionPointer = position;
            // Enclosure (0x23) and retouch (0x69) are separate native input events.
            var touched = input.FindTarget(position);
            var markedTarget = touched != null ? touched.GetComponent<HuntingCaptureTarget>() : null;
            if (markedTarget != null && marked.Contains(markedTarget) && markedTarget.IsBound)
            {
                BoundTarget = SelectedTarget = markedTarget;
                touched.ClearShotStop();
                IsPulling = true;
                input.TryScreenBounds(touched, out var body, out _);
                anchorOffset = (body.center - input.ProjectCapturePoint(touched.transform.position)) / input.targetCamera.pixelHeight;
                RopeState = BoundTarget.GetOrCreateRope(ropeGrade);
                MeasureRope();
                Message = "Drag to pull. Move closer to recover rope durability.";
                return true;
            }
            points.Add(position);
            return true;
        }
        public void MoveGesture(Vector2 position)
        {
            if (!OwnsPointer || Time.timeScale <= 0) return;
            PointerPosition = position;
            if (IsPulling)
            {
                UpdatePullInput(position);
                CheckRopeReach();
                return;
            }
            if (!input.targetCamera.pixelRect.Contains(position) || input.IsOverUI(position))
            { Message = "Stroke cancelled outside the play area or over a button."; CancelGesture(); return; }
            if (points.Count > 0 && Vector2.Distance(points[points.Count - 1], position) < 2 * PixelScale) return;
            if (points.Count >= 512) { tooLong = true; return; }
            points.Add(position);
        }
        void UpdatePullInput(Vector2 position)
        {
            float scale = (float)NdsRopeRules.ReferenceHeight / Mathf.Max(1, input.targetCamera.pixelHeight);
            if ((position - lastMotionPointer).magnitude * scale < PointerMotionThreshold) return;
            // Both distances use the CURRENT animal anchor: animal motion cannot count as finger motion.
            float radial = (Vector2.Distance(position, RopeAnchor) - Vector2.Distance(lastMotionPointer, RopeAnchor)) * scale;
            if (radial > PointerMotionThreshold * .5f)
            { pullInputSeconds = PullInputGraceSeconds; }
            else if (radial < -PointerMotionThreshold * .5f)
            { pullInputSeconds = 0; BoundTarget.SetRopeDragging(false); }
            lastMotionPointer = position;
        }
        bool MeasureRope()
        {
            if (BoundTarget == null || !BoundTarget.IsBound || BoundTarget.Agent.IsHidden)
            { CancelGesture(); return false; }
            var anchor = BoundTarget.Agent.SurfacePosition;
            if (!input.TryRopeWorldPoint(PointerPosition, anchor.y, out worldPointer)) return false;
            RopeLength = Vector3.Distance(anchor, worldPointer);
            // The rule only needs distance. Convert the world length to the original Q12 scale.
            float reach = Mathf.Min(2f, RopeLength / RopeBreakDistance);
            int reachQ12 = Mathf.RoundToInt(reach * (NdsRopeRules.BreakDistance * 4096));
            squaredReachQ12 = NdsRopeRules.SquaredLength(reachQ12, 0);
            return true;
        }
        bool CheckRopeReach()
        {
            if (!MeasureRope()) return false;
            if (squaredReachQ12 <= NdsRopeRules.BreakDistanceSquaredQ12)
                return true;

            // Apply the distance break before a release or a remaining slice of pull movement.
            StepRope();
            return false;
        }
        public void TickRope(float seconds)
        {
            if (!IsPulling || Time.timeScale <= 0 || seconds <= 0 || RopeState == null) return;
            double left = seconds;
            // Rope balance runs at 60 Hz. Locomotion spends fractional slices
            // of each tick at the render rate, including 120/144 Hz and slow motion.
            while (left > 0.0000001 && IsPulling && BoundTarget != null)
            {
                if (!CheckRopeReach()) break;
                if (tickSecondsRemaining <= 0.0000001)
                {
                    if (!StepRope()) break;
                    tickSecondsRemaining = 1.0 / NdsRopeRules.TicksPerSecond;
                }
                float dt = (float)Math.Min(left, tickSecondsRemaining);
                if (IsApplyingPull) dt = Mathf.Min(dt, pullInputSeconds);
                if (BoundTarget.IsBeingDragged && IsApplyingPull)
                    PullTowardPointer(BoundTarget.Agent, dt);
                left -= dt; tickSecondsRemaining -= dt;
                pullInputSeconds = Mathf.Max(0, pullInputSeconds - dt);
                if (!IsApplyingPull) BoundTarget.SetRopeDragging(false);
            }
            if (IsPulling) CheckRopeReach();
        }
        void PullTowardPointer(HuntingWildlifeAgent agent, float dt)
        {
            var start = agent.SurfacePosition;
            var direction = worldPointer - start;
            direction.y = 0;
            float gap = WorldDistance(NdsRopeRules.PullDestinationGap);
            var destination = RopeLength > gap ? start + direction * (1f - gap / RopeLength) : start;
            agent.ApplyRopePull(Vector3.MoveTowards(start, destination, RopePullSpeed * BoundTarget.PullSpeedMultiplier * dt), dt);
        }
        bool StepRope()
        {
            if (RopeState == null || BoundTarget == null) return false;
            var target = BoundTarget;
            bool bracing = target.IsBracingAgainstRope;
            bool resistanceEvent = squaredReachQ12 >= NdsRopeRules.TautDistanceSquaredQ12;
            float damage = RopeState.StepAtDistance(squaredReachQ12, target.ropeResistanceType, bracing, IsApplyingPull);
            target.Pull(this, damage);
            if (RopeState.IsBroken)
            {
                bool distance = squaredReachQ12 > NdsRopeRules.BreakDistanceSquaredQ12;
                target.Release(distance ? HuntingRopeReleaseReason.Overstretched : HuntingRopeReleaseReason.DurabilityDepleted, RopeLength);
                string reason = distance ? "Rope snapped: stretched too far." : "Rope snapped: durability ran out.";
                Message = reason + (target.IsExhausted ? " Select HAND to collect." : " Draw another loop.");
                return false;
            }
            bool drag = IsApplyingPull && RopeState.phase == NdsRopePhase.Strong && !bracing;
            target.SetRopeDragging(drag);
            target.TickRopeResistance(resistanceEvent);
            Message = target.IsExhausted ? "Ready! Release, select HAND, then tap the animal."
                : IsRecovering ? "Rope recovering. Drag outward to pull."
                : !IsApplyingPull ? "Holding only. Drag outward to pull; the animal can still escape."
                : RopeState.phase == NdsRopePhase.Strong ? "Strong pull! Move closer before the rope runs out."
                : "Pulling. Move closer to recover rope durability.";
            return true;
        }
        public bool EndGesture(Vector2 position)
        {
            if (!OwnsPointer) return false;
            MoveGesture(position);
            if (!OwnsPointer) return false;
            bool success = IsPulling;
            if (!IsPulling)
            {
                success = TryBindLoop();
                if (!success) Message = "Draw around the animal. Rough circles and ovals work.";
            }
            bool exhausted = BoundTarget != null && BoundTarget.IsExhausted;
            CancelGesture();
            if (success) Message = exhausted ? "Ready! Select HAND, then tap the animal." : "Roped. Touch the animal again and drag to pull.";
            return success;
        }
        bool TryBindLoop()
        {
            if (tooLong || input.area == null || !IsClosedLoop(points, 18 * PixelScale, 48 * PixelScale, out var center)) return false;
            HuntingCaptureTarget best = null; float nearest = float.PositiveInfinity;
            foreach (var animal in input.area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden
                    || !input.TryScreenBounds(animal, out var rect, out float depth)) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target == null || target.IsExhausted || target.IsCollected) continue;
                // Judge enclosure, not how closely the stroke resembles a perfect circle.
                // 270 degrees accepts a modest gap, but a swipe or half-circle cannot catch.
                if (!EnclosesBody(points, rect)) continue;
                if (!target.Bind(this)) continue;
                if (depth < nearest) { best = target; nearest = depth; }
            }
            AlertNearby(center, best);
            if (best == null) return false;
            BoundTarget = SelectedTarget = best;
            RopeState = null; IsPulling = false; tickSecondsRemaining = 0;
            points.Clear();
            Message = "Roped. Touch the animal again and drag to pull.";
            return true;
        }
        void AlertNearby(Vector2 screenCenter, HuntingCaptureTarget enclosed)
        {
            float height = enclosed != null ? enclosed.Agent.SurfacePosition.y
                : input.curvedWorld != null ? input.curvedWorld.groundHeight : 0;
            if (!input.TryRopeWorldPoint(screenCenter, height, out var center)) return;
            bool hit = enclosed != null;
            float awakeRadius = (hit ? NdsRopeRules.BindAlertDistance : NdsRopeRules.MissAlertDistance) * WorldUnitsPerNativePixel;
            float sleepingRadius = (hit ? NdsRopeRules.MissAlertDistance : NdsRopeRules.QuietAlertDistance) * WorldUnitsPerNativePixel;
            // The enclosure broadcasts once on release. The receiver tests the
            // distance from the stroke center and reacts without getting roped.
            foreach (var animal in input.area.Animals)
            {
                if (animal == null || animal.IsCaptureAttemptActive || animal.IsHidden || animal.IsShotStopped) continue;
                float radius = animal.IsSleeping ? sleepingRadius : awakeRadius;
                if (HuntingWildlifeArea.HorizontalDistanceSquared(center, animal.SurfacePosition) < radius * radius)
                    animal.BeginCaptureAttempt();
            }
        }
        public void CancelGesture()
        {
            // End the grip; the target retains its marker and remaining rope durability.
            if (BoundTarget != null) BoundTarget.EndRopePull();
            OwnsPointer = IsPulling = tooLong = false;
            RopeLength = 0; points.Clear(); RopeState = null; tickSecondsRemaining = 0;
            pullInputSeconds = 0;
        }
        public bool TryCollect(HuntingWildlifeAgent animal)
        {
            if (tool != HuntingCaptureTool.Hand || animal == null) return false;
            var target = animal.GetComponent<HuntingCaptureTarget>();
            SelectedTarget = target;
            if (target == null || !target.IsExhausted || target.IsCollected) return false;
            var record = new CaptureRecord { animalId = animal.animalId, name = animal.name, habitat = animal.habitat };
            if (!target.Collect()) return false;
            collected.Add(record); SelectedTarget = null;
            Message = "Collected " + record.animalId + "! Total: " + collected.Count;
            Debug.Log("[Wildlife][Collected] " + record.animalId + " | Session total=" + collected.Count, this);
            Captured?.Invoke(record);
            return true;
        }
        public static bool IsClosedLoop(IReadOnlyList<Vector2> polygon, float closeDistance, float minimumLength)
            => IsClosedLoop(polygon, closeDistance, minimumLength, out _);

        static bool IsClosedLoop(IReadOnlyList<Vector2> polygon, float closeDistance, float minimumLength, out Vector2 center)
        {
            center = default;
            if (polygon.Count < 5) return false;
            float length = 0, twiceArea = 0;
            Vector2 min = polygon[0], max = polygon[0];
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i]; var b = polygon[(i + 1) % polygon.Count];
                if (i + 1 < polygon.Count) length += Vector2.Distance(a, b);
                twiceArea += a.x * b.y - b.x * a.y;
                min = Vector2.Min(min, a); max = Vector2.Max(max, a);
            }
            center = (min + max) * .5f;
            float gap = Vector2.Distance(polygon[0], polygon[polygon.Count - 1]);
            float allowedGap = Mathf.Max(closeDistance, Mathf.Max(max.x - min.x, max.y - min.y) * .75f);
            return length >= minimumLength && gap <= Mathf.Min(allowedGap, length * .32f)
                && Mathf.Abs(twiceArea) >= minimumLength * minimumLength * .035f;
        }
        public static bool EnclosesBody(IReadOnlyList<Vector2> polygon, Rect body)
        {
            if (!Contains(polygon, body.center)) return false;
            float sweep = 0;
            for (int i = 1; i < polygon.Count; i++)
                sweep += Vector2.SignedAngle(polygon[i - 1] - body.center, polygon[i] - body.center);
            if (Mathf.Abs(sweep) < 270) return false;
            int contained = 0;
            if (Contains(polygon, body.center + Vector2.right * body.width * .2f)) contained++;
            if (Contains(polygon, body.center - Vector2.right * body.width * .2f)) contained++;
            if (Contains(polygon, body.center + Vector2.up * body.height * .2f)) contained++;
            if (Contains(polygon, body.center - Vector2.up * body.height * .2f)) contained++;
            return contained >= 3;
        }
        public static bool Contains(IReadOnlyList<Vector2> polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var a = polygon[i]; var b = polygon[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }
    }
}
