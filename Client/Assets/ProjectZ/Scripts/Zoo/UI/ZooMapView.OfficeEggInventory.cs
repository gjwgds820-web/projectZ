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
            public RectTransform Box, Check, EggArt;
            public ZooPlate Border, Surface;
            public Button Button;
        }
        readonly EggCell[] eggCells = new EggCell[EggColumns * (EggRows + 1)];
        RectTransform eggInventory, eggEmpty, eggRail, eggThumb;
        ScrollRect eggGrid;
        Text eggStock, incubationHint, startEgg;
        ZooEgg selectedEgg;
        int firstEggOnScreen;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
        Text grantEggs;
#endif

        static readonly Color EggSlot = new Color32(27, 54, 54, 255);
        static readonly Color EggEdge = new Color32(55, 89, 84, 255);

        void CreateEggInventory()
        {
            selectedEgg = null;
            firstEggOnScreen = -1;
            var body = eggInventory = At(incubatorPanel, "Egg inventory", Mid, 0, 0, 392, 575);
            eggStock = Copy(body, "", -95, 135, 199, 42, 22, Ink);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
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
                var box = Panel(eggGrid.content, "Egg " + i, top, 0, 0, 120, 90, EggEdge, 19, true);
                var surface = Panel(box, "Slot", Mid, 0, 0, 114, 84, EggSlot, 16, true);
                var shell = At(surface, "Egg", Mid, 0, 0, 180, 144);
                shell.localScale = Vector3.one * .56f;
                var art = shell.gameObject.AddComponent<ZooIncubatorEgg>();
                art.raycastTarget = false;
                art.Show(0, false);
                var cell = eggCells[i] = new EggCell
                {
                    Box = box, Border = box.GetComponent<ZooPlate>(), Surface = surface.GetComponent<ZooPlate>(),
                    EggArt = shell,
                    Check = Panel(box, "Selected", Mid, 40, 26, 26, 26, Emerald, 13, true)
                };
                cell.Border.raycastTarget = true;
                Glyph(cell.Check, ZooIcon.Check, 0, 0, 18, Color.white);
                Action(box, () =>
                {
                    if (cell.Egg == null || ViewedIncubator == null) return;
                    selectedEgg = cell.Egg;
                    RefreshEggInventory(ViewedIncubator);
                });
                cell.Button = box.GetComponent<Button>();
                cell.Button.transition = Selectable.Transition.None;
            }
            eggGrid.onValueChanged.AddListener(_ => DrawEggGrid());
            eggEmpty = Panel(body, "No eggs", Mid, 0, -36, 254, 46, EggSlot, 20, true);
            Copy(eggEmpty, Word("보유 중인 알이 없어요.", "No eggs in storage."), 0, 0, 234, 40, 20,
                Cream, TextAnchor.MiddleCenter);
            incubationHint = Copy(body, "", 0, -203, 388, 34, 18, Forest, TextAnchor.MiddleCenter, false);
            startEgg = ButtonAt(body, "Start incubation", "", ZooIcon.Egg, 0, -253, 390, 57, Emerald, Color.white, StartEgg);
        }

        void RefreshEggInventory(ZooIncubator station)
        {
            var stock = herd.Data.eggs;
            if (selectedEgg != null && !stock.Contains(selectedEgg)) selectedEgg = null;
            eggStock.text = Word($"보유 알 {stock.Count}개", $"Eggs  {stock.Count}");
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
            int batch = ZooState.TestEggBatch;
            bool canGrant = herd.Data.CanGrantTestEggs;
            Change(grantEggs, canGrant ? Word($"테스트 알 +{batch}", $"Test eggs +{batch}") : Word("지급 한도", "Grant limit"),
                ZooIcon.Egg, Mist, Forest, canGrant);
#endif
            eggEmpty.gameObject.SetActive(stock.Count == 0);
            eggGrid.gameObject.SetActive(true);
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
            incubationHint.text = Word($"주간 근무 {time} 또는 {taps} 터치", $"Day shift {time} or {taps}");
            bool picked = selectedEgg != null;
            string label = picked ? Word("담당 사육사 선택", "Choose a keeper") :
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
                int slots = Mathf.Max(EggRows, (stock.Count + EggColumns - 1) / EggColumns) * EggColumns;
                cell.Box.gameObject.SetActive(index < slots);
                if (index >= slots) { cell.Egg = null; continue; }
                ZooEgg egg = index < stock.Count ? stock[index] : null;
                var position = new Vector2(129 * (index % EggColumns-1), -46 - EggPitch * (index / EggColumns));
                if (cell.Box.anchoredPosition != position)
                {
                    cell.Box.anchoredPosition = position;
                    cell.Box.name = "Egg " + index;
                }
                cell.Egg = egg;
                cell.Button.interactable = egg != null;
                cell.EggArt.gameObject.SetActive(egg != null);
                bool chosen = egg != null && egg == selectedEgg;
                cell.Check.gameObject.SetActive(chosen);
                cell.Border.color = chosen ? Honey : EggEdge;
                cell.Surface.color = chosen ? new Color32(24, 87, 73, 255) : EggSlot;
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
            ChooseNurseryKeeper(selectedEgg);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
        void GrantEggsForTest()
        {
            if (!herd.Data.CanGrantTestEggs) return;
            if (!herd.Store.GrantTestEggs()) { OfficeNote(SaveError); return; }
            RefreshIncubatorPanel();
        }
#endif
    }
}
