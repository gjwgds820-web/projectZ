using UnityEngine;
using UnityEngine.UI;
using Kind = ProjectZ.MapAuthoring.MapFacilityKind;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        sealed partial class Storefront
        {
            RectTransform dialog, popup;
            Text category, heading, info, effect, cost, total, warning, secondary, confirm;
            RawImage model;
            ZooGlyph paymentSymbol;
            Product selected;
            bool purchased, space;
            float lastPurchase = -1;

            void BuildPopup()
            {
                dialog = Panel(canvas.transform,"Product overlay",Mid,0,0,0,0,new Color(.02f,.13f,.11f,.62f),0,true);
                dialog.anchorMin = BL; dialog.anchorMax = TR;
                dialog.GetComponent<Image>().raycastTarget = true;
                popup = Panel(dialog,"Product details",Mid,0,0,514,632,Milk,34);
                category = park.Copy(popup,"",-53,275,344,31,17,Emerald);
                heading = park.Copy(popup,"",-43,234,364,57,33,Ink);
                var dismiss = Panel(popup,"Close details",Mid,196,255,54,54,Mist,26);
                Glyph(dismiss,ZooIcon.Cross,0,0,23,Forest);
                Action(dismiss,Back);

                Panel(popup,"Sky",Mid,0,89,460,218,Sea,23,true);
                var backdrop = At(popup,"Park",Mid,0,89,460,218).gameObject.AddComponent<ZooShopScenery>();
                backdrop.raycastTarget = false;
                model = At(popup,"Model",Mid,0,90,271,203).gameObject.AddComponent<RawImage>();
                model.raycastTarget = false;
                info = park.Copy(popup,"",0,-52,455,40,22,Ink,TextAnchor.MiddleCenter);
                effect = park.Copy(popup,"",0,-88,455,36,18,Faded,TextAnchor.MiddleCenter);
                var receipt = Panel(popup,"Order",Mid,0,-152,452,65,Mist,20,true);
                paymentSymbol = Glyph(receipt,ZooIcon.Coin,-194,0,31,Honey);
                cost = park.Copy(receipt,"",-112,1,119,37,22,Ink);
                total = park.Copy(receipt,"",89,1,229,37,19,Forest,TextAnchor.MiddleRight);
                warning = park.Copy(popup,"",0,-205,454,32,17,Faded,TextAnchor.MiddleCenter,false);
                secondary = park.ButtonAt(popup,"Keep or cancel","",ZooIcon.Cross,-140,-258,169,65,Mist,Forest,Secondary,21);
                confirm = park.ButtonAt(popup,"Confirm","",ZooIcon.Shop,91,-258,266,65,Emerald,Color.white,Confirm,23);
                BuildQuantity();
                dialog.gameObject.SetActive(false);
            }

            void Detail(Product item)
            {
                if (returning || dialog.gameObject.activeSelf) return;
                selected = item;
                purchased = false;
                if (plotList) plotList.gameObject.SetActive(false);
                if (deduction) deduction.gameObject.SetActive(false);
                cost.gameObject.SetActive(true);
                debit = 0;
                money.color = Milk;
                money.rectTransform.localScale = Vector3.one;
                money.text = $"{balance:N0} G";
                space = !item.Special && item.Hunt == null && park.CanPlace(item);
                paymentSymbol.icon = item.Gems > 0 ? ZooIcon.Diamond : ZooIcon.Coin;
                paymentSymbol.SetVerticesDirty();
                heading.text = park.ProductName(item);
                model.rectTransform.sizeDelta = new Vector2(271,203);
                model.uvRect = new Rect(0,0,1,1);
                model.rectTransform.anchoredPosition = new Vector2(0,item.Facility==Kind.Transport ? 76 : 92);
                if (item.Hunt != null)
                {
                    orderCount = 1;
                    item.Hunt.Art(model);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                SetHuntRows(null);
                if (item.Land)
                {
                    PlotDetail(item);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                if (item.Special)
                {
                    RewardArt(model,ArtIndex(item),212);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                model.texture = Resources.Load<Texture2D>("ZooShop/"+item.Sku);
                info.text = item.Facility switch
                {
                    Kind.StaffOffice => T("사육사를 채용하고 사육장에 배정해요","Hire keepers and assign them to habitats"),
                    Kind.RestRoom => T("직원의 근무와 휴식 현황을 확인해요","Check staff work and rest schedules"),
                    Kind.Transport => T("동물원에서 사냥터로 출발할 수 있어요","Travel from the zoo to the hunting ground"),
                    Kind.Shelter => T("귀환한 동물을 임시로 보호해요","Provide temporary care for returning animals"),
                    _ => item.Prop ? T("빈 땅에 배치해 동물원을 꾸며요","Decorate a free patch of grass") :
                        T("관람로를 지나는 손님에게 간식을 팔아요","Sell snacks to visitors along a path")
                };
                effect.text = item.Facility switch
                {
                    Kind.StaffOffice => T("첫 채용 무료  ·  사육장마다 1명","First hire free  ·  One keeper per habitat"),
                    Kind.RestRoom => T($"침대 {park.Building(Kind.RestRoom).facility.capacity}개  ·  12시간 교대","Two beds  ·  12-hour shifts"),
                    Kind.Transport => T("기본 사냥터  ·  배치 후 바로 출발 가능","Starter area  ·  Available once placed"),
                    Kind.Shelter => T($"정원 {park.shelterLimit}마리  ·  한 마리당 누적 12시간",$"{park.shelterLimit} spaces  ·  12 h total per animal"),
                    _ => item.Prop ? T("장식용  ·  배치한 뒤 추가 구매 가능","Cosmetic  ·  Place to buy another") :
                        T($"구매율 {ZooKiosk.Chance(1)}%  ·  1건당 {ZooKiosk.Price(1)} G  ·  여러 곳에 설치 가능",
                          $"{ZooKiosk.Chance(1)}% chance  ·  {ZooKiosk.Price(1)} G each  ·  Repeatable")
                };
                dialog.gameObject.SetActive(true);
                RefreshDetail();
            }

            bool FromStorage(Product item, bool inDialog = true) => park.Stored(item) &&
                (!item.Land || section == Shelf.Stored || inDialog && purchased && selected == item ||
                    !park.herd.Store.CanBuyLand(item.Environment.Value));

            void RefreshDetail()
            {
                var item = selected;
                if (item.Special) { SpecialDetail(item); return; }
                if (item.Hunt != null) { HuntDetail(item.Hunt); return; }
                bool live = park.Operating(item), stored = FromStorage(item);
                string status = purchased ? T("구매 완료","Purchased") : stored ? T("보관 중","In storage") :
                    live ? T("운영 중","Open") : T("상품 상세","Details");
                category.text = (department==Department.Zoo?T("동물원","Zoo"):T("사냥터","Hunting")) +
                    "   /   " + Name(item.Section) + "   ·   " + status;
                long remaining = balance-item.Price;
                bool buy = !live && !stored;
                bool shortfall = buy && remaining<0;
                bool allowed = !shortfall && !(stored && !space);
                cost.text = buy || purchased ? Cost(item) : status;
                total.text = !buy ? T($"보유 골드  {balance:N0} G",$"Balance  {balance:N0} G") :
                    shortfall ? T($"{-remaining:N0} G 부족","Need "+(-remaining).ToString("N0")+" G more") :
                    T($"구매 후  {remaining:N0} G",$"After purchase  {remaining:N0} G");
                total.color = shortfall ? Danger : Forest;
                warning.color = Faded;
                warning.text = live ? T("이미 배치했어요","Already placed") :
                    !space ? T("설치할 자리가 없어 보관만 가능해요","No free site. You can still store this item.") :
                    stored ? T("보관 중에는 효과가 없어요","Stored items have no effect until placed") :
                    T("구매 후 보관하거나 바로 배치할 수 있어요","Store it or place it after purchase");
                if (item.Land)
                {
                    var type = item.Environment.Value;
                    int owned = park.herd.Store.LandOwned(type), limit = ZooStore.LandLimit(type);
                    int stock = park.PlotStock(item);
                    warning.text = T($"보유 {owned} / {limit}개   ·   배치 {owned-stock}개   ·   보관 {stock}개",
                        $"Owned {owned} / {limit}   ·   Placed {owned-stock}   ·   Stored {stock}");
                }
                Change(secondary,purchased?T("보관하기","Store"):T("닫기","Close"),
                    purchased?ZooIcon.Storage:ZooIcon.Cross,Mist,Forest);
                string label = live ? T("위치 보기","Locate") : stored ? T("바로 배치","Place now") :
                    shortfall ? T("골드 부족","Not enough gold") : item.Price==0 ? T("무료 구매","Get for free") : T("구매하기","Buy");
                if (live && item.Land) label = T("사육장 목록","Habitats");
                Change(confirm,label,live?ZooIcon.Focus:stored?ZooIcon.Move:shortfall?ZooIcon.Lock:ZooIcon.Shop,
                    allowed?Emerald:Mist,allowed?Color.white:Faded,allowed);
            }

            void Confirm()
            {
                // A double tap on Buy must not also press the new Place button.
                if (returning || !dialog.gameObject.activeSelf || purchased && Time.unscaledTime-lastPurchase<.28f) return;
                if (selected.Special) { BuySpecial(); return; }
                if (selected.Hunt != null)
                {
                    if (!BuyHunt(selected.Hunt)) return;
                    Purchased();
                    return;
                }
                if (park.Operating(selected)) { Return(ShopReturn.Locate); return; }
                if (FromStorage(selected))
                {
                    if (space) Return(ShopReturn.Place);
                    return;
                }
                if (park.herd.Data.Gold < selected.Price) { RefreshDetail(); return; }
                if (!park.BuyProduct(selected))
                {
                    warning.text = park.SaveError;
                    warning.color = Danger;
                    return;
                }
                // Purchasing never creates a world object. The following choice only
                // changes where the user goes, so closing the shop is safe as well.
                Purchased();
            }

            void Purchased()
            {
                lastPurchase = Time.unscaledTime;
                purchased = true;
                debit = balance - park.herd.Data.Gold;
                balance = park.herd.Data.Gold;
                money.text = $"{balance:N0} G";
                AnimatePurchase();
                RefreshDetail();
                int first = Mathf.RoundToInt(rail.horizontalNormalizedPosition * steps);
                Choose(section);
                rail.Configure(steps, first);
            }

            void Secondary()
            {
                Back();
                if (purchased && !selected.Special && selected.Hunt == null) Choose(Shelf.Stored);
            }

            void Back()
            {
                if (dialog.gameObject.activeSelf) dialog.gameObject.SetActive(false);
                else Return(ShopReturn.Back);
            }

            void Return(ShopReturn action)
            {
                if (returning) return;
                returning = true;
                park.requested = selected;
                park.returnAction = action;
                canvas.GetComponent<GraphicRaycaster>().enabled = false;
                scene.Leave();
            }
        }
    }
}
