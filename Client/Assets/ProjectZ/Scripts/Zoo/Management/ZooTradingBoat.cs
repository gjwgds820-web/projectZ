using System;
using System.Linq;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        // A list avoids Unity materializing an empty nested animal for a null reference.
        public System.Collections.Generic.List<ZooAnimal> heldOffers = new();
    }

    public sealed partial class ZooStore
    {
        // A natural roll still requires an active session. Only an explicitly
        // reserved offer follows the player through construction and restarts.
        public ZooAnimal TraderAnimal { get; private set; }
        internal bool TraderPresented { get; set; }
        internal int TraderOfferDay { get; private set; }
        public int TraderPrice => TraderAnimal == null ? 0 :
            ZooOperatingRules.Current.animalPrices[(int)TraderAnimal.rarity - 1];
        public bool RollTradingBoat()
        {
            var clock = Data.visits;
            if (!Data.parkOpened || clock.MinuteOfDay != 8 * 60 || TraderAnimal != null ||
                clock.ops.lastTraderDay >= clock.DayNumber) return false;
            int previousDay = clock.ops.lastTraderDay;
            clock.ops.lastTraderDay = clock.DayNumber;
            var random = new Random();
            bool arrived = random.Next(100) < ZooOperatingRules.Current.traderChance;
            if (!Save())
            {
                clock.ops.lastTraderDay = previousDay;
                return false;
            }
            return arrived && PrepareTradeOffer(random);
        }

        bool PrepareTradeOffer(Random random)
        {
            var ids = HuntingSpeciesTable.Load().Profiles.Values.Select(p => p.SpeciesId)
                .Where(species.Contains).GroupBy(ZooSpecies.CollectionId).Select(group => group.First()).ToArray();
            if (ids.Length == 0) return false;
            int id = ids[random.Next(ids.Length)];
            int roll = random.Next(100);
            var animal = species.Create(id, species.Visual(species.Key(id)).Name);
            species.RestoreGrade(animal, roll < 55 ? ZooRarity.Uncommon : roll < 85 ? ZooRarity.Rare :
                roll < 97 ? ZooRarity.Epic : ZooRarity.Legendary);
            animal.huntId = "ferry-" + animal.id;
            animal.captureName = animal.name;
            animal.capturedUtc = DateTimeOffset.FromUnixTimeSeconds(Now).UtcDateTime.ToString("O");
            animal.pending = true;
            TraderOfferDay = Data.visits.DayNumber;
            TraderPresented = false;
            TraderAnimal = animal;
            return true;
        }

        public bool OfferHeld => Data.heldOffers.Count == 1;

        public bool HoldTradingBoat()
        {
            var animal = TraderAnimal;
            if (animal == null) return false;
            if (!OfferHeld && !Trade(0, () => Data.heldOffers.Add(animal), () => Data.heldOffers.Clear())) return false;
            TraderPresented = true;
            return true;
        }

        public bool DeclineTradingBoat()
        {
            var offer = TraderAnimal;
            if (OfferHeld && !Trade(0, () => Data.heldOffers.Clear(), () => Data.heldOffers.Add(offer))) return false;
            TraderAnimal = null;
            TraderPresented = false;
            return true;
        }

        bool CanReceiveOffer(ZooAnimal animal)
        {
            if (Data.IsInstalled(MapFacilityKind.Shelter)) return true;
            var map = habitats.Values.FirstOrDefault()?.Map;
            return map && new ZooHerd(this,species,map).TraderDestination(animal) != null;
        }

        public bool BuyTraderAnimal(out ZooAnimal bought)
        {
            bought = null;
            var offer = TraderAnimal;
            bool held = OfferHeld;
            if (offer == null || Data.shelterDebt > 0 || Data.animals.Contains(offer) || !CanReceiveOffer(offer) ||
                !Trade(-TraderPrice, () => { Data.animals.Add(offer); Data.heldOffers.Clear(); },
                    () => { Data.animals.Remove(offer); if (held) Data.heldOffers.Add(offer); })) return false;
            bought = offer;
            TraderAnimal = null;
            return true;
        }
    }
}
