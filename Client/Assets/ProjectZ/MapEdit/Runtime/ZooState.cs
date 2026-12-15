using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooAnimal
    {
        public string id, name, prefabKey, habitatId = "";
        public int speciesId, affection;
        // Rehydrate from the species table, including in old saves with an hourlyGold field.
        [NonSerialized] public int ticketGold;
        public bool locked;
        // The hunt ID and zero-based capture index, never the species, identify a return.
        public string huntId, capturedUtc, captureName;
        public int captureIndex;
        public bool pending;
        public bool firstCatch;
        public const int StayLimit = 12 * 60 * 60;
        public long shelterSince, shelterUsed;
        public bool Sheltered => shelterSince > 0;
        public long Remaining(long now) => Math.Max(0, StayLimit - shelterUsed - (Sheltered ? Math.Max(0, now - shelterSince) : 0));
        public bool Expired(long now) => Sheltered && Remaining(now) == 0;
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
        readonly Dictionary<int, ZooAdoptionRule> rules = ZooAdoptionTable.Read();
        public ZooAdoptionRule Rule(int id) => rules[id];
        public bool Contains(int id) => models.ContainsKey(id);
        public string Key(int id) => models[id];
        public int SpeciesCount => models.Count;
        public int ModelCount => visuals.Count;
        public WildlifeCatalog.Binding Model(string key) => catalog.Find(key);
        public WildlifeTable.Animal Visual(string key) => visuals[key];

        public ZooSpecies(WildlifeCatalog catalog, TextAsset data)
        {
            this.catalog = catalog;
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
            "Rabbit" or "Gazelle" or "Zebra" or "Cheetah" or "Elephant" or "Rhino" => HabitatEnvironment.Grassland,
            "Fox" or "Raccoon" or "Hog" or "Wolf" or "Reindeer" => HabitatEnvironment.Forest,
            "Hippo" or "Penguin" or "SeaLion" or "Walrus" => HabitatEnvironment.Waterside,
            _ => throw new InvalidDataException("No zoo environment for " + key)
        };

        public ZooAnimal Create(int speciesId, string name, params HabitatEnvironment[] allowed)
        {
            string key = models[speciesId];
            return new ZooAnimal
            {
                id = Guid.NewGuid().ToString("N"), speciesId = speciesId, name = name, prefabKey = key,
                ticketGold = Rule(speciesId).Ticket,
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

        public ZooAnimal FromCapture(HuntingCaptureArchive.Hunt hunt, int index)
        {
            var record = hunt.animals[index];
            var visual = CaptureVisual(record.animalId, out int speciesId);
            if (visual == null) return null;
            var a = Create(speciesId, visual.Name);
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
                !IsFinite(a.x) || !IsFinite(a.z) || !IsFinite(a.yaw))
                throw new InvalidDataException("Invalid zoo resident");
        }
    }

    [Serializable]
    public sealed class ZooCare
    {
        public string habitatId;
        public bool fed, cleaned;
        public long until;
        public const int Duration = 600;
    }

    [Serializable]
    public struct ZooEdit
    {
        public string objectId;
        public int q, r, turns;
        public bool erase;
        public Vector2Int Cell => new Vector2Int(q, r);
    }

    [Serializable]
    public sealed partial class ZooState
    {
        public int version = 3;
        public ZooVisits visits = new ZooVisits();
        public bool starterGranted;
        public List<ZooAnimal> animals = new List<ZooAnimal>();
        public List<ZooCare> care = new List<ZooCare>();
        public List<ZooEdit> edits = new List<ZooEdit>();
        public bool forestOpen, shoreOpen;
        public string keeperHabitat = "";
        public long shiftOrigin, settledAt;
        // Keep fractional balances earned in legacy saves. New revenue only comes from actual sales.
        public long goldUnits;
        public long Gold => goldUnits / 36000;
        const long Shift = 12 * 3600;
        public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public static ZooState Start(ZooSpecies catalog, long now)
        {
            var state = new ZooState { starterGranted = true, settledAt = now };
            state.animals.Add(catalog.Starter());
            return state;
        }

        public ZooCare Care(string id)
        {
            var c = care.Find(x => x.habitatId == id);
            if (c != null) return c;
            c = new ZooCare { habitatId = id };
            care.Add(c);
            return c;
        }

        public bool OnDuty(string id, long now) => id == keeperHabitat && !string.IsNullOrEmpty(id) &&
            now >= shiftOrigin && (now - shiftOrigin) % (2 * Shift) < Shift;
        public long ShiftLeft(long now) => Shift - Math.Max(0, now - shiftOrigin) % Shift;
        public int Ticket => animals.Where(a => a.Exhibited).Sum(a => a.ticketGold);
        public int TicketFor(string id) => animals.Where(a => a.Exhibited && a.habitatId == id).Sum(a => a.ticketGold);
        public bool Managed(string id, long now) => OnDuty(id, now) || Care(id).until > now;

        // Time advances duty and shelter clocks, never admission revenue.
        public void Settle(long now) => settledAt = Math.Max(settledAt, now);

        public bool Tend(string id, bool feed, long now)
        {
            Settle(now);
            var c = Care(id);
            if (!animals.Exists(a => a.Exhibited && a.habitatId == id) || c.until > now || (feed ? c.fed : c.cleaned)) return false;
            if (feed) c.fed = true; else c.cleaned = true;
            if (c.fed && c.cleaned)
            {
                c.until = settledAt + ZooCare.Duration;
                c.fed = c.cleaned = false;
                foreach (var a in animals)
                    if (a.habitatId == id) a.affection = Math.Min(100, a.affection + 1);
            }
            return true;
        }
    }

    /// <summary>Publish complete snapshots. An unreadable file must never start a new game.</summary>
    public sealed partial class ZooStore
    {
        readonly string path;
        readonly ZooSpecies species;
        readonly HashSet<string> habitats;
        public ZooState Data { get; private set; }
        public bool Recovered { get; private set; }
        public string Error { get; private set; }
        public static string SavePath => Path.Combine(Application.persistentDataPath, "ProjectZ", "ZooMain.v1.json");
        public ZooStore(string path, ZooSpecies species, IEnumerable<HabitatRegion> regions, Func<long> clock = null)
        {
            readTime = clock ?? (() => ZooState.Now);
            this.path = path;
            this.species = species;
            habitats = new HashSet<string>(regions.Select(r => r.habitatId));
        }

        ZooState Read(string file)
        {
            var s = JsonUtility.FromJson<ZooState>(File.ReadAllText(file, Encoding.UTF8));
            if (s != null && s.version > 3) throw new NotSupportedException("A newer version of the zoo save is present.");
            if (s == null || s.version < 1 || !s.starterGranted || s.animals == null || s.care == null || s.edits == null ||
                (s.version >= 2 && s.departures == null) || (s.version == 3 && (s.visits == null || !s.visits.Valid())) || (s.animals.Count == 0 && (s.version == 1 || s.departures.Count == 0)) ||
                s.goldUnits < 0 || s.settledAt <= 0 || s.shiftOrigin < 0 || s.shiftOrigin > s.settledAt ||
                (!string.IsNullOrEmpty(s.keeperHabitat) && (!habitats.Contains(s.keeperHabitat) || s.shiftOrigin == 0)))
                throw new InvalidDataException("Invalid zoo save");
            var ids = new HashSet<string>();
            var sources = new HashSet<(string, int)>();
            foreach (var a in s.animals)
            {
                species.Check(a);
                a.ticketGold = species.Rule(a.speciesId).Ticket;
                if (a.shelterSince < 0 || a.shelterUsed < 0 || a.shelterUsed >= ZooAnimal.StayLimit ||
                    a.Sheltered && (a.pending || a.Exhibited) ||
                    s.version >= 2 && !a.Sheltered && !a.pending && !a.Exhibited && !string.IsNullOrEmpty(a.huntId))
                    throw new InvalidDataException("Invalid shelter timer");
                if (a.pending && (a.Exhibited || string.IsNullOrEmpty(a.huntId)) ||
                    !string.IsNullOrEmpty(a.huntId) && (a.captureIndex < 0 || !sources.Add((a.huntId, a.captureIndex))))
                    throw new InvalidDataException("Invalid zoo return record");
                if (!ids.Add(a.id) || (a.Exhibited && !habitats.Contains(a.habitatId))) throw new InvalidDataException("Duplicate animal or unknown habitat");
            }
            if (s.version >= 2)
            {
                foreach (var d in s.departures)
                    if (d == null || !Guid.TryParseExact(d.animalId, "N", out _) || !ids.Add(d.animalId) || !species.Contains(d.speciesId) ||
                        d.at <= 0 || !Enum.IsDefined(typeof(ZooExitReason), d.reason) ||
                        (d.reason == ZooExitReason.Escaped ? d.gold != 0 : d.gold <= 0) ||
                        (!string.IsNullOrEmpty(d.huntId) && (d.captureIndex < 0 || !sources.Add((d.huntId, d.captureIndex)))))
                        throw new InvalidDataException("Invalid exit record");
            }
            ids.Clear();
            foreach (var c in s.care)
                if (c == null || !habitats.Contains(c.habitatId) || !ids.Add(c.habitatId) || c.until < 0 || c.until > s.settledAt + ZooCare.Duration)
                    throw new InvalidDataException("Invalid care data");
            return s;
        }

        public void Load()
        {
            Recovered = false;
            LoadSnapshot();
            Resume();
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

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var staging = path + ".tmp";
                byte[] buffer = Encoding.UTF8.GetBytes(JsonUtility.ToJson(Data));
                using (var file = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    file.Write(buffer, 0, buffer.Length);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(staging, path, Recovered ? path + ".damaged" : path + ".bak");
                else File.Move(staging, path);
                Recovered = false;
                Error = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
            {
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
            var recorded = Data.animals.Where(a => !string.IsNullOrEmpty(a.huntId)).Select(a => a.speciesId).ToHashSet();
            foreach (var d in Data.departures)
            {
                if (string.IsNullOrEmpty(d.huntId)) continue;
                seen.Add((d.huntId, d.captureIndex));
                recorded.Add(d.speciesId);
            }
            var incoming = new List<ZooAnimal>();
            foreach (var hunt in archive.hunts)
            {
                for (int i = 0; i < hunt.animals.Count; ++i)
                {
                    if (!seen.Add((hunt.id, i))) continue;
                    var a = species.FromCapture(hunt, i);
                    if (a == null) { ++skipped; continue; }
                    a.firstCatch = recorded.Add(a.speciesId);
                    incoming.Add(a);
                }
            }
            if (incoming.Count == 0) return true;
            int before = Data.animals.Count;
            Data.animals.AddRange(incoming);
            if (Save()) return true;
            Data.animals.RemoveRange(before, incoming.Count);
            return false;
        }

        public bool SaveEdit(ZooEdit step, bool undo)
        {
            var edits = Data.edits;
            if (undo) edits.RemoveAt(edits.Count - 1); else edits.Add(step);
            if (Save()) return true;
            if (undo) edits.Add(step); else edits.RemoveAt(edits.Count - 1);
            return false;
        }
    }
}
