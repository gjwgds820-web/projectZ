using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    public readonly struct ZooManagement
    {
        public const int PerLevel = 20;
        public const int PerUpgrade = 10;
        public static int BaseTicket => ZooOperatingRules.Current.baseTicket;
        public readonly int AnimalTicket;
        public readonly int Animals, Bond, Staff, Facilities, Decorations, Level;
        public int Score => Animals + Bond + Staff + Facilities + Decorations;
        public int Next => Level * PerLevel;
        // Earned levels add one gold each after the initial admission price.
        public int AdmissionPrice => BaseTicket + AnimalTicket + (Level - 1) * ZooOperatingRules.Current.ticketPerLevel;
        public int Ticket => Animals == 0 ? 0 : AdmissionPrice;
        public int FeedLimit => Level - 1;

        internal ZooManagement(ZooState park, ZooAnimal excluding)
        {
            var tariff = ZooOperatingRules.Current;
            AnimalTicket = 0;
            int animals = 0, bond = 0, staff = 0, upgrades = park.visits.port - 1;
            foreach (var a in park.animals)
            {
                if (a == excluding || !a.Exhibited) continue;
                animals += a.appeal;
                AnimalTicket += tariff.Extra(a.rarity);
                bond += a.affection;
            }
            foreach (var keeper in park.keepers) staff += keeper.Points;
            foreach (var pen in park.care) upgrades += pen.exhibitUpgrades;
            foreach (var kiosk in park.visits.kiosks) upgrades += kiosk.level - 1;
            Animals = animals;
            Bond = bond;
            Staff = staff;
            Facilities = upgrades * PerUpgrade;
            Decorations = park.DecorationXp;
            Level = Math.Max(park.zooLevel, 1 + (animals + bond + staff + Facilities + Decorations) / PerLevel);
        }
    }

    public sealed partial class ZooState
    {
        // Live points can change when animals leave. Only successful transactions
        // publish new levels, and the highest earned level is permanent.
        public int zooLevel = 1;
        public ZooManagement Management(long now, ZooAnimal excluding = null) => new ZooManagement(this, excluding);
        public int Ticket => Management(settledAt).Ticket;
        public int TicketAt(long now, ZooAnimal excluding = null) => Management(now, excluding).Ticket;
        public long FeedRevenue
        {
            get
            {
                long total = 0;
                foreach (var item in care) total += item.feedRevenue;
                return total;
            }
        }
    }

    // Each person keeps their own pass throughout the trip, including after
    // a route rebuild. Walking past another window of the same pen is not a reroll.
    public sealed class ZooFeedPass
    {
        public const int Chance = 40;

        // A visitor picks a recipient first. Only that animal's grade affects this purchase.
        public static int ChanceFor(ZooRarity grade, ZooSetEffects sets, bool vip = false) =>
            vip ? 100 : Math.Min(100, sets.FeedChance + ZooGrades.FeedPoints(grade));
        readonly HashSet<string> checkedPens = new();
        public int Purchases { get; private set; }

        public bool TryBuy(string habitatId, int level, int roll, int chance = Chance)
        {
            if (string.IsNullOrEmpty(habitatId) || roll < 0 || roll >= 100 ||
                !checkedPens.Add(habitatId) || level <= Purchases + 1 || roll >= chance) return false;
            Purchases++;
            return true;
        }

        internal void ReleaseUnpaid() => Purchases--;
    }
}
