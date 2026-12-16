using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        ZooExhibits exhibits;
        Text renovateAction;
        ZooPen renovating;
        int originalLevel, previewLevel;
        bool PreviewingNext => previewLevel == originalLevel + 1;
        RectTransform stages, crew, crewFill, actionTrack, actionFill;
        Text crewName, crewTime;
        readonly Text[] stageLabels = new Text[ZooCare.MaxUpgrades + 1];
        bool completionRetry;
        string completedExhibit;

        string DesignName(int upgrades) => upgrades == 0 ? Word("기본", "Basic") :
            Word($"업그레이드 {upgrades}", $"Upgrade {upgrades}");

        void CreateRenovationUI()
        {
            renovateAction = ButtonAt(card, "Upgrade habitat", "", ZooIcon.Upgrade, 0, -202, 330, 52,
                Honey, Ink, BeginRenovation, 19);
            actionTrack = Panel(renovateAction.transform.parent, "Work progress", Mid, 0, -17, 284, 6,
                new Color32(194, 211, 190, 255), 3, true);
            actionFill = WorkFill(actionTrack, Emerald);

            stages = At(journalBody, "Exhibit stages", Mid, 0, -91, 330, 48);
            for (int i = 0; i < stageLabels.Length; i++)
            {
                var step = Panel(stages, "Design " + i, Mid, (i - 1)*113, 0, 105, 44, Mist, 14, true);
                int level = i + 1;
                step.GetComponent<Image>().raycastTarget = true;
                Action(step, () => SelectDesign(level));
                stageLabels[i] = Copy(step, DesignName(i), 0, 0, 100, 30, 16, Ink, TextAnchor.MiddleCenter);
            }
            crew = Panel(lifeUI, "Work in progress", TL, 0, 0, 345, 62, Forest, 22);
            Glyph(crew, ZooIcon.Clock, -143, 1, 32, Honey);
            crewName = Copy(crew, "", -45, 7, 152, 30, 20, Cream);
            crewTime = Copy(crew, "", 78, 7, 86, 30, 21, Honey, TextAnchor.MiddleRight);
            Glyph(crew, ZooIcon.Arrow, 144, 0, 19, Mint);
            var track = Panel(crew, "Work progress", Mid, 0, -14, 242, 7, new Color32(75, 128, 105, 255), 4, true);
            crewFill = WorkFill(track, Honey);
            Action(crew, () =>
            {
                if (herd.Data.HasRenovation) ShowPen(herd.Pen(herd.Data.renovationHabitat));
            });

            static RectTransform WorkFill(RectTransform parent, Color color)
            {
                var bar = Panel(parent, "Fill", new Vector2(0,.5f), 0, 0, 0, parent.sizeDelta.y, color, 4, true);
                bar.pivot = new Vector2(0,.5f);
                return bar;
            }
        }

        void LayoutRenovation()
        {
            crew.localScale = wallet.localScale;
            float scale = crew.localScale.x;
            crew.anchoredPosition = new Vector2(20 + scale * 172.5f, -52 - 141 * scale);
        }

        void RefreshRenovation(bool home, long now)
        {
            bool compare = page == Page.Renovate;
            if (stages.gameObject.activeSelf != compare)
            {
                stages.gameObject.SetActive(compare);
                // Only the comparison view needs room for the three stages.
                float shift = compare ? 62 : 0;
                ((RectTransform)firstAction.transform.parent).anchoredPosition = new Vector2(-85, -94 - shift);
                ((RectTransform)secondAction.transform.parent).anchoredPosition = new Vector2(85, -94 - shift);
                ((RectTransform)primary.transform.parent).anchoredPosition = new Vector2(0, -164 - shift);
            }
            var data = herd.Data;
            crew.gameObject.SetActive(home && data.HasRenovation);
            if (!crew.gameObject.activeSelf) return;
            crewName.text = ConstructionLabel();
            crewTime.text = ClockText(data.RenovationRemaining(now));
            SetWorkProgress(crewFill, now);
        }

        void SetWorkProgress(RectTransform bar, long now)
        {
            var data = herd.Data;
            float duration = data.renovationUntil - data.renovationStarted;
            float fraction = Mathf.Clamp01(1 - data.RenovationRemaining(now) / duration);
            float width = ((RectTransform)bar.parent).sizeDelta.x;
            bar.sizeDelta = new Vector2(width * fraction, bar.sizeDelta.y);
        }

        string ConstructionLabel() =>
            RegionName(herd.Pen(herd.Data.renovationHabitat).Region) + Word(" 공사 중", " upgrade");
        string CrewStatus(long now) => ConstructionLabel() + "   ·   " + ClockText(herd.Data.RenovationRemaining(now));

        void RenovationAction(ZooCare care, long now)
        {
            bool max = care.RenovationCost == 0;
            bool busy = !max && herd.Data.HasRenovation;
            actionTrack.gameObject.SetActive(busy);
            renovateAction.rectTransform.anchoredPosition = new Vector2(17, busy ? 5 : 1);
            if (busy)
            {
                bool here = PenId == herd.Data.renovationHabitat;
                string label = here ? Word("업그레이드 중", "Upgrading") + "   ·   " +
                    ClockText(herd.Data.RenovationRemaining(now)) : CrewStatus(now);
                Change(renovateAction, label, here ? ZooIcon.Clock : ZooIcon.Lock, Pale, Ink, false);
                SetWorkProgress(actionFill, now);
            }
            else if (max)
                Change(renovateAction, Word("최고 단계 완료", "Fully upgraded"), ZooIcon.Check, Mist, Forest, false);
            else
                Change(renovateAction, Word("업그레이드", "Upgrade") + $"   ·   {care.RenovationCost} G",
                    ZooIcon.Upgrade, Honey, Ink);
        }

        void TickRenovation(long now)
        {
            if (!herd.Data.HasRenovation || herd.Data.RenovationRemaining(now) > 0) return;
            if (!herd.Store.CompleteRenovation(out var id))
            {
                if (!completionRetry) Notify(SaveError);
                completionRetry = true;
                return;
            }
            completionRetry = false;
            if (id == null) return;
            exhibits.Refresh(herd.Pen(id));
            completedExhibit = id;
        }

        void AnnounceRenovation(string id)
        {
            string name = RegionName(herd.Pen(id).Region);
            string design = DesignName(herd.Data.Care(id).exhibitUpgrades);
            Notify(Word($"{name} 사육장  {design} 완료!", $"{name}  ·  {design} complete!"));
        }

        void BeginRenovation()
        {
            if (page != Page.Pen || !herd.IsOpen(activePen) || herd.Data.HasRenovation) return;
            var care = herd.Data.Care(PenId);
            if (care.RenovationCost == 0) return;
            originalLevel = care.ExhibitLevel;
            renovating = activePen;
            previewLevel = originalLevel + 1;
            exhibits.Refresh(renovating, previewLevel);
            Visit(Page.Renovate);
        }

        void CompareRenovation() => SelectDesign(PreviewingNext ? originalLevel : originalLevel + 1);

        void SelectDesign(int level)
        {
            if (page != Page.Renovate || renovating == null || level == previewLevel) return;
            previewLevel = level;
            exhibits.Refresh(renovating, level);
            UpdateLifeUI();
        }

        void EndRenovation()
        {
            if (renovating == null) return;
            exhibits.Refresh(renovating);
            renovating = null;
        }

        void ConfirmRenovation()
        {
            if (page != Page.Renovate || renovating != activePen || !PreviewingNext) return;
            var care = herd.Data.Care(PenId);
            if (herd.Data.HasRenovation || originalLevel != care.ExhibitLevel || care.RenovationCost == 0)
            {
                Visit(Page.Pen);
                return;
            }
            if (herd.Data.Gold < care.RenovationCost)
            {
                Notify(Word("골드가 부족해요", "Not enough gold"));
                return;
            }
            if (!herd.Renovate(renovating, originalLevel))
            {
                Visit(Page.Pen);
                Notify(SaveError);
                return;
            }
            Visit(Page.Pen);
            Notify(Word($"{PenName} 공사를 시작했어요", $"Work started at {PenName}"));
        }

        void RenovationCard(ZooCare care)
        {
            int shown = previewLevel - 1;
            for (int i = 0; i < stageLabels.Length; i++)
            {
                var label = stageLabels[i];
                label.transform.parent.GetComponent<Image>().color = i == shown ? Emerald : i <= care.exhibitUpgrades ? Mist : Pale;
                label.color = i == shown ? Color.white : i <= care.exhibitUpgrades ? Forest : Faded;
            }
            string feature = shown switch
            {
                0 => Word("기본 관람창", "Viewing windows"),
                1 => Word("통유리 관람창", "Panoramic glass"),
                _ => Word("테마 전망 데크", "Lookout deck")
            };
            string description = shown switch
            {
                0 => Word("석재 발판과 순환로", "Stone pads & loop"),
                1 => Word("목재 데크와 꽃 화단", "Wood decks & flowers"),
                _ => Word("차양과 관람용 망원경", "Canopies & scope")
            };
            int cost = care.RenovationCost;
            long gold = herd.Data.Gold;
            bool affordable = gold >= cost;
            int minutes = care.RenovationSeconds / 60;
            string mode = previewLevel == originalLevel ? Word("현재 모습", "CURRENT DESIGN") :
                previewLevel < originalLevel ? Word("이전 모습", "PREVIOUS DESIGN") : Word("완성 모습 미리보기", "DESIGN PREVIEW");
            string duration = Word($"공사 {minutes}분  ·  1곳씩  ·  관리 +{ZooManagement.PerUpgrade}점",
                $"{minutes} min   ·   One at a time   ·   +{ZooManagement.PerUpgrade} pts");
            string balance = affordable ? Word($"공사 시작 후 잔액   {gold-cost:N0} G", $"Balance after payment   {gold-cost:N0} G") :
                Word($"{cost-gold:N0} G 더 필요해요", $"{cost-gold:N0} G more needed");
            string next = DesignName(care.exhibitUpgrades + 1);
            bool locked = previewLevel > originalLevel + 1;
            if (!PreviewingNext)
            {
                duration = locked ? Word($"{next}부터 완료해 주세요", $"Complete {next} first") :
                    Word($"다음 단계   ·   {next}", $"Next   ·   {next}");
                balance = Word("아래 단계를 눌러 모습을 비교해 보세요", "Tap a stage to compare designs");
            }
            Summary(PenName + "   ·   " + mode, DesignName(shown), feature, description, duration, balance, ZooIcon.Leaf);
            Change(firstAction, PreviewingNext ? Word("현재 모습", "See current") : Word("다음 단계", "Next stage"),
                ZooIcon.Focus, Mist, Forest);
            Change(secondAction, Word("돌아가기", "Back"), ZooIcon.Arrow, Mist, Forest);
            bool ready = affordable && PreviewingNext;
            string caption = locked ? Word($"{next} 필요", $"Requires {next}") :
                Word($"공사 시작   ·   {cost} G", $"Start work   ·   {cost} G");
            Change(primary, caption, locked || !affordable ? ZooIcon.Lock : ZooIcon.Upgrade,
                ready ? Emerald : Mist, ready ? Color.white : Faded, ready);
        }
    }
}
