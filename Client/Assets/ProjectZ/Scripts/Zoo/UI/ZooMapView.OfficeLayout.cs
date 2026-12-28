using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        sealed class OfficePiece
        {
            public int Index;
            public RectTransform Row;
            public Text Status, Bonus, Title;
            public ZooPlate Tag;
            public RawImage Icon;
        }

        // Reuse three rows when paging through desks, regardless of the size of the roster.
        const int DeskRows = 3;
        readonly OfficePiece[] officePieces = new OfficePiece[ZooState.FurnitureCount + DeskRows];
        RectTransform deskPaging;
        Text deskPageCount, previousDesks, nextDesks, officeEmptyText;
        int deskPage;

        static int PieceRow(int index) => index < ZooState.FurnitureCount ? index :
            ZooState.FurnitureCount + (index - ZooState.FurnitureCount) % DeskRows;

        void TurnDesks(int delta)
        {
            if (DraggingOffice || !ArrangingOffice) return;
            int start = (deskPage + delta) * DeskRows;
            if ((uint)start >= herd.Data.keepers.Count) return;
            SelectOfficePiece(ZooState.WorkstationIndex(start));
        }
        RectTransform officeEditor, officeEditActions, officeEmptyItems, officeDragBadge;
        Text officeHint, officeStore, officeSave, officeLoad, officeRotate, officeFurnitureShop;
        OfficePose[] officePreview;
        ZooFurnitureFootprint officeMarker;
        int officeSelection = -1;
        bool personalDeskArt;
        bool preparingBedroom;
        int requestedBedroom;
        Text placeEssential;
        static readonly StaffFurniture[] essentials = { StaffFurniture.Bed, StaffFurniture.Desk, StaffFurniture.LoungeChair };

        static int MissingEssential(OfficePose[] layout)
        {
            foreach (var item in essentials)
                if (!layout[(int)item].placed) return (int)item;
            return -1;
        }

        string RoomAction(int room) => room > herd.Data.Bedrooms ?
            Word("사무실 확장하기", "Expand office") : Word($"개인실 {room} 준비하기", $"Prepare room {room}");

        void PrepareBedroom(int room)
        {
            if (!InOffice)
            {
                requestedBedroom = room;
                OpenOffice();
                return;
            }
            if (room > herd.Data.Bedrooms)
            {
                if (herd.Data.officeExpansion < ZooState.MaxOfficeExpansion) OpenOfficeExpansionShop();
                else OfficeNote(Word("모든 개인실에 직원이 있어요", "All rooms are occupied"));
                return;
            }
            ViewOfficeZone(room);
            preparingBedroom = true;
            BeginOfficeEdit();
            OfficeNote(Word("채용 전에 침대와 책상, 의자를 놓아 주세요.", "Place a bed, desk and chair before hiring."));
        }

        void PlaceEssential()
        {
            if (!preparingBedroom || !ArrangingOffice || DraggingOffice) return;
            int index = MissingEssential(officeDraft);
            if (index < 0) return;
            officeSelection = index;
            var item = (StaffFurniture)index;
            var pose = item == StaffFurniture.LoungeChair ? OfficeFloor.ChairAtDesk(officeDraft[(int)StaffFurniture.Desk]) :
                OfficeFloor.InitialBedroom(officeZone)[index];
            bool Fits(OfficePose p) => OfficeFloor.CanPlace(index, p, officeDraft, officeZone, herd.Data.officeExpansion);
            if (Fits(pose)) { TryOfficePose(pose); return; }
            // Respect pieces the player placed manually. Try an open spot inside the same room.
            var box = OfficeFloor.Bedroom(officeZone);
            for (int turn = 0; turn < 2; ++turn)
            for (float z = box.yMax - .8f; z > box.yMin; z -= .2f)
            for (float x = box.xMin + .6f; x < box.xMax; x += .2f)
            {
                var option = OfficeFloor.At(item, new Vector3(x, 0, z), pose.turns + turn);
                if (Fits(option)) { TryOfficePose(option); return; }
            }
            OfficeNote(Word("공간이 부족해요. 놓아 둔 가구를 옮겨 주세요.", "Move another piece to make room."));
        }
        enum FurniturePage { Lounge, Work, Purchased }
        readonly Text[] furnitureTabs = new Text[3];
        RectTransform furniturePages;
        FurniturePage furniturePage;

        static FurniturePage PageFor(StaffFurniture piece) => piece switch
        {
            StaffFurniture.Workstation => FurniturePage.Work,
            StaffFurniture.MeetingTable or StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2 => FurniturePage.Lounge,
            _ => FurniturePage.Purchased
        };

        void ShowFurniturePage(FurniturePage group)
        {
            if (!ArrangingOffice || DraggingOffice || officeZone != 0) return;
            furniturePage = group;
            officeSelection = -1;
            for (int i = 0; i < officeDraft.Length; ++i)
            {
                if (!herd.Data.CanUseFurniture(i, 0) || PageFor(ZooState.FurnitureAt(i)) != group) continue;
                if (officeSelection < 0 || !officeDraft[i].placed) officeSelection = i;
                if (!officeDraft[i].placed) break;
            }
            RefreshOfficeEditor();
            if (officeSelection >= 0 && officeDraft[officeSelection].placed && officeRoom.Zoom > 1)
                officeRoom.FocusOn(officeDraft[officeSelection].Center, officeRoom.Zoom);
            UpdateOfficeOverlays();
        }

        void CreateOfficeEditor()
        {
            personalDeskArt = false;
            officeMarker = At(officeStage, "Furniture footprint", Mid, 0, 0, 0, 0)
                .gameObject.AddComponent<ZooFurnitureFootprint>();
            officeMarker.rectTransform.anchorMin = BL;
            officeMarker.rectTransform.anchorMax = TR;
            officeMarker.raycastTarget = false;
            officeMarker.gameObject.SetActive(false);
            var rail = officeEditor = At(officeRail, "Furniture", Mid, 0, 0, 392, 575);
            Copy(rail, Word("보유 가구", "My furniture"), -82, 260, 218, 52, 27, Ink);
            officeLoad = Copy(rail, "", 110, 260, 150, 44, 21, Forest, TextAnchor.MiddleRight);
            officeHint = Copy(rail, "", 0, 201, 382, 64, 20, Faded, TextAnchor.MiddleLeft, false);
            furniturePages = At(rail, "Furniture groups", Mid, 0, 202, 392, 54);
            for (int i = 0; i < furnitureTabs.Length; ++i)
            {
                var group = (FurniturePage)i;
                var tab = Panel(furniturePages, group.ToString(), Mid, (i - 1) * 131, 0, 125, 49, Pale, 20);
                string caption = group == FurniturePage.Lounge ? Word("휴게실", "Lounge") :
                    group == FurniturePage.Work ? Word("업무석", "Work") : Word("구매 가구", "Purchased");
                furnitureTabs[i] = Copy(tab, caption, 0, 1, 115, 44, 20, Forest, TextAnchor.MiddleCenter);
                Action(tab, () => ShowFurniturePage(group));
            }
            officeEmptyItems = Panel(rail, "No furniture", Mid, 0, -46, 392, 396, Pale, 27, true);
            Glyph(officeEmptyItems, ZooIcon.Storage, 0, 89, 80, Forest);
            officeEmptyText = Copy(officeEmptyItems, "", 0, 9, 378, 62, 21, Ink, TextAnchor.MiddleCenter);
            deskPaging = At(rail, "Desk pages", Mid, 0, -169, 390, 54);
            previousDesks = ButtonAt(deskPaging, "Previous desks", "", ZooIcon.Arrow, -129, 0, 128, 51,
                Pale, Forest, () => TurnDesks(-1), 19);
            nextDesks = ButtonAt(deskPaging, "Next desks", "", ZooIcon.Arrow, 129, 0, 128, 51,
                Pale, Forest, () => TurnDesks(1), 19);
            previousDesks.transform.parent.GetComponentInChildren<ZooGlyph>(true).rectTransform.localEulerAngles = new Vector3(0, 0, 180);
            deskPageCount = Copy(deskPaging, "", 0, 0, 116, 47, 20, Forest, TextAnchor.MiddleCenter);
            officeFurnitureShop = ButtonAt(officeEmptyItems, "Shop furniture", "", ZooIcon.Shop,
                0, -96, 292, 63, Honey, Ink, () =>
                {
                    if (DraggingOffice) return;
                    EndOfficeEdit(!officeDraft.SequenceEqual(editingBase));
                    if (!ArrangingOffice) OpenOfficeShop();
                });

            for (int i = 0; i < officePieces.Length; ++i)
            {
                int item = i;
                var kind = ZooState.FurnitureAt(item);
                string key = item > ZooState.FurnitureCount ? "Workstation" + (item - ZooState.FurnitureCount + 1) : kind.ToString();
                var row = Panel(rail, "Item " + key, Mid, 0, 0, 390, 86, Pale, 22);
                var art = Panel(row, "Tile", Mid, -145, 0, 76, 76, Cream, 18, true);
                var icon = At(art, "Icon", Mid, 0, 0, 70, 70).gameObject.AddComponent<RawImage>();
                SetFurnitureArt(icon, kind, 70, 70);
                icon.raycastTarget = false;
                var name = Copy(row, FurnitureTitle(kind), -7, 15, 173, 35, 22, Ink);
                var bonus = Copy(row, FurnitureBonus(kind), 39, -17, 265, 29, 17, Forest, TextAnchor.MiddleLeft, false);
                var tag = Panel(row, "Location", Mid, 133, 16, 88, 32, Mist, 16, true);
                officePieces[i] = new OfficePiece
                {
                    Row = row, Title = name, Bonus = bonus, Tag = tag.GetComponent<ZooPlate>(), Icon = icon,
                    Status = Copy(tag, "", 0, 0, 81, 30, 16, Forest, TextAnchor.MiddleCenter)
                };
                Action(row, () => SelectOfficePiece(officePieces[item].Index));
                BindOfficeGestures(row, item);
            }

            placeEssential = ButtonAt(rail, "Place essential", "", ZooIcon.Home, 0, -178, 390, 62,
                Honey, Ink, PlaceEssential, 22);
            officeRotate = ButtonAt(rail, "Rotate item", "", ZooIcon.Turn, 0, -253, 390, 56,
                Mist, Forest, RotateOfficePiece, 20);
            officeEditActions = OfficeBar("Edit actions");
            ButtonAt(officeEditActions, "Cancel layout", Word("취소", "Cancel"), ZooIcon.Cross,
                -425, 0, 406, 64, Mist, Forest, () => EndOfficeEdit(false));
            officeStore = ButtonAt(officeEditActions, "Store item", "", ZooIcon.Storage, 9, 0, 406, 64, Mist, Forest,
                () =>
                {
                    if (officeSelection < 0 || DraggingOffice) return;
                    officeDraft[officeSelection] = default;
                    RefreshTeam();
                });
            officeSave = ButtonAt(officeEditActions, "Save layout", "", ZooIcon.Check, 432, 0, 392, 64, Emerald, Color.white,
                () => EndOfficeEdit(true));
            officeDragBadge = Panel(teamPanel, "Held furniture", Mid, 0, 0, 86, 86, Honey, 43, true);
            var image = At(officeDragBadge, "Held item", Mid, 0, 0, 73, 73).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            officeDragBadge.gameObject.SetActive(false);
        }

        void BeginOfficeEdit()
        {
            if (DraggingOffice || pinchActive) return;
            CloseOfficeAssignments();
            CloseIncubator();
            officeInfo = false;
            cameraStation = -1;
            if (officeZone < 0) officeZone = 0;
            editingBase = herd.Data.RoomLayout(officeZone);
            officeDraft = (OfficePose[])editingBase.Clone();
            officePreview = new OfficePose[officeDraft.Length];
            preparingBedroom = officeZone > 0 && preparingBedroom;
            officeFocus = null;
            officeSelection = -1;
            for (int i = 0; i < officeDraft.Length; ++i)
            {
                if (!herd.Data.CanUseFurniture(i, officeZone)) continue;
                if (officeSelection == -1 || !officeDraft[i].placed) officeSelection = i;
                if (!officeDraft[i].placed) break;
            }
            if (officeZone == 0)
            {
                if (officeSelection < 0 || officeDraft[officeSelection].placed) officeSelection = (int)StaffFurniture.MeetingTable;
                furniturePage = PageFor(ZooState.FurnitureAt(officeSelection));
            }
            else if (preparingBedroom) officeSelection = MissingEssential(officeDraft);
            officeMessage.transform.parent.gameObject.SetActive(false);
            RefreshTeam();
            CenterOfficeZone();
        }

        void EndOfficeEdit(bool save)
        {
            if (!ArrangingOffice || save && DraggingOffice) return;
            StopOfficeDrag();
            bool firstSetup = !herd.Data.bedroomSetupDone && officeZone == 1;
            if (!save && firstSetup) { LeaveOffice(); return; }
            if (save && preparingBedroom && !ZooState.ReadyForKeeper(officeDraft))
            {
                OfficeNote(Word("침대와 책상, 의자를 모두 놓아 주세요.", "Place the bed, desk and chair."));
                return;
            }
            if (save && !herd.Store.SaveRoomLayout(officeZone, officeDraft))
            {
                OfficeNote(SaveError);
                return;
            }
            savedOffice = herd.Data.OfficeLayout();
            bool prepared = preparingBedroom && save;
            preparingBedroom = false;
            officeDraft = officePreview = editingBase = null;
            officeRoom.FocusOn(Vector3.zero, 1);
            officeZone = 0;
            RefreshTeam();
            if (prepared)
            {
                if (firstSetup) ShowStaffInfo();
                OfficeNote(Word("개인실 준비 완료! 이제 직원을 채용할 수 있어요.", "Room ready. You can now hire an employee."));
            }
            else if (save) OfficeNote(Word("사무실 배치를 저장했어요", "Office layout saved"));
        }

        void RefreshOfficeEditor()
        {
            officeHint.gameObject.SetActive(officeZone > 0);
            furniturePages.gameObject.SetActive(officeZone == 0);
            if (officeZone == 0)
            {
                if (officeSelection >= 0) furniturePage = PageFor(ZooState.FurnitureAt(officeSelection));
                for (int i = 0; i < furnitureTabs.Length; ++i)
                {
                    bool active = i == (int)furniturePage;
                    var tab = furnitureTabs[i];
                    tab.transform.parent.GetComponent<ZooPlate>().color = active ? Forest : Pale;
                    tab.color = active ? Cream : Forest;
                }
            }
            bool work = officeZone == 0 && furniturePage == FurniturePage.Work;
            int desks = herd.Data.keepers.Count;
            deskPage = work && officeSelection >= ZooState.FurnitureCount ? (officeSelection - ZooState.FurnitureCount) / DeskRows : 0;
            deskPaging.gameObject.SetActive(work && desks > DeskRows);
            if (work && desks > DeskRows)
            {
                int pages = (desks + DeskRows - 1) / DeskRows;
                deskPageCount.text = $"{deskPage + 1} / {pages}";
                Change(previousDesks, Word("이전", "Prev"), ZooIcon.Arrow, Mist, Forest, deskPage > 0);
                Change(nextDesks, Word("다음", "Next"), ZooIcon.Arrow, Mist, Forest, deskPage + 1 < pages);
            }
            int owned = 0, placed = 0;
            bool compact = officeZone > 0 && !preparingBedroom && herd.Data.OwnsFurniture(StaffFurniture.Sofa) &&
                herd.Data.OwnsFurniture(StaffFurniture.Plants);
            for (int row = 0; row < officePieces.Length; ++row)
            {
                var piece = officePieces[row];
                int i = piece.Index = row < ZooState.FurnitureCount ? row : row + deskPage * DeskRows;
                bool available = herd.Data.CanUseFurniture(i, officeZone) &&
                    (!preparingBedroom || i < 2 || i == (int)StaffFurniture.LoungeChair) &&
                    (officeZone > 0 || PageFor(ZooState.FurnitureAt(i)) == furniturePage);
                piece.Row.gameObject.SetActive(available);
                if (!available) continue;
                piece.Row.localScale = new Vector3(1, compact ? .82f : 1, 1);
                piece.Row.anchoredPosition = new Vector2(0, (compact ? 118 : 111) - (compact ? 75 : 95) * owned++);
                if (i == (int)StaffFurniture.LoungeChair)
                    piece.Title.text = officeZone > 0 ? Word("의자", "Chair") : FurnitureTitle(StaffFurniture.LoungeChair);
                piece.Row.GetComponent<ZooPlate>().color = officeSelection == i ? new Color32(255, 226, 153, 255) : Pale;
                if (i == (int)StaffFurniture.Desk)
                {
                    piece.Title.text = officeZone > 0 ? Word("책상", "Desk") : FurnitureTitle(StaffFurniture.Desk);
                    if (personalDeskArt != (officeZone > 0))
                    {
                        personalDeskArt = officeZone > 0;
                        SetFurnitureArt(piece.Icon, StaffFurniture.Desk, 70, 70, personalDeskArt);
                    }
                }
                if (work)
                {
                    int keeperIndex = i - ZooState.FurnitureCount;
                    var owner = herd.Data.keepers[keeperIndex];
                    piece.Title.text = Word($"업무석 {keeperIndex + 1}", $"Desk {keeperIndex + 1}");
                    piece.Bonus.text = $"{owner.name}   ·   {KeeperGrade(owner.grade)}";
                }
                else piece.Bonus.text = officeZone == 0 ? FurnitureBonus(ZooState.FurnitureAt(i)) :
                    i < 2 || i == (int)StaffFurniture.LoungeChair ? Word("채용 필수  ·  기본 제공", "Required  ·  Included") : Word("개인실 꾸미기", "Personal decoration");
                bool inRoom = officeDraft[i].placed;
                if (inRoom) ++placed;
                piece.Tag.color = inRoom ? Forest : Mist;
                piece.Status.text = inRoom ? Word("배치 중", "Placed") : Word("보관 중", "Stored");
                piece.Status.color = inRoom ? Cream : Forest;
            }
            if (work)
            {
                owned = desks;
                placed = 0;
                for (int i = ZooState.FurnitureCount; i < officeDraft.Length; i++)
                    if (officeDraft[i].placed) placed++;
            }
            officeEmptyItems.gameObject.SetActive(owned == 0);
            if (owned == 0)
            {
                officeEmptyText.text = work ? Word("직원을 고용하면 업무석이 생겨요", "Hire staff to add workstations") :
                    Word("구매한 가구가 없어요", "No purchased furniture yet");
                officeFurnitureShop.transform.parent.gameObject.SetActive(!work);
            }
            officeLoad.text = Word($"배치 {placed}/{owned}", $"{placed}/{owned} placed");
            if (officeZone > 0)
                officeHint.text = Word($"{BedroomTitle(officeZone)}   ·   개인실 {officeZone}\n이 방의 배치만 저장됩니다.",
                    $"Room {officeZone}   ·   {BedroomTitle(officeZone)}\nThis layout is for this room only.");
            bool removable = officeSelection >= 0 && officeDraft[officeSelection].placed && !DraggingOffice;
            int missing = preparingBedroom ? MissingEssential(officeDraft) : -1;
            placeEssential.transform.parent.gameObject.SetActive(missing >= 0);
            if (preparingBedroom)
            {
                officeHint.text = missing < 0 ? Word($"개인실 {officeZone} 준비 완료!\n배치 저장을 눌러 주세요.", $"Room {officeZone} ready!\nSave this layout to finish.") :
                    Word($"개인실 {officeZone}  ·  가구를 끌어 놓거나\n아래 버튼으로 추천 위치에 놓으세요.", $"Room {officeZone}  ·  Drag a piece or use\nthe button for a suggested spot.");
                if (missing >= 0)
                {
                    var title = officePieces[missing].Title.text;
                    Change(placeEssential, Word($"{title} 놓기", $"Place {title}"), ZooIcon.Home, Honey, Ink, !DraggingOffice);
                }
            }
            officeRotate.transform.parent.gameObject.SetActive(owned > 0);
            Change(officeRotate, Word("90도 회전", "Rotate 90°"), ZooIcon.Turn, removable ? Mist : Pale,
                removable ? Forest : Faded, removable);
            Change(officeStore, Word("선택 가구 회수", "Put away"), ZooIcon.Storage, removable ? Honey : Mist,
                removable ? Ink : Faded, removable);
            bool changed = !DraggingOffice && missing < 0 && (!officeDraft.SequenceEqual(editingBase) ||
                preparingBedroom && !herd.Data.bedroomSetupDone);
            if (owned == 0)
                Change(officeFurnitureShop, changed ? Word("저장 후 상점으로", "Save and shop") : Word("사무실 상점", "Office shop"),
                    ZooIcon.Shop, Honey, Ink, !DraggingOffice);
            Change(officeSave, Word("배치 저장", "Save layout"), ZooIcon.Check, changed ? Emerald : Mist,
                changed ? Color.white : Faded, changed);
            DrawOfficeMarker();
        }

        void SelectOfficePiece(int index)
        {
            if (!ArrangingOffice || DraggingOffice) return;
            officeSelection = index;
            var pose = officeDraft[index];
            if (pose.placed && officeRoom.Zoom > 1)
                officeRoom.FocusOn(pose.Center, officeRoom.Zoom);
            RefreshOfficeEditor();
            UpdateOfficeOverlays();
        }

        void RotateOfficePiece()
        {
            if (officeSelection < 0 || DraggingOffice) return;
            var pose = officeDraft[officeSelection];
            if (!pose.placed) return;
            TryOfficePose(OfficeFloor.At(ZooState.FurnitureAt(officeSelection), pose.Center, pose.turns + 1));
        }

        void TryOfficePose(OfficePose pose)
        {
            if (OfficeFloor.CanPlace(officeSelection, pose, officeDraft, officeZone, herd.Data.officeExpansion))
            {
                officeDraft[officeSelection] = pose;
                if (preparingBedroom && MissingEssential(officeDraft) >= 0) officeSelection = MissingEssential(officeDraft);
            }
            else if (officeZone > 0)
                OfficeNote(Word("선택한 개인실 안에 문과 가구를 피해 놓아 주세요.", "Keep the entrance and furniture clear in this room."));
            else if (OfficeFloor.Bounds(ZooState.FurnitureAt(officeSelection), pose).xMin < OfficeFloor.LoungeMinX)
                OfficeNote(Word("공용 휴게실 안에 놓아 주세요.", "Keep furniture on the lounge side of the divider."));
            else if (OfficeFloor.Bounds(ZooState.FurnitureAt(officeSelection), pose).Overlaps(OfficeFloor.Entrance))
                OfficeNote(Word("칸막이 사이의 통로를 비워 주세요.", "Keep the passage between the rooms clear."));
            else OfficeNote(Word("다른 가구나 벽과 겹치지 않는 곳에 놓아 주세요.", "Choose a clear space inside the lounge."));
            RefreshTeam();
        }

        void DrawOfficeMarker()
        {
            bool shown = ArrangingOffice && officeSelection >= 0;
            var pose = shown ? officeCandidate ?? officeDraft[officeSelection] : default;
            officeMarker.gameObject.SetActive(pose.placed);
            if (!pose.placed) return;
            var kind = ZooState.FurnitureAt(officeSelection);
            officeMarker.Show(officeRoom, OfficeFloor.Bounds(kind, pose, officeZone > 0), OfficeFloor.CanPlace(officeSelection, pose, officeDraft, officeZone, herd.Data.officeExpansion));
        }
    }
}
