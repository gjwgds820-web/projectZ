using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        sealed class EmployeeRow
        {
            public RectTransform Root;
            public ZooKeeperPortrait Face;
            public Text Name, Role, State;
            public ZooKeeper Keeper;
        }

        readonly List<EmployeeRow> officeRows = new();
        RectTransform officeRoster, officeProfile, officeList, officeEmpty, officeMeter;
        ScrollRect officeScroll;
        Text officeScore, officeBenefits, officeCount, officeReason;
        Text profileName, profileRole, profileJob, profileWork, profileShift, profileStress, profileSkills, profileSpecialty;
        ZooKeeperPortrait profileFace;

        void CreateOfficeRoster()
        {
            officeRows.Clear();
            var rail = officeRoster = At(officeRail, "Office roster", Mid, 0, 0, 392, 575);
            var environment = Panel(rail, "Work environment", Mid, 0, 208, 392, 159, Forest, 26, true);
            Glyph(environment, ZooIcon.Heart, -156, 41, 32, Honey);
            Copy(environment, Word("근무 만족도", "Satisfaction"), -46, 41, 173, 38, 23, Cream);
            officeScore = Copy(environment, "", 111, 42, 116, 44, 30, Honey, TextAnchor.MiddleRight);
            var track = Panel(environment, "Meter", Mid, 0, 3, 336, 12, new Color32(72,121,100,255), 6, true);
            officeMeter = Panel(track, "Fill", new Vector2(0,.5f), 0, 0, 0, 12, Honey, 6, true);
            officeMeter.pivot = new Vector2(0, .5f);
            officeBenefits = Copy(environment, "", 0, -22, 358, 28, 18, Cream, TextAnchor.MiddleCenter);
            officeReason = Copy(environment, "", 0, -51, 360, 27, 15, new Color32(191,228,198,255), TextAnchor.MiddleCenter, false);
            Copy(rail, Word("직원 목록", "Staff"), -89, 97, 202, 42, 25, Ink);
            officeCount = Copy(rail, "", 102, 97, 170, 38, 21, Forest, TextAnchor.MiddleRight);
            officeEmpty = Panel(rail, "No staff", Mid, 0, -103, 392, 355, Pale, 24, true);
            var badge = Panel(officeEmpty, "Empty badge", Mid, 0, 55, 100, 100, Mist, 50, true);
            Glyph(badge, ZooIcon.Keeper, 0, 0, 65, Emerald);
            Copy(officeEmpty, Word("아직 직원이 없어요", "No keepers yet"), 0, -31, 342, 45, 25, Ink, TextAnchor.MiddleCenter);
            Copy(officeEmpty, Word("첫 사육사를 채용해 보세요.", "Hire a keeper for your first habitat."),
                0, -78, 355, 41, 20, Faded, TextAnchor.MiddleCenter, false);
            var list = At(rail, "Employee list", Mid, 0, -107, 392, 361);
            list.gameObject.AddComponent<Image>().color = Color.clear;
            list.gameObject.AddComponent<RectMask2D>();
            officeScroll = list.gameObject.AddComponent<ScrollRect>();
            officeScroll.viewport = list;
            officeScroll.horizontal = false;
            officeScroll.movementType = ScrollRect.MovementType.Clamped;
            officeScroll.scrollSensitivity = 40;
            officeList = officeScroll.content = At(list, "Employees", new Vector2(.5f,1), 0, 0, 392, 0);
            officeList.pivot = new Vector2(.5f, 1);

            var profile = officeProfile = Panel(officeRail, "Employee info", Mid, 0, 0, 392, 575, Pale, 26, true);
            var back = Panel(profile, "Back to staff", Mid, -154, 245, 52, 52, Mist, 26);
            Glyph(back, ZooIcon.Arrow, 0, 0, 24, Forest).rectTransform.localEulerAngles = new Vector3(0, 0, 180);
            Action(back, () => InspectKeeper(null));
            Copy(profile, Word("직원 정보", "Staff information"), 12, 245, 242, 43, 24, Ink, TextAnchor.MiddleCenter);
            var plate = Panel(profile, "Staff card", Mid, 0, 139, 354, 126, Mist, 23, true);
            profileFace = At(plate, "Portrait", Mid, -111, 0, 99, 99).gameObject.AddComponent<ZooKeeperPortrait>();
            profileName = Copy(plate, "", 50, 20, 218, 38, 24, Ink);
            profileRole = Copy(plate, "", 50, -19, 218, 34, 19, Forest);
            Text Line(string label, float y)
            {
                Copy(profile, label, -111, y, 108, 40, 19, Faded, TextAnchor.MiddleLeft, false);
                return Copy(profile, "", 54, y, 222, 42, 20, Ink, TextAnchor.MiddleRight);
            }
            profileJob = Line(Word("담당", "Habitat"), 38);
            profileSpecialty = Line(Word("전문 분야", "Specialty"), -10);
            profileWork = Line(Word("근무 상태", "Status"), -58);
            profileShift = Line(Word("남은 시간", "Time left"), -106);
            profileStress = Line(Word("스트레스", "Stress"), -154);
            profileSkills = Copy(profile, "", 0, -225, 349, 78, 19, Emerald, TextAnchor.MiddleCenter);
        }

        void InspectKeeper(ZooKeeper keeper)
        {
            officeFocus = keeper;
            RefreshTeam();
        }

        EmployeeRow NewEmployeeRow(int index)
        {
            var box = Panel(officeList, "Employee " + index, new Vector2(.5f,1), 0, -42 - 92 * index, 390, 81, Pale, 20, true);
            box.GetComponent<ZooPlate>().raycastTarget = true;
            var row = new EmployeeRow
            {
                Root = box,
                Face = At(box, "Portrait", Mid, -149, 0, 67, 67).gameObject.AddComponent<ZooKeeperPortrait>(),
                Name = Copy(box, "", -22, 15, 171, 32, 22, Ink),
                Role = Copy(box, "", -34, -16, 148, 29, 18, Faded),
                State = Copy(box, "", 101, 0, 112, 35, 19, Forest, TextAnchor.MiddleCenter)
            };
            Glyph(box, ZooIcon.Arrow, 169, 0, 20, Faded);
            Action(box, () => InspectKeeper(row.Keeper));
            return row;
        }

        string OfficeStatus(ZooKeeper keeper, long now) => string.IsNullOrEmpty(keeper.habitatId)
            ? Word("배정 대기", "Available") : keeper.OnDuty(now, herd.Data.RestSeconds)
                ? herd.Data.FieldPhase(keeper, now) >= 0 ? Word("사육장 돌봄", "On rounds") : Word("사무 업무", "Office")
                : Word("휴식 중", "Resting");

        void RefreshOfficeRoster(long now)
        {
            var data = herd.Data;
            int count = data.keepers.Count, capacity = herd.Store.KeeperSlots;
            bool hiring = officeFocus == null && count == 0;
            string action = officeFocus != null ? Word("배정 관리", "Assignment") : hiring
                ? Word("사육사 채용", "Hire a keeper") : Word("사육사 관리", "Manage keepers");
            Change(teamManage, action, ZooIcon.Keeper, Forest, Color.white, capacity > 0);
            if (officeFocus != null)
            {
                var keeper = officeFocus;
                bool assigned = !string.IsNullOrEmpty(keeper.habitatId);
                profileFace.Set(keeper.female, keeper.style, keeper.grade);
                profileName.text = $"{keeper.name} ({KeeperGender(keeper)})";
                profileRole.text = KeeperGrade(keeper.grade) + Word($" 사육사  ·  관리 +{keeper.Points}", $"  ·  +{keeper.Points} pts");
                var pen = assigned ? herd.Pen(keeper.habitatId) : null;
                profileJob.text = assigned ? RegionName(pen.Region) : Word("미배정", "Unassigned");
                profileSpecialty.text = KeeperField(keeper.specialty);
                profileWork.text = OfficeStatus(keeper, now);
                profileShift.text = assigned ? ClockText(keeper.ShiftLeft(now, data.RestSeconds)) : "—";
                profileStress.text = assigned ? $"{keeper.Stress(now, data.RestSeconds)}%" : "—";
                profileSkills.text = KeeperTasks(keeper.grade);
                if (assigned)
                {
                    int period = keeper.MinutesIn(pen.Region.environment, data.CareMinutesSaved);
                    profileSkills.text += Word($"\n돌봄 간격 {period}분", $"\nCare every {period} min");
                }
                return;
            }

            int score = data.StaffSatisfaction(now);
            officeScore.text = count == 0 ? "—" : $"{score}%";
            officeMeter.sizeDelta = new Vector2(336 * score / 100f, 12);
            officeMeter.gameObject.SetActive(count != 0);
            int rest = data.RestMinutesSaved, care = data.CareMinutesSaved;
            officeBenefits.text = (rest, care) switch
            {
                (0, 0) => Word("기본 휴식 시간과 돌봄 간격 적용", "Standard rest and care intervals"),
                (_, 0) => Word($"휴식 시간 {rest}분 단축", $"Rest time −{rest} min"),
                (0, _) => Word($"돌봄 간격 {care}분 단축", $"Care interval −{care} min"),
                _ => Word($"휴식 −{rest}분   ·   돌봄 간격 −{care}분", $"Rest −{rest} min   ·   Care −{care} min")
            };
            officeReason.text = count == 0 ? Word("직원을 채용하면 만족도를 볼 수 있어요.", "Hire a keeper to see satisfaction.")
                : Word("배치한 가구와 직원 스트레스를 반영해요.", "Based on furnishings and staff stress.");
            officeCount.text = Word($"{count} / {capacity}명", $"{count} / {capacity}");
            officeEmpty.gameObject.SetActive(count == 0);
            officeScroll.gameObject.SetActive(count > 0);
            officeList.sizeDelta = new Vector2(392, Mathf.Max(0, count * 92 - 9));
            while (officeRows.Count < count) officeRows.Add(NewEmployeeRow(officeRows.Count));
            for (int i = 0; i < officeRows.Count; ++i)
            {
                var row = officeRows[i];
                row.Root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var keeper = row.Keeper = data.keepers[i];
                row.Face.Set(keeper.female, keeper.style, keeper.grade);
                row.Name.text = keeper.name;
                row.Role.text = KeeperGrade(keeper.grade) + Word(" 사육사", " keeper");
                row.State.text = OfficeStatus(keeper, now);
                row.State.color = string.IsNullOrEmpty(keeper.habitatId) ? Faded :
                    keeper.OnDuty(now, data.RestSeconds) ? Emerald : new Color32(161,92,30,255);
            }
        }

    }
}
