using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    // Park seconds are the common timeline for the island, hunting and offline simulation.
    // Keep one visible pile per animal until it is removed. A pile never moves with its owner.
    [Serializable]
    public struct ZooAnimalNeeds
    {
        public bool started, dirty;
        public double lastFed, nextPile, dirtySince;
        public long observedMeal, keeperMeal;
        public int feedGrade, foodSeconds;
        public long fullnessAt;
        public string habitat;
        public float x, z;
    }

    public sealed partial class ZooAnimal
    {
        public const int GrowthSeconds = ZooVisits.SecondsPerDay;
        public const float HatchlingScale = .55f;
        public long hatchedAt;
        public float Growth(long now) => hatchedAt <= 0 || !Hatched ? 1f :
            (float)Math.Min(1d, Math.Max(0, now - hatchedAt) / (double)GrowthSeconds);
        public float GrowthScale(long now) => HatchlingScale + (1f - HatchlingScale) * Growth(now);

        public ZooAnimalNeeds needs;
        public bool HasDung => Exhibited && needs.dirty && needs.habitat == habitatId;

        // A full park day without a meal or with the same pile causes illness.
        // A new meal or a cleanup clears only its own cause, not the other one.
        public int AnimalStress(double parkSeconds)
        {
            if (!Exhibited || !needs.started) return 0;
            double missed = needs.observedMeal == lastMealAt ? parkSeconds - needs.lastFed : 0;
            double dirty = HasDung ? parkSeconds - needs.dirtySince : 0;
            return (int)(Math.Min(1d, Math.Max(0d, Math.Max(missed, dirty) / ZooVisits.SecondsPerDay)) * 100);
        }

        public bool Sick(double parkSeconds) => AnimalStress(parkSeconds) == 100;
    }

    public sealed partial class ZooState
    {
        public int keeperFeed;
        public long keeperFeedSince;
        public const int WakeHour = 8;
        public bool AnimalsAsleep => parkOpened && (visits.MinuteOfDay >= ZooVisits.Closes || visits.MinuteOfDay < WakeHour * 60);

        public int DungCount
        {
            get
            {
                int total = 0;
                foreach (var animal in animals) if (animal.HasDung) ++total;
                return total;
            }
        }

        public int AnimalCondition(long now)
        {
            int health = 0, count = 0;
            foreach (var animal in animals)
            {
                if (!animal.Exhibited) continue;
                int stress = animal.AnimalStress(visits.playSeconds);
                int penalty = (animal.Hungry(now) ? 20 : 0) + stress / 2 + (stress >= 100 ? 30 : 0);
                health += Math.Max(0, 100 - penalty);
                count++;
            }
            return count == 0 ? 0 : health / count;
        }

        static bool FiniteNeed(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        internal bool ValidAnimalNeeds()
        {
            if (!ValidFeedStock() || keeperFeed < 0 || keeperFeed > ZooStore.MaxKeeperFeed || keeperFeedSince < 0 || keeperFeedSince > settledAt)
                return false;
            foreach (var animal in animals)
            {
                if (animal == null || animal.hatchedAt < 0 || animal.hatchedAt > settledAt ||
                    animal.hatchedAt > 0 && !animal.Hatched) return false;
                var n = animal.needs;
                if (n.feedGrade < 0 || n.feedGrade > 3 || n.keeperMeal < 0 || n.keeperMeal > settledAt) return false;
                if (n.foodSeconds < 0 || n.foodSeconds > ZooAnimal.MealSeconds || n.fullnessAt < 0 ||
                    n.fullnessAt > settledAt) return false;
                animal.RestoreNutrition(settledAt);
                if (!n.started && !n.dirty) continue;
                if (!n.started || !FiniteNeed(n.lastFed) || !FiniteNeed(n.nextPile) ||
                    !FiniteNeed(n.dirtySince) || n.lastFed < 0 || n.nextPile < 0 || n.dirtySince < 0 ||
                    n.observedMeal < 0 || n.observedMeal > settledAt || !FiniteNeed(n.x) || !FiniteNeed(n.z))
                    return false;
            }
            return true;
        }
    }

    public sealed partial class ZooStore
    {
        public const int MaxKeeperFeed = 9999, DungReward = 10;
        const int PileInterval = 4 * 60 * ZooVisits.SecondsPerMinute;
        readonly List<(ZooAnimal owner, ZooAnimalNeeds before)> priorNeeds = new();


        public bool CleanDung(ZooAnimal owner)
        {
            if (owner == null || !owner.HasDung || !Data.animals.Contains(owner)) return false;
            var previous = owner.needs;
            return Trade(DungReward, () =>
            {
                owner.needs.dirty = false;
                owner.needs.nextPile = Data.visits.playSeconds + PileInterval;
            }, () => owner.needs = previous);
        }

        static int CleaningDelay(ZooKeeper keeper) => (40 - 10 * keeper.grade) * ZooVisits.SecondsPerMinute;

        // Once per game second is sufficient even when a hunt advances the park in substeps.
        public void AdvanceAnimalNeeds(double fromParkSeconds, double toParkSeconds, long now)
        {
            if (!Data.parkOpened || Math.Floor(toParkSeconds) <= Math.Floor(fromParkSeconds)) return;
            long rest = Data.RestSeconds;
            foreach (var animal in Data.animals)
            {
                if (!animal.Exhibited) continue;
                ref var n = ref animal.needs;
                if (!n.started)
                {
                    n.started = true;
                    n.lastFed = fromParkSeconds;
                }
                if (n.habitat != animal.habitatId)
                {
                    n.habitat = animal.habitatId;
                    n.dirty = false;
                    // Stagger the first piles so simultaneous placements do not overlap in time.
                    int phase = 0;
                    foreach (char c in animal.id) phase = (phase * 31 + c) % 90;
                    n.nextPile = fromParkSeconds + (30 + phase) * ZooVisits.SecondsPerMinute;
                }
                if (animal.lastMealAt != n.observedMeal)
                {
                    n.observedMeal = animal.lastMealAt;
                    n.lastFed = Math.Max(fromParkSeconds, toParkSeconds - Math.Max(0L, now - animal.lastMealAt));
                }
                if (n.nextPile > toParkSeconds && !n.dirty) continue;
                if (!n.dirty)
                {
                    n.dirty = true;
                    n.dirtySince = n.nextPile;
                    n.x = animal.x;
                    n.z = animal.z;
                }
                var keeper = Data.KeeperFor(animal.habitatId);
                if (keeper == null || keeper.Unpaid || keeper.OnLeave(now) || now < keeper.shiftOrigin) continue;
                // When loading mid-rest, account for work completed before the
                // shift ended, but never remove a pile created during the rest.
                long shift = keeper.CycleAt(now, rest);
                long through = keeper.HasRelief || keeper.OnDuty(now, rest) ? now : shift + ZooKeeper.Shift - 1;
                double cutoff = toParkSeconds - (now - through);
                if (cutoff <= fromParkSeconds) continue;
                long firstWork = Math.Max(keeper.careFrom, keeper.HasRelief ? keeper.leaveUntil : shift);
                int delay = CleaningDelay(keeper) * (keeper.Strained(through, rest) ? 2 : 1);
                double clean = Math.Max(n.dirtySince, toParkSeconds - (now - firstWork)) + delay;
                if (clean > cutoff) continue;
                // Skip complete cleaning cycles in long absences. Automatic cleaning never pays gold.
                clean += Math.Floor((cutoff - clean) / (PileInterval + delay)) * (PileInterval + delay);
                n.nextPile = clean + PileInterval;
                n.dirty = n.nextPile <= toParkSeconds;
                if (n.dirty)
                {
                    n.dirtySince = n.nextPile;
                    n.x = animal.x;
                    n.z = animal.z;
                }
            }
        }

        void CaptureAnimalNeeds()
        {
            priorNeeds.Clear();
            foreach (var animal in Data.animals)
                if (animal.Exhibited) priorNeeds.Add((animal, animal.needs));
        }

        void FinishAnimalNeeds(bool saved)
        {
            if (!saved)
                foreach (var change in priorNeeds) change.owner.needs = change.before;
            priorNeeds.Clear();
        }
    }
}
