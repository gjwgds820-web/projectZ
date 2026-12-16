using System.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // A pending arrival may point at a locked region. The staff office can
        // still operate from the meadow without changing the selected animal.
        ZooPen KeeperPen => herd.IsOpen(activePen) ? activePen : grass;
        int waitingIndex;

        string KeeperGrade(int grade) => grade switch
        {
            3 => Word("수석", "Chief"),
            2 => Word("숙련", "Skilled"),
            _ => Word("신입", "Junior")
        };

        ZooKeeper[] AvailableKeepers()
        {
            var waiting = herd.Data.keepers.Where(k => k.habitatId == "").ToArray();
            if (waitingIndex >= waiting.Length) waitingIndex = 0;
            return waiting;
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
            int cost = data.HireCost;
            string price = cost == 0 ? Word("첫 채용 무료", "First hire free") : Word($"채용 비용  {cost} G", $"Hiring fee  {cost} G");
            string office = Word($"직원 사무소   ·   사육사 {count} / {capacity}명", $"STAFF OFFICE   ·   {count} / {capacity} keepers");
            string visit = Word(pen + " 보기", "Visit " + pen);
            Change(firstAction, Word("사육장 목록", "Habitats"), ZooIcon.Map, Mist, Forest);

            if (page == Page.Hire)
            {
                int skilled = ZooKeeper.SkilledChance(level), chief = ZooKeeper.ChiefChance(level);
                string odds = Word($"신입 {100-skilled-chief}%   ·   숙련 {skilled}%   ·   수석 {chief}%",
                    $"Junior {100-skilled-chief}%   Skilled {skilled}%   Chief {chief}%");
                string blocked = assigned != null ? Word("이미 담당 사육사가 있어요", "Keeper already assigned") :
                    count >= capacity ? Word("사육장을 더 열면 채용할 수 있어요", "Open another habitat to hire") :
                    data.Gold < cost ? Word($"{cost-data.Gold} G 더 필요해요", $"Need {cost-data.Gold} G more") : null;
                bool ready = blocked == null;
                Summary(Word($"직원 사무소   ·   동물원 Lv.{level}", $"STAFF OFFICE   ·   Zoo Lv.{level}"),
                    Word("사육사 채용", "Hire a keeper"), price, Word(pen + "에 바로 배정", "Assigned to " + pen),
                    blocked ?? odds, ready ? Word("등급은 채용할 때 정해지고 유지돼요", "Grade is permanent once hired") : odds,
                    ZooIcon.Keeper);
                if (!ready) prompt.color = Danger;
                Change(secondAction, Word("돌아가기", "Back"), ZooIcon.Arrow, Mist, Forest);
                string confirm = cost == 0 ? Word("무료 채용 확정", "Confirm free hire") :
                    Word($"{cost} G로 채용 확정", $"Confirm hire  ·  {cost} G");
                Change(primary, confirm, ready ? ZooIcon.Check : ZooIcon.Lock,
                    ready ? Emerald : Mist, ready ? Color.white : Faded, ready);
                return;
            }

            var waiting = AvailableKeepers();
            var employee = assigned ?? (waiting.Length > 0 ? waiting[waitingIndex] : null);
            if (employee == null)
            {
                Summary(office, Word(pen + " 사육사", pen + " keeper"), price,
                    Word($"동물원 Lv.{level}", $"Zoo Lv.{level}"),
                    Word("신입 +5점   ·   숙련 +10점   ·   수석 +15점", "Junior +5   Skilled +10   Chief +15"),
                    level >= 9 ? Word("숙련·수석 채용 확률이 최고치예요", "Top odds for skilled and chief keepers") :
                        Word("동물원 레벨이 오르면 숙련·수석 확률도 올라요", "Higher levels improve hiring odds"), ZooIcon.Keeper);
                Change(secondAction, visit, ZooIcon.Leaf, Mist, Forest);
                Change(primary, Word("사육사 채용하기", "Hire a keeper"), ZooIcon.Keeper, Emerald, Color.white);
                return;
            }

            bool working = employee.OnDuty(now);
            long remaining = employee.ShiftLeft(now);
            int number = data.keepers.IndexOf(employee) + 1;
            string grade = KeeperGrade(employee.grade);
            string status = !working ? Word("휴식 중", "Resting") :
                assigned == null ? Word("근무 가능", "Available") : Word("근무 중", "On duty");
            Summary(office, assigned != null ? Word(pen + " 담당", pen + " keeper") :
                    Word(pen + " 배정 대기", "For " + pen),
                Word($"{grade} 사육사  #{number}", $"{grade}  #{number}"),
                Word($"관리 점수  +{employee.Points}점", $"Management  +{employee.Points} pts"),
                status + "  " + ClockText(remaining),
                assigned != null ? Word("12시간 근무 후 12시간 휴식해요", "12 hours on, 12 hours off") :
                    Word("다시 배정해도 교대 시간은 유지돼요", "Reassignment keeps the same shift"), ZooIcon.Keeper);
            Progress(remaining / (12f * 3600), working ? Emerald : Honey);
            if (assigned != null)
            {
                Change(secondAction, Word("배정 해제", "Unassign"), ZooIcon.Cross, Mist, Forest);
                Change(primary, visit, ZooIcon.Leaf, Emerald, Color.white);
                return;
            }

            if (waitingIndex + 1 < waiting.Length || waiting.Length > 1 && count >= capacity)
                Change(secondAction, Word("다음 사육사", "Next keeper"), ZooIcon.Arrow, Mist, Forest);
            else if (count < capacity)
                Change(secondAction, Word("추가 채용", "Hire more"), ZooIcon.Keeper, Honey, Ink);
            else Change(secondAction, visit, ZooIcon.Leaf, Mist, Forest);
            Change(primary, Word(pen + "에 배정", "Assign to " + pen), ZooIcon.Check, Emerald, Color.white);
        }

        void KeeperFirst()
        {
            Visit(Page.Regions);
        }

        void KeeperSecond()
        {
            if (page == Page.Hire)
            {
                waitingIndex = 0;
                Visit(Page.Staff);
                return;
            }
            var data = herd.Data;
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
            else if (waiting.Length > 0 && data.keepers.Count < herd.Store.KeeperSlots) Visit(Page.Hire);
            else ShowPen(KeeperPen);
        }

        void KeeperPrimary()
        {
            var data = herd.Data;
            var region = KeeperPen.Region;
            string id = region.habitatId, pen = RegionName(region);
            if (page == Page.Hire)
            {
                if (data.KeeperFor(id) != null || data.keepers.Count >= herd.Store.KeeperSlots || data.Gold < data.HireCost)
                {
                    UpdateLifeUI();
                    return;
                }
                if (!herd.Store.HireKeeper(id, Random.Range(0, 100))) { Notify(SaveError); return; }
                var employee = data.KeeperFor(id);
                string grade = KeeperGrade(employee.grade);
                waitingIndex = 0;
                Visit(Page.Staff);
                Notify(Word($"{grade} 사육사 채용!   관리 점수 +{employee.Points}점", $"{grade} keeper hired!   +{employee.Points} pts"));
                return;
            }
            if (data.KeeperFor(id) != null) { ShowPen(KeeperPen); return; }
            var waiting = AvailableKeepers();
            if (waiting.Length == 0) { Visit(Page.Hire); return; }
            if (!herd.Store.AssignKeeper(waiting[waitingIndex], id)) { Notify(SaveError); return; }
            waitingIndex = 0;
            UpdateLifeUI();
            Notify(Word(pen + "에 사육사를 배정했어요", "Keeper assigned to " + pen));
        }
    }
}
