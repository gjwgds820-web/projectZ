using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        readonly List<ZooKeeper> startingKeepers = new();
        readonly List<(ZooAnimal animal, bool fed, bool petted, int bond, long until, long from, long meal)> priorCare = new();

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

        bool AdvanceCare(ZooAnimal animal, ZooKeeper keeper, HabitatEnvironment habitat, long now)
        {
            if (!keeper.CanPet && animal.fed && !Data.parkOpened) return false;
            long start = Math.Max(keeper.careFrom, animal.autoCareFrom);
            int interval = keeper.MinutesIn(habitat, Data.CareMinutesSaved) * 60;
            long rest = Data.RestSeconds, served = 0;
            Dictionary<long, (long at, long count)> phases = null;
            while (TryRound(keeper, interval, start, animal.careUntil, now, out long due))
            {
                // Hunger or a full stress meter adds half an interval, once per round.
                // Test the scheduled instant, not login time. Crossing into rest
                // defers the job to the next shift unless a relief keeper covers it.
                if (Data.parkOpened && (keeper.Strained(due, rest) || animal.Hungry(due)) &&
                    !TryRound(keeper, interval, start, due + interval / 2, now, out due)) break;
                ++served;
                bool completed = keeper.CanPet || animal.petted;
                if (completed) animal.affection = Math.Min(100, animal.affection + 1);
                animal.fed = !completed;
                animal.petted = false;

                // Once a feeding lands on a previously visited shift phase the
                // following rounds repeat exactly. Skip entire cycles on long absences.
                if (now - due > ZooKeeper.Shift + rest && (keeper.CanPet || !completed))
                {
                    phases ??= new();
                    long phase = due - keeper.CycleAt(due, rest);
                    if (phases.TryGetValue(phase, out var previous))
                    {
                        long length = due - previous.at;
                        long cycles = (now - due) / length;
                        if (keeper.CanPet)
                            animal.affection = (int)Math.Min(100L, animal.affection + cycles * (served - previous.count));
                        due += length * cycles;
                        phases.Clear();
                    }
                    else phases.Add(phase, (due, served));
                }
                animal.lastMealAt = animal.autoCareFrom = start = due;
                animal.careUntil = completed ? due + Math.Min(interval, ZooCare.Duration) : 0;
                if (!keeper.CanPet && animal.fed && !Data.parkOpened) break;
            }
            return served != 0;
        }

        // Publish one snapshot for every affected habitat. No writes on idle ticks.
        public bool AutoCare(out int cared)
        {
            cared = 0;
            long now = Now;
            if (now > long.MaxValue - ZooCare.Duration * 2L) return false;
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

        void StageCare(long now)
        {
            if (Data.keepers.Count == 0 || !Data.IsInstalled(MapFacilityKind.StaffOffice)) return;
            foreach (var keeper in Data.keepers)
            {
                if (keeper.careFrom != 0 || string.IsNullOrEmpty(keeper.habitatId)) continue;
                // Earlier versions had shifts but no automated care. Start today.
                keeper.careFrom = now;
                startingKeepers.Add(keeper);
            }
            foreach (var animal in Data.animals)
            {
                if (!animal.Exhibited || animal.careUntil > now) continue;
                var keeper = Data.KeeperFor(animal.habitatId);
                if (keeper == null) continue;
                var before = (animal, animal.fed, animal.petted, animal.affection, animal.careUntil, animal.autoCareFrom, animal.lastMealAt);
                if (AdvanceCare(animal, keeper, habitats[animal.habitatId].environment, now)) priorCare.Add(before);
            }
        }

        void FinishCare(bool saved)
        {
            if (!saved)
            {
                foreach (var keeper in startingKeepers) keeper.careFrom = 0;
                foreach (var (animal, fed, petted, bond, until, from, meal) in priorCare)
                    (animal.fed, animal.petted, animal.affection, animal.careUntil, animal.autoCareFrom, animal.lastMealAt) =
                        (fed, petted, bond, until, from, meal);
            }
            startingKeepers.Clear();
            priorCare.Clear();
        }
    }
}
