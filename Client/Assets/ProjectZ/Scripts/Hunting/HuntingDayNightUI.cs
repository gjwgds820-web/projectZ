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
        Text phaseLabel, calendarLabel;
        long displayedDay = -1;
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
            displayedDay = -1;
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
            panel.sizeDelta = new Vector2(172, 80);
            panel.anchoredPosition = new Vector2(-22, -16);
            clockPanel = panel.GetComponent<Image>();
            if (clockPanel != null)
            {
                clockPanel.raycastTarget = false;
                clockBorder = panel.GetComponent<Outline>();
                if (clockBorder == null) clockBorder = panel.gameObject.AddComponent<Outline>();
                clockBorder.effectDistance = new Vector2(1, -1);
            }

            timeLabel.rectTransform.anchoredPosition = new Vector2(22, 6);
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
                phaseLabel.rectTransform.anchoredPosition = new Vector2(-34, 6);
                phaseLabel.rectTransform.sizeDelta = new Vector2(54, 25);
                phaseLabel.fontSize = 16;
                phaseLabel.color = new Color32(243, 245, 232, 255);
            }
            var dateObject = panel.Find("CalendarDate");
            if (dateObject == null)
            {
                var created = new GameObject("CalendarDate", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                created.transform.SetParent(panel, false);
                dateObject = created.transform;
            }
            calendarLabel = dateObject.GetComponent<Text>();
            calendarLabel.font = phaseLabel != null ? phaseLabel.font : timeLabel.font;
            calendarLabel.fontSize = 12;
            calendarLabel.alignment = TextAnchor.MiddleCenter;
            calendarLabel.color = new Color32(243, 245, 232, 255);
            calendarLabel.raycastTarget = false;
            calendarLabel.rectTransform.anchorMin = calendarLabel.rectTransform.anchorMax = new Vector2(.5f, .5f);
            calendarLabel.rectTransform.anchoredPosition = new Vector2(0, 29);
            calendarLabel.rectTransform.sizeDelta = new Vector2(144, 18);
            var endLabel = panel.Find("Night");
            if (endLabel != null) endLabel.gameObject.SetActive(false);

            if (slider != null && slider.transform is RectTransform trackArea)
            {
                trackArea.anchoredPosition = new Vector2(0, -23);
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
                // Standalone lighting previews retain the scrubber. The in-game
                // HUD already shows remaining hunt time, including untimed practice.
                bool hunting = cycle.Session != null && cycle.Session.isActiveAndEnabled;
                if (clockPanel && clockPanel.gameObject.activeSelf == hunting)
                    clockPanel.gameObject.SetActive(!hunting);
                if (hunting)
                {
                    if (slider) slider.interactable = false;
                    return;
                }
                // Preparation previews the next departure date; wildlife rest is individual fatigue.
                float hour = Mathf.Clamp(cycle.hour, 0, 24);
                if (slider != null)
                {
                    var session = cycle.Session;
                    slider.interactable = session == null || !session.isActiveAndEnabled;
                    slider.SetValueWithoutNotify(hour / 24);
                }
                double shownMinutes = cycle.Session != null && cycle.Session.Phase == HuntingSessionPhase.Preparing
                    ? cycle.PreviewDepartureMinutes : cycle.TotalMinutes;
                long whole = (long)System.Math.Floor(shownMinutes + 1e-8);
                int minutes = cycle.Session == null ? Mathf.FloorToInt(hour * 60 + .001f) % 1440 : (int)(whole % 1440);
                if (timeLabel != null && minutes != displayedMinute)
                {
                    timeLabel.text = $"{minutes / 60:00}:{minutes % 60:00}";
                    displayedMinute = minutes;
                }
                long shownDay = whole / 1440;
                if (calendarLabel != null && shownDay != displayedDay)
                {
                    int season = NdsEncounterRules.SeasonIndex(whole);
                    int day = NdsEncounterRules.DayWithinSeason(whole) + 1;
                    string seasonName = hasKoreanFont
                        ? (season == 0 ? "봄" : season == 1 ? "여름" : season == 2 ? "가을" : "겨울")
                        : (season == 0 ? "SPRING" : season == 1 ? "SUMMER" : season == 2 ? "AUTUMN" : "WINTER");
                    calendarLabel.text = seasonName + " " + day + (hasKoreanFont ? "일" : " DAY");
                    displayedDay = shownDay;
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
            if (session != null && session.isActiveAndEnabled) return;
            // Standalone map previews still allow scrubbing. Hunt sessions own their clock.
            cycle.hour = Mathf.Round(Mathf.Clamp01(value) * 1440) / 60;
            cycle.ApplyLighting();
            Refresh();
        }
    }
}
