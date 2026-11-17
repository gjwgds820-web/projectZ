using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(120), RequireComponent(typeof(HuntingRopeCapture))]
    public sealed class HuntingCaptureHUD : MonoBehaviour
    {
        HuntingRopeCapture capture;
        HuntingCaptureInput input;
        Canvas canvas;
        RectTransform safe, targetPanel, durabilityPanel;
        Text message, count, targetLabel, durabilityLabel;
        Image hp, durability;
        HuntingRopeGraphic rope;
        Font font;
        readonly List<Vector2> ropePoints = new List<Vector2>();
        readonly List<Image> buttons = new List<Image>();
        readonly List<HuntingRopeGraphic> markers = new List<HuntingRopeGraphic>();
        readonly List<Vector2> markerPoints = new List<Vector2>();
        readonly Color ink = new Color(.055f, .12f, .14f, .94f);
        readonly Color gold = new Color(1, .77f, .32f);
        void Start()
        {
            capture = GetComponent<HuntingRopeCapture>(); input = GetComponent<HuntingCaptureInput>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("Capture_HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.hideFlags = HideFlags.DontSave;
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;
            safe = Rect("SafeArea", root.transform); Stretch(safe);
            var lineRect = Rect("Rope", root.transform); Stretch(lineRect);
            rope = lineRect.gameObject.AddComponent<HuntingRopeGraphic>(); rope.raycastTarget = false; rope.color = gold;

            var toolbar = Panel("Tools", safe, new Vector2(.5f, 0), new Vector2(0, 64), new Vector2(398, 86));
            Tool(toolbar, HuntingCaptureTool.Hand, "1  HAND", -130, capture.handIcon);
            Tool(toolbar, HuntingCaptureTool.Rope, "2  ROPE", 0, capture.ropeIcon);
            Tool(toolbar, HuntingCaptureTool.Move, "3  MOVE", 130, null);
            var help = Panel("Help", safe, new Vector2(.5f, 0), new Vector2(0, 133), new Vector2(570, 37));
            help.GetComponent<Image>().raycastTarget = false;
            message = Label(help, "Hint", 17); message.text = capture.Message;
            durabilityPanel = Panel("RopeDurability", safe, new Vector2(.5f, 0), new Vector2(0, 190), new Vector2(398, 52));
            durabilityPanel.GetComponent<Image>().raycastTarget = false;
            durabilityLabel = Label(durabilityPanel, "DurabilityLabel", 17);
            durabilityLabel.rectTransform.offsetMin = new Vector2(6, 20);
            var durabilityTrack = Panel("DurabilityTrack", durabilityPanel, new Vector2(.5f, 0), new Vector2(0, 13), new Vector2(366, 12));
            durabilityTrack.GetComponent<Image>().color = new Color(.015f, .04f, .05f);
            durabilityTrack.GetComponent<Image>().raycastTarget = false;
            var durabilityBar = Rect("DurabilityFill", durabilityTrack); Stretch(durabilityBar);
            durability = durabilityBar.gameObject.AddComponent<Image>(); durability.raycastTarget = false;
            var collected = Panel("Collection", safe, new Vector2(0, 1), new Vector2(108, -34), new Vector2(190, 40));
            collected.GetComponent<Image>().raycastTarget = false;
            count = Label(collected, "Count", 18);
            targetPanel = Panel("TargetHP", root.transform, Vector2.zero, Vector2.zero, new Vector2(320, 52));
            targetPanel.GetComponent<Image>().raycastTarget = false;
            targetLabel = Label(targetPanel, "Status", 15); targetLabel.rectTransform.offsetMin = new Vector2(5, 19);
            var track = Panel("Track", targetPanel, new Vector2(.5f, 0), new Vector2(0, 12), new Vector2(158, 8));
            track.GetComponent<Image>().color = new Color(.015f, .04f, .05f); track.GetComponent<Image>().raycastTarget = false;
            var bar = Rect("HP", track); Stretch(bar);
            hp = bar.gameObject.AddComponent<Image>(); hp.raycastTarget = false; hp.color = gold;
        }
        void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }
        void OnDisable() { if (canvas != null) canvas.gameObject.SetActive(false); }
        void OnEnable() { if (canvas != null) canvas.gameObject.SetActive(true); }
        void LateUpdate()
        {
            if (canvas == null) return;
            var area = Screen.safeArea;
            safe.anchorMin = area.min / new Vector2(Screen.width, Screen.height);
            safe.anchorMax = area.max / new Vector2(Screen.width, Screen.height);
            message.text = capture.Message;
            count.text = "COLLECTED  " + capture.Collected.Count;
            for (int i = 0; i < buttons.Count; i++) buttons[i].color = (int)capture.tool == i ? new Color(.22f, .4f, .38f) : new Color(.1f, .2f, .22f);
            var target = capture.BoundTarget != null ? capture.BoundTarget : capture.SelectedTarget;
            var heldRope = target != null ? target.AttachedRope : null;
            bool broken = target != null && !target.IsBound &&
                (target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted || target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched);
            float fraction = heldRope != null ? heldRope.DurabilityFraction : broken ? 0 : 1;
            durabilityPanel.gameObject.SetActive(capture.tool == HuntingCaptureTool.Rope || heldRope != null);
            durability.rectTransform.anchorMax = new Vector2(fraction, 1);
            durability.color = fraction <= .25f ? new Color(1, .26f, .2f) : fraction <= .5f ? gold : new Color(.3f, .85f, .65f);
            durabilityLabel.text = broken ? "ROPE BROKEN - DRAW ANOTHER LOOP" : "ROPE  " + Mathf.CeilToInt(fraction * 100) + "%"
                + (heldRope == null ? "  /  READY" : !capture.IsPulling ? "  /  RELEASED" : capture.IsRecovering ? "  /  RECOVERING" : fraction <= .25f ? "  /  DANGER" : capture.IsApplyingPull ? "  /  PULLING" : "  /  HOLDING");
            bool visible = target != null && target.isActiveAndEnabled && !target.Agent.IsHidden
                && input.TryScreenBounds(target.Agent, out _, out _);
            targetPanel.gameObject.SetActive(visible);
            ropePoints.Clear();
            if (visible && input.TryScreenBounds(target.Agent, out var bounds, out _))
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,
                    new Vector2(bounds.center.x, bounds.yMax + 52 * canvas.scaleFactor), null, out var local);
                targetPanel.localPosition = local;
                targetLabel.text = target.IsExhausted ? "READY  /  USE HAND" : "HP " + Mathf.CeilToInt(target.Hp) + "/" + target.maxHp.ToString("0")
                    + (target.IsBound && capture.RopeState != null ? " | ROPE " + Mathf.CeilToInt(capture.RopeState.DurabilityFraction * 100)
                        + "% | REACH " + Mathf.CeilToInt(capture.RopeStretch * 100) + "%" : "");
                hp.rectTransform.anchorMax = new Vector2(target.Hp / Mathf.Max(1, target.maxHp), 1);
                if (target.IsBound)
                {
                    var center = capture.IsPulling ? capture.RopeAnchor : bounds.center;
                    float rx = Mathf.Max(20, bounds.width * .58f), ry = Mathf.Max(10, bounds.height * .17f);
                    Vector2 direction = capture.PointerPosition - center;
                    float attachmentAngle = capture.IsPulling ? Mathf.Atan2(direction.y / ry, direction.x / rx) : 0;
                    for (int i = 0; i <= 48; i++)
                    {
                        float angle = attachmentAngle + i * Mathf.PI * 2 / 48;
                        ropePoints.Add(center + new Vector2(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry));
                    }
                    if (capture.IsPulling) ropePoints.Add(capture.PointerPosition);
                }
            }
            if (capture.Stroke.Count > 0) { ropePoints.Clear(); foreach (var p in capture.Stroke) ropePoints.Add(p); }
            rope.color = capture.RopeState != null && (capture.RopeState.phase == NdsRopePhase.Strong || capture.RopeState.DurabilityFraction < .25f)
                ? new Color(1, .3f, .2f) : gold;
            rope.SetLine(ropePoints);
            int used = 0;
            foreach (var marked in capture.MarkedTargets)
            {
                if (marked == target || marked == null || !marked.IsBound || !input.TryScreenBounds(marked.Agent, out var body, out _)) continue;
                if (used == markers.Count)
                {
                    var rect = Rect("RopeMarker", canvas.transform); Stretch(rect);
                    var graphic = rect.gameObject.AddComponent<HuntingRopeGraphic>(); graphic.raycastTarget = false; graphic.color = gold;
                    markers.Add(graphic);
                }
                markerPoints.Clear();
                for (int i = 0; i <= 48; i++)
                {
                    float angle = i * Mathf.PI * 2 / 48;
                    markerPoints.Add(body.center + new Vector2(Mathf.Cos(angle) * Mathf.Max(20, body.width * .58f),
                        Mathf.Sin(angle) * Mathf.Max(10, body.height * .17f)));
                }
                markers[used].gameObject.SetActive(true); markers[used++].SetLine(markerPoints);
            }
            for (int i = used; i < markers.Count; i++) markers[i].gameObject.SetActive(false);
        }
        void Tool(RectTransform parent, HuntingCaptureTool value, string title, float x, Sprite icon)
        {
            var rect = Panel(title, parent, new Vector2(.5f, .5f), new Vector2(x, 0), new Vector2(122, 72));
            var image = rect.GetComponent<Image>(); buttons.Add(image);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.onClick.AddListener(() => capture.SelectTool(value));
            var label = Label(rect, "Label", 16);
            if (icon != null)
            {
                label.rectTransform.offsetMax = new Vector2(0, -43);
                var picture = Rect("AssetIcon", rect); picture.anchoredPosition = new Vector2(0, 11); picture.sizeDelta = new Vector2(70, 46);
                var graphic = picture.gameObject.AddComponent<Image>(); graphic.sprite = icon; graphic.preserveAspect = true; graphic.raycastTarget = false;
            }
            label.text = title;
        }
        static RectTransform Rect(string name, Transform parent)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); t.SetParent(parent, false); return t;
        }
        static void Stretch(RectTransform t) { t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.offsetMin = t.offsetMax = Vector2.zero; }
        RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var t = Rect(name, parent); t.anchorMin = t.anchorMax = anchor; t.sizeDelta = size; t.anchoredPosition = position;
            t.gameObject.AddComponent<Image>().color = ink; return t;
        }
        Text Label(RectTransform parent, string name, int size)
        {
            var t = Rect(name, parent); Stretch(t);
            var label = t.gameObject.AddComponent<Text>(); label.font = font; label.fontSize = size; label.color = Color.white;
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false; return label;
        }
    }
}
