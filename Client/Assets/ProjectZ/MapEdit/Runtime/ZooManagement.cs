using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    public readonly struct ZooManagement
    {
        public const int PerLevel = 20;
        public const int PerUpgrade = 10;
        public readonly int Animals, Bond, Staff, Facilities, Level;
        public int Score => Animals + Bond + Staff + Facilities;
        public int Next => Level * PerLevel;
        public int Ticket => Animals == 0 ? 0 : Level;
        public int FeedLimit => Level - 1;

        internal ZooManagement(ZooState park, ZooAnimal excluding)
        {
            int animals = 0, bond = 0, staff = 0, upgrades = park.visits.port - 1;
            foreach (var a in park.animals)
            {
                if (a == excluding || !a.Exhibited) continue;
                animals += a.appeal;
                bond += a.affection;
            }
            foreach (var keeper in park.keepers) staff += keeper.Points;
            foreach (var pen in park.care) upgrades += pen.exhibitUpgrades;
            foreach (var kiosk in park.visits.kiosks) upgrades += kiosk.level - 1;
            Animals = animals;
            Bond = bond;
            Staff = staff;
            Facilities = upgrades * PerUpgrade;
            Level = Math.Max(park.zooLevel, 1 + (animals + bond + staff + Facilities) / PerLevel);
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
        readonly HashSet<string> checkedPens = new();
        public int Purchases { get; private set; }

        public bool TryBuy(string habitatId, int level, int roll)
        {
            if (string.IsNullOrEmpty(habitatId) || roll < 0 || roll >= 100 ||
                !checkedPens.Add(habitatId) || level <= Purchases + 1 || roll >= Chance) return false;
            Purchases++;
            return true;
        }

        internal void ReleaseUnpaid() => Purchases--;
    }
}
