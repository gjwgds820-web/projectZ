using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Keep the original combat profiles separate from the park's animal identities.
    public sealed class HuntingSpeciesTable
    {
        public const string ResourcePath = "Tables/NOAH_HuntingSpecies";
        public const string ModelPath = "Tables/HuntingSpeciesModels";
        public sealed class Profile
        {
            public int SpeciesId, Stage, CapacityCost, HpBand, HpBase, HpRandomSlots;
            public int NativeAttribute, DistributionClass, PrimaryTrait, SecondaryTrait;
            public int FoodFirstFrameTicks, FoodSecondFrameTicks, MarkedFoodFirstFrameTicks, MarkedFoodSecondFrameTicks, FoodFrameCount, MarkedFoodFrameCount;
            public string Name, ResourceKey, VisualPrefabKey;
            public float SpeedFloat;
            public int[] Reactions;
            public int TraitFromRaw(int raw)
            {
                if ((uint)raw > 102) throw new ArgumentOutOfRangeException(nameof(raw));
                int value = raw % 8;
                switch (DistributionClass)
                {
                    case 1: return raw == 0 ? 6 : raw <= 4 ? 5 : value == 5 || value == 6 ? 0 : value;
                    case 2: return raw == 0 ? 4 : raw <= 4 ? 6 : value == 4 || value == 6 ? 0 : value;
                    case 3: return raw == 0 ? 5 : raw <= 4 ? 4 : value == 4 || value == 5 ? 0 : value;
                    default: return value;
                }
            }
            public int HpFromRaw(int raw)
            {
                if ((uint)raw > 102) throw new ArgumentOutOfRangeException(nameof(raw));
                return HpBase + 10 * (raw % HpRandomSlots);
            }
            public int VelocityQ12(int trait)
            {
                double value = ((double)SpeedFloat - .3) * (trait == PrimaryTrait ? 1.4299999475479126 : trait == SecondaryTrait ? 2 : 1);
                return checked((int)(value * 4096 + (value >= 0 ? .5 : -.5)));
            }
            public WildlifeTable.Animal CreateAnimal(WildlifeTable visuals, NdsHuntingRandom random, float worldPerPixel)
            {
                var visual = visuals.Animals.Values.FirstOrDefault(a => a.Enabled && a.PrefabKey == VisualPrefabKey)
                    ?? throw new InvalidOperationException("Missing visual substitute: " + VisualPrefabKey);
                int trait = TraitFromRaw(random.NextRaw(181)), hpRaw = random.NextRaw(183), velocity = VelocityQ12(trait);
                return new WildlifeTable.Animal {
                    Id = "nds_" + SpeciesId.ToString("D3", CultureInfo.InvariantCulture), Name = visual.Name,
                    NativeSpeciesId = SpeciesId, NativeAttribute = NativeAttribute, NativeTrait = trait, NativeHpRoll = hpRaw, NativeVelocityQ12 = velocity,
                    CapacityCost = CapacityCost, PrefabKey = VisualPrefabKey,
                    FoodFirstFrameTicks = FoodFirstFrameTicks, FoodSecondFrameTicks = FoodSecondFrameTicks,
                    MarkedFoodFirstFrameTicks = MarkedFoodFirstFrameTicks, MarkedFoodSecondFrameTicks = MarkedFoodSecondFrameTicks,
                    FoodFrameCount = FoodFrameCount, MarkedFoodFrameCount = MarkedFoodFrameCount,
                    Habitat = visual.Habitat, Scale = visual.Scale, TurnSpeed = visual.TurnSpeed, Radius = visual.Radius,
                    RestMin = visual.RestMin, RestMax = visual.RestMax, SurfaceOffset = visual.SurfaceOffset,
                    Speed = velocity / 4096f * worldPerPixel * 60, MaxHp = HpFromRaw(hpRaw),
                    Strength = 1, CaptureResistance = 1, FleeMultiplier = 2, Enabled = true,
                    CaptureStage = (NdsCaptureStage)Stage, CaptureRank = Reactions[0], RopeResistanceType = Reactions[1],
                    GunResistanceClass = Reactions[2], BombResistanceClass = Reactions[3], NativeResistance74 = Reactions[4],
                    FoodResistanceClass = Reactions[5], LightResistanceClass = Reactions[6], DecoyResistanceClass = Reactions[7],
                    MineResistanceClass = Reactions[8], SleepResistanceClass = Reactions[9], PoisonResistanceClass = Reactions[10],
                    StunResistanceClass = Reactions[11], BlindResistanceClass = Reactions[12], MagnetResistanceClass = Reactions[13]
                };
            }
        }
        readonly Dictionary<int, Profile> profiles = new Dictionary<int, Profile>();
        readonly Dictionary<(int ground, int season, int source), int> seasonal = new();
        public IReadOnlyDictionary<int, Profile> Profiles => profiles;
        public Profile Get(int species) => profiles.TryGetValue(species, out var profile) ? profile : throw new ArgumentException("Missing native species " + species);

        // Legacy saved trips must resolve the same indices as their original draw.
        // New hunts take their profile IDs from HuntingGrounds.xlsx.
        public Profile Encounter(NdsEncounterRow row, int source) =>
            Get(seasonal.TryGetValue((row.MapVariantId & ~1, row.SeasonIndex, source), out int id) ? id : source);

        static HuntingSpeciesTable live;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache() => live = null;
        public static HuntingSpeciesTable Load()
        {
            if (Application.isPlaying && live != null) return live;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing species table: " + ResourcePath);
            var models = Resources.Load<TextAsset>(ModelPath);
            if (models == null) throw new InvalidOperationException("Missing animal bindings: " + ModelPath);
            var table = Parse(asset.text);
            table.BindModels(models.text);
            if (Application.isPlaying) live = table;
            return table;
        }

        void BindModels(string json)
        {
            var root = JObject.Parse(json);
            var rows = root["models"] as JArray ?? throw new ArgumentException("Missing animal bindings.");
            var seen = new HashSet<int>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                string model = Text(row, "model");
                if (!keys.Add(model) || row["profiles"] is not JArray ids || ids.Count == 0)
                    throw new ArgumentException("Invalid or duplicate animal binding: " + model);
                foreach (var value in ids)
                {
                    int id = (int)value;
                    if (!seen.Add(id)) throw new ArgumentException("Duplicate hunting profile: " + id);
                    Get(id).VisualPrefabKey = model;
                }
            }
            if (seen.Count != profiles.Count) throw new ArgumentException("Incomplete animal bindings.");
            var swaps = root["groundProfiles"] as JArray ?? throw new ArgumentException("Missing hunting ground profiles.");
            foreach (var swap in swaps)
            {
                int ground = (int)swap["ground"], from = (int)swap["from"];
                // One fixed profile or four in spring, summer, autumn, winter order.
                if (HuntingShop.Ground(ground) == null || swap["to"] is not JArray targets ||
                    (targets.Count != 1 && targets.Count != NdsEncounterRules.SeasonsPerYear))
                    throw new ArgumentException("Invalid hunting ground binding: " + swap);
                for (int season = 0; season < NdsEncounterRules.SeasonsPerYear; ++season)
                {
                    int to = (int)targets[targets.Count == 1 ? 0 : season];
                    if (Get(from).Stage != Get(to).Stage ||
                        !seasonal.TryAdd((ground, season, from), to))
                        throw new ArgumentException("Invalid hunting ground profile: " + swap);
                }
            }
        }
        static readonly string[] ReactionKeys = { "CaptureRank", "RopeResistanceType", "GunResistanceClass", "BombResistanceClass", "NativeResistance74", "FoodResistanceClass", "LightResistanceClass", "DecoyResistanceClass", "MineResistanceClass", "SleepResistanceClass", "PoisonResistanceClass", "StunResistanceClass", "BlindResistanceClass", "MagnetResistanceClass" };
        public static HuntingSpeciesTable Parse(string json)
        {
            var root = JObject.Parse(json);
            var metadata = root["Metadata"] as JArray;
            if (metadata == null || metadata.Count != 1 || Text(metadata[0], "RomSha256") != NdsEncounterCatalog.ExpectedRomSha256
                || Text(metadata[0], "SpeciesTable") != "0x020c0894" || Number(metadata[0], "RecordStride") != 132)
                throw new ArgumentException("Species source metadata does not match verified ROM.");
            var rows = root["Species"] as JArray ?? throw new ArgumentException("Species sheet missing.");
            var result = new HuntingSpeciesTable();
            foreach (var row in rows)
            {
                var p = new Profile { SpeciesId = Number(row,"SpeciesId"), Name = Text(row,"Name"), ResourceKey = Text(row,"ResourceKey"),
                    Stage = Number(row,"Stage"), CapacityCost = Number(row,"CapacityCost"), HpBand = Number(row,"HpBand"), HpBase = Number(row,"HpBase"), HpRandomSlots = Number(row,"HpRandomSlots"),
                    NativeAttribute = Number(row,"NativeAttribute"), DistributionClass = Number(row,"DistributionClass"), PrimaryTrait = Number(row,"PrimaryTrait"), SecondaryTrait = Number(row,"SecondaryTrait"),
                    VisualPrefabKey = Text(row,"VisualPrefabKey"), SpeedFloat = float.Parse(Text(row,"SpeedFloat"), CultureInfo.InvariantCulture),
                    FoodFirstFrameTicks = Number(row,"FoodFirstFrameTicks"), FoodSecondFrameTicks = Number(row,"FoodSecondFrameTicks"),
                    MarkedFoodFirstFrameTicks = Number(row,"MarkedFoodFirstFrameTicks"), MarkedFoodSecondFrameTicks = Number(row,"MarkedFoodSecondFrameTicks"),
                    FoodFrameCount = Number(row,"FoodFrameCount"), MarkedFoodFrameCount = Number(row,"MarkedFoodFrameCount"),
                    Reactions = ReactionKeys.Select(key => Number(row,key)).ToArray() };
                if (p.SpeciesId < 8 || p.SpeciesId > 223 || p.Stage < 1 || p.Stage > 5 || p.CapacityCost < 1 || p.HpBand < 0 || p.HpBand >= 25
                    || p.HpBase < 1 || p.HpRandomSlots < 1 || !(p.SpeedFloat > .3f) || float.IsInfinity(p.SpeedFloat)
                    || p.DistributionClass < 0 || p.DistributionClass > 4 || p.PrimaryTrait < 0 || p.PrimaryTrait > 7 || p.SecondaryTrait < 0 || p.SecondaryTrait > 7
                    || !ValidFoodTiming(p.FoodFirstFrameTicks,p.FoodSecondFrameTicks,p.FoodFrameCount)
                    || !ValidFoodTiming(p.MarkedFoodFirstFrameTicks,p.MarkedFoodSecondFrameTicks,p.MarkedFoodFrameCount)
                    || p.Reactions.Any(value => value < 0 || value > 3) || p.Reactions[0] < 1 || result.profiles.ContainsKey(p.SpeciesId))
                    throw new ArgumentException("Invalid or duplicate native species: " + p.SpeciesId);
                result.profiles.Add(p.SpeciesId,p);
            }
            if (result.profiles.Count != 142) throw new ArgumentException("Expected all 142 encounter species.");
            return result;
        }
        static bool ValidFoodTiming(int first, int second, int count) => first > 0 && first <= 65535
            && ((count == 1 && second == 0) || (count == 2 && second > 0 && second <= 65535));
        static string Text(JToken row, string key) => row[key]?.ToString() is string value && !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException("Missing species field " + key);
        static int Number(JToken row, string key) => int.Parse(Text(row,key), CultureInfo.InvariantCulture);
    }
}
