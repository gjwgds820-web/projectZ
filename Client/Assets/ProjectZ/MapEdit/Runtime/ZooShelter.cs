using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum ZooRarity { Common, Rare, Epic }
    public enum ZooExitReason { Escaped, Adopted }
    public enum ZooAdoptionResult { Completed, NotOwned, Locked, Expired, NeedsConfirmation, SaveFailed }

    public readonly struct ZooAdoptionRule
    {
        public readonly int Gold, FeedPrice;
        public int Appeal => Rarity switch { ZooRarity.Epic => 30, ZooRarity.Rare => 20, _ => 10 };
        public readonly ZooRarity Rarity;
        public ZooAdoptionRule(int gold, int feed, ZooRarity rarity)
        {
            Gold = gold;
            FeedPrice = feed + (rarity == ZooRarity.Epic ? 2 : 0);
            Rarity = rarity;
        }
    }

    // Fixed per species. Two species can use the same visual model and different rules.
    internal static class ZooAdoptionTable
    {
        // The legacy table's ticket column is now the base price of a species' feed.
        [Serializable] sealed class Row { public int speciesId = 0, gold = 0, ticket = 0; public string rarity = ""; }
        [Serializable] sealed class Sheet { public Row[] entries = null; }

        public static Dictionary<int, ZooAdoptionRule> Read()
        {
            var file = Resources.Load<TextAsset>("Tables/ZooAdoption");
            var rows = file ? JsonUtility.FromJson<Sheet>(file.text)?.entries : null;
            if (rows == null) throw new InvalidDataException("Missing zoo adoption rules");
            var result = new Dictionary<int, ZooAdoptionRule>();
            foreach (var row in rows)
            {
                if (row == null || row.gold <= 0 || row.ticket <= 0 || row.ticket > 10000 || !Enum.TryParse(row.rarity, out ZooRarity grade) ||
                    !Enum.IsDefined(typeof(ZooRarity), grade) || !result.TryAdd(row.speciesId, new ZooAdoptionRule(row.gold, row.ticket, grade)))
                    throw new InvalidDataException("Invalid zoo adoption rule");
            }
            return result;
        }
    }

    // A receipt outlives the animal. It also prevents importing the same hunt slot again.
    [Serializable]
    public sealed class ZooDeparture
    {
        public string animalId, name, huntId, capturedUtc;
        public int speciesId, captureIndex, gold;
        public bool firstCatch;
        public long at;
        public ZooExitReason reason;
    }

    public sealed class ZooAdoptionOffer
    {
        public ZooAnimal Animal { get; }
        public ZooAdoptionRule Rule { get; }
        public bool ExtraCheck => Animal.firstCatch || Rule.Rarity == ZooRarity.Epic || string.IsNullOrEmpty(Animal.huntId);
        readonly string pen;
        readonly bool pending;
        readonly long entered;
        internal ZooAdoptionOffer(ZooAnimal animal, ZooAdoptionRule rule)
        {
            Animal = animal;
            Rule = rule;
            pen = animal.habitatId;
            pending = animal.pending;
            entered = animal.shelterSince;
        }
        internal bool Matches(ZooAnimal a) => a == Animal && a.habitatId == pen && a.pending == pending && a.shelterSince == entered;
    }

    public sealed partial class ZooState
    {
        public List<ZooDeparture> departures = new List<ZooDeparture>();

        public IEnumerable<ZooAnimal> ShelterQueue => animals.Where(a => a.Sheltered)
            .OrderBy(a => a.shelterSince + ZooAnimal.StayLimit - a.shelterUsed);

        public IEnumerable<int> RecordedSpecies => animals.Select(a => a.speciesId)
            .Concat(departures.Select(a => a.speciesId)).Distinct().OrderBy(id => id);

        public (int caught, int owned, string firstDate, int adopted, int escaped) RecordFor(int speciesId)
        {
            var live = animals.Where(a => a.speciesId == speciesId).ToList();
            var past = departures.Where(a => a.speciesId == speciesId).ToList();
            var date = live.FirstOrDefault(a => a.firstCatch)?.capturedUtc ?? past.FirstOrDefault(a => a.firstCatch)?.capturedUtc;
            return (live.Count(a => !string.IsNullOrEmpty(a.huntId)) + past.Count(a => !string.IsNullOrEmpty(a.huntId)),
                live.Count, date, past.Count(a => a.reason == ZooExitReason.Adopted), past.Count(a => a.reason == ZooExitReason.Escaped));
        }
    }

    public sealed partial class ZooStore
    {
        readonly Func<long> readTime;
        public long Now => Math.Max(Data?.settledAt ?? 0, readTime());
        public ZooAnimal[] ExpiredOnLoad { get; private set; } = Array.Empty<ZooAnimal>();

        // V1 had no admission timestamp. Give each older shelter resident its full allowance at migration.
        void Resume()
        {
            if (Data.version == 1)
            {
                Data.version = 2;
                Data.departures = new List<ZooDeparture>();
                var recorded = new HashSet<int>();
                long now = Now;
                foreach (var animal in Data.animals)
                {
                    if (string.IsNullOrEmpty(animal.huntId)) continue;
                    animal.firstCatch = recorded.Add(animal.speciesId);
                    if (!animal.Exhibited && !animal.pending) animal.shelterSince = now;
                }
            }
            if (Data.version == 2)
            {
                Data.version = 3;
                Data.visits = new ZooVisits();
            }
            if (Data.version == 3)
            {
                // The previous top two designs share the new highest tier.
                foreach (var c in Data.care)
                    c.exhibitUpgrades = Math.Min(c.exhibitUpgrades, ZooCare.MaxUpgrades);
                Data.version = 4;
            }
            if (Data.version == 4)
            {
                Data.keepers = new List<ZooKeeper>();
                if (Data.shiftOrigin > 0)
                    Data.keepers.Add(new ZooKeeper { grade = 1, habitatId = Data.keeperHabitat ?? "", shiftOrigin = Data.shiftOrigin });
                Data.shiftOrigin = 0;
                Data.keeperHabitat = "";
                Data.zooLevel = 1;
                Data.version = 5;
            }
            if (Data.version == 5)
            {
                // Every previous map already had these facilities in service.
                Data.GrantOriginalBuildings();
                Data.version = 6;
            }
            if (Data.version == 6)
            {
                Data.decorations = new List<ZooDecoration>();
                Data.version = 7;
            }
            if (Data.version == 7)
            {
                Data.hunting = HuntingInventory.Starter();
                Data.version = 8;
                Data.Settle(Now);
                if (!Save()) throw new IOException(Error);
            }
            if (!Expire(out var expired)) throw new IOException(Error);
            ExpiredOnLoad = expired;
        }

        public bool Admit(ZooAnimal animal, int capacity)
        {
            if (!Data.IsInstalled(MapFacilityKind.Shelter) || animal == null || !Data.animals.Contains(animal) || animal.Sheltered ||
                Data.animals.Count(a => a.Sheltered) >= capacity) return false;
            long now = Now;
            Data.Settle(now);
            var previous = (animal.habitatId, animal.pending, animal.shelterSince);
            animal.pending = false;
            animal.habitatId = "";
            animal.shelterSince = now;
            if (Save()) return true;
            (animal.habitatId, animal.pending, animal.shelterSince) = previous;
            return false;
        }

        public ZooAdoptionOffer Offer(ZooAnimal animal)
        {
            if (animal == null || !Data.animals.Contains(animal) || animal.locked || animal.Expired(Now)) return null;
            return new ZooAdoptionOffer(animal, species.Rule(animal.speciesId));
        }

        public ZooAdoptionResult Adopt(ZooAdoptionOffer offer, bool extraConfirmed = false)
        {
            var a = offer?.Animal;
            if (a == null || !Data.animals.Contains(a)) return ZooAdoptionResult.NotOwned;
            long now = Now;
            if (a.Expired(now)) return ZooAdoptionResult.Expired;
            if (!offer.Matches(a)) return ZooAdoptionResult.NotOwned;
            if (a.locked) return ZooAdoptionResult.Locked;
            if (offer.ExtraCheck && !extraConfirmed) return ZooAdoptionResult.NeedsConfirmation;
            Data.Settle(now);
            return Remove(new[] { a }, ZooExitReason.Adopted, offer.Rule.Gold, now)
                ? ZooAdoptionResult.Completed : ZooAdoptionResult.SaveFailed;
        }

        public bool Expire(out ZooAnimal[] expired)
        {
            long now = Now;
            expired = Data.animals.Where(a => a.Expired(now)).ToArray();
            if (expired.Length == 0 || Remove(expired, ZooExitReason.Escaped, 0, now)) return true;
            expired = Array.Empty<ZooAnimal>();
            return false;
        }

        bool Remove(ZooAnimal[] leaving, ZooExitReason reason, int gold, long now)
        {
            long credit = gold * 36000L;
            if (Data.goldUnits > long.MaxValue - credit) return false;
            var before = Data.animals.ToArray();
            int history = Data.departures.Count;
            foreach (var animal in leaving)
            {
                Data.animals.Remove(animal);
                Data.departures.Add(new ZooDeparture
                {
                    animalId = animal.id, name = animal.name, speciesId = animal.speciesId, huntId = animal.huntId,
                    captureIndex = animal.captureIndex, capturedUtc = animal.capturedUtc, firstCatch = animal.firstCatch,
                    reason = reason, at = now, gold = gold
                });
            }
            Data.goldUnits += credit;
            if (Save()) return true;
            Data.goldUnits -= credit;
            Data.departures.RemoveRange(history, leaving.Length);
            Data.animals.Clear();
            Data.animals.AddRange(before);
            return false;
        }
    }
}
