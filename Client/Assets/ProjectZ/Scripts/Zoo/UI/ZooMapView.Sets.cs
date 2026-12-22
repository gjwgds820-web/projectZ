using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text setLedger;

        void OpenSets()
        {
            if (!herd.IsOpen(activePen) || herd.Count(activePen) == 0)
                activePen = herd.Pens.FirstOrDefault(p => herd.IsOpen(p) && herd.Count(p) > 0)
                    ?? herd.Pens.First(herd.IsOpen);
            Visit(Page.Sets);
        }

        void BuildSetCard()
        {
            var open = herd.Pens.Where(herd.IsOpen).ToList();
            var rules = ZooSetRules.Current;
            var effect = herd.Data.SetsAt(PenId);
            var key = herd.SpeciesKey(activePen);
            directory = At(card, "Animal sets", Mid, 0, 0, 374, 436);
            setLedger = Copy(directory, "", -28, 192, 264, 26, 16, Emerald);
            Copy(directory, Word("관람 세트 효과", "Viewing bonuses"), -28, 156, 267, 43, 28, Ink);
            var close = Panel(directory, "Close", Mid, 139, 170, 48, 48, Mist, 24);
            Glyph(close, ZooIcon.Cross, 0, 0, 23, Forest);
            Action(close, CloseJournal);

            void Row(bool local, int count, float y)
            {
                bool ticket = count >= rules.ticketThreshold;
                bool feed = count >= rules.feedThreshold;
                var row = Panel(directory, local ? "Herd" : "Diversity", Mid, 0, y, 334, 101,
                    ticket ? new Color32(213,237,206,255) : Mist, 20, true);
                var badge = Panel(row, "Medallion", Mid, -132, 21, 47, 47, Cream, 24, true);
                if (local && key != null) ZooPortraits.Set(Picture(badge, 0, 0, 41), key);
                else Glyph(badge, local ? ZooIcon.Paw : ZooIcon.Map, 0, 0, 32, Emerald);
                string label = local ? PenName + "  ·  " + (key == null ? Word("같은 동물", "One species") : SpeciesName(key))
                    : Word("동물원 전체  ·  다른 동물", "Zoo  ·  Different species");
                Copy(row, label, -7, 22, 187, 34, 18, Ink);
                Copy(row, local ? Word($"{count}마리", count.ToString()) : Word($"{count}종", count.ToString()),
                    119, 22, 62, 34, 19, Emerald, TextAnchor.MiddleRight);

                void Tier(bool active, float x, int required, string caption)
                {
                    var pill = Panel(row, "Tier " + required, Mid, x, -21, 151, 37, active ? Emerald : Cream, 13, true);
                    Color ink = active ? Color.white : Forest;
                    Glyph(pill, active ? ZooIcon.Check : ZooIcon.Lock, -62, 0, 16, ink);
                    string unit = ko ? local ? "마리" : "종" : "";
                    var text = Copy(pill, $"{required}{unit} {caption}", 10, 0, 126, 29, 16, ink, TextAnchor.MiddleCenter);
                    text.horizontalOverflow = HorizontalWrapMode.Wrap;
                    text.resizeTextMinSize = 12;
                }
                Tier(ticket, -80, rules.ticketThreshold, Word("입장", "Entry") + $" +{rules.ticketPercent}%");
                Tier(feed, 80, rules.feedThreshold, Word("먹이", "Feed") + $" +{rules.feedChancePoints}%p");
            }
            Row(true, effect.Group, 80);
            Row(false, effect.Diversity, -29);
            int lowest = 100, highest = 0;
            foreach (var a in herd.Data.animals)
            {
                if (a.habitatId != PenId) continue;
                int chance = ZooFeedPass.ChanceFor(a.rarity, effect);
                lowest = Mathf.Min(lowest, chance);
                highest = Mathf.Max(highest, chance);
            }
            string range = lowest == highest ? $"{highest}%" : $"{lowest}~{highest}%";
            string detail = effect.Group == 0 ? Word("동물을 배치하면 관람을 시작해요", "Place an animal to open this exhibit") :
                herd.Data.Management(herd.Store.Now).FeedLimit == 0 ?
                    Word("먹이 구매는 동물원 Lv.2부터 시작해요", "Feed sales unlock at zoo Lv.2") :
                    Word($"입장료 +{effect.ExtraTicketPercent}%  ·  먹이 구매 확률 {range}",
                        $"Entry +{effect.ExtraTicketPercent}%  ·  Feed chance {range}");
            Copy(directory, detail, 0, -95, 334, 24, 17, Forest, TextAnchor.MiddleCenter);
            Copy(directory, Word("관람 시 손님마다 세트별로 한 번씩 추가 정산", "One ticket bonus per guest per set on viewing"),
                0, -118, 334, 22, 15, Forest, TextAnchor.MiddleCenter);
            ButtonAt(directory, "Habitats", Word("사육장 목록", "Habitats"), ZooIcon.Leaf, -85, -163, 158, 56,
                Mist, Forest, () => Visit(Page.Regions), 19);
            var next = ButtonAt(directory, "Next exhibit", Word("다음 사육장", "Next habitat"), ZooIcon.Arrow, 85,
                -163, 158, 56, Emerald, Color.white, () =>
                {
                    activePen = open[(open.IndexOf(activePen) + 1) % open.Count];
                    Visit(Page.Sets);
                }, 19);
            next.transform.parent.GetComponent<Button>().interactable = open.Count > 1;
        }

        void UpdateSetLedger()
        {
            long gold = herd.Data.visits.setRevenue;
            setLedger.text = Word($"세트 추가 수입   +{gold:N0} G", $"Bonus income   +{gold:N0} G");
        }
    }
}
