using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform hiringShade, hiringPanel;
        List<ZooKeeper> shownApplicants;
        ZooKeeper chosenKeeper;
        Text hireAction, selectionHint, hiringGold, payBeforeReplacement, refreshCandidates;
        long hiringBalance;
        bool replacementUnpaid;
        readonly Image[] candidateFrames = new Image[3];
        readonly RectTransform[] candidateTicks = new RectTransform[3];
        bool reviewingRecruitment;

        void RefreshRecruitmentOwner()
        {
            if (InOffice) RefreshTeam();
            else UpdateLifeUI();
        }

        void BeginHire(string posting = null)
        {
            if (hiringShade) return;
            chosenKeeper = null;
            var store = herd.Store;
            string target = herd.Data.applicants.Count > 0 ? herd.Data.recruitmentPen : posting ?? KeeperPen.Region.habitatId;
            int room = herd.Data.RecruitingRoom(target);
            if (!herd.Data.BedroomReady(room))
            {
                PrepareBedroom(room);
                return;
            }
            if (herd.Data.applicants.Count > 0)
            {
                if (!ZooStore.IsOfficePosting(target)) activePen = herd.Pen(target);
                ShowCandidates();
                return;
            }
            bool cleaner = target == ZooStore.JanitorPosting;
            int draw = store.NextRecruitDraw;
            if (draw >= ZooStore.DailyDraws) { RefreshRecruitmentOwner(); return; }
            void Open()
            {
                if (store.NextRecruitDraw != draw)
                {
                    HideRecruitment();
                    Notify(Word("모집 횟수가 초기화됐어요", "Your daily search has reset"));
                    return;
                }
                if (!store.OpenRecruitment(target, draw)) { RecruitmentError(); return; }
                ShowCandidates();
            }
            if (draw == 0) { Open(); return; }
            bool funds = draw == 1 ? herd.Data.Gold >= ZooStore.RecruitGold : herd.Data.diamonds >= ZooStore.RecruitGems;
            ConfirmRecruitment(cleaner ? Word("환경미화원 모집", "Hire a cleaner") : Word("사육사 추가 모집", "Find more keepers"),
                Word($"오늘 추가 모집 {draw} / 3회  ·  {RecruitmentPrice(draw)}",
                     $"Extra search {draw} / 3  ·  {RecruitmentPrice(draw)}"),
                funds ? Word("후보를 보면 모집비가 들어요. 고용 시 일당은 별도예요.", "Viewing candidates costs the search fee. Wages are separate.") :
                    Word("모집에 필요한 재화가 부족해요", "Insufficient funds for this search"),
                RecruitmentPrice(draw) + Word("로 열기", "  ·  Open"), Open, funds);
        }

        void RecruitmentPanel(float width, float height, bool review)
        {
            if (hiringShade)
            {
                hiringShade.gameObject.SetActive(false);
                Destroy(hiringShade.gameObject);
            }
            reviewingRecruitment = review;
            hiringGold = null;
            tracking = false;
            hiringShade = At(InOffice ? officeSafe : safe, "Recruitment", Mid, 0, 0, 0, 0);
            hiringShade.anchorMin = BL;
            hiringShade.anchorMax = TR;
            hiringShade.offsetMin = hiringShade.offsetMax = Vector2.zero;
            hiringShade.gameObject.AddComponent<Image>().color = new Color32(8,35,33,166);
            hiringPanel = Panel(hiringShade, "Keeper selection", Mid, 0, 0, width, height, Cream, 34);
            var close = Panel(hiringPanel, "Close recruitment", Mid, width / 2 - 44, height / 2 - 43, 49, 49, Mist, 25);
            Glyph(close, ZooIcon.Cross, 0, 0, 24, Forest);
            Action(close, BackFromRecruitment);
            LayoutRecruitment();
        }

        void LayoutRecruitment()
        {
            var area = hiringShade.rect;
            var size = hiringPanel.sizeDelta;
            hiringPanel.localScale = Vector3.one * Mathf.Clamp(
                Mathf.Min((area.width-34)/size.x, (area.height-38)/size.y), .25f, 1.12f);
            if (hiringGold && (hiringBalance != herd.Data.Gold ||
                replacementUnpaid != (herd.Data.KeeperFor(herd.Data.recruitmentPen)?.Unpaid == true)))
                RefreshHiringPrice();
        }

        void HideRecruitment()
        {
            if (hiringShade)
            {
                hiringShade.gameObject.SetActive(false);
                Destroy(hiringShade.gameObject);
            }
            hiringShade = hiringPanel = null;
            chosenKeeper = null;
            shownApplicants = null;
            RefreshRecruitmentOwner();
        }

        void RecruitmentError()
        {
            HideRecruitment();
            Notify(SaveError);
        }

        void BackFromRecruitment()
        {
            if (reviewingRecruitment)
            {
                if (herd.Data.applicants.Count == 3) ShowCandidates();
                else HideRecruitment();
                return;
            }
            var batch = shownApplicants;
            ConfirmRecruitment(Word("고용하지 않고 닫기", "Leave without hiring"),
                Word("현재 후보 3명과 작별할까요?", "Dismiss these three candidates?"),
                Word("사용한 모집 횟수와 재화는 돌려받지 못해요", "The search and its cost will not be refunded."),
                Word("그냥 닫기", "Dismiss"), () =>
                {
                    if (!herd.Store.CloseRecruitment(batch)) { RecruitmentError(); return; }
                    HideRecruitment();
                });
        }

        void ConfirmRecruitment(string titleText, string message, string detail, string confirm,
            UnityEngine.Events.UnityAction accept, bool enabled = true)
        {
            RecruitmentPanel(496,282,true);
            Copy(hiringPanel,titleText,-33,92,354,44,27,Ink);
            Copy(hiringPanel,message,0,34,446,42,21,Forest,TextAnchor.MiddleCenter);
            Copy(hiringPanel,detail,0,-9,442,48,17,enabled ? Faded : Danger,TextAnchor.MiddleCenter,false);
            ButtonAt(hiringPanel,"Cancel hiring",Word("돌아가기","Back"),ZooIcon.Arrow,-122,-84,183,58,
                Mist,Forest,BackFromRecruitment,19);
            var action = ButtonAt(hiringPanel,"Confirm hiring",confirm,ZooIcon.Check,96,-84,242,58,
                Emerald,Color.white,accept,19);
            if (!enabled) Change(action,Word("재화 부족","Insufficient funds"),ZooIcon.Lock,Mist,Faded,false);
        }

        void ShowCandidates()
        {
            // Publish both wallet displays in the same frame as the new list.
            RefreshRecruitmentOwner();
            var data = herd.Data;
            shownApplicants = data.applicants;
            RecruitmentPanel(734,668,false);
            bool cleaner = data.recruitmentPen == ZooStore.JanitorPosting;
            bool reserve = data.recruitmentPen == ZooStore.StandbyPosting;
            var region = cleaner || reserve ? null : herd.Pen(data.recruitmentPen).Region;
            var previous = data.KeeperFor(data.recruitmentPen);
            int level = data.recruitmentLevel;
            string pen = cleaner ? Word("동물원 청소", "Grounds") : reserve ? Word("배정 대기", "Standby") : RegionName(region);
            var top = cleaner ? Word("환경미화원 채용", "Hire a cleaner") : previous == null ? Word("사육사 채용", "Hire a keeper") : Word("사육사 교체", "Replace a keeper");
            Copy(hiringPanel, top, -205, 284, 252, 52, 32, Ink);
            var balance = Panel(hiringPanel,"Hiring gold",Mid,6,286,184,43,Forest,21,true);
            Glyph(balance,ZooIcon.Coin,-66,0,28,Color.white);
            hiringGold = Copy(balance,"",16,0,134,34,21,Cream,TextAnchor.MiddleCenter);
            var purse = Panel(hiringPanel,"Gems",Mid,185,286,159,43,Forest,21,true);
            Glyph(purse,ZooIcon.Diamond,-54,0,28,Color.white);
            Copy(purse,$"{data.diamonds:N0}",15,0,105,34,21,Cream,TextAnchor.MiddleCenter);
            int chief = ZooKeeper.ChiefChance(level), skilled = ZooKeeper.SkilledChance(level);
            Copy(hiringPanel,Word($"{pen} 담당  ·  동물원 Lv.{level}",$"{pen}  ·  Zoo Lv.{level}"),-198,237,266,33,19,Forest);
            Copy(hiringPanel,Word($"신입 {100-skilled-chief}%   숙련 {skilled}%   수석 {chief}%",
                $"Junior {100-skilled-chief}%   Skilled {skilled}%   Chief {chief}%"),130,237,400,33,18,Forest,TextAnchor.MiddleRight);
            for (int i = 0; i < shownApplicants.Count; ++i)
            {
                int slot = i;
                var candidate = shownApplicants[i];
                bool match = region != null && region.environment == candidate.specialty;
                Color rank = candidate.grade == 3 ? Honey : candidate.grade == 2 ? new Color32(181,226,234,255) : Mist;
                var tile = Panel(hiringPanel,"Candidate "+i,Mid,(i-1)*225,52,213,316,Mist,23);
                Action(tile, () => SelectApplicant(slot));
                candidateFrames[i] = tile.GetComponent<Image>();
                var inner = Panel(tile,"Profile",Mid,0,0,205,308,new Color32(255,255,250,255),20,true);
                var badge = Panel(inner,"Rank",Mid,0,128,99,36,rank,18,true);
                Copy(badge,KeeperGrade(candidate.grade),0,0,93,30,19,Ink,TextAnchor.MiddleCenter);
                var face = At(inner,"Portrait",Mid,0,57,97,97).gameObject.AddComponent<ZooKeeperPortrait>();
                face.Set(candidate.female,candidate.style,candidate.grade);
                Copy(inner,$"{candidate.name} ({KeeperGender(candidate)})",0,-12,193,35,24,Ink,TextAnchor.MiddleCenter);
                var field = KeeperField(candidate.specialty);
                Copy(inner,cleaner ? Word("환경미화원", "Cleaner") : Word($"{field} 전문",field+" specialist"),
                    0,-46,190,30,19,match ? Emerald : Forest,TextAnchor.MiddleCenter);
                Copy(inner,cleaner ? Word("바닥 쓰레기 청소", "Litter collection") : KeeperTasks(candidate.grade),
                    0,-77,195,26,17,Ink,TextAnchor.MiddleCenter);
                int mins = region == null ? ZooKeeper.CareMinutes(candidate.grade) : candidate.MinutesIn(region.environment, herd.Data.CareMinutesSaved);
                string cycle = cleaner ? Word("공용 직원 정원 1명", "Uses 1 staff slot") : Word($"{mins}분 주기",$"Every {mins} min");
                if (match) cycle += Word("  ·  특기 적용","  ·  Match");
                Copy(inner,cycle,0,-102,192,25,16,match ? Emerald : Faded,TextAnchor.MiddleCenter);
                Copy(inner,Word($"일당 {candidate.DailyWage:N0} G", $"{candidate.DailyWage:N0} G/day"),
                    0,-132,185,32,20,Forest,TextAnchor.MiddleCenter);
                var tick = candidateTicks[i] = Panel(inner,"Selected",Mid,76,126,36,36,Emerald,18,true);
                Glyph(tick,ZooIcon.Check,0,0,23,Color.white);
            }
            selectionHint = Copy(hiringPanel,"",0,-129,668,35,19,Forest,TextAnchor.MiddleCenter);
            Copy(hiringPanel,Word("고용 즉시 오늘 일당을 지급하고, 게임 내 다음 날부터 매일 09시에 지급해요.",
                "Pay today's wage on hire, then at 09:00 every in-game day from tomorrow."),
                0,-159,671,30,17,Ink,TextAnchor.MiddleCenter,false);
            hireAction = ButtonAt(hiringPanel,"Hire selected","",ZooIcon.Check,0,-213,456,62,Emerald,Color.white,HireSelected,22);
            payBeforeReplacement = ButtonAt(hiringPanel,"Settle before replacement","",ZooIcon.Coin,0,-213,456,62,Honey,Ink,
                () => { PayStaffWage(previous); RefreshHiringPrice(); },21);
            refreshCandidates = ButtonAt(hiringPanel,"Refresh candidates",Word($"새로고침  ·  다이아 {ZooStore.RefreshGems}개",
                $"Refresh  ·  {ZooStore.RefreshGems} gems"),ZooIcon.Diamond,0,-284,302,51,Mist,Forest,AskRefresh,19);
            SelectApplicant(chosenKeeper == null ? -1 : shownApplicants.IndexOf(chosenKeeper));
        }

        void SelectApplicant(int index)
        {
            chosenKeeper = index < 0 ? null : shownApplicants[index];
            for (int i = 0; i < candidateFrames.Length; ++i)
            {
                candidateFrames[i].color = i == index ? Emerald : new Color32(219,231,208,255);
                candidateTicks[i].gameObject.SetActive(i == index);
            }
            RefreshHiringPrice();
        }

        void RefreshHiringPrice()
        {
            var data = herd.Data;
            var old = data.KeeperFor(data.recruitmentPen);
            hiringBalance = data.Gold;
            hiringGold.text = $"{hiringBalance:N0} G";
            replacementUnpaid = old?.Unpaid == true;
            Show(hireAction, !replacementUnpaid);
            Show(refreshCandidates, !replacementUnpaid);
            Show(payBeforeReplacement, replacementUnpaid);
            selectionHint.color = replacementUnpaid ? Danger : Forest;
            if (replacementUnpaid)
            {
                selectionHint.text = Word($"교체 전에 {old.name}의 미납 일당 {old.wageDue:N0} G를 지급해 주세요.",
                    $"Pay {old.name}'s overdue wage of {old.wageDue:N0} G before replacing them.");
                bool funds = hiringBalance >= old.wageDue;
                Change(payBeforeReplacement, WageButton(old), ZooIcon.Coin, funds ? Honey : Mist, funds ? Ink : Faded, funds);
                return;
            }
            bool ready = chosenKeeper != null;
            selectionHint.text = herd.Data.recruitmentPen == ZooStore.JanitorPosting ?
                Word("근무 중 길에 버려진 쓰레기를 치워요. 사육사 업무는 맡지 않아요.", "Cleans litter during shifts. Cannot tend animals or eggs.") :
                ready ?
                Word($"관리 +{chosenKeeper.Points}점  ·  " + (chosenKeeper.HasRelief ? "24시간 교대 돌봄" : "12시간 근무 후 12시간 휴식"),
                     $"+{chosenKeeper.Points} pts  ·  " + (chosenKeeper.HasRelief ? "24-hour coverage" : "12 h on, 12 h off")) :
                Word("전문 분야가 맞으면 돌봄 주기가 20% 짧아져요", "Matching specialties shorten care intervals by 20%");
            bool enough = ready && hiringBalance >= chosenKeeper.DailyWage;
            string label = !ready ? Word("후보 1명을 선택하세요","Choose one candidate") :
                !enough ? Word($"오늘 일당  ·  {chosenKeeper.DailyWage - hiringBalance:N0} G 부족",
                    $"Today's wage  ·  Need {chosenKeeper.DailyWage - hiringBalance:N0} G more") :
                (old == null ? Word($"{chosenKeeper.name} 고용하기",$"Hire {chosenKeeper.name}") :
                    Word($"{old.name} → {chosenKeeper.name} 교체",$"Replace {old.name} with {chosenKeeper.name}")) +
                $"  ·  {chosenKeeper.DailyWage:N0} G";
            Change(hireAction,label,ready && !enough ? ZooIcon.Lock : ZooIcon.Check,
                enough ? Emerald : Mist,enough ? Color.white : Forest,enough);
        }

        void AskRefresh()
        {
            var batch = shownApplicants;
            bool funds = herd.Data.diamonds >= ZooStore.RefreshGems;
            ConfirmRecruitment(Word("후보 새로고침","Refresh candidates"),
                Word($"다이아 {ZooStore.RefreshGems}개로 새 후보 3명 모집",$"Find 3 new candidates for {ZooStore.RefreshGems} gems"),
                funds ? Word("현재 후보는 사라지고 오늘 모집 횟수는 유지돼요","Replaces this list without using a daily opening.") :
                    Word("다이아가 부족해요. 기존 후보는 유지돼요","Not enough gems. Your list will stay the same."),
                Word("새로고침","Refresh"), () =>
                {
                    if (!herd.Store.RefreshRecruitment(batch)) { RecruitmentError(); return; }
                    chosenKeeper = null;
                    ShowCandidates();
                }, funds);
        }

        void HireSelected()
        {
            var candidate = chosenKeeper;
            if (candidate == null) return;
            var old = herd.Data.KeeperFor(herd.Data.recruitmentPen);
            void Hire()
            {
                if (old?.Unpaid == true || herd.Data.Gold < candidate.DailyWage)
                {
                    if (reviewingRecruitment) ShowCandidates();
                    else RefreshHiringPrice();
                    return;
                }
                if (!herd.Store.HireCandidate(candidate)) { RecruitmentError(); return; }
                waitingIndex = 0;
                if (!string.IsNullOrEmpty(candidate.habitatId)) activePen = herd.Pen(candidate.habitatId);
                var layout = herd.Data.OfficeLayout();
                if (InOffice)
                {
                    savedOffice = layout;
                    officeFocus = null;
                    CloseOfficeAssignments();
                }
                HideRecruitment();
                if (old != null)
                    Notify(Word($"{candidate.name} 사육사가 기존 업무석을 이어받았어요", $"{candidate.name} inherited the previous desk."));
                else
                    Notify(Word($"{candidate.name} 고용 완료   ·   업무석은 보관함에 있어요", $"{candidate.name} hired   ·   PC desk in storage"));
            }
            if (old == null) { Hire(); return; }
            ConfirmRecruitment(Word("담당 사육사 교체", "Replace keeper"),
                $"{old.name} ({KeeperGrade(old.grade)}) → {candidate.name} ({KeeperGrade(candidate.grade)})",
                Word("기존 사육사는 퇴사하고 새 사육사가 근무를 이어받아요", "The current keeper leaves. The new keeper takes over the shift."),
                Word($"교체  ·  {candidate.DailyWage:N0} G", $"Replace  ·  {candidate.DailyWage:N0} G"),Hire);
        }
    }
}
