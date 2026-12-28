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
            ZooPlate modelBackground;
            ZooShopScenery backdrop;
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
                if (!GuidedOrder)
                {
                    Action(dialog,Back);
                    dialog.GetComponent<Button>().transition = Selectable.Transition.None;
                    // Absorb clicks inside the panel so only the dimmed surround dismisses it.
                    popup.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                    var dismiss = Panel(popup,"Close details",Mid,196,255,54,54,Mist,26);
                    Glyph(dismiss,ZooIcon.Cross,0,0,23,Forest);
                    Action(dismiss,Back);
                }

                modelBackground = Panel(popup,"Sky",Mid,0,89,460,218,Sea,23,true).GetComponent<ZooPlate>();
                backdrop = At(popup,"Park",Mid,0,89,460,218).gameObject.AddComponent<ZooShopScenery>();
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
                if (!GuidedOrder)
                    secondary = park.ButtonAt(popup,"Keep or cancel","",ZooIcon.Cross,-140,-258,169,65,Mist,Forest,Back,21);
                confirm = park.ButtonAt(popup,"Confirm","",ZooIcon.Shop,GuidedOrder ? 0 : 91,-258,
                    GuidedOrder ? 452 : 266,65,Emerald,Color.white,Confirm,23);
                BuildQuantity();
                dialog.gameObject.SetActive(false);
            }

            void Detail(Product item)
            {
                if (returning || dialog.gameObject.activeSelf || ExplainingPlot ||
                    firstOrder && !StarterPlot(item) || shelterOrder && item.Facility != Kind.Shelter) return;
                if (GuidedOrder)
                {
                    // This visit ends at the receipt. Keep shelf shortcuts blocked behind both dialogs.
                    ZooSpotlight.Clear(canvas.transform);
                    root.gameObject.AddComponent<CanvasGroup>().interactable = false;
                }
                selected = item;
                purchased = false;
                if (plotList) plotList.gameObject.SetActive(false);
                if (deduction) deduction.gameObject.SetActive(false);
                cost.gameObject.SetActive(true);
                debit = 0;
                money.color = Milk;
                money.rectTransform.localScale = Vector3.one;
                money.text = $"{balance:N0} G";
                space = item.Feed == null && !item.OfficeItem && !item.Special && item.Hunt == null && park.CanPlace(item);
                modelBackground.color = item.OfficeItem || item.Feed != null ? Tint(item) : Sea;
                backdrop.gameObject.SetActive(!item.OfficeItem && item.Feed == null);
                if (expansionOverlay) expansionOverlay.gameObject.SetActive(item.ExpansionStage > 0);
                paymentSymbol.icon = item.Gems > 0 ? ZooIcon.Diamond : ZooIcon.Coin;
                paymentSymbol.SetVerticesDirty();
                heading.text = park.ProductName(item);
                model.rectTransform.sizeDelta = new Vector2(271,203);
                model.uvRect = new Rect(0,0,1,1);
                model.rectTransform.anchoredPosition = new Vector2(0,92);
                FeedArt(model, item.Feed);
                if (item.Feed != null)
                {
                    orderCount = 1;
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                if (item.Hunt != null)
                {
                    orderCount = 1;
                    item.Hunt.Art(model);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                SetHuntRows(null);
                if (item.OfficeItem)
                {
                    if (item.Incubator) SetIncubatorArt(model, 192);
                    else if (item.ExpansionStage > 0) SetExpansionArt(model, item.ExpansionStage, true);
                    else SetFurnitureArt(model,item.Furniture.Value,365,192);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                if (item.Land)
                {
                    PlotDetail(item);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    ExplainGrassland(item);
                    return;
                }
                if (item.Special)
                {
                    RewardArt(model,ArtIndex(item),212);
                    dialog.gameObject.SetActive(true);
                    RefreshDetail();
                    return;
                }
                model.texture = ProductArt(item);
                info.text = item.Facility switch
                {
                    Kind.StaffOffice => T("사육사를 채용하고 근무와 휴식을 관리해요","Hire keepers and manage work and rest"),
                    Kind.Shelter => T($"최대 {park.shelterLimit}마리 보호  ·  등급별 보호비 별도",
                        $"Up to {park.shelterLimit} animals  ·  Admission fees vary by grade"),
                    _ => item.Prop ? T("빈 땅에 배치해 동물원을 꾸며요","Decorate a free patch of grass") :
                        item.Kiosk switch
                        {
                            ZooKioskKind.Juice => T("관람객에게 시원한 생과일주스를 팔아요","Sell fresh juice along the path"),
                            ZooKioskKind.Gift => T("관람객에게 동물원 기념품을 팔아요","Sell park souvenirs to visitors"),
                            ZooKioskKind.Rest => T("손님이 관람 중 그늘에서 잠시 쉬어요","Visitors can rest in the shade"),
                            _ => T("관람로를 지나는 손님에게 간식을 팔아요","Sell snacks to visitors along a path")
                        }
                };
                effect.text = item.Facility switch
                {
                    Kind.StaffOffice => T("가구 배치 후 저장하면 돌봄·휴식이 빨라져요","Save your office layout for faster care and rest."),
                    Kind.Shelter => T("입소 시와 이후 게임 24시간마다 등급별 보호비가 들어요.",
                        "Pay by grade on admission and every 24 game hours thereafter."),
                    _ => item.Prop ? T($"개당 첫 배치 시 동물원 경험치 +{ZooDecoration.FirstPlacementXp}  ·  회수해도 유지",
                        $"+{ZooDecoration.FirstPlacementXp} zoo XP per copy on first placement. Keep XP after storage.") :
                        item.Kiosk == ZooKioskKind.Rest ?
                        T($"이용률 {ZooKiosk.Rate(item.Kiosk,1)}%  ·  무료 이용  ·  강화 시 이용률 증가",
                          $"{ZooKiosk.Rate(item.Kiosk,1)}% chance  ·  Free  ·  Upgrade to increase visits") :
                        T("재료 구매 후 진열 · 다음 날부터 매일 09시 입점가의 10%",
                          "Stock the display · 10% site rent daily from tomorrow at 09:00")
                };
                dialog.gameObject.SetActive(true);
                RefreshDetail();
                if (shelterOrder) FocusOrder();
            }

            void FocusOrder() => ZooSpotlight.Focus(canvas.transform, (RectTransform)confirm.transform.parent);

            bool FromStorage(Product item, bool inDialog = true) => park.Stored(item) &&
                (inDialog && purchased && selected == item ||
                 (item.Prop ? park.herd.Data.DecorationCount(item.Sku)>=ZooDecoration.Limit :
                  !item.Land || !park.herd.Store.CanBuyLand(item.Environment.Value)));

            void RefreshDetail()
            {
                var item = selected;
                if (item.Feed != null) { FeedDetail(item.Feed); return; }
                if (item.Incubator) { IncubatorDetail(); return; }
                if (item.ExpansionStage > 0) { ExpansionDetail(item); return; }
                if (item.Furniture.HasValue) { FurnitureDetail(item); return; }
                if (item.Special) { SpecialDetail(item); return; }
                if (item.Hunt != null) { HuntDetail(item.Hunt); return; }
                bool building = park.BuildingInProgress(item);
                bool live = park.Operating(item), stored = FromStorage(item);
                bool locked = park.PlotLocked(item) && !stored;
                bool capped = item.Prop && !stored && park.herd.Data.DecorationCount(item.Sku)>=ZooDecoration.Limit;
                string status = building ? T("공사 중","Building") :
                    purchased ? T("구매 완료","Purchased") : stored ? T("보관 중","In storage") :
                    live ? T("운영 중","Open") : T("상품 상세","Details");
                category.text = (department==Department.Zoo?T("동물원","Zoo"):T("사냥터","Hunting")) +
                    "   /   " + Name(item.Section) + "   ·   " + status;
                long remaining = balance-item.Price;
                bool buy = !live && !stored && !building;
                bool shortfall = buy && remaining<0;
                bool allowed = !locked && !capped && !shortfall && !(stored && !space);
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
                if (building)
                    warning.text = T("이미 구매한 건물입니다. 완공 후 이용할 수 있어요.",
                        "Already purchased. This building opens when construction finishes.");
                else if (shelterOrder && !live)
                    warning.text = stored
                        ? T("배치하기를 눌러 보호소 자리를 골라 주세요","Tap Place to choose a site for your shelter.")
                        : T("보호소가 완공되면 동물을 맡길 수 있어요","House animals once construction is complete.");
                else if (item.Facility.HasValue && !live)
                {
                    string duration = park.WorkTime(item.Facility == Kind.StaffOffice ? ZooWorkKind.Office : ZooWorkKind.Shelter);
                    warning.text = T($"배치 후 공사 시간  ·  게임 {duration}", $"Construction after placement  ·  {duration}");
                }
                if (item.Retail)
                {
                    cost.text = buy ? T($"선결제 {item.Price} G", $"Deposit {item.Price} G") :
                        T($"납부 {item.Price} G", $"Paid {item.Price} G");
                    warning.text = T($"총 {item.Price}~{ZooKiosk.TopSitePrice} G · ", $"Total {item.Price}–{ZooKiosk.TopSitePrice} G · ") +
                        (space ? T("위치에 따른 차액은 배치할 때 내요", "Pay the site difference on placement") :
                            T("자리가 없어 지금은 보관만 가능해요", "No free sites. Storage only for now."));
                }
                if (item.Land)
                {
                    var type = item.Environment.Value;
                    int owned = park.herd.Store.LandOwned(type), limit = park.herd.Store.LandAvailable(type);
                    int stock = park.PlotStock(item);
                    warning.text = T($"보유 {owned} / {limit}개   ·   배치 {owned-stock}개   ·   보관 {stock}개",
                        $"Owned {owned} / {limit}   ·   Placed {owned-stock}   ·   Stored {stock}");
                    if (locked && park.herd.Data.hunting.HasHabitat(type))
                    {
                        int next = park.herd.Store.NextLandExpansion(type);
                        int raised = ZooStore.LandAtExpansion(type,next);
                        warning.text=T($"지도 확장 {next}회 달성 시 {raised}개까지 구매 가능",
                            $"Open {next} areas to raise the limit to {raised}");
                        warning.color=Danger;
                    }
                    else if (locked)
                    {
                        var area=HuntingShop.GroundName(HuntingShop.GroundFor(type),park.ko);
                        warning.text=T($"사냥터 ‘{area}’ 해금 후 구매 가능",$"Unlock {area} to buy this habitat");
                        warning.color=Danger;
                    }
                    else if (firstOrder)
                        warning.text = stored
                            ? T("창을 닫고 동물원에서 배치하기를 눌러 주세요","Close the shop, then tap Place in your zoo.")
                            : T("구매한 사육장은 보관함에 들어가요","Your habitat will be added to storage.");
                }
                if(item.Prop)
                {
                    int count=park.herd.Data.DecorationCount(item.Sku);
                    int stock=park.herd.Data.DecorationCount(item.Sku,true);
                    warning.text=T($"보유 {count} / {ZooDecoration.Limit}개   ·   배치 {count-stock}개   ·   보관 {stock}개",
                        $"Owned {count} / {ZooDecoration.Limit}   ·   Placed {count-stock}   ·   Stored {stock}");
                }
                if (!GuidedOrder)
                    Change(secondary,purchased?T("보관하기","Store"):T("닫기","Close"),
                        purchased?ZooIcon.Storage:ZooIcon.Cross,Mist,Forest);
                string label = live ? T("위치 보기","Locate") : stored ? T("바로 배치","Place now") :
                    shortfall ? T("골드 부족","Not enough gold") : item.Price==0 ? T("무료 구매","Get for free") : T("구매하기","Buy");
                if (live && item.Land) label = T("사육장 목록","Habitats");
                if (locked) label=park.herd.Data.hunting.HasHabitat(item.Environment.Value)
                    ? T("지도 확장 필요","Expand park") : T("사냥터 해금 필요","Ground locked");
                if (capped) label=T("구매 한도 도달","Limit reached");
                if(stored && item.Prop && !purchased) label=T("보관함 보기","View storage");
                if (firstOrder && stored)
                {
                    Change(confirm,T("닫기","Close"),ZooIcon.Check,Emerald,Color.white);
                    return;
                }
                if (building) label = T("공사 확인","View construction");
                else if (GuidedOrder && allowed && !live)
                    label = stored ? T("배치하기","Place") : T("구매 확정","Confirm purchase");
                Change(confirm,label,!allowed?ZooIcon.Lock:building?ZooIcon.Clock:live?ZooIcon.Focus:
                    stored && item.Prop && !purchased ? ZooIcon.Storage : stored?ZooIcon.Move:ZooIcon.Shop,
                    allowed?Emerald:Mist,allowed?Color.white:Faded,allowed);
            }

            void Confirm()
            {
                // A double tap on Buy must not trigger the receipt action.
                if (returning || !dialog.gameObject.activeSelf || ExplainingPlot ||
                    firstOrder && !StarterPlot(selected) || purchased && Time.unscaledTime-lastPurchase<.28f) return;
                if (selected.Incubator) { ConfirmIncubatorPurchase(); return; }
                if (selected.Feed != null) { ConfirmFeedPurchase(); return; }
                if (selected.ExpansionStage > 0) { ConfirmExpansion(); return; }
                if (selected.Furniture.HasValue) { ConfirmFurniture(); return; }
                if (selected.Special) { BuySpecial(); return; }
                if (selected.Hunt != null)
                {
                    if (!BuyHunt(selected.Hunt)) return;
                    Purchased();
                    return;
                }
                if (park.BuildingInProgress(selected) || park.Operating(selected)) { Return(ShopReturn.Locate); return; }
                if (FromStorage(selected))
                {
                    if (firstOrder) { Return(ShopReturn.Back); return; }
                    if(selected.Prop && !purchased) { Return(ShopReturn.Storage); return; }
                    if (space) Return(ShopReturn.Place);
                    return;
                }
                if (park.PlotLocked(selected) || selected.Prop && park.herd.Data.DecorationCount(selected.Sku)>=ZooDecoration.Limit) return;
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
                float scroll = rail.horizontalNormalizedPosition;
                Choose(section);
                rail.horizontalNormalizedPosition = Mathf.Clamp01(scroll);
                PositionIndicator();
            }

            void Back()
            {
                if (GuidedOrder || returning) return;
                if (dialog.gameObject.activeSelf) dialog.gameObject.SetActive(false);
                else Return(ShopReturn.Back);
            }

            void Return(ShopReturn action)
            {
                if (returning) return;
                returning = true;
                if (GuidedOrder) ZooSpotlight.Clear(canvas.transform);
                park.requested = selected;
                // Keep the launch context through tab changes and purchases. Explicit park
                // actions such as placing a building still take precedence over Back.
                if (action != ShopReturn.Back || park.returnAction != ShopReturn.Office)
                    park.returnAction = action;
                canvas.GetComponent<GraphicRaycaster>().enabled = false;
                scene.Leave();
            }
        }
    }
}
