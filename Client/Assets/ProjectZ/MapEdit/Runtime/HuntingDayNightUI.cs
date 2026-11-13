using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed class HuntingDayNightUI : MonoBehaviour
    {
        public HuntingDayNightCycle cycle;
        public Slider slider;
        public Text timeLabel;
        public RectTransform safeArea;
        Rect previousSafeArea;
        Vector2Int previousScreen;

        void OnEnable()
        {
            if (slider != null) slider.onValueChanged.AddListener(SetTime);
            Refresh();
        }
        void OnDisable()
        {
            if (slider != null) slider.onValueChanged.RemoveListener(SetTime);
        }
        void LateUpdate() => Refresh();
        void Refresh()
        {
            if (cycle != null && slider != null)
            {
                // Mirror either half of an automatic day cycle onto daylight -> moonlight.
                float hour = Mathf.Repeat(cycle.hour, 24);
                slider.SetValueWithoutNotify(Mathf.Clamp01(Mathf.Abs(hour - 12) / 12));
                if (timeLabel != null)
                    timeLabel.text = ((int)hour).ToString("00") + ":" + ((int)(hour % 1 * 60)).ToString("00");
            }
            if (safeArea == null || Screen.width == 0 || Screen.height == 0) return;
            var current = Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (current == previousSafeArea && screen == previousScreen) return;
            previousSafeArea = current; previousScreen = screen;
            safeArea.anchorMin = current.min / new Vector2(Screen.width, Screen.height);
            safeArea.anchorMax = current.max / new Vector2(Screen.width, Screen.height);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        }
        public void SetTime(float value)
        {
            if (cycle == null) return;
            cycle.timeRunning = false;
            cycle.hour = Mathf.Lerp(12, 24, Mathf.Clamp01(value));
            cycle.ApplyLighting();
            Refresh();
        }
    }
}