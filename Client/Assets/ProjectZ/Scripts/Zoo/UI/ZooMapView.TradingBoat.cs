using UnityEngine;
using UnityEngine.UI;
using ProjectZ.MapAuthoring;
using System.Linq;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Transform merchantBoat;
        ZooAnimalCarrier carrier;
        void FrameTransport()
        {
            var harbor = guests.Harbor;
            float zoom = Mathf.Max(5.05f, 7.1f / Mathf.Max(1, view.aspect));
            Fly(harbor.transform.TransformPoint(harbor.CarrierStop + new Vector3(3.1f, 0, 1.05f)), zoom, false);
        }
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
            FrameTransport();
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
                carrier = guests.AnimalCarrier(animal);
                merchantBoat = carrier.Root;
                merchantTrip=Time.unscaledTime;
                vesselLeaving=false;
                herd.Store.TraderPresented = true;
                merchantBalance = -1;
                preTraderFocus=navigation.focus;
                preTraderZoom=view.orthographicSize;
                FrameTransport();
                ShowBoatOffer(animal);
            }
            if (!merchantBoat) return;
            carrier.Sample(Time.unscaledTime - merchantTrip, vesselLeaving, Time.unscaledTime - departureTime);
            if (vesselLeaving)
            {
                if (carrier.Departed)
                {
                    Destroy(merchantBoat.gameObject);
                    merchantBoat = null;
                    carrier = null;
                }
                return;
            }
            if (traderWaiting || !merchantBuy || animal == null) return;
            int price=herd.Store.TraderPrice;
            bool canBuy = carrier.Docked && (needsShelter || herd.Data.Gold >= price && herd.Data.shelterDebt == 0);
            if (merchantBuy.transform.parent.GetComponent<UnityEngine.UI.Button>().interactable != canBuy)
                Style(merchantBuy, Emerald, Color.white, canBuy);
            if (carrier.Docked && merchantStatus && (merchantBalance != herd.Data.Gold || merchantDebt != herd.Data.shelterDebt))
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
            Glyph(card,ZooIcon.Anchor,-175,196,35,Forest);
            Copy(card,Word("용사의 동물 수송선","Hero’s animal ship"),26,196,344,44,26,Ink);
            Copy(card,Word("“제가 직접 포획한 동물이에요!”","“I caught this one on my expedition!”"),
                0,155,408,34,18,Forest,TextAnchor.MiddleCenter);
            var band = Panel(card,"Animal details",Mid,0,65,392,125,Mist,26,true);
            Panel(band,"Grade",Mid,-119,0,111,111,ZooGrades.ColorFor(animal.rarity),56,true);
            Panel(band,"Portrait",Mid,-119,0,101,101,Cream,51,true);
            DrawPortrait(Picture(band,-119,0,95),animal);
            var title=Copy(band,SpeciesName(animal.prefabKey),63,25,211,44,25,Ink);
            ZooPortraits.ShowSex(title,animal.Female);
            Copy(band,Grade(animal.rarity) + Word($"  ·  입장료 +{ZooOperatingRules.Current.Extra(animal.rarity)} G",
                $"  ·  Ticket +{ZooOperatingRules.Current.Extra(animal.rarity)} G"),60,-22,219,36,17,Forest);
            needsShelter = !ShelterOpen && herd.TraderDestination(animal)==null;
            string help = needsShelter
                ? Word("맞는 사육장이 없어요. 보호소를 먼저 지어 주세요.\n완공될 때까지 여기서 기다릴게요.",
                    "No matching habitat. Build a shelter first.\nI’ll wait here until construction ends.")
                : Sheltered >= shelterLimit && herd.TraderDestination(animal)==null
                ? Word("보호소가 가득 찼어요. 구매 후 이 동물을 분양하거나\n기존 동물을 분양해 자리를 비울 수 있어요.",
                    "Shelter full. After purchase, rehome this animal\nor a sheltered animal to make room.")
                : Word("구매 후 사육장에 배치하거나 보호소에 맡기세요.\n거절하시면 제가 데리고 돌아갈게요.",
                    "Place or shelter the animal after purchase.\nIf you decline, I’ll take it home.");
            Copy(card,help,0,-38,411,69,17,Ink,TextAnchor.MiddleCenter);
            merchantStatus=Copy(card,Word("용사가 부두에 배를 대고 있어요…","The hero is docking…"),0,-98,410,43,18,Forest,TextAnchor.MiddleCenter);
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
            departureTime = Mathf.Max(merchantTrip + ZooAnimalCarrier.TripSeconds, Time.unscaledTime);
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
            carrier.Animal.gameObject.SetActive(false);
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
