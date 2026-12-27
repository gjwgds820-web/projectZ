using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        const int NoPointer = int.MinValue;
        int officePointer = NoPointer;
        bool panningOffice, pinchActive;
        float pinchSpan;
        Vector2 officeLastUV;
        Vector3 officeGrab;
        OfficePose? officeCandidate;
        RectTransform officeHeading, hatcheryLabel, loungeLabel, zoomControls;
        Button zoomInButton, zoomOutButton;
        bool DraggingOffice => officePointer != NoPointer;
        bool OfficeInputReady => InOffice && !Shopping && !officeTransition && !hiringShade && !pinchActive;
        OfficePose[] ShownLayout => officeCandidate.HasValue ? officePreview : officeDraft ?? savedOffice;

        void CreateOfficeViewControls()
        {
            officeStage.gameObject.AddComponent<Image>().color = Color.clear;
            officeStage.gameObject.AddComponent<RectMask2D>();
            BindOfficeGestures(officeStage, -1);

            hatcheryLabel = Panel(officeStage, "Hatchery", TL, 99, -32, 163, 50, Forest, 25);
            Glyph(hatcheryLabel, ZooIcon.Egg, -56, 0, 36, Honey);
            Copy(hatcheryLabel, Word("알 부화소", "Hatchery"), 17, 1, 113, 39, 20, Cream, TextAnchor.MiddleCenter);
            Action(hatcheryLabel, FocusHatchery);
            loungeLabel = Panel(officeStage, "Lounge", new Vector2(.5f,1), 0, -32, 188, 50, Forest, 25);
            Glyph(loungeLabel, ZooIcon.Keeper, -68, 0, 34, Honey);
            Copy(loungeLabel, Word("공용 휴게실", "Lounge"), 18, 1, 139, 39, 20, Cream, TextAnchor.MiddleCenter);
            Action(loungeLabel, () =>
            {
                if (!OfficeInputReady || DraggingOffice || ArrangingOffice) return;
                FocusOfficeLounge();
            });

            CreateBedroomLabel();
            zoomControls = At(officeStage, "Room camera", BL, 37, 104, 0, 0);
            Button ZoomButton(string key, int y, string symbol, UnityEngine.Events.UnityAction action)
            {
                var box = Panel(zoomControls, key, Mid, 0, y, 55, 55, Cream, 28);
                if (symbol != null) Copy(box, symbol, 0, 3, 48, 49, 32, Forest, TextAnchor.MiddleCenter);
                else Glyph(box, ZooIcon.Focus, 0, 0, 28, Forest);
                Action(box, action);
                return box.GetComponent<Button>();
            }
            zoomInButton = ZoomButton("Zoom in", 67, "+", () => ZoomOffice(Mid, 1.35f));
            zoomOutButton = ZoomButton("Zoom out", 0, "−", () => ZoomOffice(Mid, 1 / 1.35f));
            ZoomButton("Fit room", -67, null, () =>
            {
                if (DraggingOffice) return;
                if (!ArrangingOffice)
                {
                    CloseIncubator();
                    officeZone = 0;
                    RefreshTeam();
                }
                officeRoom.FocusOn(Vector3.zero, 1);
                UpdateOfficeOverlays();
            });
        }

        void FocusOfficeLounge() => ViewOfficeZone(0);
        void FocusHatchery() => ViewOfficeZone(-1);

        void ZoomOffice(Vector2 uv, float factor)
        {
            if (DraggingOffice) return;
            officeRoom.ZoomAt(uv, factor);
            UpdateOfficeOverlays();
        }

        void UpdateOfficeOverlays()
        {
            float zoom = officeRoom.Zoom;
            zoomInButton.interactable = zoom < ZooOfficeRoom.MaxZoom;
            zoomOutButton.interactable = zoom > 1;
            officeHeading.gameObject.SetActive(zoom > 1);
            bool mark = !ArrangingOffice && !InspectingIncubator && !officeInfo && !ManagingOffice;
            hatcheryLabel.gameObject.SetActive(mark);
            loungeLabel.gameObject.SetActive(mark);
            UpdateBedroomLabel(mark);
            DrawOfficeMarker();
        }

        Vector2 OfficeUV(Vector2 point)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(officeStage, point, null, out var local);
            return (local - officeStage.rect.min) / officeStage.rect.size;
        }

        static bool OverRoom(Vector2 uv) => uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;

        void TapFloor(Vector2 uv)
        {
            if (!OfficeInputReady || DraggingOffice || !OverRoom(uv)) return;
            var floor = officeRoom.FloorPoint(uv);
            if (!ArrangingOffice)
            {
                TapOfficeZone(floor);
                return;
            }
            int picked = officeRoom.PickFurniture(uv, officeDraft, officeZone > 0);
            if (picked >= 0) { SelectOfficePiece(picked); return; }
            if (officeSelection < 0) return;
            TryOfficePose(OfficeFloor.At(ZooState.FurnitureAt(officeSelection), floor, officeDraft[officeSelection].turns));
        }

        void BindOfficeGestures(RectTransform handle, int item)
        {
            var trigger = handle.gameObject.AddComponent<EventTrigger>();
            void Hook(EventTriggerType type, System.Action<PointerEventData> act)
            {
                var slot = new EventTrigger.Entry { eventID = type };
                slot.callback.AddListener(e => act((PointerEventData)e));
                trigger.triggers.Add(slot);
            }
            if (item < 0)
            {
                Hook(EventTriggerType.PointerClick, e => TapFloor(OfficeUV(e.position)));
                Hook(EventTriggerType.Scroll, e =>
                {
                    if (!OfficeInputReady || e.scrollDelta.y == 0) return;
                    ZoomOffice(OfficeUV(e.position), e.scrollDelta.y > 0 ? 1.22f : 1 / 1.22f);
                });
            }
            Hook(EventTriggerType.BeginDrag, e =>
            {
                e.eligibleForClick = false;
                if (!OfficeInputReady || DraggingOffice) return;
                officeLastUV = OfficeUV(e.pressPosition);
                int piece = item < 0 ? -1 : officePieces[item].Index;
                if (item < 0 && ArrangingOffice) piece = officeRoom.PickFurniture(officeLastUV, officeDraft, officeZone > 0);
                officePointer = e.pointerId;
                panningOffice = piece < 0;
                if (panningOffice) return;
                officeSelection = piece;
                officeGrab = item >= 0 ? Vector3.zero : officeDraft[piece].Center - officeRoom.FloorPoint(officeLastUV);
                var hand = officeDragBadge.GetComponentInChildren<RawImage>(true);
                var icon = officePieces[PieceRow(piece)].Icon;
                hand.texture = icon.texture;
                hand.rectTransform.sizeDelta = icon.rectTransform.sizeDelta;
                RefreshOfficeEditor();
            });
            Hook(EventTriggerType.Drag, e =>
            {
                if (!OfficeInputReady || officePointer != e.pointerId) return;
                var uv = OfficeUV(e.position);
                if (panningOffice)
                {
                    officeRoom.Pan(officeLastUV, uv);
                    officeLastUV = uv;
                    UpdateOfficeOverlays();
                    return;
                }
                PreviewFurniture(uv, e.position);
            });
            Hook(EventTriggerType.EndDrag, e =>
            {
                if (officePointer != e.pointerId) return;
                bool drop = !panningOffice && ArrangingOffice && OfficeInputReady;
                if (drop) PreviewFurniture(OfficeUV(e.position), e.position);
                var pose = officeCandidate;
                StopOfficeDrag();
                if (drop && pose.HasValue) TryOfficePose(pose.Value);
                else if (ArrangingOffice) RefreshTeam();
            });
        }

        void PreviewFurniture(Vector2 uv, Vector2 screenPoint)
        {
            bool inside = OverRoom(uv);
            officeDragBadge.gameObject.SetActive(!inside);
            if (!inside)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(teamPanel, screenPoint, null, out var point);
                officeDragBadge.anchoredPosition = point + Vector2.up * 35;
                if (!officeCandidate.HasValue) return;
                officeCandidate = null;
            }
            else
            {
                var kind = ZooState.FurnitureAt(officeSelection);
                var pose = OfficeFloor.At(kind, officeRoom.FloorPoint(uv) + officeGrab, officeDraft[officeSelection].turns);
                if (officeCandidate.HasValue && pose.Equals(officeCandidate.Value)) return;
                officeCandidate = pose;
                officeDraft.CopyTo(officePreview, 0);
                if (OfficeFloor.CanPlace(officeSelection, pose, officeDraft, officeZone, herd.Data.officeExpansion)) officePreview[officeSelection] = pose;
            }
            RenderFurnishings(herd.Store.Now);
            DrawOfficeMarker();
        }

        void SuspendOfficeGestures()
        {
            pinchActive = false;
            pinchSpan = 0;
            if (!DraggingOffice) return;
            StopOfficeDrag();
            RefreshTeam();
        }

        void StopOfficeDrag()
        {
            officePointer = NoPointer;
            officeCandidate = null;
            panningOffice = false;
            if (officeDragBadge) officeDragBadge.gameObject.SetActive(false);
        }

        // A second touch cancels a pending furniture move. Do not convert the
        // remaining finger into a new placement at the end of a pinch.
        void TickOfficePinch()
        {
            var screen = Touchscreen.current;
            if (screen == null || hiringShade) return;
            int touches = 0;
            Vector2 a = default, b = default;
            foreach (var t in screen.touches)
            {
                if (!t.press.isPressed) continue;
                if (++touches == 1) a = t.position.ReadValue();
                else { b = t.position.ReadValue(); break; }
            }
            if (touches == 0) pinchActive = false;
            if (touches < 2) { pinchSpan = 0; return; }
            var uv = OfficeUV((a + b) / 2);
            if (!pinchActive && (!OverRoom(OfficeUV(a)) || !OverRoom(OfficeUV(b)))) return;
            if (DraggingOffice)
            {
                StopOfficeDrag();
                RefreshTeam();
            }
            pinchActive = true;
            float span = Vector2.Distance(a, b);
            if (pinchSpan > 1 && span > 1) ZoomOffice(uv, span / pinchSpan);
            pinchSpan = span;
        }
    }
}
