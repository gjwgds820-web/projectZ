using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class HuntingCaptureHUD
    {
        HuntingSession session;
        RectTransform sessionBackdrop, sessionPanel, prepareContent, resultContent, returnContent, loadoutContent, sessionTimer;
        Text departureText, departureDateText, resultText, timerText, loadoutSummary, loadoutHint;
        Button returnButton, sessionAction;
        readonly List<Button> capacityButtons = new List<Button>();
        readonly List<Button> loadoutTabs = new List<Button>();
        readonly List<Button> loadoutOptions = new List<Button>();
        HuntingSessionPhase? shownPhase;
        bool confirmReturn, shownReturn, editingLoadout, shownLoadout, loadoutFull;
        enum LoadoutCategory { Rope, Gun, Lures, Traps, Wire }
        readonly List<LoadoutCategory> loadoutCategories = new List<LoadoutCategory>();
        LoadoutCategory loadoutCategory;

        void BuildSessionControls()
        {
            var top = new Vector2(.5f, 1);
            sessionTimer = Panel("HuntTimer", safe, top, new Vector2(0, -28), new Vector2(128, 34));
            timerText = Label(sessionTimer, "Remaining", 16);
            returnButton = SessionButton(safe, "Return", Word("귀환", "RETURN"),
                new Vector2(0, 1), new Vector2(208, -37), new Vector2(76, 36), () => SetReturnConfirmation(true));

            sessionBackdrop = Rect("HuntSession", safe);
            Stretch(sessionBackdrop);
            var shade = sessionBackdrop.gameObject.AddComponent<Image>();
            shade.color = new Color(0, 0, 0, .58f);
            sessionPanel = Panel("SessionPanel", sessionBackdrop, new Vector2(.5f, .5f), Vector2.zero, new Vector2(436, 278));
            prepareContent = Rect("Departure", sessionPanel);
            Stretch(prepareContent);
            SessionLabel(prepareContent, "Title", Word("사냥 준비", "PREPARE HUNT"), 22, -32, 42);
            departureText = SessionLabel(prepareContent, "DepartureTime", "", 17, -79, 30);
            SessionButton(prepareContent, "Earlier", "−", top, new Vector2(-99, -79), new Vector2(32, 30),
                () => ChangeDepartureHour(-1));
            SessionButton(prepareContent, "Later", "+", top, new Vector2(99, -79), new Vector2(32, 30),
                () => ChangeDepartureHour(1));
            departureDateText = SessionLabel(prepareContent, "DepartureDate", "", 12, -105, 20);
            SessionLabel(prepareContent, "CapacityLabel", Word("포획 용량", "CAPTURE CAPACITY"), 15, -126, 26);
            for (int i = 0; i < HuntingRopeCapture.CaptureCapacities.Count; i++)
            {
                int capacity = HuntingRopeCapture.CaptureCapacities[i];
                capacityButtons.Add(SessionButton(prepareContent, "Capacity" + capacity, capacity + "G", top,
                    new Vector2((i - 1) * 74, -163), new Vector2(66, 40), () => capture.TrySelectCaptureCapacity(capacity)));
            }
            loadoutSummary = SessionButton(prepareContent, "Loadout", "", top,
                new Vector2(0, -214), new Vector2(190, 38), () =>
                {
                    editingLoadout = true;
                    loadoutFull = false;
                }).GetComponentInChildren<Text>();
            BuildLoadoutSetup(top);

            resultContent = Rect("Results", sessionPanel);
            Stretch(resultContent);
            SessionLabel(resultContent, "Title", Word("사냥 결과", "HUNT RESULTS"), 22, -32, 42);
            resultText = SessionLabel(resultContent, "CatchSummary", "", 16, -141, 184);
            resultText.resizeTextForBestFit = true;
            resultText.resizeTextMinSize = 11;
            resultText.resizeTextMaxSize = 16;

            returnContent = Rect("ReturnConfirmation", sessionPanel);
            Stretch(returnContent);
            SessionLabel(returnContent, "Title", Word("사냥을 끝내고 돌아갈까요?", "END THIS HUNT AND RETURN?"), 20, -45, 42);
            var bottom = new Vector2(.5f, 0);
            SessionButton(returnContent, "KeepHunting", Word("계속 사냥", "KEEP HUNTING"), bottom,
                new Vector2(-72, 41), new Vector2(132, 42), () => SetReturnConfirmation(false));
            SessionButton(returnContent, "Confirm", Word("귀환", "RETURN"), bottom,
                new Vector2(72, 41), new Vector2(132, 42), () => session.EndHunt());

            sessionAction = SessionButton(sessionPanel, "Continue", "", new Vector2(.5f, 0), new Vector2(0, 37),
                new Vector2(156, 42), () =>
                {
                    if (editingLoadout) editingLoadout = false;
                    else if (session.Phase == HuntingSessionPhase.Preparing) session.StartHunt();
                    else if (session.Restart()) sessionAction.interactable = false;
                    else
                    {
                        ShowResult();
                        if (string.IsNullOrEmpty(session.SaveError))
                            resultText.text += "\n" + Word("사냥터를 다시 열 수 없습니다.", "The hunt could not be reopened.");
                    }
                });
        }

        bool UpdateSessionControls(float usableWidth)
        {
            if (session == null) return false;
            var phase = session.Phase;
            bool hunting = phase == HuntingSessionPhase.Hunting;
            bool preparing = phase == HuntingSessionPhase.Preparing;
            if (!preparing) editingLoadout = false;
            if (!hunting && confirmReturn) SetReturnConfirmation(false);
            bool fieldVisible = hunting && !confirmReturn;
            if (shownPhase != phase || shownReturn != confirmReturn || shownLoadout != editingLoadout)
            {
                shownPhase = phase;
                shownReturn = confirmReturn;
                shownLoadout = editingLoadout;
                menuOpen = false;
                sessionBackdrop.gameObject.SetActive(!fieldVisible);
                sessionTimer.gameObject.SetActive(hunting);
                returnButton.gameObject.SetActive(fieldVisible);
                toolDock.gameObject.SetActive(fieldVisible);
                helpPanel.gameObject.SetActive(fieldVisible);
                if (!fieldVisible)
                {
                    ShowEquipmentPicker(false);
                    ClearTargetDisplay();
                }
                prepareContent.gameObject.SetActive(preparing && !editingLoadout);
                loadoutContent.gameObject.SetActive(editingLoadout);
                resultContent.gameObject.SetActive(phase == HuntingSessionPhase.Finished);
                returnContent.gameObject.SetActive(confirmReturn);
                sessionAction.gameObject.SetActive(!hunting);
                sessionAction.GetComponentInChildren<Text>().text = editingLoadout ? Word("설정 완료", "DONE") : preparing
                    ? Word("사냥 시작", "START HUNT") : Word("다시 준비", "PREPARE AGAIN");
                if (phase == HuntingSessionPhase.Finished) ShowResult();
            }
            if (hunting)
            {
                int minutes = Mathf.Max(0, Mathf.CeilToInt((float)session.RemainingMinutes));
                timerText.text = Word("남은 시간 ", "LEFT ") + $"{minutes / 60:00}:{minutes % 60:00}";
                if (fieldVisible) return false;
            }
            sessionPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(436, usableWidth));
            sessionPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                editingLoadout ? 370 : preparing ? 300 : confirmReturn ? 158 : 316);
            if (preparing)
            {
                sessionAction.interactable = editingLoadout || session.CanStart;
                if (editingLoadout)
                {
                    UpdateLoadoutSetup();
                    return true;
                }
                string window = session.CanStart ? FormatHour(session.DepartureHour) + " – " + FormatHour(session.DeadlineHour)
                    : Word(FormatHour(session.ClosingHour) + "부터 출발 불가", "CLOSED AT " + FormatHour(session.ClosingHour));
                bool saveFailed = !string.IsNullOrEmpty(session.SaveError);
                bool startFailed = !string.IsNullOrEmpty(session.StartError);
                departureText.text = saveFailed ? Word("저장 파일 확인 필요", "CHECK SAVE FILE")
                    : startFailed ? Word("사냥터 준비 실패", "HUNT PREPARATION FAILED") : window;
                var clock = session.GetComponent<HuntingDayNightCycle>();
                if (departureDateText != null && clock != null)
                {
                    long minutes = (long)System.Math.Floor(clock.PreviewDepartureMinutes);
                    int season = NdsEncounterRules.SeasonIndex(minutes), day = NdsEncounterRules.DayWithinSeason(minutes) + 1;
                    string seasonName = season == 0 ? Word("봄", "SPRING") : season == 1 ? Word("여름", "SUMMER")
                        : season == 2 ? Word("가을", "AUTUMN") : Word("겨울", "WINTER");
                    departureDateText.text = saveFailed ? Word("저장 파일을 읽지 못해 출발을 중지했습니다.", "Departure blocked: save could not be read.")
                        : startFailed ? Word("사냥터를 준비하지 못했습니다. 다시 시도해 주세요.", "Please retry preparing the hunting ground.")
                        : seasonName + " " + day + Word("일", " DAY")
                        + (minutes / 1440 > (long)clock.TotalMinutes / 1440 ? Word(" · 다음 날 출발", " · NEXT DAY") : "");
                }
                loadoutSummary.text = Word("장비 선택 ", "EQUIPMENT ") + capture.EquippedItemCount + "/" + HuntingRopeCapture.MaxEquippedItems;
                for (int i = 0; i < capacityButtons.Count; i++)
                    capacityButtons[i].image.color = capture.CaptureCapacity == HuntingRopeCapture.CaptureCapacities[i]
                        ? Color.Lerp(panelColor, accent, .55f) : Color.Lerp(panelColor, accent, .18f);
            }
            return true;
        }

        void SetReturnConfirmation(bool visible)
        {
            confirmReturn = visible;
            if (input != null) input.SetModalInputBlocked(visible);
        }

        static string FormatHour(double hour)
        {
            int minutes = (int)System.Math.Floor(hour * 60d + .0001d);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        void BuildLoadoutSetup(Vector2 top)
        {
            loadoutContent = Rect("LoadoutSetup", sessionPanel);
            Stretch(loadoutContent);
            SessionLabel(loadoutContent, "Title", Word("사냥 장비", "HUNT EQUIPMENT"), 22, -31, 38);
            foreach (LoadoutCategory category in System.Enum.GetValues(typeof(LoadoutCategory)))
                if (SetupOptionCount(category) > 0) loadoutCategories.Add(category);
            for (int i = 0; i < loadoutCategories.Count; i++)
            {
                var category = loadoutCategories[i];
                var tab = SessionButton(loadoutContent, "Category" + i, "", top, Vector2.zero,
                    new Vector2(0, 34), () =>
                    {
                        loadoutCategory = category;
                        loadoutFull = false;
                    });
                PlaceSetupOption((RectTransform)tab.transform, i, loadoutCategories.Count, -77, 34);
                loadoutTabs.Add(tab);
            }
            for (int i = 0; i < Mathf.Max(HuntingGunKit.All.Count, NdsRopeRules.Grades.Count); i++)
            {
                int index = i;
                var option = SessionButton(loadoutContent, "Item" + index, "", top, Vector2.zero,
                    new Vector2(0, 34), () =>
                    {
                        int variant = SetupOptionId(loadoutCategory, index);
                        loadoutFull = !capture.TryToggleEquipment(ToolFor(loadoutCategory), variant);
                    });
                PlaceSetupOption((RectTransform)option.transform, i, 3, -123 - i / 3 * 39, 34);
                var label = option.GetComponentInChildren<Text>();
                label.resizeTextForBestFit = true; label.resizeTextMinSize = 10; label.resizeTextMaxSize = 15;
                loadoutOptions.Add(option);
            }
            loadoutHint = SessionLabel(loadoutContent, "Slots", "", 15, -278, 29);
        }

        static void PlaceSetupOption(RectTransform rect, int index, int columns, float y, float height)
        {
            int col = index % columns;
            rect.anchorMin = new Vector2(col / (float)columns, 1);
            rect.anchorMax = new Vector2((col + 1) / (float)columns, 1);
            rect.sizeDelta = new Vector2(-15, height);
            rect.anchoredPosition = new Vector2(0, y);
        }

        void UpdateLoadoutSetup()
        {
            for (int i = 0; i < loadoutCategories.Count; i++)
            {
                var category = loadoutCategories[i];
                var tool = ToolFor(category);
                var tab = loadoutTabs[i];
                tab.image.color = Color.Lerp(panelColor, accent, category == loadoutCategory ? .55f : .18f);
                int count = 0;
                for (int j = 0; j < SetupOptionCount(category); j++)
                    if (capture.IsEquipped(tool, SetupOptionId(category, j))) count++;
                string name = category switch
                {
                    LoadoutCategory.Rope => Word("로프", "ROPE"),
                    LoadoutCategory.Gun => Word("총", "GUN"),
                    LoadoutCategory.Lures => Word("유인", "LURES"),
                    LoadoutCategory.Traps => Word("함정", "TRAPS"),
                    _ => Word("와이어", "WIRE")
                };
                tab.GetComponentInChildren<Text>().text = name + " " + count;
            }
            int options = SetupOptionCount(loadoutCategory);
            var toolForTab = ToolFor(loadoutCategory);
            for (int i = 0; i < loadoutOptions.Count; i++)
            {
                var option = loadoutOptions[i];
                option.gameObject.SetActive(i < options);
                if (i >= options) continue;
                int variant = SetupOptionId(loadoutCategory, i);
                bool carried = capture.IsEquipped(toolForTab, variant);
                option.image.color = Color.Lerp(panelColor, accent, carried ? .66f : .18f);
                option.GetComponentInChildren<Text>().text = EquipmentName(toolForTab, variant);
            }
            loadoutHint.text = loadoutFull ? Word("장비를 빼면 새 장비를 넣을 수 있습니다.", "Remove an item to equip another.")
                : Word("장착 ", "EQUIPPED ") + capture.EquippedItemCount + "/" + HuntingRopeCapture.MaxEquippedItems
                    + Word(" · 같은 계열은 1종", " · One type per family");
        }

        static HuntingCaptureTool ToolFor(LoadoutCategory category) => category switch
        {
            LoadoutCategory.Rope => HuntingCaptureTool.Rope,
            LoadoutCategory.Gun => HuntingCaptureTool.Gun,
            LoadoutCategory.Wire => HuntingCaptureTool.Wire,
            _ => HuntingCaptureTool.Bait
        };

        static int SetupOptionCount(LoadoutCategory category) => category switch
        {
            LoadoutCategory.Lures => HuntingFieldGear.BaitKinds.Count,
            LoadoutCategory.Traps => HuntingFieldGear.TrapKinds.Count,
            _ => EquipmentCount(ToolFor(category))
        };

        static int SetupOptionId(LoadoutCategory category, int index) => category switch
        {
            LoadoutCategory.Lures => (int)HuntingFieldGear.BaitKinds[index],
            LoadoutCategory.Traps => (int)HuntingFieldGear.TrapKinds[index],
            _ => EquipmentId(ToolFor(category), index)
        };

        void ChangeDepartureHour(int hours)
        {
            const int day = NdsEncounterRules.MinutesPerDay;
            double minutes = HuntingSessionTimeline.MinutesFromHour(clock.hour);
            clock.hour = (float)(((minutes + hours * 60d + day) % day) / 60d);
            clock.ApplyLighting();
        }

        void ShowResult()
        {
            var detail = capture.Collected.GroupBy(record => string.IsNullOrEmpty(record.animalId) ? record.name : record.animalId)
                .Select(species => (korean ? species.First().name : species.Key.Replace("animal_", "").Replace('_', ' '))
                    + " × " + species.Count());
            string reason = session.EndReason == HuntingEndReason.Deadline
                ? Word("사냥 시간 종료", "TIME LIMIT REACHED") : Word("사냥터에서 귀환", "RETURNED FROM HUNT");
            resultText.text = reason + "\n"
                + Word("포획 ", "CAUGHT ") + capture.Collected.Count + $"  ·  {capture.UsedCaptureCapacity}/{capture.CaptureCapacity}G"
                + (capture.Collected.Count > 0 ? "\n" + string.Join("\n", detail) : "");
            if (!string.IsNullOrEmpty(session.SaveError))
                resultText.text += "\n" + Word("저장에 실패했습니다. '다시 준비'를 눌러 저장을 재시도하세요.",
                    "Save failed. Select PREPARE AGAIN to retry saving.");
        }

        Text SessionLabel(RectTransform parent, string name, string value, int size, float y, float height)
        {
            var rect = Rect(name, parent);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = new Vector2(-16, height);
            rect.anchoredPosition = new Vector2(0, y);
            var label = Label(rect, "Label", size);
            label.text = value;
            return label;
        }

        Button SessionButton(RectTransform parent, string name, string value, Vector2 anchor, Vector2 position,
            Vector2 size, UnityEngine.Events.UnityAction pressed)
        {
            var rect = Rect(name, parent);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.Lerp(panelColor, accent, .2f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(pressed);
            Label(rect, "Label", 16).text = value;
            return button;
        }
    }
}
