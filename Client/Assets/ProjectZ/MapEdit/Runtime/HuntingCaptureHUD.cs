using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(120), RequireComponent(typeof(HuntingRopeCapture))]
    public sealed class HuntingCaptureHUD : MonoBehaviour
    {
        HuntingRopeCapture capture;
        HuntingCaptureInput input;
        HuntingDayNightCycle clock;
        HuntingSession session;
        Canvas canvas;
        RectTransform safe, targetPanel, toolDock, helpPanel, choicePanel, equipmentMenu, pickerBackdrop;
        RectTransform sessionBackdrop, sessionPanel, prepareContent, resultContent, returnContent, loadoutContent, sessionTimer;
        Text message, count, targetLabel, ropeStatus, gunAmmo, baitStock, wireStock, selectedItem;
        Text departureText, resultText, timerText, loadoutSummary, loadoutHint;
        Button returnButton, sessionAction;
        readonly List<Button> capacityButtons = new List<Button>();
        readonly List<Button> loadoutTabs = new List<Button>();
        readonly List<Button> loadoutOptions = new List<Button>();
        readonly List<int> fieldOptions = new List<int>();
        HuntingSessionPhase? shownPhase;
        bool confirmReturn, shownReturn, editingLoadout, shownLoadout, loadoutFull;
        int loadoutTab;
        static readonly HuntingCaptureTool[] LoadoutTools =
            { HuntingCaptureTool.Rope, HuntingCaptureTool.Gun, HuntingCaptureTool.Bait, HuntingCaptureTool.Bait, HuntingCaptureTool.Wire };
        Image hp, durability;
        HuntingRopeGraphic rope;
        Font font;
        bool korean;
        bool? nightPalette;
        readonly List<Vector2> ropePoints = new List<Vector2>();
        readonly List<Button> buttons = new List<Button>();
        readonly List<Text> buttonLabels = new List<Text>();
        readonly List<Image> panels = new List<Image>();
        readonly List<Text> equipmentOptions = new List<Text>();
        readonly List<HuntingRopeGraphic> markers = new List<HuntingRopeGraphic>();
        readonly List<Vector2> markerPoints = new List<Vector2>();
        static readonly Color DayPanel = new Color32(17, 36, 31, 247);
        static readonly Color NightPanel = new Color32(21, 38, 66, 247);
        static readonly Color DayAccent = new Color32(218, 250, 156, 255);
        static readonly Color NightAccent = new Color32(171, 222, 255, 255);
        static readonly Color Warning = new Color32(255, 151, 133, 255);
        static Font koreanFont;
        static bool searchedKoreanFont;
        Color panelColor = DayPanel, accent = DayAccent;
        float tileSpacing;
        bool menuOpen;
        HuntingCaptureTool previousTool;

        internal static Font CreateKoreanFont()
        {
            if (searchedKoreanFont) return koreanFont;
            searchedKoreanFont = true;
            var installed = Font.GetOSInstalledFontNames();
            foreach (var family in new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans KR", "Noto Sans CJK KR", "Apple SD Gothic Neo" })
            {
                if (System.Array.IndexOf(installed, family) < 0) continue;
                koreanFont = Font.CreateDynamicFontFromOSFont(family, 18);
                if (koreanFont != null && koreanFont.HasCharacter('낮')) return koreanFont;
            }
            koreanFont = null;
            return null;
        }
        string Word(string ko, string en) => korean ? ko : en;

        void Start()
        {
            capture = GetComponent<HuntingRopeCapture>(); input = GetComponent<HuntingCaptureInput>();
            clock = FindFirstObjectByType<HuntingDayNightCycle>();
            session = clock != null ? clock.GetComponent<HuntingSession>() : null;
            font = CreateKoreanFont();
            korean = font != null;
            if (!korean) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var map = input.area != null ? input.area.map : null;
            tileSpacing = map == null ? capture.RopeBreakDistance / 3f
                : map.transform.TransformVector(map.CellPosition(Vector2Int.right) - map.CellPosition(Vector2Int.zero)).magnitude;
            var root = new GameObject("Capture_HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.hideFlags = HideFlags.DontSave;
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;
            safe = Rect("SafeArea", root.transform); Stretch(safe);
            var lineRect = Rect("Rope", root.transform); Stretch(lineRect);
            rope = lineRect.gameObject.AddComponent<HuntingRopeGraphic>(); rope.raycastTarget = false; rope.color = accent;

            toolDock = Panel("Tools", safe, new Vector2(.5f, 0), new Vector2(0, 51), new Vector2(648, 64));
            Tool(HuntingCaptureTool.Hand, Word("1  손", "1  HAND"), capture.handIcon);
            Tool(HuntingCaptureTool.Rope, Word("2  로프", "2  ROPE"), capture.ropeIcon);
            Tool(HuntingCaptureTool.Move, Word("3  이동", "3  MOVE"), null);
            gunAmmo = Tool(HuntingCaptureTool.Gun, Word("4  총", "4  GUN"), null);
            baitStock = Tool(HuntingCaptureTool.Bait, Word("5  설치", "5  DEPLOY"), null);
            wireStock = Tool(HuntingCaptureTool.Wire, Word("6  와이어", "6  WIRE"), null);
            helpPanel = Panel("Help", safe, new Vector2(.5f, 0), new Vector2(0, 111), new Vector2(460, 34));
            message = Label(helpPanel, "Hint", 15);
            message.resizeTextForBestFit = true; message.resizeTextMinSize = 11; message.resizeTextMaxSize = 15;
            BuildEquipmentPicker();
            var collected = Panel("Collection", safe, new Vector2(0, 1), new Vector2(89, -37), new Vector2(146, 46));
            count = Label(collected, "Count", 16);
            targetPanel = Panel("TargetHP", safe, new Vector2(.5f, .5f), Vector2.zero, new Vector2(286, 78));
            targetLabel = Label(targetPanel, "Status", 17);
            targetLabel.rectTransform.anchorMin = Vector2.up;
            targetLabel.rectTransform.offsetMin = new Vector2(8, -33);
            targetLabel.rectTransform.offsetMax = new Vector2(-8, -4);
            ropeStatus = Label(targetPanel, "Durability", 15);
            ropeStatus.rectTransform.anchorMax = Vector2.right;
            ropeStatus.rectTransform.offsetMin = new Vector2(8, 19);
            ropeStatus.rectTransform.offsetMax = new Vector2(-8, 44);
            var track = Rect("Track", targetPanel);
            track.anchorMin = new Vector2(0, 0); track.anchorMax = new Vector2(1, 0);
            track.offsetMin = new Vector2(15, 9); track.offsetMax = new Vector2(-15, 15);
            var trackImage = track.gameObject.AddComponent<Image>();
            trackImage.color = new Color32(7, 16, 15, 255); trackImage.raycastTarget = false;
            hp = Meter("HP", track);
            durability = Meter("DurabilityFill", track);
            if (session != null) BuildSessionControls();
        }
        void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }
        void OnDisable() { if (canvas != null) canvas.gameObject.SetActive(false); }
        void OnEnable() { if (canvas != null) canvas.gameObject.SetActive(true); }
        void LateUpdate()
        {
            if (canvas == null || Screen.width == 0 || Screen.height == 0) return;
            var area = Screen.safeArea;
            safe.anchorMin = area.min / new Vector2(Screen.width, Screen.height);
            safe.anchorMax = area.max / new Vector2(Screen.width, Screen.height);
            UpdatePalette();
            float usableWidth = Mathf.Max(1, area.width / canvas.scaleFactor - 12);
            toolDock.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(648, usableWidth));
            helpPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(460, usableWidth));
            count.text = Word("포획  ", "CAUGHT  ") + capture.Collected.Count.ToString("00")
                + "\n" + capture.UsedCaptureCapacity + "/" + capture.CaptureCapacity + "G";
            if (UpdateSessionControls(usableWidth)) return;
            UpdateEquipmentPicker(usableWidth);
            var target = capture.tool == HuntingCaptureTool.Gun || capture.BoundTarget == null
                ? capture.SelectedTarget : capture.BoundTarget;
            if (capture.tool == HuntingCaptureTool.Bait || capture.tool == HuntingCaptureTool.Wire) target = null;
            var attachedRope = target != null ? target.AttachedRope : null;
            bool snapped = target != null && target.RopeSnapped;
            float fraction = attachedRope?.DurabilityFraction ?? (snapped ? 0 : 1);
            message.text = FormatHint(target);
            string gunStatus = capture.GunAmmo == 0 ? Word("탄약 없음", "EMPTY")
                : capture.GunAmmo + Word("발", " AMMO") +
                    (capture.GunCooldownRemaining > 0 ? $"  ·  {capture.GunCooldownRemaining:0.0}s" : "");
            gunAmmo.text = Word("4  총", "4  GUN") + "\n" + gunStatus;
            baitStock.text = Word("5  설치", "5  DEPLOY") + "\n" + capture.FieldGear.Remaining(capture.BaitKind);
            wireStock.text = Word("6  와이어", "6  WIRE") + "\n" + capture.FieldGear.Remaining(capture.WireKind);
            for (int i = 0; i < buttons.Count; i++)
            {
                bool selected = (int)capture.tool == i;
                bool available = capture.IsToolAvailable((HuntingCaptureTool)i);
                buttons[i].interactable = available;
                buttons[i].image.color = selected ? accent : Color.Lerp(panelColor, accent, .14f);
                buttonLabels[i].color = selected ? panelColor : available ? Color.white : new Color32(168, 178, 174, 255);
            }
            UnityEngine.Rect bounds = default;
            bool visible = target != null && target.isActiveAndEnabled && !target.Agent.IsHidden
                && input.TryScreenBounds(target.Agent, out bounds, out _);
            bool drawingPull = false;
            targetPanel.gameObject.SetActive(visible);
            ropePoints.Clear();
            if (visible)
            {
                drawingPull = target.IsBound && capture.IsPulling && capture.BoundTarget == target;
                targetLabel.text = target.IsExhausted ? Word("포획 준비  ·  손으로 회수", "READY  /  USE HAND")
                    : (drawingPull ? Word("당기기  ·  ", "PULL  /  ") : AnimalStatus(target.Agent))
                        + $"HP {Mathf.CeilToInt(target.Hp)}/{target.maxHp:0}";
                targetLabel.color = drawingPull || target.IsExhausted ? accent : Color.white;
                bool showRopeStatus = target.IsBound || snapped;
                targetPanel.sizeDelta = new Vector2(Mathf.Min(286, safe.rect.width), showRopeStatus ? 78 : 48);
                PlaceTargetPanel(bounds);
                ropeStatus.gameObject.SetActive(showRopeStatus);
                ropeStatus.color = snapped ? Warning : accent;
                if (snapped)
                {
                    ropeStatus.text = target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                        ? Word("줄 끊김  ·  거리 ", "ROPE SNAPPED  ·  DIST ") + DistanceLabel(target.LastSnapLength, "0.00")
                        : Word("줄 끊김  ·  내구도 0%", "ROPE SNAPPED  ·  DURABILITY 0%");
                }
                else if (target.IsBound)
                {
                    ropeStatus.text = Word("로프 내구도 ", "ROPE ") + Mathf.CeilToInt(fraction * 100) + "%"
                        + (drawingPull ? Word("  ·  거리 ", "  ·  DIST ") + DistanceLabel(capture.RopeLength, "0.0") : "");
                }
                durability.gameObject.SetActive(showRopeStatus);
                durability.rectTransform.anchorMax = new Vector2(fraction, 1);
                durability.color = fraction <= .25f ? Warning : accent;
                hp.gameObject.SetActive(!showRopeStatus);
                hp.rectTransform.anchorMax = new Vector2(target.Hp / Mathf.Max(1, target.maxHp), 1);
                hp.color = accent;
                if (drawingPull)
                {
                    ropePoints.Add(capture.RopeAnchor);
                    ropePoints.Add(capture.PointerPosition);
                }
                else if (target.IsBound) AddMarker(ropePoints, bounds);
            }
            if (capture.Stroke.Count > 0) { ropePoints.Clear(); foreach (var p in capture.Stroke) ropePoints.Add(p); }
            bool wirePreview = capture.TryGetWirePreview(out var start, out var end);
            if (wirePreview)
            {
                ropePoints.Clear(); ropePoints.Add(start); ropePoints.Add(end);
            }
            rope.color = wirePreview ? new Color32(240, 203, 139, 255)
                : drawingPull && (fraction <= .25f || capture.RopeLength >= .92f * capture.RopeBreakDistance) ? Warning : accent;
            rope.SetLine(ropePoints, drawingPull || wirePreview);
            int used = 0;
            foreach (var marked in capture.MarkedTargets)
            {
                if (marked == target || marked == null || !marked.IsBound || !input.TryScreenBounds(marked.Agent, out var body, out _)) continue;
                if (used == markers.Count)
                {
                    var rect = Rect("RopeMarker", canvas.transform); Stretch(rect);
                    var graphic = rect.gameObject.AddComponent<HuntingRopeGraphic>(); graphic.raycastTarget = false;
                    markers.Add(graphic);
                }
                markerPoints.Clear();
                AddMarker(markerPoints, body);
                var marker = markers[used++];
                marker.color = accent; marker.gameObject.SetActive(true); marker.SetLine(markerPoints);
            }
            for (int i = used; i < markers.Count; i++) markers[i].gameObject.SetActive(false);
        }
        string AnimalStatus(HuntingWildlifeAgent animal)
        {
            if (animal.IsFieldSleeping) return Word("수면  ·  ", "SLEEP  /  ");
            if (animal.IsFieldStunned) return Word("마비  ·  ", "STUN  /  ");
            if (animal.IsFieldHeld) return Word("와이어 구속  ·  ", "HELD  /  ");
            if (animal.IsShotStopped) return Word("마취  ·  ", "STOPPED  /  ");
            return animal.IsFieldPoisoned ? Word("독  ·  ", "POISON  /  ") : "";
        }

        void BuildSessionControls()
        {
            var top = new Vector2(.5f, 1);
            sessionTimer = Panel("HuntTimer", safe, top, new Vector2(0, -28), new Vector2(128, 34));
            timerText = Label(sessionTimer, "Remaining", 16);
            returnButton = SessionButton(safe, "Return", Word("귀환", "RETURN"),
                new Vector2(0, 1), new Vector2(208, -37), new Vector2(76, 36), () =>
                {
                    input.CancelPointer();
                    confirmReturn = true;
                });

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
                new Vector2(-72, 41), new Vector2(132, 42), () => confirmReturn = false);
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
            if (!hunting) confirmReturn = false;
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
                    choicePanel.gameObject.SetActive(false);
                    equipmentMenu.gameObject.SetActive(false);
                    pickerBackdrop.gameObject.SetActive(false);
                    targetPanel.gameObject.SetActive(false);
                    ropePoints.Clear();
                    rope.SetLine(ropePoints);
                    foreach (var marker in markers) marker.gameObject.SetActive(false);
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
                departureText.text = window;
                loadoutSummary.text = Word("장비 선택 ", "EQUIPMENT ") + capture.EquippedItemCount + "/" + HuntingRopeCapture.MaxEquippedItems;
                for (int i = 0; i < capacityButtons.Count; i++)
                    capacityButtons[i].image.color = capture.CaptureCapacity == HuntingRopeCapture.CaptureCapacities[i]
                        ? Color.Lerp(panelColor, accent, .55f) : Color.Lerp(panelColor, accent, .18f);
            }
            return true;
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
            for (int i = 0; i < LoadoutTools.Length; i++)
            {
                int index = i;
                var tab = SessionButton(loadoutContent, "Category" + i, "", top, Vector2.zero,
                    new Vector2(0, 34), () =>
                    {
                        loadoutTab = index;
                        loadoutFull = false;
                    });
                PlaceSetupOption((RectTransform)tab.transform, i, LoadoutTools.Length, -77, 34);
                loadoutTabs.Add(tab);
            }
            for (int i = 0; i < Mathf.Max(HuntingGunKit.All.Count, NdsRopeRules.Grades.Count); i++)
            {
                int index = i;
                var option = SessionButton(loadoutContent, "Item" + index, "", top, Vector2.zero,
                    new Vector2(0, 34), () =>
                    {
                        int variant = SetupOptionId(loadoutTab, index);
                        loadoutFull = !capture.TryToggleEquipment(LoadoutTools[loadoutTab], variant);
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
            for (int i = 0; i < LoadoutTools.Length; i++)
            {
                var tool = LoadoutTools[i];
                var tab = loadoutTabs[i];
                tab.image.color = Color.Lerp(panelColor, accent, i == loadoutTab ? .55f : .18f);
                int count = 0;
                for (int j = 0; j < SetupOptionCount(i); j++)
                    if (capture.IsEquipped(tool, SetupOptionId(i, j))) count++;
                string name = i switch
                {
                    0 => Word("로프", "ROPE"),
                    1 => Word("총", "GUN"),
                    2 => Word("유인", "LURES"),
                    3 => Word("함정", "TRAPS"),
                    _ => Word("와이어", "WIRE")
                };
                tab.GetComponentInChildren<Text>().text = name + " " + count;
            }
            int options = SetupOptionCount(loadoutTab);
            var toolForTab = LoadoutTools[loadoutTab];
            for (int i = 0; i < loadoutOptions.Count; i++)
            {
                var option = loadoutOptions[i];
                option.gameObject.SetActive(i < options);
                if (i >= options) continue;
                int variant = SetupOptionId(loadoutTab, i);
                bool carried = capture.IsEquipped(toolForTab, variant);
                option.image.color = Color.Lerp(panelColor, accent, carried ? .66f : .18f);
                option.GetComponentInChildren<Text>().text = EquipmentName(toolForTab, variant);
            }
            loadoutHint.text = loadoutFull ? Word("장비를 빼면 새 장비를 넣을 수 있습니다.", "Remove an item to equip another.")
                : Word("장착 ", "EQUIPPED ") + capture.EquippedItemCount + "/" + HuntingRopeCapture.MaxEquippedItems;
        }

        static int SetupOptionCount(int tab) => tab switch
        {
            2 => HuntingFieldGear.BaitKinds.Count,
            3 => HuntingFieldGear.TrapKinds.Count,
            _ => EquipmentCount(LoadoutTools[tab])
        };

        static int SetupOptionId(int tab, int index) => tab switch
        {
            2 => (int)HuntingFieldGear.BaitKinds[index],
            3 => (int)HuntingFieldGear.TrapKinds[index],
            _ => EquipmentId(LoadoutTools[tab], index)
        };

        void ChangeDepartureHour(int hours)
        {
            clock.hour = Mathf.Repeat(clock.hour + hours, 24);
            clock.ApplyLighting();
        }

        void ShowResult()
        {
            var detail = capture.Collected.GroupBy(record => record.animalId)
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

        void BuildEquipmentPicker()
        {
            var centerBottom = new Vector2(.5f, 0);
            pickerBackdrop = Rect("DismissEquipment", safe);
            Stretch(pickerBackdrop);
            pickerBackdrop.SetSiblingIndex(toolDock.GetSiblingIndex());
            var shade = pickerBackdrop.gameObject.AddComponent<Image>();
            shade.color = new Color(0, 0, 0, .16f);
            var dismiss = pickerBackdrop.gameObject.AddComponent<Button>();
            dismiss.targetGraphic = shade;
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(() => menuOpen = false);
            pickerBackdrop.gameObject.SetActive(false);
            choicePanel = Panel("EquipmentChoice", safe, centerBottom, new Vector2(0, 153), new Vector2(242, 38));
            var image = choicePanel.GetComponent<Image>();
            image.raycastTarget = true;
            var toggle = choicePanel.gameObject.AddComponent<Button>();
            toggle.targetGraphic = image;
            toggle.onClick.AddListener(() => menuOpen = !menuOpen);
            selectedItem = Label(choicePanel, "Selection", 16);
            equipmentMenu = Panel("EquipmentMenu", safe, centerBottom, new Vector2(0, 177), new Vector2(540, 1));
            equipmentMenu.pivot = centerBottom;
            equipmentMenu.GetComponent<Image>().raycastTarget = true;
            int maximumOptions = Mathf.Max(HuntingGunKit.All.Count, NdsRopeRules.Grades.Count, HuntingFieldGear.DeployableKinds.Count);
            for (int i = 0; i < maximumOptions; i++)
            {
                int index = i;
                var option = Rect("Option" + i, equipmentMenu);
                var background = option.gameObject.AddComponent<Image>();
                var button = option.gameObject.AddComponent<Button>();
                button.targetGraphic = background;
                button.onClick.AddListener(() => ChooseEquipment(index));
                var label = Label(option, "Label", 15);
                label.resizeTextForBestFit = true; label.resizeTextMinSize = 11; label.resizeTextMaxSize = 15;
                equipmentOptions.Add(label);
            }
        }
        void ChooseEquipment(int index)
        {
            if (index >= fieldOptions.Count) return;
            int variant = fieldOptions[index];
            if (capture.tool == HuntingCaptureTool.Rope) capture.SelectRopeGrade((NdsRopeGrade)variant);
            else if (capture.tool == HuntingCaptureTool.Gun) capture.SelectGun((HuntingGunId)variant);
            else capture.SelectFieldItem((HuntingFieldItemKind)variant);
            menuOpen = false;
        }
        static bool HasEquipmentPicker(HuntingCaptureTool tool)
            => tool is HuntingCaptureTool.Rope or HuntingCaptureTool.Gun or HuntingCaptureTool.Bait or HuntingCaptureTool.Wire;

        static int EquipmentCount(HuntingCaptureTool tool) => tool switch
        {
            HuntingCaptureTool.Rope => NdsRopeRules.Grades.Count,
            HuntingCaptureTool.Gun => HuntingGunKit.All.Count,
            HuntingCaptureTool.Bait => HuntingFieldGear.DeployableKinds.Count,
            _ => HuntingFieldGear.WireKinds.Count
        };

        static int EquipmentId(HuntingCaptureTool tool, int index) => tool switch
        {
            HuntingCaptureTool.Rope => (int)NdsRopeRules.Grades[index],
            HuntingCaptureTool.Gun => (int)HuntingGunKit.All[index],
            HuntingCaptureTool.Bait => (int)HuntingFieldGear.DeployableKinds[index],
            _ => (int)HuntingFieldGear.WireKinds[index]
        };

        string EquipmentName(HuntingCaptureTool tool, int variant) => tool switch
        {
            HuntingCaptureTool.Rope => NdsRopeRules.DisplayName((NdsRopeGrade)variant, korean),
            HuntingCaptureTool.Gun => HuntingGunKit.DisplayName((HuntingGunId)variant, korean),
            _ => HuntingFieldGear.DisplayName((HuntingFieldItemKind)variant, korean)
        };

        void UpdateEquipmentPicker(float usableWidth)
        {
            var tool = capture.tool;
            if (previousTool != tool) { menuOpen = false; previousTool = tool; }
            if (!HasEquipmentPicker(tool))
            {
                choicePanel.gameObject.SetActive(false);
                equipmentMenu.gameObject.SetActive(false);
                pickerBackdrop.gameObject.SetActive(false);
                return;
            }
            int selectedVariant = tool switch
            {
                HuntingCaptureTool.Rope => (int)capture.ropeGrade,
                HuntingCaptureTool.Gun => (int)capture.Guns.Selected,
                HuntingCaptureTool.Bait => (int)capture.BaitKind,
                _ => (int)capture.WireKind
            };
            selectedItem.text = EquipmentName(tool, selectedVariant) + (menuOpen ? "  ▴" : "  ▾");
            choicePanel.gameObject.SetActive(true);
            equipmentMenu.gameObject.SetActive(menuOpen);
            pickerBackdrop.gameObject.SetActive(menuOpen);
            if (!menuOpen) return;
            fieldOptions.Clear();
            for (int i = 0; i < EquipmentCount(tool); i++)
            {
                int variant = EquipmentId(tool, i);
                if (!capture.IsLoadoutLocked || capture.IsEquipped(tool, variant)) fieldOptions.Add(variant);
            }
            int count = fieldOptions.Count;
            const int columns = 3;
            equipmentMenu.sizeDelta = new Vector2(Mathf.Min(540, usableWidth), ((count + columns - 1) / columns) * 39 + 10);
            for (int i = 0; i < equipmentOptions.Count; i++)
            {
                var option = equipmentOptions[i];
                var rect = (RectTransform)option.transform.parent;
                rect.gameObject.SetActive(i < count);
                if (i >= count) continue;
                int col = i % columns, row = i / columns;
                rect.anchorMin = new Vector2(col / (float)columns, 1);
                rect.anchorMax = new Vector2((col + 1) / (float)columns, 1);
                rect.offsetMin = new Vector2(5, -43 - row * 39);
                rect.offsetMax = new Vector2(-5, -9 - row * 39);
                int variant = fieldOptions[i];
                bool selected = selectedVariant == variant;
                int? remaining = tool switch
                {
                    HuntingCaptureTool.Rope => null,
                    HuntingCaptureTool.Gun => capture.Guns.AmmoFor((HuntingGunId)variant),
                    _ => capture.FieldGear.Remaining((HuntingFieldItemKind)variant)
                };
                option.text = EquipmentName(tool, variant) + (remaining.HasValue ? $"  {remaining}" : "");
                rect.GetComponent<Image>().color = selected ? accent : Color.Lerp(panelColor, accent, .16f);
                option.color = selected ? panelColor : remaining == 0 ? new Color32(178, 185, 178, 255) : Color.white;
            }
        }
        void UpdatePalette()
        {
            bool night = clock != null && clock.IsWildlifeSleepTime;
            if (nightPalette == night) return;
            nightPalette = night;
            panelColor = night ? NightPanel : DayPanel;
            accent = night ? NightAccent : DayAccent;
            foreach (var panel in panels)
            {
                panel.color = panelColor;
                panel.GetComponent<Outline>().effectColor = new Color(accent.r, accent.g, accent.b, .32f);
            }
        }
        void PlaceTargetPanel(UnityEngine.Rect bounds)
        {
            float scale = canvas.scaleFactor;
            float y = bounds.yMax + (12 + targetPanel.sizeDelta.y / 2) * scale;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, new Vector2(bounds.center.x, y), null, out var local);
            var half = targetPanel.sizeDelta / 2;
            var limits = safe.rect;
            targetPanel.localPosition = new Vector2(Mathf.Clamp(local.x, limits.xMin + half.x, limits.xMax - half.x),
                Mathf.Clamp(local.y, limits.yMin + half.y, limits.yMax - half.y));
        }
        string DistanceLabel(float length, string format)
        {
            var spacing = Mathf.Max(.01f, tileSpacing);
            return (length / spacing).ToString(format) + "/" + (capture.RopeBreakDistance / spacing).ToString(format) + Word("칸", " tiles");
        }
        string FormatHint(HuntingCaptureTarget target)
        {
            if (!korean) return capture.Message;
            switch (capture.tool)
            {
                case HuntingCaptureTool.Hand:
                    return capture.LastCollectionResult == HuntingCollectionResult.CapacityFull
                        ? "메모리카드 공간이 부족합니다." : "포획 준비 상태인 동물을 눌러 회수합니다.";
                case HuntingCaptureTool.Move: return "드래그로 이동하고 스크롤 또는 핀치로 확대합니다.";
                case HuntingCaptureTool.Gun:
                    if (capture.GunAmmo == 0) return "탄약이 없습니다.";
                    if (capture.LastGunState == HuntingGunFireState.InvalidAim) return "사냥 화면 안을 조준하세요.";
                    if (capture.LastGunState == HuntingGunFireState.Fired && capture.GunCooldownRemaining > 0)
                        return target != null ? "명중했습니다. 로프로 바꿔 포획하세요." : "발사했습니다.";
                    return capture.GunCooldownRemaining > 0 ? "재발사 대기 중입니다." : "동물을 눌러 마취총을 발사합니다.";
                case HuntingCaptureTool.Bait:
                case HuntingCaptureTool.Wire:
                    return capture.LastPlacement switch
                    {
                        HuntingFieldPlacementResult.Placed => "설치했습니다.",
                        HuntingFieldPlacementResult.NoStock => "남은 장비가 없습니다.",
                        HuntingFieldPlacementResult.Overlap => capture.tool == HuntingCaptureTool.Wire
                            ? "동물과 장비를 피해 놓으세요." : "이미 장비가 놓인 곳입니다.",
                        HuntingFieldPlacementResult.InvalidSurface => capture.IsAimingWire
                            ? "장애물이 없는 쪽을 다시 눌러 끝점을 정합니다."
                            : "장애물이 없는 육지에 설치하세요.",
                        HuntingFieldPlacementResult.WireTooShort => "시작점에서 0.6칸보다 멀리 눌러 끝점을 정합니다.",
                        HuntingFieldPlacementResult.NightOnly => "이 조명은 밤에만 설치할 수 있습니다.",
                        HuntingFieldPlacementResult.Unavailable => "지금은 설치할 수 없습니다.",
                        _ => capture.tool == HuntingCaptureTool.Bait
                            ? "육지를 눌러 장비를 놓습니다."
                            : capture.IsAimingWire
                                ? "0.6칸보다 먼 곳을 눌러 와이어 끝점을 정합니다."
                                : "육지를 한 번 눌러 와이어 시작점을 정합니다."
                    };
                default:
                    if (target != null && target.IsExhausted) return "손으로 전환한 뒤 동물을 눌러 회수합니다.";
                    if (target != null && target.RopeSnapped)
                        return target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                            ? "최대 거리를 넘어 줄이 끊겼습니다." : "내구도가 다해 줄이 끊겼습니다.";
                    if (capture.IsApplyingPull && capture.RopeState?.damageRate == 0)
                        return "이 로프는 이 동물에게 맞지 않습니다. 줄을 끊고 새 등급으로 묶으세요.";
                    if (capture.IsPulling) return "당기기  ·  가까이 가면 내구도가 회복됩니다.";
                    return target != null && target.IsBound ? "묶인 동물을 다시 눌러 당깁니다." : "동물 주위를 원처럼 둘러 묶습니다.";
            }
        }
        static void AddMarker(List<Vector2> points, Rect bounds)
        {
            var radius = new Vector2(Mathf.Max(20, bounds.width * .58f), Mathf.Max(10, bounds.height * .17f));
            for (int i = 0; i <= 48; i++)
            {
                float angle = i * Mathf.PI * 2 / 48;
                points.Add(bounds.center + Vector2.Scale(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), radius));
            }
        }
        Text Tool(HuntingCaptureTool value, string title, Sprite icon)
        {
            var rect = Rect(value.ToString(), toolDock);
            rect.anchorMin = new Vector2((int)value / 6f, .5f);
            rect.anchorMax = new Vector2(((int)value + 1) / 6f, .5f);
            rect.offsetMin = new Vector2(4, -24); rect.offsetMax = new Vector2(-4, 24);
            var image = rect.gameObject.AddComponent<Image>();
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            buttons.Add(button);
            button.onClick.AddListener(() =>
            {
                if (capture.tool == value && HasEquipmentPicker(value))
                    menuOpen = !menuOpen;
                else capture.SelectTool(value);
            });
            var label = Label(rect, "Label", 16);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 10; label.resizeTextMaxSize = 16;
            buttonLabels.Add(label);
            if (icon != null)
            {
                label.rectTransform.offsetMin = new Vector2(27, 0);
                var picture = Rect("AssetIcon", rect);
                picture.anchorMin = picture.anchorMax = new Vector2(0, .5f);
                picture.anchoredPosition = new Vector2(16, 0); picture.sizeDelta = new Vector2(24, 24);
                var graphic = picture.gameObject.AddComponent<Image>(); graphic.sprite = icon; graphic.preserveAspect = true; graphic.raycastTarget = false;
            }
            label.text = title;
            return label;
        }
        static RectTransform Rect(string name, Transform parent)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); t.SetParent(parent, false); return t;
        }
        static void Stretch(RectTransform t) { t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.offsetMin = t.offsetMax = Vector2.zero; }
        RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var t = Rect(name, parent); t.anchorMin = t.anchorMax = anchor; t.sizeDelta = size; t.anchoredPosition = position;
            var image = t.gameObject.AddComponent<Image>();
            image.color = panelColor; image.raycastTarget = false;
            var outline = t.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(1, -1);
            panels.Add(image);
            return t;
        }
        static Image Meter(string name, Transform parent)
        {
            var rect = Rect(name, parent); Stretch(rect);
            var fill = rect.gameObject.AddComponent<Image>(); fill.raycastTarget = false;
            return fill;
        }
        Text Label(RectTransform parent, string name, int size)
        {
            var t = Rect(name, parent); Stretch(t);
            var label = t.gameObject.AddComponent<Text>(); label.font = font; label.fontSize = size; label.color = Color.white;
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false; return label;
        }
    }
}
