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

        public bool Occupied => startedAt > 0;
        public ZooEgg Egg => Occupied ? egg : null;
        public int Taps => taps;
        public int Seconds => SecondsAt(level);
        public int TapGoal => TapGoalAt(level);
        public int UpgradeCost => level switch { 1 => 150, 2 => 300, _ => 0 };
        public static int SecondsAt(int tier) => tier switch { 1 => 3600, 2 => 2700, 3 => 1800, _ => 0 };
        public static int TapGoalAt(int tier) => tier switch { 1 => 10000, 2 => 7500, 3 => 5000, _ => 0 };

        // Independent finish lines. Never spend elapsed real time as taps or vice versa.
        long Elapsed(long now) => now > startedAt ? now - startedAt : 0;
        public bool Ready(long now) => Occupied && (taps >= TapGoal || Elapsed(now) >= Seconds);
        public int RemainingSeconds(long now) => !Occupied || Ready(now) ? 0 : Seconds - (int)Elapsed(now);
        public int RemainingTaps(long now) => !Occupied || Ready(now) ? 0 : TapGoal - taps;
        public float TimeProgress(long now) => Occupied ? Math.Min(1f, Elapsed(now) / (float)Seconds) : 0;
        public float TapProgress(long now) => Occupied ? taps / (float)TapGoal : 0;
        public float Progress(long now) => Math.Max(TimeProgress(now), TapProgress(now));

        internal void Start(ZooEgg source, long now)
        {
            egg = source;
            startedAt = now;
        }

        internal void AddTap(int delta) => taps += delta;

        internal bool Valid(ZooSpecies species, long now, HashSet<string> ids)
        {
            if (level < 1 || level > MaxLevel || startedAt < 0 || startedAt > now || taps < 0 || taps > TapGoal)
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
        public int IncubatorLimit => Math.Min(OfficeLevel, ZooIncubator.MaxCount);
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
            if (PlacedIncubators > IncubatorLimit && PlacedIncubators != active) return false;
            return OwnedIncubators == 0 && eggs.Count == 0 ||
                installed != null && IsInstalled(MapFacilityKind.StaffOffice);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
        ZooIncubator MachineAt(int slot) => CanIncubate ? Data.IncubatorAt(slot) : null;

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
            return Trade(0, () => machine.bay = slot + 1, () => machine.bay = ZooIncubator.Storage);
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
            return Trade(-machine.UpgradeCost, () => ++machine.level, () => --machine.level);
        }

        public bool StartIncubation(int slot, ZooEgg egg)
        {
            var machine = MachineAt(slot);
            if (machine == null || machine.Occupied || egg == null || !egg.Valid(species)) return false;
            int index = Data.eggs.IndexOf(egg);
            if (index < 0) return false;
            return Trade(0, () =>
            {
                Data.eggs.RemoveAt(index);
                Data.Settle(Now);
                machine.Start(egg, Data.settledAt);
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
            if (machine == null || !machine.Occupied || machine.Ready(now)) return false;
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
            baby.captureName = name;
            baby.capturedUtc = DateTimeOffset.FromUnixTimeSeconds(now).UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            baby.pending = true;
            int index = Array.IndexOf(Data.incubators, machine);
            int bay = Data.PlacedIncubators > Data.IncubatorLimit ? ZooIncubator.Storage : machine.bay;
            if (!Trade(0, () =>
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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
