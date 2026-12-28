using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform directory, choiceBar;
        readonly List<(ZooAnimal animal, Text status)> careRows = new();

        string ResidentStatus(ZooAnimal animal, long now) =>
            animal.Hungry(now) ? Word("배고픔  ·  먹이 필요", "Hungry  ·  Feed now") :
            animal.CareRemaining(now) > 0 ? Word("배치 중  ·  돌봄 완료", "Here  ·  Care complete") :
            Word("배치 중  ·  돌보기", "Here  ·  Care");

        void RefreshCareRows(long now)
        {
            foreach (var row in careRows)
                row.status.text = Grade(row.animal.rarity) + "  ·  " + ResidentStatus(row.animal, now);
        }

        readonly List<(ZooPen pen, RectTransform pin, RectTransform stem)> choices = new();
        readonly List<Vector2> choicePositions = new();

        void RefreshDirectory()
        {
            if (directory) { directory.gameObject.SetActive(false); Destroy(directory.gameObject); }
            if (choiceBar) { choiceBar.gameObject.SetActive(false); Destroy(choiceBar.gameObject); }
            foreach (var choice in choices)
            {
                choice.pin.gameObject.SetActive(false);
                Destroy(choice.pin.gameObject);
            }
            choices.Clear();
            careRows.Clear();
            title.transform.parent.gameObject.SetActive(!PenOverview);
            prompt.gameObject.SetActive(!PenOverview);
            hint.gameObject.SetActive(!PenOverview);
            bool animals = page == Page.Roster;
            journalBody.gameObject.SetActive(!animals && page != Page.Regions && page != Page.Sets);
            if (PenOverview) { BuildHabitatOverview(); return; }
            if (page == Page.Sets) { BuildSetCard(); return; }
            if (page == Page.ChoosePen) { BuildChoices(); return; }
            if (!animals && page != Page.Regions) return;

            directory = At(card, "Directory", Mid, 0, 0, 374, 436);
            var pens = herd.Pens.Where(herd.IsOpen).ToArray();
            long now = herd.Store.Now;
            var matches = animals ? Compatible(activePen).OrderByDescending(a => a.habitatId == PenId)
                .ThenBy(a => a.Exhibited).ToArray() : null;
            int count = animals ? matches.Length : pens.Length;
            string tenant = animals ? herd.SpeciesKey(activePen) : null;
            Copy(directory, animals ? PenName + (tenant == null ? Word("  ·  한 종류만 배치", "  ·  One species") :
                Word($"  ·  {SpeciesName(tenant)} 전용", $"  ·  {SpeciesName(tenant)} only")) : Word("동물원 관리", "YOUR ZOO"),
                -28, 192, 258, 26, 16, Emerald);
            Copy(directory, animals ? Word($"배치 가능 동물  {count}", $"Compatible animals  {count}") :
                Word($"사육장  {count}곳", $"Habitats  {count}"), -28, 157, 260, 43, 27, Ink);
            var close = Panel(directory, "Close", Mid, 139, 170, 48, 48, Mist, 24);
            Glyph(close, ZooIcon.Cross, 0, 0, 23, Forest);
            Action(close, CloseJournal);

            var area = At(directory, "Slots", Mid, 0, 2, 336, 248);
            area.gameObject.AddComponent<Image>().color = Color.clear;
            area.gameObject.AddComponent<RectMask2D>();
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = area;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var top = new Vector2(.5f, 1);
            int height = Mathf.Max(248, count * 82);
            var rows = scroll.content = At(area, "Entries", top, 0, 0, 334, height);
            rows.pivot = top;
            if (count == 0)
            {
                Glyph(rows, ZooIcon.Paw, 0, 40, 52, Emerald);
                Copy(rows, Word("배치 가능한 보유 동물이 없어요", "No matching animals in your zoo"),
                    0, -21, 314, 62, 20, Faded, TextAnchor.MiddleCenter);
            }
            for (int i = 0; i < count; ++i)
            {
                var row = Panel(rows, "Entry " + i, Mid, 0, height * .5f - 41 - 82 * i, 326, 73, Mist, 20);
                var icon = Picture(row, -122, 0, 62);
                string line, status;
                if (animals)
                {
                    var a = matches[i];
                    DrawPortrait(icon, a);
                    line = NameOf(a) + "  #" + a.id.Substring(0, 6).ToUpperInvariant();
                    status = a.habitatId == PenId ? ResidentStatus(a, now) :
                        a.Exhibited ? RegionName(Destination(a).Region) + Word("에서 이동", "  ·  Transfer") :
                        a.Sheltered ? Word("보호소  ·  배치하기", "Shelter  ·  Place") :
                        NeedsShelterPayment(a) ? Word("보호비 납부 후 배치", "Pay shelter fees first") : Word("배치하기", "Place here");
                    status = Grade(a.rarity) + "  ·  " + status;
                    Action(row, () => PickResident(a));
                }
                else
                {
                    var pen = pens[i];
                    var plot = Catalogue.First(item => item.Sku == PlotSku(pen));
                    Storefront.PlotArt(icon, plot, 74);
                    string key = herd.SpeciesKey(pen);
                    line = RegionName(pen.Region) + (key == null ? "" : "  ·  " + SpeciesName(key));
                    status = Word($"동물 {herd.Count(pen)} / {pen.Region.capacity}마리", $"Animals  {herd.Count(pen)} / {pen.Region.capacity}");
                    Action(row, () => ShowPen(pen));
                }
                var rowTitle = Copy(row, line, 16, 14, 207, 32, 20, Ink);
                rowTitle.resizeTextMinSize = 12;
                if (animals) ZooPortraits.ShowSex(rowTitle, matches[i].Female);
                var statusLabel = Copy(row, status, 16, -14, 207, 30, 17, Forest);
                statusLabel.resizeTextMinSize = 12;
                if (animals && matches[i].habitatId == PenId)
                    careRows.Add((matches[i], statusLabel));
                Glyph(row, ZooIcon.Arrow, 134, 0, 21, Emerald);
            }
            if (animals)
                ButtonAt(directory, "Back", Word("사육장으로 돌아가기", "Back to habitat"), ZooIcon.Leaf,
                    0, -163, 325, 58, Emerald, Color.white, () => ShowPen(activePen), 21);
            else
            {
                ButtonAt(directory, "Sets", Word("세트 효과", "Set bonuses"), ZooIcon.Star,
                    -85, -163, 158, 58, Honey, Ink, OpenSets, 19);
                ButtonAt(directory, "Land shop", Word("땅 상점", "Land shop"), ZooIcon.Shop,
                    85, -163, 158, 58, Emerald, Color.white, OpenLandMarket, 19);
            }
        }

        string SpeciesConflict(ZooPen pen)
        {
            string name = SpeciesName(herd.SpeciesKey(pen));
            return Word($"{name}만 함께 지낼 수 있어요", $"Only {name} can live here");
        }

        void PickResident(ZooAnimal animal)
        {
            var pen = activePen;
            if (!herd.Data.animals.Contains(animal)) { CloseJournal(); return; }
            if (NeedsShelterPayment(animal)) { OpenShelterBill(); return; }
            if (animal.habitatId != PenId && Availability(animal, pen) != ZooHerd.Reject.None)
            {
                Notify(!herd.AcceptsSpecies(animal, pen) ? SpeciesConflict(pen) :
                    Word("사육장에 빈자리가 없어요", "No available space in this habitat"));
                return;
            }
            if (animal.habitatId == pen.Region.habitatId) { SelectAnimal(animal); return; }
            SetCurrent(animal);
            StartPlacementIn(pen);
        }

        void ChooseDestination()
        {
            if (Current == null) return;
            if (NeedsShelterPayment(Current)) { OpenShelterBill(); return; }
            Overview();
            Visit(Page.ChoosePen);
        }

        void BuildChoices()
        {
            choiceBar = Panel(lifeUI, "Select habitat", Bottom, 0, 64, 613, 91, Ink, 29);
            var selected = Copy(choiceBar, AnimalName + "  ·  " + AnimalRef, -106, 18, 340, 32, 18, Mint);
            ZooPortraits.ShowSex(selected, Current.Female);
            bool other = false;
            foreach (var pen in herd.Pens)
            {
                if (!herd.IsOpen(pen) || !Current.allowed.Contains(pen.Region.environment)) continue;
                bool here = Current.habitatId == pen.Region.habitatId;
                var status = Availability(Current, pen);
                bool available = status == ZooHerd.Reject.None;
                other |= available && !here;
                var tag = RegionName(pen.Region) + (here ? Word(" · 현재", " · Here") :
                    status == ZooHerd.Reject.Species ? Word(" · 다른 종", " · Other") :
                    available ? $"   {herd.Count(pen)}/{pen.Region.capacity}" : Word(" · 만원", " · Full"));
                var pin = Label(tag, 134, 50, here ? Honey : available ? Emerald : Mist,
                    here ? Ink : available ? Color.white : Faded, () => PickPen(pen));
                pin.transform.parent.GetComponent<Button>().interactable = available;
                var box = (RectTransform)pin.transform.parent;
                var stem = Panel(box, "Pointer", Mid, 0, -25, 4, 17, here ? Honey : available ? Emerald : Mist, 2, true);
                stem.pivot = new Vector2(.5f, 1);
                choices.Add((pen, box, stem));
            }
            Copy(choiceBar, other ? Word("지도에서 사육장을 선택하세요", "Select a habitat on the map") :
                Word("같은 종 또는 빈 사육장이 필요해요", "Choose an empty or same-species pen"),
                -106, -15, 342, 39, 22, Cream);
            ButtonAt(choiceBar, "Plots", Word("땅 상점", "Plots"), ZooIcon.Shop, 124, 0, 125, 57, Honey, Ink,
                () => BrowseMarket(PlotSku(Destination(Current))), 18);
            ButtonAt(choiceBar, "Cancel", Word("취소", "Cancel"), ZooIcon.Cross, 241, 0, 96, 57, Mist, Ink,
                CancelAnimalPlacement, 18);
        }

        void PositionChoices(Rect area, float scale)
        {
            if (page != Page.ChoosePen) return;
            choicePositions.Clear();
            foreach (var (pen, pin, stem) in choices)
            {
                var world = pen.Region.transform.TransformPoint(pen.Centre);
                var point = view.WorldToScreenPoint(world);
                bool visible = point.z > 0 && area.Contains(point) && point.y > area.yMin + 110 * scale &&
                    point.y < area.yMax - 92 * scale;
                pin.gameObject.SetActive(visible);
                if (!visible) continue;
                var dest = (Vector2)point + Vector2.up * (57 * scale);
                float min = area.yMin + 151 * scale, max = area.yMax - 115 * scale;
                dest.x = Mathf.Clamp(dest.x, area.xMin + 70 * scale, area.xMax - 70 * scale);
                dest.y = Mathf.Clamp(dest.y, min, max);
                // Prefer the closest unobstructed row above or below the plot.
                float best = float.PositiveInfinity;
                Vector2 position = dest;
                for (int i = 0; i <= choices.Count * 2; ++i)
                {
                    float y = dest.y + ((i + 1) / 2) * (i % 2 == 1 ? -60 : 60) * scale;
                    if (y < min || y > max) continue;
                    bool free = true;
                    foreach (var used in choicePositions)
                        if (Mathf.Abs(used.x - dest.x) < 142 * scale && Mathf.Abs(used.y - y) < 59 * scale)
                        { free = false; break; }
                    float score = Mathf.Abs(y - point.y) + (Mathf.Abs(y - point.y) < 42 * scale ? 150 * scale : 0);
                    if (!free || score >= best) continue;
                    position = new Vector2(dest.x, y);
                    best = score;
                    if (i == 0) break;
                }
                choicePositions.Add(position);
                SetMapPin(pin, position);
                var delta = ((Vector2)point - position) / scale;
                stem.gameObject.SetActive(delta.magnitude > 29);
                stem.anchoredPosition = delta.normalized * 25;
                stem.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.down, delta));
                stem.sizeDelta = new Vector2(4, Mathf.Max(0, delta.magnitude - 25));
            }
        }

        void PickAt(Vector2 point)
        {
            if (!GroundCell(point, out var cell)) return;
            var region = placement.ItemAt(cell)?.habitat;
            if (region) PickPen(herd.Pen(region.habitatId));
        }

        void PickPen(ZooPen pen)
        {
            if (page != Page.ChoosePen || Current == null) return;
            if (NeedsShelterPayment(Current)) { OpenShelterBill(); return; }
            var status = Availability(Current, pen);
            if (status != ZooHerd.Reject.None)
            {
                Notify(status == ZooHerd.Reject.Species ? SpeciesConflict(pen) :
                    status == ZooHerd.Reject.Environment ? Word("이 동물과 맞지 않는 환경이에요", "Unsuitable environment") :
                    Word("사육장에 빈자리가 없어요", "No available space in this habitat"));
                return;
            }
            StartPlacementIn(pen);
        }
    }
}
