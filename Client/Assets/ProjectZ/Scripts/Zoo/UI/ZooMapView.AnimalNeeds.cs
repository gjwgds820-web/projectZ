using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text keeperFeedOrder;
        ZooDroppings droppings;

        string AnimalNeedsLabel(ZooAnimal animal, long now)
        {
            double seconds = herd.Data.visits.playSeconds;
            string state = animal.Sick(seconds) ? Word("아픔", "Sick") :
                Word($"스트레스 {animal.AnimalStress(seconds)}%", $"Stress {animal.AnimalStress(seconds)}%");
            bool hungry = animal.Hungry(now);
            if (hungry && animal.HasDung) return state + Word(" · 급여·청소", " · Feed & clean");
            if (hungry) return state + Word(" · 먹이 필요", " · Feed");
            if (animal.HasDung) return state + Word(" · 청소 필요", " · Clean");
            return state + Word(" · 건강", " · Healthy");
        }

        void RefreshKeeperFeedOrder()
        {
            int count = herd.Data.CompatibleFeed(activePen.Region.environment);
            string caption = Word($"사료 상점  ·  사용 가능 {count:N0}개", $"Feed shop  ·  {count:N0} available");
            Change(keeperFeedOrder, caption, ZooIcon.Shop, count == 0 ? Honey : Mist, Forest, MarketAllowed && !GuidingShelter);
        }

        void OrderKeeperFeed()
        {
            if (page != Page.Animal || Current?.Exhibited != true || BondPanelOpen || offer != null || parkGuide) return;
            var feed = ZooKeeperFeed.For(activePen.Region.environment, 1);
            if (feed != null) BrowseMarket(feed.Sku);
        }

        // Only illness uses a floating marker. Droppings exist in world space.
        sealed class AnimalNeedPin
        {
            internal RectTransform root;
            internal ZooNeedMarker marker;
            internal ZooAnimal owner;
        }

        RectTransform needLayer;
        readonly Dictionary<ZooAnimal, AnimalNeedPin> needPins = new();
        readonly List<ZooAnimal> staleNeeds = new();
        readonly Stack<AnimalNeedPin> idleNeeds = new();

        AnimalNeedPin CreateNeedPin()
        {
            var pin = new AnimalNeedPin();
            pin.root = At(needLayer, "Animal care marker", Mid, 0, 0, 54, 54);
            var graphic = pin.marker = pin.root.gameObject.AddComponent<ZooNeedMarker>();
            var button = pin.root.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => HandleNeedPin(pin));
            return pin;
        }

        bool NeedsVisible => savingEnabled && lifeUI && lifeUI.gameObject.activeInHierarchy &&
            herd.Data.parkOpened && !editing && !Shopping && !switchingScene && !InOffice &&
            !OpeningShowActive && !OperationsOpen && !SelectingBin && !BondPanelOpen && !HuntReceiptOpen && !ShelterBillOpen &&
            !parkGuide && !awayShade && !storageShade && !hiringShade && !shutter && offer == null &&
            page is Page.Home or Page.Animal or Page.Pen;

        void HandleNeedPin(AnimalNeedPin pin)
        {
            var animal = pin.owner;
            if (!NeedsVisible || !pin.marker.SameTarget || animal == null || !animal.Exhibited || !herd.Data.animals.Contains(animal)) return;
            tracking = false;
            if (animal.Sick(herd.Data.visits.playSeconds)) SelectAnimal(animal);
        }

        bool TryCleanDropping(Vector2 point)
        {
            if (!droppings || !NeedsVisible) return false;
            var animal = droppings.Hit(view, point, canvas.scaleFactor);
            if (animal == null || !herd.Data.animals.Contains(animal)) return false;
            tracking = false;
            if (!herd.Store.CleanDung(animal)) { Notify(SaveError); return true; }
            droppings.Sync(actors);
            UpdateLifeUI();
            Notify(Word($"배설물 청소   +{ZooStore.DungReward} G", $"Cleaned up   +{ZooStore.DungReward} G"));
            return true;
        }

        bool NeedsPin(ZooAnimal animal) => animal.Exhibited && animal.Sick(herd.Data.visits.playSeconds);

        void TickAnimalNeeds()
        {
            if (!droppings && herd.Data.DungCount > 0) droppings = ZooDroppings.Create(map.transform);
            if (droppings) droppings.Sync(actors);
            if (!NeedsVisible)
            {
                if (needLayer && needLayer.gameObject.activeSelf) needLayer.gameObject.SetActive(false);
                return;
            }
            if (!needLayer)
            {
                needLayer = At(lifeUI, "Animal needs", Mid, 0, 0, 0, 0);
                needLayer.anchorMin = BL;
                needLayer.anchorMax = TR;
                needLayer.SetAsFirstSibling();
            }
            else if (!needLayer.gameObject.activeSelf) needLayer.gameObject.SetActive(true);

            staleNeeds.Clear();
            foreach (var pair in needPins)
                if (!actors.ContainsKey(pair.Key) || !NeedsPin(pair.Key)) staleNeeds.Add(pair.Key);
            foreach (var animal in staleNeeds)
            {
                var pin = needPins[animal];
                pin.owner = null;
                pin.root.gameObject.SetActive(false);
                idleNeeds.Push(pin);
                needPins.Remove(animal);
            }

            foreach (var pair in actors)
            {
                var animal = pair.Key;
                var actor = pair.Value;
                if (!actor || !NeedsPin(animal)) continue;
                Vector3 world = actor.transform.position + Vector3.up * (herd.Radius(animal) + .5f);
                Vector3 point = view.WorldToScreenPoint(world);
                point.y += 25 * canvas.scaleFactor;
                if (point.z < 0 || !lastSafeArea.Contains(point))
                {
                    if (needPins.TryGetValue(animal, out var hidden) && hidden.root.gameObject.activeSelf)
                        hidden.root.gameObject.SetActive(false);
                    continue;
                }
                if (!needPins.TryGetValue(animal, out var pin))
                {
                    pin = idleNeeds.Count > 0 ? idleNeeds.Pop() : CreateNeedPin();
                    needPins.Add(animal, pin);
                    pin.owner = animal;
                }
                if (!pin.root.gameObject.activeSelf) pin.root.gameObject.SetActive(true);
                pin.marker.Configure(animal);
                SetMapPin(pin.root, point);
            }
        }
    }
}
