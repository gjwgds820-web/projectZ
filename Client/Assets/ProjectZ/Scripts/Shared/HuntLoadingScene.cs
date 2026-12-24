using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    public sealed class HuntLoadingScene : MonoBehaviour
    {
        public const string Path = "Assets/ProjectZ/Scenes/HuntLoading.unity";
        // The reference lets the artwork load asynchronously with this small scene.
        [SerializeField] Texture2D artwork;
        public float Progress { get; private set; }
        internal bool Ready { get; private set; }
        RawImage illustration;
        RectTransform footer, fill;
        Text percentage;
        Rect previousSafe;
        Vector2 previousSize;
        int shown = -1;
        static readonly Color32 Gold = new(255, 208, 86, 255);
        static readonly Color32 Ivory = new(255, 252, 232, 255);

        static RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent, false);
            t.anchoredPosition = new Vector2(x, y);
            t.sizeDelta = new Vector2(width, height);
            return t;
        }

        static void Paint(RectTransform rect, Color32 color)
        {
            var plate = rect.gameObject.AddComponent<ZooPlate>();
            plate.flat = true;
            plate.radius = rect.sizeDelta.y * .5f;
            plate.raycastTarget = false;
            plate.color = color;
        }

        void Awake()
        {
            var surface = new GameObject("Hunt loading canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            surface.transform.SetParent(transform, false);
            var canvas = surface.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = surface.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 810);
            scaler.matchWidthOrHeight = .5f;

            if (!artwork) artwork = Resources.Load<Texture2D>("ZooHuntLoading");
            var backdrop = Box(surface.transform, "Journey", 0, 0, 0, 0);
            backdrop.anchorMin = Vector2.zero;
            backdrop.anchorMax = Vector2.one;
            if (artwork)
            {
                illustration = backdrop.gameObject.AddComponent<RawImage>();
                illustration.texture = artwork;
                illustration.raycastTarget = true;
            }
            else backdrop.gameObject.AddComponent<ZooMarketLandscape>().raycastTarget = true;

            footer = Box(surface.transform, "Journey progress", 0, 0, 640, 86);
            footer.anchorMin = footer.anchorMax = new Vector2(.5f, 0);
            Paint(footer, new Color32(13, 51, 46, 224));
            var paw = Box(footer, "Paw", -271, 14, 28, 28).gameObject.AddComponent<ZooGlyph>();
            paw.icon = ZooIcon.Paw;
            paw.color = Gold;
            paw.raycastTarget = false;
            var font = HuntingCaptureHUD.CreateKoreanFont();
            bool korean = font;
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Text Label(string name, float x, float width, Color32 color, TextAnchor alignment)
            {
                var label = Box(footer, name, x, 14, width, 38).gameObject.AddComponent<Text>();
                label.font = font;
                label.fontSize = label.resizeTextMaxSize = 25;
                label.resizeTextMinSize = 18;
                label.resizeTextForBestFit = true;
                label.fontStyle = FontStyle.Bold;
                label.alignment = alignment;
                label.color = color;
                label.raycastTarget = false;
                return label;
            }
            Label("Destination", -43, 399, Ivory, TextAnchor.MiddleLeft).text = korean
                ? "사냥터로 이동 중" : "Travelling to the hunting ground";
            percentage = Label("Progress", 229, 112, Gold, TextAnchor.MiddleRight);
            var track = Box(footer, "Track", 0, -17, 570, 12);
            Paint(track, new Color32(77, 116, 95, 255));
            fill = Box(track, "Fill", 0, 0, 0, 12);
            fill.anchorMin = fill.anchorMax = new Vector2(0, .5f);
            Paint(fill, Gold);
            Report(0);
            Fit();
            Ready = true;
        }

        internal void Report(float value)
        {
            Progress = Mathf.Clamp01(value);
            int percent = Mathf.FloorToInt(Progress * 100);
            if (shown == percent) return;
            shown = percent;
            percentage.text = percent + "%";
            fill.anchorMax = new Vector2(Progress, .5f);
        }

        void LateUpdate() => Fit();

        void Fit()
        {
            var size = ((RectTransform)footer.parent).rect.size;
            var safe = Screen.safeArea;
            if (size.x <= 0 || size.y <= 0 || Screen.width <= 0 || Screen.height <= 0 ||
                size == previousSize && safe == previousSafe) return;
            previousSize = size;
            previousSafe = safe;
            if (illustration)
            {
                // Cover the viewport with a centred crop, never stretch the animals.
                float ratio = (size.x / size.y) / ((float)artwork.width / artwork.height);
                float width = Mathf.Min(1, ratio), height = Mathf.Min(1, 1 / ratio);
                illustration.uvRect = new Rect((1 - width) * .5f, (1 - height) * .5f, width, height);
            }
            if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, Screen.width, Screen.height);
            float bottom = safe.yMin * size.y / Screen.height;
            float scale = Mathf.Clamp01((safe.width * size.x / Screen.width - 36) / footer.sizeDelta.x);
            scale = Mathf.Min(scale, Mathf.Max(.72f, (size.y * .17f - bottom - 12) / footer.sizeDelta.y));
            footer.localScale = Vector3.one * scale;
            footer.anchoredPosition = new Vector2((safe.center.x / Screen.width - .5f) * size.x,
                Mathf.Max(size.y * .087f, bottom + 8 + footer.sizeDelta.y * scale * .5f));
        }
    }
}
