using System;
using System.Collections.Generic;
using System.Globalization;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooEgg
    {
        public string id;
        public int speciesId;
        public ZooRarity rarity;

        internal bool Valid(ZooSpecies species) => Guid.TryParseExact(id, "N", out _) &&
            species.Contains(speciesId) && ZooGrades.Valid(rarity);
    }

    [Serializable]
    public sealed class ZooIncubator
    {
        public const int MaxCount = 3, MaxLevel = 3;
        public int level = 1;
        // Positive bay numbers are one-based. Old saves used array order and
        // have no bay field (zero). Purchased units start in storage.
        internal const int Storage = -1;
        [SerializeField] internal int bay;
        [SerializeField] ZooEgg egg;
        [SerializeField] long startedAt;
        [SerializeField] int taps;
        [SerializeField] long dutyAnchor;
        [SerializeField] double parkAnchor, attendedSeconds;
        [NonSerialized] ZooState park;

        public bool Occupied => startedAt > 0;
        public ZooEgg Egg => Occupied ? egg : null;
        public int Taps => taps;
        public int Seconds => SecondsAt(level);
        public int TapGoal => TapGoalAt(level);
        public int UpgradeCost => level switch { 1 => 150, 2 => 300, _ => 0 };
        public static int MinutesAt(int tier) => tier switch { 1 => 60, 2 => 45, 3 => 30, _ => 0 };
        public static int SecondsAt(int tier) => MinutesAt(tier) * ZooVisits.SecondsPerMinute;
        public static int TapGoalAt(int tier) => tier switch { 1 => 10000, 2 => 7500, 3 => 5000, _ => 0 };

        // Attended game time and taps have independent finish lines.
        // ZooVisits is shared by the park and hunt and advanced on offline settlement.
        // Count the intersection of staffed shifts and the park's daytime windows.
        static double Daylight(double end)
        {
            const int day = ZooVisits.SecondsPerDay;
            const int open = (ZooVisits.Closes - ZooVisits.Opens) * ZooVisits.SecondsPerMinute;
            return Math.Floor(end / day) * open + Math.Min(open, end % day);
        }

        double Elapsed(long now, int ticksPerMinute = ZooVisits.SecondsPerMinute)
        {
            var keeper = park?.keepers == null ? null : park.NurseryKeeper;
            int goal = MinutesAt(level) * ticksPerMinute;
            if (!Occupied || keeper == null || keeper.Unpaid || attendedSeconds >= goal) return attendedSeconds;
            double span = Math.Max(0, Math.Min(now - dutyAnchor, park.visits.playSeconds - parkAnchor));
            if (span <= 0) return attendedSeconds;
            long shift = 12L * 60 * ticksPerMinute;
            long rest = shift - park.RestMinutesSaved * ticksPerMinute;
            double worked = attendedSeconds;
            long at = dutyAnchor;
            while (at - dutyAnchor < span && worked < goal)
            {
                var (working, length) = keeper.DutyAt(at, rest, shift);
                double offset = at - dutyAnchor;
                if (working)
                {
                    double daylight = Daylight(parkAnchor + Math.Min(span, offset + length)) - Daylight(parkAnchor + offset);
                    worked += daylight;
                    // A full night shift on a 24-hour cycle repeats at the same
                    // hours every day until the schedule changes.
                    if (daylight == 0 && length == shift && shift + rest == ZooVisits.SecondsPerDay) break;
                }
                if (length >= span - offset) break;
                at += length;
            }
            return Math.Min(goal, worked);
        }

        internal void MigrateStaffClock(ZooState data)
        {
            if (!Occupied) return;
            int oldGoal = MinutesAt(level) * 60;
            if (oldGoal <= 0 || startedAt > data.settledAt ||
                dutyAnchor != 0 && (dutyAnchor < startedAt || dutyAnchor > data.settledAt) ||
                !(attendedSeconds >= 0 && attendedSeconds <= oldGoal && parkAnchor >= 0 && parkAnchor < double.MaxValue))
                throw new System.IO.InvalidDataException("Invalid legacy incubation time");
            park = data;
            double oldWork = dutyAnchor == 0 ? Math.Min(oldGoal, data.settledAt - startedAt) : Elapsed(data.settledAt, 60);
            attendedSeconds = oldWork * ZooVisits.SecondsPerMinute / 60;
            dutyAnchor = data.settledAt;
            parkAnchor = data.visits.playSeconds;
        }

        internal void Bind(ZooState data)
        {
            park = data;
            if (!Occupied || dutyAnchor != 0) return;
            // Preserve old progress through the last saved instant without letting
            // an unstaffed machine earn additional time after the migration.
            attendedSeconds = Math.Min(Seconds, data.settledAt - startedAt);
            dutyAnchor = data.settledAt;
            parkAnchor = data.visits.playSeconds;
        }

        internal Action Checkpoint(long now)
        {
            if (!Occupied || park == null) return null;
            var prior = (attendedSeconds, dutyAnchor, parkAnchor);
            attendedSeconds = Elapsed(now);
            dutyAnchor = now;
            parkAnchor = park.visits.playSeconds;
            return () => (attendedSeconds, dutyAnchor, parkAnchor) = prior;
        }
        public bool Ready(long now) => Occupied && (taps >= TapGoal || Elapsed(now) >= Seconds);
        public int RemainingSeconds(long now) => !Occupied || Ready(now) ? 0 : Seconds - (int)Elapsed(now);
        public int RemainingTaps(long now) => !Occupied || Ready(now) ? 0 : TapGoal - taps;
        public float TimeProgress(long now) => Occupied ? (float)Math.Min(1.0, Elapsed(now) / Seconds) : 0;
        public float TapProgress(long now) => Occupied ? taps / (float)TapGoal : 0;
        public float Progress(long now) => Math.Max(TimeProgress(now), TapProgress(now));

        internal void Start(ZooEgg source, long now, ZooState data = null)
        {
            egg = source;
            startedAt = dutyAnchor = now;
            park = data;
            parkAnchor = park?.visits.playSeconds ?? 0;
            attendedSeconds = 0;
        }

        internal void AddTap(int delta) => taps += delta;

        internal bool Valid(ZooSpecies species, long now, HashSet<string> ids)
        {
            if (level < 1 || level > MaxLevel || startedAt < 0 || startedAt > now || taps < 0 || taps > TapGoal ||
                !(attendedSeconds >= 0 && attendedSeconds <= Seconds && parkAnchor >= 0 && parkAnchor < double.MaxValue) ||
                dutyAnchor != 0 && (dutyAnchor < startedAt || dutyAnchor > now))
                return false;
            // JsonUtility may materialize a null inline class with all fields zeroed.
            if (!Occupied) return taps == 0 && (egg == null || string.IsNullOrEmpty(egg.id) &&
                egg.speciesId == 0 && egg.rarity == ZooRarity.Legacy);
            return egg != null && egg.Valid(species) && ids.Add(egg.id);
        }
    }

    public sealed partial class ZooState
    {
        public List<ZooEgg> eggs = new();
        public ZooIncubator[] incubators = Array.Empty<ZooIncubator>();
        public int OwnedIncubators => incubators.Length;
        public static int IncubatorCost(int number) => number switch { 1 => 150, 2 => 300, 3 => 600, _ => 0 };
        public int NextIncubatorCost => IncubatorCost(OwnedIncubators + 1);
        public static int IncubatorCapacity(int officeLevel) => officeLevel >= 5 ? 3 : officeLevel >= 3 ? 2 : 1;
        public int IncubatorLimit => IncubatorCapacity(OfficeLevel);
        public int StoredIncubators => OwnedIncubators - PlacedIncubators;
        public int PlacedIncubators
        {
            get
            {
                int count = 0;
                foreach (var machine in incubators) if (machine.bay > 0) count++;
                return count;
            }
        }

        public ZooIncubator IncubatorAt(int slot)
        {
            if ((uint)slot >= ZooIncubator.MaxCount) return null;
            foreach (var machine in incubators)
                if (machine.bay == slot + 1) return machine;
            return null;
        }

        // Reinstall the best available unit first, preserving paid upgrades.
        internal ZooIncubator NextStoredIncubator
        {
            get
            {
                ZooIncubator best = null;
                foreach (var machine in incubators)
                    if (machine.bay == ZooIncubator.Storage && (best == null || machine.level > best.level))
                        best = machine;
                return best;
            }
        }

        void RestoreIncubatorBays(int active)
        {
            // Only the former first, unused starter machine was free. Paid and
            // upgraded units retain their levels, even if the office is smaller.
            int first = !incubators[0].Occupied && incubators[0].level == 1 ? 1 : 0;
            int vacancies = IncubatorLimit - active;
            for (int i = first; i < incubators.Length; ++i)
            {
                var machine = incubators[i];
                machine.bay = machine.Occupied || vacancies > 0 ? i+1 : ZooIncubator.Storage;
                if (!machine.Occupied && vacancies > 0) vacancies--;
            }
            if (first != 0)
            {
                var retained = new ZooIncubator[incubators.Length - first];
                Array.Copy(incubators, first, retained, 0, retained.Length);
                incubators = retained;
            }
        }

        internal bool ValidIncubation(ZooSpecies species, HashSet<string> ids)
        {
            eggs ??= new List<ZooEgg>();
            incubators ??= Array.Empty<ZooIncubator>();
            if (incubators.Length > ZooIncubator.MaxCount) return false;
            foreach (var egg in eggs)
                if (egg == null || !egg.Valid(species) || !ids.Add(egg.id)) return false;
            int legacy = 0, active = 0, bays = 0;
            foreach (var machine in incubators)
            {
                if (machine == null || !machine.Valid(species, settledAt, ids)) return false;
                machine.Bind(this);
                if (machine.Occupied) active++;
                if (machine.bay == 0) legacy++;
                else if (machine.bay == ZooIncubator.Storage)
                {
                    if (machine.Occupied) return false;
                }
                else
                {
                    if (machine.bay < 1 || machine.bay > ZooIncubator.MaxCount) return false;
                    int bit = 1 << machine.bay;
                    if ((bays & bit) != 0) return false;
                    bays |= bit;
                }
            }
            if (legacy > 0)
            {
                if (legacy != incubators.Length) return false;
                RestoreIncubatorBays(active);
            }
            // Legacy eggs may finish above the cap. Claiming them puts the
            // machine in storage until the office has enough room.
            // Reconcile the old 1/2/3 limits without discarding a paid unit or an active egg.
            int excess = PlacedIncubators - Math.Max(IncubatorLimit, active);
            for (int i = incubators.Length - 1; i >= 0 && excess > 0; --i)
            {
                if (incubators[i].Occupied || incubators[i].bay == ZooIncubator.Storage) continue;
                incubators[i].bay = ZooIncubator.Storage;
                --excess;
            }
            return OwnedIncubators == 0 && eggs.Count == 0 ||
                installed != null && IsInstalled(MapFacilityKind.StaffOffice);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
        public const int TestEggBatch = 12, MaxTestEggs = 60;
        public bool CanGrantTestEggs => eggs.Count <= MaxTestEggs - TestEggBatch &&
            !NeedsLand && !FirstHunt && IsInstalled(MapFacilityKind.StaffOffice);
#endif
    }

    public sealed partial class ZooStore
    {
        // ZooStore.Save publishes a full park snapshot. Group taps but commit the
        // finishing tap immediately. Other successful saves also reset this counter.
        const int TapsPerSave = 50;
        int unsavedIncubatorTaps;
        bool CanIncubate => !Data.NeedsLand && !Data.FirstHunt && Data.IsInstalled(MapFacilityKind.StaffOffice);
        ZooIncubator MachineAt(int slot) => CanIncubate && !Data.work.AtMachine(slot) ? Data.IncubatorAt(slot) : null;

        public bool BuyIncubator()
        {
            int price = Data.NextIncubatorCost;
            if (!CanIncubate || price <= 0 || Data.Gold < price) return false;
            var previous = Data.incubators;
            var next = new ZooIncubator[previous.Length + 1];
            previous.CopyTo(next, 0);
            next[previous.Length] = new ZooIncubator { bay = ZooIncubator.Storage };
            return Trade(-price, () => Data.incubators = next, () => Data.incubators = previous);
        }

        public bool PlaceIncubator(int slot)
        {
            if (!CanIncubate || (uint)slot >= ZooIncubator.MaxCount || Data.IncubatorAt(slot) != null ||
                Data.PlacedIncubators >= Data.IncubatorLimit) return false;
            var machine = Data.NextStoredIncubator;
            if (machine == null) return false;
            return Book(0, Order(ZooWorkKind.Incubator,slot:slot), () => machine.bay = slot + 1, () => machine.bay = ZooIncubator.Storage);
        }

        public bool StoreIncubator(int slot)
        {
            var machine = MachineAt(slot);
            if (machine == null || machine.Occupied) return false;
            return Trade(0, () => machine.bay = ZooIncubator.Storage, () => machine.bay = slot + 1);
        }

        public bool UpgradeIncubator(int slot)
        {
            var machine = MachineAt(slot);
            if (machine == null || machine.Occupied || machine.UpgradeCost <= 0) return false;
            return Book(machine.UpgradeCost, Order(ZooWorkKind.IncubatorUpgrade,slot:slot));
        }

        // One dedicated keeper covers all machines. A keeper's former habitat is
        // resumed only if it remains open and vacant. A role change never duplicates work.
        // Changing the keeper or shift must account for time under the previous
        // schedule. A failed save must roll back both the assignment and its clock.
        bool ChangeStaffSchedule(long now, Action apply, Action revert, int cost = 0)
        {
            Action restore = null;
            return Trade(-cost, () =>
            {
                foreach (var unit in Data.incubators) restore += unit.Checkpoint(now);
                apply();
            }, () =>
            {
                revert();
                restore?.Invoke();
            });
        }

        bool NurseryTrade(ZooKeeper next, Action apply, Action revert)
        {
            var old = Data.NurseryKeeper;
            if (old == next) return Trade(0, apply, revert);
            long now = Now;
            var prior = (old?.previousHabitat, old?.careFrom ?? 0);
            var incoming = (next?.habitatId, next?.careFrom ?? 0);
            return ChangeStaffSchedule(now, () =>
            {
                if (old != null)
                {
                    old.nursery = false;
                    old.habitatId = CanStaff(prior.Item1) ? prior.Item1 : "";
                    old.previousHabitat = "";
                    old.careFrom = now;
                }
                if (next != null)
                {
                    next.nursery = true;
                    next.previousHabitat = next.habitatId;
                    next.habitatId = "";
                    next.careFrom = now;
                }
                apply();
            }, () =>
            {
                revert();
                if (old != null)
                {
                    old.nursery = true;
                    old.previousHabitat = prior.Item1;
                    old.habitatId = "";
                    old.careFrom = prior.Item2;
                }
                if (next != null)
                {
                    next.nursery = false;
                    next.previousHabitat = "";
                    next.habitatId = incoming.Item1;
                    next.careFrom = incoming.Item2;
                }
            });
        }

        public bool ChangeNurseryKeeper(ZooKeeper person) => CanIncubate && Data.HasIncubatingEggs &&
            Data.CanTendEggs(person, Now) && person != Data.NurseryKeeper && NurseryTrade(person, () => {}, () => {});

        public bool StartIncubation(int slot, ZooEgg egg) => StartIncubation(slot, egg, Data.NurseryKeeper);

        public bool StartIncubation(int slot, ZooEgg egg, ZooKeeper person)
        {
            var machine = MachineAt(slot);
            if (machine == null || machine.Occupied || egg == null || !egg.Valid(species) ||
                !Data.CanTendEggs(person, Now)) return false;
            int index = Data.eggs.IndexOf(egg);
            if (index < 0) return false;
            return NurseryTrade(person, () =>
            {
                Data.eggs.RemoveAt(index);
                Data.Settle(Now);
                machine.Start(egg, Data.settledAt, Data);
            }, () =>
            {
                machine.Start(null, 0);
                Data.eggs.Insert(index, egg);
            });
        }

        public bool TapIncubator(int slot)
        {
            var machine = MachineAt(slot);
            long now = Now;
            if (machine == null || !machine.Occupied || Data.NurseryKeeper == null || machine.Ready(now)) return false;
            machine.AddTap(1);
            ++unsavedIncubatorTaps;
            if (unsavedIncubatorTaps < TapsPerSave && !machine.Ready(now)) return true;
            if (FlushIncubatorTaps()) return true;
            machine.AddTap(-1);
            --unsavedIncubatorTaps;
            return false;
        }

        public bool FlushIncubatorTaps()
        {
            if (unsavedIncubatorTaps == 0) return true;
            long previous = Data.settledAt;
            Data.Settle(Now);
            if (Save()) return true;
            Data.settledAt = previous;
            return false;
        }

        public bool HatchEgg(int slot, out ZooAnimal animal)
        {
            animal = null;
            var machine = MachineAt(slot);
            long now = Now;
            if (machine == null || !machine.Ready(now)) return false;
            var egg = machine.Egg;
            string name = species.Visual(species.Key(egg.speciesId)).Name;
            var baby = species.Create(egg.speciesId, name);
            species.RestoreGrade(baby, egg.rarity);
            // A single receipt follows the egg through adoption and reloading.
            // A hatch must never consume the species' first wild catch.
            baby.id = egg.id;
            baby.huntId = ZooAnimal.HatchPrefix + egg.id;
            baby.hatchedAt = now;
            baby.captureName = name;
            baby.capturedUtc = DateTimeOffset.FromUnixTimeSeconds(now).UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            baby.pending = true;
            int index = Array.IndexOf(Data.incubators, machine);
            int bay = Data.PlacedIncubators > Data.IncubatorLimit ? ZooIncubator.Storage : machine.bay;
            bool last = !Array.Exists(Data.incubators, unit => unit != machine && unit.Occupied);
            if (!NurseryTrade(last ? null : Data.NurseryKeeper, () =>
            {
                Data.animals.Add(baby);
                Data.incubators[index] = new ZooIncubator { level = machine.level, bay = bay };
            }, () =>
            {
                Data.incubators[index] = machine;
                Data.animals.Remove(baby);
            })) return false;
            animal = baby;
            return true;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
        public bool GrantTestEggs()
        {
            if (!Data.CanGrantTestEggs) return false;
            // Fixtures only. These profiles and grades do not define breeding rules.
            int[] profiles = { 27, 29, 42, 60, 34, 41, 46, 52, 20, 43, 44, 65 };
            if (profiles.Length != ZooState.TestEggBatch || !Array.TrueForAll(profiles, species.Contains)) return false;
            int before = Data.eggs.Count;
            return Trade(0, () =>
            {
                for (int i = 0; i < profiles.Length; i++)
                    Data.eggs.Add(new ZooEgg { id = Guid.NewGuid().ToString("N"), speciesId = profiles[i],
                        rarity = (ZooRarity)(1 + i % (int)ZooRarity.Legendary) });
            }, () => Data.eggs.RemoveRange(before, profiles.Length));
        }
#endif
    }
}
