using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectZ.MapEdit
{
    public enum HuntingCaptureTool { Hand, Rope, Move }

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
        public float RopeStretch => IsPulling ? Mathf.Clamp01(RopeLength / NdsRopeRules.BreakDistance) : 0;
        public HuntingRopeState RopeState { get; private set; }
        public string Message { get; private set; } = "Circle and release. Then touch the roped animal again and drag.";
        public event Action<CaptureRecord> Captured;
        readonly List<Vector2> points = new List<Vector2>();
        readonly List<CaptureRecord> collected = new List<CaptureRecord>();
        readonly List<HuntingCaptureTarget> marked = new List<HuntingCaptureTarget>();
        HuntingCaptureInput input;
        double tickSecondsRemaining;
        Vector2 anchorOffset, lastMotionPointer;
        // Briefly bridge input samples; stationary holding must never become an automatic winch.
        const float PullInputGraceSeconds = .1f, PointerMotionThreshold = .5f;
        float pullInputSeconds;
        int dxQ12, dyQ12;
        bool tooLong;
        float PixelScale => Mathf.Max(.5f, Screen.height / 720f);

        void Awake() { input = GetComponent<HuntingCaptureInput>(); }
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
            if (keys.escapeKey.wasPressedThisFrame) { input.CancelPointer(); ReleaseRope(); }
        }
        void LateUpdate() => TickRope(Time.deltaTime);
        public void SelectTool(HuntingCaptureTool value)
        {
            input.CancelPointer(); tool = value;
            Message = value == HuntingCaptureTool.Rope ? "Circle and release. Then touch the roped animal again and drag."
                : value == HuntingCaptureTool.Hand ? "Tap an animal with 0 HP to collect it." : "Drag to move. Pinch or scroll to zoom.";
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
                // Check the observed input BEFORE it can be released or the animal
                // moves closer. A fast outward flick must not evade the next tick.
                if (MeasureRope() && NdsRopeRules.SquaredLength(dxQ12, dyQ12) > 25600L * 4096)
                    StepRope();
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
            // Original coordinates are 256x192 screen pixels, not world metres.
            // Use one isotropic scale so circles remain circles on wide viewports.
            Vector2 delta = (PointerPosition - RopeAnchor) * ((float)NdsRopeRules.ReferenceHeight / Mathf.Max(1, input.targetCamera.pixelHeight));
            RopeLength = delta.magnitude;
            dxQ12 = Mathf.RoundToInt(Mathf.Clamp(delta.x, -16384, 16384) * 4096);
            dyQ12 = Mathf.RoundToInt(Mathf.Clamp(delta.y, -16384, 16384) * 4096);
            return true;
        }
        public void TickRope(float seconds)
        {
            if (!IsPulling || Time.timeScale <= 0 || seconds <= 0 || !MeasureRope() || RopeState == null) return;
            double left = seconds;
            // Rope balance runs at 60 Hz. Locomotion spends fractional slices
            // of each tick at the render rate, including 120/144 Hz and slow motion.
            while (left > 0.0000001 && IsPulling && BoundTarget != null)
            {
                if (tickSecondsRemaining <= 0.0000001)
                {
                    if (!MeasureRope() || !StepRope()) break;
                    tickSecondsRemaining = 1.0 / NdsRopeRules.TicksPerSecond;
                }
                float dt = (float)Math.Min(left, tickSecondsRemaining);
                if (IsApplyingPull) dt = Mathf.Min(dt, pullInputSeconds);
                if (BoundTarget.IsBeingDragged && IsApplyingPull)
                {
                    if (input.TryRopePullStep(BoundTarget.Agent, PointerPosition, dt * BoundTarget.PullSpeedMultiplier, out var next))
                        BoundTarget.Agent.ApplyRopePull(next, dt);
                    else BoundTarget.Agent.ApplyRopePull(BoundTarget.Agent.transform.position, dt);
                }
                left -= dt; tickSecondsRemaining -= dt;
                pullInputSeconds = Mathf.Max(0, pullInputSeconds - dt);
                if (!IsApplyingPull) BoundTarget.SetRopeDragging(false);
            }
            if (IsPulling) MeasureRope();
        }
        bool StepRope()
        {
            if (RopeState == null || BoundTarget == null) return false;
            var target = BoundTarget;
            bool bracing = target.IsBracingAgainstRope;
            bool resistanceEvent = NdsRopeRules.SquaredLength(dxQ12, dyQ12) >= 1600L * 4096;
            float damage = RopeState.Step(dxQ12, dyQ12, target.ropeResistanceType, bracing, IsApplyingPull);
            target.Pull(this, damage);
            if (RopeState.IsBroken)
            {
                bool distance = NdsRopeRules.SquaredLength(dxQ12, dyQ12) > 25600L * 4096;
                target.Release(distance ? HuntingRopeReleaseReason.Overstretched : HuntingRopeReleaseReason.DurabilityDepleted);
                Message = distance ? "Rope snapped: stretched too far. Draw another loop." : "Rope snapped: durability ran out. Move closer to recover it next time.";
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
            if (tooLong || input.area == null || !IsClosedLoop(points, 18 * PixelScale, 48 * PixelScale)) return false;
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
            if (best == null) return false;
            BoundTarget = SelectedTarget = best;
            RopeState = null; IsPulling = false; tickSecondsRemaining = 0;
            points.Clear();
            Message = "Roped. Touch the animal again and drag to pull.";
            return true;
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
        {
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
