using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        ZooOfficeStaff fieldKeepers;
        Transform staffEntrance;
        void TickFieldKeepers()
        {
            if (editing || InOffice || Shopping || herd.Data.keepers.Count == 0 ||
                !herd.Data.IsInstalled(MapFacilityKind.StaffOffice))
            {
                fieldKeepers?.HideRounds();
                return;
            }
            if (!staffEntrance)
            {
                var building = map.GetFacilities().FirstOrDefault(f => f.kind == MapFacilityKind.StaffOffice);
                if (building) staffEntrance = building.accessPoint ? building.accessPoint : building.transform;
            }
            fieldKeepers ??= new ZooOfficeStaff(map.transform);
            fieldKeepers.Rounds(herd, guests.Roads, staffEntrance ? staffEntrance.position : guests.Roads.Gate);
        }

        ZooPen KeeperPen => herd.IsOpen(activePen) ? activePen : herd.Pens.First(herd.IsOpen);
        int waitingIndex;
        ZooKeeperPortrait staffPortrait;

        string KeeperGrade(int grade) => grade switch
        {
            3 => Word("수석", "Chief"),
            2 => Word("숙련", "Skilled"),
            _ => Word("신입", "Junior")
        };

        string KeeperField(HabitatEnvironment specialty) => specialty switch
        {
            HabitatEnvironment.Grassland => Word("초원", "Grassland"),
            HabitatEnvironment.Forest => Word("숲", "Forest"),
            _ => Word("수변", "Waterside")
        };

        string KeeperGender(ZooKeeper employee) => employee.female ? Word("여", "F") : Word("남", "M");

        ZooKeeper[] AvailableKeepers()
        {
            var waiting = herd.Data.keepers.Where(k => k.habitatId == "").ToArray();
            if (waitingIndex < 0 || waitingIndex >= waiting.Length) waitingIndex = 0;
            return waiting;
        }

        string KeeperTasks(int grade) => grade switch
        {
            3 => Word("24시간 먹이·쓰다듬기", "Feed + pet 24/7"),
            2 => Word("먹이·쓰다듬기", "Feed + pet"),
            _ => Word("먹이 주기", "Feed")
        };

        string RecruitmentPrice(int draw) => draw switch
        {
            0 => Word("오늘 첫 모집 무료", "Free today"),
            1 => $"{ZooStore.RecruitGold} G",
            _ => Word($"다이아 {ZooStore.RecruitGems}개", $"{ZooStore.RecruitGems} gems")
        };

        void RecruitmentButton(bool replace)
        {
            int draw = herd.Store.NextRecruitDraw;
            bool resume = herd.Data.applicants.Count != 0;
            bool ready = resume || draw < ZooStore.DailyDraws;
            string label = !ready ? Word("오늘 모집 완료", "No openings left today") :
                resume ? Word("후보 3명 다시 보기", "Resume selection") :
                replace ? Word("교체 후보 모집", "Find a replacement") : Word("사육사 채용", "Hire a keeper");
            if (ready && !resume) label += "  ·  " + RecruitmentPrice(draw);
            int room = herd.Data.RecruitingRoom(resume ? herd.Data.recruitmentPen : KeeperPen.Region.habitatId);
            if (ready && !herd.Data.BedroomReady(room)) label = RoomAction(room);
            Change(primary, label, ready ? ZooIcon.Keeper : ZooIcon.Clock, ready ? Emerald : Mist,
                ready ? Color.white : Faded, ready);
        }

        void KeeperCard()
        {
            var data = herd.Data;
            var region = KeeperPen.Region;
            string pen = RegionName(region);
            var assigned = data.KeeperFor(region.habitatId);
            int count = data.keepers.Count, capacity = herd.Store.KeeperSlots;
            long now = herd.Store.Now;
            int level = data.Management(now).Level;
            string office = Word($"직원   ·   사육사 {count} / {capacity}명", $"STAFF   ·   {count} / {capacity} keepers");
            string visit = Word(pen + " 보기", "Visit " + pen);
            Change(firstAction, Word("사육장 목록", "Habitats"), ZooIcon.Map, Mist, Forest);
            var waiting = AvailableKeepers();
            var employee = assigned ?? (waiting.Length > 0 ? waiting[waitingIndex] : null);
            if (employee == null)
            {
                int draw = herd.Store.NextRecruitDraw;
                int chief = ZooKeeper.ChiefChance(level), skilled = ZooKeeper.SkilledChance(level);
                Summary(office, Word(pen + " 사육사", pen + " keeper"),
                    Word("후보 3명 중 1명", "Choose 1 of 3"),
                    Word($"오늘 모집 {draw} / {ZooStore.DailyDraws}회", $"Today {draw} / {ZooStore.DailyDraws}"),
                    Word($"신입 {100-skilled-chief}%   숙련 {skilled}%   수석 {chief}%",
                        $"Junior {100-skilled-chief}%   Skilled {skilled}%   Chief {chief}%"),
                    Word("매일 자정에 무료 모집 1회가 생겨요", "One free search at midnight KST"), ZooIcon.Keeper);
                Change(secondAction, visit, ZooIcon.Leaf, Mist, Forest);
                RecruitmentButton(false);
                return;
            }

            bool working = employee.OnDuty(now, data.RestSeconds);
            long remaining = employee.ShiftLeft(now, data.RestSeconds);
            string grade = KeeperGrade(employee.grade);
            string status = !working && assigned != null && employee.HasRelief ? Word("교대 돌봄 중", "Relief on duty") :
                !working ? Word("휴식 중", "Resting") :
                assigned == null ? Word("근무 가능", "Available") : OfficeStatus(employee, now);
            int minutes = employee.MinutesIn(region.environment, data.CareMinutesSaved);
            string match = employee.specialty == region.environment ? Word("  ·  특기 적용", "  ·  Match") : "";
            string field = KeeperField(employee.specialty);
            Summary(office, assigned != null ? Word(pen + " 담당", pen + " keeper") :
                    Word(pen + " 배정 대기", "For " + pen),
                $"{employee.name} ({KeeperGender(employee)})  ·  {grade}",
                Word($"{field} 전문  ·  관리 +{employee.Points}점", $"{field}  ·  +{employee.Points} pts"),
                status + "  " + ClockText(remaining) + Word($"  ·  스트레스 {employee.Stress(now, data.RestSeconds)}%", $"  ·  Stress {employee.Stress(now, data.RestSeconds)}%"),
                employee.Strained(now, data.RestSeconds) && data.parkOpened
                    ? Word("스트레스 한계  ·  돌봄 지연 및 인기 감소", "High stress  ·  Slower care, lower appeal")
                    : KeeperTasks(employee.grade) + Word($"  ·  {minutes}분", $"  ·  {minutes} min") + match, ZooIcon.Keeper);
            portraitIcon.gameObject.SetActive(false);
            if (!staffPortrait) staffPortrait = At(portraitBox,"Keeper face",Mid,0,0,90,90).gameObject.AddComponent<ZooKeeperPortrait>();
            staffPortrait.gameObject.SetActive(true);
            staffPortrait.Set(employee.female, employee.style, employee.grade);
            Progress(remaining / (float)(working ? ZooKeeper.Shift : data.RestSeconds), working ? Emerald : Honey);
            if (assigned != null)
            {
                Change(secondAction, Word("배정 해제", "Unassign"), ZooIcon.Cross, Mist, Forest);
                if (herd.Store.CanRecruit(employee) || data.applicants.Count > 0) RecruitmentButton(true);
                else Change(primary, visit, ZooIcon.Leaf, Emerald, Color.white);
                return;
            }
            if (waitingIndex + 1 < waiting.Length || waiting.Length > 1 && count >= capacity)
                Change(secondAction, Word("다음 사육사", "Next keeper"), ZooIcon.Arrow, Mist, Forest);
            else if (count < capacity)
                Change(secondAction, Word("추가 채용", "Hire more"), ZooIcon.Keeper, Honey, Ink);
            else Change(secondAction, visit, ZooIcon.Leaf, Mist, Forest);
            Change(primary, Word(pen + "에 배정", "Assign to " + pen), ZooIcon.Check, Emerald, Color.white);
        }

        void KeeperSecond()
        {
            var data = herd.Data;
            if (data.applicants.Count > 0) { BeginHire(); return; }
            var assigned = data.KeeperFor(KeeperPen.Region.habitatId);
            if (assigned != null)
            {
                if (!herd.Store.AssignKeeper(assigned, "")) { Notify(SaveError); return; }
                waitingIndex = System.Array.IndexOf(AvailableKeepers(), assigned);
                UpdateLifeUI();
                Notify(Word("배정을 해제했어요. 다른 사육장에 배정할 수 있어요", "Unassigned. Choose another habitat."));
                return;
            }
            var waiting = AvailableKeepers();
            if (waitingIndex + 1 < waiting.Length || waiting.Length > 1 && data.keepers.Count >= herd.Store.KeeperSlots)
            {
                waitingIndex = (waitingIndex + 1) % waiting.Length;
                UpdateLifeUI();
            }
            else if (waiting.Length > 0 && data.keepers.Count < herd.Store.KeeperSlots) BeginHire();
            else ShowPen(KeeperPen);
        }

        void KeeperPrimary()
        {
            var data = herd.Data;
            if (data.applicants.Count > 0) { BeginHire(); return; }
            var region = KeeperPen.Region;
            var assigned = data.KeeperFor(region.habitatId);
            if (assigned != null)
            {
                if (herd.Store.CanRecruit(assigned)) BeginHire();
                else ShowPen(KeeperPen);
                return;
            }
            var waiting = AvailableKeepers();
            if (waiting.Length == 0) { BeginHire(); return; }
            if (!herd.Store.AssignKeeper(waiting[waitingIndex], region.habitatId)) { Notify(SaveError); return; }
            waitingIndex = 0;
            UpdateLifeUI();
            Notify(Word(RegionName(region) + "에 사육사를 배정했어요", "Keeper assigned to " + RegionName(region)));
        }
    }
}
