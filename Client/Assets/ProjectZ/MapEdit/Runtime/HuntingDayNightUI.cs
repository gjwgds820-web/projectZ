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
            foreach (var label in GetComponentsInChildren<Text>(true))
            {
                if (label.name == "Day") label.text = "00:00";
                else if (label.name == "Night") label.text = "24:00";
            }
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
                // Full-day selection makes both bedtime and morning wake-up accessible.
                float hour = Mathf.Repeat(cycle.hour, 24);
                slider.SetValueWithoutNotify(Mathf.Clamp(cycle.hour, 0, 24) / 24);
                if (timeLabel != null)
                {
                    int minutes = Mathf.FloorToInt(hour * 60 + .001f) % 1440;
                    timeLabel.text = (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
                }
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
            // Selecting an hour preserves the clock's running/paused state.
            cycle.hour = Mathf.Round(Mathf.Clamp01(value) * 1440) / 60;
            cycle.ApplyLighting();
            Refresh();
        }
    }
}