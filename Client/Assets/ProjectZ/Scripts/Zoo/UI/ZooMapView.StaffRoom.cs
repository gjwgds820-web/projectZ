using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform teamPanel, officeStage, officeRail, officeActions;
        Vector2 officeArea;
        ZooOfficeRoom officeRoom;
        Text officeTitle, teamOnDuty, teamGold, teamManage, officeMessage;
        ZooKeeper officeFocus;
        float officeMessageUntil;
        OfficePose[] savedOffice, officeDraft;
        bool ArrangingOffice => officeDraft != null;

        string FurnitureTitle(StaffFurniture item) => item switch
        {
            StaffFurniture.Bed => Word("휴식 침대", "Rest bed"),
            StaffFurniture.Desk => Word("업무용 책상", "Workstation"),
            StaffFurniture.Sofa => Word("휴식 소파", "Sofa"),
            StaffFurniture.Workstation => Word("업무석", "PC desk"),
            StaffFurniture.MeetingTable => Word("공용 테이블", "Lounge table"),
            StaffFurniture.LoungeChair => Word("휴게 의자 1", "Chair 1"),
            StaffFurniture.LoungeChair2 => Word("휴게 의자 2", "Chair 2"),
            _ => Word("실내 화분", "Potted plant")
        };

        string FurnitureBonus(StaffFurniture item)
        {
            if (item == StaffFurniture.Workstation)
                return Word("컴퓨터 · 책상 · 사무용 의자", "Computer, desk and chair");
            if (item is StaffFurniture.MeetingTable or StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2)
                return Word("공용 휴게실 기본 가구", "Included with the lounge");
            int rest = ZooState.RestBonus(item), care = ZooState.CareBonus(item);
            return rest > 0 ? Word($"휴식 시간 {rest}분 단축", $"Rest time −{rest} min") :
                Word($"돌봄 간격 {care}분 단축", $"Care interval −{care} min");
        }

        // The staff rail stays within the device safe area. The entire
        // remaining width belongs to the scene camera, including wide phones.
        void LayoutTeam()
        {
            bool insetChanged = officeSafe.anchorMin != safe.anchorMin || officeSafe.anchorMax != safe.anchorMax;
            if (insetChanged)
            {
                officeSafe.anchorMin = safe.anchorMin;
                officeSafe.anchorMax = safe.anchorMax;
            }
            var size = officeSafe.rect.size;
            if (size.x <= 0 || size.y <= 0 || (!insetChanged && size == officeArea)) return;
            officeArea = size;
            float scale = Mathf.Min(size.y / 810f, size.x / 1248f);
            teamPanel.sizeDelta = size / scale;
            teamPanel.localScale = Vector3.one * scale;
            FitOfficeBar(officeActions);
            FitOfficeBar(officeEditActions);
            officeRoom.Fit();
            UpdateOfficeOverlays();
        }

        void CreateTeam()
        {
            officeArea = Vector2.zero;
            teamPanel = At(officeSafe, "Staff", Mid, 0, 0, 1440, 810);
            officeHeading = Panel(teamPanel, "Title background", TL, 264, -53, 315, 60, Cream, 30, true);
            var back = Panel(teamPanel, "Close staff", TL, 58, -53, 63, 63, Cream, 32);
            Glyph(back, ZooIcon.Arrow, 0, 0, 30, Forest).rectTransform.localEulerAngles = new Vector3(0, 0, 180);
            Action(back, CloseOffice);
            var header = At(teamPanel, "Office heading", TL, 265, -53, 308, 60);
            Glyph(header, ZooIcon.Keeper, -127, 1, 51, Forest);
            officeTitle = Copy(header, "", 32, 0, 242, 54, 30, Ink);
            var status = Panel(teamPanel, "Duty totals", new Vector2(.5f, 1), 38, -53, 467, 54, Cream, 27);
            Glyph(status, ZooIcon.Info, 200, 0, 28, Forest);
            Action(status, ShowStaffInfo);
            teamOnDuty = Copy(status, "", -20, 0, 395, 45, 22, Forest, TextAnchor.MiddleCenter);
            var balance = Panel(teamPanel, "Balance", TR, -152, -53, 248, 55, Forest, 28, true);
            Glyph(balance, ZooIcon.Coin, -94, 1, 36, Color.white);
            officeWork = ButtonAt(teamPanel,"Office construction","",ZooIcon.Clock,0,0,277,50,Honey,Ink,ShowConstruction,18);
            Anchor(officeWork,new Vector2(.5f,1),new Vector2(38,-118));
            Show(officeWork,false);
            teamGold = Copy(balance, "", 19, 1, 186, 46, 24, Cream, TextAnchor.MiddleCenter);

            officeStage = At(teamPanel, "Staff room", Mid, 0, 0, 0, 0);
            officeStage.anchorMin = BL;
            officeStage.anchorMax = TR;
            officeStage.offsetMin = new Vector2(14, 94);
            officeStage.offsetMax = new Vector2(-14, -91);
            var sheet = Panel(teamPanel, "Office sidebar", Right, -239, 0, 430, 611, Cream, 32);
            officeRail = At(sheet, "Office tools", Mid, 0, 0, 392, 575);
            officeActions = OfficeBar("Office actions");
            ButtonAt(officeActions, "Office shop", Word("상점", "Shop"), ZooIcon.Shop,
                -439, 0, 394, 66, Honey, Ink, () => { if (InspectingIncubator) { CloseIncubator(); RefreshTeam(); } OpenOfficeShop(); }, 24);
            ButtonAt(officeActions, "Decorate office", Word("꾸미기", "Decorate"), ZooIcon.Edit,
                -20, 0, 394, 66, Emerald, Color.white, BeginOfficeEdit, 24);
            teamManage = ButtonAt(officeActions, "Manage keepers", "", ZooIcon.Keeper,
                428, 0, 430, 66, Forest, Color.white, () => { if (officeInfo || ManagingOffice) ManageOfficeStaff(); else ShowStaffInfo(); }, 23);

            CreateOfficeRoster();
            CreateOfficeEditor();
            CreateOfficeViewControls();
            CreateOfficeAssignments();
            CreateIncubatorPanel();
            var notice = Panel(officeStage, "Office notice", Bottom, 0, 42, 570, 57, Pine, 27, true);
            officeMessage = Copy(notice, "", 0, 0, 539, 47, 21, Cream, TextAnchor.MiddleCenter);
            notice.gameObject.SetActive(false);
        }

        RectTransform OfficeBar(string id) => At(teamPanel, id, Bottom, 0, 56, 0, 0);

        void FitOfficeBar(RectTransform bar)
        {
            // Both the edit and the staff actions line up with the room and the rail.
            float width = teamPanel.rect.width;
            float spacing = Mathf.Min((width - 516) * .5f, 431);
            float center = -228;
            for (int i = 0; i < 3; i++)
            {
                var button = (RectTransform)bar.GetChild(i);
                button.anchoredPosition = new Vector2(i == 2 ? width * .5f - 239 : center + (i - .5f) * spacing, 0);
                float w = i == 2 ? 430 : spacing - 22;
                button.sizeDelta = new Vector2(w, 66);
                button.GetComponentInChildren<ZooGlyph>(true).rectTransform.anchoredPosition = new Vector2(-w * .5f + 29, 0);
                button.GetComponentInChildren<Text>(true).rectTransform.sizeDelta = new Vector2(w - 55, 56);
            }
        }

        void OfficeNote(string message)
        {
            officeMessage.text = message;
            officeMessage.transform.parent.gameObject.SetActive(true);
            officeMessageUntil = Time.unscaledTime + 2.4f;
        }

        void CloseOffice()
        {
            if (InspectingIncubator) { CloseIncubator(); RefreshTeam(); }
            else if (ManagingOffice) { CloseOfficeAssignments(); RefreshTeam(); }
            else if (ArrangingOffice) EndOfficeEdit(false);
            else if (officeFocus != null) InspectKeeper(null);
            else if (officeInfo) { officeInfo = false; RefreshTeam(); }
            else LeaveOffice();
        }

        void TickOffice()
        {
            if (officeRoom == null) return;
            LayoutTeam();
            TickOfficePinch();
            if (officeMessage.transform.parent.gameObject.activeSelf && Time.unscaledTime >= officeMessageUntil)
                officeMessage.transform.parent.gameObject.SetActive(false);
            officeRoom.Tick(Time.unscaledDeltaTime);
        }

        void RefreshTeam()
        {
            if (!InOffice || Shopping || officeTransition || !officeCanvas) return;
            var data = herd.Data;
            long now = herd.Store.Now;
            if (officeFocus != null && !data.keepers.Contains(officeFocus)) officeFocus = null;
            SyncOfficePanels();
            RenderFurnishings(now);
            int tending = 0, paperwork = 0, resting = 0, idle = 0, unpaid = 0;
            foreach (var keeper in data.keepers)
                if (keeper.Unpaid) unpaid++;
                else if (keeper.OnLeave(now)) resting++;
                else if (!keeper.Assigned) idle++;
                else if (!keeper.OnDuty(now, data.RestSeconds)) resting++;
                else if (keeper.IsJanitor || keeper.IsIncubating && data.visits.OpenNow ||
                    data.FieldPhase(keeper, now) >= 0) tending++;
                else paperwork++;
            officeTitle.text = ArrangingOffice ? Word("사무실 꾸미기", "Decorate office") : Word($"직원 사무실  Lv.{data.OfficeLevel}", $"Staff office  Lv.{data.OfficeLevel}");
            teamOnDuty.color = unpaid > 0 ? Danger : Forest;
            teamOnDuty.text = unpaid > 0
                ? Word($"근무 {tending + paperwork}   휴식 {resting}   대기 {idle}   일당 미납 {unpaid}",
                    $"Working {tending + paperwork}   Rest {resting}   Idle {idle}   Unpaid {unpaid}")
                : Word($"현장 {tending}    사무 {paperwork}    휴식 {resting}    대기 {idle}",
                $"Field {tending}    Desk {paperwork}    Rest {resting}    Idle {idle}");
            teamGold.text = $"{data.Gold:N0} G";
            Show(officeWork,data.HasWork && !ArrangingOffice && !ManagingOffice && !InspectingIncubator && !officeInfo && officeFocus == null);
            if (data.HasWork) officeWork.text = CrewStatus(now);
            officeActions.gameObject.SetActive(!ArrangingOffice);
            officeRoster.gameObject.SetActive(officeInfo && !ManagingOffice && !ArrangingOffice && officeFocus == null);
            incubatorPanel.gameObject.SetActive(InspectingIncubator);
            officeProfile.gameObject.SetActive(!ManagingOffice && !ArrangingOffice && officeFocus != null);
            officeEditor.gameObject.SetActive(ArrangingOffice);
            officeEditActions.gameObject.SetActive(ArrangingOffice);
            UpdateOfficeOverlays();
            RefreshOfficeAssignments();
            if (ManagingOffice)
                Change(teamManage, Word("목록으로", "Back to staff"), ZooIcon.Arrow, Forest, Color.white, true);
            else if (ArrangingOffice) RefreshOfficeEditor();
            else
            {
                if (InspectingIncubator) RefreshIncubatorPanel();
                if (officeInfo) RefreshOfficeRoster(now);
                else Change(teamManage, Word("직원 관리", "Manage staff"), ZooIcon.Keeper, Forest, Color.white, true);
            }
        }
    }
}
