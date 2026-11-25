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
        Text phaseLabel;
        Image clockPanel;
        Outline clockBorder;
        bool hasKoreanFont;
        bool? displayedNight;
        int displayedMinute = -1;
        Rect previousSafeArea;
        Vector2Int previousScreen;

        void OnEnable()
        {
            if (slider != null) slider.onValueChanged.AddListener(SetTime);
            StyleClock();
            displayedMinute = -1;
            displayedNight = null;
            Refresh();
        }
        void OnDisable()
        {
            if (slider != null) slider.onValueChanged.RemoveListener(SetTime);
        }
        void StyleClock()
        {
            if (timeLabel == null || timeLabel.transform.parent is not RectTransform panel) return;
            panel.sizeDelta = new Vector2(172, 60);
            panel.anchoredPosition = new Vector2(-22, -16);
            clockPanel = panel.GetComponent<Image>();
            if (clockPanel != null)
            {
                clockPanel.raycastTarget = false;
                clockBorder = panel.GetComponent<Outline>();
                if (clockBorder == null) clockBorder = panel.gameObject.AddComponent<Outline>();
                clockBorder.effectDistance = new Vector2(1, -1);
            }

            timeLabel.rectTransform.anchoredPosition = new Vector2(22, 11);
            timeLabel.rectTransform.sizeDelta = new Vector2(70, 25);
            timeLabel.fontSize = 19;
            timeLabel.fontStyle = FontStyle.Bold;
            timeLabel.color = new Color32(243, 206, 129, 255);

            // Reuse the original endpoint label for the current phase.
            phaseLabel = panel.Find("Day")?.GetComponent<Text>();
            if (phaseLabel != null)
            {
                var korean = HuntingCaptureHUD.CreateKoreanFont();
                hasKoreanFont = korean != null;
                if (hasKoreanFont) phaseLabel.font = korean;
                phaseLabel.rectTransform.anchoredPosition = new Vector2(-34, 11);
                phaseLabel.rectTransform.sizeDelta = new Vector2(54, 25);
                phaseLabel.fontSize = 16;
                phaseLabel.color = new Color32(243, 245, 232, 255);
            }
            var endLabel = panel.Find("Night");
            if (endLabel != null) endLabel.gameObject.SetActive(false);

            if (slider != null && slider.transform is RectTransform trackArea)
            {
                trackArea.anchoredPosition = new Vector2(0, -14);
                trackArea.sizeDelta = new Vector2(138, 28);
                if (slider.targetGraphic != null) slider.targetGraphic.color = timeLabel.color;
                if (slider.handleRect != null)
                {
                    slider.handleRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 13);
                    slider.handleRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 13);
                }
            }
        }

        void LateUpdate() => Refresh();
        void Refresh()
        {
            if (cycle != null)
            {
                // Full-day selection makes both bedtime and morning wake-up accessible.
                float hour = Mathf.Clamp(cycle.hour, 0, 24);
                if (slider != null)
                {
                    var session = cycle.Session;
                    slider.interactable = session == null || !session.isActiveAndEnabled || session.Phase == HuntingSessionPhase.Preparing;
                    slider.SetValueWithoutNotify(hour / 24);
                }
                int minutes = Mathf.FloorToInt(hour * 60 + .001f);
                if (timeLabel != null && minutes != displayedMinute)
                {
                    timeLabel.text = $"{minutes / 60:00}:{minutes % 60:00}";
                    displayedMinute = minutes;
                }
                bool night = cycle.IsWildlifeSleepTime;
                if (night != displayedNight)
                {
                    if (phaseLabel != null)
                        phaseLabel.text = hasKoreanFont ? (night ? "밤" : "낮") : (night ? "NIGHT" : "DAY");
                    if (clockPanel != null)
                        clockPanel.color = night ? new Color32(21, 38, 66, 239) : new Color32(17, 36, 31, 239);
                    if (clockBorder != null)
                        clockBorder.effectColor = night ? new Color32(159, 188, 230, 116) : new Color32(168, 207, 163, 103);
                    displayedNight = night;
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
            var session = cycle.Session;
            if (session != null && session.isActiveAndEnabled && session.Phase != HuntingSessionPhase.Preparing) return;
            // Selecting an hour preserves the clock's running/paused state.
            cycle.hour = Mathf.Round(Mathf.Clamp01(value) * 1440) / 60;
            cycle.ApplyLighting();
            Refresh();
        }
    }
}
