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
        public bool IsPointerCaptured => tracking && !cancelled && pressedTarget != null;
        bool tracking, cancelled, touchGesture, waitForAllTouches, mouseDown;
        int fingerId;
        Vector2 pressPosition;
        HuntingWildlifeAgent pressedTarget;
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();

        void OnEnable() { mouseDown = Mouse.current != null && Mouse.current.leftButton.isPressed; }
        void OnDisable() { CancelPointer(); touchGesture = waitForAllTouches = mouseDown = false; }
        void OnApplicationFocus(bool focused)
        {
            if (!focused) { CancelPointer(); touchGesture = waitForAllTouches = false; }
            mouseDown = Mouse.current != null && Mouse.current.leftButton.isPressed;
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
        public void BeginPointer(Vector2 position)
        {
            CancelPointer();
            if (Time.timeScale <= 0 || OverUI(position)) return;
            tracking = true; pressPosition = position;
            pressedTarget = FindTarget(position);
        }
        public void MovePointer(Vector2 position)
        {
            if (tracking && (position - pressPosition).sqrMagnitude > dragThresholdPixels * dragThresholdPixels)
                cancelled = true;
        }
        public bool EndPointer(Vector2 position)
        {
            MovePointer(position);
            var target = pressedTarget;
            bool tap = IsPointerCaptured && !OverUI(position);
            CancelPointer();
            if (!tap || target == null || !target.BeginCaptureAttempt()) return false;
            LastTarget = target; return true;
        }
        public void CancelPointer()
        {
            tracking = false; cancelled = false; pressedTarget = null;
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
