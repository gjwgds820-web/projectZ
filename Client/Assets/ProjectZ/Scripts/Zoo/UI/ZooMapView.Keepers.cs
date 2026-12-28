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
        RectTransform staffMarkers;
        readonly System.Collections.Generic.List<(RectTransform root, Text label)> staffPins = new();

        void RefreshFieldRoles()
        {
            if (!lifeUI || !lifeUI.gameObject.activeInHierarchy) return;
            if (!staffMarkers)
            {
                staffPins.Clear();
                staffMarkers = At(lifeUI, "Staff on rounds", Mid, 0, 0, 0, 0);
                staffMarkers.anchorMin = BL;
                staffMarkers.anchorMax = TR;
                staffMarkers.SetAsFirstSibling();
            }
            if (!staffMarkers.gameObject.activeSelf) staffMarkers.gameObject.SetActive(true);
            int visible = 0;
            long now = herd.Store.Now;
            for (int i = 0; i < herd.Data.keepers.Count; ++i)
            {
                var actor = fieldKeepers.FieldActor(i);
                if (!actor) continue;
                var person = herd.Data.keepers[i];
                if (!person.IsJanitor) exhibits.PassKeeper(fieldKeepers.FieldPen(i), actor.position);
                Vector3 screen = view.WorldToScreenPoint(actor.position + Vector3.up * 1.4f);
                screen.y += 10 * canvas.scaleFactor;
                if (screen.z < 0 || !lastSafeArea.Contains(screen)) continue;
                if (visible == staffPins.Count)
                {
                    var badge = Panel(staffMarkers, "Employee duty", Mid, 0, 0, 84, 28, Forest, 14, true);
                    var text = Copy(badge, "", 0, 0, 79, 25, 16, Cream, TextAnchor.MiddleCenter);
                    staffPins.Add((badge, text));
                }
                var pin = staffPins[visible++];
                pin.label.text = person.IsJanitor ? Word("미화원", "Cleaner") :
                    fieldKeepers.Tending(i) ? Word("돌봄 중", "Caring") : Word("사육사", "Keeper");
                pin.label.color = person.Strained(now, herd.Data.RestSeconds) ? Honey : Cream;
                if (!pin.root.gameObject.activeSelf) pin.root.gameObject.SetActive(true);
                SetMapPin(pin.root, screen);
            }
            for (int i = visible; i < staffPins.Count; ++i)
                if (staffPins[i].root.gameObject.activeSelf) staffPins[i].root.gameObject.SetActive(false);
        }
        void TickFieldKeepers()
        {
            exhibits.CloseKeeperDoors();
            if (editing || InOffice || Shopping || herd.Data.keepers.Count == 0 ||
                !herd.Data.IsInstalled(MapFacilityKind.StaffOffice))
            {
                fieldKeepers?.HideRounds();
                if (staffMarkers && staffMarkers.gameObject.activeSelf) staffMarkers.gameObject.SetActive(false);
                return;
            }
            if (!staffEntrance)
            {
                var building = map.GetFacilities().FirstOrDefault(f => f.kind == MapFacilityKind.StaffOffice);
                if (building) staffEntrance = building.threshold ? building.threshold :
                    building.accessPoint ? building.accessPoint : building.transform;
            }
            fieldKeepers ??= new ZooOfficeStaff(map.transform);
            fieldKeepers.Rounds(herd, guests.Roads.Staff, staffEntrance ? staffEntrance.position : guests.Roads.Gate, actors);
            RefreshFieldRoles();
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
            var waiting = herd.Data.keepers.Where(k => !k.Assigned && !k.Unpaid && !k.OnLeave(herd.Store.Now)).ToArray();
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
            string office = Word($"직원   ·   {count} / {capacity}명", $"STAFF   ·   {count} / {capacity}");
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
                    Word("게임 내 자정마다 무료 모집 1회", "One free search at in-game midnight"), ZooIcon.Keeper);
                Change(secondAction, visit, ZooIcon.Leaf, Mist, Forest);
                RecruitmentButton(false);
                return;
            }

            bool working = employee.OnDuty(now, data.RestSeconds);
            long remaining = employee.ShiftLeft(now, data.RestSeconds);
            string grade = KeeperGrade(employee.grade);
            string status = employee.OnLeave(now) ? Word("휴가 중", "On leave") :
                !working && assigned != null && employee.HasRelief ? Word("교대 돌봄 중", "Relief on duty") :
                !working ? Word("휴식 중", "Resting") :
                assigned == null ? Word("근무 가능", "Available") : OfficeStatus(employee, now);
            int minutes = employee.MinutesIn(region.environment, data.CareMinutesSaved);
            string match = employee.specialty == region.environment ? Word("  ·  특기 적용", "  ·  Match") : "";
            string field = KeeperField(employee.specialty);
            Summary(office, assigned != null ? Word(pen + " 담당", pen + " keeper") :
                    Word(pen + " 배정 대기", "For " + pen),
                $"{employee.name} ({KeeperGender(employee)})  ·  {grade}",
                Word($"{field} 전문  ·  관리 +{employee.Points}점", $"{field}  ·  +{employee.Points} pts"),
                employee.Unpaid ? Word($"일당 {employee.wageDue:N0} G 미납  ·  업무 중단", $"Wage due {employee.wageDue:N0} G  ·  Suspended")
                    : status + "  " + GameClockText(remaining) + Word($"  ·  스트레스 {employee.Stress(now, data.RestSeconds)}%", $"  ·  Stress {employee.Stress(now, data.RestSeconds)}%"),
                employee.Unpaid ? Word("사무실 직원 목록에서 일당을 지급해 주세요.", "Pay in the office staff list.")
                    : employee.Strained(now, data.RestSeconds) && data.parkOpened
                    ? Word("스트레스 한계  ·  돌봄 지연 및 인기 감소", "High stress  ·  Slower care, lower appeal")
                    : KeeperTasks(employee.grade) + Word($"  ·  {minutes}분", $"  ·  {minutes} min") + match, ZooIcon.Keeper);
            portraitIcon.gameObject.SetActive(false);
            if (!staffPortrait) staffPortrait = At(portraitBox,"Keeper face",Mid,0,0,90,90).gameObject.AddComponent<ZooKeeperPortrait>();
            staffPortrait.gameObject.SetActive(true);
            staffPortrait.Set(employee.female, employee.style, employee.grade);
            Progress(employee.Unpaid ? 0 : remaining / (float)(working ? ZooKeeper.Shift : data.RestSeconds), working ? Emerald : Honey);
            if (assigned != null)
            {
                Change(secondAction, Word("배정 해제", "Unassign"), ZooIcon.Cross, Mist, Forest, !employee.Unpaid && !employee.OnLeave(now));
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
                if (assigned.Unpaid) return;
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
