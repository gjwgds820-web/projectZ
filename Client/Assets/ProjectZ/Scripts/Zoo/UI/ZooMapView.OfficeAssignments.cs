using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform assignments;
        ScrollRect penScroll;
        readonly List<(ZooPen pen, ZooPlate tile, Text title, Text keeper)> assignmentRows = new();
        Text assignmentCount, assignmentName, assignmentInfo, assignmentAction, assignmentHire;
        ZooKeeperPortrait assignmentFace;
        ZooGlyph vacancyIcon;
        RectTransform nextKeeper;
        ZooPen assignmentPen;
        bool ManagingOffice => assignmentPen != null;

        void CreateOfficeAssignments()
        {
            CloseOfficeAssignments();
            assignmentRows.Clear();
            var rail = assignments = At(officeRail, "Office assignments", Mid, 0, 0, 392, 575);
            Copy(rail, Word("사육장 배정", "Assignments"), -88, 253, 204, 50, 26, Ink);
            assignmentCount = Copy(rail, "", 108, 253, 160, 44, 20, Forest, TextAnchor.MiddleRight);

            var list = At(rail, "Habitat list", Mid, 0, 101, 392, 226);
            list.gameObject.AddComponent<Image>().color = Color.clear;
            list.gameObject.AddComponent<RectMask2D>();
            penScroll = list.gameObject.AddComponent<ScrollRect>();
            penScroll.viewport = list;
            penScroll.horizontal = false;
            penScroll.movementType = ScrollRect.MovementType.Clamped;
            penScroll.scrollSensitivity = 40;
            var top = new Vector2(.5f, 1);
            penScroll.content = At(list, "Assignment pens", top, 0, 0, 392, 0);
            penScroll.content.pivot = top;

            var card = Panel(rail, "Selected keeper", Mid, 0, -78, 392, 106, Pale, 22, true);
            assignmentFace = At(card, "Portrait", Mid, -147, 0, 78, 78).gameObject.AddComponent<ZooKeeperPortrait>();
            vacancyIcon = Glyph(card, ZooIcon.Keeper, -147, 0, 48, Emerald);
            assignmentName = Copy(card, "", 9, 17, 216, 37, 21, Ink);
            assignmentInfo = Copy(card, "", 9, -18, 216, 35, 18, Forest, TextAnchor.MiddleLeft, false);
            nextKeeper = Panel(rail, "Next keeper", Mid, 154, -78, 56, 56, Mist, 28);
            Glyph(nextKeeper, ZooIcon.Arrow, 0, 0, 24, Forest);
            Action(nextKeeper, () => { ++waitingIndex; RefreshOfficeAssignments(); });
            assignmentAction = ButtonAt(rail, "Change assignment", "", ZooIcon.Check, 0, -176, 390, 59,
                Emerald, Color.white, ChangeOfficeAssignment, 22);
            assignmentHire = ButtonAt(rail, "Recruit keeper", "", ZooIcon.Keeper, 0, -248, 390, 59,
                Honey, Ink, () => { activePen = assignmentPen; BeginHire(); }, 21);
            rail.gameObject.SetActive(false);
        }

        void CloseOfficeAssignments() => assignmentPen = null;

        void ManageOfficeStaff()
        {
            if (ManagingOffice)
            {
                CloseOfficeAssignments();
                RefreshTeam();
                return;
            }

            var data = herd.Data;
            if (herd.Store.KeeperSlots == 0) return;
            if (officeFocus != null && (officeFocus.Unpaid || officeFocus.IsJanitor || officeFocus.IsIncubating)) { InspectKeeper(null); return; }
            // A saved candidate list is bound to its original pen until hired or dismissed.
            if (data.applicants.Count > 0 || data.keepers.Count == 0 && herd.Store.NextRecruitDraw < ZooStore.DailyDraws)
            {
                activePen = KeeperPen;
                BeginHire();
                return;
            }

            assignmentPen = herd.Pen(officeFocus?.habitatId)
                ?? herd.Pens.FirstOrDefault(p => herd.IsOpen(p) && data.KeeperFor(p.Region.habitatId) == null)
                ?? KeeperPen;
            waitingIndex = officeFocus == null ? 0 : Array.IndexOf(AvailableKeepers(), officeFocus);
            officeFocus = null;
            if (assignmentRows.Count == 0) CreateAssignmentRows();
            penScroll.StopMovement();
            int row = assignmentRows.FindIndex(r => r.pen == assignmentPen);
            float offset = Mathf.Clamp(row * 58, 0, Mathf.Max(0, penScroll.content.rect.height - 226));
            penScroll.content.anchoredPosition = new Vector2(0, offset);
            RefreshTeam();
        }

        void CreateAssignmentRows()
        {
            foreach (var pen in herd.Pens)
            {
                if (!herd.IsOpen(pen)) continue;
                int i = assignmentRows.Count;
                var tile = Panel(penScroll.content, "Pen " + i, new Vector2(.5f, 1), 0, -26 - 58 * i,
                    390, 52, Pale, 18, true);
                var plate = tile.GetComponent<ZooPlate>();
                plate.raycastTarget = true;
                var label = Copy(tile, RegionName(pen.Region), -82, 0, 180, 40, 20, Ink);
                var name = Copy(tile, "", 95, 0, 154, 40, 19, Faded, TextAnchor.MiddleRight);
                assignmentRows.Add((pen, plate, label, name));
                Action(tile, () => { assignmentPen = pen; RefreshOfficeAssignments(); });
            }
            penScroll.content.sizeDelta = new Vector2(392, assignmentRows.Count * 58 - 6);
        }

        void RefreshOfficeAssignments()
        {
            assignments.gameObject.SetActive(ManagingOffice);
            if (!ManagingOffice) return;
            var data = herd.Data;
            int filled = 0;
            foreach (var row in assignmentRows)
            {
                var staff = data.KeeperFor(row.pen.Region.habitatId);
                if (staff != null) ++filled;
                bool selected = row.pen == assignmentPen;
                row.tile.color = selected ? Forest : Pale;
                row.title.color = selected ? Cream : Ink;
                row.keeper.color = selected ? Honey : staff == null ? Faded : staff.Unpaid ? Danger : Emerald;
                row.keeper.text = staff == null ? Word("미배정", "Vacant")
                    : staff.name + (staff.Unpaid ? Word(" · 미납", " · Unpaid") : "");
            }
            assignmentCount.text = Word($"담당 {filled} / {assignmentRows.Count}", $"{filled} / {assignmentRows.Count} filled");
            var assigned = data.KeeperFor(assignmentPen.Region.habitatId);
            var waiting = AvailableKeepers();
            var keeper = assigned ?? (waiting.Length > 0 ? waiting[waitingIndex] : null);
            assignmentFace.gameObject.SetActive(keeper != null);
            vacancyIcon.gameObject.SetActive(keeper == null);
            nextKeeper.gameObject.SetActive(assigned == null && waiting.Length > 1);
            if (keeper != null)
            {
                assignmentFace.Set(keeper.female, keeper.style, keeper.grade);
                assignmentName.text = keeper.name + "  ·  " + KeeperGrade(keeper.grade);
                assignmentInfo.text = KeeperField(keeper.specialty) + Word(" 전문  ·  ", "  ·  ") + OfficeStatus(keeper, herd.Store.Now);
            }
            else
            {
                assignmentName.text = Word("담당자가 없어요", "No keeper assigned");
                assignmentInfo.text = Word("사육사를 채용해 주세요.", "Recruit a keeper.");
            }

            bool pending = data.applicants.Count > 0;
            bool canAssign = keeper != null && !keeper.Unpaid && !keeper.OnLeave(herd.Store.Now) && !pending;
            string label = keeper?.Unpaid == true ? Word("직원 목록에서 일당을 지급해 주세요", "Pay overdue wages in Staff")
                : assigned != null ? Word("배정 해제", "Unassign") : keeper != null
                ? Word($"{keeper.name} 배정", $"Assign {keeper.name}") : Word("대기 직원 없음", "No available keepers");
            Change(assignmentAction, label, assigned != null ? ZooIcon.Cross : ZooIcon.Check, canAssign ? Emerald : Mist,
                canAssign ? Color.white : Faded, canAssign);

            int draw = herd.Store.NextRecruitDraw;
            bool vacancy = assigned == null && data.keepers.Count < herd.Store.KeeperSlots;
            bool replace = herd.Store.CanRecruit(assigned);
            bool ready = pending || (vacancy || replace) && draw < ZooStore.DailyDraws;
            string recruit;
            if (pending) recruit = Word("후보 3명 다시 보기", "Resume selection");
            else if (!vacancy && !replace)
                recruit = assigned == null ? Word("고용 정원 도달", "Staff at capacity")
                    : Word("빈 사육장을 선택해 주세요", "Choose a vacant habitat");
            else if (!ready) recruit = Word("오늘 모집 완료", "No more openings today");
            else recruit = (replace ? Word("교체 후보 모집", "Replace keeper") : Word("사육사 채용", "Hire keeper"))
                + "  ·  " + RecruitmentPrice(draw);
            int room = data.RecruitingRoom(pending ? data.recruitmentPen : assignmentPen.Region.habitatId);
            if (ready && !data.BedroomReady(room)) recruit = RoomAction(room);
            Change(assignmentHire, recruit, ZooIcon.Keeper, ready ? Honey : Mist, ready ? Ink : Faded, ready);
        }

        void ChangeOfficeAssignment()
        {
            string id = assignmentPen.Region.habitatId;
            var assigned = herd.Data.KeeperFor(id);
            var waiting = AvailableKeepers();
            var keeper = assigned ?? (waiting.Length > 0 ? waiting[waitingIndex] : null);
            if (keeper == null || keeper.Unpaid || herd.Data.applicants.Count != 0) return;
            if (!herd.Store.AssignKeeper(keeper, assigned == null ? id : ""))
            {
                OfficeNote(SaveError);
                return;
            }
            waitingIndex = assigned != null ? Array.IndexOf(AvailableKeepers(), keeper) : 0;
            RefreshTeam();
            OfficeNote(assigned != null ? Word("배정을 해제했어요.", "Keeper unassigned.")
                : Word($"{RegionName(assignmentPen.Region)}에 배정했어요.", $"Assigned to {RegionName(assignmentPen.Region)}."));
        }
    }
}
