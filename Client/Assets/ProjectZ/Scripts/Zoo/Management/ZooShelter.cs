using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum ZooExitReason { Escaped, Adopted }
    public enum ZooAdoptionResult { Completed, NotOwned, Locked, NeedsConfirmation, SaveFailed }

    public readonly struct ZooAdoptionRule
    {
        public readonly int BaseGold, FeedPrice;
        public int Gold => ZooGrades.AdoptionPrice(BaseGold, Rarity);
        public int Appeal => Rarity switch
        {
            ZooRarity.Legendary => 40, ZooRarity.Epic => 30, ZooRarity.Rare => 20,
            ZooRarity.Uncommon => 15, _ => 10
        };
        public readonly ZooRarity Rarity;
        public ZooAdoptionRule(int gold, int feed, ZooRarity rarity)
        {
            BaseGold = gold;
            FeedPrice = feed + FeedBonus(rarity);
            Rarity = rarity;
        }
        static int FeedBonus(ZooRarity grade) => grade == ZooRarity.Legendary ? 3 : grade == ZooRarity.Epic ? 2 : 0;
        public ZooAdoptionRule ForGrade(ZooRarity grade) => grade == ZooRarity.Legacy || grade == Rarity
            ? this : new ZooAdoptionRule(BaseGold, FeedPrice - FeedBonus(Rarity), grade);
    }

    // Base prices and the fallback grade for animals captured before per-animal rolls.
    internal static class ZooAdoptionTable
    {
        // The legacy table's ticket column is now the base price of a species' feed.
        [Serializable] sealed class Row { public int speciesId = 0, gold = 0, ticket = 0; public string rarity = ""; }
        [Serializable] sealed class Fees
        {
            public int Common = 0, Uncommon = 0, Rare = 0, Epic = 0, Legendary = 0;
        }
        [Serializable] sealed class Sheet { public Row[] entries = null; public Fees shelterFees = null; }

        public static Dictionary<int, ZooAdoptionRule> Read(out int[] fees)
        {
            var file = Resources.Load<TextAsset>("Tables/ZooAdoption");
            var sheet = file ? JsonUtility.FromJson<Sheet>(file.text) : null;
            var rows = sheet?.entries;
            var prices = sheet?.shelterFees;
            if (rows == null || prices == null) throw new InvalidDataException("Missing adoption rules or shelter fees");
            fees = new[] { 0, prices.Common, prices.Uncommon, prices.Rare, prices.Epic, prices.Legendary };
            for (int i = 1; i < fees.Length; i++)
                if (fees[i] <= fees[i-1]) throw new InvalidDataException("Shelter fees must increase by grade");
            var result = new Dictionary<int, ZooAdoptionRule>();
            foreach (var row in rows)
            {
                if (row == null || row.gold <= 0 || row.ticket <= 0 || row.ticket > 10000 || !Enum.TryParse(row.rarity, out ZooRarity grade) ||
                    !ZooGrades.Valid(grade) || !result.TryAdd(row.speciesId, new ZooAdoptionRule(row.gold, row.ticket, grade)))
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
        public ZooRarity rarity;
        public int speciesId, captureIndex, gold;
        public bool firstCatch;
        public bool IsCatch => ZooAnimal.IsCatchId(huntId);
        public long at;
        public ZooExitReason reason;
    }

    public sealed class ZooAdoptionOffer
    {
        public ZooAnimal Animal { get; }
        public ZooAdoptionRule Rule { get; }
        public bool ExtraCheck => Animal.firstCatch || Rule.Rarity >= ZooRarity.Epic || !Animal.IsCatch;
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
            .OrderBy(a => a.shelterSince);

        public IEnumerable<int> RecordedSpecies => animals.Select(a => a.speciesId)
            .Concat(departures.Select(a => a.speciesId)).Select(ZooSpecies.CollectionId).Distinct().OrderBy(id => id);

        public (int caught, int owned, string firstDate, int adopted, int escaped) RecordFor(int speciesId)
        {
            speciesId = ZooSpecies.CollectionId(speciesId);
            var live = animals.Where(a => ZooSpecies.CollectionId(a.speciesId) == speciesId).ToList();
            var past = departures.Where(a => ZooSpecies.CollectionId(a.speciesId) == speciesId).ToList();
            var date = live.FirstOrDefault(a => a.IsCatch && a.firstCatch)?.capturedUtc ??
                past.FirstOrDefault(a => a.IsCatch && a.firstCatch)?.capturedUtc;
            return (live.Count(a => a.IsCatch) + past.Count(a => a.IsCatch),
                live.Count, date, past.Count(a => a.reason == ZooExitReason.Adopted), past.Count(a => a.reason == ZooExitReason.Escaped));
        }

        // Earlier saves gave the first-catch flag to the welcome rabbit. Keep the
        // gift and its receipt, transferring only the distinction to a real catch.
        internal void RepairGiftRecord()
        {
            var gift = animals.Find(a => a.firstCatch && !a.IsCatch);
            var departed = departures.Find(a => a.firstCatch && !a.IsCatch);
            if (gift == null && departed == null) return;
            int species = ZooSpecies.CollectionId(gift?.speciesId ?? departed.speciesId);
            if (gift != null) gift.firstCatch = false;
            if (departed != null) departed.firstCatch = false;
            // The archive writes round-trip UTC timestamps. The capture index
            // breaks ties for two rabbits caught on the same trip.
            var first = animals.Where(a => ZooSpecies.CollectionId(a.speciesId) == species && a.IsCatch)
                .Select(a => (id: a.id, a.capturedUtc, a.captureIndex))
                .Concat(departures.Where(d => ZooSpecies.CollectionId(d.speciesId) == species && d.IsCatch)
                    .Select(d => (id: d.animalId, d.capturedUtc, d.captureIndex)))
                .OrderBy(record => record.capturedUtc, StringComparer.Ordinal)
                .ThenBy(record => record.captureIndex).FirstOrDefault();
            if (first.id == null) return;
            foreach (var a in animals)
                if (ZooSpecies.CollectionId(a.speciesId) == species) a.firstCatch = a.id == first.id;
            foreach (var d in departures)
                if (ZooSpecies.CollectionId(d.speciesId) == species) d.firstCatch = d.animalId == first.id;
        }
    }

    public sealed partial class ZooStore
    {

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
                    animal.firstCatch = animal.IsCatch && recorded.Add(ZooSpecies.CollectionId(animal.speciesId));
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
            }
            if (Data.version == 8)
            {
                Data.version = 9;
                Data.legacyLayoutCount = Data.customPark ? 0 : Data.edits.Count;
                Data.landOrders = new List<string>();
                // In earlier saves everyone in a pen shared its progress. Copy it once
                // to the animals present at migration, never to future arrivals.
                foreach (var former in Data.care)
                {
                    foreach (var animal in Data.animals)
                    {
                        if (animal.habitatId != former.habitatId) continue;
                        animal.careUntil = former.until;
                        animal.fed = former.fed;
                        animal.petted = former.cleaned;
                    }
                    former.fed = former.cleaned = false;
                    former.until = 0;
                }
            }
            if (Data.version == 9)
            {
                // Preserve existing staff, grade, assignment and work schedule.
                var rng = new System.Random(unchecked((int)Data.settledAt));
                if (Data.keepers.Count != 0) ZooKeeperTable.Current.AssignLegacyProfiles(Data.keepers, rng);
                Data.applicants = new List<ZooKeeper>();
                Data.recruitmentPen = "";
                Data.recruitDraws = Data.recruitmentLevel = 0;
                Data.recruitmentDay = 0;
                Data.version = 10;
                Data.Settle(Now);
            }
            if (Data.version == 10)
            {
                // V10 stored one second for each game minute. Keep the existing day and hour.
                Data.visits.playSeconds *= ZooVisits.SecondsPerMinute;
                Data.version = 11;
            }
            if (Data.version == 11)
            {
                // Parks that previously received visitors must never replay the opening.
                Data.parkOpened = !Data.customPark || Data.visits.voyage >= 0 ||
                    Data.visits.admissions > 0 || Data.animals.Any(a => a.Exhibited);
                Data.version = 12;
            }
            if (Data.version == 12)
            {
                // Existing residents receive a full day of protection without back charges.
                long start = Now;
                Data.Settle(start);
                foreach (var animal in Data.animals)
                    if (animal.Sheltered) animal.shelterBilledAt = start;
                Data.version = 13;
            }
            if (Data.version == 13)
            {
                // The timers were converted before validation. Commit them once.
                Data.version = ZooState.CurrentVersion;
                AlignParkTime();
                if (!Save()) throw new IOException(Error);
            }
            Data.MergeStaffBuildings();
            Data.RetireTransport();
            Data.RepairGiftRecord();
        }

        public bool SetAdoptionLock(ZooAnimal animal, bool locked)
        {
            if (animal == null || !Data.animals.Contains(animal)) return false;
            if (animal.locked == locked) return true;
            bool previous = animal.locked;
            animal.locked = locked;
            if (Save()) return true;
            animal.locked = previous;
            return false;
        }

        public int ShelterFee(ZooAnimal animal) => species.ShelterFee(animal);

        public bool Admit(ZooAnimal animal, int capacity)
        {
            if (!Data.IsInstalled(MapFacilityKind.Shelter) || animal == null || !Data.animals.Contains(animal) || animal.Sheltered ||
                Data.animals.Count(a => a.Sheltered) >= capacity || !SettleShelterFees() || Data.shelterDebt > 0) return false;
            long now = Now;
            var previous = (animal.habitatId, animal.pending, animal.shelterSince, animal.shelterBilledAt);
            // The fee and the change of residence must reach disk in the same snapshot.
            return Trade(-ShelterFee(animal), () =>
            {
                animal.pending = false;
                animal.habitatId = "";
                animal.shelterSince = animal.shelterBilledAt = now;
                nextShelterCharge = 0;
            }, () => (animal.habitatId, animal.pending, animal.shelterSince, animal.shelterBilledAt) = previous);
        }

        public ZooAdoptionOffer Offer(ZooAnimal animal)
        {
            if (animal == null || !Data.animals.Contains(animal) || animal.locked) return null;
            return new ZooAdoptionOffer(animal, species.Rule(animal.speciesId).ForGrade(animal.rarity));
        }

        public ZooAdoptionResult Adopt(ZooAdoptionOffer offer, bool extraConfirmed = false)
        {
            var a = offer?.Animal;
            if (a == null || !Data.animals.Contains(a)) return ZooAdoptionResult.NotOwned;
            long now = Now;
            if (!offer.Matches(a)) return ZooAdoptionResult.NotOwned;
            if (a.locked) return ZooAdoptionResult.Locked;
            var zebra = Data.OpeningZebra;
            if (zebra != null && (a != zebra || !Data.animals.Exists(resident =>
                resident.id == Data.firstCareId && resident.Exhibited))) return ZooAdoptionResult.Locked;
            if (offer.ExtraCheck && !extraConfirmed) return ZooAdoptionResult.NeedsConfirmation;
            if (!SettleShelterFees()) return ZooAdoptionResult.SaveFailed;
            long credit = offer.Rule.Gold * 36000L;
            if (Data.goldUnits > long.MaxValue - credit) return ZooAdoptionResult.SaveFailed;
            int index = Data.animals.IndexOf(a);
            long previousTime = Data.settledAt;
            Data.Settle(now);
            Data.animals.RemoveAt(index);
            Data.departures.Add(new ZooDeparture
            {
                animalId = a.id, name = a.name, speciesId = a.speciesId, huntId = a.huntId,
                captureIndex = a.captureIndex, capturedUtc = a.capturedUtc, firstCatch = a.firstCatch,
                reason = ZooExitReason.Adopted, at = now, gold = offer.Rule.Gold, rarity = a.rarity
            });
            Data.goldUnits += credit;
            if (Save()) return ZooAdoptionResult.Completed;
            Data.settledAt = previousTime;
            Data.goldUnits -= credit;
            Data.departures.RemoveAt(Data.departures.Count - 1);
            Data.animals.Insert(index, a);
            return ZooAdoptionResult.SaveFailed;
        }

        public int AdoptionGold(ZooAnimal animal) => species.Rule(animal.speciesId).ForGrade(animal.rarity).Gold;
    }
}
