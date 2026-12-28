using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text experienceButton, ratingsTitle, ratingsCaption, guestCounts, accountsText, fareStatus;
        Text binCancel, binPrompt, binBuy, lastReview;
        RectTransform operationsShade, operationsCard;
        readonly Text[] reviewNotes = new Text[ZooOperations.ReviewLimit];
        readonly ZooGlyph[,] reviewStars = new ZooGlyph[ZooOperations.ReviewLimit, 5];
        Text noReviews;
        readonly List<Transform> streetCups = new(), streetBins = new();
        int movingBin = -2;
        float refreshOps;
        bool SelectingBin => movingBin >= -1;
        bool showingTrader;
        bool OperationsOpen => operationsShade && operationsShade.gameObject.activeSelf;

        void BuildGuestButton()
        {
            experienceButton = ButtonAt(lifeUI, "Guest satisfaction", "", ZooIcon.Star, 0, 0, 225, 50,
                Forest, Cream, ShowGuestReport, 17);
            lastReview = ButtonAt(lifeUI, "Exit rating", "", ZooIcon.Star, 0, 0, 265, 44,
                Ink, Honey, ShowGuestReport, 16);
            Show(lastReview, false);
            refreshOps = -1;
        }

        void ShowGuestReport()
        {
            if (OperationsOpen || page != Page.Home || editing || Shopping || parkGuide || !herd.Data.parkOpened) return;
            HideParkMenu();
            tracking = false;
            showingTrader = false;
            operationsCard = ServiceCard("Guest feedback", 832, 566);
            var card = operationsCard;
            Glyph(card, ZooIcon.Star, -360, 230, 47, Honey);
            ratingsTitle = Copy(card, "", -46, 232, 554, 54, 29, Ink);
            ButtonAt(card, "Close feedback", Word("닫기","Close"), ZooIcon.Cross, 327, 232, 120, 48,
                Mist, Forest, CloseServices, 17);
            var condition = Panel(card, "Visitor reviews", Mid, -198, 35, 367, 312, Mist, 23, true);
            Copy(condition, Word("최근 손님 후기", "Recent visitor reviews"), 0, 121, 320, 38, 23, Ink);
            noReviews = Copy(condition, Word("손님이 퇴장할 때\n별점과 후기가 남아요.", "Guests leave a rating and\na comment as they leave."),
                0,-10,322,102,20,Forest,TextAnchor.MiddleCenter);
            for (int i = 0; i < ZooOperations.ReviewLimit; ++i)
            {
                float y = 71 - 48 * i;
                var line = Panel(condition, "Review " + i, Mid, 0, y, 337, 43, Cream, 13, true);
                for (int j=0; j<5; ++j)
                    reviewStars[i,j] = Glyph(line, ZooIcon.Star, -148+19*j, 0, 18, Honey);
                reviewNotes[i] = Copy(line, "", 53, 0, 210, 36, 17, Ink);
            }
            var book = Panel(card, "Operations account", Mid, 191, 35, 380, 312, Ink, 23, true);
            Copy(book, Word("운영 비용  ·  누적", "Operating expenses"), 0, 121, 322, 40, 23, Mint);
            accountsText = Copy(book, "", 0, 10, 322, 174, 18, Cream);
            fareStatus = Copy(book, "", 0, -109, 322, 65, 17, Honey);
            ratingsCaption = Copy(card, "", 0, -149, 746, 39, 18, Forest, TextAnchor.MiddleCenter);
            guestCounts = Copy(card, "", -158, -214, 437, 83, 17, Ink);
            binBuy = ButtonAt(card, "Buy litter bin", "", ZooIcon.Broom, 229, -217, 300, 65,
                Emerald, Color.white, () => BeginBin(-1), 19);
            RefreshGuestReport();
        }

        RectTransform ServiceCard(string title, int width, int height)
        {
            operationsShade = Panel(safe, "Park operations", Mid, 0, 0, 0, 0, new Color(.02f,.10f,.09f,.56f), 0, true);
            operationsShade.anchorMin = BL;
            operationsShade.anchorMax = TR;
            operationsShade.GetComponent<Image>().raycastTarget = true;
            var card = Panel(operationsShade, title, Mid, 0, 0, width, height, Cream, 32);
            card.localScale = Vector3.one * Mathf.Min(1f,(safe.rect.width-30)/width,(safe.rect.height-30)/height);
            return card;
        }

        void CloseServices()
        {
            if (operationsShade)
            {
                operationsShade.gameObject.SetActive(false);
                Destroy(operationsShade.gameObject);
            }
            operationsShade = operationsCard = null;
            tracking = false;
            refreshOps = -1;
        }

        string ReviewText(ZooGuestReview.Topic topic) => topic switch
        {
            ZooGuestReview.Topic.FewAnimals => Word("동물이 너무 적어요.", "Too few animals."),
            ZooGuestReview.Topic.Litter => Word("길에 쓰레기가 보여요.", "Litter on the paths."),
            ZooGuestReview.Topic.DirtyPen => Word("사육장 청소가 필요해요.", "Pens need cleaning."),
            ZooGuestReview.Topic.PoorHealth => Word("동물들이 지쳐 보여요.", "The animals look tired."),
            ZooGuestReview.Topic.Facilities => Word("시설이 더 좋아지면 좋겠어요.", "Facilities need work."),
            ZooGuestReview.Topic.Clean => Word("길이 깨끗해서 좋았어요.", "Lovely, clean paths."),
            ZooGuestReview.Topic.Healthy => Word("동물들이 건강해 보여요.", "The animals look healthy."),
            ZooGuestReview.Topic.ManyAnimals => Word("동물이 많아 신났어요!", "So many animals!"),
            ZooGuestReview.Topic.Comfortable => Word("시설이 편리했어요.", "Great facilities."),
            ZooGuestReview.Topic.GoodVisit => Word("또 놀러 오고 싶어요!", "I'd love to come back!"),
            _ => Word("조금 아쉬웠어요.", "I expected more.")
        };

        void RefreshGuestReport()
        {
            var data = herd.Data;
            var op = data.visits.ops;
            var rules = ZooOperatingRules.Current;
            long now = herd.Store.Now;
            string score = op.Reviews > 0 ? $"{op.OverallRating:0.00} / 5" : Word("첫 평가 대기","Awaiting feedback");
            ratingsTitle.text = Word("손님 만족도    ","Satisfaction    ") + score;
            int total = op.recent?.Count ?? 0;
            noReviews.gameObject.SetActive(total == 0);
            for (int i=0; i<reviewNotes.Length; ++i)
            {
                Show(reviewNotes[i], i < total);
                if (i >= total) continue;
                var row = op.recent[i];
                reviewNotes[i].text = ReviewText(row.topic);
                for (int j=0; j<5; ++j)
                    reviewStars[i,j].color = j < row.stars ? new Color32(244,157,24,255) : new Color32(208,216,197,255);
            }
            var f = op.fees;
            var retail = data.KioskExpenses();
            long spent = f.Total + op.transport + retail.supplies + retail.rent;
            string history = f.shops == 0 ? "" : Word($"이전 매점 수수료  −{f.shops:N0} G\n", $"Prior kiosk fees  −{f.shops:N0} G\n");
            string debt = retail.debt == 0 ? "" : Word($" · 미납 {retail.debt:N0} G", $" · Due {retail.debt:N0} G");
            accountsText.text = Word($"입장 수수료 {rules.ticketFeePercent}%   −{f.tickets:N0} G\n먹이 수수료 {rules.feedFeePercent}%   −{f.feed:N0} G\n여객선 운송료  −{op.transport:N0} G\n매점 재료비  −{retail.supplies:N0} G\n매점 관리비  −{retail.rent:N0} G{debt}\n{history}총 지출  {spent:N0} G",
                $"Tickets {rules.ticketFeePercent}%  −{f.tickets:N0} G\nFeed {rules.feedFeePercent}%  −{f.feed:N0} G\nFerries  −{op.transport:N0} G\nSupplies  −{retail.supplies:N0} G\nRent  −{retail.rent:N0} G{debt}\n{history}Total  {spent:N0} G");
            int cost = op.Fare(op.stopped ? data.visits.ship : data.visits.port);
            fareStatus.text = op.stopped ? Word($"잔액 부족으로 운항 중단\n{cost} G 확보 시 자동 재개",
                $"Ferry paused · Need {cost} G") : Word($"다음 운항  {cost} G    ·    첫 배 무료\n동물 입장료 가산  +{data.Management(now).AnimalTicket:N0} G",
                $"Next ferry  {cost} G   ·   First free\nExhibits  +{data.Management(now).AnimalTicket:N0} G");
            string demand = op.Satisfaction >= 75 ? Word("방문 증가","Higher turnout") :
                op.Satisfaction < 45 ? Word("방문 감소","Lower turnout") : Word("방문 보통","Normal turnout");
            ratingsCaption.text = op.Reviews == 0 ? Word("아직 등록된 평가가 없어요.", "No ratings yet.") :
                Word($"전체 평가 {op.Reviews:N0}건   ·   최근 평점 {op.Rating:0.00} / 5   ·   {demand}",
                    $"{op.Reviews:N0} ratings   ·   Recent score {op.Rating:0.00} / 5   ·   {demand}");
            guestCounts.text = Word($"쓰레기 {op.litter.Count}개   ·   배설물 {data.DungCount}개   ·   청소 중 {data.ActiveJanitors(now)}명\n쓰레기통은 길가에 놓고 눌러 이동하세요.",
                $"{op.litter.Count} litter   ·   {data.DungCount} droppings   ·   {data.ActiveJanitors(now)} cleaners\nPlace bins by a path. Tap a bin to move it.");
            Change(binBuy, op.storedBins > 0 ? Word($"보관 쓰레기통 배치  ·  {op.storedBins}개", $"Place stored bin  ·  {op.storedBins}") :
                Word($"쓰레기통 배치  ·  {rules.binCost} G", $"Place bin  ·  {rules.binCost} G"),
                ZooIcon.Broom, Emerald, Color.white, op.bins.Count < ZooOperations.MaxBins &&
                (op.storedBins > 0 || data.Gold >= rules.binCost));
        }

        void BeginBin(int index)
        {
            CloseServices();
            movingBin = index;
            if (!binPrompt)
            {
                binPrompt = ButtonAt(lifeUI, "Bin placement help", "", ZooIcon.Broom, 0, 0, 468, 53, Ink, Cream, EndBin, 18);
                Anchor(binPrompt, Bottom, new Vector2(0,165));
                binCancel = ButtonAt(lifeUI, "Cancel bin", Word("취소","Cancel"), ZooIcon.Cross,
                    0,0,155,54,Mist,Forest,EndBin,18);
                Anchor(binCancel, Bottom, new Vector2(0,95));
            }
            binPrompt.text = index < 0 ? Word("관람로 옆의 빈자리를 눌러 주세요","Tap a free spot beside a public path")
                : Word("옮길 길가를 눌러 주세요  ·  이동 무료","Tap another roadside spot · Free move");
            Show(binPrompt,true);
            Show(binCancel,true);
        }

        void EndBin()
        {
            movingBin = -2;
            if (binCancel) { Show(binPrompt,false); Show(binCancel,false); }
            tracking = false;
        }

        bool TapStreet(Vector2 screen)
        {
            if (page != Page.Home || !herd.Data.parkOpened || editing) return false;
            var op = herd.Data.visits.ops;
            if (SelectingBin)
            {
                if (!GroundPoint(screen,out var spot)) return true;
                if (!guests.Roads.TryBinSpot(spot, movingBin, out var anchor))
                {
                    Notify(Word("매점과 교차로를 피해 빈 길가를 눌러 주세요","Find a free verge away from stalls and crossings"));
                    return true;
                }
                if ((movingBin < 0 ? herd.Store.PlaceWasteBin(anchor) : herd.Store.MoveWasteBin(movingBin,anchor)))
                {
                    EndBin();
                    Notify(Word("쓰레기통을 배치했어요","Bin placed"));
                }
                else Notify(Word("다른 쓰레기통과 거리를 두고 잔액을 확인하세요","Leave space between bins and check your gold"));
                return true;
            }
            int Hit(List<Vector3> points, float y)
            {
                float best = 28 * canvas.scaleFactor;
                int index = -1;
                for (int i=0;i<points.Count;++i)
                {
                    var at = view.WorldToScreenPoint(points[i] + Vector3.up*y);
                    if (at.z <= 0) continue;
                    float distance = Vector2.Distance(at, screen);
                    if (distance >= best) continue;
                    index=i;
                    best=distance;
                }
                return index;
            }
            int pile = Hit(op.litter,.22f);
            if (pile >= 0)
            {
                int reward=ZooOperatingRules.Current.litterReward;
                Notify(herd.Store.CleanLitter(pile) ? Word($"길 청소  +{reward} G", $"Cleaned  +{reward} G") : SaveError);
                return true;
            }
            int bin = Hit(op.bins,.5f);
            if (bin < 0) return false;
            BeginBin(bin);
            return true;
        }

        void TickParkOperations()
        {
            if (!herd.Data.parkOpened) return;
            if (!experienceButton) BuildGuestButton();
            var op = herd.Data.visits.ops;
            void Sync(List<Transform> art, List<Vector3> spots, bool bin)
            {
                while (art.Count < spots.Count) art.Add(guests.StreetProp(bin));
                for (int i=0;i<art.Count;++i)
                {
                    bool active = !editing && i < spots.Count;
                    var item=art[i];
                    if (item.gameObject.activeSelf != active) item.gameObject.SetActive(active);
                    if (active && item.position != spots[i]) item.position=spots[i];
                }
            }
            Sync(streetCups,op.litter,false);
            Sync(streetBins,op.bins,true);
            bool home = !editing && page == Page.Home && !parkGuide && !FirstReturnOpen && !HuntReceiptOpen &&
                !ShelterBillOpen && !storageShade && !hiringShade && offer == null && !BondPanelOpen &&
                !awayShade && !shutter && !(hudMenu && hudMenu.gameObject.activeSelf);
            if (!home && SelectingBin) EndBin();
            bool visible = home && !SelectingBin && !OperationsOpen && dock.gameObject.activeSelf;
            Show(experienceButton,visible);
            float scale = wallet.localScale.x;
            experienceButton.transform.parent.localScale=wallet.localScale;
            Anchor(experienceButton,TL,new Vector2(20+(herd.Data.HasWork ? 474 : 112)*scale,-52-137*scale));
            bool feedback = visible && guests.ReviewUntil > Time.unscaledTime;
            Show(lastReview,feedback);
            if (feedback)
            {
                var at = view.WorldToScreenPoint(guests.ReviewLocation);
                lastReview.transform.parent.position = new Vector3(at.x, at.y, 0);
                if (op.recent != null && op.recent.Count > 0 && recentCountShown != op.Reviews)
                {
                    lastReview.text = $"{guests.LatestReview}  ·  {ReviewText(op.recent[0].topic)}";
                    recentCountShown = op.Reviews;
                }
            }
            if (OperationsOpen)
                operationsCard.localScale = Vector3.one * Mathf.Min(1f,(safe.rect.width-30)/operationsCard.sizeDelta.x,
                    (safe.rect.height-30)/operationsCard.sizeDelta.y);
            if (Time.unscaledTime >= refreshOps)
            {
                refreshOps = Time.unscaledTime + .5f;
                experienceButton.text = op.stopped ? Word("운항 중단  ·  잔액 부족","Ferry paused") :
                    op.Reviews == 0 ? Word("만족도  ·  평가 대기","No ratings yet") :
                    Word($"손님 평점  {op.OverallRating:0.00} / 5", $"Reviews  {op.OverallRating:0.00} / 5");
                if (OperationsOpen && !showingTrader) RefreshGuestReport();
            }
            TickTradingBoat(visible);
        }
        long recentCountShown;
    }
}
