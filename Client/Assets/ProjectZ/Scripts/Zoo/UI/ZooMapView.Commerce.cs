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
        Text portButton, parkClock, parkStatus, shopButton, tillText, recallService;
        Text timeToChange, portLevel;
        RectTransform clockPanel;
        ZooPlate statusBadge;
        RectTransform tillBubble, siteMarkers;
        readonly List<(RectTransform pin, Cell cell)> sites = new();
        Transform shopPreview, hiddenStand;
        ZooKiosk siteKiosk;
        bool movingService;
        bool SiteChosen => shopCell.HasValue && (!movingService || shopCell.Value != siteKiosk.cell);
        Cell? shopCell;
        int shopIndex;
        Vector3 saleSpot;
        float saleTime, purchaseTime = -1;

        string AppealText(ZooAnimal a) => Word($"  +{a.appeal}점", $"  +{a.appeal} pts");

        string Ship(int level) => level == 1 ? Word("나룻배", "Rowboat") :
            level == 2 ? Word("여객선", "Ferry") : Word("대형 범선","Clipper");

        static string ParkTime(int minute) => $"{minute / 60:00}:{minute % 60:00}";
        static readonly string ParkHours = ParkTime(ZooVisits.Opens) + "–" + ParkTime(ZooVisits.Closes);
        string OpeningStatus => !herd.Data.parkOpened ? Word("개장 전", "Not open") :
            !Visits.OpenNow ? Word("폐장", "Closed") :
            guests.Operating ? Word("개장 중", "Open") : Word("준비 중", "Pending");

        void CreateTradeUI()
        {
            recallService = ButtonAt(card, "Store service", Word("회수하기", "Store"), ZooIcon.Storage,
                0, -94, 330, 54, Mist, Forest, StoreService, 21);
            clockPanel = Panel(lifeUI, "Park hours", TL, 0, 0, 246, 58, Ink, 28, true);
            Glyph(clockPanel, ZooIcon.Clock, -95, 0, 32, Honey);
            parkClock = Copy(clockPanel, "", -40, 0, 74, 39, 24, Cream, TextAnchor.MiddleCenter);
            Panel(clockPanel, "Separator", Mid, 5, 0, 2, 30, Faded, 1, true);
            timeToChange = Copy(clockPanel, "", 62, 0, 106, 50, 18, Mint, TextAnchor.MiddleCenter);
            portButton = ButtonAt(lifeUI, "Harbor office", "", ZooIcon.Anchor, 0, 0, 194, 49, Cream, Forest, OpenPort, 16);
            var port = portButton.transform.parent;
            portButton.rectTransform.anchoredPosition = new Vector2(16, -10);
            portButton.rectTransform.sizeDelta = new Vector2(140, 21);
            portLevel = Copy(port, "", -19, 10, 72, 24, 17, Ink, TextAnchor.MiddleCenter);
            var badge = Panel(port, "Opening status", Mid, 49, 10, 68, 20, Forest, 10, true);
            statusBadge = badge.GetComponent<ZooPlate>();
            parkStatus = Copy(badge, "", 0, 0, 62, 20, 15, Cream, TextAnchor.MiddleCenter);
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
            clockPanel.gameObject.SetActive(homePage);
            Show(shopButton, homePage);
            Show(firstAction, page != Page.Service);
            Show(recallService, page == Page.Service);
            siteMarkers.gameObject.SetActive(page == Page.Site && !SiteChosen);
            if (!homePage) return;
            int minute = Visits.MinuteOfDay;
            parkClock.text = ParkTime(minute);
            int next = Visits.OpenNow ? ZooVisits.Closes : ZooVisits.Opens;
            int remaining = (next - minute + ZooVisits.MinutesPerDay) % ZooVisits.MinutesPerDay;
            timeToChange.text = !herd.Data.parkOpened ? Word("개장 시간", "Park hours") + "\n" + ParkHours :
                (Visits.OpenNow ? Word("폐장까지", "Closes in") : Word("개장까지", "Opens in")) +
                "\n" + ParkTime(remaining);
            timeToChange.color = Visits.OpenNow && remaining <= 60 ? Honey : Mint;
            portLevel.text = Word($"항구 Lv.{Visits.port}", $"Port Lv.{Visits.port}");
            parkStatus.text = OpeningStatus;
            bool pending = Visits.OpenNow && !guests.Operating;
            statusBadge.color = pending ? Honey : Visits.OpenNow ? Forest : Faded;
            parkStatus.color = pending ? Ink : Cream;
            int count = Visits.OpenNow ? guests.Inside : guests.Active;
            portButton.text = Word($"방문객 {count:N0}명", $"Visitors  {count:N0}");
            int stored = PendingOrders;
            shopButton.text = Word("상점", "Shop");
            if (storedCount) SetBadge(storedCount,stored);
            float scale = wallet.localScale.x;
            portButton.transform.parent.localScale = wallet.localScale;
            Anchor(portButton, TL, new Vector2(20 + scale * 97, -52 - 70 * scale));
        }

        void Receipt(Vector3 spot, int count, int amount, ZooSale kind)
        {
            if (switchingScene) return; // Show one settlement after the hunt.
            if (OpeningShowActive && (kind & ~ZooSale.Vip) == ZooSale.Admission) ShowFirstTicket(count, amount);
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
            OpenKiosk(Visits.kiosks.IndexOf(kiosk), true);
            return true;
        }

        void OpenPort()
        {
            Visit(Page.Port);
            Fly(guests.Harbor.TicketPoint + Vector3.back * 1.5f, 7.45f);
        }

        void OpenKiosk(int index, bool fromMap = false)
        {
            if (Visits.kiosks.Count == 0) { OpenProduct(null); return; }
            if (index < 0) return;
            shopIndex = index % Visits.kiosks.Count;
            Visit(fromMap ? Page.Service : Page.Shops);
            Fly(guests.Roads.KioskPosition(Visits.kiosks[shopIndex].cell), 6.4f);
        }

        void StoreService()
        {
            if (page != Page.Service) return;
            var kiosk = Visits.kiosks[shopIndex];
            if (!herd.Store.StoreKiosk(kiosk)) { Notify(SaveError); return; }
            guests.RefreshShops(kiosk);
            Close();
            Notify(Word("보관함으로 옮겼어요. 다시 배치할 수 있어요", "Stored. Place it again from storage."));
        }

        void ClearShopPreview()
        {
            if (hiddenStand) hiddenStand.gameObject.SetActive(true);
            hiddenStand = null;
            siteKiosk = null;
            movingService = false;
            if (shopPreview)
            {
                shopPreview.gameObject.SetActive(false);
                Destroy(shopPreview.gameObject);
                shopPreview = null;
            }
            shopCell = null;
            foreach (var (pin, _) in sites) Destroy(pin.gameObject);
            sites.Clear();
        }

        void StartShop(ZooKiosk copy = null)
        {
            bool move = copy != null && Visits.kiosks.Contains(copy);
            if (copy == null ? !herd.Data.HasKioskOrder(herd.Data.pendingKioskKind) :
                !move && !herd.Data.storedKiosks.Contains(copy)) return;
            ClearShopPreview();
            var roads = guests.Roads;
            foreach (var cell in roads.Sites)
            {
                if (!placement.CanHostKiosk(cell, roads, move ? copy : null)) continue;
                var pin = Panel(siteMarkers, "Site", Mid, 0, 0, 29, 29, Cream, 15);
                Glyph(pin, move ? ZooIcon.Move : ZooIcon.Coin, 0, 0, 23, Forest);
                Action(pin, () => PreviewShop(cell));
                sites.Add((pin, cell));
            }
            if (sites.Count == 0)
            {
                Notify(Word("옮길 자리가 없어요. 길을 더 만들어 주세요", "No free sites. Add another path."));
                return;
            }
            siteKiosk = copy;
            movingService = move;
            Visit(Page.Site);
            if (move)
            {
                // Only the preview moves. The saved counter and its guests stay put until confirmation.
                hiddenStand = guests.Stands.FirstOrDefault(s => s.Value == copy).Key;
                if (hiddenStand) hiddenStand.gameObject.SetActive(false);
                shopCell = copy.cell;
                shopPreview = guests.SampleStand(copy.cell, copy);
                Fly(shopPreview.position, 10f);
            }
            else Fly(map.transform.position + Vector3.back * 3, 26f);
        }

        void ChooseShop(Vector2 screen)
        {
            if (!GroundCell(screen, out var cell)) return;
            if (sites.Any(s => s.cell == cell)) PreviewShop(cell);
            else Notify(Word("표시된 길을 골라 주세요", "Pick a marked path"));
        }

        void PreviewShop(Cell cell)
        {
            if (page != Page.Site || !sites.Any(s => s.cell == cell)) return;
            shopCell = cell;
            if (shopPreview) shopPreview.SetPositionAndRotation(guests.Roads.KioskPosition(cell), guests.Roads.KioskRotation(cell));
            else shopPreview = guests.SampleStand(cell, siteKiosk);
            UpdateLifeUI();
            Fly(shopPreview.position, 6.1f);
        }

        void PortSummary()
        {
            var v = Visits;
            var h = guests.Harbor;
            int minute = v.MinuteOfDay;
            int ship = guests.Operating && v.OpenNow ? h.CurrentLevel : v.port;
            string timing, traffic;
            float progress = -1;
            if (!v.OpenNow)
            {
                string opens = ParkTime(ZooVisits.Opens);
                timing = Word($"{opens} 개장", $"Opens at {opens}");
                int leaving = guests.Active;
                traffic = leaving > 0 ? Word($"귀가 중인 손님  {leaving}명", $"{leaving} visitors heading home") :
                    Word("입장 마감", "Admissions closed");
            }
            else if (!guests.Operating)
            {
                timing = Word("운항 준비 중", "Service pending");
                traffic = Word("정문과 연결된 사육장에 동물을 배치해 주세요", "Place an animal in a connected habitat");
            }
            else
            {
                string eta = ClockText((long)System.Math.Ceiling(h.SecondsToChange));
                timing = h.Docked ? Word($"출항까지  {eta}", $"Departs in  {eta}") :
                    Word($"입항까지  {eta}", $"Arrives in  {eta}");
                // Seats are locked as the boat enters the channel, even across demand changes.
                if (h.Docked && v.PassengerLimit > 0)
                {
                    traffic = Word($"발권  {v.issued}/{v.PassengerLimit}명", $"Tickets  {v.issued}/{v.PassengerLimit}");
                    progress = v.issued / (float)v.PassengerLimit;
                }
                else if (h.Inbound && v.voyage == h.VisitIndex)
                {
                    traffic = Word($"오는 손님  {v.PassengerLimit}명", $"On board  {v.PassengerLimit}");
                    progress = v.PassengerLimit / (float)ZooVisits.Capacity(v.ship);
                }
                else
                {
                    int demand = ZooVisitorRules.Current.Passengers(ship, minute);
                    string period = minute < 11 * 60 ? Word("오전", "Morning") : minute < 16 * 60 ? Word("혼잡 시간", "Peak") :
                        minute < 18 * 60 ? Word("오후", "Afternoon") : Word("저녁", "Evening");
                    traffic = period + Word($"  ·  한 배에 {demand}명", $"  ·  {demand} per trip");
                    progress = demand / (float)ZooVisits.Capacity(ship);
                }
            }
            int nextShip = ship < v.port ? v.port : v.port + 1;
            string LegTime(int level) => ZooVisitorRules.Current.SailingSeconds(level) + Word("초", "s");
            string upgrade = ZooVisits.UpgradeCost(ship) == 0 ? Word("최고 단계", "Max level") :
                (ship < v.port ? Word("다음 배", "Next trip") : Word("다음 단계", "Next level")) +
                $"  {Ship(nextShip)}" + Word($" {ZooVisits.Capacity(nextShip)}인승", $" · {ZooVisits.Capacity(nextShip)} seats") +
                " · " + LegTime(nextShip);
            string interval = ClockText((long)System.Math.Ceiling(h.IntervalFor(ship)));
            Summary(Word($"{v.DayNumber}일차", $"Day {v.DayNumber}") + $"   ·   {OpeningStatus}   ·   {ParkHours}",
                Word($"항구 Lv.{v.port}", $"Port Lv.{v.port}") + "    " + ParkTime(minute),
                Ship(ship) + Word($"  ·  {ZooVisits.Capacity(ship)}인승", $"  ·  {ZooVisits.Capacity(ship)} seats"),
                timing, traffic, upgrade + "\n" +
                Word($"편도 {LegTime(ship)}  ·  간격 {interval}  ·  누적 VIP {v.vipAdmissions:N0}명",
                    $"{LegTime(ship)} one way · Every {interval} · {v.vipAdmissions:N0} VIPs"), ZooIcon.Anchor);
            Progress(progress, Emerald);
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
                    PortSummary();
                    int next = ZooVisits.UpgradeCost(v.port);
                    FirstLabel(Word("운영 장부","Sales"), ZooIcon.Chart);
                    SecondLabel(Word("부두 전경","Pier view"), ZooIcon.Map);
                    Buy(next == 0 ? Word("최고 단계","Max level") : Word($"항구 강화  ·  {next} G", $"Upgrade  ·  {next} G"), next);
                    break;
                case Page.Site:
                    bool chosen = SiteChosen;
                    var kind = siteKiosk?.kind ?? data.pendingKioskKind;
                    int level = siteKiosk?.level ?? 1;
                    int rate = chosen ? ZooPlacement.ServiceRate(v.kiosks, shopCell.Value, kind, level, siteKiosk)
                        : ZooKiosk.Rate(kind, level);
                    int price = ZooKiosk.Price(kind, level);
                    Summary(movingService ? Word("위치 변경   ·   무료", "MOVE   ·   FREE") :
                        siteKiosk != null ? Word("보관함   ·   재배치", "FROM STORAGE") : Word("구매 완료   ·   배치 대기", "PURCHASED"),
                        movingService ? Word("편의시설 이동", "Move service") : Word("편의시설 배치","Place service"),
                        ZooKiosk.NameOf(kind, ko) + $"  Lv.{level}",
                        kind == ZooKioskKind.Rest ? Word($"이용률 {rate}%   ·   무료", $"{rate}% chance   ·   Free") :
                        Word($"구매율 {rate}%   ·   {price} G", $"{rate}% chance   ·   {price} G"),
                        rate > ZooKiosk.Rate(kind, level) ? Word("매장과 쉼터 인접  +10%p", "Shop beside shelter  +10%p") :
                        chosen ? Word("확정하면 이 위치에서 영업해요", "Confirm to open at this spot") :
                        Word($"설치 가능한 길   {sites.Count}곳", $"{sites.Count} available sites"),
                        chosen ? Word("잡아서 다른 길로 끌어 옮길 수 있어요", "Drag to another path to move") :
                        movingService ? Word("시설을 끌거나 표시된 길을 누르세요", "Drag the service or tap a marked path") :
                        Word("지도에서 금화 표시를 눌러 보세요", "Tap a coin to preview a kiosk"), movingService ? ZooIcon.Move : ZooIcon.Coin);
                    FirstLabel(movingService ? Word("이동 취소","Cancel") : Word("나중에 배치","Place later"),
                        movingService ? ZooIcon.Cross : ZooIcon.Storage);
                    SecondLabel(Word("다시 선택","Reselect"), ZooIcon.Focus, chosen);
                    Change(primary, movingService ? Word("이동 완료", "Confirm move") : Word("배치 완료", "Place kiosk"), ZooIcon.Check, chosen ? Emerald : Mist,
                        chosen ? Color.white : Faded, chosen);
                    break;
                case Page.Service:
                case Page.Shops:
                    var k = v.kiosks[shopIndex];
                    int lv = k.level, cost = ZooKiosk.UpgradeCost(lv);
                    bool rest = k.kind == ZooKioskKind.Rest;
                    int currentRate = ZooPlacement.ServiceRate(v.kiosks, k.cell, k.kind, lv);
                    int nextRate = ZooPlacement.ServiceRate(v.kiosks, k.cell, k.kind, lv + 1);
                    int nextPrice = ZooKiosk.Price(k.kind, lv + 1);
                    Summary(page == Page.Service ? Word("편의시설 관리", "MANAGE SERVICE") :
                        Word($"편의 시설   {shopIndex+1} / {v.kiosks.Count}", $"SERVICE   {shopIndex+1} / {v.kiosks.Count}"),
                        ZooKiosk.NameOf(k.kind,ko) + $"  Lv.{lv}",
                        Word(rest ? $"이용률  {currentRate}%" : $"구매율  {currentRate}%", $"Chance  {currentRate}%"),
                        (rest ? Word("무료 이용", "Free access") : Word($"구매당  {k.UnitPrice} G", $"{k.UnitPrice} G per order")) +
                        (currentRate > ZooKiosk.Rate(k.kind, lv) ? Word("  인접 +10%p", "  Pair +10%p") : ""),
                        rest ? Word($"누적 이용 {k.orders:N0}명", $"{k.orders:N0} visits") :
                        Word($"판매 {k.orders:N0}건   ·   매출 {k.revenue:N0} G", $"{k.orders:N0} orders   ·   {k.revenue:N0} G"),
                        page == Page.Service ? Word("회수해도 레벨과 판매 기록이 유지돼요", "Storage keeps levels and sales history") :
                        cost == 0 ? Word("최고 단계의 시설입니다", "Maximum level") :
                        rest ? Word($"강화 후 이용률  {nextRate}%", $"Next  {nextRate}% chance") :
                        Word($"강화 후  {nextRate}%   ·   구매당 {nextPrice} G", $"Next  {nextRate}%   ·   {nextPrice} G per order"), rest ? ZooIcon.Leaf : ZooIcon.Coin);
                    if (page == Page.Service)
                    {
                        Change(primary, Word("이동하기", "Move"), ZooIcon.Move, Emerald, Color.white);
                        break;
                    }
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
            else if (page == Page.Site && SiteChosen)
            {
                var copy = siteKiosk;
                var cell = shopCell.Value;
                bool moved = movingService;
                bool saved = moved ? store.MoveKiosk(placement, guests.Roads, copy, cell) :
                    copy != null ? store.RestoreKiosk(placement, guests.Roads, copy, cell) :
                    store.InstallKiosk(placement, guests.Roads, cell);
                if (!saved) { Notify(SaveError); return; }
                Close();
                guests.RefreshShops(moved ? copy : null);
                Fly(guests.Roads.KioskPosition(cell), 6.4f, false);
                message = moved ? Word("편의시설을 옮겼어요", "Service moved") :
                    Word("편의시설 운영을 시작했어요", "Service is open");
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
