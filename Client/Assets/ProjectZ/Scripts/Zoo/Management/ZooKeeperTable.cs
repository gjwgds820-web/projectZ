using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Random = System.Random;

namespace ProjectZ.MapEdit
{
    public sealed class ZooKeeperTable
    {
        [Serializable] public sealed class Document { public Row[] Keeper; }
        [Serializable] public sealed class Row { public string Id, Name, Gender, Grade, Specialty, Style; }

        readonly Dictionary<string, ZooKeeper> profiles = new(StringComparer.Ordinal);
        static ZooKeeperTable cached;
        public int Count => profiles.Count;
        public static void InvalidateCache() => cached = null;
        public static ZooKeeperTable Current
        {
            get
            {
                if (cached != null) return cached;
                var file = Resources.Load<TextAsset>("Tables/ZooKeepers");
                if (!file) throw new FileNotFoundException("Missing Tables/ZooKeepers");
                return cached = Parse(file.text);
            }
        }

        public static ZooKeeperTable Parse(string json)
        {
            var rows = JsonUtility.FromJson<Document>(json)?.Keeper;
            if (rows == null || rows.Length < 3) throw new InvalidDataException("ZooKeepers requires at least three keepers.");
            var table = new ZooKeeperTable();
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < rows.Length; ++i)
            {
                var row = rows[i];
                InvalidDataException Invalid(string column) => new InvalidDataException($"ZooKeepers 행 {i + 2}의 {column} 값이 잘못됐거나 중복됩니다.");
                if (row == null || string.IsNullOrWhiteSpace(row.Id) || row.Id != row.Id.Trim()) throw Invalid("Id");
                if (string.IsNullOrWhiteSpace(row.Name) || row.Name != row.Name.Trim() ||
                    row.Name.Length > 12 || !names.Add(row.Name)) throw Invalid("Name");
                if (!int.TryParse(row.Style, NumberStyles.None, CultureInfo.InvariantCulture, out int style) ||
                    style < 0 || style > 9999) throw Invalid("Style");
                var profile = new ZooKeeper
                {
                    rosterId = row.Id, name = row.Name, style = style,
                    female = row.Gender switch { "여" => true, "남" => false, _ => throw Invalid("Gender") },
                    grade = row.Grade switch { "신입" => 1, "숙련" => 2, "수석" => 3, _ => throw Invalid("Grade") },
                    specialty = row.Specialty switch
                    {
                        "초원" => HabitatEnvironment.Grassland,
                        "숲" => HabitatEnvironment.Forest,
                        "수변" => HabitatEnvironment.Waterside,
                        _ => throw Invalid("Specialty")
                    }
                };
                if (!table.profiles.TryAdd(row.Id, profile)) throw Invalid("Id");
            }
            return table;
        }

        // Save a copy so assigning a habitat or editing the workbook never changes another hire.
        public bool Matches(ZooKeeper person) => person != null && !string.IsNullOrEmpty(person.rosterId) &&
            profiles.TryGetValue(person.rosterId, out var row) && person.name == row.name &&
            person.female == row.female && person.style == row.style &&
            person.grade == row.grade && person.specialty == row.specialty;

        static void CopyProfile(ZooKeeper from, ZooKeeper to)
        {
            to.rosterId = from.rosterId;
            to.name = from.name;
            to.grade = from.grade;
            to.female = from.female;
            to.style = from.style;
            to.specialty = from.specialty;
        }

        internal void AssignLegacyProfiles(List<ZooKeeper> staff, Random random)
        {
            if (staff.Count == 0) return;
            var available = new List<ZooKeeper>(profiles.Values);
            foreach (var person in staff)
            {
                var options = available.FindAll(row => row.grade == person.grade);
                if (options.Count == 0) throw new InvalidDataException("Too few legacy keeper profiles for grade " + person.grade);
                var picked = options[random.Next(options.Count)];
                CopyProfile(picked, person);
                available.Remove(picked);
            }
        }

        public List<ZooKeeper> Draw(int level, Random random, List<ZooKeeper> staff, List<ZooKeeper> previous)
        {
            // Block names too: pre-table saves have names but no roster ID.
            var ids = new HashSet<string>();
            var names = new HashSet<string>();
            void Exclude(List<ZooKeeper> people)
            {
                foreach (var person in people)
                {
                    ids.Add(person.rosterId);
                    names.Add(person.name);
                }
            }
            Exclude(staff);
            Exclude(previous);
            var pool = new[] { new List<ZooKeeper>(), new List<ZooKeeper>(), new List<ZooKeeper>() };
            foreach (var row in profiles.Values)
                if (!ids.Contains(row.rosterId) && !names.Contains(row.name)) pool[row.grade - 1].Add(row);
            var result = new List<ZooKeeper>(3);
            for (int slot = 0; slot < 3; ++slot)
            {
                // A new row changes the selection within its grade, never the grade odds.
                int grade = ZooKeeper.GradeFor(level, random.Next(100));
                var options = pool[grade - 1];
                if (options.Count == 0)
                {
                    // Small custom rosters may run out of a grade. Use only the remaining grades.
                    int chief = pool[2].Count > 0 ? ZooKeeper.ChiefChance(level) : 0;
                    int skilled = pool[1].Count > 0 ? ZooKeeper.SkilledChance(level) : 0;
                    int junior = pool[0].Count > 0 ? 100 - ZooKeeper.ChiefChance(level) - ZooKeeper.SkilledChance(level) : 0;
                    if (chief + skilled + junior == 0) return null;
                    int roll = random.Next(chief + skilled + junior);
                    options = pool[roll < chief ? 2 : roll < chief + skilled ? 1 : 0];
                }
                int index = random.Next(options.Count);
                var candidate = new ZooKeeper();
                CopyProfile(options[index], candidate);
                options.RemoveAt(index);
                result.Add(candidate);
            }
            return result;
        }
    }
}
