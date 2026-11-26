using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectZ.MapEdit;

internal static class HuntingEncounterTableStandaloneValidation
{
    static int assertions, rejectionCases;
    static string converted;
    static readonly List<string> Failures = new List<string>();
    static void Equal<T>(T expected, T actual, string name)
    {
        assertions++;
        if (!object.Equals(expected, actual)) Failures.Add(name + ": expected " + expected + ", got " + actual);
    }
    static int Integer(JToken row, string key) => int.Parse(row[key].ToString(), CultureInfo.InvariantCulture);
    static void Reject(string json, string name)
    {
        assertions++; rejectionCases++;
        try { HuntingEncounterTable.Parse(json); }
        catch (ArgumentException) { return; }
        catch (Exception error) { Failures.Add(name + ": unexpected " + error.GetType().Name); return; }
        Failures.Add(name + ": invalid input was accepted");
    }
    static void Invalid(Action<JObject> change, string name)
    {
        var data = JObject.Parse(converted);
        change(data);
        Reject(data.ToString(Formatting.None), name);
    }
    static JArray Sheet(JObject data, string key) => (JArray)data[key];
    public static int Main(string[] args)
    {
        try
        {
            converted = File.ReadAllText(args[0]);
            var original = JsonConvert.DeserializeObject<NdsEncounterDocument>(File.ReadAllText(args[1]));
            var flat = JObject.Parse(converted);
            var production = HuntingEncounterTable.Parse(converted);
            Equal(128, original.encounters.rows.Length, "Original row coverage");
            Equal(128, production.Rows.Count, "Converted row coverage");
            Equal(128, Sheet(flat, "EncounterTable").Count, "Converter table sheet rows");
            Equal(1342, Sheet(flat, "EncounterEntry").Count, "Converter entry sheet rows");
            var rawRows = Sheet(flat, "EncounterTable").ToDictionary(row => Integer(row, "TableIndex"));
            var rawEntries = Sheet(flat, "EncounterEntry").GroupBy(row => Integer(row, "TableIndex"))
                .ToDictionary(group => group.Key, group => group.ToArray());
            int comparedEntries = 0;
            foreach (var source in original.encounters.rows)
            {
                var row = production.GetRowBySeason(source.mapVariantId, source.seasonIndex);
                string label = "Table " + source.tableIndex;
                Equal(source.tableIndex, row.TableIndex, label + " index");
                Equal(source.mapVariantId, row.MapVariantId, label + " map");
                Equal(source.regionPairIndex, row.RegionPairIndex, label + " region pair");
                Equal(source.seasonIndex, row.SeasonIndex, label + " season");
                Equal(source.basePopulation, row.BasePopulation, label + " population");
                Equal(source.mapResource, row.MapResource, label + " map resource");
                Equal(source.recordAddress, rawRows[source.tableIndex]["RecordAddress"].ToString(), label + " source address");
                Equal(source.entries.Length, row.Entries.Count, label + " entry count");
                var raw = rawEntries[source.tableIndex];
                for (int i = 0; i < source.entries.Length; i++)
                {
                    Equal(source.entries[i].speciesId, row.Entries[i].SpeciesId, label + " species " + i);
                    Equal(source.entries[i].baseWeight, row.Entries[i].BaseWeight, label + " weight " + i);
                    Equal(source.entries[i].rawPacked, Integer(raw[i], "RawPacked"), label + " packed data " + i);
                    comparedEntries++;
                }
            }
            Equal(1342, comparedEntries, "Original entry comparison coverage");

            Reject(null, "Null JSON"); Reject("", "Empty JSON"); Reject(" \r\n\t ", "Whitespace JSON");
            Reject("{", "Malformed JSON"); Reject("[]", "Root array"); Reject("null", "Root null");
            Invalid(d => d.Remove("Metadata"), "Missing metadata sheet");
            Invalid(d => d.Remove("EncounterTable"), "Missing table sheet");
            Invalid(d => d.Remove("EncounterEntry"), "Missing entry sheet");
            Invalid(d => d["Metadata"] = new JObject(), "Metadata sheet wrong type");
            Invalid(d => Sheet(d, "Metadata").Clear(), "No metadata row");
            Invalid(d => Sheet(d, "Metadata").Add(Sheet(d, "Metadata")[0].DeepClone()), "Duplicate metadata row");
            Invalid(d => Sheet(d, "Metadata")[0] = JValue.CreateNull(), "Null metadata row");
            Invalid(d => Sheet(d, "Metadata")[0]["RomSha256"] = "wrong", "Unsupported ROM");
            Invalid(d => Sheet(d, "Metadata")[0]["PointerTable"] = "0x00000000", "Unsupported pointer table");
            Invalid(d => Sheet(d, "Metadata")[0]["DaysPerSeason"] = "7", "Wrong season length");
            Invalid(d => Sheet(d, "Metadata")[0]["SeasonsPerYear"] = "5", "Wrong season count");
            Invalid(d => Sheet(d, "EncounterTable").RemoveAt(127), "Missing table row");
            Invalid(d => Sheet(d, "EncounterTable").Add(Sheet(d, "EncounterTable")[0].DeepClone()), "Extra table row");
            Invalid(d => Sheet(d, "EncounterTable")[1] = Sheet(d, "EncounterTable")[0].DeepClone(), "Duplicate table index");
            Invalid(d => Sheet(d, "EncounterTable")[0] = "bad", "Non-object table row");
            Invalid(d => ((JObject)Sheet(d, "EncounterTable")[0]).Remove("SeasonIndex"), "Missing numeric field");
            Invalid(d => Sheet(d, "EncounterTable")[0]["SeasonIndex"] = "4", "Season out of range");
            Invalid(d => Sheet(d, "EncounterTable")[0]["MapVariantId"] = "32", "Map out of range");
            Invalid(d => Sheet(d, "EncounterTable")[0]["RegionPairIndex"] = "1", "Region pair mismatch");
            Invalid(d => Sheet(d, "EncounterTable")[0]["BasePopulation"] = "7", "Invalid population");
            Invalid(d => Sheet(d, "EncounterTable")[0]["BasePopulation"] = "12.5", "Fractional numeric string");
            Invalid(d => Sheet(d, "EncounterTable")[0]["BasePopulation"] = 12.0, "Floating JSON token");
            Invalid(d => Sheet(d, "EncounterTable")[0]["BasePopulation"] = true, "Boolean JSON token");
            Invalid(d => Sheet(d, "EncounterTable")[0]["BasePopulation"] = "2147483648", "Integer overflow");
            Invalid(d => Sheet(d, "EncounterTable")[0]["MapResource"] = " ", "Empty map resource");
            Invalid(d => Sheet(d, "EncounterEntry").Clear(), "No encounter entries");
            Invalid(d => { foreach (var entry in Sheet(d, "EncounterEntry").Where(e => Integer(e, "TableIndex") == 0).ToArray()) entry.Remove(); }, "Table has no entries");
            Invalid(d => Sheet(d, "EncounterEntry")[0] = JValue.CreateNull(), "Null encounter entry");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["TableIndex"] = "128", "Unknown entry table");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["TableIndex"] = "-1", "Negative entry table");
            Invalid(d => ((JObject)Sheet(d, "EncounterEntry")[0]).Remove("RawPacked"), "Missing packed entry");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["RawPacked"] = "0", "Corrupt packed entry");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["SpeciesId"] = "4096", "Species out of packed range");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["SpeciesId"] = "-1", "Negative species");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["BaseWeight"] = "8", "Weight out of packed range");
            Invalid(d => Sheet(d, "EncounterEntry")[0]["BaseWeight"] = "-1", "Negative weight");
            Invalid(d => Sheet(d, "EncounterEntry").Add(Sheet(d, "EncounterEntry")[0].DeepClone()), "Duplicate species within same table");

            var reordered = JObject.Parse(converted);
            reordered["EncounterTable"] = new JArray(Sheet(reordered, "EncounterTable").Reverse().Select(x => x.DeepClone()));
            Equal(12, HuntingEncounterTable.Parse(reordered.ToString()).GetRowBySeason(0, 0).BasePopulation, "Table lookup independent of sheet row order");
            var integerTokens = JObject.Parse(converted);
            foreach (string sheet in new[] { "Metadata", "EncounterTable", "EncounterEntry" })
                foreach (JObject row in Sheet(integerTokens, sheet))
                    foreach (var field in row.Properties().ToArray())
                        if (int.TryParse(field.Value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) field.Value = number;
            Equal(1342, HuntingEncounterTable.Parse(integerTokens.ToString()).Rows.Sum(row => row.Entries.Count), "Integer JSON tokens supported alongside converter strings");

            Console.WriteLine((Failures.Count == 0 ? "PASS" : "FAIL") + ": compared production parser output against all 128 source tables and " + comparedEntries + " entries; " + rejectionCases + " malformed/schema/boundary rejection cases; total assertions=" + assertions + ".");
            foreach (var failure in Failures) Console.Error.WriteLine(failure);
            Console.WriteLine("Scope: actual converter JSON and production managed parser/catalog only. Does not run Unity Resources.Load, spawn GameObjects, or prove native-species/prefab mapping.");
            return Failures.Count == 0 ? 0 : 1;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
