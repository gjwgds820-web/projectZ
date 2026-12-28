using System.Collections.Generic;
using System.Linq;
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
            public Text Name, Role, State, Wellness, Wage;
            public ZooKeeper Keeper;
        }

        readonly List<EmployeeRow> officeRows = new();
        RectTransform officeRoster, officeProfile, officeList, officeEmpty, officeMeter;
        ScrollRect officeScroll;
        Text officeScore, officeBenefits, officeCount, officeReason;
        Text profileName, profileRole, profileJob, profileWork, profileShift, profileStress, profileSkills, profileSpecialty;
        ZooKeeperPortrait profileFace;
        Text recruitCleaner, recruitStandby, profileLeave, profileFire, profileWage, profilePay;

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
            officeEmpty.sizeDelta = new Vector2(392, 282);
            officeEmpty.anchoredPosition = new Vector2(0, -69);
            var list = At(rail, "Employee list", Mid, 0, -69, 392, 284);
            recruitStandby = ButtonAt(rail, "Recruit standby", Word("사육사 채용", "Hire keeper"), ZooIcon.Keeper,
                -101, -252, 189, 57, Emerald, Color.white, () => RecruitAtOffice(false), 19);
            recruitCleaner = ButtonAt(rail, "Recruit cleaner", Word("미화원 채용", "Hire cleaner"), ZooIcon.Leaf,
                101, -252, 189, 57, Honey, Forest, () => RecruitAtOffice(true), 19);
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
            profileJob = Line(Word("담당", "Duty"), 49);
            profileSpecialty = Line(Word("전문 분야", "Specialty"), 16);
            profileWork = Line(Word("근무 상태", "Status"), -17);
            profileShift = Line(Word("남은 시간", "Time left"), -50);
            profileStress = Line(Word("스트레스", "Stress"), -83);
            profileWage = Line(Word("일당", "Daily pay"), -116);
            profileSkills = Copy(profile, "", 0, -169, 351, 58, 18, Emerald, TextAnchor.MiddleCenter);
            profileLeave = ButtonAt(profile, "Send on leave", "", ZooIcon.Clock,
                -91, -236, 174, 56, Forest, Color.white, () => AskPersonnel(false), 18);
            profileFire = ButtonAt(profile, "Dismiss", "", ZooIcon.Cross,
                91, -236, 174, 56, Mist, Danger, () => AskPersonnel(true), 18);
            profilePay = ButtonAt(profile, "Pay wage", "", ZooIcon.Coin, 0, -236, 356, 56, Honey, Ink,
                () => { if (OfficeInputReady) PayStaffWage(officeFocus); }, 20);
        }

        void InspectKeeper(ZooKeeper keeper)
        {
            officeFocus = keeper;
            RefreshTeam();
        }

        EmployeeRow NewEmployeeRow(int index)
        {
            var box = Panel(officeList, "Employee " + index, new Vector2(.5f,1), 0, -54 - 116 * index, 390, 107, Pale, 20, true);
            box.GetComponent<ZooPlate>().raycastTarget = true;
            var row = new EmployeeRow
            {
                Root = box,
                Face = At(box, "Portrait", Mid, -149, 0, 67, 67).gameObject.AddComponent<ZooKeeperPortrait>(),
                Name = Copy(box, "", -25, 29, 161, 31, 21, Ink),
                Role = Copy(box, "", -28, 0, 155, 27, 17, Faded),
                State = Copy(box, "", 100, 29, 108, 31, 18, Forest, TextAnchor.MiddleRight),
                Wage = Copy(box, "", 100, 0, 108, 27, 16, Forest, TextAnchor.MiddleRight),
                Wellness = Copy(box, "", 25, -30, 261, 27, 17, Forest)
            };
            Glyph(box, ZooIcon.Arrow, 169, 0, 20, Faded);
            Action(box, () => InspectKeeper(row.Keeper));
            return row;
        }

        string OfficeStatus(ZooKeeper keeper, long now)
        {
            if (keeper.Unpaid) return Word("일당 미납", "Unpaid");
            if (keeper.OnLeave(now)) return Word("휴가 중", "On leave");
            if (!keeper.Assigned) return Word("배정 대기", "Available");
            if (!keeper.OnDuty(now, herd.Data.RestSeconds)) return Word("휴식 중", "Resting");
            if (keeper.IsJanitor) return Word("청소 중", "Cleaning");
            if (keeper.IsIncubating) return herd.Data.visits.OpenNow ? Word("부화 돌봄", "Nursery") : Word("야간 대기", "Night");
            return herd.Data.FieldPhase(keeper, now) >= 0 ? Word("사육장 돌봄", "On rounds") : Word("사무 업무", "Office");
        }

        void RecruitAtOffice(bool cleaner)
        {
            if (!OfficeInputReady || !officeInfo) return;
            var data = herd.Data;
            var vacancy = herd.Pens.FirstOrDefault(p => herd.IsOpen(p) && data.KeeperFor(p.Region.habitatId) == null);
            BeginHire(cleaner ? ZooStore.JanitorPosting : vacancy?.Region.habitatId ?? ZooStore.StandbyPosting);
        }

        string WageButton(ZooKeeper keeper) => herd.Data.Gold >= keeper.wageDue
            ? Word($"미납 일당 지급  ·  {keeper.wageDue:N0} G", $"Pay overdue wage  ·  {keeper.wageDue:N0} G")
            : Word($"일당 지급  ·  {keeper.wageDue - herd.Data.Gold:N0} G 부족", $"Pay wage  ·  Need {keeper.wageDue - herd.Data.Gold:N0} G more");

        void PayStaffWage(ZooKeeper keeper)
        {
            if (keeper == null || !keeper.Unpaid) return;
            int due = keeper.wageDue;
            bool enough = herd.Data.Gold >= due;
            bool paid = enough && herd.Store.PayWage(keeper);
            RefreshRecruitmentOwner();
            Notify(paid ? Word($"{keeper.name} 일당 {due:N0} G 지급 완료", $"Paid {keeper.name} {due:N0} G")
                : !enough ? Word("일당을 지급할 골드가 부족해요.", "Not enough gold for wages.") : SaveError);
        }

        void AskPersonnel(bool fire)
        {
            var person = officeFocus;
            if (person == null || person.Unpaid || !OfficeInputReady || herd.Data.applicants.Count != 0) return;
            if (fire && person.IsIncubating && herd.Data.HasIncubatingEggs)
            {
                OfficeNote(Word("부화기에서 먼저 담당 사육사를 변경해 주세요.", "Reassign the nursery first."));
                return;
            }
            string title = fire ? Word("직원 해고", "Dismiss employee") : Word("휴가 보내기", "Grant leave");
            string message = fire ? Word($"{person.name} 직원을 해고할까요?", $"Dismiss {person.name}?")
                : Word($"{person.name} 직원에게 게임 시간으로 10분 휴가를 줄까요?", $"Grant {person.name} 10 in-game minutes off?");
            string detail = fire ? Word("업무석은 회수되고 개인실의 가구는 유지돼요.", "The workstation is removed. Bedroom furniture stays.")
                : Word("업무가 멈추고 스트레스가 0%로 회복돼요.", "Work pauses and stress resets to 0%.");
            ConfirmRecruitment(title, message, detail, fire ? Word("해고 확정", "Dismiss") : title, () =>
            {
                if (person.Unpaid)
                {
                    HideRecruitment();
                    OfficeNote(Word("미납 일당을 먼저 지급해 주세요.", "Pay the outstanding wage first."));
                    return;
                }
                bool saved = fire ? herd.Store.DismissEmployee(person) : herd.Store.SendOnLeave(person);
                if (saved && fire)
                {
                    officeFocus = null;
                    waitingIndex = 0;
                    savedOffice = herd.Data.OfficeLayout();
                }
                HideRecruitment();
                OfficeNote(!saved ? SaveError : fire ? Word("직원을 해고했어요.", "Employee dismissed.") :
                    Word("게임 시간으로 10분 후에 복귀해요.", "Returns in 10 in-game minutes."));
            });
        }

        void RefreshOfficeRoster(long now)
        {
            var data = herd.Data;
            int count = data.keepers.Count, capacity = herd.Store.KeeperSlots;
            bool hiring = officeFocus == null && count == 0;
            string action = officeFocus != null ? Word("배정 관리", "Assignment") : hiring
                ? Word("사육사 채용", "Hire a keeper") : Word("사육사 관리", "Manage keepers");
            if (officeFocus != null && (officeFocus.Unpaid || officeFocus.IsJanitor || officeFocus.IsIncubating))
                action = Word("직원 목록으로", "Back to staff");
            bool pending = data.applicants.Count != 0;
            bool full = count >= capacity;
            bool expand = full && data.officeExpansion < ZooState.MaxOfficeExpansion;
            bool available = pending || (!full || expand) && herd.Store.NextRecruitDraw < ZooStore.DailyDraws;
            string blocked = full ? Word("정원 마감", "Staff full") : Word("오늘 모집 완료", "Daily limit");
            Change(recruitStandby, pending ? Word("후보 보기", "Resume") : !available ? blocked : expand ?
                Word("사무실 확장", "Expand") : Word("사육사 채용", "Hire keeper"), ZooIcon.Keeper,
                available ? Emerald : Mist, available ? Color.white : Faded, available);
            Change(recruitCleaner, pending ? Word("모집 중", "Hiring") : !available ? blocked : expand ?
                Word("방 추가", "Add rooms") : Word("미화원 채용", "Hire cleaner"), ZooIcon.Leaf,
                available && !pending ? Honey : Mist, available && !pending ? Ink : Faded, available && !pending);
            Change(teamManage, action, ZooIcon.Keeper, Forest, Color.white, capacity > 0);
            if (officeFocus != null)
            {
                var keeper = officeFocus;
                bool assigned = !string.IsNullOrEmpty(keeper.habitatId);
                profileFace.Set(keeper.female, keeper.style, keeper.grade);
                profileName.text = $"{keeper.name} ({KeeperGender(keeper)})";
                profileRole.text = KeeperGrade(keeper.grade) + (keeper.IsJanitor ? Word(" 환경미화원", " cleaner") : Word(" 사육사", " keeper"))
                    + Word($"  ·  관리 +{keeper.Points}", $"  ·  +{keeper.Points} pts");
                var pen = assigned ? herd.Pen(keeper.habitatId) : null;
                profileJob.text = keeper.IsJanitor ? Word("동물원 청소", "Park cleaning") : keeper.IsIncubating ?
                    Word("부화소", "Nursery") : assigned ? RegionName(pen.Region) : Word("미배정", "Unassigned");
                profileSpecialty.text = keeper.IsJanitor ? Word("환경 미화", "Sanitation") : KeeperField(keeper.specialty);
                profileWork.text = OfficeStatus(keeper, now);
                profileWork.color = keeper.Unpaid ? Danger : Ink;
                profileShift.text = !keeper.Unpaid && (keeper.Assigned || keeper.OnLeave(now)) ? GameClockText(keeper.ShiftLeft(now, data.RestSeconds)) : "—";
                int stress = keeper.Stress(now, data.RestSeconds);
                profileStress.text = Word($"{stress}%   ·   만족 {data.EmployeeSatisfaction(keeper, now)}%",
                    $"{stress}%   ·   Happy {data.EmployeeSatisfaction(keeper, now)}%");
                profileStress.color = stress >= 80 ? Danger : Forest;
                profileWage.text = keeper.Unpaid ? Word($"{keeper.wageDue:N0} G 미납", $"{keeper.wageDue:N0} G due")
                    : Word($"{keeper.DailyWage:N0} G  ·  매일 09시", $"{keeper.DailyWage:N0} G  ·  09:00");
                profileWage.color = profileSkills.color = keeper.Unpaid ? Danger : Emerald;
                Show(profileLeave, !keeper.Unpaid);
                Show(profileFire, !keeper.Unpaid);
                Show(profilePay, keeper.Unpaid);
                if (keeper.Unpaid)
                {
                    bool enough = data.Gold >= keeper.wageDue;
                    Change(profilePay, WageButton(keeper), ZooIcon.Coin, enough ? Honey : Mist, enough ? Ink : Faded, enough);
                    profileSkills.text = Word("업무 중단 중에는 일당이 쌓이지 않아요.\n지급 후 업무 재개와 해고가 가능해요.",
                        "No new wages accrue while suspended.\nPay to resume work or dismiss.");
                    return;
                }
                bool canRest = !pending && !keeper.OnLeave(now);
                Change(profileLeave, keeper.OnLeave(now) ? Word("휴가 중", "On leave") : Word("휴가 보내기", "Grant leave"),
                    ZooIcon.Clock, canRest ? Forest : Mist, canRest ? Color.white : Faded, canRest);
                Change(profileFire, Word("해고하기", "Dismiss"), ZooIcon.Cross, Mist, pending ? Faded : Danger, !pending);
                profileSkills.text = keeper.IsJanitor ? Word("근무 중 길의 쓰레기를 치워요.", "Collects litter during shifts.")
                    : keeper.IsIncubating ? Word("주간 근무 중 모든 부화기를 돌봐요.", "Tends all eggs during daytime shifts.") : KeeperTasks(keeper.grade);
                if (keeper.IsIncubating && !data.HasDaylightShift(keeper, now))
                    profileSkills.text = Word("주간 근무가 없어요. 오전 9시부터 오후 7시\n사이에 휴가를 보내면 10분 뒤 근무를 시작해요.",
                        "Night shift. Grant leave between 09:00 and\n19:00 to restart work 10 minutes later.");
                if (assigned)
                {
                    int period = keeper.MinutesIn(pen.Region.environment, data.CareMinutesSaved);
                    profileSkills.text += keeper.Strained(now, data.RestSeconds) ?
                        Word("\n스트레스 80% 이상  ·  돌봄 지연", "\nHigh stress slows care") :
                        Word($"\n돌봄 간격 {period}분", $"\nCare every {period} min");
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
            int overdue = data.UnpaidStaff;
            officeCount.color = overdue > 0 ? Danger : Forest;
            officeCount.text = overdue > 0 ? Word($"미납 {overdue}명  ·  {count}/{capacity}", $"{overdue} unpaid  ·  {count}/{capacity}")
                : Word($"{count} / {capacity}명", $"{count} / {capacity}");
            officeEmpty.gameObject.SetActive(count == 0);
            officeScroll.gameObject.SetActive(count > 0);
            officeList.sizeDelta = new Vector2(392, Mathf.Max(0, count * 116 - 9));
            while (officeRows.Count < count) officeRows.Add(NewEmployeeRow(officeRows.Count));
            for (int i = 0; i < officeRows.Count; ++i)
            {
                var row = officeRows[i];
                row.Root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var keeper = row.Keeper = data.keepers[i];
                row.Face.Set(keeper.female, keeper.style, keeper.grade);
                row.Name.text = keeper.name;
                row.Role.text = KeeperGrade(keeper.grade) + (keeper.IsJanitor ? Word(" 환경미화원", " cleaner") : Word(" 사육사", " keeper"));
                int stress = keeper.Stress(now, data.RestSeconds);
                int mood = data.EmployeeSatisfaction(keeper, now);
                row.Wellness.text = Word($"스트레스 {stress}%    ·    만족도 {mood}%", $"Stress {stress}%    ·    Happy {mood}%");
                row.Wellness.color = stress >= 80 ? Danger : Forest;
                row.State.text = OfficeStatus(keeper, now);
                row.Wage.text = keeper.Unpaid ? $"{keeper.wageDue:N0} G" : Word($"일당 {keeper.DailyWage:N0} G", $"{keeper.DailyWage:N0} G/day");
                row.Wage.color = keeper.Unpaid ? Danger : Faded;
                row.State.color = keeper.Unpaid ? Danger : !keeper.Assigned ? Faded :
                    keeper.OnDuty(now, data.RestSeconds) ? Emerald : new Color32(161,92,30,255);
            }
        }

    }
}
