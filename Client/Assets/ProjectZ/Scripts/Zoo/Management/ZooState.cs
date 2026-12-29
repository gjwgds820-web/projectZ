using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Stable save codes. Zero is reserved for animals recorded before traits were kept.
    public enum ZooPersonality { Unset, Curious, Calm, Playful, Shy, Bold, Friendly, Cautious, Energetic }

    [Serializable]
    public sealed partial class ZooAnimal
    {
        public string id, name, prefabKey, habitatId = "";
        public int speciesId, affection;
        public ZooRarity rarity;
        public bool fed, petted;
        public long careUntil, autoCareFrom;
        // A meal is a need, while "fed" is a step in a two-action bond round.
        // Petting, transferring a resident and reloading must not refill this meter.
        public long lastMealAt;
        public long CareRemaining(long now) => Math.Max(0, careUntil - now);
        // Rehydrate prices and management points from the catalog on every load.
        [NonSerialized] public int feedPrice, appeal;
        public bool locked;
        // The hunt ID and zero-based capture index, never the species, identify a return.
        public string huntId, capturedUtc, captureName;
        public int captureIndex;
        public bool pending;
        public bool firstCatch;
        [SerializeField] internal ZooPersonality personality;
        public ZooPersonality Personality => personality != ZooPersonality.Unset ? personality :
            (ZooPersonality)(1 + (IdentityHash(string.IsNullOrEmpty(huntId) ? id : huntId, captureIndex) >> 8) % 8);
        internal static bool ValidPersonality(ZooPersonality value) => (uint)value <= (uint)ZooPersonality.Energetic;

        // Keep this mapping stable. The source hunt and ordinal survive a failed transfer
        // even when importing it again generates a different zoo ID. Older residents that
        // predate hunt receipts already have a permanent ID of their own.
        public bool Female => FemaleFor(prefabKey, string.IsNullOrEmpty(huntId) ? id : huntId, captureIndex);

        internal static bool FemaleFor(string model, string source, int ordinal)
        {
            if (model == "Hen") return true;
            if (model == "Rooster") return false;
            return (IdentityHash(source, ordinal) & 0x80000000u) != 0;
        }

        static uint IdentityHash(string source, int ordinal)
        {
            // FNV-1a, seeded by catch number. Avoid runtime-specific string hashes
            // and never consume a random roll used by gameplay or other animals.
            uint value = 2166136261u ^ (uint)ordinal;
            foreach (char c in source ?? string.Empty)
                value = unchecked((value ^ c) * 16777619u);
            return value;
        }

        // Welcome gifts and hatchlings use the same arrivals UI as hunted
        // animals, without counting towards the species' first wild catch.
        internal const string HatchPrefix = "hatch-";
        public bool Hatched => huntId?.StartsWith(HatchPrefix, StringComparison.Ordinal) == true;
        public bool IsCatch => IsCatchId(huntId);
        internal static bool IsCatchId(string id) =>
            !string.IsNullOrEmpty(id) && !id.StartsWith("starter-", StringComparison.Ordinal) &&
            !id.StartsWith(HatchPrefix, StringComparison.Ordinal) && !id.StartsWith("ferry-", StringComparison.Ordinal);
        // Order by admission, but renew each resident from their own last 24-hour boundary.
        public long shelterSince, shelterBilledAt;
        public bool Sheltered => shelterSince > 0;
        public HabitatEnvironment[] allowed;
        public float x, z, yaw;
        public bool Exhibited => !string.IsNullOrEmpty(habitatId);
        public Vector3 Offset => new Vector3(x, 0, z);
    }

    // The display model supplies a default. An individual species can restrict or extend it.
    public sealed class ZooSpecies
    {
        readonly Dictionary<int, string> models;
        readonly Dictionary<string, WildlifeTable.Animal> visuals;
        readonly WildlifeCatalog catalog;
        readonly Dictionary<int, ZooAdoptionRule> rules;
        readonly int[] shelterFees;
        internal int ShelterFee(ZooAnimal animal)
        {
            var grade = animal.rarity == ZooRarity.Legacy ? Rule(animal.speciesId).Rarity : animal.rarity;
            return shelterFees[(int)grade];
        }
        public ZooAdoptionRule Rule(int id) => rules[id];
        public bool Contains(int id) => models.ContainsKey(id);
        public string Key(int id) => models[id];
        // Encounter ids retain difficulty and individual sale prices.
        // The collection uses one identity for all variants of the same animal.
        static readonly Lazy<Dictionary<int, int>> collectionIds = new(() =>
            HuntingSpeciesTable.Load().Profiles.Values.GroupBy(p => p.VisualPrefabKey)
                .SelectMany(group => {
                    int first = group.Min(p => p.SpeciesId);
                    return group.Select(p => (p.SpeciesId, first));
                }).ToDictionary(pair => pair.SpeciesId, pair => pair.first));
        public static int CollectionId(int encounterId) => collectionIds.Value[encounterId];
        public int ProfileCount => models.Count;
        public int SpeciesCount => models.Values.Distinct().Count();
        public int ModelCount => visuals.Count;
        public WildlifeCatalog.Binding Model(string key) => catalog.Find(key);
        public WildlifeTable.Animal Visual(string key) => visuals[key];

        public ZooSpecies(WildlifeCatalog catalog, TextAsset data)
        {
            this.catalog = catalog;
            rules = ZooAdoptionTable.Read(out shelterFees);
            var table = WildlifeTable.Parse(data.text);
            catalog.Validate(table);
            visuals = table.Animals.Values.Where(a => a.Enabled).ToDictionary(a => a.PrefabKey);
            models = HuntingSpeciesTable.Load().Profiles.Values.ToDictionary(p => p.SpeciesId, p => p.VisualPrefabKey);
            if (models.Count != rules.Count || models.Keys.Any(id => !rules.ContainsKey(id)))
                throw new InvalidDataException("Adoption prices must cover all zoo species");
            foreach (var key in models.Values.Distinct())
            {
                if (!visuals.ContainsKey(key) || !catalog.Find(key).prefab)
                    throw new InvalidDataException("Unknown zoo model " + key);
                EnvironmentFor(key);
            }
        }

        public static HabitatEnvironment EnvironmentFor(string key) => key switch
        {
            "Rabbit" or "Gazelle" or "Zebra" or "Cheetah" or "Elephant" or "Rhino" or
            "Buffalo" or "Chick" or "Cow" or "Donkey" or "Hen" or "Pig" or "Rooster" or "Sheep" or
            "Cat" or "Dog" or "Dove" or "Mouse" or "Pigeon" or "Tortoise" or "Hyena" or "Ostrich" => HabitatEnvironment.Grassland,
            "Fox" or "Raccoon" or "Hog" or "Wolf" or "Reindeer" or "ArcticFox" or "Ox" or "SnowOwl" or
            "SnowWeasel" or "Crow" or "Eagle" or "Hornbill" or "Owl" or "Snake" or "Parrot" => HabitatEnvironment.Forest,
            "Hippo" or "Penguin" or "SeaLion" or "Walrus" or "PolarBear" or "Duck" or "Goldfish" or "Flamingo" => HabitatEnvironment.Waterside,
            _ => throw new InvalidDataException("No zoo environment for " + key)
        };

        public ZooAnimal Create(int speciesId, string name, params HabitatEnvironment[] allowed)
        {
            string key = models[speciesId];
            return new ZooAnimal
            {
                id = Guid.NewGuid().ToString("N"), speciesId = speciesId, name = name, prefabKey = key,
                rarity = Rule(speciesId).Rarity, feedPrice = Rule(speciesId).FeedPrice, appeal = Rule(speciesId).Appeal,
                allowed = allowed.Length > 0 ? allowed.ToArray() : new[] { EnvironmentFor(key) }
            };
        }

        public WildlifeTable.Animal CaptureVisual(string animalId, out int speciesId)
        {
            speciesId = -1;
            if (string.IsNullOrEmpty(animalId)) return null;
            if (animalId.StartsWith("nds_", StringComparison.Ordinal))
            {
                if (!int.TryParse(animalId.Substring(4), out speciesId) || !models.ContainsKey(speciesId)) return null;
            }
            else
            {
                var old = visuals.Values.FirstOrDefault(v => v.Id == animalId);
                if (old == null) return null;
                speciesId = models.Where(pair => pair.Value == old.PrefabKey).Min(pair => pair.Key);
            }
            return visuals[models[speciesId]];
        }

        internal void RestoreGrade(ZooAnimal a, ZooRarity grade)
        {
            if (grade != ZooRarity.Legacy && !ZooGrades.Valid(grade)) throw new InvalidDataException("Unknown animal grade");
            var rule = Rule(a.speciesId).ForGrade(grade);
            a.rarity = rule.Rarity;
            a.feedPrice = rule.FeedPrice;
            a.appeal = rule.Appeal;
        }

        public ZooAnimal FromCapture(HuntingCaptureArchive.Hunt hunt, int index)
        {
            var record = hunt.animals[index];
            var visual = CaptureVisual(record.animalId, out int speciesId);
            if (visual == null) return null;
            var a = Create(speciesId, visual.Name);
            RestoreGrade(a, record.rarity);
            a.personality = record.personality;
            a.huntId = hunt.id;
            a.captureIndex = index;
            a.captureName = record.name;
            a.capturedUtc = hunt.endedUtc;
            a.pending = true;
            return a;
        }

        public ZooAnimal Starter() => Create(models.Where(m => m.Value == "Rabbit").Min(m => m.Key), "토리");

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void Check(ZooAnimal a)
        {
            if (a == null || !Guid.TryParseExact(a.id, "N", out _) || string.IsNullOrWhiteSpace(a.name) ||
                !models.TryGetValue(a.speciesId, out string key) || key != a.prefabKey ||
                a.allowed == null || a.allowed.Length == 0 || a.affection < 0 || a.affection > 100 ||
                !ZooAnimal.ValidPersonality(a.personality) || !IsFinite(a.x) || !IsFinite(a.z) || !IsFinite(a.yaw))
                throw new InvalidDataException("Invalid zoo resident");
        }
    }

    [Serializable]
    public sealed class ZooCare
    {
        public string habitatId;
        // Read during the v8 migration only. Care now follows each resident.
        [HideInInspector] public bool fed, cleaned;
        [HideInInspector] public long until;
        // Earlier saves have no renovations and therefore start at level one.
        public int exhibitUpgrades;
        public long feedOrders, feedRevenue;
        public int ExhibitLevel => 1 + exhibitUpgrades;
        public const int MaxUpgrades = 2;
        public int RenovationCost => exhibitUpgrades switch { 0 => 25, 1 => 75, _ => 0 };
        public int RenovationSeconds => (exhibitUpgrades switch { 0 => 1, 1 => 5, _ => 0 }) * ZooVisits.SecondsPerMinute;
        public const int Duration = 10 * ZooVisits.SecondsPerMinute;
    }

    [Serializable]
    public struct ZooEdit
    {
        public string objectId;
        public int q, r, turns;
        // Only the first cell of an automatically connected segment stores its length.
        public int roadCount;
        public bool erase, install;
        // Old office moves must replay the same roads used by later edits.
        public bool frontSteps;
        public bool paint;
        public ZooPathStyle pathStyle;
        public Vector2Int Cell => new Vector2Int(q, r);
    }

    [Serializable]
    public sealed partial class ZooState
    {
        public const int CurrentVersion = 14;
        public bool parkOpened;
        public HuntingInventory hunting = HuntingInventory.Starter();
        public string reviewedHuntId;
        public int version = CurrentVersion;
        public ZooVisits visits = new ZooVisits();
        public ZooHuntProceeds pendingHunt;
        public bool starterGranted;
        public List<ZooAnimal> animals = new List<ZooAnimal>();
        public List<ZooCare> care = new List<ZooCare>();
        public List<ZooEdit> edits = new List<ZooEdit>();
        // Absent on established parks, whose authored ground and roads must survive a reload.
        public bool customPark, firstHuntRewarded, meadowOpen, forestOpen, shoreOpen;
        public bool FirstHunt => customPark && !firstHuntRewarded;
        public bool NeedsFirstPurchase => FirstHunt && NeedsLand && landOrders.Count == 0;
        // The paid order and its installation edit are the tutorial's source of truth.
        // Only new arrivals use the care guide. Existing parks keep their progress.
        public bool welcomed, shelterGuideSeen, shelterIntroSeen;
        // Retain the hunt ID until care is complete. Older same-species pairs can still
        // finish both placements without changing the player's original choice.
        public string firstPairHuntId, firstCareId;
        internal ZooAnimal OpeningZebra
        {
            get
            {
                if (parkOpened || string.IsNullOrEmpty(firstPairHuntId) || string.IsNullOrEmpty(firstCareId) ||
                    !animals.Exists(a => a.huntId == firstPairHuntId && a.id == firstCareId && a.prefabKey == "Rabbit"))
                    return null;
                return animals.Find(a => a.huntId == firstPairHuntId && a.prefabKey == "Zebra" && a.pending);
            }
        }
        public static int StartingGold => ZooStore.LandPrice(HabitatEnvironment.Grassland);
        public bool NeedsLand => customPark && !meadowOpen && !forestOpen && !shoreOpen &&
            !edits.Exists(e => e.install && ZooStore.LandNumber(e.objectId) > 1);
        public long diamonds;
        // Preserve the developer clock offset on saves shared with a non-test build.
        public long testClockOffset;
        // Pre-v5 saves used one keeper without a roster.
        public string keeperHabitat = "";
        public long shiftOrigin, settledAt;
        // A single park-wide crew. Record both endpoints so an in-flight job
        // keeps its original duration across restarts and balance changes.
        public string renovationHabitat = "";
        public long renovationStarted, renovationUntil;
        public bool HasRenovation => !string.IsNullOrEmpty(renovationHabitat);
        public long RenovationRemaining(long now) => !HasRenovation ? 0 :
            Math.Max(0, renovationUntil - Math.Max(renovationStarted, Math.Max(now, settledAt)));

        internal bool IsOpen(HabitatRegion region)
        {
            if (ZooStore.LandNumber(region.habitatId) > 1)
            {
                foreach (var edit in edits)
                    if (edit.install && edit.objectId == region.habitatId) return true;
                return false;
            }
            return region.initiallyUnlocked && (!customPark || meadowOpen) ||
                region.environment == HabitatEnvironment.Forest && forestOpen ||
                region.environment == HabitatEnvironment.Waterside && shoreOpen;
        }
        // Keep fractional balances earned in legacy saves. New revenue only comes from actual sales.
        public long goldUnits;
        public long Gold => goldUnits / 36000;
        public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public static ZooState Start(ZooSpecies catalog, long now)
        {
            return new ZooState { starterGranted = true, customPark = true, settledAt = now, goldUnits = StartingGold * 36000L };
        }

        public ZooCare Care(string id)
        {
            foreach (var item in care)
                if (item.habitatId == id) return item;
            var c = new ZooCare { habitatId = id };
            care.Add(c);
            return c;
        }

        // Time advances duty and shelter clocks, never admission revenue.
        public void Settle(long now) => settledAt = Math.Max(settledAt, now);

        public bool Tend(ZooAnimal animal, bool feed, long now, HabitatEnvironment? environment = null)
        {
            if (AnimalsAsleep || animal == null || !animal.Exhibited || !animals.Contains(animal) ||
                animal.CareRemaining(now) > 0 || !feed && animal.petted) return false;
            int grade = 0;
            if (feed)
            {
                bool guided = !parkOpened && !string.IsNullOrEmpty(firstCareId) && animal.id == firstCareId;
                if (guided)
                {
                    if (animal.fed) return false;
                    grade = 1;
                }
                else
                {
                    if (!environment.HasValue || !animal.CanEat(now)) return false;
                    grade = TakeFeed(environment.Value, now);
                    if (grade == 0) return false;
                }
            }
            Settle(now);
            animal.autoCareFrom = settledAt;
            animal.careUntil = 0;
            if (feed) { animal.fed = true; animal.GiveMeal(settledAt, grade); }
            else { animal.fed = animal.HasMeal(settledAt); animal.petted = true; }
            if (animal.fed && animal.petted)
            {
                animal.careUntil = settledAt + ZooCare.Duration;
                animal.fed = animal.petted = false;
                animal.affection = Math.Min(100, animal.affection + 1);
            }
            return true;
        }
    }

    /// <summary>Publish complete snapshots. An unreadable file must never start a new game.</summary>
    public sealed partial class ZooStore
    {
        readonly string path;
        readonly ZooSpecies species;
        readonly Dictionary<string, HabitatRegion> habitats;
        public ZooState Data { get; private set; }
        public bool Recovered { get; private set; }
        public string Error { get; private set; }
        public static string SavePath => Path.Combine(Application.persistentDataPath, "ProjectZ", "ZooMain.v1.json");
        public ZooStore(string path, ZooSpecies species, IEnumerable<HabitatRegion> regions, Func<long> clock = null, Func<long> wallClock = null)
        {
            simulationClock = clock;
            readTime = wallClock ?? clock ?? (() => ZooState.Now);
            this.path = path;
            this.species = species;
            habitats = regions.ToDictionary(r => r.habitatId);
        }

        ZooState Read(string file)
        {
            var s = JsonUtility.FromJson<ZooState>(File.ReadAllText(file, Encoding.UTF8));
            if (s != null && s.version > ZooState.CurrentVersion) throw new NotSupportedException("A newer version of the zoo save is present.");
            // Before kiosk storage, saves only recorded installed amenities and pending purchases.
            if (s?.visits != null)
            {
                s.visits.storedKiosks ??= new List<ZooKiosk>();
                s.visits.ops ??= new ZooOperations();
                // Existing parks already had a free first sailing. Preserve the current manifest.
                if (s.visits.ops.sailings == 0 && s.visits.admissions > 0 && s.visits.voyage >= 0)
                {
                    s.visits.ops.sailings = 1;
                    s.visits.ops.lastPaidVoyage = s.visits.voyage;
                }
            }
            if (s?.visits != null && s.version <= 10 && s.visits.playSeconds >= (int.MaxValue - 1d) * ZooVisits.MinutesPerDay)
                throw new InvalidDataException("Invalid legacy park clock.");
            if (s != null && s.version is > 0 and < 14) MigrateParkTime(s);
            if (s == null || s.version < 1 || !s.starterGranted || s.animals == null || s.care == null || s.edits == null ||
                (s.version >= 2 && s.departures == null) || (s.version >= 3 && (s.visits == null || !s.visits.Valid())) || (!s.customPark && s.animals.Count == 0 && (s.version == 1 || s.departures.Count == 0)) ||
                s.diamonds < 0 || (s.FirstHunt && (s.parkOpened || s.edits.Count > 1)) ||
                s.goldUnits < 0 || !s.ValidAnimalNeeds() || s.shelterDebt < 0 || (s.shelterDebt == 0 && s.shelterHalfGold) ||
                s.settledAt <= 0 || s.shiftOrigin < 0 || s.shiftOrigin > s.settledAt ||
                s.onlineThrough < 0 || s.onlineThrough > s.settledAt || s.savedWallTime < 0 ||
                (!string.IsNullOrEmpty(s.keeperHabitat) && (!habitats.ContainsKey(s.keeperHabitat) || s.shiftOrigin == 0)))
                throw new InvalidDataException("Invalid zoo save");
            // Resolve grandfathered plots before validating animals, staff or jobs.
            if (s.version >= 9) RestoreLandSlots(s);
            var ids = new HashSet<string>();
            var sources = new HashSet<(string, int)>();
            var occupied = new Dictionary<string, (string speciesKey, int count)>();
            foreach (var a in s.animals)
            {
                species.Check(a);
                if (a.lastMealAt < 0 || a.lastMealAt > s.settledAt)
                    throw new InvalidDataException("Invalid feeding time");
                if (s.version >= 9 && (a.autoCareFrom < 0 || a.autoCareFrom > s.settledAt ||
                    a.careUntil < 0 || a.careUntil > s.settledAt + ZooCare.Duration ||
                    a.fed && a.petted || a.careUntil > s.settledAt && (a.fed || a.petted)))
                    throw new InvalidDataException("Invalid animal care progress");
                species.RestoreGrade(a, a.rarity);
                if (a.lastSnackAt < 0 || a.lastSnackAt > s.settledAt || a.lastPlayAt < 0 || a.lastPlayAt > s.settledAt ||
                    a.namedByPlayer && ZooAnimal.CleanNickname(a.name) != a.name)
                    throw new InvalidDataException("Invalid animal bond data");
                if (a.shelterSince < 0 || (s.version >= 13 && (a.Sheltered
                    ? a.shelterBilledAt < a.shelterSince || a.shelterBilledAt > s.settledAt
                    : a.shelterBilledAt != 0)) ||
                    a.Sheltered && (a.pending || a.Exhibited) ||
                    s.version >= 2 && !a.Sheltered && !a.pending && !a.Exhibited && !string.IsNullOrEmpty(a.huntId))
                    throw new InvalidDataException("Invalid shelter timer");
                if (a.pending && (a.Exhibited || string.IsNullOrEmpty(a.huntId)) ||
                    !string.IsNullOrEmpty(a.huntId) && (a.captureIndex < 0 || !sources.Add((a.huntId, a.captureIndex))))
                    throw new InvalidDataException("Invalid zoo return record");
                if (!ids.Add(a.id)) throw new InvalidDataException("Duplicate animal");
                if (!a.Exhibited) continue;
                occupied.TryGetValue(a.habitatId, out var residents);
                if (!habitats.TryGetValue(a.habitatId, out var region) ||
                    !a.allowed.Contains(region.environment) || residents.count >= region.capacity)
                    throw new InvalidDataException("Unknown, incompatible or full habitat");
                if (residents.count > 0 && residents.speciesKey != a.prefabKey)
                    throw new InvalidDataException("Mixed species in habitat " + a.habitatId);
                occupied[a.habitatId] = (a.prefabKey, residents.count + 1);
            }
            if (s.version >= 2)
            {
                foreach (var d in s.departures)
                {
                    if (d == null || !Guid.TryParseExact(d.animalId, "N", out _) || !ids.Add(d.animalId) || !species.Contains(d.speciesId) ||
                        d.at <= 0 || !Enum.IsDefined(typeof(ZooExitReason), d.reason) ||
                        (d.rarity != ZooRarity.Legacy && !ZooGrades.Valid(d.rarity)) ||
                        (d.reason == ZooExitReason.Escaped ? d.gold != 0 : d.gold <= 0) ||
                        (!string.IsNullOrEmpty(d.huntId) && (d.captureIndex < 0 || !sources.Add((d.huntId, d.captureIndex)))))
                        throw new InvalidDataException("Invalid exit record");
                    if (d.rarity == ZooRarity.Legacy) d.rarity = species.Rule(d.speciesId).Rarity;
                }
            }
            if (!s.ValidIncubation(species, ids)) throw new InvalidDataException("Invalid eggs or incubation state");
            ids.Clear();
            long feedTotal = 0;
            foreach (var c in s.care)
            {
                if (c == null || !habitats.ContainsKey(c.habitatId) || !ids.Add(c.habitatId) || c.until < 0 || c.until > s.settledAt + ZooCare.Duration
                    || c.feedOrders < 0 || c.feedRevenue < c.feedOrders || c.feedRevenue > long.MaxValue - feedTotal
                    || (c.feedOrders == 0 && c.feedRevenue != 0)
                    || c.exhibitUpgrades < 0 || c.exhibitUpgrades > (s.version < 4 ? 3 : ZooCare.MaxUpgrades))
                    throw new InvalidDataException("Invalid care data");
                feedTotal += c.feedRevenue;
            }
            if (!s.pendingHunt.Valid(s, feedTotal)) throw new InvalidDataException("Invalid unclaimed hunt proceeds");
            if (s.version >= 5 && (s.zooLevel < 1 || s.zooLevel >= int.MaxValue / ZooManagement.PerLevel || !ValidKeepers(s)))
                throw new InvalidDataException("Invalid park management");
            if (s.version >= 6 && !s.ValidBuildings(habitats))
                throw new InvalidDataException("Invalid building ownership");
            if (s.version >= 7 && !s.ValidDecorations())
                throw new InvalidDataException("Invalid decoration ownership or placement history");
            if (s.version >= 8 && (s.hunting == null || !s.hunting.Valid()))
                throw new InvalidDataException("Invalid hunting inventory");
            if (s.version >= 9 && !s.ValidLand(habitats))
                throw new InvalidDataException("Invalid land receipts");
            // Earlier saves have no independent map expansion receipts.
            s.expansions ??= new List<ZooExpansionReceipt>();
            if (!s.ValidExpansions())
                throw new InvalidDataException("Invalid park expansion history");
            s.heldOffers ??= new();
            if (s.heldOffers.Count > 1) throw new InvalidDataException("Multiple reserved arrivals");
            foreach (var cargo in s.heldOffers)
            {
                species.Check(cargo);
                if (!cargo.pending || cargo.huntId != "ferry-" + cargo.id || cargo.rarity <= ZooRarity.Common ||
                    cargo.rarity > ZooRarity.Legendary || s.animals.Exists(a=>a.id==cargo.id))
                    throw new InvalidDataException("Invalid reserved arrival");
            }
            if (s.version >= 6 && !ValidWork(s)) throw new InvalidDataException("Invalid construction order");
            if (s.HasRenovation)
            {
                var target = s.care.Find(c => c.habitatId == s.renovationHabitat);
                if (s.version < 4 || target == null || target.RenovationCost == 0 || !s.IsOpen(habitats[target.habitatId]) ||
                    s.renovationStarted <= 0 || s.renovationStarted > s.settledAt || s.renovationUntil <= s.renovationStarted ||
                    s.renovationUntil - s.renovationStarted > int.MaxValue)
                    throw new InvalidDataException("Invalid exhibit renovation");
            }
            else if (s.renovationStarted != 0 || s.renovationUntil != 0)
                throw new InvalidDataException("Missing renovation target");
            return s;
        }

        public void Load()
        {
            Recovered = false;
            LoadSnapshot();
            TraderAnimal = Data.heldOffers.FirstOrDefault();
            TraderPresented = TraderAnimal != null;
            unsavedIncubatorTaps = 0;
            RestoreOfflineClock();
            // An unstarted park saved before the meadow tutorial had no funds.
            if (Data.NeedsFirstPurchase && Data.Gold < ZooState.StartingGold)
                Data.goldUnits = ZooState.StartingGold * 36000L;
            Resume();
            nextShelterCharge = 0;
            // A cold return must first account for the revenue earned while away.
            if (!AwayPending) SettleShelterFees();
            Data.zooLevel = Data.Management(Now).Level;
            // An unavailable writer does not invalidate a readable paid job.
            // On failure leave it due so the live clock can retry the same save.
            if (Data.work.Active && Data.WorkRemaining(Now) == 0 &&
                !(AwayPending && Data.work.AffectsTrading)) FinishWork();
            CompleteRenovation(out var finished);
            RenovatedOnLoad = finished;
        }

        void LoadSnapshot()
        {
            if (File.Exists(path))
            {
                try { Data = Read(path); return; }
                catch (Exception e) when (e is IOException || e is ArgumentException || e is InvalidDataException)
                {
                    if (!File.Exists(path + ".bak")) throw;
                }
            }
            if (File.Exists(path + ".bak"))
            {
                Data = Read(path + ".bak");
                Recovered = true;
                return;
            }
            Data = ZooState.Start(species, readTime());
            if (!Save()) throw new IOException(Error);
        }

        public bool Tend(ZooAnimal animal, bool feed)
        {
            if (animal == null || Data.AnimalsAsleep) return false;
            var previous = (animal.fed, animal.petted, animal.careUntil, animal.affection, animal.autoCareFrom, animal.lastMealAt, Data.settledAt);
            var lesson = (Data.firstPairHuntId, Data.firstCareId);
            if (!string.IsNullOrEmpty(lesson.firstPairHuntId) && animal.huntId == lesson.firstPairHuntId &&
                (animal.id != lesson.firstCareId || Data.animals.Exists(a => a.pending && a.huntId == lesson.firstPairHuntId)))
                return false;
            if (!animal.Exhibited || !habitats.TryGetValue(animal.habitatId, out var pen)) return false;
            var previousNeeds = animal.needs;
            int oldShared = Data.keeperFeed;
            int[] previousStock = feed ? (int[])Data.feedStock.Clone() : null;
            if (!Data.Tend(animal, feed, Now, pen.environment)) return false;
            if (animal.id == lesson.firstCareId && animal.careUntil > Data.settledAt)
            {
                // Save the next target with the bond reward. Do not infer progress
                // from cooldowns, which can expire between visits to the park.
                Data.firstCareId = string.IsNullOrEmpty(lesson.firstPairHuntId) ? null :
                    Data.animals.Find(a => a != animal && a.huntId == lesson.firstPairHuntId && a.Exhibited)?.id;
                Data.firstPairHuntId = null;
            }
            if (Save()) return true;
            (Data.firstPairHuntId, Data.firstCareId) = lesson;
            animal.needs = previousNeeds;
            Data.keeperFeed = oldShared;
            previousStock?.CopyTo(Data.feedStock, 0);
            (animal.fed, animal.petted, animal.careUntil, animal.affection, animal.autoCareFrom, animal.lastMealAt, Data.settledAt) = previous;
            return false;
        }

        internal static void Publish(string path, string json, bool recovered)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var staging = path + ".tmp";
            using (var file = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                // Every successful sale publishes a full snapshot. Reuse the
                // encoding buffer as the park's edit and departure logs grow.
                var utf8 = Encoding.UTF8;
                var buffer = ArrayPool<byte>.Shared.Rent(utf8.GetByteCount(json));
                try
                {
                    int count = utf8.GetBytes(json, 0, json.Length, buffer, 0);
                    file.Write(buffer, 0, count);
                }
                finally { ArrayPool<byte>.Shared.Return(buffer); }
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(staging, path, recovered ? path + ".damaged" : path + ".bak");
            else File.Move(staging, path);
        }

        public bool Save()
        {
            int previousLevel = Data.zooLevel;
            var previousClock = (Data.onlineThrough, Data.settledAt, Data.savedWallTime);
            try
            {
                StampOnlineClock();
                if (Data.version >= 5) Data.zooLevel = Data.Management(Now).Level;
                Publish(path, JsonUtility.ToJson(Data), Recovered);
                unsavedIncubatorTaps = 0;
                Recovered = false;
                Error = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
            {
                Data.zooLevel = previousLevel;
                (Data.onlineThrough, Data.settledAt, Data.savedWallTime) = previousClock;
                Error = e.Message;
                return false;
            }
        }

        // Publish ownership and the transfer receipt in the same snapshot. Never edit the source archive.
        public bool Import(HuntingCaptureArchive.Document archive, out int skipped)
        {
            skipped = 0;
            var seen = Data.animals.Where(a => !string.IsNullOrEmpty(a.huntId))
                .Select(a => (a.huntId, a.captureIndex)).ToHashSet();
            var recorded = Data.animals.Where(a => a.IsCatch).Select(a => ZooSpecies.CollectionId(a.speciesId)).ToHashSet();
            foreach (var d in Data.departures)
            {
                if (string.IsNullOrEmpty(d.huntId)) continue;
                seen.Add((d.huntId, d.captureIndex));
                if (d.IsCatch) recorded.Add(ZooSpecies.CollectionId(d.speciesId));
            }
            var incoming = new List<ZooAnimal>();
            foreach (var hunt in archive.hunts)
            {
                for (int i = 0; i < hunt.animals.Count; ++i)
                {
                    if (!seen.Add((hunt.id, i))) continue;
                    var a = species.FromCapture(hunt, i);
                    if (a == null) { ++skipped; continue; }
                    a.firstCatch = recorded.Add(ZooSpecies.CollectionId(a.speciesId));
                    incoming.Add(a);
                }
            }
            // The archive contains only completed trips, including returns without a catch.
            // Importing a catch preserves both animals and never pays adoption gold.
            bool firstTrip = Data.FirstHunt && archive.hunts.Count > 0;
            if (incoming.Count == 0 && !firstTrip) return true;
            int before = Data.animals.Count;
            var priorGuide = (Data.firstHuntRewarded, Data.firstPairHuntId, Data.firstCareId);
            if (firstTrip)
            {
                if (archive.hunts[0].animals.Count == 0)
                {
                    var rabbit = species.Starter();
                    species.RestoreGrade(rabbit, ZooRarity.Common);
                    rabbit.name = "토끼";
                    rabbit.pending = true;
                    rabbit.huntId = "starter-" + archive.hunts[0].id;
                    rabbit.capturedUtc = archive.hunts[0].endedUtc;
                    rabbit.captureName = "기본 토끼";
                    incoming.Insert(0, rabbit);
                }
                Data.firstHuntRewarded = true;
                if (Data.meadowOpen && incoming.Count > 0 && incoming.All(a => a.allowed.Contains(HabitatEnvironment.Grassland)))
                {
                    bool pair = incoming.Count == 2 && incoming[0].IsCatch && incoming[0].huntId == incoming[1].huntId;
                    var rabbit = incoming.Find(a => a.prefabKey == "Rabbit");
                    if (pair && rabbit != null && incoming.Exists(a => a.prefabKey == "Zebra"))
                    {
                        // Select by species even if the escape route changes capture order.
                        Data.firstPairHuntId = rabbit.huntId;
                        Data.firstCareId = rabbit.id;
                    }
                    else if (incoming.All(a => a.prefabKey == incoming[0].prefabKey))
                    {
                        if (pair) Data.firstPairHuntId = incoming[0].huntId;
                        else Data.firstCareId = incoming[0].id;
                    }
                }
            }
            Data.animals.AddRange(incoming);
            if (Save()) return true;
            (Data.firstHuntRewarded, Data.firstPairHuntId, Data.firstCareId) = priorGuide;
            Data.animals.RemoveRange(before, incoming.Count);
            return false;
        }

        internal bool SaveRoads(Vector2Int[] cells, bool undo, ZooPathStyle style = ZooPathStyle.Sandstone, bool paint = false)
        {
            if (Data.NeedsLand || cells == null || cells.Length < 1) return false;
            if (cells.Length == 1)
                return paint && !undo && SaveEdit(new ZooEdit { q = cells[0].x, r = cells[0].y, pathStyle = style, paint = true }, false);
            var edits = Data.edits;
            int first = edits.Count - (undo ? cells.Length : 0);
            if (undo && first < Data.ExpansionUndoFloor) return false;
            var steps = cells.Select(c => new ZooEdit { q = c.x, r = c.y, paint = paint, pathStyle = style }).ToArray();
            steps[0].roadCount = cells.Length;
            if (undo)
            {
                for (int i = 0; i < steps.Length; ++i)
                {
                    var edit = edits[first + i];
                    if (edit.Cell != cells[i] || edit.roadCount != steps[i].roadCount ||
                        !string.IsNullOrEmpty(edit.objectId) || edit.install || edit.erase) return false;
                    steps[i] = edit; // Failed writes must restore the original style and stroke flags.
                }
                edits.RemoveRange(first, steps.Length);
            }
            else edits.AddRange(steps);
            if (Save()) return true;
            if (undo) edits.AddRange(steps);
            else edits.RemoveRange(first, steps.Length);
            return false;
        }

        public bool SaveEdit(ZooEdit step, bool undo)
        {
            var edits = Data.edits;
            if (Data.NeedsLand || step.install || undo &&
                (edits.Count <= Data.ExpansionUndoFloor || edits[edits.Count - 1].install)) return false;
            int legacy = Data.legacyLayoutCount;
            if (undo && legacy == edits.Count) --Data.legacyLayoutCount;
            if (undo) edits.RemoveAt(edits.Count - 1); else edits.Add(step);
            if (Save()) return true;
            Data.legacyLayoutCount = legacy;
            if (undo) edits.Add(step); else edits.RemoveAt(edits.Count - 1);
            return false;
        }
    }
}
