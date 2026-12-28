using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        readonly List<ZooKeeper> startingKeepers = new();
        readonly List<(ZooAnimal animal, bool fed, bool petted, int bond, long until, long from,
            long meal, ZooAnimalNeeds needs)> priorCare = new();

        // Missed rounds during rest do not accumulate. A job already due resumes
        // at the next work shift, unless a chief's relief team covers that shift.
        bool TryRound(ZooKeeper keeper, int interval, long from, long until, long now, out long due)
        {
            due = 0;
            if (now - from < interval || until > now) return false;
            due = Math.Max(Math.Max(from + interval, until), keeper.cycleStart);
            if (due > now) return false;
            if (keeper.HasRelief || keeper.OnDuty(due, Data.RestSeconds)) return true;
            long wait = keeper.ShiftLeft(due, Data.RestSeconds);
            if (now - due < wait) return false;
            due += wait;
            return true;
        }

        readonly SortedSet<(long due, int index, bool topUp)> careQueue = new();
        readonly List<(int index, bool topUp)> currentRound = new();
        readonly SortedSet<(int fullness, long lastMeal, int index, bool finish)> mealQueue = new();
        readonly HashSet<int> servedThisRound = new();
        readonly HashSet<int> fedNow = new();
        int feedBeforeCare;
        readonly int[] regionalFeedBeforeCare = new int[ZooKeeperFeed.Types];

        static bool CanPetWithoutMeal(ZooAnimal animal, ZooKeeper keeper, long stockAt, long due) =>
            keeper.CanPet && !animal.petted && (animal.fed || stockAt <= due ||
                animal.Fullness(due) > 100 - ZooKeeperFeed.Gain(1));

        long NextRound(ZooAnimal animal, ZooKeeper keeper, int interval, long start,
            long canEatAt, long stockAt, long now)
        {
            if (!keeper.CanPet && animal.fed && !Data.parkOpened) return long.MaxValue;
            long earliest = keeper.CanPet && !animal.petted ? animal.careUntil : Math.Max(canEatAt, animal.careUntil);
            if (!TryRound(keeper, interval, start, earliest, now, out long due)) return long.MaxValue;
            if (Data.parkOpened && (keeper.Strained(due, Data.RestSeconds) || animal.Hungry(due)) &&
                !TryRound(keeper, interval, start, due + interval / 2, now, out due)) return long.MaxValue;
            if (due < canEatAt && !CanPetWithoutMeal(animal, keeper, stockAt, due) &&
                !TryRound(keeper, interval, start, stockAt, now, out due)) return long.MaxValue;
            return due;
        }

        // A final food-only check on the last second of each staffed shift.
        // Anchor it to the keeper's cycle, never the time the app reopened.
        long BeforeRest(ZooKeeper keeper, long start, long canEatAt, long now)
        {
            if (keeper.HasRelief || canEatAt > now || start >= now) return long.MaxValue;
            long first = Math.Max(start + 1, canEatAt);
            long rest = Data.RestSeconds;
            long cycle = keeper.CycleAt(first, rest);
            if (now - cycle < ZooKeeper.Shift - 1) return long.MaxValue;
            long due = cycle + ZooKeeper.Shift - 1;
            if (due < first)
            {
                if (now - due < ZooKeeper.Shift + rest) return long.MaxValue;
                due += ZooKeeper.Shift + rest;
            }
            return due;
        }

        void ScheduleCare(int index, ZooKeeper keeper, long now)
        {
            var animal = Data.animals[index];
            if (keeper == null || keeper.Unpaid || keeper.OnLeave(now)) return;
            long start = Math.Max(Math.Max(keeper.careFrom, keeper.leaveUntil), animal.autoCareFrom);
            var habitat = habitats[animal.habitatId].environment;
            int interval = keeper.MinutesIn(habitat, Data.CareMinutesSaved) * ZooVisits.SecondsPerMinute;
            long stockAt = Data.EarliestFeed(habitat);
            long regular = NextRound(animal, keeper, interval, start, Data.NextKeeperPortion(animal, habitat), stockAt, now);
            long last = BeforeRest(keeper, start, Math.Max(stockAt, animal.MissingPointsAt(1)), now);
            long due = Math.Min(regular, last);
            if (due <= now) careQueue.Add((due, index, last < regular));
        }

        void RememberCare(int index, ZooAnimal animal)
        {
            if (servedThisRound.Add(index))
                priorCare.Add((animal, animal.fed, animal.petted, animal.affection, animal.careUntil,
                    animal.autoCareFrom, animal.lastMealAt, animal.needs));
        }

        void RunRounds(long now)
        {
            while (careQueue.Count > 0)
            {
                long due = careQueue.Min.due;
                currentRound.Clear();
                fedNow.Clear();
                while (careQueue.Count > 0 && careQueue.Min.due == due)
                {
                    var round = careQueue.Min;
                    careQueue.Remove(round);
                    var animal = Data.animals[round.index];
                    var keeper = Data.KeeperFor(animal.habitatId);
                    if (keeper == null || keeper.Unpaid) continue;
                    currentRound.Add((round.index, round.topUp));
                    if (animal.CanEat(due))
                    {
                        bool handoff = round.topUp || !keeper.HasRelief && keeper.ShiftLeft(due, Data.RestSeconds) == 1;
                        mealQueue.Add((animal.Fullness(due), animal.lastMealAt, round.index, handoff));
                    }
                }

                // When supplies run low, always feed the hungriest resident
                // first. Re-rank after every portion and break ties by age
                // of the previous meal, then the stable saved list order.
                while (mealQueue.Count > 0)
                {
                    var next = mealQueue.Min;
                    mealQueue.Remove(next);
                    var animal = Data.animals[next.index];
                    var habitat = habitats[animal.habitatId].environment;
                    if (!next.finish && Data.NextKeeperPortion(animal, habitat) > due) continue;
                    int grade = Data.TakeKeeperPortion(habitat, due, 100 - next.fullness);
                    if (grade == 0) continue;
                    RememberCare(next.index, animal);
                    animal.GiveMeal(due, grade, true);
                    fedNow.Add(next.index);
                    int fullness = animal.Fullness(due);
                    if (fullness < 100) mealQueue.Add((fullness, due, next.index, true));
                }

                foreach (var (index, topUp) in currentRound)
                {
                    var animal = Data.animals[index];
                    var keeper = Data.KeeperFor(animal.habitatId);
                    if (!fedNow.Contains(index) && (topUp || !CanPetWithoutMeal(animal, keeper,
                        Data.EarliestFeed(habitats[animal.habitatId].environment), due)))
                    {
                        // A peer took the last portion. Re-evaluate against the updated stock.
                        ScheduleCare(index, keeper, now);
                        continue;
                    }
                    RememberCare(index, animal);
                    animal.autoCareFrom = due;
                    if (!topUp)
                    {
                        // Completing care earns one point regardless of the
                        // number of rations. Extra food never resets a pet.
                        bool completed = keeper.CanPet || animal.petted;
                        if (completed) animal.affection = Math.Min(100, animal.affection + 1);
                        animal.fed = !completed;
                        animal.petted = false;
                        animal.careUntil = completed ? due + ZooCare.Duration : 0;
                    }
                    ScheduleCare(index, keeper, now);
                }
            }
        }

        // Publish one snapshot for every affected habitat. No writes on idle ticks.
        public bool AutoCare(out int cared)
        {
            cared = 0;
            long now = Now;
            if (now > long.MaxValue - ZooAnimal.MealSeconds) return false;
            StageCare(now);
            if (priorCare.Count == 0 && startingKeepers.Count == 0) return true;
            long previous = Data.settledAt;
            Data.Settle(now);
            bool saved = Save();
            if (saved) cared = priorCare.Count;
            else Data.settledAt = previous;
            FinishCare(saved);
            return saved;
        }

        // Offline ferry checkpoints share a single rollback journal and feed balance.
        void StageCare(long now, bool continuing = false)
        {
            if (!continuing)
            {
                feedBeforeCare = Data.keeperFeed;
                Data.feedStock.CopyTo(regionalFeedBeforeCare, 0);
                servedThisRound.Clear();
            }
            if (Data.keepers.Count == 0 || !Data.IsInstalled(MapFacilityKind.StaffOffice)) return;
            foreach (var keeper in Data.keepers)
            {
                if (keeper.Unpaid || keeper.careFrom != 0 || string.IsNullOrEmpty(keeper.habitatId)) continue;
                // Earlier versions had shifts but no automated care. Start today.
                keeper.careFrom = now;
                startingKeepers.Add(keeper);
            }
            for (int i = 0; i < Data.animals.Count; i++)
            {
                var animal = Data.animals[i];
                if (!animal.Exhibited) continue;
                var keeper = Data.KeeperFor(animal.habitatId);
                ScheduleCare(i, keeper, now);
            }
            RunRounds(now);
        }

        void FinishCare(bool saved)
        {
            if (!saved)
            {
                Data.keeperFeed = feedBeforeCare;
                foreach (var keeper in startingKeepers) keeper.careFrom = 0;
                regionalFeedBeforeCare.CopyTo(Data.feedStock, 0);
                foreach (var (animal, fed, petted, bond, until, from, meal, needs) in priorCare)
                    (animal.fed, animal.petted, animal.affection, animal.careUntil, animal.autoCareFrom,
                        animal.lastMealAt, animal.needs) =
                        (fed, petted, bond, until, from, meal, needs);
            }
            startingKeepers.Clear();
            priorCare.Clear();
        }
    }
}
