using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(120), RequireComponent(typeof(HuntingRopeCapture))]
    public sealed partial class HuntingCaptureHUD : MonoBehaviour
    {
        HuntingRopeCapture capture;
        HuntingCaptureInput input;
        HuntingDayNightCycle clock;
        Canvas canvas;
        RectTransform safe, targetPanel, toolDock, helpPanel, choicePanel, equipmentMenu, pickerBackdrop, collectionPanel;
        Text message, count, targetGrade, targetLabel, ropeStatus, gunAmmo, baitStock, wireStock, selectedItem;
        readonly List<int> fieldOptions = new List<int>();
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
        Rect lastSafeArea;
        Vector2Int lastResolution;
        float lastWidth;
        (int used, int limit) shownCapacity;
        (int ammo, int tenths, int bait, int wire, int available, HuntingCaptureTool tool, bool night) shownDock;
        (HuntingCaptureTool tool, int variant, bool open) shownSelection;
        (string activity, int hp, float maxHp) shownHealth;

        internal static Font CreateKoreanFont()
        {
            if (searchedKoreanFont) return koreanFont;
            searchedKoreanFont = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            koreanFont = Resources.Load<Font>("Fonts/NanumGothic-Regular");
            if (koreanFont != null && koreanFont.HasCharacter('낮')) return koreanFont;
#endif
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
            collectionPanel = Panel("Collection", safe, new Vector2(0, 1), new Vector2(89, -37), new Vector2(146, 46));
            count = Label(collectionPanel, "Count", 16);
            count.fontStyle = FontStyle.Bold;
            targetPanel = Panel("TargetHP", safe, new Vector2(.5f, .5f), Vector2.zero, new Vector2(286, 78));
            targetGrade = Label(targetPanel, "Rarity", 16);
            targetGrade.fontStyle = FontStyle.Bold;
            targetGrade.resizeTextForBestFit = true;
            targetGrade.resizeTextMinSize = 12;
            targetGrade.resizeTextMaxSize = 16;
            targetGrade.rectTransform.anchorMin = targetGrade.rectTransform.anchorMax = Vector2.up;
            targetGrade.rectTransform.offsetMin = new Vector2(8, -33);
            targetGrade.rectTransform.offsetMax = new Vector2(94, -4);
            targetLabel = Label(targetPanel, "Status", 17);
            targetLabel.resizeTextForBestFit = true;
            targetLabel.resizeTextMinSize = 12;
            targetLabel.resizeTextMaxSize = 17;
            targetLabel.rectTransform.anchorMin = Vector2.up;
            targetLabel.rectTransform.offsetMin = new Vector2(98, -33);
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
            if (session != null)
            {
                BuildSessionControls();
                if (session.IsFirstHunt) BuildFirstHuntTools();
            }
        }
        void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }
        void OnDisable()
        {
            if (confirmReturn) SetReturnConfirmation(false);
            if (canvas != null) canvas.gameObject.SetActive(false);
        }
        void OnEnable() { if (canvas != null) canvas.gameObject.SetActive(true); }
        void LateUpdate()
        {
            if (canvas == null || Screen.width == 0 || Screen.height == 0) return;
            var area = Screen.safeArea;
            var resolution = new Vector2Int(Screen.width, Screen.height);
            if (area != lastSafeArea || resolution != lastResolution)
            {
                lastSafeArea = area;
                lastResolution = resolution;
                safe.anchorMin = area.min / new Vector2(resolution.x, resolution.y);
                safe.anchorMax = area.max / new Vector2(resolution.x, resolution.y);
            }
            UpdatePalette();
            float usableWidth = Mathf.Max(1, area.width / canvas.scaleFactor - 12);
            if (lastWidth != usableWidth)
            {
                lastWidth = usableWidth;
                toolDock.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                    Mathf.Min(session && session.IsFirstHunt ? 384 : 648, usableWidth));
                helpPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(460, usableWidth));
            }
            if (survey != null) { survey.Tick(); return; }
            if (UpdateSessionControls(usableWidth))
            {
                if (trailLayer) trailLayer.gameObject.SetActive(false);
                if (session.IsFirstHunt) RefreshFirstPrompt();
                return;
            }
            if (session && session.IsFirstHunt) UpdateFirstHunt();
            else if (session) UpdateTrails(usableWidth);
            var capacity = (capture.UsedCaptureCapacity, capture.CaptureCapacity);
            if (capacity != shownCapacity)
            {
                shownCapacity = capacity;
                count.text = CaptureCount();
            }
            count.color = capture.RemainingCaptureCapacity == 0 ? accent : Color.white;

            UpdateEquipmentPicker(usableWidth);
            var target = capture.Tutorial != null ? firstTarget : DisplayTarget();
            message.text = session && session.CaptureWriteFailed
                ? Word("저장하지 못했어요. 공간을 확보한 뒤 동물을 다시 눌러 주세요.", "Save failed. Check storage and tap the animal again.")
                : capture.Tutorial != null ? FirstHuntHint() : FormatHint(target);
            UpdateToolDock();
            UpdateTargetDisplay(target);
            if (capture.Tutorial != null) RefreshFirstPrompt();
        }
        string CaptureCount() => korean ? $"포획  {capture.UsedCaptureCapacity} / {capture.CaptureCapacity}마리"
            : $"Caught  {capture.UsedCaptureCapacity} / {capture.CaptureCapacity}";

        HuntingCaptureTarget DisplayTarget() => capture.tool switch
        {
            HuntingCaptureTool.Bait or HuntingCaptureTool.Wire => null,
            HuntingCaptureTool.Gun => capture.SelectedTarget,
            _ => capture.BoundTarget != null ? capture.BoundTarget : capture.SelectedTarget
        };

        void UpdateToolDock()
        {
            int availableMask = 0;
            for (int i = 0; i < buttons.Count; i++)
                if (capture.Tutorial != null ? FirstToolAvailable((HuntingCaptureTool)i)
                    : capture.IsToolAvailable((HuntingCaptureTool)i)) availableMask |= 1 << i;
            bool Equipped(HuntingCaptureTool tool) => (availableMask & (1 << (int)tool)) != 0;
            int ammo = capture.GunAmmo;
            int tenths = Mathf.CeilToInt(capture.GunCooldownRemaining * 10);
            int bait = capture.FieldGear.Remaining(capture.BaitKind);
            int wire = capture.FieldGear.Remaining(capture.WireKind);
            var state = (ammo, tenths, bait, wire, availableMask, capture.tool, nightPalette == true);
            if (shownDock == state) return;
            shownDock = state;
            string unequipped = Word("미장착", "OFF");
            string gunStatus = !Equipped(HuntingCaptureTool.Gun) ? unequipped : ammo == 0 ? Word("탄약 없음", "EMPTY")
                : ammo + Word("발", " AMMO") + (tenths > 0 ? $"  ·  {tenths / 10f:0.0}s" : "");
            gunAmmo.text = Word("4  총", "4  GUN") + "\n" + gunStatus;
            baitStock.text = capture.Tutorial != null ? Word($"먹이  {bait}개", $"BAIT  {bait}")
                : Word("5  설치", "5  DEPLOY") + "\n" + (Equipped(HuntingCaptureTool.Bait) ? bait.ToString() : unequipped);
            wireStock.text = Word("6  와이어", "6  WIRE") + "\n" + (Equipped(HuntingCaptureTool.Wire) ? wire.ToString() : unequipped);
            for (int i = 0; i < buttons.Count; i++)
            {
                bool selected = (int)capture.tool == i;
                bool available = Equipped((HuntingCaptureTool)i);
                buttons[i].interactable = available;
                buttons[i].image.color = selected && available ? accent : Color.Lerp(panelColor, accent, .14f);
                buttonLabels[i].color = selected && available ? panelColor :
                    available ? Color.white : new Color32(168, 178, 174, 255);
            }
        }

        void UpdateTargetDisplay(HuntingCaptureTarget target)
        {
            Rect bounds = default;
            var animal = target != null ? target.Agent : null;
            bool visible = target != null && target.isActiveAndEnabled && animal != null && !animal.IsHidden
                && input.TryScreenBounds(animal, out bounds, out _) && bounds.Overlaps(input.targetCamera.pixelRect);
            if (firstStroke && capture.Tutorial != null) DrawFirstGesture(visible, ref bounds);
            bool snapped = visible && target.RopeSnapped;
            float fraction = visible && target.AttachedRope != null ? target.AttachedRope.DurabilityFraction : snapped ? 0 : 1;
            bool drawingPull = false;
            targetPanel.gameObject.SetActive(visible);
            ropePoints.Clear();
            if (visible)
            {
                drawingPull = target.IsBound && capture.IsPulling && capture.BoundTarget == target;
                UpdateTargetPanel(target, bounds, drawingPull, snapped, fraction);
                if (drawingPull)
                {
                    ropePoints.Add(capture.RopeAnchor);
                    ropePoints.Add(capture.PointerPosition);
                }
                else if (target.IsBound) AddMarker(ropePoints, bounds);
            }
            UpdatePointerOverlay(drawingPull, fraction);
            UpdateMarkedTargets(target);
        }

        void UpdateTargetPanel(HuntingCaptureTarget target, Rect bounds, bool drawingPull, bool snapped, float fraction)
        {
            bool ready = target.IsReadyForCollection;
            string activity = ready ? Word("포획 준비  ·  손으로 회수", "READY  /  USE HAND")
                : drawingPull ? Word("당기기  ·  ", "PULL  /  ") : AnimalStatus(target.Agent);
            int health = Mathf.CeilToInt(target.Hp);
            if (shownHealth != (activity, health, target.maxHp))
            {
                shownHealth = (activity, health, target.maxHp);
                targetLabel.text = ready ? activity : activity + $"HP {health}/{target.maxHp:0}";
            }
            targetGrade.text = ZooGrades.Label(target.Rarity, korean);
            targetGrade.color = Color.Lerp(ZooGrades.ColorFor(target.Rarity), Color.white, .18f);
            targetLabel.color = drawingPull || ready ? accent : Color.white;
            bool showRopeStatus = target.IsBound || snapped;
            targetPanel.sizeDelta = new Vector2(Mathf.Min(326, safe.rect.width), showRopeStatus ? 78 : 48);
            PlaceTargetPanel(bounds);
            ropeStatus.gameObject.SetActive(showRopeStatus);
            ropeStatus.color = snapped ? Warning : accent;
            if (shownLesson == FirstHuntStep.Pull)
            {
                fraction = 1f - target.Hp / target.maxHp;
                ropeStatus.text = target.IsExhausted && drawingPull ? Word("당기기 완료  ·  손을 떼세요", "FULL  /  RELEASE")
                    : capture.IsApplyingPull ? Word("그대로 유지하세요", "HOLD STEADY") : Word("로프 당기기", "PULL THE ROPE");
            }
            else if (snapped)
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
            durability.color = shownLesson == FirstHuntStep.Pull ? (capture.IsApplyingPull ? accent : new Color32(255, 202, 76, 255))
                : fraction <= .25f ? Warning : accent;
            hp.gameObject.SetActive(!showRopeStatus);
            hp.rectTransform.anchorMax = new Vector2(target.Hp / Mathf.Max(1, target.maxHp), 1);
            hp.color = accent;
        }

        void UpdatePointerOverlay(bool drawingPull, float fraction)
        {
            if (capture.Stroke.Count > 0)
            {
                ropePoints.Clear();
                var stroke = capture.Stroke;
                for (int i = 0; i < stroke.Count; i++) ropePoints.Add(stroke[i]);
            }
            bool wirePreview = capture.TryGetWirePreview(out var start, out var end);
            if (wirePreview)
            {
                ropePoints.Clear(); ropePoints.Add(start); ropePoints.Add(end);
            }
            rope.color = wirePreview ? new Color32(240, 203, 139, 255)
                : drawingPull && (fraction <= .25f || capture.RopeLength >= .92f * capture.RopeBreakDistance) ? Warning : accent;
            rope.SetLine(ropePoints, drawingPull || wirePreview);
        }

        void UpdateMarkedTargets(HuntingCaptureTarget focusedTarget)
        {
            int used = 0;
            var targets = capture.MarkedTargets;
            for (int i = 0; i < targets.Count; i++)
            {
                var marked = targets[i];
                if (marked == focusedTarget || marked == null || !marked.IsBound ||
                    !input.TryScreenBounds(marked.Agent, out var body, out _) || !body.Overlaps(input.targetCamera.pixelRect)) continue;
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
            HideUnusedMarkers(used);
        }

        void ClearTargetDisplay()
        {
            if (firstStroke) firstStroke.gameObject.SetActive(false);
            targetPanel.gameObject.SetActive(false);
            ropePoints.Clear();
            rope.SetLine(ropePoints);
            HideUnusedMarkers(0);
        }

        void HideUnusedMarkers(int used)
        {
            for (int i = used; i < markers.Count; i++) markers[i].gameObject.SetActive(false);
        }
        string AnimalStatus(HuntingWildlifeAgent animal)
        {
            if (animal.IsFieldSleeping) return Word("수면  ·  ", "SLEEP  /  ");
            if (animal.IsFieldStunned) return Word("마비  ·  ", "STUN  /  ");
            if (animal.IsFieldHeld) return Word("와이어 구속  ·  ", "HELD  /  ");
            if (animal.IsShotStopped) return Word("마취  ·  ", "STOPPED  /  ");
            if (animal.IsFieldBlinded) return Word("눈부심  ·  ", "DAZZLED  /  ");
            return animal.IsFieldPoisoned ? Word("독  ·  ", "POISON  /  ") : "";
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

        string EquipmentName(HuntingCaptureTool tool, int variant)
            => HuntingShop.Item(tool,variant)?.Name(korean) ?? string.Empty;

        void ShowEquipmentPicker(bool available)
        {
            choicePanel.gameObject.SetActive(available);
            bool expanded = available && menuOpen;
            equipmentMenu.gameObject.SetActive(expanded);
            pickerBackdrop.gameObject.SetActive(expanded);
        }

        void UpdateEquipmentPicker(float usableWidth)
        {
            var tool = capture.tool;
            if (previousTool != tool) { menuOpen = false; previousTool = tool; }
            bool available = capture.Tutorial == null && HasEquipmentPicker(tool);
            ShowEquipmentPicker(available);
            if (!available) return;
            int selectedVariant = tool switch
            {
                HuntingCaptureTool.Rope => (int)capture.ropeGrade,
                HuntingCaptureTool.Gun => (int)capture.Guns.Selected,
                HuntingCaptureTool.Bait => (int)capture.BaitKind,
                _ => (int)capture.WireKind
            };
            if (shownSelection != (tool, selectedVariant, menuOpen))
            {
                shownSelection = (tool, selectedVariant, menuOpen);
                selectedItem.text = EquipmentName(tool, selectedVariant) + (menuOpen ? "  ▴" : "  ▾");
            }
            if (!menuOpen) return;
            fieldOptions.Clear();
            for (int i = 0; i < EquipmentCount(tool); i++)
            {
                int variant = EquipmentId(tool, i);
                if (capture.CanUseVariant(tool, variant)) fieldOptions.Add(variant);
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
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, new Vector2(bounds.center.x, y), camera, out var local);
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
            if (capture.RemainingCaptureCapacity <= 0)
                return Word("포획 한도를 채웠어요.", "All capture slots filled.");
            if (!korean) return capture.Message;
            switch (capture.tool)
            {
                case HuntingCaptureTool.Hand:
                    return "포획 준비 상태인 동물을 눌러 회수합니다.";
                case HuntingCaptureTool.Move: return "드래그로 이동하고 스크롤 또는 핀치로 확대합니다.";
                case HuntingCaptureTool.Gun:
                    if (capture.LastGunState == HuntingGunFireState.Unavailable) return "탄약을 저장하지 못했어요. 다시 발사해 주세요.";
                    if (capture.LastGunState == HuntingGunFireState.InvalidAim) return "사냥 화면 안을 조준하세요.";
                    if (capture.LastGunState == HuntingGunFireState.Fired && capture.GunCooldownRemaining > 0)
                        return target == null ? "발사했습니다." : capture.IsToolAvailable(HuntingCaptureTool.Rope)
                            ? "명중했습니다. 로프로 바꿔 포획하세요." : "명중했습니다.";
                    if (capture.GunAmmo == 0) return "장착한 탄약을 모두 사용했어요.";
                    return capture.GunCooldownRemaining > 0 ? "재발사 대기 중입니다." : "동물을 눌러 마취총을 발사합니다.";
                case HuntingCaptureTool.Bait:
                case HuntingCaptureTool.Wire:
                    if (capture.tool == HuntingCaptureTool.Bait && capture.FieldGear != null && capture.FieldGear.HasDecoyPreview)
                        return "디코이가 이동할 방향을 한 번 더 눌러 주세요.";
                    return capture.LastPlacement switch
                    {
                        HuntingFieldPlacementResult.Placed => "설치했습니다.",
                        HuntingFieldPlacementResult.NoStock => "남은 장비가 없습니다.",
                        HuntingFieldPlacementResult.CapacityFull => "해당 장비의 설치 한도를 초과했습니다.",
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
                    if (target != null && target.IsReadyForCollection) return "손으로 전환한 뒤 동물을 눌러 회수합니다.";
                    if (target != null && target.RopeSnapped)
                        return target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                            ? "최대 거리를 넘어 줄이 끊겼습니다." : "내구도가 다해 줄이 끊겼습니다.";
                    if (capture.IsApplyingPull && capture.RopeState?.damageRate == 0)
                        return "이 로프로는 잡기 어려워요. 다음 출발 전에 더 강한 로프를 장착하세요.";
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
                if (capture.Tutorial != null && !FirstToolAvailable(value)) return;
                if (capture.Tutorial == null && capture.tool == value && HasEquipmentPicker(value))
                    menuOpen = !menuOpen;
                else capture.SelectTool(value);
                if (capture.Tutorial != null) RefreshFirstPrompt();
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
