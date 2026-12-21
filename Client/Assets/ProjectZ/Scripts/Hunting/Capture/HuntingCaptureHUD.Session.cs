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
        Text departureText, departureDateText, resultText, timerText, loadoutHint;
        Text resultTitle, resultCount;
        RectTransform catchStrip;
        Button returnButton, sessionAction, backToZoo;
        readonly List<(int id, Button button, ZooGlyph badge)> groundCards = new List<(int, Button, ZooGlyph)>();
        int shownGround = -1;
        int displayedSeconds = -1;
        (float hour, long departure, long today, bool canStart, bool saveFailed, bool startFailed)? shownDeparture;
        readonly List<Button> loadoutTabs = new List<Button>();
        sealed class LoadoutSlot
        {
            public Button button;
            public Text name, stock;
            public ZooGlyph status;
            public RawImage art;
            public readonly Dictionary<LoadoutCategory, RawImage> pictures = new Dictionary<LoadoutCategory, RawImage>();
        }
        readonly List<LoadoutSlot> loadoutOptions = new List<LoadoutSlot>();
        HuntingSessionPhase? shownPhase;
        bool confirmReturn, shownReturn, editingLoadout, shownLoadout, loadoutFull;
        enum LoadoutCategory { Rope, Gun, Lures, Traps, Wire }
        readonly List<LoadoutCategory> loadoutCategories = new List<LoadoutCategory>();
        LoadoutCategory loadoutCategory;
        float DestinationHeight => session.IsFirstHunt ? 0 : 104;

        void BuildSessionControls()
        {
            var top = new Vector2(.5f, 1);
            sessionTimer = Panel("HuntTimer", safe, top, new Vector2(0, -38), new Vector2(142, 54));
            timerText = Label(sessionTimer, "Remaining", 16);
            timerText.resizeTextForBestFit = true;
            timerText.resizeTextMinSize = 12;
            timerText.resizeTextMaxSize = 16;
            timerText.fontStyle = FontStyle.Bold;
            returnButton = SessionButton(safe, "Return", Word("귀환", "RETURN"),
                new Vector2(0, 1), new Vector2(208, -37), new Vector2(76, 36), () => SetReturnConfirmation(true));

            sessionBackdrop = Rect("HuntSession", safe);
            Stretch(sessionBackdrop);
            var shade = sessionBackdrop.gameObject.AddComponent<Image>();
            shade.color = new Color(0, 0, 0, .58f);
            sessionPanel = Panel("SessionPanel", sessionBackdrop, new Vector2(.5f, .5f), Vector2.zero, new Vector2(436, 278));
            prepareContent = Rect("Departure", sessionPanel);
            Stretch(prepareContent);
            var preparation = prepareContent.gameObject.AddComponent<ZooPlate>();
            preparation.radius = 26;
            preparation.color = new Color32(20, 57, 49, 255);
            var title = session.IsFirstHunt ? Word("초원섬 첫 사냥", "FIRST HUNT") : Word("사냥 준비", "PREPARE HUNT");
            SessionLabel(prepareContent, "Title", title, 21, -32, 42).fontStyle = FontStyle.Bold;
            if (!session.IsFirstHunt) BuildDestinations();
            float timeRow = -79 - DestinationHeight;
            departureText = SessionLabel(prepareContent, "DepartureTime", "", 17, timeRow, 30);
            departureDateText = SessionLabel(prepareContent, "DepartureDate", "", 13, timeRow - 22, 20);
            departureDateText.color = new Color32(204, 233, 206, 255);
            BuildCaptureLimit();
            var loadout = SessionButton(prepareContent, "Loadout", Word("장비 장착", "EQUIP GEAR"), top,
                new Vector2(0, -212 - DestinationHeight), new Vector2(256, 38), () =>
                {
                    editingLoadout = true;
                    loadoutFull = false;
                });
            if (session.IsFirstHunt)
            {
                firstEquip = loadout;
                firstEquip.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
            }
            BuildLoadoutSetup(top);
            backToZoo = SessionButton(prepareContent, "BackToZoo", Word("동물원", "ZOO"), new Vector2(0,1),
                new Vector2(55, -32), new Vector2(84, 34), () =>
                {
                    if (session.ReturnToZoo()) { backToZoo.interactable = false; sessionAction.interactable = false; }
                    else departureText.text = Word("동물원을 열 수 없습니다", "Cannot open zoo");
                });
            backToZoo.interactable = !session.IsFirstHunt;

            resultContent = Rect("Results", sessionPanel);
            Stretch(resultContent);
            var paper = resultContent.gameObject.AddComponent<ZooPlate>();
            paper.color = new Color32(255,251,234,255);
            paper.radius = 28;
            resultTitle = SessionLabel(resultContent, "Title", "", 26, -36, 44);
            resultTitle.color = new Color32(13,51,46,255);
            resultTitle.fontStyle = FontStyle.Bold;
            resultCount = SessionLabel(resultContent, "Totals", "", 16, -73, 29);
            resultCount.color = new Color32(22,100,74,255);
            catchStrip = Rect("Captured animals", resultContent);
            catchStrip.anchorMin = catchStrip.anchorMax = top;
            catchStrip.anchoredPosition = new Vector2(0,-148);
            catchStrip.sizeDelta = new Vector2(400,112);
            resultText = SessionLabel(resultContent, "CatchSummary", "", 15, -226, 43);
            resultText.color = new Color32(65,92,78,255);
            resultText.resizeTextForBestFit = true;
            resultText.resizeTextMinSize = 11;
            resultText.resizeTextMaxSize = 15;

            returnContent = Rect("ReturnConfirmation", sessionPanel);
            Stretch(returnContent);
            SessionLabel(returnContent, "Title", Word("사냥을 끝내고 돌아갈까요?", "END THIS HUNT AND RETURN?"), 20, -45, 42);
            var bottom = new Vector2(.5f, 0);
            SessionButton(returnContent, "KeepHunting", Word("계속 사냥", "KEEP HUNTING"), bottom,
                new Vector2(-72, 41), new Vector2(132, 42), () => SetReturnConfirmation(false));
            SessionButton(returnContent, "Confirm", Word("귀환", "RETURN"), bottom,
                new Vector2(72, 41), new Vector2(132, 42), () => session.EndHunt());

            sessionAction = SessionButton(sessionPanel, "Continue", "", new Vector2(.5f, 0), new Vector2(0, 37),
                new Vector2(204, 44), () =>
                {
                    if (editingLoadout) editingLoadout = false;
                    else if (session.Phase == HuntingSessionPhase.Preparing) ConfirmShelterDeparture();
                    else if (session.ReturnToZoo()) sessionAction.interactable = false;
                    else
                    {
                        ShowResult();
                        if (string.IsNullOrEmpty(session.SaveError))
                            resultText.text += "\n" + Word("동물원을 열 수 없습니다. 다시 시도해 주세요.", "Cannot open zoo. Please retry.");
                    }
                });
        }

        void ConfirmShelterDeparture()
        {
            var store = session.DepartureStore;
            var group = store?.DepartureGroup();
            if (group == null || group.Length == 0) { session.StartHunt(); return; }
            var shade = Rect("Adoption confirmation", sessionBackdrop);
            Stretch(shade);
            shade.gameObject.AddComponent<Image>().color = new Color(0, .09f, .07f, .78f);
            var panel = Rect("Adopt at departure", shade);
            panel.sizeDelta = new Vector2(436, 352);
            panel.localScale = Vector3.one * Mathf.Min(1, (safe.rect.width - 16)/436, (safe.rect.height - 16)/352);
            var plate = panel.gameObject.AddComponent<ZooPlate>();
            plate.radius = 28;
            plate.color = new Color32(22, 62, 54, 255);
            var title = SessionLabel(panel, "Title", Word("보호소 동물을 분양할까요?", "Adopt out sheltered animals?"), 22, -32, 36);
            title.fontStyle = FontStyle.Bold;
            SessionLabel(panel, "Note", Word("잠근 동물은 남고 분양한 동물은 돌아오지 않아요", "Locked animals stay. Adoption is permanent."), 15, -64, 24);
            int total = 0;
            for (int i = 0; i < group.Length; ++i)
            {
                var animal = group[i];
                int gold = store.AdoptionGold(animal);
                total += gold;
                var line = SessionLabel(panel, "Resident", $"{ZooGrades.Label(animal.rarity, korean)}  {animal.name}   #{animal.id.Substring(0,6)}     +{gold:N0} G", 17, -96 - i*25, 24);
                if (animal.rarity >= ZooRarity.Epic) line.color = new Color32(255,205,92,255);
                line.resizeTextForBestFit = true;
                line.resizeTextMinSize = 12;
                line.resizeTextMaxSize = 17;
                line.supportRichText = false;
            }
            var summary = SessionLabel(panel, "Payout", Word($"총 {group.Length}마리    +{total:N0} G", $"{group.Length} animals    +{total:N0} G"), 21, -237, 36);
            summary.color = new Color32(255, 217, 125, 255);
            var bottom = new Vector2(.5f, 0);
            SessionButton(panel, "Cancel", Word("취소", "Cancel"), bottom, new Vector2(-100, 50), new Vector2(144, 52), () => Destroy(shade.gameObject));
            var confirm = SessionButton(panel, "Continue", Word("분양하고 사냥 시작", "Adopt and start"), bottom, new Vector2(80, 50), new Vector2(196,52), () =>
            {
                if (session.StartWithAdoptions(group)) Destroy(shade.gameObject);
                else summary.text = Word("출발하지 못했어요. 분양은 취소됐어요.", "Departure failed. Animals kept.");
            });
            confirm.image.color = new Color32(16, 135, 96, 255);
        }

        void BuildCaptureLimit()
        {
            int limit = session.IsFirstHunt ? FirstHuntRoster.PairSize : capture.CaptureCapacity;
            var strip = Rect("CaptureLimit", prepareContent);
            strip.anchorMin = strip.anchorMax = new Vector2(.5f, 1);
            strip.anchoredPosition = new Vector2(0, -150 - DestinationHeight);
            strip.sizeDelta = new Vector2(374, 64);
            var plate = strip.gameObject.AddComponent<ZooPlate>();
            plate.radius = 15;
            plate.flat = true;
            plate.color = new Color32(233, 246, 214, 255);
            var title = SessionLabel(strip, "CapacityLabel", Word($"포획 한도   {limit}마리", $"Capture limit   {limit}"), 17, -20, 25);
            title.fontStyle = FontStyle.Bold;
            title.color = new Color32(18, 68, 48, 255);
            var hint = SessionLabel(strip, "UpgradeHint", session.IsFirstHunt
                ? Word("같은 종끼리 한 사육장에 살아요", "One species per habitat")
                : limit == ZooState.MaxCaptureLimit
                ? Word("최대 단계", "Fully upgraded")
                : Word($"상점에서 최대 {ZooState.MaxCaptureLimit}마리까지 확장", $"Upgrade to {ZooState.MaxCaptureLimit} in the shop"), 13, -44, 22);
            hint.color = new Color32(57, 96, 74, 255);
            foreach (var text in new[] { title, hint })
            {
                text.alignment = TextAnchor.MiddleLeft;
                text.rectTransform.offsetMin += Vector2.right * 9;
                text.rectTransform.offsetMax -= Vector2.right * 148;
            }
            for (int i = 0; i < ZooState.MaxCaptureLimit; ++i)
            {
                var slot = Rect("Slot " + (i + 1), strip);
                slot.sizeDelta = new Vector2(26, 26);
                slot.anchoredPosition = new Vector2(42 + 29 * i, 0);
                var badge = slot.gameObject.AddComponent<ZooGlyph>();
                badge.raycastTarget = false;
                badge.icon = i < limit ? ZooIcon.Paw : ZooIcon.Lock;
                badge.color = i < limit ? new Color32(20, 136, 91, 255) : new Color32(148, 170, 148, 255);
            }
        }

        void BuildDestinations()
        {
            var islands = HuntingShop.Offers.Where(offer => offer.Ground).ToArray();
            for (int i = 0; i < islands.Length; ++i)
            {
                int variant = islands[i].Variant;
                bool open = session.Inventory?.HasGround(variant) ?? variant == 0;
                var card = Rect("Ground" + variant, prepareContent);
                card.anchorMin = new Vector2(.024f + i * .952f / islands.Length, 1);
                card.anchorMax = new Vector2(.024f + (i + 1) * .952f / islands.Length, 1);
                card.sizeDelta = new Vector2(-10, 94);
                card.anchoredPosition = new Vector2(0, -106);
                var surface = card.gameObject.AddComponent<ZooPlate>();
                surface.radius = 15;
                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = surface;
                button.interactable = open;
                button.onClick.AddListener(() => session.TrySelectGround(variant));
                var art = Rect("Island", card);
                art.anchoredPosition = new Vector2(0, 11);
                art.sizeDelta = new Vector2(101, 65);
                var image = art.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                HuntingShop.GroundArt(image, variant);
                if (!open) image.color = new Color(1, 1, 1, .45f);

                var name = SessionLabel(card, "Name", HuntingShop.GroundName(variant, korean), 16, -77, 24);
                name.color = new Color32(18, 58, 45, 255);
                name.fontStyle = FontStyle.Bold;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 11;
                name.resizeTextMaxSize = 16;
                var corner = Rect("Status", card);
                corner.anchorMin = corner.anchorMax = Vector2.one;
                corner.sizeDelta = new Vector2(22, 22);
                corner.anchoredPosition = new Vector2(-15, -15);
                var badge = corner.gameObject.AddComponent<ZooGlyph>();
                badge.raycastTarget = false;
                badge.icon = open ? ZooIcon.Check : ZooIcon.Lock;
                badge.color = new Color32(16, 66, 51, 255);
                groundCards.Add((variant, button, badge));
            }
            if (groundCards.Any(card => !card.button.interactable))
            {
                var hint = Rect("UnlockHint", prepareContent);
                hint.anchorMin = hint.anchorMax = Vector2.one;
                hint.anchoredPosition = new Vector2(-61,-32);
                hint.sizeDelta = new Vector2(99, 28);
                var text = Label(hint, "Hint", 13);
                text.text = Word("상점에서 개방", "Unlock in shop");
                text.color = new Color32(255, 211, 130, 255);
            }
        }

        void UpdateDestinations()
        {
            if (shownGround == session.SelectedGround) return;
            shownGround = session.SelectedGround;
            foreach (var card in groundCards)
            {
                bool selected = card.id == shownGround;
                var color = card.id == 0 ? new Color32(168, 240, 160, 255)
                    : card.id == 2 ? new Color32(255, 193, 112, 255) : new Color32(255, 167, 153, 255);
                card.button.image.color = selected ? color : new Color32(234, 240, 223, 255);
                card.badge.enabled = selected || !card.button.interactable;
            }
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
                returnButton.gameObject.SetActive(fieldVisible && !session.IsFirstHunt);
                collectionPanel.gameObject.SetActive(fieldVisible);
                toolDock.gameObject.SetActive(fieldVisible);
                helpPanel.gameObject.SetActive(fieldVisible);
                if (!fieldVisible)
                {
                    ShowEquipmentPicker(false);
                    ClearTargetDisplay();
                }
                prepareContent.gameObject.SetActive(preparing && !editingLoadout);
                sessionPanel.GetComponent<Image>().enabled = confirmReturn;
                loadoutContent.gameObject.SetActive(editingLoadout);
                if (editingLoadout) UpdateLoadoutSetup();
                resultContent.gameObject.SetActive(phase == HuntingSessionPhase.Finished);
                returnContent.gameObject.SetActive(confirmReturn);
                sessionAction.gameObject.SetActive(!hunting);
                sessionAction.GetComponentInChildren<Text>().text = editingLoadout ? Word("설정 완료", "DONE") : preparing
                    ? Word("사냥 시작", "START HUNT")
                    : Word("동물원 복귀", "BACK TO ZOO");
                if (preparing)
                {
                    sessionAction.image.color = new Color32(16, 135, 96, 255);
                    sessionAction.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
                    if (session.IsFirstHunt) ShowFirstPreparation();
                }
                if (phase == HuntingSessionPhase.Finished)
                {
                    sessionAction.interactable = true;
                    sessionAction.image.color = new Color32(16,135,96,255);
                    var label = sessionAction.GetComponentInChildren<Text>();
                    label.fontSize = 19;
                    label.fontStyle = FontStyle.Bold;
                    ((RectTransform)sessionAction.transform).sizeDelta = new Vector2(278, 48);
                    ((RectTransform)sessionAction.transform).anchoredPosition = new Vector2(0, 43);
                    DrawCatches();
                    ShowResult();
                }
            }
            if (hunting)
            {
                // Stack the timer below the count on narrow screens, clear of Return and the clock.
                sessionTimer.anchoredPosition = usableWidth >= 640 ? new Vector2(0, -38)
                    : new Vector2(89 - safe.rect.width * .5f, -101);
                int seconds = (int)System.Math.Ceiling(session.RemainingSeconds);
                if (seconds != displayedSeconds)
                {
                    displayedSeconds = seconds;
                    timerText.color = session.IsFirstHunt ? DayAccent :
                        seconds <= 30 ? new Color32(255, 189, 118, 255) : Color.white;
                    timerText.text = HuntingShop.GroundName(session.SelectedGround, korean) + "\n" +
                        (session.IsFirstHunt ? Word("시간 제한 없음", "NO TIME LIMIT")
                            : Word("남은 시간  ", "LEFT  ") + $"{seconds / 60:00}:{seconds % 60:00}");
                }
                if (fieldVisible) return false;
            }
            const float equipmentWidth = 600, equipmentHeight = 468;
            float width = editingLoadout ? equipmentWidth : 436;
            float height = editingLoadout ? equipmentHeight : preparing ? 300 + DestinationHeight : confirmReturn ? 158 : 334;
            sessionPanel.localScale = Vector3.one * Mathf.Min(1, Mathf.Min(usableWidth / width, Mathf.Max(1, safe.rect.height - 16) / height));
            sessionPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            sessionPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            if (preparing)
            {
                bool canStart = session.CanStart;
                sessionAction.interactable = session.IsFirstHunt
                    ? editingLoadout ? session.FirstRopeEquipped : canStart
                    : backToZoo.interactable && (editingLoadout || canStart);
                if (editingLoadout) return true;
                UpdateDestinations();
                bool saveFailed = !string.IsNullOrEmpty(session.SaveError);
                bool startFailed = !string.IsNullOrEmpty(session.StartError);
                long minutes = (long)System.Math.Floor(clock.PreviewDepartureMinutes + 1e-8);
                long today = (long)System.Math.Floor(clock.TotalMinutes + 1e-8) / 1440;
                var departure = (session.DepartureHour, minutes, today, canStart, saveFailed, startFailed);
                if (shownDeparture.HasValue && shownDeparture.Value == departure) return true;
                shownDeparture = departure;
                long deadline = minutes + HuntingSessionTimeline.MaximumHuntHours * 60;
                string nextDay = deadline / 1440 > minutes / 1440 ? Word("다음 날 ", "Next day ") : "";
                const int duration = HuntingSessionTimeline.DurationSeconds / 60;
                string window = session.IsFirstHunt ? FormatTime(minutes) + Word(" 출발  ·  시간 제한 없음", "  ·  No time limit")
                    : canStart ? FormatTime(minutes) + " – " + nextDay + FormatTime(deadline)
                    + Word($"  ·  최대 {duration}분", $"  ·  {duration} min max")
                    : Word("출발 준비 중", "Preparing");
                departureText.text = saveFailed ? Word("저장 파일 확인 필요", "CHECK SAVE FILE")
                    : startFailed ? Word("사냥터 준비 실패", "HUNT PREPARATION FAILED") : window;
                if (departureDateText != null)
                {
                    int season = NdsEncounterRules.SeasonIndex(minutes), day = NdsEncounterRules.DayWithinSeason(minutes) + 1;
                    string seasonName = season == 0 ? Word("봄", "SPRING") : season == 1 ? Word("여름", "SUMMER")
                        : season == 2 ? Word("가을", "AUTUMN") : Word("겨울", "WINTER");
                    departureDateText.text = saveFailed ? Word("저장 파일을 읽지 못해 출발을 중지했습니다.", "Departure blocked: save could not be read.")
                        : startFailed ? Word("사냥터를 준비하지 못했습니다. 다시 시도해 주세요.", "Please retry preparing the hunting ground.")
                        : seasonName + " " + day + Word("일", " DAY")
                        + (clock.IsWildlifeSleepTime ? Word(" · 야간", " · NIGHT") : Word(" · 주간", " · DAYTIME"))
                        + (minutes / 1440 > today ? Word(" · 다음 날 출발", " · NEXT DAY") : "");
                }
            }
            return true;
        }

        void SetReturnConfirmation(bool visible)
        {
            if (visible && session && session.IsFirstHunt) return;
            confirmReturn = visible;
            if (session != null) session.ConfirmingReturn(visible);
            if (input != null) input.SetModalInputBlocked(visible);
        }

        static string FormatTime(long minutes)
        {
            return $"{minutes / 60 % 24:00}:{minutes % 60:00}";
        }

        void BuildLoadoutSetup(Vector2 top)
        {
            loadoutContent = Rect("LoadoutSetup", sessionPanel);
            Stretch(loadoutContent);
            var background = loadoutContent.gameObject.AddComponent<ZooPlate>();
            background.radius = 26;
            background.color = new Color32(20, 57, 49, 255);
            SessionLabel(loadoutContent, "Title", Word("사냥 장비", "HUNT EQUIPMENT"), 22, -27, 38).fontStyle = FontStyle.Bold;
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
                        UpdateLoadoutSetup();
                    });
                PlaceSetupOption((RectTransform)tab.transform, i, loadoutCategories.Count, -72, 38);
                if (session.IsFirstHunt) tab.interactable = category == LoadoutCategory.Rope;
                loadoutTabs.Add(tab);
            }
            int maxOptions = loadoutCategories.Max(SetupOptionCount);
            for (int i = 0; i < maxOptions; i++)
            {
                int index = i;
                var option = SessionButton(loadoutContent, "Item" + index, "", top, Vector2.zero,
                    new Vector2(0, 34), () =>
                    {
                        if (index >= SetupOptionCount(loadoutCategory)) return;
                        int variant = SetupOptionId(loadoutCategory, index);
                        if (session.IsFirstHunt && (loadoutCategory != LoadoutCategory.Rope ||
                            variant != (int)NdsRopeGrade.DigiAlpha || session.FirstRopeEquipped)) return;
                        if (!capture.OwnsEquipment(ToolFor(loadoutCategory), variant)) return;
                        loadoutFull = !capture.TryToggleEquipment(ToolFor(loadoutCategory), variant);
                        UpdateLoadoutSetup();
                    });
                PlaceSetupOption((RectTransform)option.transform, i, 3, -132 - i / 3 * 64, 56);
                var colors = option.colors;
                colors.disabledColor = Color.white;
                option.colors = colors;
                var label = option.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.offsetMin = new Vector2(58, 23);
                label.rectTransform.offsetMax = new Vector2(-5, -3);
                label.resizeTextForBestFit = true; label.resizeTextMinSize = 10; label.resizeTextMaxSize = 16;
                var stock = Label((RectTransform)option.transform, "Stock", 13);
                stock.alignment = TextAnchor.MiddleLeft;
                stock.resizeTextForBestFit = true; stock.resizeTextMinSize = 10; stock.resizeTextMaxSize = 13;
                stock.rectTransform.offsetMin = new Vector2(78, 3);
                stock.rectTransform.offsetMax = new Vector2(-3, -30);
                var status = Rect("State", option.transform).gameObject.AddComponent<ZooGlyph>();
                status.raycastTarget = false;
                status.rectTransform.anchorMin = status.rectTransform.anchorMax = Vector2.zero;
                status.rectTransform.anchoredPosition = new Vector2(66, 15);
                status.rectTransform.sizeDelta = new Vector2(17, 17);
                loadoutOptions.Add(new LoadoutSlot { button = option, name = label, stock = stock, status = status });
            }
            loadoutHint = SessionLabel(loadoutContent, "Slots", "", 15, -381, 47);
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
                bool active = category == loadoutCategory;
                tab.image.color = active ? new Color32(255, 196, 78, 255) : Color.Lerp(panelColor, accent, .18f);
                int count = 0;
                for (int j = 0; j < SetupOptionCount(category); j++)
                    if (capture.IsEquipped(tool, SetupOptionId(category, j))) count++;
                string name = category switch
                {
                    LoadoutCategory.Rope => Word("로프", "ROPE"),
                    LoadoutCategory.Gun => Word("총 · 탄약", "AMMO"),
                    LoadoutCategory.Lures => Word("유인", "LURES"),
                    LoadoutCategory.Traps => Word("함정", "TRAPS"),
                    _ => Word("와이어", "WIRE")
                };
                var tabLabel = tab.GetComponentInChildren<Text>();
                tabLabel.color = active ? DayPanel : Color.white;
                tabLabel.text = name + " " + count;
            }
            int options = SetupOptionCount(loadoutCategory);
            var toolForTab = ToolFor(loadoutCategory);
            for (int i = 0; i < loadoutOptions.Count; i++)
            {
                var slot = loadoutOptions[i];
                slot.button.gameObject.SetActive(i < options);
                if (i >= options) continue;
                int variant = SetupOptionId(loadoutCategory, i);
                DisplayLoadoutSlot(slot, toolForTab, variant);
            }
            if (session.IsFirstHunt)
            {
                loadoutHint.color = DayAccent;
                loadoutHint.text = session.FirstRopeEquipped
                    ? Word("삼베 로프를 장착했어요. 아래의 ‘설정 완료’를 눌러 주세요.", "Hemp Rope equipped. Tap DONE below.")
                    : Word("왼쪽 위의 ‘삼베 로프’를 눌러 장착하세요.", "Tap the Hemp Rope at the top left to equip it.");
                return;
            }
            string hint = loadoutCategory switch
            {
                LoadoutCategory.Rope => Word("로프는 한 번 구매하면 계속 쓸 수 있어요. 사용할 로프를 선택하세요.", "Equip one rope. Purchased ropes are permanent."),
                LoadoutCategory.Gun => Word("사용할 탄약을 선택하세요. 한 번 발사할 때 1발씩 소모돼요.", "Equip one ammo type. Each shot uses one round."),
                LoadoutCategory.Lures when !clock.IsWildlifeSleepTime =>
                    Word("주간 출발 시 유인등은 설치해도 동물을 유인하지 않아요.", "Light lures only attract animals on night departures."),
                _ => Word("보유한 장비를 눌러 장착하세요. 사용할 때마다 1개씩 소모돼요.", "Tap owned gear to equip it. Each use consumes one item.")
            };
            loadoutHint.color = loadoutFull ? Warning : Color.white;
            loadoutHint.text = Word("장착 ", "EQUIPPED ") + capture.EquippedItemCount + "/" + HuntingRopeCapture.MaxEquippedItems
                + Word(" · 같은 계열은 1종", " · One type per family") + "\n"
                + (loadoutFull ? Word("장비를 하나 빼면 새 장비를 넣을 수 있어요.", "Remove an item to equip another.") : hint);
        }

        void DisplayLoadoutSlot(LoadoutSlot slot, HuntingCaptureTool tool, int variant)
        {
            bool tutorialLocked = session.IsFirstHunt &&
                (tool != HuntingCaptureTool.Rope || variant != (int)NdsRopeGrade.DigiAlpha);
            bool available = !tutorialLocked && capture.OwnsEquipment(tool, variant);
            bool carried = capture.IsEquipped(tool, variant);
            slot.button.interactable = available && !(session.IsFirstHunt && carried);
            slot.button.image.color = !available ? new Color32(51, 73, 71, 255) :
                carried ? new Color32(14, 126, 88, 255) : new Color32(255, 244, 215, 255);
            slot.name.text = EquipmentName(tool, variant);
            slot.name.color = !available ? new Color32(212, 224, 220, 255) : carried ? Color.white : DayPanel;
            string status = !available ? Word("상점에서 구매", "Buy in shop") :
                carried ? Word("장착", "Equipped") : Word("보유", "Owned");
            if (!available && capture.Inventory != null && HuntingShop.Item(tool, variant) is { } offer &&
                !capture.Inventory.Unlocked(offer, capture.Inventory.departureLevel))
                status = Word($"동물원 Lv.{offer.RequiredLevel}", $"Zoo Lv.{offer.RequiredLevel}");
            if (available && tool != HuntingCaptureTool.Rope && capture.Inventory != null)
            {
                int count = capture.Inventory.Count(tool, variant);
                status = (carried ? Word("장착 · ", "Equipped · ") : "") + count +
                    (tool == HuntingCaptureTool.Gun ? Word("발", " ammo") : Word("개", " left"));
            }
            slot.stock.text = tutorialLocked ? Word("첫 사냥 제한", "Unavailable") : status;
            slot.status.icon = !available ? ZooIcon.Lock : carried ? ZooIcon.Check : ZooIcon.Storage;
            slot.stock.color = slot.status.color = !available ? new Color32(184, 206, 203, 255) :
                carried ? new Color32(235, 255, 183, 255) : new Color32(27, 99, 74, 255);
            slot.status.SetVerticesDirty();

            // Each variant has a fixed slot in its category. Load art once on the first visit.
            if (!slot.pictures.TryGetValue(loadoutCategory, out var picture))
            {
                var rect = Rect("Preview " + loadoutCategory, slot.button.transform);
                rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                rect.anchoredPosition = new Vector2(29, 0);
                rect.sizeDelta = new Vector2(48, 48);
                picture = rect.gameObject.AddComponent<RawImage>();
                picture.raycastTarget = false;
                HuntingShop.Art(picture, tool, variant);
                slot.pictures.Add(loadoutCategory, picture);
            }
            if (slot.art != null && slot.art != picture) slot.art.gameObject.SetActive(false);
            slot.art = picture;
            picture.gameObject.SetActive(picture.texture != null);
            picture.color = available ? Color.white : new Color(1, 1, 1, .7f);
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

        void ShowResult()
        {
            bool failed = !string.IsNullOrEmpty(session.SaveError);
            sessionAction.GetComponentInChildren<Text>().text = failed ? Word("저장 후 귀환 재시도", "RETRY SAVE & RETURN")
                : Word("동물원으로 돌아가기", "BACK TO ZOO");
            int count = capture.Collected.Count;
            resultTitle.text = session.EndReason switch
            {
                HuntingEndReason.CapacityFull => Word("포획 한도를 채웠어요", "All capture slots filled"),
                HuntingEndReason.Deadline => Word("사냥 시간이 끝났어요", "Time is up"),
                _ => Word("사냥 완료", "Hunt complete")
            };
            resultCount.text = CaptureCount();
            resultText.text = failed ? Word("저장하지 못했어요. 다시 시도해 주세요.", "Save failed. Please retry.") :
                session.IsFirstHunt ? Word("첫 사냥 성공! 동물원으로 돌아가 두 마리를 맞이해요.", "First hunt complete! Bring both animals back to the zoo.") :
                count > 0 ? Word("동물원에서 자리를 고르거나 보호소에 맡길 수 있어요", "Place your animals or leave them in the shelter.") :
                Word("동물원으로 돌아가서 다음 사냥을 준비하세요", "Return to your zoo to plan the next trip.");
        }

        void DrawCatches()
        {
            if (capture.Collected.Count == 0)
            {
                var text = Label(catchStrip, "Empty", 20);
                text.color = new Color32(30,83,64,255);
                text.text = Word("이번에 데려온 동물이 없어요", "No animals collected");
                return;
            }
            var spawner = FindFirstObjectByType<HuntingWildlifeSpawner>();
            ZooSpecies species = null;
            if (spawner && spawner.catalog && spawner.tableJson)
            {
                try { species = new ZooSpecies(spawner.catalog, spawner.tableJson); }
                catch (System.Exception error) { Debug.LogWarning("No result portraits: " + error.Message, this); }
            }
            // Each catch has its own grade, even when the species is identical.
            int cards = capture.Collected.Count;
            float stride = Mathf.Min(100f, catchStrip.sizeDelta.x / cards);
            for (int i = 0; i < cards; ++i)
            {
                var box = Rect("Catch " + i, catchStrip);
                box.sizeDelta = new Vector2(stride - 8, 110);
                box.anchoredPosition = new Vector2((i - (cards-1)*.5f) * stride, 0);
                var plate = box.gameObject.AddComponent<ZooPlate>();
                var entry = capture.Collected[i];
                plate.color = entry.rarity switch
                {
                    ZooRarity.Legendary => new Color32(255,221,140,255),
                    ZooRarity.Epic => new Color32(234,211,255,255),
                    ZooRarity.Rare => new Color32(196,232,255,255),
                    ZooRarity.Uncommon => new Color32(196,241,211,255),
                    _ => new Color32(239,242,229,255)
                };
                plate.flat = true;
                var caption = Label(box,"Name",15);
                caption.color = new Color32(13,75,54,255);
                caption.fontStyle = FontStyle.Bold;
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 11;
                caption.resizeTextMaxSize = 15;
                var model = species?.CaptureVisual(entry.animalId, out _);
                string name = model == null ? entry.name : Word(model.Name, ZooPortraits.English(model.PrefabKey));
                caption.text = name + "\n" + ZooGrades.Label(entry.rarity, korean);
                if (model == null) continue;
                caption.rectTransform.offsetMin = new Vector2(2, 2);
                caption.rectTransform.offsetMax = new Vector2(-2, -65);
                var art = Rect("Portrait", box);
                art.sizeDelta = Vector2.one * Mathf.Min(62, stride - 12);
                art.anchoredPosition = new Vector2(0,21);
                var image = art.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                ZooPortraits.Set(image, model.PrefabKey);
            }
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
            Image image = name == "Continue" || parent == prepareContent || parent == loadoutContent ? rect.gameObject.AddComponent<ZooPlate>() :
                rect.gameObject.AddComponent<Image>();
            if (parent == loadoutContent && image is ZooPlate plate) { plate.radius = 11; plate.raised = false; }
            image.color = Color.Lerp(panelColor, accent, .2f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(pressed);
            Label(rect, "Label", 16).text = value;
            return button;
        }
    }
}
