using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooSetRules
    {
        public int ticketThreshold, ticketPercent, feedThreshold, feedChancePoints;
        static ZooSetRules cached;
        public static ZooSetRules Current
        {
            get
            {
                if (cached != null) return cached;
                var file = Resources.Load<TextAsset>("Tables/ZooSets");
                var rules = file ? JsonUtility.FromJson<ZooSetRules>(file.text) : null;
                if (rules == null || rules.ticketThreshold < 2 || rules.feedThreshold <= rules.ticketThreshold ||
                    rules.ticketPercent < 0 || rules.ticketPercent > 100 || rules.feedChancePoints < 0 || rules.feedChancePoints > 100)
                    throw new InvalidDataException("Invalid zoo set rules");
                return cached = rules;
            }
        }
    }

    public readonly struct ZooSetEffects
    {
        public readonly int Group, Diversity;
        public ZooSetEffects(int group, int diversity) { Group = group; Diversity = diversity; }

        // The global collection applies only at a populated exhibit.
        internal int Mask(int threshold) => Group == 0 ? 0 :
            (Group >= threshold ? 1 : 0) | (Diversity >= threshold ? 2 : 0);
        internal static int Bonuses(int mask) => (mask & 1) + ((mask >> 1) & 1);
        public int ExtraTicketPercent => Bonuses(Mask(ZooSetRules.Current.ticketThreshold)) * ZooSetRules.Current.ticketPercent;
        public int FeedChance => Math.Min(100, ZooFeedPass.Chance +
            Bonuses(Mask(ZooSetRules.Current.feedThreshold)) * ZooSetRules.Current.feedChancePoints);
    }

    public sealed partial class ZooState
    {
        [NonSerialized] HashSet<string> visibleSpecies;

        public ZooSetEffects SetsAt(string habitatId)
        {
            visibleSpecies ??= new HashSet<string>(StringComparer.Ordinal);
            visibleSpecies.Clear();
            int count = 0;
            foreach (var animal in animals)
            {
                if (!animal.Exhibited) continue;
                visibleSpecies.Add(animal.prefabKey);
                if (animal.habitatId == habitatId) ++count;
            }
            return new ZooSetEffects(count, visibleSpecies.Count);
        }
    }

    // Members of the same arriving party paid the same price and watch together.
    // Preserve the price at the gate even if the zoo levels up during a tour.
    public sealed class ZooSetPass
    {
        internal readonly int fare, guests;
        internal int paidMask;
        // Keep the visitor's spending rate for the entire tour, even when the
        // next ferry has already replaced the current manifest.
        public int Multiplier { get; }
        public bool Vip => Multiplier > 1;
        internal ZooSetPass(int fare, int guests, int multiplier)
        {
            this.fare = fare;
            this.guests = guests;
            Multiplier = multiplier;
        }
    }

    public sealed partial class ZooStore
    {
        public bool Issue(long trip, int start, int count, out int paid, out ZooSetPass pass)
        {
            pass = null;
            if (!Issue(trip, start, count, out paid)) return false;
            pass = new ZooSetPass(paid / count, count, Data.visits.IsVip(start) ? ZooVisitorRules.Current.vipMultiplier : 1);
            return true;
        }

        public bool ViewExhibit(ZooSetPass pass, string habitatId, out int paid)
        {
            paid = 0;
            if (!Data.visits.OpenNow || pass == null || !habitats.TryGetValue(habitatId, out var region) || !Data.IsOpen(region) || Data.Constructing(habitatId)) return false;
            var rules = ZooSetRules.Current;
            int fresh = Data.SetsAt(habitatId).Mask(rules.ticketThreshold) & ~pass.paidMask;
            if (fresh == 0) return true;
            long perPerson = (pass.fare * (long)rules.ticketPercent + 50) / 100;
            long total = perPerson * pass.guests * ZooSetEffects.Bonuses(fresh);
            var sales = Data.visits;
            if (total > int.MaxValue || sales.ticketRevenue > long.MaxValue - total) return false;
            if (total > 0 && !Sale(new ZooHuntProceeds { Tickets = total },
                () => { sales.ticketRevenue += total; sales.setRevenue += total; },
                () => { sales.ticketRevenue -= total; sales.setRevenue -= total; })) return false;
            pass.paidMask |= fresh;
            paid = (int)total;
            return true;
        }
    }
}
