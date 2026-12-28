using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    static class ZooPayrollChecks
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Zoo payroll: " + detail);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            const int day = ZooVisits.SecondsPerDay;
            const int minute = ZooVisits.SecondsPerMinute;
            const long unit = 36000;
            long now = 1900000000;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            string id = pen.Region.habitatId;
            FileStream Block() => File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            // Disconnect guest routes so the only movement in the wallet is payroll.
            bool Settle(out ZooAwayReceipt report) => store.SettleAbsence(_ => false, _ => false, out report);
            string[] suffixes = { "", ".tmp", ".bak", ".damaged" };
            Check(!suffixes.Any(s => File.Exists(path + s)), "requires an isolated save");
            try
            {
                store.Load();
                var park = store.Data;
                park.customPark = false;
                var animal = species.Starter();
                park.animals.Add(animal);
                Check(herd.Place(animal, pen, herd.Suggest(animal, pen)) == ZooHerd.Reject.None, "place resident");
                park.parkOpened = true;
                park.installed.Add(MapFacilityKind.StaffOffice);
                park.feedStock[0] = ZooStore.MaxKeeperFeed;
                park.visits.AdvanceClock(day - 1);
                Check(store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)) &&
                    store.SaveRoomLayout(2, OfficeFloor.InitialBedroom(2)) &&
                    store.OpenRecruitment(id, 0), "prepare staff at 08:59");
                var chief = park.applicants[0];
                chief.grade = 3;
                int high = chief.DailyWage;
                park.goldUnits = high * unit - 1;
                Check(high > 0 && !store.HireCandidate(chief) && park.applicants.Contains(chief) &&
                    park.keepers.Count == 0 && park.goldUnits == high * unit - 1, "cannot hire on credit");
                park.goldUnits += 2;
                using (Block())
                    Check(!store.HireCandidate(chief) && park.goldUnits == high * unit + 1 &&
                        park.keepers.Count == 0 && park.applicants.Contains(chief), "hire rollback");
                Check(store.HireCandidate(chief) && park.goldUnits == 1 && !chief.Unpaid, "first day's wage on hire");
                park.goldUnits += ZooStore.RecruitGold * unit;
                Check(store.OpenRecruitment(ZooStore.JanitorPosting, 1) && park.goldUnits == 1, "separate draw fee");
                var cleaner = park.applicants[0];
                cleaner.grade = 1;
                int low = cleaner.DailyWage;
                int middle = new ZooKeeper { grade = 2 }.DailyWage;
                Check(low > 0 && low < middle && middle < high, "grade based wages");
                park.goldUnits += 2 * low * unit;
                Check(store.HireCandidate(cleaner) && cleaner.IsJanitor && park.goldUnits == low * unit + 1,
                    "first day's wage for the cleaner");

                park.visits.AdvanceClock(1);
                Check(store.SettleWages() && park.goldUnits == low * unit + 1 && !chief.Unpaid && !cleaner.Unpaid,
                    "09:00 never charges the hiring date twice");
                park.visits.AdvanceClock(day - 1);
                Check(store.SettleWages() && park.goldUnits == low * unit + 1, "no midnight charge");
                park.visits.AdvanceClock(1);
                string snapshot = JsonUtility.ToJson(park);
                using (Block())
                    Check(!store.SettleWages() && JsonUtility.ToJson(park) == snapshot, "payroll rollback");
                Check(store.SettleWages() && store.SettleWages() && park.goldUnits == 1 &&
                    chief.Unpaid && chief.wageDue == high && !chief.OnDuty(now) && !chief.HasRelief &&
                    park.ActiveJanitors(now) == 1 && !store.PayWage(chief), "only the unpaid employee stops");
                now += 30 * minute;
                Check(store.AutoCare(out int served) && served == 0 && park.feedStock[0] == ZooStore.MaxKeeperFeed,
                    "no relief care during suspension");
                park.visits.AdvanceClock(day);
                Check(store.SettleWages() && cleaner.Unpaid && park.ActiveJanitors(now) == 0 &&
                    chief.wageDue == high && cleaner.wageDue == low, "no extra debt while suspended");
                store.Load();
                Check(!store.Recovered && Settle(out var reload) && reload.wages == 0, "reload unpaid wages");
                park = store.Data;
                Check(!store.PayWage(chief), "reject stale reference");
                chief = park.KeeperFor(id);
                cleaner = park.keepers.Single(k => k.IsJanitor);
                int daily = high + low;
                park.goldUnits = daily * unit + 1;
                Check(!store.DismissEmployee(chief) && !store.CanRecruit(chief) &&
                    !store.DismissEmployee(cleaner), "cannot erase unpaid wages by dismissal or replacement");
                snapshot = JsonUtility.ToJson(park);
                using (Block())
                    Check(!store.PayWage(chief) && JsonUtility.ToJson(park) == snapshot, "manual payment rollback");
                Check(store.PayWage(chief) && !store.PayWage(chief) && chief.OnDuty(now) && chief.HasRelief &&
                    !chief.Unpaid && cleaner.Unpaid && park.goldUnits == low * unit + 1 &&
                    store.AutoCare(out served) && served == 0, "resume without retroactive work");
                Check(store.PayWage(cleaner) && park.ActiveJanitors(now) == 1 && store.SettleWages() &&
                    park.goldUnits == 1, "separate payments cannot double debit");
                now += 20 * minute;
                Check(store.AutoCare(out served) && served == 1, "regular care resumes");

                park.goldUnits = 4 * daily * unit + 1;
                // Zero is the value read for dates missing from pre-payroll saves.
                foreach (var employee in park.keepers) employee.wageDay = 0;
                Check(store.BeginAbsence(), "depart");
                now += 4 * day;
                store.Load();
                park = store.Data;
                Check(!store.Recovered && park.keepers.All(k => k.wageDay == park.visits.DayNumber) &&
                    park.goldUnits == 4 * daily * unit + 1, "no back billing before the saved day");
                snapshot = JsonUtility.ToJson(park);
                using (Block())
                    Check(!Settle(out var failed) && failed.wages == 0 && store.AwayPending &&
                        JsonUtility.ToJson(park) == snapshot, "offline wages and care roll back together");
                Check(Settle(out var night) && night.wages == 4 * daily && night.Total == -night.wages &&
                    park.goldUnits == 1 && !park.keepers.Any(k => k.Unpaid), "four opening times in eight real hours");
                store.Load();
                Check(!store.Recovered && Settle(out var again) && again.wages == 0 &&
                    store.Data.goldUnits == 1, "no duplicate wages on reconnect");

                park = store.Data;
                park.goldUnits = park.NextIncubatorCost * unit;
                // Start with half an hour of staffed daylight left, and a new shift
                // at 09:00 tomorrow. The first missed pay day must stop that shift.
                const int beforeClosing = 30 * minute;
                const int start = (ZooVisits.Closes - ZooVisits.Opens) * minute - beforeClosing;
                park.visits.AdvanceClock((start - park.visits.playSeconds % day + day) % day);
                var attendant = park.KeeperFor(id);
                attendant.shiftOrigin = attendant.careFrom = now - start;
                attendant.cycleStart = 0;
                attendant.wageDay = park.visits.DayNumber;
                Check(store.BuyIncubator() && store.PlaceIncubatorFinished(0) && store.GrantTestEggs() &&
                    store.StartIncubation(0, park.eggs[0], park.KeeperFor(id)) && store.BeginAbsence(), "start nursery");
                var machine = park.IncubatorAt(0);
                now += day - start + 20 * minute;
                Check(Settle(out var shortfall) && shortfall.wages == 0 && park.NurseryKeeper.Unpaid &&
                    machine.RemainingSeconds(now) == machine.Seconds - beforeClosing,
                    "only hours before missed payroll count for incubation");
                park.goldUnits = high * unit;
                Check(store.PayWage(park.NurseryKeeper) && machine.RemainingSeconds(now) == machine.Seconds - beforeClosing,
                    "payment cannot restore missed incubation");
                now += 10 * minute;
                park.visits.AdvanceClock(10 * minute);
                Check(machine.RemainingSeconds(now) == machine.Seconds - beforeClosing - 10 * minute, "nursery resumes after payment");
                Debug.Log("ZL_PAYROLL PASS | hire, 09:00, arrears, care, cleanup, incubation, rollback and offline wages");
            }
            finally
            {
                foreach (string suffix in suffixes) File.Delete(path + suffix);
            }
        }
    }
}
