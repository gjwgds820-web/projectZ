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
        [Min(1)] public float dragThresholdPixels = 12;
        [Min(0)] public float pickPaddingPixels = 5;
        public HuntingWildlifeAgent LastTarget { get; private set; }
        HuntingRopeCapture ropeCapture;
        HuntingRopeCapture Rope => ropeCapture != null ? ropeCapture : ropeCapture = GetComponent<HuntingRopeCapture>();
        public bool IsPointerCaptured => (Rope != null && Rope.OwnsPointer) || (tracking && !cancelled && pressedTarget != null);
        bool tracking, cancelled, touchGesture, waitForAllTouches, mouseDown;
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
            CancelPointer();
            if (Time.timeScale <= 0 || OverUI(position)) return;
            if (Rope != null)
            {
                if (Rope.tool == HuntingCaptureTool.Move) return;
                if (Rope.BeginGesture(position)) return;
            }
            tracking = true; pressPosition = position;
            pressedTarget = FindTarget(position);
            // Native hand state 0x02116FD8 dispatches collection on target press.
            if (Rope != null && Rope.TryCollect(pressedTarget))
            { LastTarget = pressedTarget; tracking = false; pressedTarget = null; }
        }
        public void MovePointer(Vector2 position)
        {
            if (Rope != null && Rope.OwnsPointer) { Rope.MoveGesture(position); return; }
            if (tracking && (position - pressPosition).sqrMagnitude > dragThresholdPixels * dragThresholdPixels)
                cancelled = true;
        }
        public bool EndPointer(Vector2 position)
        {
            if (Time.timeScale <= 0) { CancelPointer(); return false; }
            if (Rope != null && Rope.OwnsPointer)
            {
                bool result = Rope.EndGesture(position);
                CancelPointer(); return result;
            }
            MovePointer(position);
            var target = pressedTarget;
            bool tap = IsPointerCaptured && !OverUI(position);
            CancelPointer();
            if (!tap || target == null) return false;
            if (Rope != null && Rope.TryCollect(target)) { LastTarget = target; return true; }
            if (!target.BeginCaptureAttempt()) return false;
            LastTarget = target; return true;
        }
        public void CancelPointer()
        {
            tracking = false; cancelled = false; pressedTarget = null;
            if (Rope != null) Rope.CancelGesture();
        }
        void Update()
        {
            if (Time.timeScale <= 0) { CancelPointer(); return; }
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
            if (down) MovePointer(p);
            if (!down && mouseDown) EndPointer(p);
            mouseDown = down;
        }
        public HuntingWildlifeAgent FindTarget(Vector2 screen)
        {
            if (area == null || targetCamera == null || !targetCamera.pixelRect.Contains(screen) || OverUI(screen)) return null;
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
        public bool TryRopePullStep(HuntingWildlifeAgent animal, Vector2 pointer, out Vector3 next)
            => TryRopePullStep(animal, pointer, 1f / NdsRopeRules.TicksPerSecond, out next);
        public Vector2 ProjectCapturePoint(Vector3 world)
            => targetCamera.WorldToScreenPoint(curvedWorld != null && curvedWorld.isActiveAndEnabled ? curvedWorld.BendPoint(world) : world);
        public bool TryRopePullStep(HuntingWildlifeAgent animal, Vector2 pointer, float seconds, out Vector3 next)
        {
            next = animal.transform.position;
            if (!TryScreenBounds(animal, out var bounds, out _)) return false;
            float pixelsPerNative = targetCamera.pixelHeight / (float)NdsRopeRules.ReferenceHeight;
            Vector2 center = Rope != null && Rope.IsPulling && Rope.BoundTarget != null && Rope.BoundTarget.Agent == animal
                ? Rope.RopeAnchor : bounds.center;
            Vector2 delta = pointer - center;
            float distance = delta.magnitude / pixelsPerNative;
            if (distance <= NdsRopeRules.PullDestinationGap || seconds <= 0) return false;
            // Preserve the native speed (3 * 60 reference units/second), but integrate
            // fractional distances every rendered frame. Never snap to DS pixels.
            float step = Mathf.Min(NdsRopeRules.PullPixelsPerTick * NdsRopeRules.TicksPerSecond * seconds,
                distance - NdsRopeRules.PullDestinationGap);
            Vector2 Project(Vector3 point) => targetCamera.WorldToScreenPoint(
                curvedWorld != null && curvedWorld.isActiveAndEnabled ? curvedWorld.BendPoint(point) : point);
            Vector2 desired = Project(next) + delta.normalized * (step * pixelsPerNative);
            // Invert the local screen projection, including curved-world bending.
            // The wildlife agent validates the whole terrain segment before moving.
            const float epsilon = .05f;
            for (int i = 0; i < 5; i++)
            {
                Vector2 screen = Project(next), error = desired - screen;
                if (error.sqrMagnitude < .0001f) return true;
                Vector2 x = (Project(next + Vector3.right * epsilon) - screen) / epsilon;
                Vector2 z = (Project(next + Vector3.forward * epsilon) - screen) / epsilon;
                float determinant = x.x * z.y - x.y * z.x;
                if (Mathf.Abs(determinant) < .0001f) return false;
                next += new Vector3((error.x * z.y - error.y * z.x) / determinant, 0,
                    (x.x * error.y - x.y * error.x) / determinant);
            }
            return (Project(next) - desired).sqrMagnitude < .25f;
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
