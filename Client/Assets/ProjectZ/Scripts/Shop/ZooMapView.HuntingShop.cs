using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Kind = ProjectZ.MapAuthoring.MapFacilityKind;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        sealed partial class Storefront
        {
            RectTransform quantity, effectRow;
            Text amount, effectDescription;
            Button less, more;
            int orderCount;
            HuntingInventory Bag => park.herd.Data.hunting;

            bool Locked(HuntingOffer offer) => !Bag.Unlocked(offer,park.herd.Data.zooLevel);
            bool Owned(HuntingOffer offer) => !offer.Consumable && Bag.Count(offer) > 0;
            string Units(HuntingOffer offer, int n) => offer.Shelf == HuntingShelf.Ammo
                ? T($"{n:N0}발",n == 1 ? "1 shot" : $"{n:N0} shots") : T($"{n:N0}개",n == 1 ? "1 item" : $"{n:N0} items");

            void PaintHunt(Tile tile)
            {
                var offer = tile.Item.Hunt;
                bool owned = Owned(offer), locked = Locked(offer);
                bool nextIsland = offer.Ground && !owned && !locked;
                int count = Bag.Count(offer);
                tile.Badge.transform.parent.gameObject.SetActive(nextIsland || offer.Consumable && count > 0);
                tile.Badge.text = nextIsland ? T("다음 지역","Next") : Units(offer,count);
                tile.State.text = owned ? (offer.Ground ? T("개방 완료","Open") : T("보유 중","Owned")) :
                    locked ? $"Lv.{offer.RequiredLevel}" :
                    offer.Shelf == HuntingShelf.Ammo ? T($"1발  {offer.Price} G",$"×1   {offer.Price} G") : Cost(tile.Item);
                tile.State.color = owned ? Color.white : locked ? Faded : Ink;
                tile.Symbol.icon = owned ? ZooIcon.Check : locked ? ZooIcon.Lock : ZooIcon.Coin;
                tile.Symbol.color = owned ? Mint : Forest;
                tile.Symbol.SetVerticesDirty();
                tile.Label.GetComponent<ZooPlate>().color = owned ? Emerald : locked ? Mist : nextIsland ? Honey : new Color32(255,234,173,255);
            }

            void BuildQuantity()
            {
                effectRow = At(popup,"Item effect",Mid,0,-46,452,40);
                var badge = Panel(effectRow,"Effect label",Mid,-195,0,62,32,Emerald,16,true);
                park.Copy(badge,T("효과","Effect"),0,1,56,28,17,Milk,TextAnchor.MiddleCenter);
                effectDescription = park.Copy(effectRow,"",38,1,377,39,19,Ink);
                effectRow.gameObject.SetActive(false);
                quantity = At(popup,"Quantity",Mid,130,-88,192,44);
                Button Step(string id,float x,string sign,int delta)
                {
                    var button = Panel(quantity,id,Mid,x,0,48,41,Mist,17);
                    park.Copy(button,sign,0,1,44,40,28,Forest,TextAnchor.MiddleCenter);
                    Action(button,()=> { orderCount = Mathf.Clamp(orderCount+delta,1,selected.Hunt.MaxPurchase); RefreshDetail(); });
                    return button.GetComponent<Button>();
                }
                less = Step("Less",-72,"−",-1);
                more = Step("More",72,"+",1);
                amount = park.Copy(quantity,"",0,1,94,40,21,Ink,TextAnchor.MiddleCenter);
                quantity.gameObject.SetActive(false);
            }

            void SetHuntRows(HuntingOffer offer)
            {
                bool equipment = offer != null && !offer.Ground;
                effectRow.gameObject.SetActive(equipment);
                info.gameObject.SetActive(!equipment);
                if (equipment) effectDescription.text = offer.Effect(park.ko);
                bool stepper = offer != null && offer.MaxPurchase > 1 && !purchased && !Locked(offer);
                quantity.gameObject.SetActive(stepper);
                effect.rectTransform.anchoredPosition = new Vector2(stepper ? -105 : 0,-88);
                effect.rectTransform.sizeDelta = new Vector2(stepper ? 242 : 455,36);
                effect.alignment = stepper ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            }

            void HuntDetail(HuntingOffer offer)
            {
                bool owned = Owned(offer), locked = Locked(offer), bought = purchased || owned;
                bool transport = park.herd.Data.IsInstalled(Kind.Transport);
                int count = Bag.Count(offer), price = orderCount*offer.Price;
                long left = balance - price;
                bool shortfall = !bought && !locked && left < 0;
                string status = purchased ? T("구매 완료","Purchased") : owned ?
                    (offer.Ground ? T("개방 완료","Open") : T("보유 중","Owned")) :
                    locked ? T("잠김","Locked") : T("상품 상세","Details");
                category.text = T("사냥터","Hunting") + "   /   " + Name(selected.Section) + "   ·   " + status;
                SetHuntRows(offer);
                warning.color = Faded;
                if (offer.Ground)
                {
                    info.text = offer.Effect(park.ko);
                    effect.text = T("한 번 개방하면 입장료 없이 다시 방문할 수 있어요","Open once and return free of charge");
                    string previous = HuntingShop.GroundName(offer.Variant-2,park.ko);
                    warning.text = locked ? T($"{previous}을 먼저 개방해 주세요","Open "+previous+" first") :
                        !transport ? T("사냥터에 가려면 수송소를 배치해 주세요","Place the transport station to travel") :
                        T("사냥 준비 화면에서 지역을 다시 선택할 수 있어요","Switch islands before departure");
                }
                else if (offer.Consumable)
                {
                    less.interactable = orderCount>1;
                    more.interactable = orderCount<offer.MaxPurchase && balance >= price + offer.Price;
                    amount.text = Units(offer,orderCount);
                    effect.text = bought ? T($"{amount.text} 구매 완료  ·  현재 보유 {Units(offer,count)}",
                        $"Bought {amount.text}  ·  Now {Units(offer,count)}") :
                        T("보유  ","Stock  ")+Units(offer,count)+"   →   "+Units(offer,count+orderCount);
                    warning.text = offer.Shelf == HuntingShelf.Ammo ?
                        T($"1발당 {offer.Price:N0} G",$"{offer.Price:N0} G per shot") :
                        offer.Tool == HuntingCaptureTool.Bait && (offer.Variant == (int)HuntingFieldItemKind.LightAlpha ||
                        offer.Variant == (int)HuntingFieldItemKind.LightBeta) ?
                        T("야간에 출발해야 유인 효과가 있어요  ·  1회용","Night departures only  ·  Single use") :
                        T("사용할 때마다 1개씩 소모해요","One item is spent per use");
                }
                else
                {
                    effect.text = T("한 번 구매하면 계속 사용할 수 있어요","Yours to keep after purchase");
                    warning.text = T("사냥 준비 화면에서 로프를 선택하세요","Choose your rope before departure");
                }
                bool needsLevel = locked && park.herd.Data.zooLevel<offer.RequiredLevel;
                if(needsLevel) warning.text=T($"동물원 Lv.{offer.RequiredLevel}부터 구매할 수 있어요",$"Available at zoo Lv.{offer.RequiredLevel}");
                cost.text = owned && !purchased ? status : $"{price:N0} G";
                total.text = bought || locked ? T($"보유 골드  {balance:N0} G",$"Balance  {balance:N0} G") :
                    shortfall ? T($"{-left:N0} G 부족",$"Need {-left:N0} G more") : T($"구매 후  {left:N0} G",$"After purchase  {left:N0} G");
                total.color = shortfall ? Danger : Forest;
                Change(secondary,T("닫기","Close"),ZooIcon.Cross,Mist,Forest);
                bool enabled = !locked && !shortfall;
                string label = owned && offer.Ground ? (transport ? T("출발 준비","Prepare") : T("수송소 보기","View transit")) :
                    bought ? T("확인","OK") : needsLevel ? T($"동물원 Lv.{offer.RequiredLevel} 필요",$"Requires zoo Lv.{offer.RequiredLevel}") : locked ? T("이전 지역 필요","Locked") :
                    shortfall ? T("골드 부족","Not enough gold") : offer.Ground ? T("사냥터 구매","Buy island") :
                    offer.Shelf == HuntingShelf.Ammo ? T($"{amount.text} 구매",$"Buy {amount.text}") : T("구매하기","Buy");
                Change(confirm,label,!enabled ? ZooIcon.Lock : owned && offer.Ground ? ZooIcon.Map :
                    bought ? ZooIcon.Check : ZooIcon.Shop,enabled?Emerald:Mist,enabled?Color.white:Faded,enabled);
            }

            bool BuyHunt(HuntingOffer offer)
            {
                if (purchased || Owned(offer))
                {
                    if (offer.Ground && park.herd.Data.IsInstalled(Kind.Transport)) Return(ShopReturn.Depart);
                    else
                    {
                        Back();
                        if (offer.Ground) { Switch(Department.Zoo); Choose(Shelf.Buildings); Detail(Catalogue.First(p=>p.Facility==Kind.Transport)); }
                    }
                    return false;
                }
                if (Locked(offer) || park.herd.Data.Gold < orderCount * offer.Price) { RefreshDetail(); return false; }
                if (park.herd.Store.PurchaseHunting(offer.Key,orderCount)) return true;
                warning.text = park.SaveError;
                warning.color = Danger;
                return false;
            }
        }
    }
}
