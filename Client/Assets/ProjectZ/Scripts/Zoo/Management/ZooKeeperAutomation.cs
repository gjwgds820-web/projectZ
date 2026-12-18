using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        readonly List<ZooKeeper> startingKeepers = new();
        readonly List<(ZooAnimal animal, bool fed, bool petted, int bond, long until, long from)> priorCare = new();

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

        // Count all completed rounds without ticking through months of offline time.
        // The cooldown and the service interval are both shorter than a rest shift.
        long FullRounds(ZooKeeper keeper, int period, long first, long now, out long last)
        {
            long elapsed = now - first;
            long rest = Data.RestSeconds, left = keeper.ShiftLeft(first, rest);
            if (keeper.HasRelief || elapsed < left + rest)
            {
                long available = keeper.HasRelief ? elapsed : Math.Min(elapsed, left - 1);
                long extra = available / period;
                last = first + extra * period;
                return 1 + extra;
            }

            long firstCount = 1 + (left - 1) / period;
            long nextStart = first + left + rest;
            long day = ZooKeeper.Shift + rest;
            long days = (now - nextStart) / day;
            long currentStart = nextStart + days * day;
            long extraToday = Math.Min(now - currentStart, ZooKeeper.Shift - 1) / period;
            last = currentStart + extraToday * period;
            return firstCount + days * (1 + (ZooKeeper.Shift - 1) / period) + 1 + extraToday;
        }

        bool AdvanceCare(ZooAnimal animal, ZooKeeper keeper, HabitatEnvironment habitat, long now)
        {
            if (!keeper.CanPet && animal.fed) return false;
            long start = Math.Max(keeper.careFrom, animal.autoCareFrom);
            int interval = keeper.MinutesIn(habitat, Data.CareMinutesSaved) * 60;
            if (!TryRound(keeper, interval, start, animal.careUntil, now, out long first)) return false;

            // Juniors supply just the missing meal. A manual pet can complete
            // that round, but a second meal alone never increases affection.
            long last = first;
            long rounds = keeper.CanPet ? FullRounds(keeper, interval, first, now, out last) : animal.petted ? 1 : 0;
            if (rounds > 0)
            {
                animal.affection = (int)Math.Min(100L, animal.affection + rounds);
                animal.careUntil = last + Math.Min(interval, ZooCare.Duration);
                animal.fed = animal.petted = false;
                animal.autoCareFrom = last;
                if (keeper.CanPet || !TryRound(keeper, interval, last, animal.careUntil, now, out first)) return true;
            }
            animal.fed = true;
            animal.careUntil = 0;
            animal.autoCareFrom = first;
            return true;
        }

        // Publish one snapshot for every affected habitat. No writes on idle ticks.
        public bool AutoCare(out int cared)
        {
            cared = 0;
            if (Data.keepers.Count == 0 || !Data.IsInstalled(MapFacilityKind.StaffOffice)) return true;
            long now = Now;
            if (now > long.MaxValue - ZooCare.Duration) return false;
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
                var before = (animal, animal.fed, animal.petted, animal.affection, animal.careUntil, animal.autoCareFrom);
                if (AdvanceCare(animal, keeper, habitats[animal.habitatId].environment, now)) priorCare.Add(before);
            }
            if (priorCare.Count == 0 && startingKeepers.Count == 0) return true;
            long previous = Data.settledAt;
            Data.Settle(now);
            bool saved = Save();
            if (saved) cared = priorCare.Count;
            else
            {
                Data.settledAt = previous;
                foreach (var keeper in startingKeepers) keeper.careFrom = 0;
                foreach (var (animal, fed, petted, bond, until, from) in priorCare)
                    (animal.fed, animal.petted, animal.affection, animal.careUntil, animal.autoCareFrom) =
                        (fed, petted, bond, until, from);
            }
            startingKeepers.Clear();
            priorCare.Clear();
            return saved;
        }
    }
}
