using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooOperatingRules
    {
        public int baseTicket, ticketPerLevel, ticketFeePercent, shopFeePercent, feedFeePercent;
        public int[] ticketPerAnimal, ferryCost, animalPrices;
        public int binCost, litterReward, litterChance, nearBinChance, traderChance;
        public float binRange;
        static ZooOperatingRules cached;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => cached = null;
        public static ZooOperatingRules Current
        {
            get
            {
                if (cached != null) return cached;
                var file = Resources.Load<TextAsset>("Tables/ZooOperations");
                var r = file ? JsonUtility.FromJson<ZooOperatingRules>(file.text) : null;
                static bool Values(int[] a, int length) => a?.Length == length &&
                    Array.TrueForAll(a, x => x >= 0 && x <= 100000);
                if (r == null || !Values(r.ticketPerAnimal, 5) || !Values(r.ferryCost, 3) ||
                    !Values(r.animalPrices, 5) || r.baseTicket < 1 || r.ticketPerLevel < 0 ||
                    r.binCost < 0 || r.litterReward < 0 || !(r.binRange > 0) ||
                    new[] {r.ticketFeePercent, r.shopFeePercent, r.feedFeePercent, r.litterChance,
                        r.nearBinChance, r.traderChance}.Any(x => x < 0 || x > 100))
                    throw new InvalidDataException("Invalid Tables/ZooOperations");
                return cached = r;
            }
        }

        public int Extra(ZooRarity grade) => ticketPerAnimal[Math.Max(0, (int)grade - 1)];
    }

    [Serializable]
    public struct ZooCommission
    {
        public long tickets, shops, feed;
        public int ticketCarry, shopCarry, feedCarry;
        public long Total => tickets + shops + feed;
        public bool Valid => tickets >= 0 && shops >= 0 && feed >= 0 &&
            (uint)ticketCarry < 100 && (uint)shopCarry < 100 && (uint)feedCarry < 100;

        static long Charge(long gross, int rate, ref int carry)
        {
            int cents = (int)(gross % 100) * rate + carry;
            carry = cents % 100;
            return gross / 100 * rate + cents / 100;
        }

        // Fractional gold is carried separately per source, even across a hunt or reload.
        public long Post(long gate, long goods, long meals)
        {
            var r = ZooOperatingRules.Current;
            long a = Charge(gate, r.ticketFeePercent, ref ticketCarry);
            // Preserve historical commissions when switching existing stands to purchased stock.
            long b = r.shopFeePercent == 0 ? 0 : Charge(goods, r.shopFeePercent, ref shopCarry);
            long c = Charge(meals, r.feedFeePercent, ref feedCarry);
            tickets += a; shops += b; feed += c;
            return a + b + c;
        }
    }

    // Keep a reason, not translated text. A review describes the visit at the
    // time it ended even if conditions or the player's language change later.
    [Serializable]
    public struct ZooGuestReview
    {
        public enum Topic
        {
            General, FewAnimals, Litter, DirtyPen, PoorHealth, Facilities,
            Clean, Healthy, ManyAnimals, Comfortable, GoodVisit
        }
        public int stars;
        public Topic topic;
        public bool Valid => stars >= 1 && stars <= 5 && (uint)topic <= (uint)Topic.GoodVisit;
    }

    public readonly struct ZooVisitConditions
    {
        readonly int clean, facilities, health, variety, dung;
        public int Quality => (30 * clean + 20 * facilities + 30 * health + 20 * variety) / 100;
        internal ZooVisitConditions(ZooState park, ZooOperations op, long now)
        {
            dung = park.DungCount;
            clean = op.Cleanliness(dung);
            facilities = park.FacilityCondition();
            health = park.AnimalCondition(now);
            variety = park.VarietyScore();
        }

        internal ZooGuestReview.Topic Reason(int stars, int roll)
        {
            if (stars <= 3)
            {
                if (variety == 0) return ZooGuestReview.Topic.FewAnimals;
                if (health < 60) return ZooGuestReview.Topic.PoorHealth;
                if (clean < 75) return dung > 0 ? ZooGuestReview.Topic.DirtyPen : ZooGuestReview.Topic.Litter;
                if (variety <= 30) return ZooGuestReview.Topic.FewAnimals;
                if (health < 85) return ZooGuestReview.Topic.PoorHealth;
                if (clean < 95) return dung > 0 ? ZooGuestReview.Topic.DirtyPen : ZooGuestReview.Topic.Litter;
                if (facilities < 65) return ZooGuestReview.Topic.Facilities;
                return ZooGuestReview.Topic.General;
            }
            for (int i=0; i<4; ++i)
                switch ((i + roll) % 4)
                {
                    case 0 when clean >= 92: return ZooGuestReview.Topic.Clean;
                    case 1 when health >= 90: return ZooGuestReview.Topic.Healthy;
                    case 2 when variety >= 70: return ZooGuestReview.Topic.ManyAnimals;
                    case 3 when facilities >= 75: return ZooGuestReview.Topic.Comfortable;
                }
            return ZooGuestReview.Topic.GoodVisit;
        }
    }

    [Serializable]
    public sealed class ZooOperations
    {
        public const int MaxTrash = 64, MaxBins = 40;
        public ZooCommission fees;
        public long transport, sailings, lastPaidVoyage;
        public bool stopped;
        public int reviewAverage, lastStars, pendingReviews;
        public long[] stars = new long[5];
        public const int ReviewLimit = 5;
        public List<ZooGuestReview> recent = new(ReviewLimit);
        public List<Vector3> litter = new(), bins = new();
        public int storedBins;
        public double cleanSeconds;
        public int lastTraderDay;
        public long Reviews => stars[0] + stars[1] + stars[2] + stars[3] + stars[4];
        public float Rating => Reviews == 0 ? 0 : reviewAverage / 100f;
        public double OverallRating => Reviews == 0 ? 0 :
            (stars[0] + 2d * stars[1] + 3d * stars[2] + 4d * stars[3] + 5d * stars[4]) / Reviews;
        public int Satisfaction => Reviews == 0 ? 60 : Mathf.RoundToInt((reviewAverage - 100) / 4f);
        public int Cleanliness(int dung) => Mathf.Clamp(100 - litter.Count * 8 - dung * 10, 0, 100);
        public int Fare(int ship) => sailings == 0 ? 0 : ZooOperatingRules.Current.ferryCost[ship - 1];
        public bool Paid(long trip) => sailings > 0 && lastPaidVoyage >= trip;
        public bool Valid()
        {
            static bool Points(List<Vector3> items, int max) => items != null && items.Count <= max &&
                items.TrueForAll(p => p.sqrMagnitude < 1e10f);
            return fees.Valid && transport >= 0 && sailings >= 0 && lastTraderDay >= 0 &&
                stars?.Length == 5 && Array.TrueForAll(stars, n => n >= 0 && n <= long.MaxValue / 10) &&
                (recent == null || recent.Count <= ReviewLimit && recent.Count <= Reviews && recent.TrueForAll(row => row.Valid)) &&
                (uint)lastStars <= 5 && pendingReviews >= 0 && reviewAverage >= 0 && reviewAverage <= 500 &&
                Points(litter, MaxTrash) && Points(bins, MaxBins) && storedBins >= 0 &&
                storedBins <= MaxBins - bins.Count && cleanSeconds >= 0 && cleanSeconds < 60;
        }

        public ZooOperations Copy()
        {
            var copy = (ZooOperations)MemberwiseClone();
            copy.stars = (long[])stars.Clone();
            copy.recent = recent == null ? new(ReviewLimit) : new(recent);
            copy.litter = new List<Vector3>(litter);
            copy.bins = new List<Vector3>(bins);
            return copy;
        }

        // Keep family pairs together. Counts 1, 5, 9 and 13 would split a party.
        public int Passengers(int ship, int minute)
        {
            int regular = ZooVisitorRules.Current.Passengers(ship, minute);
            if (regular == 0 || Reviews == 0) return regular;
            int step = Math.Max(1, regular / 4);
            int change = Satisfaction >= 75 ? step : Satisfaction < 45 ? -step : 0;
            int count = Math.Clamp(regular + change, 2, ZooVisits.Capacity(ship));
            if (count % 4 == 1) count += change > 0 ? 1 : -1;
            return count;
        }

        public int Review(ZooVisitConditions conditions, int roll, long copies = 1)
        {
            int value = Review(conditions.Quality, roll, copies);
            recent ??= new(ReviewLimit);
            if (recent.Count == ReviewLimit) recent.RemoveAt(ReviewLimit - 1);
            // A repeated offline sample is still only one distinct comment.
            recent.Insert(0, new ZooGuestReview { stars = value, topic = conditions.Reason(value, roll) });
            return value;
        }

        public int Review(int quality, int roll, long copies = 1)
        {
            // Five overlapping distributions, centred on the condition of the park at exit.
            int value = Mathf.Clamp(1 + (Math.Clamp(quality, 0, 100) + roll - 37) / 25, 1, 5);
            stars[value - 1] += copies;
            lastStars = value;
            reviewAverage = Reviews == copies ? value * 100 : (reviewAverage * 9 + value * 100 + 5) / 10;
            return value;
        }

        public bool Drop(Vector3 place, int roll)
        {
            var rules = ZooOperatingRules.Current;
            if (litter.Count >= MaxTrash || roll >= rules.litterChance) return false;
            foreach (var bin in bins)
                if ((bin - place).sqrMagnitude <= rules.binRange * rules.binRange && roll >= rules.nearBinChance)
                    return false;
            if (litter.Exists(point => (point - place).sqrMagnitude < .4f)) return false;
            litter.Add(place);
            return true;
        }

        internal void Sweep(double seconds, int staff)
        {
            if (staff == 0 || litter.Count == 0) { cleanSeconds = 0; return; }
            cleanSeconds += seconds * staff;
            const int perItem = 9 * ZooVisits.SecondsPerMinute;
            int cleared = (int)Math.Min(litter.Count, Math.Floor(cleanSeconds / perItem));
            if (cleared <= 0) return;
            litter.RemoveRange(0, cleared);
            cleanSeconds = litter.Count == 0 ? 0 : cleanSeconds % perItem;
        }
    }

    public sealed partial class ZooState
    {
        public int FacilityCondition()
        {
            int points = 0, count = 0;
            foreach (var k in visits.kiosks) if (!k.constructing) { points += k.level - 1; ++count; }
            int stalls = count;
            foreach (var pen in care) if (!Constructing(pen.habitatId)) { points += pen.exhibitUpgrades; ++count; }
            return Math.Min(100, 40 + 10 * (visits.port - 1) + Math.Min(20, stalls * 5) +
                (count == 0 ? 0 : 20 * points / count));
        }

        public int VarietyScore()
        {
            int count = 0;
            foreach (var animal in animals) if (animal.Exhibited) ++count;
            return Math.Min(100, count * 10);
        }

        public ZooVisitConditions Conditions(long now, ZooOperations sample = null) => new(this, sample ?? visits.ops, now);
        public int GuestExperience(long now, ZooOperations sample = null) => Conditions(now,sample).Quality;
    }

    public sealed partial class ZooStore
    {
        public bool CleanLitter(int index)
        {
            var trash = Data.visits.ops.litter;
            if (index < 0 || index >= trash.Count) return false;
            var item = trash[index];
            return Trade(ZooOperatingRules.Current.litterReward, () => trash.RemoveAt(index), () => trash.Insert(index, item));
        }

        public bool PlaceWasteBin(Vector3 spot)
        {
            var bins = Data.visits.ops.bins;
            if (bins.Count >= ZooOperations.MaxBins || !(spot.sqrMagnitude < 1e10f) ||
                bins.Exists(p => (spot-p).sqrMagnitude < 2.25f)) return false;
            var ops = Data.visits.ops;
            bool reuse = ops.storedBins > 0;
            return Trade(reuse ? 0 : -ZooOperatingRules.Current.binCost, () =>
            {
                bins.Add(spot);
                if (reuse) --ops.storedBins;
            }, () =>
            {
                bins.RemoveAt(bins.Count-1);
                if (reuse) ++ops.storedBins;
            });
        }

        public bool MoveWasteBin(int index, Vector3 spot)
        {
            var bins = Data.visits.ops.bins;
            if ((uint)index >= bins.Count || !(spot.sqrMagnitude < 1e10f)) return false;
            for (int i=0; i<bins.Count; i++)
                if (i != index && (spot - bins[i]).sqrMagnitude < 2.25f) return false;
            var before = bins[index];
            return Trade(0, () => bins[index] = spot, () => bins[index] = before);
        }

        public bool PayFerry(long trip, int ship)
        {
            var op = Data.visits.ops;
            if (trip < 0 || ship < 1 || ship > 3) return false;
            if (op.Paid(trip)) return true;
            int cost = op.Fare(ship);
            if (Data.Gold < cost) { op.stopped = true; return false; }
            var old = (op.sailings, op.lastPaidVoyage, op.transport, op.stopped);
            bool success = Trade(-cost, () =>
            {
                op.sailings++;
                op.lastPaidVoyage = trip;
                op.transport += cost;
                op.stopped = false;
            }, () => (op.sailings, op.lastPaidVoyage, op.transport, op.stopped) = old);
            return success;
        }
    }
}
