using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        void DrawSiteCard()
        {
            var kind = siteKiosk?.kind ?? herd.Data.pendingKioskKind;
            int level = siteKiosk?.level ?? 1;
            bool rest = kind == ZooKioskKind.Rest, chosen = SiteChosen;
            int due = chosen ? placement.SiteBalance(shopCell.Value, kind, siteKiosk) : 0;
            int rate = chosen ? placement.PreviewServiceRate(Visits.kiosks, shopCell.Value, kind, level, siteKiosk)
                : ZooKiosk.Rate(kind, level);
            long lack = due - herd.Data.Gold;
            bool ready = chosen && lack <= 0;
            string site = chosen ? Word($"입점가 {placement.SitePrice(shopCell.Value, kind):N0} G", $"Site {placement.SitePrice(shopCell.Value, kind):N0} G") :
                Word($"입점가 {ZooKiosk.BuildCost}~{ZooKiosk.TopSitePrice} G", $"Site {ZooKiosk.BuildCost}–{ZooKiosk.TopSitePrice} G");
            int daily = chosen ? ZooKiosk.RentFor(placement.SitePrice(shopCell.Value, kind)) : 0;
            int today = chosen && siteKiosk != null ? siteKiosk.RelocationRent(Visits.KioskDay,
                placement.SitePrice(shopCell.Value, kind)) : 0;
            Summary(movingService ? Word("위치 변경", "RELOCATE") : siteKiosk != null ? Word("보관함   ·   재배치", "FROM STORAGE") :
                    Word("구매 완료   ·   배치 대기", "PURCHASED"),
                movingService ? Word("편의시설 이동", "Move service") : Word("편의시설 배치", "Place service"),
                ZooKiosk.NameOf(kind, ko) + $"  Lv.{level}",
                rest ? Word($"이용률 {rate}%  ·  무료", $"{rate}% chance  ·  Free") :
                chosen ? Word($"방문 확률 {rate}%  ·  {site}", $"Visits {rate}%  ·  {site}") : site,
                chosen ? lack > 0 ? Word($"{lack:N0} G 부족해요", $"Need {lack:N0} G more") :
                    rest ? Word("관람객이 무료로 이용해요", "Free for visitors") :
                    Word($"입점 차액 {due - today} G  ·  오늘 관리비 {today} G", $"Site balance {due - today} G  ·  Rent today {today} G") :
                    Word($"설치 가능한 길   {sites.Count}곳", $"{sites.Count} available sites"),
                rest ? Word("표시된 길을 누르거나 끌어 옮겨 주세요", "Tap or drag to a marked path") :
                    chosen ? Word($"매일 09시 관리비 {daily} G  ·  입점가의 10%\n처음 배치한 날은 무료예요.", $"Rent {daily} G at 09:00 daily · 10% of site price\nFirst placement day is free.") :
                    Word("입구 근처는 방문 확률과 입점가가 높아요.\n표시를 눌러 차액을 확인하세요.", "Busy sites near the entrance cost more. Tap a marker to check the cost."),
                movingService ? ZooIcon.Move : ZooIcon.Coin);
            if (lack > 0) prompt.color = Danger;
            Change(firstAction, movingService ? Word("이동 취소","Cancel") : Word("나중에 배치","Place later"),
                movingService ? ZooIcon.Cross : ZooIcon.Storage, Mist, Forest);
            Change(secondAction, Word("다시 선택","Reselect"), ZooIcon.Focus, Mist, Forest, chosen);
            string action = movingService ? Word("이동 완료", "Move here") : Word("설치 ", "Install ") + WorkTime(ZooWorkKind.Kiosk);
            Change(primary, due > 0 ? action + $"  ·  {due:N0} G" : action, lack > 0 ? ZooIcon.Lock : ZooIcon.Check,
                ready ? Emerald : Mist, ready ? Color.white : Faded, ready);
        }

        void DrawServiceCard()
        {
            var k = Visits.kiosks[shopIndex];
            int lv = k.level, cost = ZooKiosk.UpgradeCost(lv);
            bool rest = k.kind == ZooKioskKind.Rest;
            bool overdue = k.rent.debt > 0;
            int rate = ZooPlacement.ServiceRate(Visits.kiosks, k);
            int nextRate = cost > 0 ? placement.PreviewServiceRate(Visits.kiosks, k.cell, k.kind, lv + 1, k) : rate;
            Summary(page == Page.Service ? Word("편의시설 관리", "MANAGE SERVICE") :
                    Word($"편의 시설   {shopIndex + 1} / {Visits.kiosks.Count}", $"SERVICE   {shopIndex + 1} / {Visits.kiosks.Count}"),
                ZooKiosk.NameOf(k.kind, ko) + $"  Lv.{lv}",
                overdue ? Word("관리비 미납", "Rent overdue") :
                    !k.Serving ? Word("판매 중지", "Sales paused") :
                    Word(rest ? $"이용률  {rate}%" : $"방문 확률  {rate}%", $"Chance  {rate}%"),
                rest ? Word("무료 이용", "Free access") :
                    overdue ? Word($"납부 필요  {k.rent.debt:N0} G", $"Due  {k.rent.debt:N0} G") :
                    !k.Serving ? Word("재료 구매 후 진열", "Stock and display items") :
                    Word($"판매 가능  {k.Servings:N0}개", $"In stock  {k.Servings:N0}"),
                rest ? Word($"누적 이용 {k.orders:N0}명", $"{k.orders:N0} visits") :
                    Word($"판매 {k.orders:N0}건   ·   매출 {k.revenue:N0} G", $"{k.orders:N0} orders   ·   Gross {k.revenue:N0} G"),
                rest ? cost == 0 ? Word("최고 단계의 시설입니다", "Maximum level") :
                        Word($"강화 후 이용률  {nextRate}%", $"Next  {nextRate}% chance") :
                    Word($"매일 09시 관리비 {k.DailyRent} G  ·  입점가 {k.currentSite} G",
                        $"Daily rent {k.DailyRent} G at 09:00  ·  Site {k.currentSite} G"),
                rest ? ZooIcon.Leaf : ZooIcon.Shop);

            bool mapPage = page == Page.Service;
            bool canManage = !rest || cost > 0 && herd.Data.Gold >= cost;
            if (overdue || !k.Serving) subtitle.color = Danger;
            string manage = overdue ? Word("미납 정산", "Pay rent") :
                rest ? cost == 0 ? Word("최고 단계", "Max level") : Word("강화 ", "Upgrade ") + WorkTime(ZooWorkKind.KioskUpgrade) + $" · {cost} G" :
                mapPage ? Word("상품 관리", "Products") : Word("판매 상품 · 강화", "Products & upgrades");
            Change(mapPage ? manageService : primary, manage, rest ? ZooIcon.Upgrade : ZooIcon.Shop,
                canManage ? Honey : Mist, canManage ? Ink : Faded, canManage);
            if (mapPage)
            {
                Change(recallService, Word("회수하기", "Store"), ZooIcon.Storage, Mist, overdue ? Faded : Forest, !overdue);
                Change(primary, overdue ? Word("정산 후 이동 가능", "Pay to relocate") : Word("이동하기", "Move"),
                    overdue ? ZooIcon.Lock : ZooIcon.Move, overdue ? Mist : Emerald, overdue ? Faded : Color.white, !overdue);
            }
            else
            {
                Change(firstAction, Word("다음 시설","Next"), ZooIcon.Arrow, Mist, Forest, Visits.kiosks.Count > 1);
                Change(secondAction, Word("추가 설치","Build"), ZooIcon.Edit, Mist, Forest);
            }
        }

        void ManageService()
        {
            if (page != Page.Service || shopIndex >= Visits.kiosks.Count) return;
            if (Visits.kiosks[shopIndex].kind == ZooKioskKind.Rest) ConfirmTrade();
            else OpenRetail();
        }

        sealed class ProductRow
        {
            public Image plate;
            public Button button;
            public ZooGlyph mark;
            public Text name, price, interest, purchase, stock;
        }

        RectTransform retailShade, retailBox;
        readonly ProductRow[] goodsRows = new ProductRow[ZooKiosk.ProductOptions];
        Text retailHeading, retailSlots, retailRate, retailFee, retailTier, retailUpgrade, retailNote, retailBalance, retailSave;
        static readonly int[] supplyPacks = { 1, 5, 10, 50 };
        readonly Text[] packSelectors = new Text[supplyPacks.Length];
        int draftMenu, supplyPack;
        float retailWarningUntil;
        ZooKiosk menuKiosk;

        void OpenRetail()
        {
            if (retailShade || page is not (Page.Service or Page.Shops) || shopIndex >= Visits.kiosks.Count) return;
            var k = Visits.kiosks[shopIndex];
            if (k.kind == ZooKioskKind.Rest) return;
            tracking = false;
            menuKiosk = k;
            draftMenu = k.StockedMenu;
            supplyPack = 0;
            retailWarningUntil = 0;
            retailShade = At(safe, "Retail", Mid, 0, 0, 0, 0);
            retailShade.anchorMin = BL;
            retailShade.anchorMax = TR;
            var dim = Panel(retailShade, "Dismiss", Mid, 0, 0, 0, 0, new Color(.02f,.13f,.11f,.62f), 0, true);
            dim.anchorMin = BL;
            dim.anchorMax = TR;
            dim.GetComponent<Image>().raycastTarget = true;
            Action(dim, CloseRetail);
            dim.GetComponent<Button>().transition = Selectable.Transition.None;
            var sheet = retailBox = Panel(retailShade, "Products", Mid, 0, 0, 920, 570, Cream, 32);
            Glyph(sheet, ZooIcon.Shop, -407, 234, 41, Forest);
            retailHeading = Copy(sheet, "", -175, 234, 386, 49, 29, Ink);
            retailBalance = Copy(sheet, "", 225, 234, 266, 39, 22, Forest, TextAnchor.MiddleRight);
            var close = Panel(sheet, "Close", Mid, 407, 234, 50, 50, Mist, 25);
            Glyph(close, ZooIcon.Cross, 0, 0, 24, Forest);
            Action(close, CloseRetail);
            retailSlots = Copy(sheet, "", -341, 171, 178, 36, 21, Forest);
            Copy(sheet, Word("구매 수량", "Quantity"), -176, 171, 126, 34, 18, Faded, TextAnchor.MiddleRight);
            for (int i = 0; i < packSelectors.Length; i++)
            {
                int index = i;
                var choice = Panel(sheet, "Buy " + supplyPacks[i], Mid, -69 + i * 62, 171, 55, 42, Mist, 14);
                packSelectors[i] = Copy(choice, supplyPacks[i].ToString(), 0, 0, 51, 38, 19, Forest, TextAnchor.MiddleCenter);
                Action(choice, () => { supplyPack = index; RefreshRetail(); });
            }
            for (int i = 0; i < goodsRows.Length; i++)
            {
                int index = i;
                int y = 105 - i * 67;
                var box = Panel(sheet, "Display " + (i + 1), Mid, -244, y, 374, 59, Mist, 18);
                Action(box, () => ToggleProduct(index));
                goodsRows[i] = new ProductRow
                {
                    plate = box.GetComponent<Image>(),
                    button = box.GetComponent<Button>(),
                    mark = Glyph(box, ZooIcon.Check, -159, 0, 24, Color.white),
                    name = Copy(box, "", -54, 11, 164, 27, 19, Ink),
                    stock = Copy(box, "", -54, -13, 164, 24, 16, Ink),
                    price = Copy(box, "", 99, 11, 146, 27, 18, Ink, TextAnchor.MiddleRight),
                    interest = Copy(box, "", 99, -13, 146, 24, 16, Forest, TextAnchor.MiddleRight),
                    purchase = ButtonAt(sheet, "Restock " + (i + 1), "", ZooIcon.Coin,
                        48, y, 194, 59, Honey, Ink, () => BuySupplies(index), 18)
                };
            }
            var panel = Panel(sheet, "Daily operations", Mid, 299, -1, 265, 393, Mist, 23, true);
            Copy(panel, Word("예상 방문 확률", "Visit chance"), 0, 158, 237, 34, 19, Forest, TextAnchor.MiddleCenter);
            retailRate = Copy(panel, "", 0, 113, 236, 57, 38, Ink, TextAnchor.MiddleCenter);
            retailFee = Copy(panel, "", 0, 43, 242, 85, 17, Forest, TextAnchor.MiddleCenter);
            Panel(panel, "Rule", Mid, 0, -12, 219, 2, new Color32(191,218,190,255), 1, true);
            retailTier = Copy(panel, "", 0, -65, 235, 89, 17, Ink, TextAnchor.MiddleCenter);
            retailUpgrade = ButtonAt(panel, "Upgrade or pay", "", ZooIcon.Upgrade, 0, -144, 231, 59, Honey, Ink, UpgradeRetail, 19);
            retailNote = Copy(sheet, "", -143, -236, 575, 60, 18, Faded);
            retailSave = ButtonAt(sheet, "Save display", Word("진열 저장", "Save display"), ZooIcon.Check,
                299, -236, 265, 58, Emerald, Color.white, SaveProducts, 22);
            RefreshRetail();
        }

        void CloseRetail()
        {
            tracking = false;
            if (!retailShade) return;
            retailShade.gameObject.SetActive(false);
            Destroy(retailShade.gameObject);
            retailShade = null;
            menuKiosk = null;
        }

        void RefreshRetail()
        {
            var k = menuKiosk;
            if (k == null || page is not (Page.Service or Page.Shops) ||
                shopIndex >= Visits.kiosks.Count || Visits.kiosks[shopIndex] != k)
            {
                CloseRetail();
                return;
            }
            retailBox.localScale = Vector3.one * Mathf.Clamp(Mathf.Min((safe.rect.width - 32) / 920,
                (safe.rect.height - 32) / 570), .35f, 1f);
            int level = k.level;
            long gold = herd.Data.Gold, debt = k.rent.debt;
            int pack = supplyPacks[supplyPack];
            retailHeading.text = $"{ZooKiosk.NameOf(k.kind, ko)}  Lv.{level}";
            retailBalance.text = $"{gold:N0} G";
            int count = ZooKiosk.CountProducts(draftMenu);
            retailSlots.text = Word($"진열  {count} / {level}종", $"Display  {count} / {level}");
            for (int i = 0; i < packSelectors.Length; i++)
                Style(packSelectors[i], i == supplyPack ? Emerald : Mist, i == supplyPack ? Color.white : Forest, debt == 0);
            int stocked = k.Available(draftMenu);
            int rate = debt > 0 || stocked == 0 ? 0 :
                placement.PreviewServiceRate(Visits.kiosks, k.cell, k.kind, level, k, stocked);
            retailRate.text = debt > 0 ? Word("영업 중지", "Paused") :
                stocked == 0 ? Word("진열 대기", "No display") : $"{rate}%";
            retailRate.color = debt > 0 ? Danger : Ink;
            bool paired = ZooPlacement.PairedService(Visits.kiosks, k.cell, k.kind, k);
            int site = placement.GateBonus(k.cell, k.kind);
            int baseRate = ZooKiosk.Rate(k.kind, level);
            retailFee.text = Word($"기본 {baseRate}% · 위치 {site:+0;-0;0}%p", $"Base {baseRate}% · Site {site:+0;-0;0}pp") +
                (paired ? Word("\n쉼터 보너스 +10%p", "\nShade +10pp") : "") +
                Word($"\n매일 09시 관리비 {k.DailyRent} G", $"\nDaily rent {k.DailyRent} G at 09:00");
            int cost = ZooKiosk.UpgradeCost(level);
            retailTier.color = debt > 0 ? Danger : Ink;
            retailTier.text = debt > 0 ? Word($"관리비 미납 {debt:N0} G\n납부 후 영업을 재개해요.",
                $"Overdue {debt:N0} G\nPay to resume sales.") :
                cost == 0 ? Word("최고 단계입니다", "Maximum level") :
                Word($"강화 후 {level + 1}종 진열\n방문 확률 +3%p · 판매가 +20 G",
                    $"Next  {level + 1} products\nVisits +3pp · Prices +20 G");
            bool allowed = debt > 0 ? gold >= debt : cost > 0 && gold >= cost;
            string action = debt > 0 ? Word($"납부 {debt:N0} G", $"Pay {debt:N0} G") :
                cost == 0 ? Word("최고 단계", "Max level") : Word("강화 ", "Upgrade ") + WorkTime(ZooWorkKind.KioskUpgrade) + $" · {cost:N0} G";
            Change(retailUpgrade, action, !allowed ? ZooIcon.Lock : debt > 0 ? ZooIcon.Coin : ZooIcon.Upgrade,
                allowed ? Honey : Pale, allowed ? Ink : Faded, allowed);
            for (int i = 0; i < goodsRows.Length; i++)
            {
                var row = goodsRows[i];
                var item = ZooKiosk.Item(k.kind, i);
                int stock = k.OnHand(i);
                bool on = (draftMenu & (1 << i)) != 0, locked = i >= level + 2;
                var tint = on ? Color.white : locked ? Faded : Forest;
                row.plate.color = on ? Emerald : locked ? Pale : Mist;
                row.mark.icon = on ? ZooIcon.Check : locked ? ZooIcon.Lock : ZooIcon.Tag;
                row.mark.color = on ? Honey : tint;
                row.mark.SetVerticesDirty();
                row.button.interactable = !locked && debt == 0;
                row.name.text = item.Name(ko);
                row.stock.text = locked ? Word($"Lv.{i - 1}에 해금", $"Unlock at Lv.{i - 1}") :
                    stock == 0 ? Word("재고 없음", "Sold out") : Word($"재고 {stock:N0}개", $"Stock {stock:N0}");
                row.price.text = Word($"판매 {ZooKiosk.ProductPrice(k.kind, i, level)} G", $"Sell {ZooKiosk.ProductPrice(k.kind, i, level)} G");
                row.interest.text = Word($"원가 {item.cost} G", $"Cost {item.cost} G") +
                    (item.demand == 0 ? "" : $" · {item.demand:+0;-0}%p");
                row.name.color = row.price.color = row.interest.color = tint;
                row.stock.color = locked || stock > 0 ? tint : on ? Honey : Danger;
                int price = item.cost * pack;
                bool full = stock + pack > ZooKiosk.MaxStock;
                bool canBuy = !locked && !full && debt == 0 && gold >= price;
                string label = locked ? $"Lv.{i - 1}" : full ? Word("수량 초과", "Over limit") :
                    Word($"구매 {price:N0} G", $"Buy {price:N0} G");
                Change(row.purchase, label, locked ? ZooIcon.Lock : ZooIcon.Coin,
                    canBuy ? Honey : Pale, canBuy ? Ink : Faded, canBuy);
            }
            bool canSave = debt == 0 && stocked != 0 && stocked == draftMenu;
            Change(retailSave, Word("진열 저장", "Save display"), ZooIcon.Check,
                canSave ? Emerald : Mist, canSave ? Color.white : Faded, canSave);
            if (Time.unscaledTime < retailWarningUntil) return;
            retailNote.color = debt > 0 ? Danger : Faded;
            retailNote.text = debt > gold ? Word($"관리비를 내려면 {debt - gold:N0} G가 더 필요해요.", $"Need {debt - gold:N0} G more for rent.") :
                debt > 0 ? Word("미납 금액을 정산한 뒤 상품 관리와 이동이 가능해요.", "Pay the overdue rent before restocking or moving.") :
                Word("재료를 구매한 뒤 진열할 상품을 선택하고 저장하세요.\n판매할 때마다 재고가 1개씩 줄어요. 재료 구매는 즉시 결제돼요.",
                    "Buy supplies, select items and save the display. Each sale uses one unit. Supplies are charged immediately.");
        }

        void BuySupplies(int index)
        {
            if (!retailShade || menuKiosk == null || menuKiosk.rent.debt != 0) return;
            int amount = supplyPacks[supplyPack];
            var k = menuKiosk;
            if (!herd.Store.BuyKioskStock(k, index, amount)) { RetailWarning(SaveError); return; }
            draftMenu = k.Available(draftMenu);
            if (ZooKiosk.CountProducts(draftMenu) < k.level) draftMenu |= 1 << index;
            retailWarningUntil = 0;
            UpdateLifeUI();
        }

        void RetailWarning(string message)
        {
            retailWarningUntil = Time.unscaledTime + 2.4f;
            retailNote.text = message;
            retailNote.color = Danger;
        }

        void ToggleProduct(int index)
        {
            if (!retailShade || index >= menuKiosk.level + 2 || menuKiosk.rent.debt > 0) return;
            if (menuKiosk.OnHand(index) == 0 && (draftMenu & (1 << index)) == 0)
            {
                RetailWarning(Word("이 상품의 재료를 먼저 구매해 주세요.", "Buy supplies for this item first."));
                return;
            }
            int next = menuKiosk.level == 1 ? 1 << index : draftMenu ^ (1 << index);
            if (!menuKiosk.AllowsProducts(next))
            {
                RetailWarning(next == 0 ? Word("상품을 한 가지 이상 선택해 주세요.", "Select at least one product.") :
                    Word("판매 칸이 가득 찼어요.\n다른 상품을 해제한 후 선택해 주세요.", "Remove an item before adding another."));
                return;
            }
            draftMenu = next;
            retailWarningUntil = 0;
            RefreshRetail();
        }

        void UpgradeRetail()
        {
            if (!retailShade || Time.unscaledTime < purchaseTime + .42f) return;
            var k = menuKiosk;
            bool paying = k.rent.debt > 0;
            if (!paying && herd.Data.HasWork) { ShowConstruction(); return; }
            if (!(paying ? herd.Store.PayKioskRent(k) : herd.Store.UpgradeKiosk(k))) { RetailWarning(SaveError); return; }
            retailWarningUntil = 0;
            purchaseTime = Time.unscaledTime;
            if (!paying) { CloseRetail(); WorkStarted(); return; }
            UpdateLifeUI();
        }

        void SaveProducts()
        {
            if (!retailShade) return;
            if (menuKiosk.rent.debt > 0 || draftMenu == 0 || menuKiosk.Available(draftMenu) != draftMenu)
            {
                RefreshRetail();
                return;
            }
            if (!herd.Store.SetKioskMenu(menuKiosk, draftMenu))
            {
                RetailWarning(SaveError);
                return;
            }
            CloseRetail();
            UpdateLifeUI();
            Notify(Word("이 매점의 판매 상품을 저장했어요", "Products saved for this kiosk."));
        }
    }
}
