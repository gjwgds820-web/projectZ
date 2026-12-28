using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // -1 is the nursery, 0 the common room, then one index per private room.
        int officeZone, cameraStation = -1;
        bool officeInfo;
        OfficePose[] editingBase;
        RectTransform bedroomNav;
        Text bedroomCaption;
        ZooAnimal newHatchling;

        void ShowStaffInfo()
        {
            if (!OfficeInputReady || ArrangingOffice || DraggingOffice) return;
            bool open = !officeInfo || ManagingOffice || officeFocus != null;
            CloseOfficeAssignments();
            CloseIncubator();
            officeFocus = null;
            officeInfo = open;
            RefreshTeam();
        }

        void ReturnWithHatchling(ZooAnimal animal)
        {
            newHatchling = animal;
            LeaveOffice();
        }

        void SyncOfficePanels()
        {
            bool side = officeInfo || ManagingOffice || ArrangingOffice || InspectingIncubator;
            officeRail.parent.gameObject.SetActive(side);
            float x = side ? -467 : -14;
            if (officeStage.offsetMax.x != x)
            {
                officeStage.offsetMax = new Vector2(x,-91);
                officeRoom.Fit();
            }
            if (cameraStation == selectedIncubator) return;
            cameraStation = selectedIncubator;
            if (cameraStation >= 0)
            {
                officeZone = -1;
                officeRoom.LookAtArea(ZooOfficeRoom.IncubatorPosition(cameraStation) + Vector3.up * .95f, 9f, 6.3f);
            }
            else
            {
                officeZone = 0;
                officeRoom.FocusOn(Vector3.zero, 1);
            }
        }

        void RenderFurnishings(long now)
        {
            bool personal = ArrangingOffice && officeZone > 0;
            officeRoom.Refresh(herd.Data, now, personal ? savedOffice : ShownLayout, officeFocus,
                personal ? officeZone : 0, personal ? ShownLayout : null);
        }

        string BedroomTitle(int index)
        {
            var owner = herd.Data.RoomOwner(index);
            return owner == null ? Word("빈 방", "Vacant") : Word(owner.name + "의 방", owner.name);
        }

        void CreateBedroomLabel()
        {
            bedroomNav = Panel(officeStage, "Personal rooms", TR, -158, -32, 287, 50, Forest, 25);
            var select = Panel(bedroomNav, "View bedroom", Mid, 0, 0, 181, 49, Forest, 16, true);
            select.GetComponent<Image>().raycastTarget = true;
            bedroomCaption = Copy(select, "", 0, 0, 177, 44, 20, Cream, TextAnchor.MiddleCenter);
            Action(select, () => ViewOfficeZone(officeZone > 0 ? officeZone : 1));
            for (int n = -1; n <= 1; n += 2)
            {
                int step = n;
                var arrow = Panel(bedroomNav, n < 0 ? "Previous room" : "Next room", Mid, n * 117, 0, 49, 49, Forest, 24, true);
                arrow.GetComponent<Image>().raycastTarget = true;
                Glyph(arrow, ZooIcon.Arrow, 0, 0, 21, Honey).rectTransform.localEulerAngles =
                    new Vector3(0, 0, n < 0 ? 180 : 0);
                Action(arrow, () =>
                {
                    int count = herd.Data.Bedrooms;
                    int current = officeZone > 0 ? officeZone : step > 0 ? 0 : 1;
                    ViewOfficeZone(1 + (current-1+step+count)%count);
                });
            }
        }

        void UpdateBedroomLabel(bool visible)
        {
            bedroomNav.gameObject.SetActive(visible);
            if (!visible) return;
            int count = herd.Data.Bedrooms;
            bedroomCaption.text = officeZone > 0 ? $"{officeZone} / {count}   {BedroomTitle(officeZone)}" :
                Word($"개인실   {count}개", $"Private rooms   {count}");
            bedroomNav.GetChild(1).gameObject.SetActive(count > 1);
            bedroomNav.GetChild(2).gameObject.SetActive(count > 1);
        }

        void ViewOfficeZone(int zone)
        {
            if (!OfficeInputReady || ArrangingOffice || DraggingOffice) return;
            CloseIncubator();
            CloseOfficeAssignments();
            officeInfo = false;
            officeFocus = null;
            RefreshTeam();
            officeZone = zone;
            CenterOfficeZone();
        }

        void CenterOfficeZone()
        {
            if (officeZone > 0)
            {
                var center = OfficeFloor.Bedroom(officeZone).center;
                officeRoom.LookAtArea(new Vector3(center.x,.64f,center.y), 8.9f, 6.8f);
            }
            else if (officeZone < 0) officeRoom.LookAtArea(new Vector3(-5.25f,.87f,0), 9, 13.6f);
            else officeRoom.LookAtArea(new Vector3(3.05f,.7f,0), 15.6f, 13.6f);
            UpdateOfficeOverlays();
        }

        void TapOfficeZone(Vector3 point)
        {
            // At this camera angle a touch on the top of an object hits the floor
            // behind it. Include that offset in the picking area.
            if (point.x < OfficeFloor.Hatchery.xMax && point.x > -9f && Mathf.Abs(point.z) < 8.4f)
            {
                int slot = Mathf.Clamp(Mathf.RoundToInt(1 - (point.z - .64f) / 4.45f), 0, 2);
                if (InspectingIncubator && slot == selectedIncubator)
                {
                    TapOfficeEgg();
                    return;
                }
                CloseOfficeAssignments();
                officeInfo = false;
                officeFocus = null;
                OpenIncubator(slot);
                return;
            }
            for (int number = 1; number <= herd.Data.Bedrooms; number++)
            {
                var room = OfficeFloor.Bedroom(number);
                if (room.Contains(new Vector2(point.x, point.z)) || room.Contains(new Vector2(point.x, point.z-.85f)))
                {
                    ViewOfficeZone(number);
                    return;
                }
            }
            if (officeZone != 0 || InspectingIncubator) ViewOfficeZone(0);
        }
    }
}
