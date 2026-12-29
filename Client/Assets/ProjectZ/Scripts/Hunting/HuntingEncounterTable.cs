using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // JSONConverter output from NOAH_HuntingEncounter.xlsx. Native species are reference IDs, not animal-prefab mappings.
    public static class HuntingEncounterTable
    {
        public const string ResourcePath = "Tables/NOAH_HuntingEncounter";
        static NdsEncounterCatalog live;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache() => live = null;
        public static NdsEncounterCatalog Load()
        {
            if (Application.isPlaying && live != null) return live;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing encounter table: " + ResourcePath);
            var table = Parse(asset.text);
            if (Application.isPlaying) live = table;
            return table;
        }
        public static NdsEncounterCatalog Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Encounter JSON is empty.", nameof(json));
            JObject root;
            try { root = JObject.Parse(json); }
            catch (JsonException e) { throw new ArgumentException("Invalid encounter JSON.", nameof(json), e); }
            var metadata = Rows(root, "Metadata");
            if (metadata.Count != 1) throw new ArgumentException("Expected one metadata row.");
            var info = metadata[0];
            var rows = Rows(root, "EncounterTable");
            var entries = Rows(root, "EncounterEntry");
            var document = new NdsEncounterDocument
            {
                romSha256 = Text(info, "RomSha256"),
                clock = new NdsEncounterDocument.Clock { seasonsPerYear = Number(info, "SeasonsPerYear"),
                    daysPerSeason = Number(info, "DaysPerSeason"), hoursPerDay = Number(info, "HoursPerDay"), minutesPerHour = Number(info, "MinutesPerHour") },
                encounters = new NdsEncounterDocument.Encounters { pointerTable = Text(info, "PointerTable"), rows = new NdsEncounterDocument.Row[rows.Count] }
            };
            var byTable = new Dictionary<int, List<NdsEncounterDocument.Entry>>();
            var speciesKeys = new HashSet<(int table, int species)>();
            foreach (var entry in entries)
            {
                int index = Number(entry, "TableIndex");
                if ((uint)index >= NdsEncounterRules.TableCount) throw new ArgumentException("Invalid entry table index.");
                int species = Number(entry, "SpeciesId");
                if (!speciesKeys.Add((index, species))) throw new ArgumentException("Duplicate species in encounter table.");
                if (!byTable.TryGetValue(index, out var list)) byTable.Add(index, list = new List<NdsEncounterDocument.Entry>());
                list.Add(new NdsEncounterDocument.Entry { speciesId = species,
                    baseWeight = Number(entry, "BaseWeight"), rawPacked = Number(entry, "RawPacked") });
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                int index = Number(row, "TableIndex");
                if (!byTable.TryGetValue(index, out var list)) throw new ArgumentException("Encounter table has no entries.");
                document.encounters.rows[i] = new NdsEncounterDocument.Row { tableIndex = index,
                    mapVariantId = Number(row, "MapVariantId"), regionPairIndex = Number(row, "RegionPairIndex"),
                    seasonIndex = Number(row, "SeasonIndex"), basePopulation = Number(row, "BasePopulation"),
                    mapResource = Text(row, "MapResource"), recordAddress = Text(row, "RecordAddress"), entries = list.ToArray() };
            }
            return NdsEncounterCatalog.FromDocument(document);
        }
        static JArray Rows(JObject root, string key) => root[key] as JArray ?? throw new ArgumentException("Missing sheet: " + key);
        static string Text(JToken row, string key)
        {
            if (!(row is JObject fields)) throw new ArgumentException("Encounter row must be an object.");
            var value = fields[key];
            if (value == null || (value.Type != JTokenType.String && value.Type != JTokenType.Integer)
                || string.IsNullOrWhiteSpace(value.ToString())) throw new ArgumentException("Invalid field: " + key);
            return value.ToString();
        }
        static int Number(JToken row, string key)
        {
            if (!int.TryParse(Text(row, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                throw new ArgumentException("Invalid integer: " + key);
            return value;
        }
    }
}
