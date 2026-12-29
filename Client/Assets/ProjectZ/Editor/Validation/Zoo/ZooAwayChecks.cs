using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    static class ZooAwayChecks
    {
        static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Offline zoo: " + detail);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            CheckPriority(map, species, path + ".ledger");
            const long origin = 1900000000;
            const int hour = ZooVisits.SecondsPerHour;
            long now = origin;
            var store = new ZooStore(path, species, map.GetHabitats(), () => now);
            var herd = new ZooHerd(store, species, map);
            var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
            string id = pen.Region.habitatId;
            bool Settle(out ZooAwayReceipt r, bool connected = true)
                => store.SettleAbsence(s => connected && s == id, k => connected, out r);
            try
            {
                store.Load();
                store.Data.customPark = false;
                var resident = species.Starter();
                store.Data.animals.Add(resident);
                Require(herd.Place(resident, pen, herd.Suggest(resident, pen)) == ZooHerd.Reject.None, "first placement");
                // 44% at opening reaches the 33% hunger threshold after 11 game hours.
                resident.needs.foodSeconds = 44 * ZooAnimal.SecondsPerPoint;
                store.Data.feedStock[0] = 2; // Both grassland rations must survive sleep.
                Require(store.BeginAbsence() && !store.AwayPending, "a new park waits for its opening");
                store.Data.parkOpened = true;
                store.Data.zooLevel = 2;
                store.Data.visits.kiosks.Add(new ZooKiosk { level = 3, menuBits = 1,
                    inventory = new[] { 1000, 0, 0, 0, 0 } });
                Require(store.BeginAbsence(), "departure checkpoint");
                long gold = store.Data.Gold;
                now += 11 * hour; // 09:00 through 20:00
                store.Load();
                var before = JsonUtility.ToJson(store.Data);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!Settle(out var failed) && failed.Total == 0 && store.AwayPending &&
                        JsonUtility.ToJson(store.Data) == before, "failed write fully rolls back and retains interval");
                Require(Settle(out var today) && today.seconds == 11 * hour && today.visitors > 0 && today.tickets > 0 &&
                    today.feed > 0 && today.shops > 0 && today.hungry == 1 &&
                    store.Data.visits.MinuteOfDay == ZooVisits.Closes && store.Data.Gold == gold + today.Total &&
                    store.Data.visits.admissions == today.visitors && store.Data.visits.ticketRevenue == today.tickets &&
                    store.Data.visits.ShopRevenue == today.shops && store.Data.FeedRevenue == today.feed,
                    "clock, attendance, sales counters and gold move together");
                gold = store.Data.Gold;
                store.Load();
                Require(!store.Recovered && Settle(out var again) && again.Total == 0 && store.Data.Gold == gold, "no repayment");
                resident = store.Data.animals.Single();
                int score = ZooPopularity.Score(store.Data, resident);
                Require(resident.Fullness(now) == 33 && store.Data.AnimalsAsleep && !store.Tend(resident, true) &&
                    !store.Tend(resident, false) && store.Data.feedStock[0] == 2 &&
                    resident.Fullness(now) == 33 && ZooPopularity.Score(store.Data, resident) == score,
                    "manual care cannot wake an animal or consume food at closing");
                Require(store.BeginAbsence(), "night pause");
                now += 13 * hour;
                int rent = store.Data.visits.kiosks.Single().DailyRent;
                gold -= rent;
                Require(Settle(out var night) && night.kioskRent == rent && night.Total == -rent &&
                    store.Data.visits.MinuteOfDay == ZooVisits.Opens &&
                    store.Data.visits.DayNumber == 2, "night passes and rent is charged once");
                Require(resident.Fullness(now) == 20 && store.Data.feedStock[0] == 2 && !store.Data.AnimalsAsleep &&
                    store.Tend(resident, true) && resident.Fullness(now) == 25 && store.Data.feedStock[0] == 1 &&
                    store.Tend(resident, true) && resident.Fullness(now) == 30 &&
                    store.Data.feedStock[0] == 0 && !store.Tend(resident, true),
                    "overnight decay continues and both saved rations can be used once awake");
                Require(store.BeginAbsence(), "disconnected pause");
                now += 2 * hour;
                Require(Settle(out var cut, connected: false) && cut.Total == 0 && cut.visitors == 0 &&
                    store.Data.Gold == gold && store.Data.visits.MinuteOfDay == 11 * 60,
                    "no trade without a path");
                Require(store.BeginAbsence(), "clock change");
                now -= 120;
                Require(Settle(out var backwards) && backwards.Total == 0 && store.Data.Gold == gold, "backwards clock");
                now += 120;

                // Three seats are already ticketed at the dock. Only the VIP
                // should be included upon resuming this same manifest.
                var ferry = store.Data.visits;
                ferry.pendingOpening = false;
                ferry.Arrive(ferry.voyage + 1, 1, 3, 4);
                ferry.elapsed = ferry.voyage * 62 + 1;
                ferry.issued = 3;
                long priorVip = ferry.vipAdmissions;
                int multiplier = ZooVisitorRules.Current.vipMultiplier;
                Require(store.BeginAbsence(), "pause while docked");
                now++;
                Require(Settle(out var vip) && vip.visitors == 1 && ferry.issued == 4 &&
                    ferry.vipAdmissions == priorVip + 1 && vip.feed == resident.feedPrice * multiplier &&
                    vip.shops == ferry.kiosks.Single().UnitPrice * multiplier, "VIP purchases and issued prefix");
                Require(store.BeginAbsence(), "second pause on same boat");
                now++;
                Require(Settle(out var duplicate) && duplicate.Total == 0 && ferry.issued == 4,
                    "no double charge when resuming a docked boat twice");

                store.Data.installed.Add(MapFacilityKind.StaffOffice);
                Require(store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)), "prepare bedroom");
                Require(store.OpenRecruitment(id, 0), "open roster");
                var employee = store.Data.applicants[0];
                employee.grade = 1;
                employee.specialty = HabitatEnvironment.Forest;
                store.Data.goldUnits += 100000L * 36000; // Keep payroll funded over the month-long absence.
                store.Data.feedStock[2] = 100; // Grassland, prime.
                store.Data.feedStock[5] = 20;  // Forest, prime. Never used for the grassland.
                Require(store.HireCandidate(employee) && store.BeginAbsence(), "assign junior");
                var shift = now;
                now = shift + 10 * hour;
                Require(Settle(out var working) && working.cared == 1 && !resident.Hungry(now) &&
                    employee.Stress(now, store.Data.RestSeconds) == 100 && working.stressed == 1 &&
                    resident.affection == 0 && resident.fed && !resident.petted &&
                    resident.lastMealAt == shift + 30 * ZooVisits.SecondsPerMinute &&
                    resident.Fullness(now) == 91 && store.Data.feedStock[2] == 96 && store.Data.feedStock[5] == 20,
                    "hungry junior round consumes four compatible portions, then waits for a whole portion to fit");
                Require(store.BeginAbsence(), "working until the rest boundary");
                now = shift + 12 * hour;
                Require(Settle(out var handoff) && handoff.cared == 1 && !employee.OnDuty(now, store.Data.RestSeconds) &&
                    resident.lastMealAt == now - 1 && resident.Fullness(now) == 100 && resident.affection == 0 &&
                    store.Data.feedStock[2] == 95 && !employee.Unpaid && store.AutoCare(out var duplicateCare) && duplicateCare == 0,
                    "junior tops up once just before resting, without earning bonus affection");
                Require(store.BeginAbsence(), "rest pause");
                now = shift + 18 * hour;
                Require(Settle(out var rested) && rested.hungry == 0 && rested.stressed == 0 &&
                    employee.Stress(now, store.Data.RestSeconds) == 50 && rested.visitors == 0 &&
                    store.Data.feedStock[2] == 95 && resident.Fullness(now) == 94,
                    "six overnight hours relieve stress and cost six points without feeding during rest");
                Require(store.BeginAbsence(), "long pause");
                now += 30 * ZooVisits.SecondsPerDay;
                long priorOrders = ferry.kiosks.Single().orders;
                int priorStock = ferry.kiosks.Single().OnHand(0);
                Require(Settle(out var month) && month.seconds == 30 * ZooVisits.SecondsPerDay && month.visitors > 0 &&
                    month.kioskRent == 30L * rent &&
                    ferry.kiosks.Single().orders - priorOrders == priorStock - ferry.kiosks.Single().OnHand(0),
                    "whole days charge daily rent and never sell more than the available stock");
                store.Load();
                Require(!store.Recovered && Settle(out var final) && final.Total == 0, "long gap save can reload once");
                // The daily invoice and revenue withholding are separate operations. Only
                // business income is split. A failed publish must preserve the half-gold carry.
                store.Data.shelterDebt = 1000000;
                Require(store.BeginAbsence(), "wait for morning");
                now += 4 * hour;
                Require(Settle(out _) && store.Data.visits.OpenNow, "resume at the next opening without rewinding payroll");
                store.Data.visits.pendingOpening = true;
                bool SellMeal() => store.SellFeed(id, store.Data.animals.Single(), out _);
                store.Data.visits.ops.fees.feedCarry = 0;
                gold = store.Data.Gold;
                Require(SellMeal() && store.Data.Gold == gold + 1 && store.Data.shelterHalfGold, "first odd sale");
                store.Load();
                Require(!store.Recovered && Settle(out _) && store.Data.shelterHalfGold, "carry survives reload");
                before = JsonUtility.ToJson(store.Data);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!SellMeal() && JsonUtility.ToJson(store.Data) == before, "failed shared revenue rollback");
                Require(SellMeal() && store.Data.Gold == gold + 1 && store.Data.shelterDebt == 999999 &&
                    !store.Data.shelterHalfGold, "two single-gold feed sales withhold one gold");
                Require(store.BeginAbsence(), "withheld offline settlement");
                now += 2 * hour;
                gold = store.Data.Gold;
                long debt = store.Data.shelterDebt;
                before = JsonUtility.ToJson(store.Data);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!Settle(out _) && JsonUtility.ToJson(store.Data) == before, "net offline income rollback");
                Require(Settle(out var income) && income.Total > 0 && income.shelterPayment == income.Gross / 2 &&
                    store.Data.Gold == gold + income.Total &&
                    store.Data.shelterDebt == debt - income.shelterPayment, "withhold half of offline sales before costs");
                Require(Settle(out var repeat) && repeat.Total == 0 && repeat.shelterPayment == 0, "no second withholding");
                Debug.Log("ZL_SHELTER_INCOME PASS | odd sales, carry reload, offline sales, rollback and retry");
                Debug.Log("ZL_OFFLINE PASS | opening, empty routes, night, meals, stress, rollback and duplicate protection");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }

        static void CheckPriority(ZooMap map, ZooSpecies species, string path)
        {
            const int minute = ZooVisits.SecondsPerMinute, day = ZooVisits.SecondsPerDay;
            const long unit = 36000;
            // From 08:50 to 10:01, one wage and one rent are due at 09:00.
            // A common shelter resident renews later at 10:00.
            void Scenario(int gold, bool connected, bool skip, bool kiosk)
            {
                const long start = 1900000000;
                long now = start;
                var store = new ZooStore(path, species, map.GetHabitats(), () => now);
                var herd = new ZooHerd(store, species, map);
                var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
                var suffixes = new[] { "", ".tmp", ".bak", ".damaged" };
                Require(!suffixes.Any(s => File.Exists(path + s)), "isolated ledger fixture");
                try
                {
                    store.Load();
                    var park = store.Data;
                    park.customPark = false;
                    park.installed.Add(MapFacilityKind.StaffOffice);
                    park.installed.Add(MapFacilityKind.Shelter);
                    park.goldUnits = 1000 * unit;
                    var rabbit = species.Starter();
                    park.animals.Add(rabbit);
                    Require(herd.Place(rabbit, pen, herd.Suggest(rabbit, pen)) == ZooHerd.Reject.None, "ledger exhibit");
                    park.parkOpened = true;
                    park.visits.playSeconds = 60 * minute;
                    Require(store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)) &&
                        store.OpenRecruitment(pen.Region.habitatId, 0), "ledger recruitment");
                    var junior = park.applicants[1];
                    junior.grade = 1;
                    Require(store.HireCandidate(junior), "ledger hire");
                    var boarder = species.Starter();
                    park.animals.Add(boarder);
                    Require(store.Admit(boarder, 5), "ledger admission");
                    if (kiosk) park.visits.kiosks.Add(new ZooKiosk { menuBits = 1, rent = new ZooKiosk.KioskRent { day = 1 } });
                    now += day - 70 * minute;
                    park.visits.playSeconds = day - 10 * minute;
                    park.goldUnits = gold * unit + 17;
                    if (connected) park.shelterDebt = 30;
                    var beforeGold = park.goldUnits;
                    ZooAwayReceipt r;
                    if (skip)
                        Require(store.TestSkip(71 * minute, _ => connected, _ => connected, out r), "skip ledger");
                    else
                    {
                        Require(store.BeginAbsence(), "ledger departure");
                        now += 71 * minute;
                        store.Load();
                        park = store.Data;
                        Require(!store.Recovered && store.AwayPending && store.SettleHunt(out _) &&
                            park.goldUnits == beforeGold && park.ShelterQueue.Single().shelterBilledAt == start,
                            "cold load and hunt import do not precharge offline shelter fees");
                        string before = JsonUtility.ToJson(park);
                        using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                            Require(!store.SettleAbsence(_ => connected, _ => connected, out _) &&
                                store.AwayPending && JsonUtility.ToJson(park) == before, "ledger rollback");
                        Require(store.SettleAbsence(_ => connected, _ => connected, out r), "ledger retry");
                    }
                    Require(r.seconds == 71 * minute && park.visits.MinuteOfDay == 601 &&
                        r.shelterBilled == 100 && park.ShelterQueue.Single().shelterBilledAt == start + day &&
                        park.goldUnits == beforeGold + r.Total * unit && r.balance == park.Gold,
                        "receipt matches exact wallet delta and renewal boundary");
                    if (connected)
                        Require(r.Gross > 0 && r.commission > 0 && r.shelterPaid == 100 && r.shelterPayment == 30 &&
                            r.wages == 100 && r.kioskRent == 10 && r.shelterDebt + r.wageDebt + r.rentDebt == 0 &&
                            r.Total == r.Gross - 230 - r.Fees, "sales finance protection, prior debt, wages and fees");
                    else
                    {
                        long paid = Math.Min(100, gold);
                        Require(r.Gross == 0 && r.shelterPaid == paid && r.shelterDebt == 100 - paid &&
                            r.wages == (gold >= 200 ? 100 : 0) && r.wageDebt == 100 - r.wages &&
                            r.rentDebt == (kiosk ? 10 : 0) && r.kioskRent == 0, "animal before wage before rent");
                    }
                    long ending = park.goldUnits;
                    store.Load();
                    Require(!store.Recovered && store.SettleAbsence(_ => connected, _ => connected, out var repeated) &&
                        repeated.Total == 0 && store.Data.goldUnits == ending && store.Data.shelterDebt == r.shelterDebt,
                        "reloading a committed ledger cannot charge twice");
                }
                finally
                {
                    foreach (string suffix in suffixes) File.Delete(path + suffix);
                }
            }
            foreach (bool skip in new[] { false, true })
            {
                Scenario(50, false, skip, false);
                Scenario(100, false, skip, false);
                Scenario(200, false, skip, true);
                Scenario(0, true, skip, true);
            }
            Debug.Log("ZL_LEDGER PASS | 8 return/skip cases, income, protection, arrears, payroll, fees, rollback and reload");
        }
    }
}
