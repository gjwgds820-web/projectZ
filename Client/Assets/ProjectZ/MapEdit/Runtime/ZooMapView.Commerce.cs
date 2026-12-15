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

        string FareLabel(ZooAnimal a)
        {
            var rule = herd.Catalog.Rule(a.speciesId);
            return rule.EpicBonus == 0 ? Word($"입장료 +{a.ticketGold} G", $"Ticket +{a.ticketGold} G") :
                Word($"에픽 +{a.ticketGold} G (기본 {rule.BaseTicket} + {rule.EpicBonus})", $"Epic +{a.ticketGold} G ({rule.BaseTicket}+{rule.EpicBonus})");
        }

        string Ship(int level) => level == 1 ? Word("나룻배", "Rowboat") :
            level == 2 ? Word("여객선", "Ferry") : Word("대형 범선","Clipper");

        void CreateTradeUI()
        {
            portButton = ButtonAt(lifeUI, "Harbor office", "", ZooIcon.Anchor, 0, 0, 194, 49, Cream, Forest, OpenPort, 18);
            shopButton = ButtonAt(lifeUI, "Kiosks", "", ZooIcon.Coin, 0, 0, 150, 49, Cream, Forest, () => OpenKiosk(0), 18);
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
            portButton.text = Word($"항구 Lv.{Visits.port}  ·  {guests.Inside}명", $"Port Lv.{Visits.port}   {guests.Inside}");
            shopButton.text = Word($"매점   {Visits.kiosks.Count}", $"Kiosks   {Visits.kiosks.Count}");
            float scale = wallet.localScale.x;
            portButton.transform.parent.localScale = shopButton.transform.parent.localScale = wallet.localScale;
            Anchor(portButton, TL, new Vector2(20 + scale * 97, -52 - 70 * scale));
            Anchor(shopButton, TL, new Vector2(20 + scale * 283, -52 - 70 * scale));
            siteMarkers.gameObject.SetActive(page == Page.Site && !shopCell.HasValue);
        }

        void Receipt(Vector3 spot, int count, int amount, bool kiosk)
        {
            saleSpot = spot;
            saleTime = Time.unscaledTime;
            tillText.text = (kiosk ? Word("매점", "Shop") : Word($"{count}명", $"{count} tix")) + $"   +{amount} G";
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
            if (Visits.kiosks.Count == 0) { StartShop(); return; }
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
            ClearShopPreview();
            var roads = guests.Roads;
            foreach (var cell in roads.Sites)
            {
                if (Visits.kiosks.Any(k => k.cell == cell ||
                    (roads.KioskPosition(k.cell) - roads.KioskPosition(cell)).sqrMagnitude < 5)) continue;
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
                    int n = data.animals.Count(a => a.Exhibited);
                    Summary(Word("운영 장부  ·  누적 매출", "LIFETIME SALES"), Word("입장료", "Tickets"),
                        Word($"1인  {data.Ticket} G", $"{data.Ticket} G / person"),
                        Word($"기본 0 G   ·   전시 {n}마리", $"Base 0 G   ·   {n} on view"),
                        Word($"발권 {v.admissions:N0}명   ·   {v.ticketRevenue:N0} G", $"{v.admissions:N0} tickets   ·   {v.ticketRevenue:N0} G"),
                        Word($"매점 매출  {v.ShopRevenue:N0} G   ·   현재 관람 {guests.Inside}명", $"Shops {v.ShopRevenue:N0} G   ·   {guests.Inside} visiting"), ZooIcon.Coin);
                    FirstLabel(Word("항구", "Port"), ZooIcon.Anchor);
                    SecondLabel(Word("매점", "Kiosks"), ZooIcon.Coin);
                    Change(primary, Current == null ? Word("도감 보기","Records") : Word("동물별 입장료", "Animal contributions"), ZooIcon.Paw, Emerald, Color.white);
                    break;
                case Page.Port:
                    var h = guests.Harbor;
                    int cap = ZooVisits.Capacity(v.port);
                    int next = ZooVisits.UpgradeCost(v.port);
                    long seconds = (long)System.Math.Ceiling((h.Docked ? h.dockSeconds : h.VisitSeconds) - h.Elapsed % h.VisitSeconds);
                    string status = h.Docked ? Word("출항까지  ","Departs in  ") : Word("입항까지  ","Arrives in  ");
                    if (h.CurrentLevel != v.port) status = Word("다음 배부터  ·  ", "Next ship  ·  ");
                    Summary(Word($"항구  ·  Lv.{v.port} / 3", $"PORT  ·  Lv.{v.port} / 3"), Word("여객 터미널","Terminal"),
                        Ship(v.port) + Word($"  ·  {cap}명", $"  ·  {cap} seats"), status + (h.CurrentLevel == v.port ? ClockText(seconds) : Word("강화 적용","Upgraded")),
                        Word($"이번 배 발권   {v.issued} / {ZooVisits.Capacity(v.ship)}명", $"Tickets   {v.issued} / {ZooVisits.Capacity(v.ship)}"),
                        next == 0 ? Word("최대 규모의 항구입니다", "Maximum harbor level") :
                        Word($"다음 단계   {Ship(v.port+1)}  ·  {ZooVisits.Capacity(v.port+1)}명", $"Next   {Ship(v.port+1)}  ·  {ZooVisits.Capacity(v.port+1)} seats"), ZooIcon.Anchor);
                    Progress(v.issued / (float)ZooVisits.Capacity(v.ship), Emerald);
                    FirstLabel(Word("운영 장부","Sales"), ZooIcon.Chart);
                    SecondLabel(Word("부두 전경","Pier view"), ZooIcon.Map);
                    Buy(next == 0 ? Word("최고 단계","Max level") : Word($"항구 강화  ·  {next} G", $"Upgrade  ·  {next} G"), next);
                    break;
                case Page.Site:
                    bool chosen = shopCell.HasValue;
                    Summary(Word("시설 건설   ·   매점", "CONSTRUCTION"), Word("매점 놓기","Place kiosk"),
                        Word("간식 매점  Lv.1", "Snack kiosk  Lv.1"),
                        Word("구매율 25%   ·   1 G", "25% chance   ·   1 G"),
                        chosen ? Word("이 자리에 지을까요?", "Build on this site?") :
                        Word($"설치 가능한 길   {sites.Count}곳", $"{sites.Count} available sites"),
                        chosen ? Word("길 옆에서 손님을 맞이해요", "Serve passersby by the path") :
                        Word("지도에서 금화 표시를 눌러 보세요", "Tap a coin to preview a kiosk"), ZooIcon.Coin);
                    FirstLabel(Word("운영 장부","Sales"), ZooIcon.Chart);
                    SecondLabel(Word("다시 선택","Reselect"), ZooIcon.Focus, chosen);
                    Buy(Word($"매점 건설  ·  {ZooKiosk.BuildCost} G", $"Build  ·  {ZooKiosk.BuildCost} G"), ZooKiosk.BuildCost, chosen);
                    break;
                case Page.Shops:
                    var k = v.kiosks[shopIndex];
                    int lv = k.level, cost = ZooKiosk.UpgradeCost(lv);
                    Summary(Word($"매점   {shopIndex+1} / {v.kiosks.Count}", $"KIOSK   {shopIndex+1} / {v.kiosks.Count}"),
                        Word($"간식 매점  Lv.{lv}", $"Snack kiosk  Lv.{lv}"),
                        Word($"구매율  {ZooKiosk.Chance(lv)}%", $"Chance  {ZooKiosk.Chance(lv)}%"),
                        Word($"구매당  {ZooKiosk.Price(lv)} G", $"{ZooKiosk.Price(lv)} G per order"),
                        Word($"판매 {k.orders:N0}건   ·   매출 {k.revenue:N0} G", $"{k.orders:N0} orders   ·   {k.revenue:N0} G"),
                        cost == 0 ? Word("최대 단계의 매점입니다", "Maximum kiosk level") :
                        Word($"강화 후  {ZooKiosk.Chance(lv+1)}%   ·   구매당 {ZooKiosk.Price(lv+1)} G", $"Next  {ZooKiosk.Chance(lv+1)}%   ·   {ZooKiosk.Price(lv+1)} G per order"), ZooIcon.Coin);
                    FirstLabel(Word("다음 매점","Next"), ZooIcon.Arrow, v.kiosks.Count > 1);
                    SecondLabel(Word("새 매점","Build"), ZooIcon.Edit);
                    Buy(cost == 0 ? Word("최고 단계","Max level") : Word($"매점 강화  ·  {cost} G", $"Upgrade  ·  {cost} G"), cost);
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
                if (!store.BuildKiosk(guests.Roads, shopCell.Value)) { Notify(SaveError); return; }
                guests.RefreshShops();
                OpenKiosk(Visits.kiosks.Count - 1);
                message = Word("매점 영업을 시작했어요", "Kiosk open");
            }
            else if (page == Page.Shops)
            {
                if (!store.UpgradeKiosk(Visits.kiosks[shopIndex])) { Notify(SaveError); return; }
                guests.RefreshShops();
                message = Word("매점 구매율과 판매가가 올랐어요", "Better sales chance and price");
            }
            else return;
            purchaseTime = Time.unscaledTime;
            UpdateLifeUI();
            Notify(message);
        }
    }
}
