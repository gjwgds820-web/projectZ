using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    // Build once on opening the guide. Existing ownership and departure receipts
    // already contain the permanent collection, including released animals.
    public sealed class ZooFieldGuide
    {
        public sealed class Entry
        {
            public int Owned { get; private set; }
            public int Female { get; private set; }
            public int Caught { get; private set; }
            public int Adopted { get; private set; }
            public int Escaped { get; private set; }
            public int Collected => Owned + Adopted + Escaped;
            public DateTimeOffset? FirstCatch { get; private set; }
            public ZooAnimal Resident { get; private set; }

            internal void Add(ZooAnimal live, ZooDeparture departed)
            {
                if (live != null)
                {
                    ++Owned;
                    if (live.Female) ++Female;
                    if (Resident == null || !Resident.Exhibited && live.Exhibited) Resident = live;
                }
                else if (departed.reason == ZooExitReason.Adopted) ++Adopted;
                else ++Escaped;
                if (!(live?.IsCatch ?? departed.IsCatch)) return;
                ++Caught;
                string date = live != null ? live.capturedUtc : departed.capturedUtc;
                if (DateTimeOffset.TryParse(date, out var caught) && (!FirstCatch.HasValue || caught < FirstCatch.Value))
                    FirstCatch = caught;
            }
        }

        public const int GradeCount = (int)ZooRarity.Legendary;
        readonly Dictionary<(int species, int grade), Entry> history = new();
        readonly int[] counts = new int[GradeCount + 1];
        static readonly Entry Unknown = new();

        public ZooFieldGuide(ZooState data)
        {
            foreach (var animal in data.animals)
                Add(animal.speciesId, animal.rarity, animal, null);
            foreach (var departure in data.departures)
                Add(departure.speciesId, departure.rarity, null, departure);
        }

        void Add(int species, ZooRarity rarity, ZooAnimal live, ZooDeparture departed)
        {
            int canonical = ZooSpecies.CollectionId(species);
            AddRecord(0);
            if (ZooGrades.Valid(rarity)) AddRecord((int)rarity);
            void AddRecord(int grade)
            {
                if (!history.TryGetValue((canonical, grade), out var entry))
                {
                    history[(canonical, grade)] = entry = new Entry();
                    ++counts[grade];
                }
                entry.Add(live, departed);
            }
        }

        public int SpeciesCount(ZooRarity? grade = null) => counts[(int)grade.GetValueOrDefault()];
        public Entry Record(int species, ZooRarity? grade = null) =>
            history.TryGetValue((ZooSpecies.CollectionId(species), (int)grade.GetValueOrDefault()), out var entry)
                ? entry : Unknown;
    }
}
