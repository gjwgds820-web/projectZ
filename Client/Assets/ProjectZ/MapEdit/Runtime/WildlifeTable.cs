using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // The supplied converter writes scalar values as strings. Parse explicitly and fail on invalid data.
    public sealed class WildlifeTable
    {
        [Serializable] public sealed class AnimalRow
        {
            public string AnimalId, NameKo, Habitat, PrefabKey, Scale, MoveSpeed, TurnSpeed,
                BodyRadius, RestMinSeconds, RestMaxSeconds, SurfaceOffset, Enabled,
                MaxHP, Strength, CaptureResistance, FleeMultiplier, RopeResistanceType, CaptureStage, CaptureRank,
                GunResistanceClass, BombResistanceClass, NativeResistance74, FoodResistanceClass, LightResistanceClass, DecoyResistanceClass, MineResistanceClass, SleepResistanceClass, PoisonResistanceClass, StunResistanceClass, BlindResistanceClass, MagnetResistanceClass;
        }
        [Serializable] public sealed class GroupRow
        {
            public string GroupId, SceneId, Habitat, SpawnCount, HabitatWeight, AllowDuplicates, MinSpacing,
                CenterX, CenterZ, SpawnRadius, Enabled;
        }
        [Serializable] public sealed class EntryRow
        {
            public string EntryId, GroupId, AnimalId, Weight, Enabled;
        }
        [Serializable] public sealed class Document
        {
            public AnimalRow[] Animal;
            public GroupRow[] SpawnGroup;
            public EntryRow[] SpawnEntry;
        }
        public sealed class Animal
        {
            public string Id, Name, PrefabKey;
            public int NativeSpeciesId = -1, NativeAttribute, NativeTrait, NativeHpRoll, NativeVelocityQ12, CapacityCost;
            public int FoodFirstFrameTicks = 25, FoodSecondFrameTicks = 31, MarkedFoodFirstFrameTicks = 25, MarkedFoodSecondFrameTicks = 31;
            public int FoodFrameCount = 2, MarkedFoodFrameCount = 2;
            public WildlifeHabitat Habitat;
            public float Scale, Speed, TurnSpeed, Radius, RestMin, RestMax, SurfaceOffset;
            public float MaxHp, Strength, CaptureResistance, FleeMultiplier;
            // Native per-family class domains; default1 is authored ProjectZ mapping, not a decoded species assignment.
            public int GunResistanceClass = 1;
            public int BombResistanceClass = 1;
            public int NativeResistance74 = 1;
            public int FoodResistanceClass = 1;
            public int LightResistanceClass = 1;
            public int DecoyResistanceClass = 1;
            public int MineResistanceClass = 1;
            public int SleepResistanceClass = 1;
            public int PoisonResistanceClass = 1;
            public int StunResistanceClass = 1;
            public int BlindResistanceClass = 1;
            public int MagnetResistanceClass = 1;
            public int RopeResistanceType = 1;
            public NdsCaptureStage CaptureStage = NdsCaptureStage.InTraining;
            public int CaptureRank = 1;
            public bool Enabled;
        }
        public sealed class Group
        {
            public string Id, Scene;
            public WildlifeHabitat Habitat;
            public int Count, HabitatWeight;
            public bool Duplicates, Enabled;
            public float MinSpacing, CenterX, CenterZ, SpawnRadius;
        }
        public sealed class Entry
        {
            public string Id;
            public Group Group;
            public Animal Animal;
            public int Weight;
            public bool Enabled;
        }
        public readonly Dictionary<string, Animal> Animals = new Dictionary<string, Animal>();
        public readonly Dictionary<string, Group> Groups = new Dictionary<string, Group>();
        public readonly List<Entry> Entries = new List<Entry>();

        public static WildlifeTable Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("Wildlife JSON is empty.");
            var raw = JsonUtility.FromJson<Document>(json);
            if (raw == null || raw.Animal == null || raw.SpawnGroup == null || raw.SpawnEntry == null)
                throw new FormatException("Required sheets: Animal, SpawnGroup, SpawnEntry.");
            var table = new WildlifeTable();
            foreach (var r in raw.Animal)
            {
                if (r == null) throw new FormatException("Empty Animal row.");
                string id = Id(r.AnimalId, "AnimalId");
                var a = new Animal {
                    Id = id, Name = Required(r.NameKo, id + ".NameKo"), PrefabKey = Required(r.PrefabKey, id + ".PrefabKey"),
                    Habitat = Habitat(r.Habitat, id), Scale = Number(r.Scale, id + ".Scale", .1f, 4),
                    Speed = Number(r.MoveSpeed, id + ".MoveSpeed", .1f, 10),
                    MaxHp = Number(r.MaxHP, id + ".MaxHP", 1, 10000),
                    Strength = Number(r.Strength, id + ".Strength", .1f, 10),
                    CaptureResistance = Number(r.CaptureResistance, id + ".CaptureResistance", .25f, 10),
                    FleeMultiplier = Number(r.FleeMultiplier, id + ".FleeMultiplier", 1, 5),
                    RopeResistanceType = Integer(r.RopeResistanceType, id + ".RopeResistanceType", 0, 2),
                    GunResistanceClass = Integer(string.IsNullOrWhiteSpace(r.GunResistanceClass) ? "1" : r.GunResistanceClass, id + ".GunResistanceClass", 0, 3),
                    BombResistanceClass = Integer(string.IsNullOrWhiteSpace(r.BombResistanceClass) ? "1" : r.BombResistanceClass, id + ".BombResistanceClass", 0, 3),
                    NativeResistance74 = Integer(string.IsNullOrWhiteSpace(r.NativeResistance74) ? "1" : r.NativeResistance74, id + ".NativeResistance74", 0, 3),
                    FoodResistanceClass = Integer(string.IsNullOrWhiteSpace(r.FoodResistanceClass) ? "1" : r.FoodResistanceClass, id + ".FoodResistanceClass", 0, 3),
                    LightResistanceClass = Integer(string.IsNullOrWhiteSpace(r.LightResistanceClass) ? "1" : r.LightResistanceClass, id + ".LightResistanceClass", 0, 3),
                    DecoyResistanceClass = Integer(string.IsNullOrWhiteSpace(r.DecoyResistanceClass) ? "1" : r.DecoyResistanceClass, id + ".DecoyResistanceClass", 0, 3),
                    MineResistanceClass = Integer(string.IsNullOrWhiteSpace(r.MineResistanceClass) ? "1" : r.MineResistanceClass, id + ".MineResistanceClass", 0, 3),
                    SleepResistanceClass = Integer(string.IsNullOrWhiteSpace(r.SleepResistanceClass) ? "1" : r.SleepResistanceClass, id + ".SleepResistanceClass", 0, 3),
                    PoisonResistanceClass = Integer(string.IsNullOrWhiteSpace(r.PoisonResistanceClass) ? "1" : r.PoisonResistanceClass, id + ".PoisonResistanceClass", 0, 3),
                    StunResistanceClass = Integer(string.IsNullOrWhiteSpace(r.StunResistanceClass) ? "1" : r.StunResistanceClass, id + ".StunResistanceClass", 0, 3),
                    BlindResistanceClass = Integer(string.IsNullOrWhiteSpace(r.BlindResistanceClass) ? "1" : r.BlindResistanceClass, id + ".BlindResistanceClass", 0, 3),
                    MagnetResistanceClass = Integer(string.IsNullOrWhiteSpace(r.MagnetResistanceClass) ? "1" : r.MagnetResistanceClass, id + ".MagnetResistanceClass", 0, 3),
                    CaptureStage = (NdsCaptureStage)Integer(string.IsNullOrWhiteSpace(r.CaptureStage) ? "1" : r.CaptureStage,
                        id + ".CaptureStage", 1, 5),
                    CaptureRank = Integer(string.IsNullOrWhiteSpace(r.CaptureRank) ? "1" : r.CaptureRank, id + ".CaptureRank", 1, 3),
                    TurnSpeed = Number(r.TurnSpeed, id + ".TurnSpeed", 30, 720),
                    Radius = Number(r.BodyRadius, id + ".BodyRadius", .1f, 3),
                    RestMin = Number(r.RestMinSeconds, id + ".RestMinSeconds", 0, 60),
                    RestMax = Number(r.RestMaxSeconds, id + ".RestMaxSeconds", 0, 60),
                    SurfaceOffset = Number(r.SurfaceOffset, id + ".SurfaceOffset", -3, 3),
                    Enabled = Flag(r.Enabled, id + ".Enabled")
                };
                if (a.RestMin > a.RestMax) throw new FormatException(id + ": RestMin exceeds RestMax.");
                if (table.Animals.ContainsKey(id)) throw new FormatException("Duplicate AnimalId: " + id);
                table.Animals.Add(id, a);
            }
            foreach (var r in raw.SpawnGroup)
            {
                if (r == null) throw new FormatException("Empty SpawnGroup row.");
                string id = Id(r.GroupId, "GroupId");
                var g = new Group {
                    Id = id, Scene = Required(r.SceneId, id + ".SceneId"), Habitat = Habitat(r.Habitat, id),
                    Count = Integer(r.SpawnCount, id + ".SpawnCount", 1, 100),
                    HabitatWeight = Integer(r.HabitatWeight, id + ".HabitatWeight", 1, 1000000),
                    Duplicates = Flag(r.AllowDuplicates, id + ".AllowDuplicates"),
                    MinSpacing = Number(r.MinSpacing, id + ".MinSpacing", .1f, 30),
                    CenterX = Number(r.CenterX, id + ".CenterX", -10000, 10000),
                    CenterZ = Number(r.CenterZ, id + ".CenterZ", -10000, 10000),
                    SpawnRadius = Number(r.SpawnRadius, id + ".SpawnRadius", 1, 10000),
                    Enabled = Flag(r.Enabled, id + ".Enabled")
                };
                if (table.Groups.ContainsKey(id)) throw new FormatException("Duplicate GroupId: " + id);
                table.Groups.Add(id, g);
            }
            var ids = new HashSet<string>();
            var pairs = new HashSet<string>();
            foreach (var r in raw.SpawnEntry)
            {
                if (r == null) throw new FormatException("Empty SpawnEntry row.");
                string id = Id(r.EntryId, "EntryId");
                if (!ids.Add(id)) throw new FormatException("Duplicate EntryId: " + id);
                if (!table.Groups.TryGetValue(Required(r.GroupId, id + ".GroupId"), out var group))
                    throw new FormatException(id + ": unknown GroupId " + r.GroupId);
                if (!table.Animals.TryGetValue(Required(r.AnimalId, id + ".AnimalId"), out var animal))
                    throw new FormatException(id + ": unknown AnimalId " + r.AnimalId);
                if (group.Habitat != animal.Habitat) throw new FormatException(id + ": animal/group habitat mismatch.");
                if (!pairs.Add(group.Id + "/" + animal.Id)) throw new FormatException(id + ": duplicate group/animal pair.");
                table.Entries.Add(new Entry { Id = id, Group = group, Animal = animal,
                    Weight = Integer(r.Weight, id + ".Weight", 0, 1000000), Enabled = Flag(r.Enabled, id + ".Enabled") });
            }
            foreach (var group in table.Groups.Values.Where(g => g.Enabled))
            {
                var pool = table.Pool(group);
                if (pool.Count == 0) throw new FormatException(group.Id + ": no enabled positive-weight animals.");
                // Count/AllowDuplicates belong to the legacy fixed-count mode. Native seasonal
                // population draws with replacement and must not be rejected by that unused contract.
            }
            return table;
        }
        public void ValidateLegacyFixedCounts()
        {
            foreach (var group in Groups.Values.Where(group => group.Enabled))
                if (!group.Duplicates && Pool(group).Count < group.Count)
                    throw new FormatException(group.Id + ": not enough species for legacy sampling without duplicates.");
        }
        public List<Entry> Pool(Group group) => Entries.Where(e =>
            e.Group == group && e.Enabled && e.Animal.Enabled && e.Weight > 0).ToList();

        public sealed class DrawResult
        {
            public Animal Animal;
            public string EntryId;
            public int Weight;
            public long TotalWeight, RangeStart, RangeEnd;
            public double Roll;
            public double Probability => (double)Weight / TotalWeight;
        }

        public static Animal Pick(List<Entry> pool, System.Random random, bool allowDuplicates)
            => Draw(pool, random, allowDuplicates).Animal;

        public static DrawResult Draw(List<Entry> pool, System.Random random, bool allowDuplicates)
        {
            long total = 0;
            foreach (var entry in pool) total += entry.Weight;
            if (total <= 0) throw new InvalidOperationException("Empty wildlife probability pool.");
            double roll = random.NextDouble() * total;
            long cumulative = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                var entry = pool[i];
                long lower = cumulative;
                cumulative += entry.Weight;
                if (roll < cumulative)
                {
                    var result = new DrawResult { Animal = entry.Animal, EntryId = entry.Id,
                        Weight = entry.Weight, TotalWeight = total, RangeStart = lower,
                        RangeEnd = cumulative, Roll = roll };
                    if (!allowDuplicates) pool.RemoveAt(i);
                    return result;
                }
            }
            throw new InvalidOperationException("Invalid wildlife probability total.");
        }
        static string Required(string value, string field)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim())
                throw new FormatException(field + ": empty value or surrounding whitespace.");
            return value;
        }
        static string Id(string value, string field)
        {
            Required(value, field);
            if (!Regex.IsMatch(value, "^[a-z][a-z0-9_]*$")) throw new FormatException(field + ": expected snake_case ID.");
            return value;
        }
        static WildlifeHabitat Habitat(string value, string field)
        {
            if (value == "Land") return WildlifeHabitat.Land;
            if (value == "Sea") return WildlifeHabitat.Sea;
            throw new FormatException(field + ": Habitat must be Land or Sea.");
        }
        static bool Flag(string value, string field)
        {
            if (value == "0") return false;
            if (value == "1") return true;
            throw new FormatException(field + ": use 0 or 1.");
        }
        static int Integer(string value, string field, int min, int max)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || number < min || number > max)
                throw new FormatException(field + ": integer out of range " + min + ".." + max);
            return number;
        }
        static float Number(string value, string field, float min, float max)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                float.IsNaN(number) || float.IsInfinity(number) || number < min || number > max)
                throw new FormatException(field + ": number out of range " + min + ".." + max);
            return number;
        }
    }
}
