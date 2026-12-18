using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        ZooVisitors guests;
        ZooVisits Visits => herd.Data.visits;
        Text portButton, shopButton, tillText;
        RectTransform tillBubble, siteMarkers;
        readonly List<(RectTransform pin, Cell cell)> sites = new();
        Transform shopPreview;
        Cell? shopCell;
        int shopIndex;
        Vector3 saleSpot;
        float saleTime, purchaseTime = -1;

        string AppealText(ZooAnimal a) => Word($"  +{a.appeal}점", $"  +{a.appeal} pts");

        string Ship(int level) => level == 1 ? Word("나룻배", "Rowboat") :
            level == 2 ? Word("여객선", "Ferry") : Word("대형 범선","Clipper");

        void CreateTradeUI()
        {
            portButton = ButtonAt(lifeUI, "Harbor office", "", ZooIcon.Anchor, 0, 0, 194, 49, Cream, Forest, OpenPort, 18);
            shopButton = ButtonAt(lifeUI, "Shop", "", ZooIcon.Shop, 0, 0, 166, 49, Honey, Ink, OpenMarket, 20);
            siteMarkers = At(lifeUI, "Kiosk sites", Mid, 0, 0, 0, 0);
            siteMarkers.SetAsFirstSibling();
            tillBubble = Panel(lifeUI, "Receipt", Mid, 0, 0, 150, 39, Ink, 18, true);
            tillText = Copy(tillBubble, "", 0, 1, 140, 34, 17, Honey, TextAnchor.MiddleCenter);
            tillBubble.SetAsFirstSibling();
            tillBubble.gameObject.SetActive(false);
        }

        void RefreshTradeUI(bool homePage)
        {
            Show(portButton, homePage);
            Show(shopButton, homePage);
            siteMarkers.gameObject.SetActive(page == Page.Site && !shopCell.HasValue);
            if (!homePage) return;
            portButton.text = Word($"항구 Lv.{Visits.port}  ·  {guests.Inside}명", $"Port Lv.{Visits.port}   {guests.Inside}");
            int stored = PendingOrders;
            shopButton.text = Word("상점", "Shop");
            if (storedCount) SetBadge(storedCount,stored);
            float scale = wallet.localScale.x;
            portButton.transform.parent.localScale = wallet.localScale;
            Anchor(portButton, TL, new Vector2(20 + scale * 97, -52 - 70 * scale));
        }

        void Receipt(Vector3 spot, int count, int amount, ZooSale kind)
        {
            if (amount == 0 || !showReceipts) { UpdateLifeUI(); return; }
            saleSpot = spot;
            saleTime = Time.unscaledTime;
            bool vip = (kind & ZooSale.Vip) != 0;
            kind &= ~ZooSale.Vip;
            string label = kind switch
            {
                ZooSale.Feed => Word("먹이", "Feed"),
                ZooSale.Set => Word("세트 관람", "Set bonus"),
                ZooSale.Kiosk => Word("매점", "Shop"),
                ZooSale.Admission when vip => Word("입장", "Ticket"),
                _ => Word($"{count}명", $"{count} tix")
            };
            if (vip && kind == ZooSale.Admission && page == Page.Home && !Shopping && !note.gameObject.activeSelf)
            {
                int rate = ZooVisitorRules.Current.vipMultiplier;
                Notify(Word($"VIP 손님 입장  ·  지출 {rate}배", $"VIP arrival  ·  {rate}× spending"));
            }
            tillBubble.sizeDelta = new Vector2(vip ? 196 : 150, 39);
            tillText.rectTransform.sizeDelta = new Vector2(vip ? 186 : 140, 34);
            tillBubble.GetComponent<ZooPlate>().color = vip ? Honey : Ink;
            tillText.text = (vip ? "VIP  " : "") + label + $"   +{amount} G";
            tillText.color = vip ? Ink : kind == ZooSale.Feed ? Mint : Honey;
            tillBubble.gameObject.SetActive(true);
            UpdateLifeUI();
        }

        void PositionTradeUI()
        {
            Vector2 HUD(Vector3 world)
            {
                Vector2 at = view.WorldToViewportPoint(world);
                var size = canvas.GetComponent<RectTransform>().rect.size;
                return Vector2.Scale(at - (safe.anchorMin + safe.anchorMax) * .5f, size);
            }
            if (tillBubble.gameObject.activeSelf)
            {
                float t = Time.unscaledTime - saleTime;
                Vector2 at = HUD(saleSpot + Vector3.up * 1.5f);
                if (t > 1.4f) tillBubble.gameObject.SetActive(false);
                else tillBubble.anchoredPosition = at + Vector2.up * (24 + 22 * t);
            }
            if (!siteMarkers.gameObject.activeSelf) return;
            foreach (var (pin, cell) in sites)
            {
                var at = HUD(guests.Roads.Spot(cell));
                pin.anchoredPosition = at;
                pin.gameObject.SetActive(at.y > 100 - lastHeight * .5f && at.y < lastHeight * .5f - 90);
            }
        }

        bool InspectTrade(Transform hit)
        {
            if (hit == guests.Counter) { OpenPort(); return true; }
            if (!guests.Stands.TryGetValue(hit, out var kiosk)) return false;
            OpenKiosk(Visits.kiosks.IndexOf(kiosk));
            return true;
        }

        void OpenPort()
        {
            Visit(Page.Port);
            Fly(guests.Harbor.TicketPoint + Vector3.back * 1.5f, 7.45f);
        }

        void OpenKiosk(int index)
        {
            if (Visits.kiosks.Count == 0) { OpenProduct(null); return; }
            shopIndex = index % Visits.kiosks.Count;
            Visit(Page.Shops);
            Fly(guests.Roads.KioskPosition(Visits.kiosks[shopIndex].cell), 6.4f);
        }

        void ClearShopPreview()
        {
            if (shopPreview)
            {
                shopPreview.gameObject.SetActive(false);
                Destroy(shopPreview.gameObject);
            }
            shopCell = null;
            foreach (var (pin, _) in sites) Destroy(pin.gameObject);
            sites.Clear();
        }

        void StartShop()
        {
            if (!herd.Data.HasKioskOrder(herd.Data.pendingKioskKind)) { OpenProduct(null); return; }
            ClearShopPreview();
            var roads = guests.Roads;
            foreach (var cell in roads.Sites)
            {
                if (!placement.CanHostKiosk(cell, roads)) continue;
                var pin = Panel(siteMarkers, "Site", Mid, 0, 0, 29, 29, Cream, 15);
                Glyph(pin, ZooIcon.Coin, 0, 0, 23, Forest);
                Action(pin, () => PreviewShop(cell));
                sites.Add((pin, cell));
            }
            Visit(Page.Site);
            Fly(map.transform.position + Vector3.back * 3, 26f);
        }

        void ChooseShop(Vector2 screen)
        {
            if (!GroundCell(screen, out var cell)) return;
            if (sites.Any(s => s.cell == cell)) PreviewShop(cell);
            else Notify(Word("금화로 표시된 길을 골라 주세요", "Pick a path marked with a coin"));
        }

        void PreviewShop(Cell cell)
        {
            if (page != Page.Site || !sites.Any(s => s.cell == cell)) return;
            if (shopPreview) Destroy(shopPreview.gameObject);
            shopCell = cell;
            shopPreview = guests.SampleStand(cell);
            Fly(shopPreview.position, 6.1f);
        }

        void TradeCard()
        {
            var data = herd.Data;
            var v = Visits;
            var stats = data.Management(herd.Store.Now);
            void FirstLabel(string name, ZooIcon icon, bool enabled = true) => Change(firstAction, name, icon, Mist, Forest, enabled);
            void SecondLabel(string name, ZooIcon icon, bool enabled = true) => Change(secondAction, name, icon, Mist, Forest, enabled);
            void Buy(string label, int cost, bool selected = true)
            {
                bool ok = selected && cost > 0 && data.Gold >= cost;
                Change(primary, label, ok || cost == 0 ? ZooIcon.Check : ZooIcon.Lock, ok ? Emerald : Mist, ok ? Color.white : Faded, ok);
            }
            switch (page)
            {
                case Page.Income:
                    Summary(Word($"운영 장부   ·   총 {v.admissions:N0}명 입장", $"SALES   ·   {v.admissions:N0} admitted"),
                        Word($"동물원 Lv.{stats.Level}", $"Zoo Lv.{stats.Level}"),
                        Word($"입장권  {stats.AdmissionPrice} G", $"Ticket   {stats.AdmissionPrice} G"),
                        Word($"누적  {v.ticketRevenue:N0} G", $"Sales   {v.ticketRevenue:N0} G"),
                        Word($"먹이 판매   {data.FeedRevenue:N0} G", $"Feed sold    {data.FeedRevenue:N0} G"),
                        Word($"매점 매출  {v.ShopRevenue:N0} G   ·   관람 중 {guests.Inside}명", $"Shops {v.ShopRevenue:N0} G   ·   {guests.Inside} visiting"), ZooIcon.Coin);
                    FirstLabel(Word("항구", "Port"), ZooIcon.Anchor);
                    SecondLabel(Word("편의 시설", "Services"), ZooIcon.Coin);
                    Change(primary, Word("관리 점수와 먹이 판매", "Score & feed sales"), ZooIcon.Chart, Emerald, Color.white);
                    break;
                case Page.Management:
                    Summary(Word("관리 점수   ·   달성 레벨 유지", "ZOO SCORE   ·   LEVEL KEPT"),
                        Word($"동물원 Lv.{stats.Level}", $"Zoo Lv.{stats.Level}"),
                        Word($"{stats.Score:N0} / {stats.Next:N0}점", $"{stats.Score:N0} / {stats.Next:N0} pts"),
                        Word($"다음 레벨까지 {stats.Next - stats.Score}점", $"{stats.Next - stats.Score} pts to next level"),
                        Word($"동물 배치 {stats.Animals}   ·   호감도 {stats.Bond}", $"Animals {stats.Animals}   ·   Bond {stats.Bond}"),
                        Word($"직원 {stats.Staff}  ·  시설 {stats.Facilities}  ·  꾸미기 {stats.Decorations}", $"Staff {stats.Staff} · Upgrades {stats.Facilities} · Decor {stats.Decorations}"), ZooIcon.Star);
                    FirstLabel(Word("세트 효과","Set bonuses"),ZooIcon.Star);
                    SecondLabel(Word("직원","Staff"),ZooIcon.Keeper);
                    Change(primary, Word($"먹이 판매   ·   {data.FeedRevenue:N0} G", $"Feed sales   ·   {data.FeedRevenue:N0} G"), ZooIcon.Carrot, Emerald, Color.white);
                    break;
                case Page.FeedSales:
                    string Line(ProjectZ.MapAuthoring.HabitatEnvironment type)
                    {
                        var plots = herd.Pens.Where(p => p.Region.environment == type && herd.IsOpen(p)).ToArray();
                        var ledgers = plots.Select(p => data.Care(p.Region.habitatId)).ToArray();
                        string name = RegionName(herd.Pens.First(p => p.Region.environment == type).Region);
                        long orders = ledgers.Sum(l => l.feedOrders), gold = ledgers.Sum(l => l.feedRevenue);
                        return name + (plots.Length == 0 ? Word("   미배치", "   Not placed") :
                            Word($"   {orders:N0}컵   ·   {gold:N0} G", $"   {orders:N0} cups · {gold:N0} G"));
                    }
                    int places = stats.FeedLimit;
                    string rule = places == 0 ? Word("동물원 Lv.2부터 판매 가능", "Unlocks at zoo Lv.2") :
                        Word($"한 명당 최대 {places}곳   ·   기본 {ZooFeedPass.Chance}%", $"Up to {places} per guest   ·   {ZooFeedPass.Chance}% base");
                    Summary(Word("환경별 누적 매출", "SALES BY HABITAT"), Word("먹이 판매", "Feed sales"),
                        Line(ProjectZ.MapAuthoring.HabitatEnvironment.Grassland), Line(ProjectZ.MapAuthoring.HabitatEnvironment.Forest),
                        Line(ProjectZ.MapAuthoring.HabitatEnvironment.Waterside), rule, ZooIcon.Carrot);
                    FirstLabel(Word("관리 점수", "Score"), ZooIcon.Chart);
                    SecondLabel(Word("운영 장부", "Sales"), ZooIcon.Coin);
                    Change(primary, Word("사육장 보기", "Visit habitats"), ZooIcon.Leaf, Emerald, Color.white);
                    break;
                case Page.Port:
                    var h = guests.Harbor;
                    int cap = ZooVisits.Capacity(v.port);
                    int next = ZooVisits.UpgradeCost(v.port);
                    long seconds = (long)System.Math.Ceiling(h.SecondsToChange);
                    string interval = ClockText((long)System.Math.Ceiling(h.ServiceInterval));
                    string status = h.Docked ? Word("출항까지  ","Departs in  ") : Word("입항까지  ","Arrives in  ");
                    if (h.CurrentLevel != v.port) status = Word("다음 배부터  ·  ", "Next ship  ·  ");
                    Summary(Word($"항구 Lv.{v.port}   ·   누적 VIP {v.vipAdmissions:N0}명", $"PORT Lv.{v.port}   ·   {v.vipAdmissions:N0} VIPs"), Word("여객 터미널","Terminal"),
                        Ship(v.port) + Word($"  ·  {cap}명", $"  ·  {cap} seats"), guests.Operating ? status + (h.CurrentLevel == v.port ? ClockText(seconds) : Word("강화 적용","Upgraded")) : Word("운항 대기", "Waiting for paths"),
                        guests.Operating ? Word($"발권 {v.issued}/{ZooVisits.Capacity(v.ship)}명   ·   운항 간격 {interval}", $"Tickets {v.issued}/{ZooVisits.Capacity(v.ship)}   ·   Every {interval}") : Word("길이 연결된 사육장에 동물을 배치해 주세요", "Place an animal in a connected habitat"),
                        next == 0 ? Word("최대 규모의 항구입니다", "Maximum harbor level") :
                        Word($"다음 단계   {Ship(v.port+1)}  ·  {ZooVisits.Capacity(v.port+1)}명", $"Next   {Ship(v.port+1)}  ·  {ZooVisits.Capacity(v.port+1)} seats"), ZooIcon.Anchor);
                    Progress(v.issued / (float)ZooVisits.Capacity(v.ship), Emerald);
                    FirstLabel(Word("운영 장부","Sales"), ZooIcon.Chart);
                    SecondLabel(Word("부두 전경","Pier view"), ZooIcon.Map);
                    Buy(next == 0 ? Word("최고 단계","Max level") : Word($"항구 강화  ·  {next} G", $"Upgrade  ·  {next} G"), next);
                    break;
                case Page.Site:
                    bool chosen = shopCell.HasValue;
                    var kind = data.pendingKioskKind;
                    int rate = ZooKiosk.Rate(kind, 1), price = ZooKiosk.Price(kind, 1);
                    Summary(Word("구매 완료   ·   배치 대기", "PURCHASED"), Word("편의 시설 배치","Place service"),
                        ZooKiosk.NameOf(kind, ko) + "  Lv.1",
                        kind == ZooKioskKind.Rest ? Word($"이용률 {rate}%   ·   무료", $"{rate}% chance   ·   Free") :
                        Word($"구매율 {rate}%   ·   {price} G", $"{rate}% chance   ·   {price} G"),
                        chosen ? Word("배치를 완료하면 바로 영업해요", "Opens as soon as you place it") :
                        Word($"설치 가능한 길   {sites.Count}곳", $"{sites.Count} available sites"),
                        chosen ? Word("잡아서 다른 길로 끌어 옮길 수 있어요", "Drag to another path to move") :
                        Word("지도에서 금화 표시를 눌러 보세요", "Tap a coin to preview a kiosk"), ZooIcon.Coin);
                    FirstLabel(Word("나중에 배치","Place later"), ZooIcon.Shop);
                    SecondLabel(Word("다시 선택","Reselect"), ZooIcon.Focus, chosen);
                    Change(primary, Word("배치 완료", "Place kiosk"), ZooIcon.Check, chosen ? Emerald : Mist,
                        chosen ? Color.white : Faded, chosen);
                    break;
                case Page.Shops:
                    var k = v.kiosks[shopIndex];
                    int lv = k.level, cost = ZooKiosk.UpgradeCost(lv);
                    bool rest = k.kind == ZooKioskKind.Rest;
                    int currentRate = ZooKiosk.Rate(k.kind, lv), nextRate = ZooKiosk.Rate(k.kind, lv + 1);
                    int nextPrice = ZooKiosk.Price(k.kind, lv + 1);
                    Summary(Word($"편의 시설   {shopIndex+1} / {v.kiosks.Count}", $"SERVICE   {shopIndex+1} / {v.kiosks.Count}"),
                        ZooKiosk.NameOf(k.kind,ko) + $"  Lv.{lv}",
                        Word(rest ? $"이용률  {currentRate}%" : $"구매율  {currentRate}%", $"Chance  {currentRate}%"),
                        rest ? Word("무료 이용", "Free access") : Word($"구매당  {k.UnitPrice} G", $"{k.UnitPrice} G per order"),
                        rest ? Word($"누적 이용 {k.orders:N0}명", $"{k.orders:N0} visits") :
                        Word($"판매 {k.orders:N0}건   ·   매출 {k.revenue:N0} G", $"{k.orders:N0} orders   ·   {k.revenue:N0} G"),
                        cost == 0 ? Word("최고 단계의 시설입니다", "Maximum level") :
                        rest ? Word($"강화 후 이용률  {nextRate}%", $"Next  {nextRate}% chance") :
                        Word($"강화 후  {nextRate}%   ·   구매당 {nextPrice} G", $"Next  {nextRate}%   ·   {nextPrice} G per order"), rest ? ZooIcon.Leaf : ZooIcon.Coin);
                    FirstLabel(Word("다음 시설","Next"), ZooIcon.Arrow, v.kiosks.Count > 1);
                    SecondLabel(Word("추가 설치","Build"), ZooIcon.Edit);
                    Buy(cost == 0 ? Word("최고 단계","Max level") : Word($"시설 강화  ·  {cost} G", $"Upgrade  ·  {cost} G"), cost);
                    break;
            }
        }

        void ConfirmTrade()
        {
            if (Time.unscaledTime < purchaseTime + .42f) return;
            var store = herd.Store;
            string message;
            if (page == Page.Port)
            {
                if (!store.UpgradePort()) { Notify(SaveError); return; }
                guests.UpdatePort();
                message = Word($"다음 입항부터 {Ship(Visits.port)} 운항", $"Next arrival   ·   {Ship(Visits.port)}");
            }
            else if (page == Page.Site && shopCell.HasValue)
            {
                if (!store.InstallKiosk(placement, guests.Roads, shopCell.Value)) { Notify(SaveError); return; }
                guests.RefreshShops();
                OpenKiosk(Visits.kiosks.Count - 1);
                message = ZooKiosk.NameOf(Visits.kiosks[shopIndex].kind, ko) + Word(" 운영을 시작했어요", " is open");
            }
            else if (page == Page.Shops)
            {
                if (!store.UpgradeKiosk(Visits.kiosks[shopIndex])) { Notify(SaveError); return; }
                guests.RefreshShops();
                message = Visits.kiosks[shopIndex].kind == ZooKioskKind.Rest ? Word("쉼터 이용률이 올랐어요","Rest chance increased") :
                    Word("매점 구매율과 판매가가 올랐어요", "Better sales chance and price");
            }
            else return;
            purchaseTime = Time.unscaledTime;
            UpdateLifeUI();
            Notify(message);
        }
    }
}
