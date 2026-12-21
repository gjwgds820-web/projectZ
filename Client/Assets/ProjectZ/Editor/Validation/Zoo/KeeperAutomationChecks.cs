using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    static class KeeperAutomationChecks
    {
        static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Keeper automation: " + test);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            ZooAwayChecks.Run(map, species, path + ".away");
            const long origin = 1900000000, shift = 43200, day = 2 * shift;
            long now = origin;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            string id = grass.Region.habitatId;
            void Clear()
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" })
                    File.Delete(path + suffix);
            }
            ZooAnimal AddResident()
            {
                var rabbit = species.Starter();
                store.Data.animals.Add(rabbit);
                Check(herd.Place(rabbit, grass, herd.Suggest(rabbit, grass)) == ZooHerd.Reject.None, "place rabbit");
                return rabbit;
            }
            ZooAnimal Seed()
            {
                Clear();
                now = origin;
                store.Load();
                store.Data.customPark = false;
                store.Data.installed.Add(MapFacilityKind.StaffOffice);
                store.Data.goldUnits = 500 * 36000L;
                return AddResident();
            }
            ZooAnimal Start(int grade, HabitatEnvironment specialty = HabitatEnvironment.Forest)
            {
                var rabbit = Seed();
                Check(store.OpenRecruitment(id, 0), "first recruitment");
                var candidate = store.Data.applicants[1];
                candidate.grade = grade;
                candidate.specialty = specialty;
                Check(store.HireCandidate(candidate) && store.Data.Gold == 500, "first hire is free");
                return rabbit;
            }
            FileStream Block() => File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            bool Tick(int expected) => store.AutoCare(out int affected) && affected == expected;

            try
            {
                TestRoster();
                Seed();
                TestRecruitment(store, id, Block, ref now);

                foreach (string art in new[] { "Room", "Bed", "Desk", "Sofa", "Plants" })
                    Check(Resources.Load<Texture2D>("StaffRoom/" + art), "room art " + art);
                var member = Start(2, HabitatEnvironment.Grassland);
                var team = store.Data;
                using (Block())
                    Check(!store.SetFurniture(StaffFurniture.Bed, true) && team.Gold == 500 &&
                        !team.OwnsFurniture(StaffFurniture.Bed) && team.keepers.Single().cycleStart == 0, "furniture rollback");
                Check(store.SetFurniture(StaffFurniture.Bed, true) && !store.SetFurniture(StaffFurniture.Bed, true) &&
                    team.RestSeconds == shift - 300 && team.Gold == 475, "first purchase and five-minute rest bonus");
                Check(store.SetFurniture(StaffFurniture.Bed, false) && team.RestSeconds == shift &&
                    store.SetFurniture(StaffFurniture.Bed, true) && team.Gold == 475, "restored from storage at no cost");
                Check(store.SetFurniture(StaffFurniture.Sofa, true) && store.SetFurniture(StaffFurniture.Desk, true) &&
                    store.SetFurniture(StaffFurniture.Plants, true) && team.RestSeconds == shift - 480 &&
                    team.CareMinutesSaved == 3 && team.Gold == 400, "all four furniture bonuses");
                now += 9 * 60 - 1;
                Check(Tick(0) && member.affection == 0, "accelerated care respects cooldown");
                now++;
                Check(Tick(1) && member.affection == 1, "accelerated care");
                now = origin + day - 481;
                store.Load();
                Check(!store.Recovered && store.Data.staffPlaced == 15 && store.Data.Gold == 400 &&
                    !store.Data.OnDuty(id, now) && Tick(1), "offline reduced rest");
                ++now;
                Check(store.Data.OnDuty(id, now) && Tick(1) && Tick(0), "work resumes after shorter rest");
                Check(store.SetFurniture(StaffFurniture.Bed, false) && store.Data.OnDuty(id, now),
                    "putting the bed away preserves elapsed shifts");
                Debug.Log("ZL_STAFF_ROOM PASS | room layers, rollback, storage, stacked effects, offline care and rest");

                foreach (int grade in new[] { 1, 2, 3 })
                {
                    var resident = Start(grade, HabitatEnvironment.Grassland);
                    int period = grade == 1 ? 960 : grade == 2 ? 720 : 480;
                    now += period - 1;
                    Check(Tick(0) && !resident.fed && resident.affection == 0, "specialist must wait for first round");
                    ++now;
                    Check(Tick(1) && !resident.petted && resident.fed == (grade == 1) &&
                        resident.affection == (grade == 1 ? 0 : 1), $"specialist round for grade {grade}");
                    if (grade == 1) continue;
                    Check(resident.CareRemaining(now) == (grade == 3 ? 480 : 600), "specialist cooldown");
                    now += period * 3;
                    store.Load();
                    Check(!store.Recovered && Tick(1) && store.Data.animals.Single().affection == 4 &&
                        Tick(0), $"offline specialist interval for grade {grade}");
                }

                var first = Start(1);
                var junior = store.Data.keepers.Single();
                Check(junior.grade == 1 && Tick(0), "new assignment has a manual care window");
                now += 1199;
                Check(Tick(0) && !first.fed, "junior waits 20 minutes");
                now++;
                long settled = store.Data.settledAt;
                using (Block())
                    Check(!store.AutoCare(out int changed) && changed == 0 && !first.fed && first.autoCareFrom == origin &&
                        store.Data.settledAt == settled, "automatic save rollback");
                Check(Tick(1) && first.fed && !first.petted && first.affection == 0 && Tick(0),
                    "one meal, no automatic pet or duplicate");
                Check(store.Tend(first, false) && first.affection == 1 && first.CareRemaining(now) == 600,
                    "manual pet completes the junior meal");
                now += 600;
                Check(store.Tend(first, false) && first.petted, "manual pet before meal");
                now += 1200;
                Check(Tick(1) && first.affection == 2 && first.CareRemaining(now) == 600, "finish a partial care cycle");
                Check(store.AssignKeeper(junior, ""), "unassign");
                now += 2 * day;
                Check(Tick(0) && store.AssignKeeper(junior, id) && Tick(0) && first.affection == 2 && !first.fed &&
                    junior.shiftOrigin == origin, "reassignment never backdates care or restarts the shift");

                Check(store.OpenRecruitment(id, 0), "next day replacement");
                var skilled = store.Data.applicants[2];
                skilled.grade = 2;
                skilled.specialty = HabitatEnvironment.Forest;
                Check(store.HireCandidate(skilled) && store.Data.KeeperFor(id) == skilled &&
                    skilled.shiftOrigin == origin && skilled.careFrom == now && junior.grade == 1 &&
                    !store.AssignKeeper(junior, ""), "new employee inherits shift and starts a fresh care window");
                now += 899;
                Check(Tick(0), "skilled waits 15 minutes");
                now++;
                Check(Tick(1) && first.affection == 3 && !first.fed && !first.petted, "skilled handles both actions");

                first = Start(2);
                now = origin + shift;
                Check(Tick(1) && first.affection == 47 && first.CareRemaining(now) == 0, "exclude exact rest boundary");
                now = origin + day - 1;
                Check(Tick(0), "no work during rest");
                now++;
                Check(Tick(1) && first.affection == 48, "resume once at next shift, no missing-shift burst");
                var second = AddResident();
                now += 899;
                Check(Tick(0) && second.affection == 0, "late arrival receives no previous rounds");
                now++;
                using (Block())
                    Check(!store.AutoCare(out _) && first.affection == 48 && second.affection == 0, "both residents rolled back");
                Check(Tick(2) && first.affection == 49 && second.affection == 1, "independent care in one habitat");
                now += 3 * day;
                store.Load();
                Check(!store.Recovered && store.AutoCare(out _) &&
                    store.Data.animals.All(a => a.affection == 100 && a.CareRemaining(now) == 600), "offline shifts cap at 100");
                store.Load();
                Check(Tick(0), "reloading without time passing cannot repeat care");

                first = Start(2);
                now = origin + shift;
                Check(store.OpenRecruitment(id, 1), "recruit a chief on the same day");
                var chief = store.Data.applicants[0];
                chief.grade = 3;
                chief.specialty = HabitatEnvironment.Forest;
                Check(store.HireCandidate(chief) && !chief.OnDuty(now) && !store.HireCandidate(chief) &&
                    Tick(0), "preserve shift during replacement and reject duplicate hire");
                now += 600;
                Check(Tick(1) && first.affection == 1 && !chief.OnDuty(now), "chief relief covers rest");
                now += 3 * 600;
                Check(Tick(1) && first.affection == 4 && Tick(0), "every ten minutes while resting");

                chief.careFrom = first.autoCareFrom = 0;
                Check(store.Save(), "old shift without an automation timestamp");
                now += 30 * day;
                store.Load();
                Check(store.AutoCare(out _) && store.Data.animals.Single().affection == 4 && store.Data.keepers.Single().careFrom == now,
                    "do not award care from before the feature existed");
                now += 600;
                Check(Tick(1) && store.Data.animals.Single().affection == 5, "new schedule survives migration");
                Debug.Log("ZL_AUTOCARE PASS | intervals, offline shifts, recruitment, cooldowns, rollback and migration");
            }
            finally { Clear(); }
        }

        static void TestRoster()
        {
            var table = ZooKeeperTableEditor.SyncJson();
            var random = new System.Random(904);
            var all = new HashSet<string>();
            var staff = new List<ZooKeeper>();
            var last = new List<ZooKeeper>();
            int i = 0;
            for (; i < 1200 || (all.Count < table.Count && i < 10000); ++i)
            {
                int level = i % 9 + 1;
                var next = table.Draw(level, random, staff, last);
                Check(next != null && next.Count == 3 && next.All(table.Matches) &&
                    next.Select(k => k.rosterId).Distinct().Count() == 3, "three independent roster copies");
                Check(!next.Any(n => last.Concat(staff).Any(k => k.rosterId == n.rosterId || k.name == n.name)),
                    "skip employees and previous applicants");
                foreach (var person in next) all.Add(person.rosterId);
                if (staff.Count < 9) staff.Add(next[1]);
                if (i % 20 == 19) staff.Clear();
                last = next;
            }
            Check(all.Count == table.Count, "all keeper profiles reachable");
            var personCopy = last[0];
            string original = personCopy.name;
            personCopy.name = "수정";
            Check(!table.Matches(personCopy), "a saved candidate cannot edit the roster");
            personCopy.name = original;
            Check(table.Matches(personCopy), "original profile remains available");

            var file = Resources.Load<TextAsset>("Tables/ZooKeepers");
            var rows = JsonUtility.FromJson<ZooKeeperTable.Document>(file.text);
            var lastRow = rows.Keeper[rows.Keeper.Length - 1];
            void ExpectInvalid(string detail)
            {
                try { ZooKeeperTable.Parse(JsonUtility.ToJson(rows)); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("Invalid roster accepted: " + detail);
            }
            string id = lastRow.Id;
            lastRow.Id = rows.Keeper[0].Id;
            ExpectInvalid("duplicate id");
            lastRow.Id = id;
            lastRow.Grade = "unknown";
            ExpectInvalid("bad grade");
            Debug.Log($"ZL_ROSTER PASS | {all.Count} profiles, {i} searches, stable identities and no overlaps");
        }

        static void TestRecruitment(ZooStore store, string id, Func<FileStream> block, ref long now)
        {
            var data = store.Data;
            using (block())
                Check(!store.OpenRecruitment(id, 0) && store.NextRecruitDraw == 0 && data.applicants.Count == 0,
                    "failed first draw leaves free draw available");
            Check(store.OpenRecruitment(id, 0) && store.NextRecruitDraw == 1 && data.Gold == 500 &&
                data.applicants.Count == 3 && data.applicants.All(ZooKeeperTable.Current.Matches) &&
                data.applicants.Select(p => p.name).Distinct().Count() == 3 &&
                data.applicants.All(p => !string.IsNullOrWhiteSpace(p.name) && p.grade >= 1 && p.grade <= 3 &&
                    p.style >= 0 && p.style < 10000 && Enum.IsDefined(typeof(HabitatEnvironment), p.specialty)),
                "three distinct random people with valid grades, appearances and specialties");
            var batch = data.applicants;
            var profiles = batch.Select(p => JsonUtility.ToJson(p)).ToArray();
            store.Load();
            data = store.Data;
            Check(!store.Recovered && profiles.SequenceEqual(data.applicants.Select(p => JsonUtility.ToJson(p))) &&
                data.recruitmentPen == id && store.NextRecruitDraw == 1 && !store.OpenRecruitment(id, 1) &&
                !store.HireCandidate(batch[0]) && !store.CloseRecruitment(batch),
                "restoring candidates keeps the exact offer and rejects stale requests");
            batch = data.applicants;
            Check(!store.RefreshRecruitment(batch) && data.applicants == batch && data.diamonds == 0,
                "refresh needs diamonds");
            data.diamonds = 50;
            using (block())
                Check(!store.RefreshRecruitment(batch) && data.applicants == batch && data.diamonds == 50 &&
                    !store.CloseRecruitment(batch) && data.applicants == batch && data.recruitmentPen == id &&
                    !store.HireCandidate(batch[1]) && data.keepers.Count == 0 && data.applicants == batch &&
                    profiles.SequenceEqual(batch.Select(p => JsonUtility.ToJson(p))),
                    "failed refresh, dismissal and hire restore the original candidates");
            Check(store.RefreshRecruitment(batch) && data.diamonds == 0 && store.NextRecruitDraw == 1 &&
                data.applicants.Count == 3 && data.applicants.All(ZooKeeperTable.Current.Matches) &&
                !data.applicants.Select(p => p.name).Intersect(batch.Select(p => p.name)).Any() &&
                !store.HireCandidate(batch[0]), "refresh replaces the three candidates but not the draw count");
            var chosen = data.applicants[1];
            chosen.grade = 3;
            Check(store.HireCandidate(chosen) && data.KeeperFor(id) == chosen && !store.HireCandidate(chosen) &&
                data.Gold == 500 && data.applicants.Count == 0, "the selected person joins once without a second charge");
            Check(store.OpenRecruitment(id, 1) && data.Gold == 440 && data.applicants.All(p => p.name != chosen.name) &&
                !store.AssignKeeper(chosen, ""), "one paid replacement draw locks the incumbent until resolved");
            var lower = data.applicants[0];
            lower.grade = 1;
            using (block())
                Check(!store.HireCandidate(lower) && data.KeeperFor(id) == chosen && lower.shiftOrigin == 0 &&
                    data.applicants.Contains(lower) && data.Gold == 440, "failed replacement leaves both people intact");
            Check(store.HireCandidate(lower) && data.keepers.Single() == lower && chosen.grade == 3 &&
                lower.grade == 1 && lower.shiftOrigin == chosen.shiftOrigin, "explicit selection may replace a higher grade");
            Check(!store.OpenRecruitment(id, 2) && data.diamonds == 0 && store.NextRecruitDraw == 2,
                "insufficient diamonds cannot consume a draw");
            data.diamonds = 200;
            using (block())
                Check(!store.OpenRecruitment(id, 2) && data.diamonds == 200 && store.NextRecruitDraw == 2,
                    "failed paid draw restores diamonds");
            Check(store.OpenRecruitment(id, 2) && data.diamonds == 150 &&
                store.CloseRecruitment(data.applicants) && data.applicants.Count == 0 &&
                data.KeeperFor(id) == lower && store.NextRecruitDraw == 3, "dismissal preserves employee and draw cost");
            Check(store.OpenRecruitment(id, 3) && data.diamonds == 100 && store.NextRecruitDraw == 4,
                "fourth draw costs fifty diamonds");
            batch = data.applicants;
            Check(store.RefreshRecruitment(batch) && data.diamonds == 50 && !store.RefreshRecruitment(batch) &&
                store.CloseRecruitment(data.applicants) && store.NextRecruitDraw == 4,
                "last draw also supports refresh, only once per submitted list");
            store.Load();
            data = store.Data;
            long midnight = new DateTimeOffset(2030, 3, 19, 0, 0, 0, TimeSpan.FromHours(9)).ToUnixTimeSeconds();
            now = midnight - 1;
            Check(!store.Recovered && store.NextRecruitDraw == 4 && !store.OpenRecruitment(id, 4) &&
                !store.OpenRecruitment(id, 0) && data.diamonds == 50 && data.Gold == 440,
                "daily cap persists through 23:59:59 Korea time");
            now = midnight;
            Check(store.NextRecruitDraw == 0 && !store.OpenRecruitment(id, 3) && store.OpenRecruitment(id, 0) &&
                data.diamonds == 50 && data.Gold == 440 && store.NextRecruitDraw == 1,
                "Korean midnight restores free draw and rejects yesterday's quote");
            Debug.Log("ZL_RECRUIT PASS | three candidates, explicit hire, refresh, dismissal, currency, KST reset and rollback");
        }
    }
}
