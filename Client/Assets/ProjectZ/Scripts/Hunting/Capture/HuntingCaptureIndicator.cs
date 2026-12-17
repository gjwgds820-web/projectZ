using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(100), RequireComponent(typeof(HuntingCaptureInput))]
    public sealed class HuntingCaptureIndicator : MonoBehaviour
    {
        public Color color = new Color(1, .85f, .08f, 1);
        public int VisibleCount { get; private set; }
        HuntingCaptureInput input;
        Canvas canvas;
        Font font;
        readonly Dictionary<HuntingWildlifeAgent, Text> labels = new Dictionary<HuntingWildlifeAgent, Text>();
        readonly List<HuntingWildlifeAgent> removed = new List<HuntingWildlifeAgent>();
        void OnEnable() { input = GetComponent<HuntingCaptureInput>(); }
        void OnDisable()
        {
            if (canvas != null) Destroy(canvas.gameObject);
            canvas = null; labels.Clear(); VisibleCount = 0;
        }
        void LateUpdate() => Refresh();
        public void Refresh()
        {
            VisibleCount = 0;
            if (!Application.isPlaying || input == null || input.area == null) return;
            removed.Clear();
            foreach (var pair in labels)
            {
                if (pair.Key == null || !pair.Key.isActiveAndEnabled)
                {
                    if (pair.Value != null) Destroy(pair.Value.gameObject);
                    removed.Add(pair.Key);
                }
                else pair.Value.gameObject.SetActive(false);
            }
            foreach (var key in removed) labels.Remove(key);
            foreach (var a in input.area.Animals)
            {
                var capture = a != null ? a.GetComponent<HuntingCaptureTarget>() : null;
                if (capture != null && (!capture.IsAvailableForCapture || capture.IsBound || capture.IsReadyForCollection)) continue;
                if (a == null || !a.isActiveAndEnabled || !a.IsCaptureAttemptActive || a.IsHidden
                    || !input.TryScreenBounds(a, out var rect, out _) || !rect.Overlaps(input.targetCamera.pixelRect)) continue;
                if (canvas == null)
                {
                    var go = new GameObject("Wildlife_CaptureAlerts", typeof(Canvas));
                    go.hideFlags = HideFlags.DontSave;
                    canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = -10; // HUD remains above the animal indicators.
                    font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                if (!labels.TryGetValue(a, out var label))
                {
                    var go = new GameObject(a.name + "_Alert", typeof(RectTransform), typeof(Text), typeof(Outline));
                    go.transform.SetParent(canvas.transform, false);
                    label = go.GetComponent<Text>(); label.font = font; label.text = "!"; label.fontStyle = FontStyle.Bold;
                    label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
                    label.horizontalOverflow = HorizontalWrapMode.Overflow; label.verticalOverflow = VerticalWrapMode.Overflow;
                    var outline = go.GetComponent<Outline>(); outline.effectColor = new Color(.15f, .07f, .01f, 1); outline.effectDistance = new Vector2(1.5f, -1.5f);
                    labels.Add(a, label);
                }
                int size = Mathf.RoundToInt(Mathf.Clamp(Screen.height * .05f, 22, 42));
                label.fontSize = size; label.color = color;
                var t = label.rectTransform; t.anchorMin = t.anchorMax = Vector2.zero;
                t.sizeDelta = new Vector2(size * 1.5f, size * 1.5f);
                t.anchoredPosition = new Vector2(rect.center.x, rect.yMax + size * .65f);
                label.gameObject.SetActive(true); VisibleCount++;
            }
        }
    }
}
