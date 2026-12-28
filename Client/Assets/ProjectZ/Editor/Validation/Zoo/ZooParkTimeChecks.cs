using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    static class ZooParkTimeChecks
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Park time: " + detail);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            long wall = 1900000000;
            // Supply only a device time. Use the exact live simulation clock.
            var store = new ZooStore(path, species, map.GetHabitats(), wallClock: () => wall);
            store.Load();
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            var zoo = store.Data;
            zoo.customPark = false;
            var resident = species.Starter();
            zoo.animals.Add(resident);
            Check(herd.Place(resident, pen, herd.Suggest(resident, pen)) == ZooHerd.Reject.None, "place resident");
            zoo.parkOpened = true;
            long start = store.Now;
            wall += 10000;
            Check(store.Now == start && resident.Fullness(store.Now) == 100, "paused park ignores a device-clock jump");
            zoo.visits.AdvanceClock(ZooVisits.SecondsPerHour - .25);
            Check(resident.Fullness(store.Now) == 100, "fractional hour is not billed early");
            zoo.visits.AdvanceClock(.25);
            Check(store.Now == start + 300 && resident.Fullness(store.Now) == 99 && store.Save(),
                "one game hour costs one point");
            wall += 8 * 3600;
            store.Load();
            Check(!store.Recovered && store.SettleAbsence(_ => false, _ => false, out var away) &&
                away.seconds == 4 * ZooVisits.SecondsPerDay &&
                store.Data.animals.Single().Fullness(store.Now) == 3 && store.Data.visits.DayNumber == 5,
                "four offline park days and no keeper");
            long resumed = store.Now;
            store.Load();
            Check(store.SettleAbsence(_ => false, _ => false, out var duplicate) && duplicate.seconds == 0 &&
                store.Now == resumed, "one offline interval per save");
            Check(store.TestSkip(3 * ZooVisits.SecondsPerHour, _ => false, _ => false, out _) &&
                store.Now == resumed + 900 && store.Data.animals.Single().Fullness(store.Now) == 0,
                "skip hours use the same hunger clock");
            store.Load();
            Check(store.SettleAbsence(_ => false, _ => false, out var afterSkip) && afterSkip.seconds == 0 &&
                store.Now == resumed + 900, "test skip cannot count twice after a restart");

            // Write a v13 snapshot as it would have been stored before game-time timers.
            zoo = store.Data;
            resident = zoo.animals.Single();
            zoo.version = 13;
            zoo.savedWallTime = zoo.testClockOffset = 0;
            wall = zoo.onlineThrough = zoo.settledAt;
            resident.needs.fullnessAt = wall - 120;
            resident.needs.foodSeconds = 62 * 120;
            resident.lastSnackAt = wall - 15 * 60;
            resident.careUntil = wall + 300;
            zoo.work = new ZooWork { kind = ZooWorkKind.PortUpgrade, start = wall - 60, finish = wall + 60 };
            File.WriteAllText(path, JsonUtility.ToJson(zoo));
            for (int i = 0; i < 2; ++i)
            {
                store.Load();
                zoo = store.Data;
                resident = zoo.animals.Single();
                Check(!store.Recovered && store.SettleAbsence(_ => false, _ => false, out _) &&
                    zoo.version == ZooState.CurrentVersion && resident.Fullness(store.Now) == 61 &&
                    resident.CareRemaining(store.Now) == 5 * ZooVisits.SecondsPerMinute &&
                    resident.BondRemaining(ZooBondAction.Snack, store.Now) == 15 * ZooVisits.SecondsPerMinute &&
                    zoo.WorkRemaining(store.Now) == ZooVisits.SecondsPerMinute, "preserve v13 progress exactly once");
            }
            Debug.Log("ZL_GAME_TIME PASS | pause, hourly hunger, 8h absence, skip, reload, legacy nutrition and timers");
        }
    }
}
