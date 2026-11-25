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
        public HuntingWildlifeArea area;
        public Camera targetCamera;
        public CurvedWorldController curvedWorld;
        [SerializeField] HuntingSession session;
        [Min(1)] public float dragThresholdPixels = 12;
        [Min(0)] public float pickPaddingPixels = 5;
        public HuntingWildlifeAgent LastTarget { get; private set; }
        HuntingRopeCapture ropeCapture;
        HuntingRopeCapture Rope => ropeCapture != null ? ropeCapture : ropeCapture = GetComponent<HuntingRopeCapture>();
        internal bool AcceptsPlayerInput => session == null || !session.isActiveAndEnabled || session.Phase == HuntingSessionPhase.Hunting;
        public bool IsPointerCaptured => toolPointer || (Rope != null && Rope.OwnsPointer) || (tracking && !cancelled && pressedTarget != null);
        bool toolPointer, tracking, cancelled, touchGesture, waitForAllTouches, mouseDown;
        int fingerId;
        Vector2 pressPosition;
        HuntingWildlifeAgent pressedTarget;
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        sealed class PoseBounds
        {
            public Mesh mesh;
            public int frame = -1;
            public Bounds bounds;
        }
        readonly Dictionary<SkinnedMeshRenderer, PoseBounds> poseBounds = new Dictionary<SkinnedMeshRenderer, PoseBounds>();

        void OnEnable() { mouseDown = Mouse.current != null && Mouse.current.leftButton.isPressed; }
        void OnDisable()
        {
            CancelPointer(); touchGesture = waitForAllTouches = mouseDown = false;
            foreach (var pose in poseBounds.Values) if (pose.mesh != null) Destroy(pose.mesh);
            poseBounds.Clear();
        }
        void OnApplicationFocus(bool focused)
        {
            if (!focused) { CancelPointer(); touchGesture = waitForAllTouches = false; }
            // The click that focuses Game view can also begin the first rope stroke.
            mouseDown = !focused && Mouse.current != null && Mouse.current.leftButton.isPressed;
        }
        bool OverUI(Vector2 position)
        {
            if (EventSystem.current == null) return false;
            uiHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, uiHits);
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
            if (!AcceptsPlayerInput || Time.timeScale <= 0 || targetCamera == null || OverUI(position)) return;
            if (Rope != null)
            {
                if (Rope.tool == HuntingCaptureTool.Move) return;
                if (Rope.tool == HuntingCaptureTool.Gun)
                {
                    if (!targetCamera.pixelRect.Contains(position)) return;
                    toolPointer = true;
                    Rope.FireGun(position);
                    return;
                }
                if (Rope.tool == HuntingCaptureTool.Bait || Rope.tool == HuntingCaptureTool.Wire)
                {
                    if (!targetCamera.pixelRect.Contains(position)) return;
                    toolPointer = true;
                    pressPosition = position;
                    if (Rope.tool == HuntingCaptureTool.Bait) Rope.PlaceBait(position);
                    return;
                }
                if (Rope.tool == HuntingCaptureTool.Rope)
                {
                    Rope.BeginGesture(position);
                    return;
                }
                var animal = FindTarget(position);
                if (animal == null) return;
                toolPointer = true;
                // NDS hand dispatches collection or disturbance as soon as the target is pressed.
                if (Rope.TryCollect(animal) || animal.BeginCaptureAttempt()) LastTarget = animal;
                return;
            }
            tracking = true; pressPosition = position;
            pressedTarget = FindTarget(position);
        }
        public void MovePointer(Vector2 position)
        {
            if (!AcceptsPlayerInput || Time.timeScale <= 0) { CancelPointer(); return; }
            if (Rope != null && Rope.OwnsPointer) { Rope.MoveGesture(position); return; }
            if (Rope != null && Rope.tool == HuntingCaptureTool.Wire && (toolPointer || Rope.IsAimingWire))
            {
                if (toolPointer && (position - pressPosition).sqrMagnitude > dragThresholdPixels * dragThresholdPixels)
                    cancelled = true;
                Rope.AimWire(position);
                return;
            }
            if (tracking && (position - pressPosition).sqrMagnitude > dragThresholdPixels * dragThresholdPixels)
                cancelled = true;
        }
        public bool EndPointer(Vector2 position)
        {
            if (!AcceptsPlayerInput || Time.timeScale <= 0) { CancelPointer(); return false; }
            if (toolPointer && Rope != null && Rope.tool == HuntingCaptureTool.Wire)
            {
                MovePointer(position);
                bool isTap = !cancelled;
                ResetPointer();
                return isTap && Rope.TapWire(position);
            }
            if (Rope != null && Rope.OwnsPointer)
            {
                bool result = Rope.EndGesture(position);
                CancelPointer(); return result;
            }
            MovePointer(position);
            var target = pressedTarget;
            bool tap = IsPointerCaptured && !OverUI(position);
            ResetPointer();
            if (!tap || target == null) return false;
            if (!target.BeginCaptureAttempt()) return false;
            LastTarget = target; return true;
        }
        public void CancelPointer()
        {
            ResetPointer();
            if (Rope != null) Rope.CancelPlacement();
        }
        void ResetPointer()
        {
            toolPointer = tracking = cancelled = false;
            pressedTarget = null;
            if (Rope != null) Rope.CancelGesture();
        }
        void Update()
        {
            if (!AcceptsPlayerInput || Time.timeScale <= 0)
            {
                if (IsPointerCaptured || touchGesture || (Rope != null && Rope.IsAimingWire)) CancelPointer();
                touchGesture = waitForAllTouches = false;
                mouseDown = Mouse.current != null && Mouse.current.leftButton.isPressed;
                return;
            }
            int count = 0; TouchControl first = null, tracked = null;
            if (Touchscreen.current != null)
                foreach (var touch in Touchscreen.current.touches)
                {
                    if (touch.press.isPressed) { count++; if (first == null) first = touch; }
                    if (touchGesture && touch.touchId.ReadValue() == fingerId) tracked = touch;
                }
            if (count > 1) { CancelPointer(); touchGesture = false; waitForAllTouches = true; return; }
            if (waitForAllTouches) { if (count == 0) waitForAllTouches = false; return; }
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
                return;
            }
            if (first != null)
            {
                if (first.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Began)
                {
                    fingerId = first.touchId.ReadValue(); touchGesture = true;
                    BeginPointer(first.position.ReadValue());
                }
                return;
            }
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

        // An already-fired burst or pellet can travel behind HUD panels.
        internal HuntingWildlifeAgent FindProjectileTarget(Vector2 screen) => FindTarget(screen, false);

        HuntingWildlifeAgent FindTarget(Vector2 screen, bool respectUI)
        {
            if (area == null || targetCamera == null || !targetCamera.pixelRect.Contains(screen) || (respectUI && OverUI(screen))) return null;
            HuntingWildlifeAgent best = null; float nearest = float.PositiveInfinity;
            foreach (var animal in area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden) continue;
                if (!TryScreenBounds(animal, out var rect, out float distance)) continue;
                rect.xMin -= pickPaddingPixels; rect.xMax += pickPaddingPixels;
                rect.yMin -= pickPaddingPixels; rect.yMax += pickPaddingPixels;
                if (rect.Contains(screen) && distance < nearest) { nearest = distance; best = animal; }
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
            foreach (var renderer in animal.GetComponentsInChildren<Renderer>())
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
