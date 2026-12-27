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
        Text hireAction, selectionHint;
        readonly Image[] candidateFrames = new Image[3];
        readonly RectTransform[] candidateTicks = new RectTransform[3];
        bool reviewingRecruitment;

        void RefreshRecruitmentOwner()
        {
            if (InOffice) RefreshTeam();
            else UpdateLifeUI();
        }

        void BeginHire()
        {
            if (hiringShade) return;
            chosenKeeper = null;
            var store = herd.Store;
            int room = herd.Data.RecruitingRoom(herd.Data.applicants.Count > 0 ?
                herd.Data.recruitmentPen : KeeperPen.Region.habitatId);
            if (!herd.Data.BedroomReady(room))
            {
                PrepareBedroom(room);
                return;
            }
            if (herd.Data.applicants.Count > 0)
            {
                activePen = herd.Pen(herd.Data.recruitmentPen);
                ShowCandidates();
                return;
            }
            var region = KeeperPen.Region;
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
                if (!store.OpenRecruitment(region.habitatId, draw)) { RecruitmentError(); return; }
                ShowCandidates();
            }
            if (draw == 0) { Open(); return; }
            bool funds = draw == 1 ? herd.Data.Gold >= ZooStore.RecruitGold : herd.Data.diamonds >= ZooStore.RecruitGems;
            ConfirmRecruitment(Word("사육사 추가 모집", "Find more keepers"),
                Word($"오늘 추가 모집 {draw} / 3회  ·  {RecruitmentPrice(draw)}",
                     $"Extra search {draw} / 3  ·  {RecruitmentPrice(draw)}"),
                funds ? Word("후보 3명을 확인하면 고용하지 않아도 비용이 들어요", "Opening the list costs currency even if you skip hiring.") :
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
            RecruitmentPanel(734,600,false);
            var region = herd.Pen(data.recruitmentPen).Region;
            var previous = data.KeeperFor(data.recruitmentPen);
            int level = data.recruitmentLevel;
            string pen = RegionName(region);
            var top = previous == null ? Word("사육사 채용", "Hire a keeper") : Word("사육사 교체", "Replace a keeper");
            Copy(hiringPanel, top, -205, 250, 252, 52, 32, Ink);
            var purse = Panel(hiringPanel,"Gems",Mid,185,252,159,43,Forest,21,true);
            Glyph(purse,ZooIcon.Diamond,-54,0,28,Color.white);
            Copy(purse,$"{data.diamonds:N0}",15,0,105,34,21,Cream,TextAnchor.MiddleCenter);
            int chief = ZooKeeper.ChiefChance(level), skilled = ZooKeeper.SkilledChance(level);
            Copy(hiringPanel,Word($"{pen} 담당  ·  동물원 Lv.{level}",$"{pen}  ·  Zoo Lv.{level}"),-198,203,266,33,19,Forest);
            Copy(hiringPanel,Word($"신입 {100-skilled-chief}%   숙련 {skilled}%   수석 {chief}%",
                $"Junior {100-skilled-chief}%   Skilled {skilled}%   Chief {chief}%"),130,203,400,33,18,Forest,TextAnchor.MiddleRight);
            for (int i = 0; i < shownApplicants.Count; ++i)
            {
                int slot = i;
                var candidate = shownApplicants[i];
                bool match = region.environment == candidate.specialty;
                Color rank = candidate.grade == 3 ? Honey : candidate.grade == 2 ? new Color32(181,226,234,255) : Mist;
                var tile = Panel(hiringPanel,"Candidate "+i,Mid,(i-1)*225,35,213,282,Mist,23);
                Action(tile, () => SelectApplicant(slot));
                candidateFrames[i] = tile.GetComponent<Image>();
                var inner = Panel(tile,"Profile",Mid,0,0,205,274,new Color32(255,255,250,255),20,true);
                var badge = Panel(inner,"Rank",Mid,0,111,99,36,rank,18,true);
                Copy(badge,KeeperGrade(candidate.grade),0,0,93,30,19,Ink,TextAnchor.MiddleCenter);
                var face = At(inner,"Portrait",Mid,0,40,97,97).gameObject.AddComponent<ZooKeeperPortrait>();
                face.Set(candidate.female,candidate.style,candidate.grade);
                Copy(inner,$"{candidate.name} ({KeeperGender(candidate)})",0,-29,193,35,24,Ink,TextAnchor.MiddleCenter);
                var field = KeeperField(candidate.specialty);
                Copy(inner,Word($"{field} 전문",field+" specialist"),0,-63,190,30,19,match ? Emerald : Forest,TextAnchor.MiddleCenter);
                Copy(inner,KeeperTasks(candidate.grade),0,-94,195,26,17,Ink,TextAnchor.MiddleCenter);
                int mins = candidate.MinutesIn(region.environment, herd.Data.CareMinutesSaved);
                string cycle = Word($"{mins}분 주기",$"Every {mins} min");
                if (match) cycle += Word("  ·  특기 적용","  ·  Match");
                Copy(inner,cycle,0,-119,192,25,16,match ? Emerald : Faded,TextAnchor.MiddleCenter);
                var tick = candidateTicks[i] = Panel(inner,"Selected",Mid,76,109,36,36,Emerald,18,true);
                Glyph(tick,ZooIcon.Check,0,0,23,Color.white);
            }
            selectionHint = Copy(hiringPanel,"",0,-137,668,36,19,Forest,TextAnchor.MiddleCenter);
            hireAction = ButtonAt(hiringPanel,"Hire selected","",ZooIcon.Check,0,-193,414,62,Emerald,Color.white,HireSelected,22);
            ButtonAt(hiringPanel,"Refresh candidates",Word($"새로고침  ·  다이아 {ZooStore.RefreshGems}개",
                $"Refresh  ·  {ZooStore.RefreshGems} gems"),ZooIcon.Diamond,0,-259,302,47,Mist,Forest,AskRefresh,19);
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
            var old = herd.Data.KeeperFor(herd.Data.recruitmentPen);
            bool ready = chosenKeeper != null;
            selectionHint.text = ready ?
                Word($"관리 +{chosenKeeper.Points}점  ·  " + (chosenKeeper.HasRelief ? "24시간 교대 돌봄" : "12시간 근무 후 12시간 휴식"),
                     $"+{chosenKeeper.Points} pts  ·  " + (chosenKeeper.HasRelief ? "24-hour coverage" : "12 h on, 12 h off")) :
                Word("전문 분야가 맞으면 돌봄 주기가 20% 짧아져요", "Matching specialties shorten care intervals by 20%");
            string label = !ready ? Word("후보 1명을 선택하세요","Choose one candidate") :
                old == null ? Word($"{chosenKeeper.name} 고용하기",$"Hire {chosenKeeper.name}") :
                Word($"{old.name} → {chosenKeeper.name} 교체",$"Replace {old.name} with {chosenKeeper.name}");
            Change(hireAction,label,ZooIcon.Check,ready ? Emerald : Mist,ready ? Color.white : Forest,ready);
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
                if (!herd.Store.HireCandidate(candidate)) { RecruitmentError(); return; }
                waitingIndex = 0;
                activePen = herd.Pen(candidate.habitatId);
                var layout = herd.Data.OfficeLayout();
                if (InOffice)
                {
                    savedOffice = layout;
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
                Word("교체 확정", "Replace"),Hire);
        }
    }
}
