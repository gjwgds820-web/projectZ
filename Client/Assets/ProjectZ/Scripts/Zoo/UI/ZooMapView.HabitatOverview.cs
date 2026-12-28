using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        bool PenOverview => page == Page.Pen && !GuidingCare;
        Text habitatSales, habitatRevenue;

        // Reuse the journal's header, placement and renovation controls. Build
        // the roster only on entry so clock updates never reset its scroll.
        void BuildHabitatOverview()
        {
            directory = At(journalBody, "Habitat overview", Mid, 0, 0, 334, 254);
            var income = Panel(directory, "Habitat income", Mid, 0, 103, 334, 67, Forest, 20, true);
            Glyph(income, ZooIcon.Carrot, -140, 13, 25, Honey);
            habitatSales = Copy(income, "", -53, 14, 139, 30, 18, Cream);
            habitatRevenue = Copy(income, "", 87, 14, 126, 30, 21, Honey, TextAnchor.MiddleRight);
            string id = PenId;
            var residents = herd.Data.animals.Where(a => a.habitatId == id).ToArray();
            int extra = residents.Sum(a => ZooOperatingRules.Current.Extra(a.rarity));
            Copy(income, Word($"입장권 가격 기여   1인당 +{extra:N0} G", $"Ticket contribution   +{extra:N0} G per visitor"),
                0, -15, 300, 27, 17, Mint);
            if (residents.Length == 0)
            {
                int matches = Compatible(activePen).Length;
                Glyph(directory, ZooIcon.Leaf, 0, 18, 51, Emerald);
                Copy(directory, Word("아직 배치한 동물이 없어요", "No residents yet"),
                    0, -34, 322, 38, 22, Ink, TextAnchor.MiddleCenter);
                Copy(directory, matches > 0 ? Word($"배치 가능한 동물  {matches}마리", $"{matches} compatible animals") :
                    Word("배치 가능한 보유 동물이 없어요", "No matching animals in your zoo"),
                    0, -71, 322, 35, 17, Faded, TextAnchor.MiddleCenter);
                return;
            }
            const int pitch = 61, visible = pitch * 3;
            var area = At(directory, "Residents", Mid, 0, -30, 336, visible);
            area.gameObject.AddComponent<Image>().color = Color.clear;
            area.gameObject.AddComponent<RectMask2D>();
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = area;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = pitch;
            var top = new Vector2(.5f, 1);
            var rows = scroll.content = At(area, "Resident list", top, 0, 0, 334, Mathf.Max(visible, residents.Length * pitch));
            rows.pivot = top;
            for (int i = 0; i < residents.Length; ++i)
            {
                var animal = residents[i];
                var row = Panel(rows, "Resident " + i, top, 0, -30 - pitch*i, 332, 55, Mist, 17, true);
                row.GetComponent<ZooPlate>().raycastTarget = true;
                var frame = Panel(row,"Grade",Mid,-136,0,47,47,ZooGrades.ColorFor(animal.rarity),24,true);
                Panel(frame, "Portrait", Mid, 0, 0, 41, 41, Cream, 21, true);
                DrawPortrait(Picture(frame, 0, 0, 40), animal);
                var label = Copy(row, NameOf(animal), -22, 12, 163, 26, 19, Ink);
                label.resizeTextMinSize = 11;
                ZooPortraits.ShowSex(label, animal.Female);
                Copy(row, "#" + animal.id.Substring(0, 6).ToUpperInvariant(), 97, 12, 78, 24, 15, Faded, TextAnchor.MiddleRight);
                var status = Copy(row, "", 14, -12, 236, 25, 16, Forest);
                status.resizeTextMinSize = 12;
                careRows.Add((animal, status));
                Glyph(row, ZooIcon.Arrow, 147, 0, 16, Emerald);
                Action(row, () =>
                {
                    if (PenOverview && PenId == id && animal.habitatId == id && herd.Data.animals.Contains(animal))
                        SelectAnimal(animal);
                });
            }
        }

        void UpdateHabitatOverview(ZooCare care, long now)
        {
            int count = careRows.Count, limit = activePen.Region.capacity;
            int bonus = herd.Data.SetsAt(PenId).ExtraTicketPercent;
            string species = count > 0 ? SpeciesName(careRows[0].animal.prefabKey) + "   " : "";
            subheading.text = species + Word($"배치 {count} / {limit}마리", $"Residents {count} / {limit}") +
                (bonus > 0 ? Word($"   세트 +{bonus}%", $"   Set +{bonus}%") : "");
            ZooPortraits.ShowSex(heading, null);
            heading.text = PenName + "  ·  " + DesignName(care.exhibitUpgrades);
            habitatSales.text = Word($"누적 먹이 판매 {care.feedOrders:N0}회", $"Feed sold  {care.feedOrders:N0}");
            habitatRevenue.text = $"{care.feedRevenue:N0} G";
            foreach (var (animal, status) in careRows)
            {
                bool sick = animal.Sick(herd.Data.visits.playSeconds);
                int full = animal.Fullness(now);
                string condition = sick ? Word("아픔", "Sick") : animal.Hungry(now) ? Word("배고픔", "Hungry") :
                    Word($"친밀도 {animal.affection}", $"Bond {animal.affection}");
                status.text = Grade(animal.rarity) + Word($"  ·  포만감 {full}%  ·  ", $"  ·  Full {full}%  ·  ") + condition;
                status.color = sick || animal.Hungry(now) ? Danger : Forest;
            }
        }
    }
}
