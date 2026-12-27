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
            const long origin = 1900000000;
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
                Require(store.BeginAbsence() && !store.AwayPending, "a new park waits for its opening");
                store.Data.parkOpened = true;
                store.Data.zooLevel = 2;
                store.Data.visits.kiosks.Add(new ZooKiosk { level = 3 });
                Require(store.BeginAbsence(), "departure checkpoint");
                long gold = store.Data.Gold;
                now += 3300; // 09:00 through 20:00
                store.Load();
                var before = JsonUtility.ToJson(store.Data);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!Settle(out var failed) && failed.Total == 0 && store.AwayPending &&
                        JsonUtility.ToJson(store.Data) == before, "failed write fully rolls back and retains interval");
                Require(Settle(out var today) && today.seconds == 3300 && today.visitors > 0 && today.tickets > 0 &&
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
                Require(resident.Hungry(now) && store.Tend(resident, true) && !resident.Hungry(now) &&
                    ZooPopularity.Score(store.Data, resident) > score, "feeding restores appeal");
                Require(store.BeginAbsence(), "night pause");
                now += 3900;
                Require(Settle(out var night) && night.Total == 0 && store.Data.visits.MinuteOfDay == ZooVisits.Opens &&
                    store.Data.visits.DayNumber == 2 && store.Tend(resident, true), "night passes and an unpetted resident can eat again");
                Require(store.BeginAbsence(), "disconnected pause");
                now += 600;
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
                Require(store.HireCandidate(employee) && store.BeginAbsence(), "assign junior");
                var shift = now;
                now = shift + 10 * 3600;
                Require(Settle(out var working) && working.cared == 1 && !resident.Hungry(now) &&
                    employee.Stress(now, store.Data.RestSeconds) == 100 && working.stressed == 1 &&
                    resident.affection == 0 && resident.fed && !resident.petted &&
                    resident.lastMealAt == shift + 9 * 3600 + 40 * 60, "stress delays feeding without creating bond");
                now += 10 * 60;
                Require(store.AutoCare(out var fed) && fed == 1 && resident.lastMealAt == now,
                    "delayed round completes at 10:10");
                Require(store.BeginAbsence(), "rest pause");
                now = shift + 18 * 3600;
                Require(Settle(out var rested) && rested.hungry == 1 && rested.stressed == 0 &&
                    employee.Stress(now, store.Data.RestSeconds) == 50 && rested.visitors > 0,
                    "rest relieves stress, hungry animals remain viewable");
                Require(store.BeginAbsence(), "long pause");
                now += 30 * 86400L;
                Require(Settle(out var month) && month.seconds == 30 * 86400L && month.visitors > 0, "whole days");
                store.Load();
                Require(!store.Recovered && Settle(out var final) && final.Total == 0, "long gap save can reload once");
                // The daily invoice and revenue withholding are separate operations. Only
                // business income is split. A failed publish must preserve the half-gold carry.
                store.Data.shelterDebt = 1000000;
                store.Data.visits.playSeconds = 0;
                store.Data.visits.pendingOpening = true;
                ZooKiosk Shop() => store.Data.visits.kiosks.Single();
                Shop().kind = ZooKioskKind.Snack;
                Shop().level = 1;
                gold = store.Data.Gold;
                Require(store.Sell(Shop()) && store.Data.Gold == gold + 1 && store.Data.shelterHalfGold, "first odd sale");
                store.Load();
                Require(!store.Recovered && Settle(out _) && store.Data.shelterHalfGold, "carry survives reload");
                before = JsonUtility.ToJson(store.Data);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!store.Sell(Shop()) && JsonUtility.ToJson(store.Data) == before, "failed shared revenue rollback");
                Require(store.Sell(Shop()) && store.Data.Gold == gold + 1 && store.Data.shelterDebt == 999999 &&
                    !store.Data.shelterHalfGold, "two single-gold sales pay one gold");
                Require(store.BeginAbsence(), "withheld offline settlement");
                now += 600;
                gold = store.Data.Gold;
                long debt = store.Data.shelterDebt;
                before = JsonUtility.ToJson(store.Data);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(!Settle(out _) && JsonUtility.ToJson(store.Data) == before, "net offline income rollback");
                Require(Settle(out var income) && income.Total > 0 && income.shelterPayment == income.Total / 2 &&
                    store.Data.Gold == gold + income.Total - income.shelterPayment &&
                    store.Data.shelterDebt == debt - income.shelterPayment, "withhold half of actual offline sales");
                Require(Settle(out var repeat) && repeat.Total == 0 && repeat.shelterPayment == 0, "no second withholding");
                Debug.Log("ZL_SHELTER_INCOME PASS | odd sales, carry reload, offline sales, rollback and retry");
                Debug.Log("ZL_OFFLINE PASS | opening, empty routes, night, meals, stress, rollback and duplicate protection");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }
    }
}
