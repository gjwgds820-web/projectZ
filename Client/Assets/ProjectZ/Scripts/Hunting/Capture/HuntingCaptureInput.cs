using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(-50), DisallowMultipleComponent]
    public sealed class HuntingCaptureInput : MonoBehaviour
    {
        enum PointerAction { None, ImmediateTool, WireTap, LegacyTap }

        public HuntingWildlifeArea area;
        public Camera targetCamera;
        public CurvedWorldController curvedWorld;
        [SerializeField] HuntingSession session;
        [Min(1)] public float dragThresholdPixels = 12;
        [Min(0)] public float pickPaddingPixels = 5;
        public HuntingWildlifeAgent LastTarget { get; private set; }
        HuntingRopeCapture ropeCapture;
        HuntingRopeCapture Rope => ropeCapture != null ? ropeCapture : ropeCapture = GetComponent<HuntingRopeCapture>();
        internal bool AcceptsPlayerInput => !modalInputBlocked
            && (Rope == null || Rope.Tutorial == null || Rope.Tutorial.AllowsInput)
            && (session == null || !session.isActiveAndEnabled || session.Phase == HuntingSessionPhase.Hunting);
        // The guided hunt tracks its target while still accepting rope gestures.
        internal bool AcceptsCameraInput => AcceptsPlayerInput && (Rope == null || Rope.Tutorial == null);
        public bool IsPointerCaptured => pointerAction is PointerAction.ImmediateTool or PointerAction.WireTap
            || (Rope != null && Rope.OwnsPointer)
            || (pointerAction == PointerAction.LegacyTap && !dragged && pressedTarget != null);
        PointerAction pointerAction;
        bool modalInputBlocked, dragged, touchGesture, waitForAllTouches, mouseDown;
        int fingerId;
        Vector2 pressPosition;
        HuntingWildlifeAgent pressedTarget;
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        readonly List<Renderer> renderers = new List<Renderer>(4);
        readonly List<(HuntingWildlifeAgent animal, Rect bounds, float distance)> projected = new(32);
        PointerEventData uiPointer;
        EventSystem uiEvents;
        readonly Queue<Vector2> nativeHandPresses = new Queue<Vector2>();
        sealed class PoseBounds
        {
            public Mesh mesh;
            public int frame = -1;
            public Bounds bounds;
        }
        readonly Dictionary<SkinnedMeshRenderer, PoseBounds> poseBounds = new Dictionary<SkinnedMeshRenderer, PoseBounds>();

        void OnEnable() => SyncMouseButton();

        void OnDisable()
        {
            CancelPointer();
            touchGesture = waitForAllTouches = mouseDown = false;
            foreach (var pose in poseBounds.Values) if (pose.mesh != null) Destroy(pose.mesh);
            poseBounds.Clear();
            renderers.Clear();
            projected.Clear();
            uiEvents = null;
            uiPointer = null;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) { CancelPointer(); touchGesture = waitForAllTouches = false; }
            // The click that focuses Game view can also begin the first rope stroke.
            mouseDown = !focused && Mouse.current != null && Mouse.current.leftButton.isPressed;
        }

        internal void SetModalInputBlocked(bool blocked)
        {
            if (modalInputBlocked == blocked) return;
            modalInputBlocked = blocked;
            if (blocked) CancelPointer();
            SyncMouseButton();
        }

        void SyncMouseButton() => mouseDown = Mouse.current != null && Mouse.current.leftButton.isPressed;

        bool OverUI(Vector2 position)
        {
            var events = EventSystem.current;
            if (events == null) return false;
            if (events != uiEvents)
            {
                uiEvents = events;
                uiPointer = new PointerEventData(events);
            }
            uiPointer.Reset();
            uiPointer.position = position;
            uiHits.Clear();
            events.RaycastAll(uiPointer, uiHits);
            foreach (var hit in uiHits)
                if (hit.module is UnityEngine.UI.GraphicRaycaster) return true;
            // Cover UI layout changes before the next EventSystem/render update as well.
            foreach (var caster in Object.FindObjectsByType<UnityEngine.UI.GraphicRaycaster>(FindObjectsSortMode.None))
            {
                if (!caster.isActiveAndEnabled) continue;
                var canvas = caster.GetComponent<Canvas>();
                if (!canvas.isActiveAndEnabled) continue;
                var graphics = UnityEngine.UI.GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);
                for (int n = 0; n < graphics.Count; n++)
                {
                    var graphic = graphics[n];
                    if (graphic.isActiveAndEnabled && graphic.raycastTarget && !graphic.canvasRenderer.cull
                        && RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform, position, caster.eventCamera, graphic.raycastPadding)
                        && graphic.Raycast(position, caster.eventCamera)) return true;
                }
            }
            return false;
        }
        public bool IsOverUI(Vector2 position) => OverUI(position);
        public void BeginPointer(Vector2 position)
        {
            ResetPointer();
            if (!AcceptsPlayerInput || Time.timeScale <= 0 || targetCamera == null
                || !targetCamera.pixelRect.Contains(position) || OverUI(position)) return;

            var capture = Rope;
            if (capture == null)
            {
                pointerAction = PointerAction.LegacyTap;
                pressPosition = position;
                pressedTarget = FindTarget(position, false);
                return;
            }

            // Native decoy preview reads the next touch-down edge (0x0210DC9A),
            // not release or a continuously held pointer. Other equipped tools
            // still receive that press; selecting the decoy itself does not place a second one.
            var gear = capture.FieldGear;
            if (gear != null && gear.HasDecoyPreview
                && TryRopeWorldPoint(position, gear.DecoyPreviewPosition.y, out var decoyAim)
                && gear.TryCommitDecoyDirection(decoyAim)
                && capture.tool == HuntingCaptureTool.Bait
                && (capture.BaitKind == HuntingFieldItemKind.Decoy || capture.BaitKind == HuntingFieldItemKind.DecoyEV))
            {
                pointerAction = PointerAction.ImmediateTool;
                return;
            }

            switch (capture.tool)
            {
                case HuntingCaptureTool.Gun:
                    pointerAction = PointerAction.ImmediateTool;
                    capture.FireGun(position);
                    break;
                case HuntingCaptureTool.Bait:
                    pointerAction = PointerAction.ImmediateTool;
                    capture.PlaceBait(position);
                    break;
                case HuntingCaptureTool.Wire:
                    pointerAction = PointerAction.WireTap;
                    pressPosition = position;
                    break;
                case HuntingCaptureTool.Rope:
                    capture.BeginGesture(position);
                    break;
                case HuntingCaptureTool.Hand:
                    pointerAction = PointerAction.ImmediateTool;
                    // Native Hand controller (+54,2116F68) runs after the actor
                    // manager and loadout controllers (2120E40). Picking and READY
                    // are evaluated in that phase, not early during input sampling.
                    nativeHandPresses.Enqueue(position);
                    break;
            }
        }

        internal void TickNativeHandForSession()
        {
            if (nativeHandPresses.Count == 0) return;
            var position = nativeHandPresses.Dequeue();
            var capture = Rope;
            if (!AcceptsPlayerInput || Time.timeScale <= 0 || capture == null || capture.tool != HuntingCaptureTool.Hand
                || targetCamera == null || !targetCamera.pixelRect.Contains(position) || OverUI(position)) return;
            var animal = capture.Tutorial == null ? FindTarget(position, false) : capture.Tutorial.PickTarget(position);
            if (animal == null) return;
            // READY22 collects. NonREADY33 is presentation-only: the selected HUD
            // target is a3D visual adapter and must never manufacture flee8/READY11.
            capture.TryCollect(animal);
            LastTarget = animal;
        }

        public void MovePointer(Vector2 position)
        {
            if (!AcceptsPlayerInput || Time.timeScale <= 0) { CancelPointer(); return; }
            var capture = Rope;
            if (capture != null && capture.OwnsPointer)
            {
                capture.MoveGesture(position);
                return;
            }
            if (pointerAction is PointerAction.LegacyTap or PointerAction.WireTap)
                dragged |= (position - pressPosition).sqrMagnitude > dragThresholdPixels * dragThresholdPixels;
            if (capture != null && capture.IsAimingWire) capture.AimWire(position);
        }

        public bool EndPointer(Vector2 position)
        {
            if (!AcceptsPlayerInput || Time.timeScale <= 0)
            {
                CancelPointer();
                return false;
            }

            var capture = Rope;
            if (capture != null && capture.OwnsPointer)
            {
                bool completed = capture.EndGesture(position);
                ResetPointer();
                return completed;
            }

            MovePointer(position);
            var action = pointerAction;
            var isTap = !dragged;
            var target = pressedTarget;
            ResetPointer();
            if (!isTap) return false;
            if (action == PointerAction.WireTap)
                return capture != null && capture.tool == HuntingCaptureTool.Wire && capture.TapWire(position);
            if (action != PointerAction.LegacyTap || target == null || OverUI(position) || !target.BeginCaptureAttempt())
                return false;
            LastTarget = target;
            return true;
        }

        public void CancelPointer()
        {
            nativeHandPresses.Clear();
            ResetPointer();
            var capture = Rope;
            if (capture != null) capture.CancelPlacement();
        }

        void ResetPointer()
        {
            pointerAction = PointerAction.None;
            dragged = false;
            pressedTarget = null;
            var capture = Rope;
            if (capture != null && capture.OwnsPointer) capture.CancelGesture();
        }

        void Update()
        {
            if (!AcceptsPlayerInput || Time.timeScale <= 0)
            {
                if (IsPointerCaptured || touchGesture || (Rope != null && Rope.IsAimingWire)) CancelPointer();
                touchGesture = waitForAllTouches = false;
                SyncMouseButton();
                return;
            }
            // A touch gesture owns this frame, including its release and multi-touch cancellation.
            if (UpdateTouch()) SyncMouseButton();
            else UpdateMouse();
        }

        bool UpdateTouch()
        {
            int count = 0; TouchControl first = null, tracked = null;
            if (Touchscreen.current != null)
                foreach (var touch in Touchscreen.current.touches)
                {
                    if (touch.press.isPressed) { count++; if (first == null) first = touch; }
                    if (touchGesture && touch.touchId.ReadValue() == fingerId) tracked = touch;
                }
            if (count > 1)
            {
                CancelPointer();
                touchGesture = false;
                waitForAllTouches = true;
                return true;
            }
            if (waitForAllTouches)
            {
                if (count == 0) waitForAllTouches = false;
                return true;
            }
            if (touchGesture)
            {
                if (tracked != null && tracked.press.isPressed) MovePointer(tracked.position.ReadValue());
                else
                {
                    if (tracked != null && tracked.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Ended)
                        EndPointer(tracked.position.ReadValue());
                    else CancelPointer();
                    touchGesture = false;
                }
                return true;
            }
            if (first == null) return false;
            if (first.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Began)
            {
                fingerId = first.touchId.ReadValue();
                touchGesture = true;
                BeginPointer(first.position.ReadValue());
            }
            return true;
        }

        void UpdateMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 p = mouse.position.ReadValue();
            bool down = mouse.leftButton.isPressed;
            if (down && !mouseDown) BeginPointer(p);
            if (down || (Rope != null && Rope.IsAimingWire && mouse.delta.ReadValue().sqrMagnitude > 0)) MovePointer(p);
            if (!down && mouseDown) EndPointer(p);
            mouseDown = down;
        }
        public HuntingWildlifeAgent FindTarget(Vector2 screen) => FindTarget(screen, true);

        HuntingWildlifeAgent FindTarget(Vector2 screen, bool respectUI)
        {
            if (area == null || targetCamera == null || !targetCamera.pixelRect.Contains(screen) || (respectUI && OverUI(screen))) return null;
            ProjectTargets();
            return PickProjectedTarget(screen);
        }

        // All pellets in a single shot sample the same poses and camera. Refresh on
        // every new shot or tap, including when the camera moved in the same frame.
        internal void ProjectTargets()
        {
            projected.Clear();
            if (area == null || targetCamera == null) return;
            foreach (var animal in area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden) continue;
                if (!TryScreenBounds(animal, out var rect, out float distance)) continue;
                rect.xMin -= pickPaddingPixels; rect.xMax += pickPaddingPixels;
                rect.yMin -= pickPaddingPixels; rect.yMax += pickPaddingPixels;
                projected.Add((animal, rect, distance));
            }
        }

        // The initial aim already passed the HUD gate. Spread can land behind a panel.
        internal HuntingWildlifeAgent PickProjectedTarget(Vector2 screen)
        {
            if (targetCamera == null || !targetCamera.pixelRect.Contains(screen)) return null;
            HuntingWildlifeAgent best = null; float nearest = float.PositiveInfinity;
            foreach (var candidate in projected)
                if (candidate.distance < nearest && candidate.bounds.Contains(screen))
                {
                    nearest = candidate.distance;
                    best = candidate.animal;
                }
            return best;
        }
        public Vector2 ProjectCapturePoint(Vector3 world)
            => targetCamera.WorldToScreenPoint(curvedWorld != null && curvedWorld.isActiveAndEnabled ? curvedWorld.BendPoint(world) : world);
        internal bool TryGetFieldPoint(Vector2 pointer, out Vector3 surface, out WildlifeHabitat habitat)
        {
            surface = default;
            habitat = default;
            return area != null && targetCamera != null && targetCamera.pixelRect.Contains(pointer) && !OverUI(pointer)
                && TryRopeWorldPoint(pointer, area.map != null ? area.map.transform.position.y : 0, out var point)
                && area.TrySampleSurface(point, out surface, out habitat);
        }
        public bool TryRopeWorldPoint(Vector2 pointer, float anchorHeight, out Vector3 point)
        {
            point = default;
            if (targetCamera == null) return false;
            var ray = targetCamera.ScreenPointToRay(pointer);
            if (!TryRopePlane(ray, anchorHeight, out point)) return false;

            // Outside navigable terrain, the anchor-height plane still lets the rope stretch and snap.
            var candidate = point;
            for (int i = 0; i < 3 && area != null; i++)
            {
                if (!area.TrySampleSurface(candidate, out var surface, out _)) break;
                if (Mathf.Abs(surface.y - candidate.y) < .001f)
                {
                    point = surface;
                    break;
                }
                if (!TryRopePlane(ray, surface.y, out candidate)) break;
                point = candidate; // Keep the last valid intersection if the iteration limit is reached.
            }
            return true;
        }
        bool TryRopePlane(Ray ray, float height, out Vector3 point)
        {
            if (curvedWorld != null && curvedWorld.isActiveAndEnabled && curvedWorld.TryGroundPoint(ray, height, out point))
                return true;
            var plane = new Plane(Vector3.up, new Vector3(0, height, 0));
            bool hit = plane.Raycast(ray, out float distance);
            point = hit ? ray.GetPoint(distance) : default;
            return hit;
        }
        public bool TryScreenBounds(HuntingWildlifeAgent animal, out Rect rect, out float distance)
        {
            rect = default; distance = float.PositiveInfinity;
            if (animal == null || animal.IsHidden || targetCamera == null) return false;
            Vector2 min = Vector2.one * float.PositiveInfinity, max = Vector2.one * float.NegativeInfinity;
            bool found = false;
            animal.GetComponentsInChildren(false, renderers);
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled || renderer.forceRenderingOff) continue;
                // Renderer.bounds is expanded for curved-world culling, so use actual local bounds.
                var b = renderer.localBounds;
                // Imported skin bounds contain every animation and can be far off the visible body.
                // Cache the current posed mesh once per frame, shared by picking, loops and the HUD.
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    if (!poseBounds.TryGetValue(skin, out var pose))
                    {
                        pose = new PoseBounds { mesh = new Mesh { name = "CapturePoseBounds", hideFlags = HideFlags.DontSave } };
                        poseBounds.Add(skin, pose);
                    }
                    if (pose.frame != Time.frameCount)
                    {
                        // Include the renderer scale correction for imported FBX rigs (often scale 100).
                        skin.BakeMesh(pose.mesh, true); pose.mesh.RecalculateBounds();
                        pose.bounds = pose.mesh.bounds; pose.frame = Time.frameCount;
                    }
                    b = pose.bounds;
                }
                for (int i = 0; i < 8; i++)
                {
                    var local = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var world = renderer.transform.TransformPoint(local);
                    if (curvedWorld != null && curvedWorld.isActiveAndEnabled) world = curvedWorld.BendPoint(world);
                    var p = targetCamera.WorldToScreenPoint(world);
                    if (p.z <= targetCamera.nearClipPlane || p.z >= targetCamera.farClipPlane) continue;
                    min = Vector2.Min(min, p); max = Vector2.Max(max, p);
                    distance = Mathf.Min(distance, p.z); found = true;
                }
            }
            if (found) rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return found;
        }
    }
}
