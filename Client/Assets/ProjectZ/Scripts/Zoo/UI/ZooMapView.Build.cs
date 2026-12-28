using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Cell = UnityEngine.Vector2Int;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        enum BuildTool { Move, AddRoad, Erase }
        static readonly Color Mint = new Color32(144, 239, 192, 255);
        static readonly Color Wheat = new Color32(255, 211, 115, 255);
        static readonly Color Warning = new Color32(255, 183, 157, 255);
        static readonly Color Ink = new Color32(13, 51, 46, 250);
        ZooLayout layout;
        ZooPlacement placement;
        ZooPlacementOverlay overlay;
        ZooPlacement.Item selected;
        ZooPlacement.Plan proposal;
        BuildTool tool;
        bool editing;
        Cell target;
        int turns;
        Cell? roadHover, routeTarget;
        readonly System.Collections.Generic.List<Cell> pathPreview = new();
        Text confirmPath, cancelPath;
        Text returnDecor;
        Text editButton, instruction, move, addRoad, erase, back, accept, rotate, cancel, buildShop;

        void CreateEditControls()
        {
            layout = map.GetComponent<ZooLayout>();
            editButton = Label(Word("배치 편집", "Edit park"), 158, 54, Wheat, Ink, ToggleEditing);
            Anchor(editButton, new Vector2(1, 0), new Vector2(-103, 51));
            Text Control(string caption, int width, int x, UnityEngine.Events.UnityAction action)
            {
                var text = Label(caption, width, 56, Ink, Paper, action);
                Anchor(text, new Vector2(.5f, 0), new Vector2(x, 52));
                Show(text, false);
                return text;
            }
            CreatePathPicker();
            cancelPath = Control(Word("경로 취소", "Cancel path"), 168, -123, () => SetTool(BuildTool.AddRoad));
            confirmPath = Control("", 228, 84, () => { if (routeTarget.HasValue) EditRoad(routeTarget.Value); });
            Style(confirmPath, Mint, Ink);
            move = Control(Word("시설 이동", "Move"), 148, -237, () => SetTool(BuildTool.Move));
            addRoad = Control(Word("길 놓기", "Lay path"), 148, -79, () => SetTool(BuildTool.AddRoad));
            erase = Control(Word("길 지우기", "Erase path"), 148, 79, () => SetTool(BuildTool.Erase));
            back = Control(Word("되돌리기", "Undo"), 148, 237, UndoMove);
            buildShop = Control(Word("상점", "Shop"), 148, 0, () => { ToggleEditing(); OpenMarket(); });
            Anchor(buildShop, TR, new Vector2(-268, -47));
            cancel = Control(Word("선택 취소", "Cancel"), 160, -170, CancelMove);
            rotate = Control(Word("회전 60°", "Turn 60°"), 160, 0, RotateMove);
            accept = Control(Word("적용", "Apply"), 160, 170, ApplyMove);
            returnDecor = Control(Word("보관함으로", "Store"),160,0,StoreSelected);
            Anchor(returnDecor,TL,new Vector2(107,-47));
            instruction = Label("", 622, 45, Ink, Paper, null);
            var box = instruction.transform.parent;
            box.GetComponent<Button>().enabled = false;
            box.GetComponent<Image>().raycastTarget = false;
            instruction.resizeTextMaxSize = 21;
            Anchor(instruction, new Vector2(.5f, 0), new Vector2(0, 112));
            Show(instruction, false);
            CreateDistrictGuide();
        }

        static void Show(Text text, bool on)
        {
            var box = text.transform.parent.gameObject;
            if (box.activeSelf != on) box.SetActive(on);
        }

        static void Style(Text text, Color background, Color foreground, bool enabled = true)
        {
            var parent = text.transform.parent;
            var button = parent.GetComponent<Button>();
            button.interactable = enabled;
            parent.GetComponent<Image>().color = background;
            text.color = foreground;
        }

        void ToggleEditing()
        {
            if (!editing && savingEnabled && (herd.Data.NeedsLand && herd.Data.landOrders.Count == 0 ||
                !herd.Data.NeedsLand && FirstStepsActive)) return;
            if (placement == null)
            {
                placement = new ZooPlacement(map);
                overlay = new ZooPlacementOverlay(map, placement);
            }
            Close();
            editing = !editing;
            if (savingEnabled) StyleEditControl();
            overlay.SetEditing(editing);
            if (savingEnabled)
            {
                lifeUI.gameObject.SetActive(!editing);
                guests.SetEditing(editing);
                if (!editing)
                {
                    guests.Rebuild();
                    foreach (var pen in placement.OpenPens) exhibits.Refresh(pen);
                }
                else districtVersion = -1;
            }
            tracking = false;
            Show(toggle, !editing);
            Show(overview, !editing);
            Show(harborButton, !editing);
            // The hand points down at Place from just above the bottom edge.
            if (editing)
                Anchor(instruction, GuidedInstall ? new Vector2(.5f, 1) : Bottom,
                    GuidedInstall ? new Vector2(0, -52) : new Vector2(0, 112));
            Show(instruction, editing);
            foreach (var pin in pins)
            {
                pin.label.sizeDelta = editing ? new Vector2(pin.facility ? 123 : 90, 36) :
                    new Vector2(pin.facility ? 150 : 102, pin.facility ? 42 : 44);
            }
            editButton.text = editing ? Word("편집 완료", "Done") : Word("배치 편집", "Edit park");
            Anchor(editButton, new Vector2(1, editing ? 1 : 0), new Vector2(-103, editing ? -47 : 51));
            SetTool(BuildTool.Move);
            if (!editing && savingEnabled) UpdateLifeUI();
            if (editing && (viewingHarbor || viewingIsland)) ShowHome();
        }

        void SetTool(BuildTool mode)
        {
            CancelStroke();
            grabbedPlacement=draggingPlacement=false;
            tool = mode;
            selected = null;
            roadHover = routeTarget = null;
            proposal = null;
            overlay.Clear();
            Toolbar();
            if (!editing) return;
            if (mode == BuildTool.AddRoad) overlay.ShowConnections();
            Say(mode switch
            {
                BuildTool.AddRoad => pathStyle == ZooPathStyle.Staff
                    ? Word("청회색 길은 직원만 이용해요  ·  길에서 끌어 칠하세요", "Staff only  ·  Drag from a path to paint")
                    : Word("빈 땅을 눌러 연결하거나 기존 길에서 끌어 칠하세요", "Tap open ground to connect or drag from a path to paint"),
                BuildTool.Erase => Word("지울 길을 누르세요  ·  관람에 필요한 길은 유지합니다", "Tap to erase  ·  Guest access is protected"),
                _ => Word("옮길 건물이나 개방된 사육장을 선택하세요", "Select a building or an open habitat")
            });
        }

        void Toolbar()
        {
            UpdateDistrictGuide();
            bool pendingPath = editing && routeTarget.HasValue;
            Show(confirmPath, pendingPath);
            Show(cancelPath, pendingPath);
            if (pendingPath)
                confirmPath.text = Word($"{FinishName(pathStyle)} {pathPreview.Count}칸 연결", $"{FinishName(pathStyle)} · {pathPreview.Count} tiles");
            bool guided = GuidedInstall;
            bool choosing = editing && selected == null && !pendingPath && !guided;
            if (editing) Show(editButton, !Installing && !guided);
            Show(move, choosing); Show(addRoad, choosing); Show(erase, choosing); Show(back, choosing);
            Show(buildShop, choosing && savingEnabled);
            RefreshPathPicker(choosing && tool == BuildTool.AddRoad);
            Show(accept, editing && selected != null);
            Show(cancel, editing && selected != null && !guided);
            bool canTurn = selected != null && selected.CanRotate && (!guided || selected.habitat);
            Show(rotate, editing && canTurn);
            Show(returnDecor,editing && selected!=null && selected.IsDecoration && selected.Installed);
            if (choosing)
            {
                void Mark(Text label, bool active) => Style(label, active ? Mint : Ink, active ? Ink : Paper);
                Mark(move, tool == BuildTool.Move);
                Mark(addRoad, tool == BuildTool.AddRoad);
                Mark(erase, tool == BuildTool.Erase);
                Style(back, Ink, Paper, placement.CanUndo);
            }
            if (selected != null)
            {
                cancel.text = Installing ? Word("나중에 배치", "Place later") : Word("선택 취소", "Cancel");
                accept.text = Installing ? Word("배치 완료", "Place") : Word("적용", "Apply");
                Style(accept, Mint, Ink, proposal != null && proposal.valid);
                int shift = selected.CanRotate ? 170 : 85;
                Anchor(cancel, new Vector2(.5f, 0), new Vector2(-shift, 52));
                Anchor(rotate, Bottom, new Vector2(guided && canTurn ? -85 : 0, 52));
                Anchor(accept, Bottom, new Vector2(guided ? (canTurn ? 85 : 0) : shift, 52));
                if (guided && !storageShade) FocusFirstPlot();
            }
        }

        void Say(string message, bool warning = false)
        {
            instruction.color = warning ? Warning : Paper;
            instruction.text = message;
        }

        string Explain(Problem issue) => issue switch
        {
            Problem.Storage => SaveError,
            Problem.NoChange => Word("이미 같은 포장이에요", "This surface is already in place"),
            Problem.Restricted => Word("정문과 사육장·매점까지 손님이 다닐 길을 남겨 주세요", "Keep a public path from the gate to exhibits and kiosks"),
            Problem.Outside => Word("바다와 높은 지형에는 놓을 수 없습니다", "Choose flat land away from the water"),
            Problem.Fixed => Word("항구·부두·정문과 기존 도로는 고정입니다", "The harbor, entrance and original paths are fixed"),
            Problem.Locked => Word("아직 개간하지 않은 땅입니다", "This land is still locked"),
            Problem.Occupied => Word("시설 또는 출입구가 겹칩니다. 다른 칸을 선택하세요", "A facility or its door would overlap"),
            Problem.Road => Word("기존 길과 겹칩니다. 빈 땅을 선택하세요", "Choose a spot off the existing path"),
            Problem.Disconnected => Word("입구에서 이어지는 길이 필요합니다", "Keep a connected route to the entrance"),
            _ => ""
        };

        void SelectObject(Transform root)
        {
            var item = placement.Items.FirstOrDefault(i => i.root == root);
            if (item?.habitat && savingEnabled && !herd.IsOpen(herd.Pen(item.habitat.habitatId)))
            { Say(Explain(Problem.Locked), true); return; }
            if (item == null || item.facility && !item.Installed) { Say(Explain(Problem.Fixed), true); return; }
            selected = item;
            target = placement.CellAt(item.Position);
            turns = item.Turns;
            PreviewMove();
        }

        bool Installing => selected != null && !selected.Installed;
        bool GuidedInstall => GuidingPlot || editing && savingEnabled && GuidingShelter;

        void FocusFirstPlot()
        {
            if (!GuidedInstall || parkGuide) return;
            // Keep the whole map draggable, but never point at a disabled placement button.
            if (proposal != null && proposal.valid)
                ZooSpotlight.Focus(canvas.transform, (RectTransform)accept.transform.parent, false);
            else ZooSpotlight.Clear(canvas.transform);
        }

        void BeginInstall(ZooPlacement.Item item)
        {
            if (item == null || item.Installed) return;
            if (savingEnabled && !item.IsDecoration)
            {
                if (herd.Data.HasWork) { ShowConstruction(); return; }
                if (item.habitat && !herd.Store.HabitatRoom)
                {
                    Notify(Word($"사육장 {herd.Data.HabitatCapacity}곳 배치 완료  ·  땅을 해금하면 한 곳 더 배치할 수 있어요",
                        "All habitat sites occupied. Unlock a district for one more site."),4);
                    return;
                }
            }
            if (item.habitat ? !herd.Data.IsLandPurchased(item.habitat) :
                !item.IsDecoration && !herd.Data.IsPurchased(item.facility.kind)) return;
            ToggleEditing();
            selected = item;
            target = placement.CellAt(item.Position);
            turns = 0;
            if (item.habitat)
            {
                var pen = herd.Pen(item.habitat.habitatId);
                exhibits.Refresh(pen, 1);
                while (turns < 6 && !placement.SuggestLand(item, navigation.focus, out target, turns)) turns++;
                if (turns == 6)
                {
                    ToggleEditing();
                    UpdateLifeUI();
                    Notify(Word("공간이 부족해 땅을 보관했어요. 자리를 비워 주세요", "Plot stored. Free up space before placing it."));
                    return;
                }
                PreviewMove();
                navigation.focus = proposal.position + proposal.rotation * pen.Centre;
                view.orthographicSize = Mathf.Min(navigation.maxZoom, Mathf.Max(21, 19 / view.aspect));
                navigation.ApplyView();
                if (herd.Data.FirstHunt) ExplainPlotPlacement();
                return;
            }
            // Prefer the authored site, then the nearest buildable hex if the layout has changed.
            if (!placement.Preview(item, target, 0).valid)
            {
                var sites = map.GetSurfaceTiles().Where(t => t.level == 0)
                    .OrderBy(t => (t.transform.position - item.Position).sqrMagnitude).ToArray();
                bool found=false;
                for (int angle=0; angle<(item.CanRotate ? 6 : 1) && !found; angle++)
                {
                    foreach (var cell in sites)
                    {
                        if (!placement.Preview(item, cell.coordinate, angle).valid) continue;
                        target = cell.coordinate;
                        turns = angle;
                        found=true;
                        break;
                    }
                }
                if(!found)
                {
                    ToggleEditing();
                    Notify(Word("빈자리가 없어 상품을 보관했어요. 공간을 확보한 뒤 배치하세요",
                        "No available space. The item is in storage."));
                    return;
                }
            }
            PreviewMove();
            navigation.focus = proposal.position;
            view.orthographicSize = Mathf.Max(9.5f, 8f / view.aspect);
            navigation.ApplyView();
        }

        void CancelMove()
        {
            if (GuidedInstall) return;
            if (!Installing) { SetTool(BuildTool.Move); return; }
            ToggleEditing();
            if(!herd.Data.NeedsLand) Notify(Word("보관함에서 다시 배치할 수 있어요","Place it later from storage"));
        }

        void StoreSelected()
        {
            if(!editing || selected==null || !selected.IsDecoration || Installing) return;
            var issue=placement.StoreDecoration(selected);
            if(issue!=Problem.None) { Say(Explain(issue),true); return; }
            overlay.Rebuild();
            SetTool(BuildTool.Move);
            Say(Word("보관함으로 옮겼어요  ·  첫 배치 경험치는 유지돼요","Stored  ·  First placement XP retained"));
        }

        void PreviewMove()
        {
            proposal = placement.Preview(selected, target, turns);
            overlay.Show(proposal);
            Toolbar();
            string title = selected.IsDecoration ? DecorName(selected.facility.name) :
                selected.facility ? FacilityName(selected.facility) : RegionName(selected.habitat);
            if (proposal.problem == Problem.NoChange)
                Say(title + CurrentDistricts(selected.pen) + Word("  ·  끌어서 이동", "  ·  Drag to move"));
            else if (!proposal.valid) Say(Explain(proposal.problem), true);
            else if (selected.IsDecoration) Say(title + Word("  ·  원하는 곳으로 끌어서 배치하세요", "  ·  Drag to an empty tile"));
            else if (Installing) Say(title + (proposal.connection.Count > 0
                ? Word($"  ·  끌어서 이동  ·  길 {proposal.connection.Count}칸 연결", $"  ·  Drag to move  ·  {proposal.connection.Count} new path tiles")
                : Word("  ·  끌어서 위치를 정한 뒤 배치하세요", "  ·  Drag to position, then place")));
            else if (proposal.connection.Count > 0)
                Say(title + Word($"  ·  노란 길 {proposal.connection.Count}칸을 함께 연결합니다", $"  ·  Connect {proposal.connection.Count} yellow path tiles"));
            else Say(title + Word("  ·  출입구가 길에 연결됩니다", "  ·  Door connected to path"));
        }

        void RotateMove()
        {
            if (parkGuide || selected == null || !selected.CanRotate || GuidedInstall && !selected.habitat) return;
            turns = (turns + 1) % 6;
            PreviewMove();
        }

        void ApplyMove()
        {
            if (parkGuide || selected == null || proposal == null || !proposal.valid) return;
            bool opening = Installing;
            bool guided = GuidedInstall;
            int previousXp=opening && selected.IsDecoration ? herd.Data.DecorationXp : 0;
            var issue = opening ? placement.Install(selected, target, turns) : placement.Move(selected, target, turns);
            if (issue != Problem.None) { Say(Explain(issue), true); return; }
            if (guided) ZooSpotlight.Clear(canvas.transform);
            if (opening && !selected.IsDecoration)
            {
                var position = selected.Position;
                buildingFirstShelter = false;
                overlay.Rebuild();
                ToggleEditing();
                Fly(position, 10f, false);
                WorkStarted();
                return;
            }
            overlay.Rebuild();
            if (opening)
            {
                var facility = selected.facility;
                ToggleEditing();
                Fly(facility.transform.position, 7.5f, false);

                Notify(facility.kind == MapFacilityKind.Decoration
                    ? DecorName(facility.name) + Word(" 배치 완료", " placed") +
                      (herd.Data.DecorationXp>previousXp ? Word($"  ·  경험치 +{ZooDecoration.FirstPlacementXp}",$"  ·  +{ZooDecoration.FirstPlacementXp} XP") : "")
                    : FacilityName(facility) + Word(" 배치 완료  ·  운영을 시작했어요", " placed and open"));
                return;
            }
            var benefits = CurrentDistricts(selected.pen);
            SetTool(BuildTool.Move);
            Say(benefits.Length > 0 ? Word("이동 완료","Moved") + benefits :
                Word("이동했습니다. 다른 시설을 선택할 수 있습니다", "Moved. Select another facility"));
        }

        void UndoMove()
        {
            if (!placement.CanUndo) return;
            if (!placement.Undo()) { Say(SaveError, true); return; }
            overlay.Rebuild();
            SetTool(tool);
            Say(Word("마지막 변경을 되돌렸습니다", "Last change undone"));
        }

        bool GroundCell(Vector2 screen, out Cell cell)
        {
            cell = default;
            var ray = view.ScreenPointToRay(screen);
            if (!new Plane(map.transform.up, map.transform.position).Raycast(ray, out float t)) return false;
            cell = placement.CellAt(ray.GetPoint(t));
            return true;
        }

        void EditTap(Vector2 point)
        {
            if (savingEnabled && tool == BuildTool.Move && selected == null && TryAreaTap(point)) return;
            if (!GroundCell(point, out var cell)) return;
            if (tool != BuildTool.Move) { EditRoad(cell); return; }
            EditObject(point, cell);
        }

        void EditRoad(Cell cell)
        {
            if (tool == BuildTool.Erase && savingEnabled && (herd.Data.visits.kiosks.Any(k => k.cell == cell) ||
                herd.Data.visits.ops.bins.Exists(p => placement.CellAt(p) == cell)))
            {
                roadHover = cell;
                overlay.ShowRoad(cell, false, true);
                Say(Word("편의시설이나 쓰레기통을 먼저 옮겨 주세요", "Move the service or litter bin first"), true);
                return;
            }
            bool remove = tool == BuildTool.Erase;
            var issue = remove ? placement.Road(cell, true) : PreviewPath(cell);
            if (!remove && issue == Problem.None)
            {
                if (pathPreview.Count > 1 && routeTarget != cell)
                {
                    routeTarget = roadHover = cell;
                    overlay.ShowRoute(pathPreview, pathStyle);
                    Toolbar();
                    Say(Word("다른 칸을 누르면 목적지를 바꿀 수 있어요", "Tap another tile to change the destination"));
                    return;
                }
                issue = placement.PaintPath(pathPreview, pathStyle);
            }
            FinishPathEdit(cell, issue, remove);
        }

        void FinishPathEdit(Cell cell, Problem issue, bool remove)
        {
            routeTarget = null;
            Toolbar();
            if (issue == Problem.None)
            {
                overlay.Rebuild();
                overlay.Clear();
                if (!remove) overlay.ShowConnections();
                Say(remove ? Word("길을 지웠습니다", "Path removed") :
                    Word($"{FinishName(pathStyle)} 적용 완료  ·  길에서 끌어 이어 칠하세요",
                        $"{FinishName(pathStyle)}  ·  Drag from any path to continue"));
            }
            else if (issue == Problem.NoChange)
            {
                overlay.ShowConnections();
                Say(Explain(issue));
            }
            else
            {
                overlay.ShowRoad(cell, false, tool == BuildTool.Erase);
                Say(Explain(issue), true);
            }
            roadHover = cell;
        }

        void EditObject(Vector2 point, Cell cell)
        {
            if (selected != null)
            {
                target = cell;
                PreviewMove();
                return;
            }
            if (Physics.Raycast(view.ScreenPointToRay(point), out var hit, view.farClipPlane))
            {
                if (savingEnabled && guests.Stands.TryGetValue(hit.collider.transform, out var service))
                {
                    ToggleEditing();
                    OpenKiosk(Visits.kiosks.IndexOf(service), true);
                    return;
                }
                var f = hit.collider.GetComponentInParent<MapFacility>();
                if (f) { SelectObject(f.transform); return; }
                if (hit.collider.GetComponentInParent<ZooHarbor>()) { Say(Explain(Problem.Fixed), true); return; }
                var h = hit.collider.GetComponentInParent<HabitatRegion>() ?? map.ResolveHabitat(hit.collider);
                if (h && centres.ContainsKey(h)) { SelectObject(h.transform); return; }
            }
            var item = placement.ItemAt(cell);
            if (item != null) SelectObject(item.root);
            else if (placement.CheckGround(cell) == Problem.Locked) Say(Explain(Problem.Locked), true);
            else Say(Word("건물이나 사육장의 이름을 눌러 선택하세요", "Tap the name of a building or habitat"));
        }

        void ReadBuildKeys()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (routeTarget.HasValue) SetTool(BuildTool.AddRoad);
                    else if (selected != null) CancelMove();
                    else ToggleEditing();
                    return;
                }
                if (kb.rKey.wasPressedThisFrame) RotateMove();
                if (kb.enterKey.wasPressedThisFrame) ApplyMove();
                if (kb.ctrlKey.isPressed && kb.zKey.wasPressedThisFrame && !Installing) UndoMove();
            }
            if (tool == BuildTool.Move || strokeStart.HasValue) return;
            // ReadTap owns confirmation. A touch can see the same guide as a mouse
            // while held, but the moment a pan or pinch takes over the guide goes away.
            var touch = Touchscreen.current?.primaryTouch;
            var mouse = Mouse.current;
            bool pressed = touch != null && touch.press.isPressed;
            if (!pressed && (mouse == null || touch != null && touch.press.wasReleasedThisFrame)) return;
            var p = pressed ? touch.position.ReadValue() : mouse.position.ReadValue();
            bool panning = pressed ? !tracking : mouse.middleButton.isPressed || mouse.rightButton.isPressed ||
                mouse.leftButton.isPressed && !tracking;
            if (panning || EventSystem.current && EventSystem.current.IsPointerOverGameObject(pressed ? finger : -1) ||
                !view.pixelRect.Contains(p) || !GroundCell(p, out var cell))
            {
                if (roadHover.HasValue && !routeTarget.HasValue) { roadHover = null; if (tool == BuildTool.AddRoad) overlay.ShowConnections(); else overlay.Clear(); }
                return;
            }
            if (roadHover == cell || routeTarget.HasValue) return;
            roadHover = cell;
            bool removing = tool == BuildTool.Erase;
            if (!removing && PreviewPath(cell) == Problem.None)
                overlay.ShowRoute(pathPreview, pathStyle);
            else if (!removing && placement.IsAdded(cell) && placement.Surface(cell) == pathStyle)
                overlay.ShowConnections();
            else overlay.ShowRoad(cell, removing && placement.CheckRoad(cell, true) == Problem.None, removing);
        }
    }
}
