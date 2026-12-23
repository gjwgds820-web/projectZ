using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // Three rows are visible. One more row covers the two partially visible
        // rows while scrolling without creating a separate UI for every egg.
        const int EggColumns = 3, EggRows = 3, EggPitch = 98;
        const int EggViewportHeight = EggPitch * EggRows - 6;
        sealed class EggCell
        {
            public ZooEgg Egg;
            public RectTransform Box, Check;
            public ZooPlate Border, Surface;
            public RawImage Portrait;
            public Text Name, Grade;
        }
        readonly EggCell[] eggCells = new EggCell[EggColumns * (EggRows + 1)];
        RectTransform eggInventory, eggEmpty, eggRail, eggThumb;
        ScrollRect eggGrid;
        Text eggStock, incubationHint, startEgg;
        ZooEgg selectedEgg;
        int firstEggOnScreen;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Text grantEggs;
#endif

        string EggName(ZooEgg egg) => SpeciesName(herd.Catalog.Key(egg.speciesId));
        string EggLabel(ZooEgg egg) => $"{EggName(egg)}  ·  {Grade(egg.rarity)}";

        void CreateEggInventory()
        {
            selectedEgg = null;
            firstEggOnScreen = -1;
            var body = eggInventory = At(incubatorPanel, "Egg inventory", Mid, 0, 0, 392, 575);
            eggStock = Copy(body, "", -95, 135, 199, 42, 22, Ink);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            grantEggs = ButtonAt(body, "Grant test eggs", "", ZooIcon.Egg, 106, 135, 176, 43, Mist, Forest, GrantEggsForTest, 17);
#endif
            var grid = At(body, "Egg grid", Mid, -6, -36, 380, EggViewportHeight);
            grid.gameObject.AddComponent<Image>().color = Color.clear;
            grid.gameObject.AddComponent<RectMask2D>();
            eggGrid = grid.gameObject.AddComponent<ScrollRect>();
            eggGrid.viewport = grid;
            eggGrid.horizontal = false;
            eggGrid.movementType = ScrollRect.MovementType.Clamped;
            eggGrid.scrollSensitivity = 45;
            var top = new Vector2(.5f, 1);
            eggGrid.content = At(grid, "Eggs", top, 0, 0, 380, 0);
            eggGrid.content.pivot = top;

            eggRail = Panel(body, "Scroll track", Mid, 192, -36, 6, EggViewportHeight, Mist, 3, true);
            eggThumb = Panel(eggRail, "Thumb", top, 0, 0, 6, 40, Emerald, 3, true);
            eggThumb.pivot = top;
            for (int i = 0; i < eggCells.Length; i++)
            {
                var box = Panel(eggGrid.content, "Egg " + i, top, 0, 0, 120, 90, Mist, 19, true);
                var surface = Panel(box, "Shell", Mid, 0, 0, 114, 84, Pale, 16, true);
                var cell = eggCells[i] = new EggCell
                {
                    Box = box, Border = box.GetComponent<ZooPlate>(), Surface = surface.GetComponent<ZooPlate>(),
                    Portrait = Picture(box, 2, 20, 45),
                    Name = Copy(box, "", 0, -11, 112, 22, 17, Ink, TextAnchor.MiddleCenter),
                    Grade = Copy(box, "", 0, -31, 108, 21, 15, Forest, TextAnchor.MiddleCenter, false),
                    Check = Panel(box, "Selected", Mid, 40, 26, 26, 26, Emerald, 13, true)
                };
                cell.Border.raycastTarget = true;
                Glyph(cell.Check, ZooIcon.Check, 0, 0, 18, Color.white);
                Glyph(box, ZooIcon.Egg, -39, 24, 28, Honey);
                Action(box, () =>
                {
                    if (cell.Egg == null || ViewedIncubator == null) return;
                    selectedEgg = cell.Egg;
                    RefreshEggInventory(ViewedIncubator);
                });
            }
            eggGrid.onValueChanged.AddListener(_ => DrawEggGrid());
            eggEmpty = Panel(body, "No eggs", Mid, 0, -36, 390, EggViewportHeight, Pale, 24, true);
            Glyph(eggEmpty, ZooIcon.Egg, 0, 33, 108, Honey);
            Copy(eggEmpty, Word("보유 중인 알이 없어요.", "No eggs in storage."), 0, -52, 370, 46, 23,
                Forest, TextAnchor.MiddleCenter);
            incubationHint = Copy(body, "", 0, -203, 388, 34, 18, Forest, TextAnchor.MiddleCenter, false);
            startEgg = ButtonAt(body, "Start incubation", "", ZooIcon.Egg, 0, -253, 390, 57, Emerald, Color.white, StartEgg);
        }

        void RefreshEggInventory(ZooIncubator station)
        {
            var stock = herd.Data.eggs;
            if (selectedEgg != null && !stock.Contains(selectedEgg)) selectedEgg = null;
            eggStock.text = Word($"보유 알 {stock.Count}개", $"Eggs  {stock.Count}");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            int batch = ZooState.TestEggBatch;
            bool canGrant = herd.Data.CanGrantTestEggs;
            Change(grantEggs, canGrant ? Word($"테스트 알 +{batch}", $"Test eggs +{batch}") : Word("지급 한도", "Grant limit"),
                ZooIcon.Egg, Mist, Forest, canGrant);
#endif
            eggEmpty.gameObject.SetActive(stock.Count == 0);
            eggGrid.gameObject.SetActive(stock.Count != 0);
            int rows = (stock.Count+EggColumns-1) / EggColumns;
            int height = Mathf.Max(EggViewportHeight, rows*EggPitch-6);
            if (eggGrid.content.sizeDelta.y != height)
            {
                eggGrid.StopMovement();
                eggGrid.content.sizeDelta = new Vector2(380, height);
                float y = Mathf.Clamp(eggGrid.content.anchoredPosition.y, 0, height-EggViewportHeight);
                eggGrid.content.anchoredPosition = new Vector2(0, y);
            }
            eggRail.gameObject.SetActive(rows > EggRows);
            firstEggOnScreen = -1;
            DrawEggGrid();
            if (station.Occupied)
            {
                incubationHint.text = Word("다른 알은 빈 부화기에서 시작해 주세요.", "Use an empty incubator for another egg.");
                Change(startEgg, Word("부화기로 돌아가기", "Back to incubator"), ZooIcon.Arrow, Forest, Color.white);
                return;
            }
            string time = IncubatorMinutes(station.level), taps = IncubatorTapGoal(station.level);
            incubationHint.text = Word($"{time} 경과 또는 {taps} 터치 시 부화", $"Hatches after {time} or {taps}");
            bool picked = selectedEgg != null;
            string label = picked ? Word($"{EggLabel(selectedEgg)}   부화 시작", $"Incubate  ·  {EggLabel(selectedEgg)}") :
                Word("알을 선택해 주세요", "Select an egg");
            Change(startEgg, label, ZooIcon.Egg, picked ? Emerald : Mist, picked ? Color.white : Faded, picked);
        }

        void DrawEggGrid()
        {
            if (!eggGrid || !eggGrid.isActiveAndEnabled) return;
            var stock = herd.Data.eggs;
            float y = eggGrid.content.anchoredPosition.y;
            float scale = EggViewportHeight / Mathf.Max(EggViewportHeight, eggGrid.content.sizeDelta.y);
            eggThumb.sizeDelta = new Vector2(6, EggViewportHeight * scale);
            eggThumb.anchoredPosition = new Vector2(0, -y * scale);
            int first = Mathf.Max(0, Mathf.FloorToInt(y / EggPitch)) * EggColumns;
            if (first == firstEggOnScreen) return;
            firstEggOnScreen = first;
            for (int i = 0; i < eggCells.Length; i++)
            {
                int index = first + i;
                // Keep the same button under a finger while the list glides.
                var cell = eggCells[index % eggCells.Length];
                cell.Box.gameObject.SetActive(index < stock.Count);
                if (index >= stock.Count) { cell.Egg = null; continue; }
                ZooEgg egg = stock[index];
                var position = new Vector2(129 * (index % EggColumns-1), -46 - EggPitch * (index / EggColumns));
                if (cell.Box.anchoredPosition != position)
                {
                    cell.Box.anchoredPosition = position;
                    cell.Box.name = "Egg " + index;
                }
                if (cell.Egg != egg)
                {
                    cell.Egg = egg;
                    string key = herd.Catalog.Key(egg.speciesId);
                    ZooPortraits.Set(cell.Portrait, key, rabbitPicture);
                    cell.Name.text = SpeciesName(key);
                    cell.Grade.text = Grade(egg.rarity);
                }
                bool chosen = egg == selectedEgg;
                cell.Check.gameObject.SetActive(chosen);
                Color tint = ZooGrades.ColorFor(egg.rarity);
                cell.Border.color = chosen ? Emerald : Color.Lerp(Mist, tint, .65f);
                cell.Surface.color = chosen ? new Color32(255, 231, 167, 255) : Color.Lerp(Pale, tint, .24f);
            }
        }

        void StartEgg()
        {
            var station = ViewedIncubator;
            if (station == null) return;
            if (station.Occupied)
            {
                nurseryPage = NurseryPage.Main;
                RefreshIncubatorPanel();
                return;
            }
            if (selectedEgg == null) return;
            if (!herd.Store.StartIncubation(selectedIncubator, selectedEgg)) { OfficeNote(SaveError); return; }
            selectedEgg = null;
            nurseryPage = NurseryPage.Main;
            RefreshTeam();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void GrantEggsForTest()
        {
            if (!herd.Data.CanGrantTestEggs) return;
            if (!herd.Store.GrantTestEggs()) { OfficeNote(SaveError); return; }
            RefreshIncubatorPanel();
        }
#endif
    }
}
