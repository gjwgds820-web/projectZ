using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    /// <summary>Numeric rules traced in the Korean NDS ROM; no native-species to ProjectZ-prefab mapping.</summary>
    public static class NdsEncounterRules
    {
        public const int MinutesPerDay = 1440, DaysPerSeason = 8, SeasonsPerYear = 4;
        public const int MapVariantCount = 32, TableCount = 128, DuplicateExcludedSpecies = 0x13;

        public static int SeasonIndex(long minutes)
        {
            if (minutes < 0) throw new ArgumentOutOfRangeException(nameof(minutes));
            return (int)(minutes / (MinutesPerDay * DaysPerSeason) % SeasonsPerYear);
        }

        public static int DayWithinSeason(long minutes)
        {
            if (minutes < 0) throw new ArgumentOutOfRangeException(nameof(minutes));
            return (int)(minutes / MinutesPerDay % DaysPerSeason);
        }

        public static int TableIndex(int map, int season)
        {
            if ((uint)map >= MapVariantCount) throw new ArgumentOutOfRangeException(nameof(map));
            if ((uint)season >= SeasonsPerYear) throw new ArgumentOutOfRangeException(nameof(season));
            return map * SeasonsPerYear + season;
        }

        public static int RegionPairIndex(int map)
        {
            if ((uint)map >= MapVariantCount) throw new ArgumentOutOfRangeException(nameof(map));
            return map / 2;
        }

        // ROM 0x0211eea4: ecology pressure lowers weight in pairs of points.
        public static int AdjustedWeight(int baseWeight, byte pressure)
        {
            if ((uint)baseWeight > 7) throw new ArgumentOutOfRangeException(nameof(baseWeight));
            return Math.Max(baseWeight - (pressure >> 1), 0);
        }

        // ROM 0x0211df28: the extra spawn also expands the population target.
        public static NdsDuplicateSpawnResult ApplyDuplicateBranch(uint rng, int created, int limit, int species)
        {
            if (created < 0) throw new ArgumentOutOfRangeException(nameof(created));
            if (limit < 0) throw new ArgumentOutOfRangeException(nameof(limit));
            if ((uint)species > 0xfff) throw new ArgumentOutOfRangeException(nameof(species));
            bool extra = rng % 3 == 0 && created < limit && species != DuplicateExcludedSpecies;
            return new NdsDuplicateSpawnResult(extra, checked(created + (extra ? 1 : 0)), checked(limit + (extra ? 1 : 0)));
        }

        // Native population branch, adapted to unmapped ProjectZ animals. Each extra is
        // the SAME selected animal, never another weighted draw. Native species 0x13
        // cannot be assigned to an arbitrary animal without an explicit species map.
        public static List<NdsEncounterSelection<T>> BuildAdaptedPopulation<T>(int basePopulation,
            Func<T> drawAnimal, Func<uint> nextRandom)
        {
            if (basePopulation < 1 || basePopulation > 100) throw new ArgumentOutOfRangeException(nameof(basePopulation));
            if (drawAnimal == null) throw new ArgumentNullException(nameof(drawAnimal));
            if (nextRandom == null) throw new ArgumentNullException(nameof(nextRandom));
            var result = new List<NdsEncounterSelection<T>>(basePopulation * 2 - 1);
            int created = 0, limit = basePopulation, baseSlot = 0;
            while (created < limit)
            {
                var animal = drawAnimal();
                baseSlot++;
                result.Add(new NdsEncounterSelection<T>(animal, false, baseSlot, 0));
                created++;
                uint roll = nextRandom();
                // Zero selects the non-excluded branch; it is not a prefab-to-native ID map.
                var extra = ApplyDuplicateBranch(roll, created, limit, 0);
                if (!extra.CreatesDuplicate) continue;
                result.Add(new NdsEncounterSelection<T>(animal, true, baseSlot, roll));
                created = extra.CreatedCount;
                limit = extra.PopulationLimit;
            }
            return result;
        }
    }

    public readonly struct NdsEncounterSelection<T>
    {
        public T Value { get; }
        public bool IsAdditional { get; }
        public int BaseSlot { get; }
        public uint DuplicateRoll { get; }
        internal NdsEncounterSelection(T value, bool additional, int slot, uint roll)
        { Value = value; IsAdditional = additional; BaseSlot = slot; DuplicateRoll = roll; }
    }

    public readonly struct NdsDuplicateSpawnResult
    {
        public bool CreatesDuplicate { get; }
        public int CreatedCount { get; }
        public int PopulationLimit { get; }
        internal NdsDuplicateSpawnResult(bool extra, int created, int limit)
        { CreatesDuplicate = extra; CreatedCount = created; PopulationLimit = limit; }
    }

    public readonly struct NdsEncounterEntry
    {
        public int SpeciesId { get; }
        public int BaseWeight { get; }
        internal NdsEncounterEntry(int species, int weight) { SpeciesId = species; BaseWeight = weight; }
    }

    public sealed class NdsEncounterRow
    {
        public int TableIndex { get; }
        public int MapVariantId { get; }
        public int RegionPairIndex { get; }
        public int SeasonIndex { get; }
        public int BasePopulation { get; }
        public string MapResource { get; }
        public IReadOnlyList<NdsEncounterEntry> Entries { get; }

        internal NdsEncounterRow(NdsEncounterDocument.Row row)
        {
            TableIndex = row.tableIndex; MapVariantId = row.mapVariantId; RegionPairIndex = row.regionPairIndex;
            SeasonIndex = row.seasonIndex; BasePopulation = row.basePopulation; MapResource = row.mapResource;
            var entries = new NdsEncounterEntry[row.entries.Length];
            for (int i = 0; i < entries.Length; i++)
                entries[i] = new NdsEncounterEntry(row.entries[i].speciesId, row.entries[i].baseWeight);
            Entries = Array.AsReadOnly(entries);
        }

        // Caller provides actual regional ecology. Zero pressure is an explicit initial-state choice.
        public NdsEncounterPool BuildPool(Func<int, byte> pressure) { return new NdsEncounterPool(Entries, pressure); }
    }

    /// <summary>Weighted native ID tickets only: no RNG, ticket retries, or prefab selection.</summary>
    public sealed class NdsEncounterPool
    {
        readonly int[] species, cumulative;
        public int TicketCount { get; }

        internal NdsEncounterPool(IReadOnlyList<NdsEncounterEntry> entries, Func<int, byte> pressure)
        {
            if (pressure == null) throw new ArgumentNullException(nameof(pressure));
            species = new int[entries.Count]; cumulative = new int[entries.Count];
            int total = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                species[i] = entries[i].SpeciesId;
                total += NdsEncounterRules.AdjustedWeight(entries[i].BaseWeight, pressure(species[i]));
                cumulative[i] = total;
            }
            TicketCount = total;
        }

        public int SpeciesAtTicket(int ticket)
        {
            if ((uint)ticket >= (uint)TicketCount) throw new ArgumentOutOfRangeException(nameof(ticket));
            for (int i = 0; i < species.Length; i++) if (ticket < cumulative[i]) return species[i];
            throw new InvalidOperationException("Encounter ticket pool is inconsistent.");
        }
    }

    // Public fields support JsonUtility without referencing Unity here.
    [Serializable] public sealed class NdsEncounterDocument
    {
        public string romSha256;
        public Clock clock;
        public Encounters encounters;
        [Serializable] public sealed class Clock { public int seasonsPerYear, daysPerSeason, hoursPerDay, minutesPerHour; }
        [Serializable] public sealed class Encounters { public string pointerTable; public Row[] rows; }
        [Serializable] public sealed class Row
        {
            public int tableIndex, mapVariantId, regionPairIndex, seasonIndex, basePopulation;
            public string mapResource, recordAddress;
            public Entry[] entries;
        }
        [Serializable] public sealed class Entry { public int speciesId, baseWeight, rawPacked; }
    }

    public sealed class NdsEncounterCatalog
    {
        public const string ExpectedRomSha256 = "2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234";
        readonly NdsEncounterRow[] rows;
        public IReadOnlyList<NdsEncounterRow> Rows { get; }
        NdsEncounterCatalog(NdsEncounterRow[] rows) { this.rows = rows; Rows = Array.AsReadOnly(rows); }

        // Unity caller: Parse(json, JsonUtility.FromJson<NdsEncounterDocument>).
        public static NdsEncounterCatalog Parse(string json, Func<string, NdsEncounterDocument> deserialize)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Encounter JSON is empty.", nameof(json));
            if (deserialize == null) throw new ArgumentNullException(nameof(deserialize));
            return FromDocument(deserialize(json));
        }

        public static NdsEncounterCatalog FromDocument(NdsEncounterDocument document)
        {
            if (document == null || !string.Equals(document.romSha256, ExpectedRomSha256, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Encounter data does not identify the verified Korean ROM.", nameof(document));
            var clock = document.clock;
            if (clock == null || clock.seasonsPerYear != 4 || clock.daysPerSeason != 8 || clock.hoursPerDay != 24 || clock.minutesPerHour != 60)
                throw new ArgumentException("Encounter calendar constants do not match the verified ROM.", nameof(document));
            var source = document.encounters;
            if (source == null || !string.Equals(source.pointerTable, "0x020cba20", StringComparison.OrdinalIgnoreCase) ||
                source.rows == null || source.rows.Length != NdsEncounterRules.TableCount)
                throw new ArgumentException("Encounter data must contain all 128 verified table rows.", nameof(document));
            var rows = new NdsEncounterRow[NdsEncounterRules.TableCount];
            foreach (var row in source.rows)
            {
                if (row == null || row.tableIndex != NdsEncounterRules.TableIndex(row.mapVariantId, row.seasonIndex) ||
                    row.regionPairIndex != NdsEncounterRules.RegionPairIndex(row.mapVariantId) || rows[row.tableIndex] != null)
                    throw new ArgumentException("Encounter row index is invalid or duplicated.", nameof(document));
                if ((row.basePopulation != 6 && row.basePopulation != 8 && row.basePopulation != 10 && row.basePopulation != 12) ||
                    string.IsNullOrWhiteSpace(row.mapResource) || row.entries == null || row.entries.Length < 1 || row.entries.Length > 99)
                    throw new ArgumentException("Encounter row population or entries are invalid.", nameof(document));
                foreach (var entry in row.entries)
                    if (entry == null || (uint)entry.speciesId > 0xfff || (uint)entry.baseWeight > 7 ||
                        entry.rawPacked != (entry.speciesId | (entry.baseWeight << 12)))
                        throw new ArgumentException("Encounter packed species and weight disagree.", nameof(document));
                rows[row.tableIndex] = new NdsEncounterRow(row);
            }
            return new NdsEncounterCatalog(rows);
        }

        public NdsEncounterRow GetRowBySeason(int map, int season) { return rows[NdsEncounterRules.TableIndex(map, season)]; }
        public NdsEncounterRow GetRow(int map, long minutes) { return GetRowBySeason(map, NdsEncounterRules.SeasonIndex(minutes)); }
    }
}