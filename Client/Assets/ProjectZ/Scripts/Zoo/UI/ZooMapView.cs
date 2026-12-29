using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    /// <summary>Map navigation, facility inspection and the player layout editor.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera), typeof(HuntingCameraController))]
    [DefaultExecutionOrder(110)]
    public sealed partial class ZooMapView : MonoBehaviour
    {
        public ZooMap map;
        public Sprite panelSprite;
        [Min(1)] public float openingHalfWidth = 38.5f;
        [Min(1)] public float islandHalfWidth = 66f;
        [Min(1)] public float islandHalfHeight = 66f;
        Camera view;
        HuntingCameraController navigation;
        Vector3 home, homeFocus;
        float homeSize, framedAspect;
        float HomeZoom => Mathf.Min(navigation.maxZoom, Mathf.Max(homeSize, openingHalfWidth / framedAspect));
        Vector3 overviewFocus;
        float overviewSize;
        bool viewingIsland, viewingHarbor;
        Canvas canvas;
        RectTransform safe;
        Rect lastSafeArea;
        Vector2 lastScreenSize;
        Font font;
        bool ko;
        Text details, toggle, overview, harborButton;
        Vector2 down;
        bool tracking, showFacilities;
        int finger;
        readonly List<Pin> pins = new List<Pin>();
        readonly Dictionary<HabitatRegion, Vector3> centres = new Dictionary<HabitatRegion, Vector3>();
        static readonly Color Pine = new Color32(19, 59, 53, 235);
        static readonly Color Paper = new Color32(255, 250, 223, 255);

        struct Pin
        {
            public RectTransform label;
            public Transform owner;
            public Vector3 offset;
            public bool facility;
        }

        string Word(string korean, string english) => ko ? korean : english;

        void Start()
        {
            if (!map) { enabled = false; return; }
            view = GetComponent<Camera>();
            navigation = GetComponent<HuntingCameraController>();
            navigation.grabsPlacement=OverPlacement;
            home = navigation.focus;
            homeSize = view.orthographicSize;
            font = HuntingCaptureHUD.CreateKoreanFont();
            ko = font != null;
            if (!ko) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("Zoo Map HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 810);
            scaler.matchWidthOrHeight = .5f;
            safe = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(root.transform, false);
            safe.anchorMin = Vector2.zero;
            safe.anchorMax = Vector2.one;
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            FitSafeArea();

            foreach (var facility in map.GetFacilities())
            {
                if (facility.kind == MapFacilityKind.Decoration) continue;
                var text = Label(FacilityName(facility), 150, 42, Pine, Paper, () => Inspect(facility));
                pins.Add(new Pin { label = text.rectTransform.parent as RectTransform, owner = facility.transform, offset = Vector3.up * 1.4f, facility = true });
            }
            toggle = Label(Word("시설 이름", "Facilities"), 152, 51, Pine, Paper, () => {
                showFacilities = !showFacilities;
                toggle.text = showFacilities ? Word("이름 숨기기", "Hide names") : Word("시설 이름", "Facilities");
            });
            Anchor(toggle, Vector2.one, new Vector2(-100, -47));
            overview = Label(Word("전체 보기", "Overview"), 152, 51, Pine, Paper, () => {
                if (viewingIsland) ShowHome();
                else Overview();
            });
            Anchor(overview, Vector2.one, new Vector2(-263, -47));
            harborButton = Label(Word("항구 보기", "Harbor"), 152, 51, Pine, Paper, () => {
                if (viewingHarbor) ShowHome();
                else ShowHarbor();
            });
            Anchor(harborButton, new Vector2(0, 1), new Vector2(100, -47));
            details = Label("", 620, 62, Pine, Paper, Close);
            Anchor(details, new Vector2(.5f, 0), new Vector2(0, 58));
            if (map.TryGetComponent<ZooLayout>(out _)) { CreateEditControls(); StartLife(); }
            ShowHome();
            ImportReturns();
        }

        static void Anchor(Text text, Vector2 pivot, Vector2 pos)
        {
            var rect = (RectTransform)text.transform.parent;
            rect.anchorMin = rect.anchorMax = pivot;
            rect.anchoredPosition = pos;
        }

        Text Label(string caption, int width, int height, Color background, Color foreground, UnityEngine.Events.UnityAction action)
        {
            var box = new GameObject("Map " + caption, typeof(RectTransform), typeof(ZooPlate), typeof(Button));
            var rect = (RectTransform)box.transform;
            rect.SetParent(safe, false);
            rect.sizeDelta = new Vector2(width, height);
            var image = box.GetComponent<Image>();
            image.color = background;
            var button = box.GetComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (action != null) button.onClick.AddListener(action);
            var text = new GameObject("Caption", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(rect, false);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.sizeDelta = new Vector2(-20, -6);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.font = font; text.color = foreground; text.fontStyle = FontStyle.Bold;
            text.fontSize = 23; text.resizeTextForBestFit = true; text.resizeTextMinSize = 14; text.resizeTextMaxSize = 23;
            text.text = caption;
            return text;
        }

        void Close()
        {
            details.transform.parent.gameObject.SetActive(false);
            if (editButton) Show(editButton, true);
            Dismiss();
        }

        void FitScreen()
        {
            framedAspect = view.aspect;
            // Leave enough ocean around the island for both portrait and landscape displays.
            navigation.maxZoom = Mathf.Min(155f, Mathf.Max(islandHalfHeight, islandHalfWidth / framedAspect));
        }

        public void ShowHome()
        {
            Close();
            FitScreen();
            navigation.focus = savingEnabled && herd.Data.customPark ? new Vector3(0, 0, -4) : home;
            view.orthographicSize = HomeZoom;
#if UNITY_EDITOR
            if (ZooTravel.SampleFolder.Length>0)
            {
                navigation.focus = new Vector3(0,0,7.8f);
                view.orthographicSize = Mathf.Max(22f,39f/framedAspect);
            }
#endif
            navigation.ApplyView();
            homeFocus = navigation.focus;
            UpdateButtons(false, false);
        }

        public void Overview()
        {
            Close();
            FitScreen();
            var centre = (navigation.mapMin + navigation.mapMax) * .5f;
            navigation.focus = new Vector3(centre.x, 0, centre.y);
            view.orthographicSize = navigation.maxZoom;
            navigation.ApplyView();
            overviewFocus = navigation.focus;
            overviewSize = view.orthographicSize;
            UpdateButtons(true, false);
        }

        public void ShowHarbor()
        {
            Close();
            FitScreen();
            navigation.focus = new Vector3(0, 0, -55.5f);
            view.orthographicSize = Mathf.Clamp(34f / framedAspect, 19.6f, 22f);
            navigation.ApplyView();
            overviewFocus = navigation.focus;
            overviewSize = view.orthographicSize;
            UpdateButtons(false, true);
        }

        void UpdateButtons(bool island, bool harbor)
        {
            viewingIsland = island;
            viewingHarbor = harbor;
            if (savingEnabled) UpdateLifeUI();
            harborButton.text = harbor ? Word("기본 보기", "Home") : Word("항구 보기", "Harbor");
            overview.text = island ? Word("기본 보기", "Home") : Word("전체 보기", "Overview");
            if (!parkTools) return;
            static void SetIcon(Text label,ZooIcon icon)
            {
                var glyph=label.transform.parent.GetComponentInChildren<ZooGlyph>(true);
                if(glyph.icon==icon) return;
                glyph.icon=icon;
                glyph.SetVerticesDirty();
            }
            SetIcon(harborButton,harbor ? ZooIcon.Home : ZooIcon.Anchor);
            SetIcon(overview,island ? ZooIcon.Home : ZooIcon.Map);
        }

        string RegionName(HabitatRegion r) => (ko ? r.displayName : r.environment.ToString()) +
            (ZooStore.LandNumber(r.habitatId) > 1 ? " " + ZooStore.LandNumber(r.habitatId) : "");
        string FacilityName(MapFacility f) => f.kind switch
        {
            MapFacilityKind.Entrance => Word("정문", "Entrance"),
            MapFacilityKind.StaffOffice or MapFacilityKind.RestRoom => Word("직원", "Staff"),
            MapFacilityKind.Shelter => Word("보호소", "Shelter"),
            MapFacilityKind.Decoration => DecorName(f.name),
            _ => f.name
        };

        void Inspect(HabitatRegion region)
        {
            if (editing) { SelectObject(region.transform); return; }
            if (savingEnabled && centres.ContainsKey(region)) { ShowPen(herd.Pen(region.habitatId)); return; }
            if (!centres.TryGetValue(region, out var centre)) return;
            Focus(region.transform.position + centre, RegionName(region) + "   ·   " + Word($"정원 {region.capacity}마리", $"Capacity {region.capacity}"));
        }

        void Inspect(MapFacility f)
        {
            if (!f.gameObject.activeInHierarchy) return;
            if (editing) { SelectObject(f.transform); return; }
            if (savingEnabled && f.kind is MapFacilityKind.StaffOffice or MapFacilityKind.RestRoom) { Visit(Page.Team); return; }
            if (savingEnabled && f.kind == MapFacilityKind.Shelter) { OpenShelter(); return; }
            var description = f.kind switch
            {
                MapFacilityKind.Entrance => Word("중앙 광장과 관람로 입구", "Central plaza and visitor path"),
                MapFacilityKind.StaffOffice or MapFacilityKind.RestRoom => Word("사육사 관리와 꾸미기", "Manage keepers and furnish the room"),
                MapFacilityKind.Shelter => Word($"보호소 정원 {f.capacity}마리", $"Shelter capacity {f.capacity}"),
                MapFacilityKind.Decoration => Word("배치 편집에서 위치와 방향을 바꿀 수 있어요","Move or rotate in Edit park"),
                _ => ""
            };
            Focus(f.transform.position, FacilityName(f) + "   ·   " + description);
        }

        void Focus(Vector3 position, string message)
        {
            Dismiss();
            navigation.focus = new Vector3(position.x, 0, position.z);
            view.orthographicSize = Mathf.Min(view.orthographicSize, 7.2f);
            navigation.ApplyView();
            details.text = message + "      ×";
            details.transform.parent.gameObject.SetActive(true);
            if (editButton) Show(editButton, false);
            if (savingEnabled) UpdateLifeUI();
        }

        public void SelectAt(Vector2 point)
        {
            if (page == Page.Team || ShelterBillOpen || OperationsOpen || GuidebookOpen) return;
            if (hudMenu && hudMenu.gameObject.activeSelf) { HideParkMenu(); return; }
            if (Shopping || parkGuide || FirstReturnOpen || GuidingOpening) return;
            if (editing) { EditTap(point); return; }
            if (savingEnabled && FirstStepsActive && page != Page.Place) return;
            if (page == Page.ChoosePen) { PickAt(point); return; }
            if (page == Page.Place) { PlacementTap(point); return; }
            if (page == Page.Site) { ChooseShop(point); return; }
            if (savingEnabled && TryCleanDropping(point)) return;
            if (savingEnabled && TapStreet(point)) return;
            if (savingEnabled && (page is Page.Home or Page.ExpansionMap or Page.Expansion) && TryAreaTap(point)) return;
            if (page == Page.ExpansionMap) return;
            if (Physics.Raycast(view.ScreenPointToRay(point), out var hit, view.farClipPlane))
            {
                if (savingEnabled && InspectTrade(hit.collider.transform)) return;
                var actor = hit.collider.GetComponentInParent<ZooResident>();
                if (actor && actors.ContainsKey(actor.Animal)) { SelectAnimal(actor.Animal); return; }
                if (hit.collider.GetComponentInParent<ZooHarbor>())
                {
                    ShowHarbor();
                    return;
                }
                var facility = hit.collider.GetComponentInParent<MapFacility>();
                if (facility && facility.transform.IsChildOf(map.transform)) { Inspect(facility); return; }
                var region = hit.collider.GetComponentInParent<HabitatRegion>();
                if (!region) region = map.ResolveHabitat(hit.collider);
                if (region && centres.ContainsKey(region)) { Inspect(region); return; }
                // An uncleared grove should not reveal the underlying habitat.
                var tile = hit.collider.GetComponentInParent<MapTile>();
                if (tile && tile.Map == map && (tile.kind == MapTileKind.Reserved || region && !region.initiallyUnlocked))
                {
                    navigation.focus = tile.transform.position;
                    view.orthographicSize = Mathf.Min(view.orthographicSize, 8.5f);
                    navigation.ApplyView();
                }
            }
            Close();
        }

        ZooParkPaving paving;
        Light parkSun;
        Color originalSunColor;
        float originalSunIntensity, originalShadowStrength;
        Image skyTint;
        int lightMinute = -1;

        void RestoreParkLight()
        {
            if (lightMinute < 0) return;
            if (parkSun)
            {
                parkSun.color = originalSunColor;
                parkSun.intensity = originalSunIntensity;
                parkSun.shadowStrength = originalShadowStrength;
                parkSun = null;
            }
            if (skyTint) skyTint.enabled = false;
            lightMinute = -1;
        }

        void UpdateParkLight()
        {
            int minute = savingEnabled ? Visits.MinuteOfDay : 12 * 60;
            if (minute >= 9 * 60 && minute <= 17 * 60 || !view.enabled ||
                UnityEngine.SceneManagement.SceneManager.GetActiveScene() != gameObject.scene)
            {
                RestoreParkLight();
                return;
            }
            // The same moonlight continues across midnight. No rendering changes while the clock is paused.
            if (minute <= 6 * 60 || minute >= 20 * 60) minute = 20 * 60;
            if (minute == lightMinute) return;
            if (lightMinute < 0)
            {
                var sun = RenderSettings.sun;
                if (sun && sun.gameObject.scene == gameObject.scene)
                {
                    parkSun = sun;
                    originalSunColor = sun.color;
                    originalSunIntensity = sun.intensity;
                    originalShadowStrength = sun.shadowStrength;
                }
            }
            lightMinute = minute;
            bool dawn = minute < 9 * 60;
            float phase = dawn ? Mathf.InverseLerp(9 * 60, 6 * 60, minute) : Mathf.InverseLerp(17 * 60, 20 * 60, minute);
            float glow = Mathf.SmoothStep(0, 1, phase * 2);
            float night = Mathf.SmoothStep(0, 1, phase * 2 - 1);
            Color warm = dawn ? new Color(1, .81f, .70f) : new Color(1, .69f, .44f);
            if (parkSun)
            {
                parkSun.color = Color.Lerp(Color.Lerp(originalSunColor, warm, glow), new Color(.56f, .72f, 1), night);
                parkSun.intensity = originalSunIntensity * (1 - .1f * glow - .37f * night);
                parkSun.shadowStrength = originalShadowStrength * (1 - .5f * night);
            }
            // The unlit hex sea and paths need the same shift. Keep this below all HUD and touch targets.
            if (!skyTint)
            {
                var layer = At(canvas.transform, "Park sky tint", BL, 0, 0, 0, 0);
                layer.anchorMax = TR;
                layer.SetAsFirstSibling();
                skyTint = layer.gameObject.AddComponent<Image>();
                skyTint.raycastTarget = false;
            }
            skyTint.color = Color.Lerp(new Color(1, dawn ? .62f : .5f, .26f, .09f * glow),
                new Color(.07f, .14f, .38f, .38f), night);
            skyTint.enabled = true;
        }

        void OnDestroy() { ClearSite(); DisposeOffice(); SaveLife(); fieldKeepers?.Dispose(); guests?.Dispose(); overlay?.Dispose(); exhibits?.Dispose(); paving?.Dispose(); if (canvas) Destroy(canvas.gameObject); }
        void OnDisable() { StopOpeningShow(false); CloseBondPanel(); RestoreParkLight(); CancelStroke(); tracking = draggingPlacement = grabbedPlacement = false; overlay?.Clear(); if (canvas) canvas.enabled = false; }
        void OnEnable() { if (canvas && !Shopping) canvas.enabled = true; }
        void OnApplicationFocus(bool focus) { OfflineFocus(focus); if (!focus) { CancelStroke(); tracking = draggingPlacement = grabbedPlacement = false; SaveLife(); } }

        void LateUpdate()
        {
            FitSafeArea();
            huntingSurvey?.Tick();
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
            if (UpdateCheatConsole()) return;
#endif
            if (officeTransition) return;
            if (TickOffline())
            {
                if (!awayWriteFailed && !herd.Store.AwayPending) TickLife();
                return;
            }
            // Resolve any offline receipt before attaching a new live field.
            if (resumeCheckPending && !switchingScene)
            {
                resumeCheckPending = false;
                OfferInterruptedHunt();
                return;
            }
            if (InOffice || workPanel)
            {
                TickLife();
                return;
            }
            if (OpeningShowActive) { TickOpeningShow(); return; }
            if (switchingScene || Shopping)
            {
                RestoreParkLight();
                if (!switchingScene) TickLife();
                return;
            }
            if (!Mathf.Approximately(view.aspect, framedAspect))
            {
                if (page == Page.ChoosePen) ChooseDestination();
                else if (viewingIsland) Overview();
                else if (viewingHarbor) ShowHarbor();
                else if (!editing && page == Page.Home && (navigation.focus - homeFocus).sqrMagnitude < .001f &&
                    Mathf.Abs(view.orthographicSize - HomeZoom) < .01f)
                    ShowHome();
                else
                {
                    FitScreen();
                    view.orthographicSize = Mathf.Min(view.orthographicSize, navigation.maxZoom);
                    navigation.ApplyView();
                }
            }
            if ((viewingIsland || viewingHarbor) && ((navigation.focus - overviewFocus).sqrMagnitude > .001f ||
                Mathf.Abs(view.orthographicSize - overviewSize) > .01f))
                UpdateButtons(false, false);
            TickLife();
            UpdateParkLight();
            PlacePins();
            if (savingEnabled) PositionTradeUI();
            if (savingEnabled)
            {
                if (GuidebookOpen) { TickGuidebook(); return; }
                if (!OperationsOpen) TickShelterBill();
                TickAnimalNeeds();
                TickParkOperations();
                if (OperationsOpen) return;
            }
            if (parkGuide || FirstReturnOpen || HuntReceiptOpen || BondPanelOpen || ShelterBillOpen) return;
            if (savingEnabled) FocusParkLesson();
            if (GuidingOpening) return;
            if (offer == null && !hiringShade && !storageShade) ReadTap();
            if (editing) ReadBuildKeys();
        }

        void FitSafeArea()
        {
            Vector2 size = new Vector2(view.pixelWidth, view.pixelHeight);
            if (size.x < 1 || size.y < 1) return;
            var area = view.targetTexture ? new Rect(Vector2.zero, size) : Screen.safeArea;
            if (area.width <= 0 || area.height <= 0) area = new Rect(Vector2.zero, size);
            if (area != lastSafeArea || size != lastScreenSize)
            {
                safe.anchorMin = area.min / size;
                safe.anchorMax = area.max / size;
                safe.offsetMin = safe.offsetMax = Vector2.zero;
                lastSafeArea = area;
                lastScreenSize = size;
                if (welcomeFrame)
                {
                    welcomeFrame.anchorMin = safe.anchorMin;
                    welcomeFrame.anchorMax = safe.anchorMax;
                }
            }
        }

        void PlacePins()
        {
            if (lastScreenSize.x < 1 || lastScreenSize.y < 1) return;
            var area = lastSafeArea;
            var scale = canvas.scaleFactor;
            PositionChoices(area, scale);
            bool showMapPins = (!savingEnabled || !FirstStepsActive) &&
                (editing ? tool == BuildTool.Move && selected == null : !savingEnabled || page == Page.Home);
            bool showDetails = details.transform.parent.gameObject.activeSelf;
            bool feesVisible = shelterFeesButton && shelterFeesButton.gameObject.activeInHierarchy;
            float controlsHeight = !savingEnabled ? 85 : !transitExtraVisible ? 160 : transitBothVisible ? 298 : 228;
            foreach (var pin in pins)
            {
                if (!showMapPins || !pin.owner.gameObject.activeInHierarchy ||
                    (editing ? pin.owner == layout.entrance : savingEnabled && !showFacilities))
                {
                    if (pin.label.gameObject.activeSelf) pin.label.gameObject.SetActive(false);
                    continue;
                }
                var screen = (Vector2)view.WorldToScreenPoint(pin.owner.position + pin.offset);
                screen.y += (pin.facility ? 50f : 43f) * scale;
                var margin = pin.label.sizeDelta * scale * .5f;
                bool visible = area.Contains(screen);
                if (!editing && savingEnabled && (screen.y + margin.y > area.yMax - 93 * scale ||
                    screen.y - margin.y < area.yMin + (area.width / scale < 1160 ? 200 : 110) * scale)) visible = false;
                if (editing && screen.y - margin.y <= area.yMin + 138 * scale) visible = false;
                screen.x = Mathf.Clamp(screen.x, area.xMin + margin.x, area.xMax - margin.x);
                screen.y = Mathf.Clamp(screen.y, area.yMin + margin.y, area.yMax - margin.y);
                if (screen.y + margin.y > area.yMax - 80 * scale &&
                    (screen.x + margin.x > area.xMax - 350 * scale || screen.x - margin.x < area.xMin + 184 * scale))
                    visible = false;
                if (!editing && editButton && screen.y - margin.y < area.yMin + controlsHeight * scale &&
                    screen.x + margin.x > area.xMax - 184 * scale) visible = false;
                if (showDetails && screen.y - margin.y < area.yMin + 96 * scale &&
                    Mathf.Abs(screen.x - area.center.x) < 310 * scale + margin.x) visible = false;
                if (!editing && savingEnabled && page == Page.Home && screen.y + margin.y > area.yMax - 157 * scale &&
                    screen.x - margin.x < area.xMin + 390 * scale) visible = false;
                if (feesVisible && screen.y + margin.y > area.yMax - 157 * scale &&
                    screen.x + margin.x > area.xMax - 245 * scale) visible = false;
                if (pin.label.gameObject.activeSelf != visible) pin.label.gameObject.SetActive(visible);
                if (visible) SetMapPin(pin.label, screen);
            }
            if (savingEnabled)
            {
                PlaceParkActions(area,scale);
                PositionAreas(area,scale);
            }
        }

        void ReadTap()
        {
            var touch = Touchscreen.current;
            if (touch != null && (touch.primaryTouch.press.isPressed || touch.primaryTouch.press.wasReleasedThisFrame))
            {
                int count = 0;
                foreach (var t in touch.touches) if (t.press.isPressed) count++;
                var t0 = touch.primaryTouch;
                if (count > 1 || t0.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled) { CancelStroke(); tracking = draggingPlacement = grabbedPlacement = false; return; }
                Track(t0.position.ReadValue(), t0.press.wasPressedThisFrame, t0.press.wasReleasedThisFrame, t0.touchId.ReadValue());
            }
            else if (Mouse.current != null)
            {
                var mouse = Mouse.current;
                Track(mouse.position.ReadValue(), mouse.leftButton.wasPressedThisFrame, mouse.leftButton.wasReleasedThisFrame, -1);
            }
        }

        void Track(Vector2 point, bool pressed, bool released, int id)
        {
            if (pressed)
            {
                tracking = !EventSystem.current || !EventSystem.current.IsPointerOverGameObject(id);
                finger = id; down = point;
            }
            if (TrackPath(point, pressed, released, id)) return;
            if (pressed)
            {
                grabbedPlacement=tracking && OverPlacement(point);
                draggingPlacement=false;
                if(grabbedPlacement)
                {
                    flying=false;
                    grabOrigin=editing ? target : shopCell.Value;
                    GroundPoint(point,out grabPoint);
                }
            }
            if(grabbedPlacement && tracking && finger==id)
            {
                if(!draggingPlacement && Vector2.Distance(down,point)>6*canvas.scaleFactor) draggingPlacement=true;
                if(draggingPlacement) DragPlacement(point,!released);
                if(released) tracking=draggingPlacement=grabbedPlacement=false;
                return;
            }
            float threshold = 12f * canvas.scaleFactor;
            if (tracking && (finger != id || (down - point).sqrMagnitude > threshold * threshold))
            {
                tracking = false;
                flying = false;
                if (following) { following = false; UpdateLifeUI(); }
            }
            if (!tracking || !released) return;
            tracking = false;
            SelectAt(point);
        }
    }
}
