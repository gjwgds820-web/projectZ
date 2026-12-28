using UnityEngine;
using UnityEngine.UI;
using Habitat = ProjectZ.MapAuthoring.HabitatEnvironment;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        sealed partial class Storefront
        {
            static Color FeedTint(ZooKeeperFeed feed) => feed.Environment switch
            {
                Habitat.Grassland => Apricot,
                Habitat.Forest => Lime,
                _ => Sea
            };

            static void FeedArt(RawImage picture, ZooKeeperFeed feed)
            {
                var bag = picture.GetComponentInChildren<ZooFeedBag>(true);
                picture.enabled = feed == null;
                if (feed == null)
                {
                    if (bag) bag.enabled = false;
                    return;
                }
                if (!bag)
                {
                    var art = At(picture.transform, "Feed bag", Mid, 0, 0, 0, 0);
                    art.anchorMin = BL;
                    art.anchorMax = TR;
                    bag = art.gameObject.AddComponent<ZooFeedBag>();
                    bag.raycastTarget = false;
                }
                bag.enabled = true;
                bag.Set(feed);
            }

            int FeedOrderLimit(ZooKeeperFeed feed) => ZooStore.MaxKeeperFeed - park.herd.Data.FeedCount(feed);

            readonly int[] shownFeed = new int[ZooKeeperFeed.Types];

            // The park keeps running while the shop is open. A keeper can change
            // the stock and order limit without changing either wallet balance.
            bool FeedStockChanged()
            {
                if (department != Department.Zoo || section is not (Shelf.Feed or Shelf.All)) return false;
                var stock = park.herd.Data.feedStock;
                bool changed = false;
                for (int i = 0; i < stock.Length; ++i)
                {
                    if (shownFeed[i] == stock[i]) continue;
                    shownFeed[i] = stock[i];
                    changed = true;
                }
                if (!changed) return false;
                foreach (var tile in shown)
                    if (tile.Item.Feed != null) PaintFeed(tile);
                return selected?.Feed != null;
            }

            void PaintFeed(Tile tile)
            {
                var feed = tile.Item.Feed;
                tile.Badge.text = $"×{park.herd.Data.FeedCount(feed):N0}";
                tile.State.text = $"{feed.Price} G  ·  +{feed.FullnessGain}%";
                tile.State.color = Ink;
                tile.Label.GetComponent<ZooPlate>().color = new Color32(255,234,173,255);
            }

            void FeedDetail(ZooKeeperFeed feed)
            {
                int available = FeedOrderLimit(feed);
                int count = park.herd.Data.FeedCount(feed);
                bool full = available <= 0;
                int price = feed.Price * orderCount;
                long remaining = balance - price;
                bool shortfall = !purchased && remaining < 0;
                bool enabled = purchased || !shortfall && !full && available >= orderCount;
                category.text = T("동물원   /   사료   ·   ", "Zoo   /   Feed   ·   ") +
                    (purchased ? T("구매 완료","Purchased") : T("상품 상세","Details"));
                effectRow.gameObject.SetActive(true);
                info.gameObject.SetActive(false);
                effectDescription.text = T($"1개당 포만감 +{feed.FullnessGain}%  ·  게임 1시간마다 −1%",
                    $"+{feed.FullnessGain}% fullness per portion  ·  −1% per game hour");
                ShowQuantity(!purchased && !full);
                less.interactable = orderCount > 1;
                more.interactable = orderCount < available && remaining >= feed.Price;
                amount.text = T($"{orderCount:N0}개", $"×{orderCount:N0}");
                effect.text = purchased ? T($"사료 {orderCount:N0}개 구매 완료   ·   보유 {count:N0}개",
                    $"Bought {orderCount:N0}   ·   In stock {count:N0}") :
                    full ? T("사료 재고가 가득 찼어요", "Stock limit reached") :
                    T($"보유 {count:N0} → {count+orderCount:N0}개", $"Stock {count:N0} → {count+orderCount:N0}");
                warning.color = Faded;
                warning.text = T($"개당 {feed.Price} G  ·  해당 사육장에서 높은 등급부터 사용해요",
                    $"{feed.Price} G each  ·  Matching habitats use the best grade first");
                cost.text = $"{price:N0} G";
                total.color = shortfall && !full ? Danger : Forest;
                total.text = purchased || full ? T($"보유 골드  {balance:N0} G", $"Balance  {balance:N0} G") :
                    shortfall ? T($"{-remaining:N0} G 부족", $"Need {-remaining:N0} G more") :
                    T($"구매 후  {remaining:N0} G", $"After purchase  {remaining:N0} G");
                Change(secondary,T("닫기","Close"),ZooIcon.Cross,Mist,Forest);
                string label = purchased ? T("확인","OK") : full ? T("재고 가득 참","Stock full") :
                    shortfall ? T("골드 부족","Not enough gold") : T($"{amount.text} 구매", $"Buy {amount.text}");
                Change(confirm, label, purchased ? ZooIcon.Check : ZooIcon.Shop, enabled ? Emerald : Mist,
                    enabled ? Color.white : Faded, enabled);
            }

            void ConfirmFeedPurchase()
            {
                if (purchased) { Back(); return; }
                var feed = selected.Feed;
                if (orderCount <= 0 || orderCount > FeedOrderLimit(feed) || park.herd.Data.Gold < feed.Price * orderCount)
                {
                    RefreshDetail();
                    return;
                }
                if (!park.herd.Store.BuyKeeperFeed(feed, orderCount))
                {
                    warning.text = park.SaveError;
                    warning.color = Danger;
                    return;
                }
                Purchased();
            }
        }
    }
}
