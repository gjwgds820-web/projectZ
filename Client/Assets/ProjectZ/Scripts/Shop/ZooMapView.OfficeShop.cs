using UnityEngine;
using UnityEngine.UI;
using Kind = ProjectZ.MapAuthoring.MapFacilityKind;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        static string FurnitureSku(StaffFurniture piece) => "Office" + piece;

        static void SetFurnitureArt(RawImage image, StaffFurniture piece, float width, float height, bool personal = false)
        {
            if (piece == StaffFurniture.LoungeChair2) piece = StaffFurniture.LoungeChair;
            string imageKey = personal && piece == StaffFurniture.Desk ? "PersonalDesk" : FurnitureSku(piece);
            var texture = Resources.Load<Texture2D>("StaffRoom/" + imageKey) ??
                Resources.Load<Texture2D>("StaffRoom/" + piece);
            image.texture = texture;
            if (!texture) { image.rectTransform.sizeDelta = Vector2.zero; return; }
            float scale = Mathf.Min(width / texture.width, height / texture.height);
            image.rectTransform.sizeDelta = new Vector2(texture.width, texture.height) * scale;
        }

        sealed partial class Storefront
        {
            bool OfficeReady => park.herd.Data.IsInstalled(Kind.StaffOffice);
            RectTransform expansionOverlay;
            Text expansionCapacity;

            string BedroomChange(int stage) =>
                T($"개인실 {ZooState.BedroomsAt(stage - 1)}개 → {ZooState.BedroomsAt(stage)}개", $"Private rooms  {ZooState.BedroomsAt(stage - 1)} → {ZooState.BedroomsAt(stage)}");

            void SetExpansionArt(RawImage image, int stage, bool detail)
            {
                float scale = detail ? 1.38f : 1;
                image.texture = Resources.Load<Texture2D>("StaffRoom/OfficeExpansion" + Mathf.Min(2,stage));
                image.rectTransform.sizeDelta = new Vector2(234, 135.72f) * scale;
                var count = detail ? expansionCapacity : null;
                if (!count)
                {
                    var overlay = At(image.rectTransform, "Private rooms", Mid, 0, 0, 216, 144);
                    overlay.localScale = Vector3.one * scale;
                    var tag = Panel(overlay, "New capacity", Mid, 79, 51, 70, 34, Forest, 17, true);
                    Glyph(tag, ZooIcon.Upgrade, -18, 0, 22, Honey);
                    count = park.Copy(tag, "", 12, 0, 36, 28, 19, Milk, TextAnchor.MiddleCenter);
                    if (detail) { expansionOverlay = overlay; expansionCapacity = count; }
                }
                count.text = T($"{ZooState.BedroomsAt(stage)}실", $"×{ZooState.BedroomsAt(stage)}");
            }

            void PaintExpansion(Tile tile)
            {
                int stage = tile.Item.ExpansionStage;
                int level = park.herd.Data.officeExpansion;
                bool owned = level >= stage, locked = !OfficeReady || stage > level + 1;
                bool busy = !owned && !locked && park.herd.Data.HasWork;
                tile.State.text = !OfficeReady ? T("사무실 필요", "Office required") :
                    busy ? T("공사 진행 중", "Crew busy") : locked ? T($"{stage - 1}차 확장 필요", $"Stage {stage - 1} required") :
                    owned ? T("확장 완료", "Expanded") : Cost(tile.Item);
                tile.State.color = locked ? Faded : owned ? Color.white : Ink;
                tile.Symbol.icon = locked ? ZooIcon.Lock : owned ? ZooIcon.Check : ZooIcon.Coin;
                tile.Symbol.color = owned ? Mint : Forest;
                tile.Symbol.SetVerticesDirty();
                tile.Label.GetComponent<ZooPlate>().color = locked ? Mist : owned ? Emerald : new Color32(255,234,173,255);
            }

            void ExpansionDetail(Product item)
            {
                var data = park.herd.Data;
                int stage = item.ExpansionStage;
                bool owned = stage <= data.officeExpansion;
                string status = owned ? T("확장 완료", "Expanded") : T("상품 상세", "Details");
                category.text = T("사무실   /   휴게실 확장", "Office   /   Lounge expansion") + "   ·   " + status;
                info.text = T($"사무실 Lv.{stage + 1}   ·   ", $"Office Lv.{stage + 1}   ·   ") + BedroomChange(stage);
                effect.text = T($"공용 공간 확장  ·  부화기 최대 {ZooState.IncubatorCapacity(stage + 1)}대", $"More shared space  ·  up to {ZooState.IncubatorCapacity(stage + 1)} incubators");
                warning.text = owned ? T($"현재 개인실 {data.Bedrooms}개 · 사무실에서 확인할 수 있어요", $"Your office now has {data.Bedrooms} private rooms.") :
                    T("새 방은 비어 있어요. 채용 전에 침대와 책상, 의자를 놓아 주세요.", "Place a bed, desk and chair in each new room before hiring.");
                OfficePurchaseOptions(item, owned, status);
            }

            bool CanPreviewNextExpansion(int stage) =>
                stage > 0 && stage == park.herd.Data.officeExpansion && stage < ZooState.MaxOfficeExpansion;

            void OfficePurchaseOptions(Product item, bool owned, string status)
            {
                int stage = item.ExpansionStage;
                bool locked = !OfficeReady || stage > park.herd.Data.officeExpansion + 1;
                long remaining = balance - item.Price;
                bool shortfall = !owned && !locked && remaining < 0;
                cost.text = owned && !purchased ? status : Cost(item);
                total.text = owned || locked ? T($"보유 골드  {balance:N0} G", $"Balance  {balance:N0} G") :
                    shortfall ? T($"{-remaining:N0} G 부족", $"Need {-remaining:N0} G more") :
                    T($"구매 후  {remaining:N0} G", $"After purchase  {remaining:N0} G");
                total.color = shortfall ? Danger : Forest;
                warning.color = locked ? Danger : Faded;
                if (!OfficeReady) warning.text = T("동물원 > 건물에서 ‘직원’을 먼저 배치해 주세요", "Place Staff from Zoo > Buildings first.");
                else if (locked) warning.text = T($"{stage - 1}차 확장을 먼저 구매해 주세요", $"Buy expansion {stage - 1} first.");
                Change(secondary, purchased ? T("계속 쇼핑", "Keep shopping") : T("닫기", "Close"),
                    purchased ? ZooIcon.Shop : ZooIcon.Cross, Mist, Forest);
                bool busy = !owned && !locked && park.herd.Data.HasWork;
                bool enabled = !locked && !shortfall && !busy;
                if (busy)
                    warning.text = T("공사는 한 번에 한 곳만 진행할 수 있어요.", "Only one construction project can run at a time.");
                string label = !OfficeReady ? T("사무실 필요", "Office required") :
                    busy ? T("공사 진행 중", "Crew busy") : locked ? T($"{stage - 1}차 확장 필요", $"Stage {stage - 1} required") :
                    CanPreviewNextExpansion(stage) ? T($"{stage + 1}차 확장 보기", $"View expansion {stage + 1}") :
                    owned ? T("사무실로", "Go to office") : shortfall ? T("골드 부족", "Not enough gold") :
                    T("확장 공사  ·  게임 ", "Expand  ·  ") + park.WorkTime(ZooWorkKind.OfficeExpansion);
                Change(confirm, label, !enabled ? ZooIcon.Lock : owned ? ZooIcon.Arrow : ZooIcon.Shop,
                    enabled ? Emerald : Mist, enabled ? Color.white : Faded, enabled);
            }

            void ConfirmExpansion()
            {
                int stage = selected.ExpansionStage, current = park.herd.Data.officeExpansion;
                if (!OfficeReady || stage > current + 1) { RefreshDetail(); return; }
                if (stage <= current)
                {
                    if (CanPreviewNextExpansion(stage))
                    {
                        var nextStage = System.Array.Find(OfficeCatalogue, item => item.ExpansionStage == current + 1);
                        dialog.gameObject.SetActive(false);
                        Detail(nextStage);
                    }
                    else Return(ShopReturn.Office);
                    return;
                }
                if (park.herd.Data.Gold < selected.Price) { RefreshBalance(); RefreshDetail(); return; }
                if (park.herd.Data.HasWork)
                {
                    warning.text = T("다른 공사가 진행 중이에요. 완공 후 다시 시도해 주세요.", "Finish the current project first.");
                    return;
                }
                if (!park.herd.Store.ExpandOffice(stage))
                {
                    warning.text = park.SaveError;
                    warning.color = Danger;
                    return;
                }
                park.workFromMarket = true;
                Return(ShopReturn.Office);
            }

            static void SetIncubatorArt(RawImage image, int size)
            {
                image.texture = Resources.Load<Texture2D>("StaffRoom/OfficeIncubator");
                image.rectTransform.sizeDelta = Vector2.one * size;
            }

            void PaintIncubator(Tile tile)
            {
                var data = park.herd.Data;
                bool capped = data.OwnedIncubators >= ZooIncubator.MaxCount;
                tile.Badge.text = T($"보유 {data.OwnedIncubators}/{ZooIncubator.MaxCount}대   ·   보관 {data.StoredIncubators}대",
                    $"Owned {data.OwnedIncubators}/{ZooIncubator.MaxCount}   ·   Stored {data.StoredIncubators}");
                tile.State.text = !OfficeReady ? T("사무실 필요", "Office required") :
                    capped ? T("구매 한도", "Limit reached") : $"{data.NextIncubatorCost:N0} G";
                tile.State.color = !OfficeReady ? Faded : capped ? Color.white : Ink;
                tile.Symbol.icon = !OfficeReady ? ZooIcon.Lock : capped ? ZooIcon.Check : ZooIcon.Coin;
                tile.Symbol.color = capped ? Mint : Forest;
                tile.Symbol.SetVerticesDirty();
                tile.Label.GetComponent<ZooPlate>().color = !OfficeReady ? Mist : capped ? Emerald : new Color32(255,234,173,255);
            }

            void IncubatorDetail()
            {
                var data = park.herd.Data;
                int price = data.NextIncubatorCost;
                bool capped = data.OwnedIncubators >= ZooIncubator.MaxCount;
                bool shortfall = OfficeReady && !capped && balance < price;
                bool full = data.PlacedIncubators >= data.IncubatorLimit;
                category.text = T("사무실   /   알 부화기", "Office   /   Incubators") +
                    (purchased ? T("   ·   구매 완료", "   ·   Purchased") : "");
                info.text = T($"보유 {data.OwnedIncubators}/{ZooIncubator.MaxCount}대   ·   배치 {data.PlacedIncubators}/{data.IncubatorLimit}대   ·   보관 {data.StoredIncubators}대",
                    $"Owned {data.OwnedIncubators}/{ZooIncubator.MaxCount}   ·   Placed {data.PlacedIncubators}/{data.IncubatorLimit}   ·   Stored {data.StoredIncubators}");
                effect.text = T("게임 주간 돌봄 1시간 또는 10,000회 터치", "1 in-game hour of daytime care or 10,000 taps");
                warning.text = !OfficeReady ? T("동물원에 직원 사무실을 먼저 배치해 주세요", "Place the staff office first.") :
                    full && data.IncubatorLimit < ZooIncubator.MaxCount ?
                        T($"사무실 Lv.{data.IncubatorLimit * 2 + 1}부터 부화기를 한 대 더 놓을 수 있어요", $"One more incubator at office Lv.{data.IncubatorLimit * 2 + 1}.") :
                    full ? T("부화기 3대가 모두 배치되어 있어요", "All three incubators are in place.") :
                    data.StoredIncubators > 0 ? T("부화소의 빈자리를 눌러 보관 중인 부화기를 놓으세요", "Tap an empty hatchery space to place a stored incubator.") :
                    T("구매 후 부화소의 빈자리를 눌러 배치하세요", "Tap an empty hatchery space to place your purchase.");
                warning.color = OfficeReady ? Faded : Danger;
                paymentSymbol.icon = capped ? ZooIcon.Check : ZooIcon.Coin;
                paymentSymbol.SetVerticesDirty();
                cost.text = capped ? T("구매 한도", "Max owned") : purchased ? T($"다음 {price:N0} G", $"Next {price:N0} G") : $"{price:N0} G";
                total.text = shortfall ? T($"{price - balance:N0} G 부족", $"Need {price - balance:N0} G more") :
                    capped || !OfficeReady || purchased ? T($"보유 골드  {balance:N0} G", $"Balance  {balance:N0} G") :
                    T($"구매 후  {balance - price:N0} G", $"After purchase  {balance - price:N0} G");
                total.color = shortfall ? Danger : Forest;
                Change(secondary, T("닫기", "Close"), ZooIcon.Cross, Mist, Forest);
                string label = !OfficeReady ? T("사무실 필요", "Office required") :
                    capped ? T("사무실로", "Go to office") : shortfall ? T("골드 부족", "Not enough gold") :
                    purchased ? T($"추가 구매   {price:N0} G", $"Buy again   {price:N0} G") : T("구매하기", "Buy");
                bool enabled = OfficeReady && !shortfall;
                Change(confirm, label, !enabled ? ZooIcon.Lock : capped ? ZooIcon.Arrow : ZooIcon.Shop,
                    enabled ? Emerald : Mist, enabled ? Color.white : Faded, enabled);
            }

            void ConfirmIncubatorPurchase()
            {
                var data = park.herd.Data;
                if (!OfficeReady) { RefreshDetail(); return; }
                if (data.OwnedIncubators >= ZooIncubator.MaxCount) { Return(ShopReturn.Office); return; }
                if (data.Gold < data.NextIncubatorCost) { RefreshBalance(); RefreshDetail(); return; }
                if (!park.herd.Store.BuyIncubator())
                {
                    warning.text = park.SaveError;
                    warning.color = Danger;
                    return;
                }
                Purchased();
            }

            void PaintFurniture(Tile tile)
            {
                var piece = tile.Item.Furniture.Value;
                var data = park.herd.Data;
                bool locked = !OfficeReady, owned = data.OwnsFurniture(piece), placed = data.Furnished(piece);
                tile.State.text = locked ? T("사무실 필요","Office required") :
                    placed ? T("배치 중","Placed") : owned ? T("보관 중","Stored") : Cost(tile.Item);
                tile.State.color = locked ? Faded : placed ? Color.white : Ink;
                tile.Symbol.icon = locked ? ZooIcon.Lock : placed ? ZooIcon.Check : owned ? ZooIcon.Storage : ZooIcon.Coin;
                tile.Symbol.color = placed ? Mint : Forest;
                tile.Symbol.SetVerticesDirty();
                tile.Label.GetComponent<ZooPlate>().color = locked ? Mist : placed ? Emerald : owned ? Honey : new Color32(255,234,173,255);
            }

            void FurnitureDetail(Product item)
            {
                var piece = item.Furniture.Value;
                var data = park.herd.Data;
                bool owned = data.OwnsFurniture(piece), placed = data.Furnished(piece);
                string status = purchased ? T("구매 완료","Purchased") : placed ? T("배치 중","Placed") :
                    owned ? T("보관 중","Stored") : T("상품 상세","Details");
                category.text = T("사무실   /   꾸미기","Office   /   Decor") + "   ·   " + status;
                info.text = park.FurnitureBonus(piece) + (placed ? T("   ·   적용 중", "   ·   Active") : "");
                effect.text = T("시간 단축은 공용 공간에 배치하고 저장해야 적용돼요",
                    "Save in the common area to activate the time bonus.");
                warning.text = piece is StaffFurniture.Bed or StaffFurniture.Desk ?
                    T("개인실마다 1개 기본 제공 · 공용 공간용은 별도 구매", "One per private room included. Buy for the common area.") :
                    T("한 번 구매하면 개인실마다 1개씩 배치할 수 있어요", "One purchase also unlocks one per private room.");
                OfficePurchaseOptions(item, owned, status);
            }

            void ConfirmFurniture()
            {
                var piece = selected.Furniture.Value;
                if (!OfficeReady) { RefreshDetail(); return; }
                if (park.herd.Data.OwnsFurniture(piece)) { Return(ShopReturn.Office); return; }
                if (park.herd.Data.Gold < selected.Price) { RefreshDetail(); return; }
                if (!park.herd.Store.PurchaseFurniture(piece))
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
