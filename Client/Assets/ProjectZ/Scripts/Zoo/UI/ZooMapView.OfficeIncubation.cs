using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        enum NurseryPage { Main, Inventory, Upgrade }

        int selectedIncubator = -1;
        bool InspectingIncubator => selectedIncubator >= 0;
        NurseryPage nurseryPage;
        RectTransform incubatorPanel, incubatorDetails, hatching;
        readonly Text[] incubatorTabs = new Text[ZooIncubator.MaxCount];
        Text incubatorLevel, incubatorUpgrade, incubatorStore, incubatorDetailsTitle, incubatorDetailsInfo;
        Text incubatorDuration, incubatorTouches, incubatorPrice, incubatorBalance;
        Text activeEggLabel, showEggs, eggClock, eggCounter, hatchHint, collectEgg;
        Button tapEgg;
        ZooIncubatorEgg animatedEgg;
        RectTransform timeBar, tapBar;

        ZooIncubator ViewedIncubator => InspectingIncubator ? herd.Data.IncubatorAt(selectedIncubator) : null;

        void CreateIncubatorPanel()
        {
            var panel = incubatorPanel = At(officeRail, "Incubator panel", Mid, 0, 0, 392, 575);
            incubatorLevel = Copy(panel, "", -141, 262, 110, 44, 21, Ink);
            incubatorStore = ButtonAt(panel, "Store incubator", Word("회수", "Store"), ZooIcon.Storage,
                -30, 261, 96, 45, Mist, Forest, StoreViewedIncubator, 18);
            incubatorUpgrade = ButtonAt(panel, "Upgrade incubator", "", ZooIcon.Upgrade, 78, 261, 112, 45,
                Honey, Forest, ToggleIncubatorUpgrade, 18);
            var close = Panel(panel, "Close incubator", Mid, 172, 261, 46, 46, Mist, 23);
            Glyph(close, ZooIcon.Cross, 0, 0, 23, Forest);
            Action(close, () => { CloseIncubator(); RefreshTeam(); });

            for (int i = 0; i < incubatorTabs.Length; i++)
            {
                int slot = i;
                incubatorTabs[i] = ButtonAt(panel, $"Incubator {i+1}", "", ZooIcon.Egg,
                    134 * (i-1), 198, 123, 48, Pale, Forest, () => OpenIncubator(slot), 18);
            }
            CreateEggInventory();
            CreateIncubatorDetails();
            CreateHatchingControls();
            panel.gameObject.SetActive(false);
        }

        void OpenIncubator(int index)
        {
            if (herd.Data.work.AtMachine(index)) { ShowConstruction(); return; }
            if ((uint)index >= ZooIncubator.MaxCount || !OfficeInputReady || ArrangingOffice) return;
            if (InspectingIncubator && !herd.Store.FlushIncubatorTaps()) { OfficeNote(SaveError); return; }
            selectedIncubator = index;
            nurseryPage = NurseryPage.Main;
            RefreshTeam();
        }

        void CloseIncubator()
        {
            if (!InspectingIncubator) return;
            if (!herd.Store.FlushIncubatorTaps() && officeMessage) OfficeNote(SaveError);
            selectedIncubator = -1;
            selectedEgg = null;
            nurseryPage = NurseryPage.Main;
        }

        void RefreshIncubatorPanel()
        {
            if (!InspectingIncubator) return;
            var data = herd.Data;
            var station = ViewedIncubator;
            long now = herd.Store.Now;
            var vacantIcon = data.PlacedIncubators >= data.IncubatorLimit ? ZooIcon.Lock :
                data.StoredIncubators > 0 ? ZooIcon.Move : ZooIcon.Shop;
            for (int i = 0; i < incubatorTabs.Length; i++)
            {
                bool focus = selectedIncubator == i;
                var unit = data.IncubatorAt(i);
                var icon = unit == null ? vacantIcon : !unit.Occupied ? ZooIcon.Egg :
                    unit.Ready(now) ? ZooIcon.Check : ZooIcon.Clock;
                string tab = Word($"{i+1}번 자리", $"Bay {i+1}");
                Change(incubatorTabs[i], tab, icon,
                    focus ? Forest : Pale, focus ? Cream : Forest);
            }
            bool placed = station != null;
            bool upgrade = placed && nurseryPage == NurseryPage.Upgrade;
            bool browse = placed && !upgrade && (!station.Occupied || nurseryPage == NurseryPage.Inventory);
            incubatorLevel.text = placed ? Word($"부화기 Lv.{station.level}", $"Unit Lv.{station.level}") :
                Word("부화기 배치", "Placement");
            incubatorUpgrade.transform.parent.gameObject.SetActive(placed);
            incubatorStore.transform.parent.gameObject.SetActive(placed && !station.Occupied);
            if (placed)
            {
                bool max = station.level >= ZooIncubator.MaxLevel;
                Change(incubatorUpgrade, max ? Word("최대", "Max") :
                    upgrade ? Word("돌아가기", "Back") : Word("강화", "Level up"),
                    max ? ZooIcon.Star : upgrade ? ZooIcon.Cross : ZooIcon.Upgrade,
                    upgrade || max ? Mist : Honey, Forest, !max);
            }
            incubatorDetails.gameObject.SetActive(!placed || upgrade);
            eggInventory.gameObject.SetActive(browse);
            hatching.gameObject.SetActive(placed && !upgrade && !browse);
            if (!placed || upgrade) RefreshIncubatorDetails(station);
            else if (browse) RefreshEggInventory(station);
            else RefreshHatching(station, now);
        }

        void StoreViewedIncubator()
        {
            if (ViewedIncubator == null || ViewedIncubator.Occupied) return;
            if (!herd.Store.StoreIncubator(selectedIncubator)) { OfficeNote(SaveError); return; }
            nurseryPage = NurseryPage.Main;
            RefreshTeam();
            OfficeNote(Word("부화기를 회수했어요. 강화 단계는 유지돼요.", "Incubator stored with its upgrades."));
        }

        void ToggleIncubatorUpgrade()
        {
            if (ViewedIncubator == null) return;
            nurseryPage = nurseryPage == NurseryPage.Upgrade ? NurseryPage.Main : NurseryPage.Upgrade;
            RefreshIncubatorPanel();
        }

        void CreateIncubatorDetails()
        {
            var body = incubatorDetails = At(incubatorPanel, "Incubator details", Mid, 0, 0, 392, 575);
            var card = Panel(body, "Incubator stats", Mid, 0, 20, 392, 265, Pale, 25, true);
            Glyph(card, ZooIcon.Egg, -146, 82, 64, Honey);
            incubatorDetailsTitle = Copy(card, "", 41, 84, 271, 50, 23, Ink);
            Text Row(int y, ZooIcon icon, string label)
            {
                Glyph(card, icon, -153, y, 29, Emerald);
                Copy(card, label, -79, y, 101, 40, 18, Faded);
                return Copy(card, "", 66, y, 204, 43, 20, Forest, TextAnchor.MiddleRight);
            }
            incubatorDuration = Row(9, ZooIcon.Clock, Word("게임 내 부화 시간", "In-game time"));
            incubatorTouches = Row(-51, ZooIcon.Focus, Word("터치 횟수", "Taps"));
            Copy(card, Word("두 조건 중 하나만 달성해도 부화해요.", "Reach either goal to hatch the egg."),
                0, -100, 360, 39, 18, Forest, TextAnchor.MiddleCenter, false);
            incubatorDetailsInfo = Copy(body, "", 0, -145, 374, 49, 19, Forest, TextAnchor.MiddleCenter);
            incubatorBalance = Copy(body, "", 0, -196, 368, 40, 18, Faded, TextAnchor.MiddleCenter, false);
            incubatorPrice = ButtonAt(body, "Confirm incubator", "", ZooIcon.Coin, 0, -253, 390, 57,
                Honey, Ink, ConfirmIncubator);
        }

        string IncubatorMinutes(int level) => Word($"{ZooIncubator.MinutesAt(level)}분",
            $"{ZooIncubator.MinutesAt(level)} min");
        string IncubatorTapGoal(int level) => Word($"{ZooIncubator.TapGoalAt(level):N0}회",
            $"{ZooIncubator.TapGoalAt(level):N0} taps");

        void RefreshIncubatorDetails(ZooIncubator station)
        {
            var data = herd.Data;
            int number = selectedIncubator+1;
            if (station == null)
            {
                int level = data.NextStoredIncubator?.level ?? 1;
                int count = data.PlacedIncubators, limit = data.IncubatorLimit, stored = data.StoredIncubators;
                incubatorDetailsTitle.text = Word($"{number}번 자리   ·   부화기 Lv.{level}", $"Bay {number}   ·   Incubator Lv.{level}");
                incubatorDuration.text = IncubatorMinutes(level);
                incubatorTouches.text = IncubatorTapGoal(level);
                incubatorDetailsInfo.text = Word($"사무실 Lv.{data.OfficeLevel}    배치 {count}/{limit}대    보관 {stored}대",
                    $"Office Lv.{data.OfficeLevel}    Placed {count}/{limit}    Stored {stored}");
                incubatorBalance.color = Faded;
                if (count >= limit)
                {
                    incubatorBalance.text = Word($"사무실 Lv.{limit*2+1}부터 {limit+1}대를 배치할 수 있어요.",
                        $"Office Lv.{limit*2+1} unlocks {limit+1} incubators.");
                    Change(incubatorPrice, Word("휴게실 확장 보기", "View lounge expansion"), ZooIcon.Upgrade, Honey, Ink);
                }
                else if (stored == 0)
                {
                    incubatorBalance.text = Word("상점에서 부화기를 구매해 주세요.", "Buy an incubator from the shop.");
                    Change(incubatorPrice, Word("부화기 상점으로", "Visit incubator shop"), ZooIcon.Shop, Honey, Ink);
                }
                else
                {
                    incubatorBalance.text = Word("보관 중인 부화기를 이 자리에 놓아요.", "Place a stored incubator in this bay.");
                    Change(incubatorPrice, Word($"{number}번 자리에 설치  ·  ", $"Install in bay {number}  ·  ") +
                        WorkTime(ZooWorkKind.Incubator), ZooIcon.Move, Emerald, Color.white);
                }
                return;
            }
            int next = station.level+1;
            int price = station.UpgradeCost;
            incubatorDetailsTitle.text = Word($"알 부화기 강화   Lv. {next}", $"Upgrade incubator   Lv. {next}");
            incubatorDuration.text = $"{IncubatorMinutes(station.level)} → {IncubatorMinutes(next)}";
            incubatorTouches.text = $"{station.TapGoal:N0} → {ZooIncubator.TapGoalAt(next):N0}";
            if (station.Occupied)
            {
                incubatorDetailsInfo.text = Word("부화한 동물을 받은 뒤 강화할 수 있어요.", "Collect the hatchling before upgrading.");
                incubatorBalance.text = Word($"강화 비용  {price:N0} G", $"Upgrade cost  {price:N0} G");
                incubatorBalance.color = Faded;
                Change(incubatorPrice, Word("부화기로 돌아가기", "Back to incubator"), ZooIcon.Arrow, Emerald, Color.white);
                return;
            }
            incubatorDetailsInfo.text = Word("선택한 부화기만 강화해요.  ·  게임 ", "Selected incubator  ·  ") +
                WorkTime(ZooWorkKind.IncubatorUpgrade);
            bool afford = data.Gold >= price;
            incubatorBalance.text = afford ? Word($"강화 후 잔액  {data.Gold-price:N0} G", $"Remaining gold  {data.Gold-price:N0} G") :
                Word($"골드가 {price-data.Gold:N0} G 부족해요.", $"Need {price-data.Gold:N0} G more.");
            incubatorBalance.color = afford ? Faded : Danger;
            string label = Word("강화하기", "Upgrade");
            Change(incubatorPrice, $"{label}  ·  {price:N0} G", ZooIcon.Coin, Honey, Ink, afford);
        }

        void ConfirmIncubator()
        {
            if (!InspectingIncubator) return;
            var station = ViewedIncubator;
            if (station == null)
            {
                var data = herd.Data;
                if (data.PlacedIncubators >= data.IncubatorLimit) { OpenOfficeExpansionShop(); return; }
                if (data.StoredIncubators == 0) { OpenIncubatorShop(); return; }
                if (data.HasWork) { ShowConstruction(); return; }
                if (!herd.Store.PlaceIncubator(selectedIncubator)) { OfficeNote(SaveError); return; }
            }
            else
            {
                if (nurseryPage != NurseryPage.Upgrade) return;
                if (station.Occupied) { ToggleIncubatorUpgrade(); return; }
                if (herd.Data.HasWork) { ShowConstruction(); return; }
                if (!herd.Store.UpgradeIncubator(selectedIncubator)) { OfficeNote(SaveError); return; }
            }
            CloseIncubator();
            RefreshTeam();
            WorkStarted();
        }

        void CreateHatchingControls()
        {
            var body = hatching = At(incubatorPanel, "Hatching", Mid, 0, 0, 392, 575);
            activeEggLabel = Copy(body, "", -82, 134, 221, 44, 22, Ink);
            showEggs = ButtonAt(body, "View inventory", "", ZooIcon.Storage, 114, 133, 160, 44, Mist, Forest,
                () => { nurseryPage = NurseryPage.Inventory; RefreshIncubatorPanel(); }, 17);
            var target = Panel(body, "Tap egg", Mid, 0, 9, 391, 182, EggSlot, 27, true);
            target.GetComponent<ZooPlate>().raycastTarget = true;
            Action(target, TapOfficeEgg);
            tapEgg = target.GetComponent<Button>();
            animatedEgg = At(target, "Shell", Mid, 0, 14, 220, 144).gameObject.AddComponent<ZooIncubatorEgg>();
            animatedEgg.raycastTarget = false;
            hatchHint = Copy(target, "", 0, -65, 358, 37, 19, Cream, TextAnchor.MiddleCenter);

            Text Meter(int y, string name, ZooIcon icon, Color tint, string label, out RectTransform fill)
            {
                Glyph(body, icon, -177, y, 26, Forest);
                Copy(body, label, -83, y, 152, 31, 18, Faded);
                var track = Panel(body, name, Mid, 0, y-23, 380, 11, Mist, 6, true);
                fill = Panel(track, "Progress", new Vector2(0, .5f), 0, 0, 0, 11, tint, 6, true);
                fill.pivot = new Vector2(0, .5f);
                return Copy(body, "", 85, y, 207, 32, 20, Forest, TextAnchor.MiddleRight);
            }
            eggClock = Meter(-108, "Time progress", ZooIcon.Clock, Emerald, Word("남은 시간", "Time left"), out timeBar);
            eggCounter = Meter(-170, "Tap progress", ZooIcon.Focus, Honey, Word("터치 횟수", "Taps"), out tapBar);
            collectEgg = ButtonAt(body, "Collect hatchling", "", ZooIcon.Paw, 0, -253, 390, 57,
                Emerald, Color.white, CollectHatchling);
        }

        void RefreshHatching(ZooIncubator station, long now)
        {
            activeEggLabel.text = Word("부화기 속 알", "Incubator egg");
            int count = herd.Data.eggs.Count;
            Change(showEggs, Word($"보유 알 {count}개", $"Eggs  {count}"), ZooIcon.Storage, Mist, Forest);
            bool ready = station.Ready(now);
            var keeper = herd.Data.NurseryKeeper;
            bool working = keeper != null && keeper.OnDuty(now, herd.Data.RestSeconds) && herd.Data.visits.OpenNow;
            tapEgg.interactable = !ready && keeper != null;
            hatchHint.text = ready ? Word("부화 완료!", "Hatched!") : keeper == null ? Word("담당 사육사를 지정해 주세요.", "Choose a keeper.") :
                keeper.Unpaid ? Word("일당 미납  ·  직원 목록에서 지급", "Pay overdue wages in Staff") :
                !herd.Data.HasDaylightShift(keeper, now) ? Word("주간 근무 없음  ·  낮에 10분 휴가 보내기", "Night shift · Grant leave in daylight") :
                !herd.Data.visits.OpenNow ? Word("야간 대기  ·  09시부터 돌봄", "Night break until 09:00") :
                !working ? Word("직원 휴식 중  ·  터치 가능", "Keeper off duty · Tap to help") :
                Word("돌봄 중  ·  알을 터치해 주세요", "Day shift · Tap to help");
            eggClock.text = ready ? Word("부화 완료", "Hatched") :
                (working ? "" : Word("일시정지  ", "Paused  ")) + GameClockText(station.RemainingSeconds(now));
            timeBar.sizeDelta = new Vector2(380 * station.TimeProgress(now), 11);
            RefreshTapMeter(station, now);
            if (ready) Change(collectEgg, Word("동물 받기", "Collect hatchling"), ZooIcon.Paw, Emerald, Color.white);
            else Change(collectEgg, keeper == null ? Word("담당 사육사 선택", "Choose a keeper") :
                Word($"{keeper.name}  ·  담당 변경", $"{keeper.name}  ·  Change keeper"), ZooIcon.Keeper, Mist, Forest);
        }

        void RefreshTapMeter(ZooIncubator station, long now)
        {
            eggCounter.text = $"{station.Taps:N0} / {station.TapGoal:N0}";
            tapBar.sizeDelta = new Vector2(380 * station.TapProgress(now), 11);
            animatedEgg.Show(station.Progress(now), station.Ready(now));
        }

        void TapOfficeEgg()
        {
            var station = ViewedIncubator;
            if (station == null || !station.Occupied || nurseryPage != NurseryPage.Main) return;
            if (station.Ready(herd.Store.Now)) { RefreshIncubatorPanel(); return; }
            if (!herd.Store.TapIncubator(selectedIncubator)) { OfficeNote(SaveError); return; }
            station = ViewedIncubator;
            animatedEgg.Bounce();
            long now = herd.Store.Now;
            if (station.Ready(now)) RefreshTeam();
            else RefreshTapMeter(station, now);
        }

        void CollectHatchling()
        {
            var station = ViewedIncubator;
            if (station == null || !station.Occupied) return;
            if (!station.Ready(herd.Store.Now)) { ChooseNurseryKeeper(null); return; }
            if (!herd.Store.HatchEgg(selectedIncubator, out var animal)) { OfficeNote(SaveError); return; }
            CloseIncubator();
            ReturnWithHatchling(animal);
        }
    }
}
