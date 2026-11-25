using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;

internal static class NdsEncounterStandaloneValidation
{
    static int checks, duplicateCases;
    static string json;
    static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };
    static NdsEncounterDocument Decode(string text) => JsonSerializer.Deserialize<NdsEncounterDocument>(text, Options);

    static void Equal<T>(T expected, T actual, string name)
    {
        checks++;
        if (!object.Equals(expected, actual)) throw new Exception(name + ": expected " + expected + ", got " + actual);
    }

    static void Reject<T>(Action action, string name) where T : Exception
    {
        checks++;
        try { action(); } catch (T) { return; }
        throw new Exception(name + ": expected " + typeof(T).Name);
    }

    static void Invalid(Action<NdsEncounterDocument> change, string name)
    {
        var data = Decode(json); change(data);
        Reject<ArgumentException>(() => NdsEncounterCatalog.FromDocument(data), name);
    }

    public static int Main(string[] args)
    {
        try
        {
            json = File.ReadAllText(args[0]);
            var catalog = NdsEncounterCatalog.Parse(json, Decode);
            Equal(128, catalog.Rows.Count, "Complete native table");
            int[] populations = new int[13];
            for (int map = 0; map < 32; map++)
                for (int season = 0; season < 4; season++)
                {
                    var row = catalog.GetRowBySeason(map, season);
                    Equal(map * 4 + season, row.TableIndex, "Map/season selector");
                    Equal(map / 2, row.RegionPairIndex, "Region pressure index");
                    Equal(row, catalog.GetRow(map, season * 11520L), "Calendar table lookup");
                    populations[row.BasePopulation]++;
                    var empty = row.BuildPool(_ => 14);
                    Equal(0, empty.TicketCount, "All ecology weights saturated");
                    Reject<ArgumentOutOfRangeException>(() => empty.SpeciesAtTicket(0), "No empty-pool fallback");
                }
            Equal(28, populations[6], "Six-population tables"); Equal(32, populations[8], "Eight-population tables");
            Equal(32, populations[10], "Ten-population tables"); Equal(36, populations[12], "Twelve-population tables");
            int[] firstMapPopulations = { 12, 10, 8, 6 };
            for (int season = 0; season < 4; season++)
                Equal(firstMapPopulations[season], catalog.GetRowBySeason(0, season).BasePopulation, "First map season population");
            long[] minutes = { 0, 1439, 1440, 11519, 11520, 23040, 34560, 46079, 46080, 47520 };
            int[] seasons = { 0, 0, 0, 0, 1, 2, 3, 3, 0, 0 };
            int[] days = { 0, 0, 1, 7, 0, 0, 0, 7, 0, 1 };
            for (int i = 0; i < minutes.Length; i++)
            {
                Equal(seasons[i], NdsEncounterRules.SeasonIndex(minutes[i]), "Season boundary");
                Equal(days[i], NdsEncounterRules.DayWithinSeason(minutes[i]), "Day boundary");
            }
            int[] pressures = { 0, 1, 2, 13, 14, 255 };
            int[] weights = { 7, 7, 6, 1, 0, 0 };
            for (int i = 0; i < pressures.Length; i++)
            {
                Equal(weights[i], NdsEncounterRules.AdjustedWeight(7, (byte)pressures[i]), "Ecology rounding/clamp");
                Equal(0, NdsEncounterRules.AdjustedWeight(0, (byte)pressures[i]), "Zero base weight");
            }
            foreach (int limit in new[] { 6, 8, 10, 12 })
                foreach (int created in new[] { 1, limit - 1, limit })
                    foreach (int species in new[] { 0, 0x13 })
                        for (uint rng = 0; rng < 103; rng++)
                        {
                            bool expected = species == 0 && created < limit && rng % 3 == 0;
                            var result = NdsEncounterRules.ApplyDuplicateBranch(rng, created, limit, species);
                            Equal(expected, result.CreatesDuplicate, "Duplicate branch");
                            Equal(created + (expected ? 1 : 0), result.CreatedCount, "Duplicate created count");
                            Equal(limit + (expected ? 1 : 0), result.PopulationLimit, "Duplicate limit growth");
                            duplicateCases++;
                        }
            var first = catalog.GetRowBySeason(0, 0);
            var pool = first.BuildPool(_ => 0);
            int[] firstTickets = { 10, 10, 10, 10, 13, 13, 13, 23, 23, 23, 25, 27, 27, 36, 36, 38, 38 };
            for (int ticket = 0; ticket < firstTickets.Length; ticket++)
                Equal(firstTickets[ticket], pool.SpeciesAtTicket(ticket), "Extracted first-row tickets");
            var pressured = first.BuildPool(id => (byte)(id == 10 ? 4 : 0));
            Equal(pool.TicketCount - 2, pressured.TicketCount, "Species-only pressure");
            Equal(10, pressured.SpeciesAtTicket(1), "Reduced species last ticket");
            Equal(13, pressured.SpeciesAtTicket(2), "Next species shifted boundary");
            Reject<ArgumentOutOfRangeException>(() => pool.SpeciesAtTicket(-1), "Negative ticket");
            Reject<ArgumentOutOfRangeException>(() => pool.SpeciesAtTicket(pool.TicketCount), "Upper ticket");
            Reject<ArgumentOutOfRangeException>(() => NdsEncounterRules.SeasonIndex(-1), "Negative calendar");
            Reject<ArgumentOutOfRangeException>(() => NdsEncounterRules.TableIndex(32, 0), "Map upper bound");
            Reject<ArgumentOutOfRangeException>(() => NdsEncounterRules.TableIndex(0, 4), "Season upper bound");
            Reject<ArgumentOutOfRangeException>(() => NdsEncounterRules.AdjustedWeight(8, 0), "Packed weight bound");
            Reject<ArgumentNullException>(() => first.BuildPool(null), "Ecology must be explicit");
            Invalid(d => d.romSha256 = "wrong", "Wrong ROM");
            Invalid(d => d.clock.daysPerSeason = 7, "Wrong calendar");
            Invalid(d => d.encounters.rows = new NdsEncounterDocument.Row[127], "Missing table");
            Invalid(d => d.encounters.rows[1] = d.encounters.rows[0], "Duplicated table");
            Invalid(d => d.encounters.rows[0].entries[0].rawPacked++, "Packed entry mismatch");
            Invalid(d => d.encounters.rows[0].basePopulation = 7, "Invalid base population");
            var mutable = Decode(json);
            var copied = NdsEncounterCatalog.FromDocument(mutable);
            mutable.encounters.rows[0].entries[0].speciesId = 999;
            Equal(10, copied.GetRowBySeason(0, 0).Entries[0].SpeciesId, "Catalog snapshot isolation");
            Console.WriteLine("PASS: " + checks + " assertions; " + duplicateCases + " duplicate branch contract cases; all 128 extracted native encounter rows.");
            Console.WriteLine("Scope: production pure C# rules, JSON parsing, numeric table data, season boundaries, ecology weights and duplicate branch. No fresh ARM execution, Unity scene, prefab mapping, ecology mutation, or full spawn scheduler validation.");
            return 0;
        }
        catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
    }
}