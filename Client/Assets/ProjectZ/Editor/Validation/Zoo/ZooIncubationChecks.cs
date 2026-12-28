using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    static class ZooIncubationChecks
    {
        static void Check(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Incubation: " + detail);
        }

        static void CheckLegacyBays(ZooStore store, string path, JObject initial, long now)
        {
            // A legacy save serialized the default unit even before building an office.
            var old = (JObject)initial.DeepClone();
            old["version"] = 13;
            var devices = new JArray(new JObject { ["level"] = 1 });
            old["incubators"] = devices;
            File.WriteAllText(path, old.ToString());
            store.Load();
            Check(!store.Recovered && store.Data.OwnedIncubators == 0, "no free starter in legacy saves");
            devices.Add(new JObject { ["level"] = 2 });
            devices.Add(new JObject { ["level"] = 1 });
            File.WriteAllText(path, old.ToString());
            store.Load();
            Check(!store.Recovered && store.Data.StoredIncubators == 1 && store.Data.PlacedIncubators == 1 &&
                store.Data.IncubatorAt(1)?.level == 2 && store.Data.IncubatorAt(0) == null,
                "keep the other two paid machines and remove only the free default");
            for (int i = 0; i < 2; i++)
            {
                devices[i]["startedAt"] = now - 3600;
                devices[i]["egg"] = new JObject
                {
                    ["id"] = Guid.NewGuid().ToString("N"), ["speciesId"] = 27, ["rarity"] = (int)ZooRarity.Common
                };
            }
            File.WriteAllText(path, old.ToString());
            store.Load();
            Check(!store.Recovered && store.Data.PlacedIncubators == 2 && store.Data.StoredIncubators == 1 &&
                !store.PlaceIncubator(2) && store.Save(), "preserve active legacy eggs above capacity");
            store.Load();
            Check(!store.Recovered && store.HatchEgg(1, out _) && store.Data.IncubatorAt(1) == null &&
                store.Data.StoredIncubators == 2 && !store.PlaceIncubator(1) && store.HatchEgg(0, out _) &&
                store.StoreIncubator(0) && store.PlaceIncubatorFinished(2) && store.Data.IncubatorAt(2)?.level == 2,
                "collect existing eggs without expansion, store excess machine and preserve upgrade");
        }

        static void CheckLegacyClock(ZooStore store, string path, long now)
        {
            string current = File.ReadAllText(path);
            var legacy = JObject.Parse(current);
            legacy["version"] = 13;
            legacy["recruitmentDay"] = (now + 9 * 3600) / 86400;
            legacy["visits"]["playSeconds"] = 1200;
            var employee = legacy["keepers"][0];
            employee["shiftOrigin"] = now - 12 * 3600 - 600;
            employee["careFrom"] = now - 1200;
            // Of the last 20 old minutes only the first 10 were worked. The level-one
            // machine already had five minutes and a separate tap counter.
            foreach (var machine in legacy["incubators"])
            {
                machine["startedAt"] = now - 1500;
                machine["dutyAnchor"] = now - 1200;
                machine["parkAnchor"] = 0;
                machine["attendedSeconds"] = 300;
                machine["taps"] = 123;
            }
            File.WriteAllText(path, legacy.ToString());
            store.Load();
            var first = store.Data.IncubatorAt(0);
            Check(!store.Recovered && first != null && first.TimeProgress(now) == .25f &&
                first.Taps == 123 && first.RemainingSeconds(now) == 45 * ZooVisits.SecondsPerMinute &&
                !store.Data.NurseryKeeper.OnDuty(now) &&
                store.Data.NurseryKeeper.ShiftLeft(now) == (12 * 60 - 10) * ZooVisits.SecondsPerMinute &&
                store.NextRecruitDraw == 1, "legacy shift, incubation, tap count and recruitment quota");
            Check(store.Save(), "persist staff clock migration");
            store.Load();
            Check(!store.Recovered && store.Data.IncubatorAt(0).TimeProgress(now) == .25f,
                "incubation progress is migrated only once");
            File.WriteAllText(path, current);
            store.Load();
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            long now = 1900000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            var herd = new ZooHerd(store, species, map);
            var grass = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            FileStream Block() => File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            string[] suffixes = { "", ".tmp", ".bak", ".damaged" };
            Check(!suffixes.Any(s => File.Exists(path + s)), "requires an isolated test save");
            try
            {
                store.Load();
                Check(store.Data.OwnedIncubators == 0 && !store.BuyIncubator() && !store.PlaceIncubator(0) &&
                    !store.GrantTestEggs() && !store.UpgradeIncubator(0),
                    "park with no office");
                var data = store.Data;
                data.customPark = false;
                data.animals.Add(species.Starter());
                data.installed.Add(MapFacilityKind.StaffOffice);
                data.installed.Add(MapFacilityKind.Shelter);
                data.goldUnits = 0;
                Check(store.Save(), "initial snapshot");
                var old = JObject.Parse(File.ReadAllText(path));
                old.Remove("incubators");
                old.Remove("eggs");
                CheckLegacyBays(store, path, old, now);
                File.WriteAllText(path, old.ToString());
                store.Load();
                data = store.Data;
                Check(!store.Recovered && data.eggs.Count == 0 && data.OwnedIncubators == 0 &&
                    !store.PlaceIncubator(0) && data.IncubatorLimit == 1, "existing office starts empty");
                Check(!store.BuyIncubator() && !store.UpgradeIncubator(0), "insufficient gold");
                data.goldUnits = 7100 * 36000L;
                using (Block())
                    Check(!store.BuyIncubator() && !store.UpgradeIncubator(0) && !store.GrantTestEggs() &&
                        data.Gold == 7100 && data.OwnedIncubators == 0 &&
                        data.eggs.Count == 0, "failed purchase, upgrade and grant roll back");
                Check(data.NextIncubatorCost == 150 && store.BuyIncubator() && data.NextIncubatorCost == 300 &&
                    store.BuyIncubator() && data.NextIncubatorCost == 600 && store.BuyIncubator() &&
                    !store.BuyIncubator() && data.NextIncubatorCost == 0 && data.OwnedIncubators == 3 &&
                    data.Gold == 6050, "three machines per office, charged once at purchase");
                store.Load();
                data = store.Data;
                Check(!store.Recovered && data.PlacedIncubators == 0 && data.StoredIncubators == 3 &&
                    !store.PlaceIncubator(-1) && !store.PlaceIncubator(3) && !store.UpgradeIncubator(0) &&
                    store.GrantTestEggs() && !store.StartIncubation(1, data.eggs[0]) && !store.TapIncubator(0),
                    "purchased machines have no effect until placed");
                using (Block())
                    Check(!store.PlaceIncubator(2) && data.StoredIncubators == 3, "failed placement rolls back");
                Check(store.PlaceIncubatorFinished(2) && !store.PlaceIncubator(1) && !store.PlaceIncubator(2) &&
                    data.IncubatorAt(2) != null && data.IncubatorAt(0) == null && data.Gold == 6050,
                    "any empty bay at level one, no automatic placement, no second charge");
                using (Block())
                    Check(!store.StoreIncubator(2) && !store.UpgradeIncubator(2) && data.IncubatorAt(2)?.level == 1 &&
                        data.StoredIncubators == 2 && data.Gold == 6050, "failed recovery and upgrade roll back");
                Check(store.ExpandOfficeFinished(1) && data.IncubatorLimit == 1 && !store.PlaceIncubator(0) &&
                    store.ExpandOfficeFinished(2) && data.IncubatorLimit == 2 && !store.PlaceIncubator(2) &&
                    store.PlaceIncubatorFinished(0) && !store.PlaceIncubator(1) &&
                    store.ExpandOfficeFinished(3) && data.Bedrooms == 8 && data.IncubatorLimit == 2 && !store.PlaceIncubator(1) &&
                    store.ExpandOfficeFinished(4) && data.Bedrooms == 10 && !store.ExpandOffice(5) &&
                    store.SaveRoomLayout(10, OfficeFloor.InitialBedroom(10)) && data.BedroomReady(10) &&
                    data.IncubatorLimit == 3 && store.PlaceIncubatorFinished(1) && data.StoredIncubators == 0 &&
                    data.PlacedIncubators == 3 && data.Gold == 3050, "office expansion raises placement limit");
                Check(store.UpgradeIncubatorFinished(1) && store.UpgradeIncubatorFinished(2) && store.UpgradeIncubatorFinished(2) &&
                    !store.UpgradeIncubator(2) && !store.UpgradeIncubator(3) && data.Gold == 2450,
                    "independent upgrades and cap");
                Check(data.eggs.Count == 12 &&
                    data.eggs.Select(e => e.speciesId).Distinct().Count() == 12, "twelve distinct test eggs");
                var eggs = data.eggs.ToArray();
                string grassId = grass.Region.habitatId;
                Check(!store.StartIncubation(0, eggs[0]) && store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)) &&
                    store.OpenRecruitment(grassId, 0) && store.HireCandidate(data.applicants[0]), "hire before incubation");
                var attendant = data.keepers.Single();
                const int open = (ZooVisits.Closes - ZooVisits.Opens) * ZooVisits.SecondsPerMinute;
                const int halfHour = 30 * ZooVisits.SecondsPerMinute;
                const int night = ZooVisits.SecondsPerDay - open;
                data.visits.AdvanceClock(open);
                using (Block())
                    Check(!store.StartIncubation(1, eggs[1], attendant) && !data.IncubatorAt(1).Occupied &&
                        data.NurseryKeeper == null && data.KeeperFor(grassId) == attendant &&
                        data.eggs.SequenceEqual(eggs), "failed start preserves inventory order");
                for (int i = 0; i < 3; ++i)
                {
                    Check(store.StartIncubation(i, eggs[i], attendant) && !store.StartIncubation(i, eggs[3]) &&
                        !store.UpgradeIncubator(i) && !store.StoreIncubator(i) && !store.HatchEgg(i, out _),
                        "occupied and early claim");
                    Check(data.IncubatorAt(i).RemainingSeconds(now) == (60 - i * 15) * ZooVisits.SecondsPerMinute &&
                        data.IncubatorAt(i).RemainingTaps(now) == 10000 - i * 2500, "level targets");
                }
                Check(data.eggs.Count == 9 && !store.StartIncubation(-1, eggs[3]) && !store.TapIncubator(3),
                    "three distinct eggs removed");
                Check(data.NurseryKeeper == attendant && data.KeeperFor(grassId) == null &&
                    !store.AssignKeeper(attendant, grassId) && !store.DismissEmployee(attendant),
                    "one exclusive attendant for all eggs");
                CheckLegacyClock(store, path, now);
                data = store.Data;
                attendant = data.NurseryKeeper;
                now += night;
                data.visits.AdvanceClock(night);
                Check(data.visits.OpenNow && !data.HasDaylightShift(attendant, now) &&
                    data.IncubatorAt(2).RemainingSeconds(now) == halfHour &&
                    store.SendOnLeave(attendant), "overnight time excluded");
                now += ZooKeeper.LeaveSeconds;
                data.visits.AdvanceClock(ZooKeeper.LeaveSeconds);
                Check(data.HasDaylightShift(attendant, now) && data.IncubatorAt(2).RemainingSeconds(now) == halfHour,
                    "daytime leave resets a night-only shift without granting incubation time");
                Check(store.SaveRoomLayout(2, OfficeFloor.InitialBedroom(2)) &&
                    store.OpenRecruitment(ZooStore.StandbyPosting, store.NextRecruitDraw) &&
                    store.HireCandidate(data.applicants[0]), "hire a backup keeper");
                var backup = data.keepers.Last();
                using (Block())
                    Check(!store.ChangeNurseryKeeper(backup) && data.NurseryKeeper == attendant &&
                        !backup.Assigned, "failed handover keeps the same keeper");
                Check(store.ChangeNurseryKeeper(backup) && data.NurseryKeeper == backup &&
                    data.KeeperFor(grassId) == attendant && store.ChangeNurseryKeeper(attendant) &&
                    data.NurseryKeeper == attendant && !backup.Assigned && data.KeeperFor(grassId) == null,
                    "shared attendant handovers restore vacant assignments");
                // A blocked writer proves rapid individual taps do not each write a park snapshot.
                using (Block())
                {
                    for (int i = 0; i < 49; i++) Check(store.TapIncubator(0), "batched taps");
                    Check(!store.TapIncubator(0) && !store.FlushIncubatorTaps() &&
                        data.IncubatorAt(0).Taps == 49, "checkpoint failure preserves prior taps");
                }
                Check(store.TapIncubator(0) && store.TapIncubator(1) && store.FlushIncubatorTaps(), "checkpoint and flush");
                now += halfHour - 1;
                data.visits.AdvanceClock(halfHour - 1);
                Check(store.Save(), "persist attended daytime");
                store.Load();
                data = store.Data;
                var first = data.IncubatorAt(0);
                Check(!store.Recovered && first.Taps == 50 && data.IncubatorAt(1).Taps == 1 &&
                    data.IncubatorAt(2).RemainingSeconds(now) == 1 && first.Egg.id == eggs[0].id,
                    "offline progress and tap counts survive a reload");
                // Jump to just before the last tap without writing 199 more full test saves.
                JsonUtility.FromJsonOverwrite("{\"taps\":9999}", first);
                Check(!first.Ready(now) && first.RemainingSeconds(now) == halfHour + 1 &&
                    first.RemainingTaps(now) == 1, "time and taps never add together");
                using (Block())
                    Check(!store.TapIncubator(0) && first.Taps == 9999, "last tap requires a durable save");
                Check(store.TapIncubator(0) && first.Ready(now) && !store.TapIncubator(0), "tap finish");
                ++now;
                data.visits.AdvanceClock(1);
                Check(store.Save(), "persist completed timer");
                store.Load();
                data = store.Data;
                Check(!store.Recovered && data.IncubatorAt(0).Ready(now) && data.IncubatorAt(2).Ready(now) &&
                    !data.IncubatorAt(1).Ready(now) && !store.TapIncubator(2), "elapsed-time finish");
                using (Block())
                    Check(!store.HatchEgg(0, out _) && data.animals.Count == 1 && data.IncubatorAt(0).Ready(now),
                        "no lost egg on failed claim");
                Check(store.HatchEgg(0, out var chick) && !store.HatchEgg(0, out _) &&
                    !store.StartIncubation(0, data.IncubatorAt(1).Egg) && chick.Hatched && !chick.IsCatch &&
                    !chick.firstCatch && chick.pending && chick.id == eggs[0].id && chick.rarity == eggs[0].rarity,
                    "claim exactly once into arrivals");
                Check(chick.hatchedAt == now && chick.GrowthScale(now) == ZooAnimal.HatchlingScale &&
                    chick.Growth(now + ZooVisits.SecondsPerDay / 2) == .5f && chick.GrowthScale(now + ZooVisits.SecondsPerDay) == 1f &&
                    chick.GrowthScale(now + ZooVisits.SecondsPerDay + 1) == 1f, "hatchlings grow in one game day");
                Check(herd.Place(chick, grass, herd.Suggest(chick, grass)) == ZooHerd.Reject.None &&
                    !chick.pending && chick.Exhibited, "place a hatchling");
                Check(store.HatchEgg(2, out var shelter) && data.IncubatorAt(2).level == 3 &&
                    store.Admit(shelter, 5) && shelter.Sheltered && !shelter.pending, "admit a hatchling");
                using (Block())
                    Check(!store.TestHatch(2) && !data.IncubatorAt(1).Ready(now), "failed cheat restores taps");
                Check(!store.TestHatch(1) && store.TestHatch(2) && data.IncubatorAt(1).Ready(now) &&
                    !store.TestHatch(0), "test completion targets numbered occupied bay only");
                Check(store.HatchEgg(1, out var sale) && data.NurseryKeeper == null && data.KeeperFor(grassId) != null &&
                    store.Adopt(store.Offer(sale), true) == ZooAdoptionResult.Completed &&
                    !data.departures.Single().IsCatch, "adopt a hatchling");
                store.Load();
                data = store.Data;
                Check(!store.Recovered && data.animals.Single(a => a.id == chick.id).Female == chick.Female &&
                    data.animals.Single(a => a.id == chick.id).hatchedAt == chick.hatchedAt &&
                    data.animals.Single(a => a.id == shelter.id).Sheltered &&
                    data.RecordFor(chick.speciesId).caught == 0 && data.RecordFor(sale.speciesId).adopted == 1,
                    "persist ownership and keep wild records separate");
                var hunt = new HuntingCaptureArchive.Hunt { id = "after-hatch", endedUtc = "2030-01-01T00:00:00Z", animals = new() };
                foreach (var a in new[] { chick, shelter, sale })
                    hunt.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{a.speciesId:D3}" });
                var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new() { hunt } };
                Check(store.Import(archive, out _) && store.Import(archive, out _) &&
                    data.animals.Count(a => a.firstCatch) == 3, "first wild catch still awarded once");
                for (int i = 0; i < 4; ++i) Check(store.GrantTestEggs(), "repeat test grant");
                Check(!store.GrantTestEggs() && data.eggs.Count == 57, "no partial grant beyond development inventory cap");
                Check(store.Save(), "seed recovery");
                var corrupt = JObject.Parse(File.ReadAllText(path));
                corrupt["eggs"][0]["id"] = chick.id;
                File.WriteAllText(path, corrupt.ToString());
                store.Load();
                Check(store.Recovered && store.Data.eggs.All(e => e.id != chick.id),
                    "reject any egg already claimed as a resident");
                Debug.Log("ZL_INCUBATION PASS | inventory, 1-3 bays, office level, recovery, legacy eggs, time OR taps, reload and claims");
            }
            finally
            {
                foreach (var suffix in suffixes) File.Delete(path + suffix);
            }
        }
    }
}
