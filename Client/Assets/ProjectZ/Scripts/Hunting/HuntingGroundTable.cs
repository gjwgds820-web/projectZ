using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Random = System.Random;

namespace ProjectZ.MapEdit
{
    // A ground determines where a species can be found. Its zoo habitat and
    // collection identity belong to the animal, regardless of the ground.
    public sealed class HuntingGroundTable
    {
        public const string ResourcePath = "Tables/HuntingGrounds";
        public const int MaxPopulation = 64;

        [Serializable] public sealed class Document
        {
            public GroundRow[] Ground;
            public EncounterRow[] Encounter;
        }

        [Serializable] public sealed class GroundRow
        {
            public int GroundId;
            public string NameKo;
            public int Enabled, MinSpecies, MaxSpecies, MinAnimals, MaxAnimals, MinGroup, MaxGroup;
        }

        [Serializable] public sealed class EncounterRow
        {
            public int GroundId;
            public string GroundName, Model, NameKo;
            public int ProfileId;
            public int SpringDay, SpringNight, SummerDay, SummerNight, AutumnDay, AutumnNight, WinterDay, WinterNight;

            internal int Chance(int period) => period switch
            {
                0 => SpringDay, 1 => SpringNight, 2 => SummerDay, 3 => SummerNight,
                4 => AutumnDay, 5 => AutumnNight, 6 => WinterDay, 7 => WinterNight,
                _ => throw new ArgumentOutOfRangeException(nameof(period))
            };
        }

        public readonly struct Entry
        {
            public readonly string Model;
            public readonly int ProfileId, Chance;
            internal Entry(EncounterRow row, int chance)
            {
                Model = row.Model;
                ProfileId = row.ProfileId;
                Chance = chance;
            }
        }

        // Store the rolled groups with the trip. Edits to tomorrow's table must
        // not change the identities or indices of animals already on the field.
        [Serializable] public struct Herd
        {
            public int profileId, count, chance;
        }

        public sealed class Window
        {
            public GroundRow Limits { get; }
            public IReadOnlyList<Entry> Entries { get; }
            readonly int emptyPercent;

            internal Window(GroundRow limits, List<EncounterRow> rows, int period)
            {
                Limits = limits;
                var entries = new List<Entry>();
                int sum = 0;
                string label = limits.NameKo + " " + Periods[period];
                foreach (var row in rows)
                {
                    int chance = row.Chance(period);
                    if (chance < 0 || chance > 100)
                        throw new InvalidDataException($"{label} · {row.NameKo} 확률은 0~100 정수로 입력하세요.");
                    if (chance == 0) continue;
                    entries.Add(new Entry(row, chance));
                    sum += chance;
                }
                if (sum < limits.MinSpecies * 100 || sum > limits.MaxSpecies * 100)
                    throw new InvalidDataException($"{label} 확률 합계가 {sum}%입니다. {limits.MinSpecies * 100}~{limits.MaxSpecies * 100}%로 맞춰 주세요.");
                Entries = entries.AsReadOnly();
                emptyPercent = limits.MaxSpecies * 100 - sum;
            }

            // Each input is an inclusion probability for a whole hunt. Fill up
            // to MaxSpecies with optional empty slots, then round pairs while
            // preserving their sum and each entry's expectation. At most
            // MaxSpecies - MinSpecies empty slots can be selected.
            public Herd[] Draw(Random rng)
            {
                int optional = Limits.MaxSpecies - Limits.MinSpecies;
                int n = Entries.Count;
                var chance = new int[n + optional];
                var pending = new List<int>(chance.Length);
                for (int i = 0; i < chance.Length; i++)
                {
                    chance[i] = i < n ? Entries[i].Chance :
                        emptyPercent / optional + (i - n < emptyPercent % optional ? 1 : 0);
                    if (chance[i] > 0 && chance[i] < 100) pending.Add(i);
                }

                int Take()
                {
                    int index = rng.Next(pending.Count);
                    int result = pending[index];
                    pending[index] = pending[^1];
                    pending.RemoveAt(pending.Count - 1);
                    return result;
                }

                while (pending.Count > 1)
                {
                    int a = Take(), b = Take();
                    int up = Math.Min(100 - chance[a], chance[b]);
                    int down = Math.Min(chance[a], 100 - chance[b]);
                    int delta = rng.Next(up + down) < down ? up : -down;
                    chance[a] += delta;
                    chance[b] -= delta;
                    if (chance[a] > 0 && chance[a] < 100) pending.Add(a);
                    if (chance[b] > 0 && chance[b] < 100) pending.Add(b);
                }

                var herds = new List<Herd>(Limits.MaxSpecies);
                for (int i = 0; i < n; i++)
                    if (chance[i] == 100)
                        herds.Add(new Herd { profileId = Entries[i].ProfileId, count = Limits.MinGroup, chance = Entries[i].Chance });
                var result = herds.ToArray();
                int extra = rng.Next(Limits.MinAnimals, Limits.MaxAnimals + 1) - result.Length * Limits.MinGroup;
                pending.Clear();
                for (int i = 0; i < result.Length; i++) pending.Add(i);
                while (extra-- > 0)
                {
                    int index = Take();
                    if (++result[index].count < Limits.MaxGroup) pending.Add(index);
                }
                return result;
            }

            public bool Matches(IEnumerable<string> models)
            {
                var counts = models.GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
                int total = counts.Values.Sum();
                return total >= Limits.MinAnimals && total <= Limits.MaxAnimals &&
                    counts.Count >= Limits.MinSpecies && counts.Count <= Limits.MaxSpecies &&
                    counts.All(p => p.Value >= Limits.MinGroup && p.Value <= Limits.MaxGroup &&
                        Entries.Any(e => e.Model == p.Key)) &&
                    Entries.All(e => e.Chance < 100 || counts.ContainsKey(e.Model));
            }
        }

        static readonly string[] Periods = { "봄 낮", "봄 밤", "여름 낮", "여름 밤", "가을 낮", "가을 밤", "겨울 낮", "겨울 밤" };
        readonly Dictionary<int, Window[]> periods = new();
        static HuntingGroundTable live;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void InvalidateCache() => live = null;

        public static HuntingGroundTable Load()
        {
            if (Application.isPlaying && live != null) return live;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (!asset) throw new InvalidDataException("Missing " + ResourcePath);
            var table = Parse(asset.text);
            if (Application.isPlaying) live = table;
            return table;
        }

        public Window For(int variant, long totalGameMinutes)
        {
            if (!periods.TryGetValue(variant & ~1, out var rows) || rows[0].Limits.Enabled != 1)
                throw new InvalidOperationException("아직 열리지 않은 사냥터입니다. " + (variant & ~1));
            return rows[NdsEncounterRules.SeasonIndex(totalGameMinutes) * 2 + (variant & 1)];
        }

        public static HuntingGroundTable Parse(string json)
        {
            var doc = JsonUtility.FromJson<Document>(json);
            if (doc?.Ground == null || doc.Encounter == null)
                throw new InvalidDataException("Ground, Encounter 시트를 확인해 주세요.");
            var groups = new Dictionary<int, List<EncounterRow>>();
            foreach (var g in doc.Ground)
            {
                if (g.GroundId < 0 || g.GroundId >= NdsEncounterRules.MapVariantCount || (g.GroundId & 1) != 0 ||
                    !groups.TryAdd(g.GroundId, new List<EncounterRow>()) || string.IsNullOrWhiteSpace(g.NameKo))
                    throw new InvalidDataException("Ground 사냥터 ID 또는 이름 오류 " + g.GroundId);
                if (g.Enabled != (HuntingShop.Ground(g.GroundId) != null ? 1 : 0))
                    throw new InvalidDataException(g.NameKo + "의 Enabled 값과 출시 대상 사냥터가 일치하지 않습니다.");
                if (g.MinSpecies < 1 || g.MaxSpecies < g.MinSpecies || g.MinGroup < 1 || g.MaxGroup < g.MinGroup ||
                    g.MinAnimals < 1 || g.MaxAnimals < g.MinAnimals || g.MaxAnimals > MaxPopulation ||
                    (long)g.MaxSpecies * g.MinGroup > g.MinAnimals || (long)g.MinSpecies * g.MaxGroup < g.MaxAnimals)
                    throw new InvalidDataException(g.NameKo + "의 종 수, 총 마릿수(1~64), 무리 크기를 확인해 주세요. " +
                        "최대 종 수 × 최소 무리 크기 ≤ 최소 마릿수, 최소 종 수 × 최대 무리 크기 ≥ 최대 마릿수여야 합니다.");
            }
            foreach (var shop in HuntingShop.Offers)
                if (shop.Ground && !groups.ContainsKey(shop.Variant))
                    throw new InvalidDataException("Ground 시트에 사냥터가 없습니다. " + shop.Variant);

            var species = HuntingSpeciesTable.Load();
            foreach (var row in doc.Encounter)
            {
                if (!groups.TryGetValue(row.GroundId, out var list) ||
                    !species.Profiles.TryGetValue(row.ProfileId, out var profile) || profile.VisualPrefabKey != row.Model ||
                    list.Any(e => e.Model == row.Model))
                    throw new InvalidDataException($"Encounter {row.GroundId} · {row.Model}의 사냥터, 프로필 번호 또는 중복 행을 확인해 주세요.");
                list.Add(row);
            }
            var result = new HuntingGroundTable();
            foreach (var g in doc.Ground)
            {
                var rows = groups[g.GroundId];
                if (rows.Any(r => r.GroundName != g.NameKo))
                    throw new InvalidDataException(g.NameKo + "의 사냥터 이름이 Encounter 시트와 일치하지 않습니다.");
                var windows = new Window[Periods.Length];
                for (int i = 0; i < windows.Length; i++) windows[i] = new Window(g, rows, i);
                result.periods.Add(g.GroundId, windows);
            }
            return result;
        }
    }
}
