using UnityEngine;
using UnityEngine.UI;
using ProjectZ.MapAuthoring;
using System.Linq;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Transform merchantBoat, cargoModel;
        Vector3 merchantAnchor;
        float merchantTrip, departureTime;
        long merchantBalance = -1, merchantDebt;
        bool vesselLeaving;
        Text merchantBuy, merchantStatus, mooredOffer;
        bool needsShelter, traderWaiting;
        bool FullTransport => Current != null && Current.pending && Current.huntId?.StartsWith("ferry-", System.StringComparison.Ordinal) == true &&
            ShelterOpen && Sheltered >= shelterLimit && herd.TraderDestination(Current) == null;

        void WaitForShelter()
        {
            if (!herd.Store.HoldTradingBoat()) { merchantStatus.text = SaveError; return; }
            traderWaiting = true;
            showingTrader = false;
            CloseServices();
            Fly(preTraderFocus,preTraderZoom,false);
            PrepareShelter();
        }

        void ReopenTransport()
        {
            if (!traderWaiting || !merchantBoat || herd.Store.TraderAnimal == null || OperationsOpen || workPanel) return;
            traderWaiting = false;
            if (mooredOffer) Show(mooredOffer,false);
            merchantBalance = -1;
            preTraderFocus = navigation.focus;
            preTraderZoom = view.orthographicSize;
            Fly(guests.Harbor.transform.TransformPoint(merchantAnchor + Vector3.right*3),8.5f,false);
            ShowBoatOffer(herd.Store.TraderAnimal);
        }
        Vector3 preTraderFocus;
        float preTraderZoom;

        void TickTradingBoat(bool home)
        {
            var animal = herd.Store.TraderAnimal;
            home &= !workPanel && !switchingScene && !InOffice && !Shopping;
            if (mooredOffer) Show(mooredOffer,home && traderWaiting);
            if (traderWaiting && home)
            {
                if (ShelterOpen || herd.TraderDestination(animal) != null) ReopenTransport();
                else if (!mooredOffer)
                {
                    mooredOffer = ButtonAt(lifeUI,"Reserved cargo",Word("수송선 대기 중", "Ship waiting"),
                        ZooIcon.Anchor,0,0,210,55,Honey,Ink,ReopenTransport,18);
                    Anchor(mooredOffer, TL, new Vector2(127,-268));
                }
            }
            if (!merchantBoat && animal != null && home && !inputSuspended)
            {
                var harbor = guests.Harbor;
                bool aquatic = animal.prefabKey == "Goldfish";
                merchantBoat = guests.AnimalCarrier(aquatic);
                merchantAnchor = harbor.berth + new Vector3(10.6f,0,-2.05f);
                merchantBoat.localPosition = merchantAnchor;
                cargoModel = herd.Catalog.Model(animal.prefabKey).CreateModel(merchantBoat).transform;
                cargoModel.localRotation = Quaternion.Euler(0,124,0);
                cargoModel.localPosition = Vector3.zero;
                cargoModel.localScale = Vector3.one * herd.Catalog.Visual(animal.prefabKey).Scale;
                // Fit the visible body, including the long tail of a reptile or tall bird.
                var bodies = cargoModel.GetComponentsInChildren<Renderer>()
                    .Where(r => r is MeshRenderer or SkinnedMeshRenderer && r.enabled).ToArray();
                if (bodies.Length > 0)
                {
                    var bounds = bodies[0].bounds;
                    foreach (var body in bodies) bounds.Encapsulate(body.bounds);
                    float scale = Mathf.Min(3.05f / Mathf.Max(.01f,bounds.size.x),
                        2.55f / Mathf.Max(.01f,bounds.size.y), 2.19f / Mathf.Max(.01f,bounds.size.z));
                    if (aquatic) scale *= .7f;
                    cargoModel.localScale *= scale;
                    var feet = new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                    cargoModel.localPosition = new Vector3(.2f,aquatic ? 1.26f : .88f,0) - merchantBoat.InverseTransformPoint(feet)*scale;
                }
                else cargoModel.localPosition = Vector3.up * .88f;
                foreach(var box in cargoModel.GetComponentsInChildren<Collider>()) box.enabled=false;
                ZooGradeVisual.Apply(cargoModel.gameObject, animal.rarity);
                merchantTrip=Time.unscaledTime;
                vesselLeaving=false;
                herd.Store.TraderPresented = true;
                merchantBalance = -1;
                preTraderFocus=navigation.focus;
                preTraderZoom=view.orthographicSize;
                Fly(harbor.transform.TransformPoint(merchantAnchor + Vector3.right*3),8.5f,false);
                ShowBoatOffer(animal);
            }
            if (!merchantBoat) return;
            float t=Mathf.Clamp01((Time.unscaledTime-merchantTrip)/2.3f);
            float away = vesselLeaving ? Mathf.Clamp01((Time.unscaledTime - departureTime) / 2.3f) : 0;
            float run = Mathf.SmoothStep(0,1,away) - Mathf.SmoothStep(1,0,t);
            var position = merchantAnchor + new Vector3(4f*run, .045f*Mathf.Sin(2.7f*Time.unscaledTime), -21*run*run);
            var heading = Quaternion.Euler(0, Mathf.Atan2(42*run,4f)*Mathf.Rad2Deg, 0);
            merchantBoat.SetLocalPositionAndRotation(position, heading);
            if (vesselLeaving)
            {
                if (away >= 1) { Destroy(merchantBoat.gameObject); merchantBoat=null; }
                return;
            }
            if (traderWaiting || !merchantBuy || animal == null) return;
            int price=herd.Store.TraderPrice;
            bool canBuy = t >= .99f && (needsShelter || herd.Data.Gold >= price && herd.Data.shelterDebt == 0);
            if (merchantBuy.transform.parent.GetComponent<UnityEngine.UI.Button>().interactable != canBuy)
                Style(merchantBuy, Emerald, Color.white, canBuy);
            if (t >= .99f && merchantStatus && (merchantBalance != herd.Data.Gold || merchantDebt != herd.Data.shelterDebt))
            {
                merchantBalance = herd.Data.Gold;
                merchantDebt = herd.Data.shelterDebt;
                merchantStatus.text = needsShelter ? Word($"동물 가격 {price:N0} G  ·  아직 결제되지 않았어요", $"Animal {price:N0} G  ·  Not charged") :
                    herd.Data.shelterDebt > 0 ? UnpaidShelterFees :
                    herd.Data.Gold < price ? Word("구매할 골드가 부족해요","Not enough gold") :
                    Word($"보유 {herd.Data.Gold:N0} G   ·   구매 후 {herd.Data.Gold-price:N0} G",
                        $"Balance {herd.Data.Gold:N0} G   ·   After purchase {herd.Data.Gold-price:N0} G");
            }
        }

        void ShowBoatOffer(ZooAnimal animal)
        {
            HideParkMenu();
            tracking=false;
            showingTrader=true;
            var card=operationsCard=ServiceCard("Animal transport offer", 465, 486);
            operationsShade.GetComponent<UnityEngine.UI.Image>().color = new Color(.02f,.10f,.09f,.22f);
            card.anchoredPosition = Vector2.right * Mathf.Max(0,(safe.rect.width-515)*.45f);
            Glyph(card,ZooIcon.Anchor,-178,187,38,Forest);
            Copy(card,Word("동물 수송선 도착","Animal transport"),30,186,346,52,27,Ink);
            var band = Panel(card,"Animal details",Mid,0,76,392,136,Mist,26,true);
            Panel(band,"Grade",Mid,-119,0,111,111,ZooGrades.ColorFor(animal.rarity),56,true);
            Panel(band,"Portrait",Mid,-119,0,101,101,Cream,51,true);
            DrawPortrait(Picture(band,-119,0,95),animal);
            var title=Copy(band,SpeciesName(animal.prefabKey),63,25,211,44,25,Ink);
            ZooPortraits.ShowSex(title,animal.Female);
            Copy(band,Grade(animal.rarity) + Word($"  ·  입장료 +{ZooOperatingRules.Current.Extra(animal.rarity)} G",
                $"  ·  Ticket +{ZooOperatingRules.Current.Extra(animal.rarity)} G"),60,-22,219,36,17,Forest);
            needsShelter = !ShelterOpen && herd.TraderDestination(animal)==null;
            string help = needsShelter
                ? Word("맞는 사육장이 없어요. 보호소를 먼저 지어 주세요.\n완공까지 수송선이 기다려요.",
                    "No matching habitat. Build a shelter first.\nThe ship will wait until construction ends.")
                : Sheltered >= shelterLimit && herd.TraderDestination(animal)==null
                ? Word("보호소가 가득 찼어요. 구매 후 이 동물을 분양하거나\n기존 동물을 분양해 자리를 비울 수 있어요.",
                    "Shelter full. After purchase, rehome this animal\nor a sheltered animal to make room.")
                : Word("구매 후 사육장에 배치하거나 보호소에 맡기세요.\n거절하면 동물은 배를 타고 돌아가요.",
                    "Place or shelter the animal after purchase.\nDecline to send the animal home.");
            Copy(card,help,0,-38,411,69,17,Ink,TextAnchor.MiddleCenter);
            merchantStatus=Copy(card,Word("접안 중…","Docking…"),0,-98,410,43,18,Forest,TextAnchor.MiddleCenter);
            merchantBuy=ButtonAt(card,"Buy animal",needsShelter ?
                herd.Data.HasWork ? Word("공사 확인","View work") : herd.Data.IsPurchased(MapFacilityKind.Shelter)
                    ? Word("보호소 배치","Place shelter") : Word("보호소 짓기","Build shelter") : Word($"구매  {herd.Store.TraderPrice:N0} G",$"Buy  {herd.Store.TraderPrice:N0} G"),
                ZooIcon.Coin,82,-172,235,67,Emerald,Color.white,BuyTransportAnimal,20);
            Style(merchantBuy,Emerald,Color.white,false);
            ButtonAt(card,"Decline animal",Word("보내기","Decline"),ZooIcon.Arrow,-128,-172,145,67,Mist,Forest,() =>
            {
                if (!herd.Store.DeclineTradingBoat()) { merchantStatus.text = SaveError; return; }
                DepartTrader();
            },18);
        }

        void DepartTrader()
        {
            departureTime = Mathf.Max(merchantTrip + 2.3f, Time.unscaledTime);
            vesselLeaving=true;
            showingTrader=false;
            CloseServices();
            Fly(preTraderFocus,preTraderZoom,false);
        }

        void BuyTransportAnimal()
        {
            if (needsShelter && !ShelterOpen && herd.TraderDestination(herd.Store.TraderAnimal)==null)
            {
                WaitForShelter();
                return;
            }
            if (!herd.Store.BuyTraderAnimal(out var animal))
            {
                merchantStatus.text=herd.Data.shelterDebt > 0 ? UnpaidShelterFees :
                    herd.Data.Gold < herd.Store.TraderPrice ? Word("골드가 부족해요","Not enough gold") : SaveError;
                return;
            }
            if (cargoModel) cargoModel.gameObject.SetActive(false);
            DepartTrader();
            SetCurrent(animal);
            var pen=herd.Pens.FirstOrDefault(p => Availability(animal,p) == ZooHerd.Reject.None);
            if (pen != null) StartPlacementIn(pen);
            else
            {
                BrowseArrivals(false);
                Notify(FullTransport ? Word("분양하거나 보호소 관리에서 다른 동물의 자리를 비워 주세요", "Rehome this animal or clear a shelter slot") :
                    Word("맞는 사육장을 준비하거나 보호소를 이용해 주세요","Prepare a matching habitat or use the shelter"));
            }
        }
    }
}
