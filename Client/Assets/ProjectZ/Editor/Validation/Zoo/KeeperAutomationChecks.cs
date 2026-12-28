using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit.Editor
{
    static class KeeperAutomationChecks
    {
        const int Minute = ZooVisits.SecondsPerMinute;

        static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Keeper automation: " + test);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            ZooPayrollChecks.Run(map, species, path + ".payroll");
            ZooAwayChecks.Run(map, species, path + ".away");
            const long origin = 1900000000;
            const int day = ZooVisits.SecondsPerDay, shift = day / 2;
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
                store.Data.feedStock[0] = ZooStore.MaxKeeperFeed; // Grassland, basic.
                store.Data.installed.Add(MapFacilityKind.StaffOffice);
                store.Data.goldUnits = 500 * 36000L;
                return AddResident();
            }
            ZooAnimal Start(int grade, HabitatEnvironment specialty = HabitatEnvironment.Forest)
            {
                var rabbit = Seed();
                Check(store.SaveRoomLayout(1, OfficeFloor.InitialBedroom(1)), "prepare first bedroom");
                Check(store.OpenRecruitment(id, 0), "first recruitment");
                var candidate = store.Data.applicants[1];
                candidate.grade = grade;
                candidate.specialty = specialty;
                store.Data.goldUnits += candidate.DailyWage * 36000L;
                Check(store.HireCandidate(candidate) && store.Data.Gold == 500, "first draw is free, hire pays today's wage");
                return rabbit;
            }
            FileStream Block() => File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            bool Tick(int expected) => store.AutoCare(out int affected) && affected == expected;

            try
            {
                TestRoster();
                TestOfficeFloor();
                Seed();
                TestRecruitment(store, id, Block, ref now);
                Start(2);
                TestPersonnel(store, id, Block, ref now);
                Start(2, HabitatEnvironment.Grassland);
                TestOfficeExpansion(store, Block, now);

                var reserve = Start(1);
                now += 5 * 60 * Minute - 1;
                Check(Tick(0) && reserve.Fullness(now) == 96 && store.Data.feedStock[0] == ZooStore.MaxKeeperFeed,
                    "junior saves full portions while fewer than five points are missing");
                ++now;
                Check(Tick(1) && reserve.Fullness(now) == 100 && store.Data.feedStock[0] == ZooStore.MaxKeeperFeed - 1,
                    "one regular ration replaces five game hours of hunger");

                var fed = Start(2);
                var food = store.Data.feedStock;
                food[0] = 2;
                food[1] = 1;
                food[2] = 6;
                fed.needs.foodSeconds = 85 * ZooAnimal.SecondsPerPoint;
                now += 15 * Minute;
                using (Block())
                    Check(!store.AutoCare(out _) && fed.Fullness(now) == 85 && fed.affection == 0 &&
                        food[0] == 2 && food[1] == 1 && food[2] == 6, "multi-portion rollback restores every grade");
                Check(Tick(1) && fed.Fullness(now) == 100 && fed.affection == 1 &&
                    food[0] == 1 && food[1] == 0 && food[2] == 6 && Tick(0),
                    "prefer 10 plus 5 over an oversized portion and apply affection once");
                var another = AddResident();
                fed.needs.foodSeconds = another.needs.foodSeconds = 0;
                food[0] = 0;
                food[2] = 4;
                now += 15 * Minute;
                Check(Tick(2) && fed.Fullness(now) == 40 && another.Fullness(now) == 40 &&
                    food[2] == 0 && fed.affection == 2 && another.affection == 1,
                    "equally hungry residents share scarce stock during the same visit");
                food[2] = 10;
                now += 15 * Minute;
                var helper = store.Data.keepers.Single();
                helper.wageDue = helper.DailyWage;
                Check(Tick(0) && food[2] == 10 && fed.affection == 2, "unpaid employees never serve food");
                helper.wageDue = 0;
                helper.careFrom = now;
                now += 15 * Minute;
                Check(Tick(2) && fed.Fullness(now) == 100 && another.Fullness(now) == 100 &&
                    food[2] == 4 && fed.affection == 3 && another.affection == 2,
                    "full reserves refill both animals and stop before consuming surplus");
                now -= 10 * Minute;
                Check(Tick(0) && food[2] == 4, "rewinding the clock cannot repeat a refill");
                Debug.Log("ZL_KEEPER_MEALS PASS | grade mix, fair shortage, saturation, rollback, unpaid duties and clock reversal");

                var overnight = Start(1);
                var zoo = store.Data;
                zoo.parkOpened = true;
                zoo.feedStock[0] = 48;
                zoo.goldUnits = 4 * zoo.keepers.Single().DailyWage * 36000L;
                Check(store.BeginAbsence(), "begin eight-hour absence");
                now += 4 * day;
                Check(store.SettleAbsence(_ => false, _ => false, out var report) &&
                    report.wages == 4 * zoo.keepers.Single().DailyWage && zoo.Gold == 0 &&
                    report.hungry == 0 && overnight.Fullness(now) >= 85 &&
                    zoo.feedStock[0] > 0 && zoo.feedStock[0] < 48 &&
                    !zoo.keepers.Single().Unpaid, "eight hours of basic feed without premium food or sales");
                Debug.Log($"ZL_OVERNIGHT PASS | 8h junior, fullness {overnight.Fullness(now)}%, " +
                    $"basic meals {48 - zoo.feedStock[0]}, wages {report.wages} G");
                var member = Start(2, HabitatEnvironment.Grassland);
                var team = store.Data;
                var room = team.OfficeLayout();
                Check(!room.Any(p => p.placed) && team.staffPlaced == 0 && team.StaffSatisfaction(now) == 60,
                    "lounge starts empty even after hiring");
                var bed = OfficeFloor.At(StaffFurniture.Bed, new Vector3(-1.2f, 0, -1.5f), 1);
                room[0] = bed;
                Check(!store.SaveOfficeLayout(room), "cannot place an item before purchase");
                using (Block())
                    Check(!store.PurchaseFurniture(StaffFurniture.Bed) && team.Gold == 500 &&
                        !team.OwnsFurniture(StaffFurniture.Bed), "purchase rollback");
                Check(store.PurchaseFurniture(StaffFurniture.Bed) && !store.PurchaseFurniture(StaffFurniture.Bed) &&
                    team.RestSeconds == shift && team.Gold == 475 && team.staffPlaced == 0, "buy into storage once");
                using (Block())
                    Check(!store.SaveOfficeLayout(room) && team.RestSeconds == shift && team.Gold == 475 &&
                        team.OwnsFurniture(StaffFurniture.Bed) && team.keepers.Single().cycleStart == 0 &&
                        !team.OfficeLayout()[0].placed, "keep the purchase when placement fails");
                Check(store.SaveOfficeLayout(room) && team.RestSeconds == shift - 5 * Minute &&
                    team.StaffSatisfaction(now) == 70 && team.Gold == 475, "bed placed only after saving");
                room[0] = default;
                Check(team.OfficeLayout()[0].Equals(bed) && store.SaveOfficeLayout(room) && team.RestSeconds == shift,
                    "editing a draft does not alter the saved room");
                room[0] = OfficeFloor.At(StaffFurniture.Bed, new Vector3(4.5f, 0, -3.6f), 2);
                Check(store.SaveOfficeLayout(room) && team.Gold == 475, "place a stored bed again");
                Check(store.PurchaseFurniture(StaffFurniture.Sofa) && store.PurchaseFurniture(StaffFurniture.Desk) &&
                    store.PurchaseFurniture(StaffFurniture.Plants) && team.CareMinutesSaved == 0, "other furniture in storage");
                room[1] = room[0];
                Check(!store.SaveOfficeLayout(room) && !store.SaveOfficeLayout(null) &&
                    !store.SaveOfficeLayout(new OfficePose[3]), "invalid or overlapping positions rejected");
                room[1] = OfficeFloor.At(StaffFurniture.Desk, new Vector3(.1f, 0, 3.5f), 3);
                room[2] = OfficeFloor.At(StaffFurniture.Sofa, new Vector3(-.4f, 0, -2.1f), 1);
                room[3] = OfficeFloor.At(StaffFurniture.Plants, new Vector3(4.7f, 0, -.3f), 0);
                Check(store.SaveOfficeLayout(room) && team.RestSeconds == shift - 8 * Minute && team.CareMinutesSaved == 3 &&
                    team.Gold == 400 && team.StaffSatisfaction(now) == 100, "all four saved bonuses");
                Check(team.StaffSatisfaction(origin + 10 * 60 * Minute) == 70, "satisfaction responds to stress");
                now += 9 * Minute - 1;
                Check(Tick(0) && member.affection == 0, "accelerated care respects cooldown");
                now++;
                Check(Tick(1) && member.affection == 1, "accelerated care");
                now = origin + day - 8 * Minute - 1;
                store.Load();
                Check(!store.Recovered && store.Data.staffPlaced == 15 && store.Data.Gold == 400 &&
                    store.Data.OfficeLayout().SequenceEqual(room) && !store.Data.OnDuty(id, now) && Tick(1),
                    "offline reduced rest and saved positions");
                ++now;
                Check(store.Data.OnDuty(id, now) && Tick(1) && Tick(0), "work resumes after shorter rest");
                room[0] = default;
                Check(store.SaveOfficeLayout(room) && store.Data.OnDuty(id, now),
                    "putting the bed away preserves elapsed shifts");
                store.Data.officePoses = null;
                store.Data.officeSlots = new[] { -1, 5, 1, 2 };
                var legacy = store.Data.OfficeLayout();
                Check(store.Save(), "write six-slot room");
                store.Load();
                Check(!store.Recovered && store.Data.officeSlots == null && store.Data.officePoses.SequenceEqual(legacy)
                    && store.Data.staffPlaced == 14 && store.Data.Gold == 400, "six-slot room migrated once without cost");
                Debug.Log("ZL_STAFF_ROOM PASS | storage, free placement, rotation, collision, migration, rollback, satisfaction, offline care and rest");

                foreach (int grade in new[] { 1, 2, 3 })
                {
                    var resident = Start(grade, HabitatEnvironment.Grassland);
                    int period = (grade == 1 ? 16 : grade == 2 ? 12 : 8) * Minute;
                    if (grade == 1) resident.needs.foodSeconds = 95 * ZooAnimal.SecondsPerPoint;
                    now += period - 1;
                    Check(Tick(0) && !resident.fed && resident.affection == 0, "specialist must wait for first round");
                    ++now;
                    Check(Tick(1) && !resident.petted && resident.fed == (grade == 1) &&
                        resident.affection == (grade == 1 ? 0 : 1), $"specialist round for grade {grade}");
                    if (grade == 1) continue;
                    Check(resident.CareRemaining(now) == 10 * Minute && store.Data.feedStock[0] == ZooStore.MaxKeeperFeed,
                        "specialists pet without wasting feed and respect the ten-minute cooldown");
                    now += Math.Max(period, 10 * Minute) * 3;
                    store.Load();
                    Check(!store.Recovered && Tick(1) && store.Data.animals.Single().affection == 4 &&
                        Tick(0), $"offline specialist interval for grade {grade}");
                }

                var first = Start(1);
                var junior = store.Data.keepers.Single();
                Check(junior.grade == 1 && Tick(0), "new assignment has a manual care window");
                first.needs.foodSeconds = 95 * ZooAnimal.SecondsPerPoint;
                now += 20 * Minute - 1;
                Check(Tick(0) && !first.fed, "junior waits 20 minutes");
                now++;
                long settled = store.Data.settledAt;
                using (Block())
                    Check(!store.AutoCare(out int changed) && changed == 0 && !first.fed && first.autoCareFrom == origin &&
                        store.Data.settledAt == settled, "automatic save rollback");
                Check(Tick(1) && first.fed && !first.petted && first.affection == 0 && Tick(0),
                    "one meal, no automatic pet or duplicate");
                Check(store.Tend(first, false) && first.affection == 1 && first.CareRemaining(now) == 10 * Minute,
                    "manual pet completes the junior meal");
                now += 10 * Minute;
                Check(store.Tend(first, false) && first.petted, "manual pet before meal");
                first.needs.foodSeconds = 95 * ZooAnimal.SecondsPerPoint;
                now += 20 * Minute;
                Check(Tick(1) && first.affection == 2 && first.CareRemaining(now) == 10 * Minute, "finish a partial care cycle");
                Check(store.AssignKeeper(junior, ""), "unassign");
                now += 2 * day;
                store.Data.visits.AdvanceClock(2 * day);
                Check(Tick(0) && store.AssignKeeper(junior, id) && Tick(0) && first.affection == 2 && !first.fed &&
                    junior.shiftOrigin == origin, "reassignment never backdates care or restarts the shift");

                Check(store.OpenRecruitment(id, 0), "next day replacement");
                var skilled = store.Data.applicants[2];
                skilled.grade = 2;
                skilled.specialty = HabitatEnvironment.Forest;
                Check(store.HireCandidate(skilled) && store.Data.KeeperFor(id) == skilled &&
                    skilled.shiftOrigin == origin && skilled.careFrom == now && junior.grade == 1 &&
                    !store.AssignKeeper(junior, ""), "new employee inherits shift and starts a fresh care window");
                now += 15 * Minute - 1;
                Check(Tick(0), "skilled waits 15 minutes");
                now++;
                Check(Tick(1) && first.affection == 3 && !first.fed && !first.petted, "skilled handles both actions");

                first = Start(2);
                now = origin + shift;
                Check(Tick(1) && first.affection == 47 && first.CareRemaining(now) == 0 &&
                    first.Fullness(now) == 100 && first.lastMealAt == now - 1,
                    "skilled keeper tops up at shift end without an extra bond or cooldown");
                now = origin + day - 1;
                Check(Tick(0), "no work during rest");
                now++;
                Check(Tick(1) && first.affection == 48, "resume once at next shift, no missing-shift burst");
                var second = AddResident();
                now += 15 * Minute - 1;
                Check(Tick(0) && second.affection == 0, "late arrival receives no previous rounds");
                now++;
                using (Block())
                    Check(!store.AutoCare(out _) && first.affection == 48 && second.affection == 0, "both residents rolled back");
                Check(Tick(2) && first.affection == 49 && second.affection == 1, "independent care in one habitat");
                now += 3 * day;
                store.Load();
                Check(!store.Recovered && store.AutoCare(out _) &&
                    store.Data.animals.All(a => a.affection == 100 && a.CareRemaining(now) == 10 * Minute), "offline shifts cap at 100");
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
                now += 10 * Minute;
                Check(Tick(1) && first.affection == 1 && !chief.OnDuty(now), "chief relief covers rest");
                now += 30 * Minute;
                Check(Tick(1) && first.affection == 4 && Tick(0), "every ten minutes while resting");

                chief.careFrom = first.autoCareFrom = 0;
                Check(store.Save(), "old shift without an automation timestamp");
                now += 30 * day;
                store.Load();
                Check(store.AutoCare(out _) && store.Data.animals.Single().affection == 4 && store.Data.keepers.Single().careFrom == now,
                    "do not award care from before the feature existed");
                now += 10 * Minute;
                Check(Tick(1) && store.Data.animals.Single().affection == 5, "new schedule survives migration");
                Debug.Log("ZL_AUTOCARE PASS | intervals, offline shifts, recruitment, cooldowns, rollback and migration");

                Seed();
                TestHiredWorkstations(store, id, Block, ref now);
                Seed();
                TestFullOffice(store, id, Block, ref now);
            }
            finally { Clear(); }
        }

        static void TestOfficeFloor()
        {
            var room = new OfficePose[ZooState.FurnitureCount];
            const StaffFurniture bed = StaffFurniture.Bed;
            bool Allowed(float x, float z, int turns = 0) =>
                OfficeFloor.CanPlace(bed, OfficeFloor.At(bed, new Vector3(x, 0, z), turns), room);
            var snapped = OfficeFloor.At(bed, new Vector3(1.24f, 0, -.77f), -1);
            Check(snapped.placed && snapped.x == 1.2f && snapped.z == -.8f && snapped.turns == 3, "snap and wrap");
            Check(Allowed(0, 5) && Allowed(0, -5.3f) && Allowed(1, 6.8f) && Allowed(1, -6.8f),
                "both rug areas are part of the expanded shared lounge");
            Check(Allowed(6, 4) && !Allowed(-7, -3) && !Allowed(-5, 2.4f) && !Allowed(0, 7.5f)
                && !Allowed(0, -7.6f) && !Allowed(-7, 0) && !Allowed(OfficeFloor.RightEdge(0), 0),
                "former computer corner is editable but hatchery and walls stay clear");
            Check(Allowed(7, 0) && !Allowed(7, 2.5f), "shared aisle joins the lounge without crossing a bedroom wall");
            Check(!Allowed(-1.2f, 0) && Allowed(-1.1f, 0) && Allowed(-1.2f, 0, 1) &&
                !OfficeFloor.ClearForKeeper(new Vector3(-1.6f, 0, 0), room) &&
                OfficeFloor.ClearForKeeper(new Vector3(-1.5f, 0, 0), room), "lounge-side partition clearance");
            Check(!Allowed(-1f, -4, 1) && Allowed(.5f, -4) &&
                !OfficeFloor.ClearForKeeper(new Vector3(-1.5f, 0, -4), room), "clear path through the partition");
            room[0] = snapped;
            Check(Allowed(1.2f, -.8f, 2), "repositioning ignores current footprint");
            room[3] = OfficeFloor.At(StaffFurniture.Plants, new Vector3(1.4f, 0, 0), 0);
            Check(!Allowed(0, 0) && Allowed(0, 0, 1) && !OfficeFloor.ClearForKeeper(room[3].Center, room)
                && OfficeFloor.ClearForKeeper(new Vector3(4, 0, 0), room), "rotated collision and free space for staff");
            snapped.turns = 4;
            Check(!OfficeFloor.CanPlace(bed, snapped, room) && !Allowed(float.NaN, 2) &&
                !Allowed(0, float.PositiveInfinity), "reject non-finite positions and unnormalized orientation");
            var maskOnly = new ZooState { staffPlaced = 9 }.OfficeLayout();
            Check(maskOnly[0].placed && maskOnly[3].placed && !maskOnly[1].placed && !maskOnly[2].placed,
                "bitmask-only room preserves stored items");
        }

        static void TestOfficeExpansion(ZooStore store, Func<FileStream> block, long now)
        {
            const StaffFurniture bed = StaffFurniture.Bed, desk = StaffFurniture.Desk;
            const StaffFurniture sofa = StaffFurniture.Sofa, plant = StaffFurniture.Plants;
            const StaffFurniture pc = StaffFurniture.Workstation;
            int second = ZooState.WorkstationIndex(1);
            const StaffFurniture table = StaffFurniture.MeetingTable, chair = StaffFurniture.LoungeChair, chair2 = StaffFurniture.LoungeChair2;
            var team = store.Data;
            Check(team.OfficeLevel == 1 && team.Bedrooms == 2 && team.RoomOwner(1) == team.keepers.Single() &&
                team.RoomOwner(2) == null, "first pair of rooms follows the hiring order");
            var first = team.RoomLayout(1);
            Check(first[(int)bed].placed && first[(int)desk].placed && first[(int)chair].placed && first.Count(p => p.placed) == 3 &&
                team.CanUseFurniture(bed, 1) && team.CanUseFurniture(desk, 1) && team.staffFurnishings == 0 &&
                team.staffPlaced == 0 && team.Gold == 500, "free bedroom furniture is separate from purchases");
            var common = team.RoomLayout(0);
            Check(!common.Any(p => p.placed) && !team.CanUseFurniture(sofa, 0) &&
                common.Length == second && !team.CanUseFurniture(second, 0), "one computer for one employee");
            OfficeFloor.AddStandardFurniture(common, team.officeExpansion);
            OfficeFloor.AddWorkstation(common, 0, team.officeExpansion);
            foreach (var item in new[] { pc, table, chair, chair2 })
                Check(common[(int)item].placed && team.CanUseFurniture(item, 0) && team.CanUseFurniture(item, 1) == (item == chair) &&
                    !store.PurchaseFurniture(item) && OfficeFloor.CanPlace(item, common[(int)item], common),
                    "included, editable common furniture " + item);
            var extra = common.Append(OfficeFloor.At(pc, new Vector3(6, 0, 4), 0)).ToArray();
            Check(!store.SaveRoomLayout(0, extra), "cannot add an extra computer without hiring");
            common[(int)chair] = OfficeFloor.At(chair, common[(int)pc].Center, 1);
            Check(!store.SaveRoomLayout(0, common), "chair cannot overlap the computer");
            common[(int)chair] = OfficeFloor.At(chair, new Vector3(5, 0, -3), 1);
            common[(int)table] = OfficeFloor.At(table, new Vector3(4.8f, 0, -5), 3);
            common[(int)chair2] = common[(int)pc] = default;
            Check(store.SaveRoomLayout(0, common), "rotate the table and one chair, store the other chair and computer");
            store.Load();
            team = store.Data;
            Check(!store.Recovered && team.RoomLayout(0).SequenceEqual(common) && team.CanUseFurniture(pc, 0) &&
                team.CanUseFurniture(chair2, 0), "stored defaults stay in inventory across reloads");
            common[(int)pc] = OfficeFloor.At(pc, new Vector3(6, 0, 4), 1);
            Check(store.SaveRoomLayout(0, common) && team.staffFurnishings == 0 && team.staffPlaced == 0,
                "move and rotate the free computer in the former reserved space");
            common[(int)bed] = OfficeFloor.At(bed, Vector3.zero, 0);
            Check(!store.SaveRoomLayout(0, common) && !store.SaveRoomLayout(3, OfficeFloor.InitialBedroom(3)) &&
                !store.ExpandOffice(2), "no free lounge bed, locked bedroom or skipped expansion");
            var original = team.RoomLayout(1);
            first[(int)bed] = OfficeFloor.At(bed, new Vector3(9.4f, 0, 4.6f), 1);
            using (block())
                Check(!store.SaveRoomLayout(1, first) && team.RoomLayout(1).SequenceEqual(original),
                    "failed bedroom write restores the previous layout");
            Check(store.SaveRoomLayout(1, first) && team.Gold == 500 && team.StaffSatisfaction(now) == 60,
                "move a free bed without changing the common room");
            first[(int)sofa] = OfficeFloor.At(sofa, new Vector3(12.4f, 0, 5), 0);
            Check(!store.SaveRoomLayout(1, first) && !team.RoomLayout(1)[(int)sofa].placed,
                "unowned furniture cannot be added to the free set");
            Check(store.PurchaseFurniture(sofa) && store.PurchaseFurniture(plant) && store.SaveRoomLayout(1, first)
                && team.staffPlaced == 0 && team.RestMinutesSaved == 0 && team.CareMinutesSaved == 0,
                "bedroom can mix purchases with defaults without activating bonuses");
            common[(int)bed] = default;
            common[(int)sofa] = OfficeFloor.At(sofa, Vector3.zero, 0);
            Check(store.SaveRoomLayout(0, common) && team.Gold == 465 && team.RestMinutesSaved == 3,
                "shared bonus applies once even with the same sofa in a bedroom");
            using (block())
                Check(!store.ExpandOffice(1) && team.OfficeLevel == 1 && team.Bedrooms == 2 && team.Gold == 465 &&
                    !team.CanUseFurniture(second, 0) && team.RoomLayout(0).SequenceEqual(common),
                    "failed expansion rolls back rooms, computer and gold");
            Check(store.ExpandOfficeFinished(1) && team.OfficeLevel == 2 && team.Bedrooms == 4 && team.Gold == 165 &&
                !team.CanUseFurniture(second, 0) && team.RoomLayout(0).SequenceEqual(common) &&
                !store.ExpandOffice(1) && !store.ExpandOffice(2), "first expansion costs 300 and the second needs funds");
            team.goldUnits = 600 * 36000L;
            Check(store.ExpandOfficeFinished(2) && team.Gold == 0 && team.OfficeLevel == 3 && team.Bedrooms == 6 &&
                !team.CanUseFurniture(second, 0) && !store.ExpandOffice(3) && !store.SaveRoomLayout(7, first) &&
                !store.SaveRoomLayout(2, first), "second expansion costs 600 and the next pair still needs funding");
            Check(team.RoomLayout(0).SequenceEqual(common), "more bedrooms never grant desks or reset furniture");
            for (int number = 1; number <= team.Bedrooms; ++number)
            {
                var room = team.RoomLayout(number);
                float x = OfficeFloor.Bedroom(number).center.x;
                int side = number % 2 == 1 ? 1 : -1;
                if (side < 0) Check(x == OfficeFloor.Bedroom(number - 1).center.x, "opposite doors align " + number);
                if (number > 1)
                {
                    Check(!room.Any(p => p.placed), "new bedrooms remain empty " + number);
                    room = OfficeFloor.InitialBedroom(number);
                }
                Check(room[(int)bed].placed && room[(int)desk].placed && room[(int)chair].placed &&
                    OfficeFloor.CanPlace(chair, room[(int)chair], room, number, team.officeExpansion) &&
                    OfficeFloor.CanPlace(bed, room[(int)bed], room, number, team.officeExpansion) &&
                    OfficeFloor.CanPlace(desk, room[(int)desk], room, number, team.officeExpansion),
                    "usable default bedroom furniture " + number);
                room[(int)plant] = OfficeFloor.At(plant, new Vector3(x, 0, side * 3.8f), 0);
                Check(!store.SaveRoomLayout(number, room), "clear bedroom door " + number);
                room[(int)plant] = OfficeFloor.At(plant, new Vector3(x, 0, 0), 0);
                Check(!store.SaveRoomLayout(number, room), "bedroom cannot spill into aisle " + number);
                var blocked = team.RoomLayout(0);
                blocked[(int)plant] = OfficeFloor.At(plant, new Vector3(x, 0, side * 1.65f), 0);
                Check(!store.SaveRoomLayout(0, blocked), "clear aisle approach " + number);
                blocked[(int)plant] = OfficeFloor.At(plant, new Vector3(x, 0, side * 5), 0);
                Check(!store.SaveRoomLayout(0, blocked), "common furniture cannot enter a bedroom " + number);
            }
            var sixth = team.RoomLayout(6);
            sixth[(int)plant] = OfficeFloor.At(plant, new Vector3(OfficeFloor.Bedroom(6).center.x, 0, -5), 1);
            Check(store.SaveRoomLayout(6, sixth), "decorate the third front bedroom");
            store.Load();
            team = store.Data;
            Check(!store.Recovered && team.Bedrooms == 6 && team.Gold == 0 && team.RoomOwner(6) == null &&
                team.RoomLayout(0).SequenceEqual(common) && team.RoomLayout(1).SequenceEqual(first) &&
                team.RoomLayout(6).SequenceEqual(sixth) && team.RestMinutesSaved == 3 && team.CareMinutesSaved == 0 &&
                team.StaffSatisfaction(now) == 70, "reload independent layouts and common bonuses");
            TestOldBedrooms(store);
            TestLevelDesks(store);
            Debug.Log("ZL_OFFICE_EXPANSION PASS | 2/4/6 bedrooms, independent staffing, rollback, saved layouts and migration");
        }

        static void TestOldBedrooms(ZooStore store)
        {
            // In the five-room plan the fixed company desks occupied the first front bay.
            // Front bedrooms 2 and 4 were one bay farther right, with four poses per room.
            var team = store.Data;
            var lounge = team.RoomLayout(0).Take(4).ToArray();
            team.officePoses = lounge;
            team.officeStaffLayout = false;
            team.bedroomSetupDone = false;
            var expected = Enumerable.Range(1, 5).Select(team.RoomLayout).ToArray();
            foreach (int number in new[] { 2, 4 })
            {
                var poses = expected[number - 1];
                poses[(int)StaffFurniture.Plants] = OfficeFloor.At(StaffFurniture.Plants,
                    new Vector3(OfficeFloor.Bedroom(number).center.x + .3f, 0, -5), number / 2);
            }
            team.officeBedrooms = expected.Select((room, index) =>
            {
                var old = room.Take(4).ToArray();
                if (index % 2 == 1)
                    for (int i = 0; i < old.Length; ++i)
                        if (old[i].placed) old[i] = OfficeFloor.At((StaffFurniture)i,
                            old[i].Center + Vector3.right * OfficeFloor.Bay, old[i].turns);
                return new StaffBedroom { furniture = old };
            }).ToArray();
            for (int pass = 0; pass < 2; ++pass)
            {
                Check(store.Save(), "save five-room migration fixture");
                store.Load();
                team = store.Data;
                var common = team.RoomLayout(0);
                Check(!store.Recovered && team.Gold == 0 && team.Bedrooms == 6 && common.Take(4).SequenceEqual(lounge) &&
                    common.Count(p => p.placed) == 5 && common[ZooState.WorkstationIndex(0)].placed &&
                    !team.RoomLayout(6).Any(p => p.placed) && team.bedroomSetupDone,
                    "legacy lounge keeps purchased sofa and staff, final bedroom is empty");
                for (int i = 0; i < expected.Length; ++i)
                    Check(team.RoomLayout(i + 1).SequenceEqual(expected[i]), "old bedroom keeps its furniture and local offsets " + (i + 1));
            }
        }

        // The previous ten slots were four purchased items, three level desks,
        // then the table and two chairs. Keep the fixture independent of the new IDs.
        static OfficePose[] LevelLayout(OfficePose[] current)
        {
            var old = new OfficePose[10];
            Array.Copy(current, old, 4);
            Array.Copy(current, (int)StaffFurniture.MeetingTable, old, 7, 3);
            return old;
        }

        static void TestLevelDesks(ZooStore store)
        {
            var team = store.Data;
            var lounge = team.OfficeLayout();
            var bedroom = team.RoomLayout(2);
            int pc = ZooState.WorkstationIndex(0);
            lounge[pc] = OfficeFloor.At(StaffFurniture.Workstation, new Vector3(6, 0, 4), 1);
            lounge[(int)StaffFurniture.LoungeChair2] = default;
            var old = LevelLayout(lounge);
            old[4] = lounge[pc];
            old[5] = OfficeFloor.At(StaffFurniture.Workstation, new Vector3(2.9f, 0, 6.3f), 0);
            old[6] = OfficeFloor.At(StaffFurniture.Workstation, new Vector3(5.4f, 0, 6.3f), 0);
            team.officePoses = old;
            team.officeStaffLayout = false;
            foreach (var room in team.officeBedrooms) Array.Resize(ref room.furniture, 10);
            Check(store.Save(), "save level-three office with one employee");
            store.Load();
            Check(!store.Recovered && store.Data.officeStaffLayout && store.Data.OfficeLayout().SequenceEqual(lounge) &&
                store.Data.RoomLayout(2).SequenceEqual(bedroom), "remove surplus level desks without moving other furniture");
        }

        static void TestHiredWorkstations(ZooStore store, string meadow, Func<FileStream> block, ref long now)
        {
            // Six active enclosures still need six individually furnished bedrooms.
            for (int n = 2; n <= 6; n++)
                store.Data.edits.Add(new ZooEdit { objectId = ZooStore.LandId(meadow, n), install = true });
            Check(store.Save(), "seed six enclosures");
            store.Load();
            var team = store.Data;
            Check(!store.Recovered && store.KeeperSlots == 2 && team.OfficeLevel == 1, "two bedroom slots at level one");
            team.goldUnits = 3200 * 36000L;
            const StaffFurniture pc = StaffFurniture.Workstation, plant = StaffFurniture.Plants;
            int first = ZooState.WorkstationIndex(0);
            var layout = team.OfficeLayout();
            layout[(int)plant] = OfficeFloor.At(plant, new Vector3(2.9f, 0, 6.3f), 0);
            Check(store.PurchaseFurniture(plant) && store.SaveOfficeLayout(layout), "decorate the second desk's preferred position");
            for (int i = 0; i < 6; i++)
            {
                now += ZooVisits.SecondsPerDay;
                team.visits.AdvanceClock(ZooVisits.SecondsPerDay);
                string id = ZooStore.LandId(meadow, i + 1);
                int slot = ZooState.WorkstationIndex(i);
                Check(!store.OpenRecruitment(id, 0) && store.NextRecruitDraw == 0, "no draw without a prepared room");
                if (i >= team.Bedrooms) Check(store.ExpandOfficeFinished(team.officeExpansion + 1), "expand before recruiting");
                Check(store.SaveRoomLayout(i + 1, OfficeFloor.InitialBedroom(i + 1)), "prepare bedroom " + (i + 1));
                Check(store.OpenRecruitment(id, 0) && team.OfficeLayout().SequenceEqual(layout),
                    "opening applications does not grant equipment");
                var candidate = team.applicants[0];
                if (i == 1)
                    using (block())
                        Check(!store.HireCandidate(candidate) && team.keepers.Count == 1 &&
                            team.OfficeLayout().SequenceEqual(layout), "failed hire rolls back a new desk and preserves custom furniture");
                Check(store.HireCandidate(candidate) && team.keepers.Count == i + 1 && team.keepers[i] == candidate,
                    "hire employee " + (i + 1));
                var updated = team.OfficeLayout();
                Check(updated.Length == slot + 1 && updated.Take(slot).SequenceEqual(layout) &&
                    ZooState.FurnitureAt(slot) == pc && team.CanUseFurniture(slot, 0) && !team.CanUseFurniture(slot, 1) &&
                    !updated[slot].placed, "one stored workstation without auto-placement " + (i + 1));
                layout = updated;
                if (i == 0)
                {
                    layout[first] = OfficeFloor.At(pc, new Vector3(.4f, 0, .1f), 1);
                    Check(store.SaveOfficeLayout(layout), "move the first desk before the next hire");
                }
                if (i == 2)
                {
                    // Three staff use ten slots, just like the previous level-based layout.
                    store.Load();
                    team = store.Data;
                    Check(!store.Recovered && team.officeStaffLayout && team.OfficeLayout().SequenceEqual(layout),
                        "new ten-slot rooms must not be migrated a second time");
                }
            }
            int last = ZooState.WorkstationIndex(5);
            layout[last] = OfficeFloor.At(pc, new Vector3(5.4f, 0, -.6f), 1);
            Check(store.SaveOfficeLayout(layout) && store.AssignKeeper(team.keepers[5], "") &&
                team.OfficeLayout().SequenceEqual(layout), "sixth desk is editable and survives duty changes");
            store.Load();
            team = store.Data;
            Check(!store.Recovered && team.OfficeLevel == 3 && team.Bedrooms == 6 && team.keepers.Count == 6 &&
                team.OfficeLayout().SequenceEqual(layout), "six desks saved independently of bedrooms");

            var old = LevelLayout(layout);
            old[4] = default; // Previously stored by the user.
            team.officePoses = old;
            team.officeStaffLayout = false;
            team.officeExpansion = 0;
            team.officeBedrooms = null;
            foreach (var employee in team.keepers) employee.bedroom = 0; // No room IDs in this legacy schema.
            team.bedroomSetupDone = false;
            Check(store.Save(), "save legacy level-one office with six staff");
            store.Load();
            var migrated = store.Data.OfficeLayout();
            Check(!store.Recovered && migrated.Length == layout.Length && !migrated[first].placed &&
                migrated.Take(first).SequenceEqual(layout.Take(first)) && migrated.Skip(first + 1).All(p => p.placed),
                "preserve the stored desk and supply five previously missing workstations");
            team = store.Data;
            var secondOwner = team.RoomOwner(2);
            Check(store.DismissEmployee(team.RoomOwner(1)) && team.RoomOwner(2) == secondOwner &&
                team.RoomOwner(1) != secondOwner, "legacy overflow does not displace bedroom owners");
            store.Load();
            Check(!store.Recovered && store.Data.RoomOwner(2)?.name == secondOwner.name &&
                store.Data.keepers.Count == 5, "legacy dismissal remains readable");
            Debug.Log("ZL_HIRED_WORKSTATIONS PASS | six hires, editable desks, collision fallback, rollback, slot identity and migration");
        }

        static void TestFullOffice(ZooStore store, string meadow, Func<FileStream> block, ref long now)
        {
            var team = store.Data;
            team.goldUnits = 6500 * 36000L;
            int[] capacity = { 2, 4, 6, 8, 10 };
            int[] incubators = { 1, 1, 2, 2, 3 };
            int[] price = { 0, 300, 600, 900, 1200 };
            for (int level = 0; level < capacity.Length; level++)
            {
                long gold = team.Gold;
                if (level > 0)
                {
                    var oldLayout = team.OfficeLayout();
                    Check(store.ExpandOfficeFinished(level) && team.Gold == gold - price[level] &&
                        oldLayout.SequenceEqual(team.OfficeLayout()), "expand without granting a desk " + level);
                }
                Check(team.OfficeLevel == level + 1 && team.Bedrooms == capacity[level] &&
                    store.KeeperSlots == capacity[level] && team.IncubatorLimit == incubators[level],
                    "room and incubator capacity at level " + (level + 1));
                for (int number = capacity[level] - 1; number <= capacity[level]; ++number)
                {
                    now += ZooVisits.SecondsPerDay;
                    team.visits.AdvanceClock(ZooVisits.SecondsPerDay);
                    string posting = number == 1 ? meadow : number % 2 == 0 ? ZooStore.JanitorPosting : ZooStore.StandbyPosting;
                    Check(store.SaveRoomLayout(number, OfficeFloor.InitialBedroom(number)) &&
                        store.OpenRecruitment(posting, 0) && team.applicants.Count == 3, "recruit for room " + number);
                    var person = team.applicants[0];
                    if (number == 10)
                        using (block())
                            Check(!store.HireCandidate(person) && team.RoomOwner(number) == null &&
                                team.OfficeLayout().Length == ZooState.WorkstationIndex(9), "tenth hire rollback");
                    Check(store.HireCandidate(person) && team.keepers.Count == number && team.RoomOwner(number) == person &&
                        team.EmployeeRoom(person) == number && person.IsJanitor == (number % 2 == 0),
                        "staff share the same room limit " + number);
                    int slot = ZooState.WorkstationIndex(number - 1);
                    var plan = team.OfficeLayout();
                    Check(plan.Length == slot + 1 && !plan[slot].placed && team.CanUseFurniture(slot, 0),
                        "one stored workstation per new hire " + number);
                    OfficeFloor.AddWorkstation(plan, number - 1, team.officeExpansion);
                    Check(plan[slot].placed && store.SaveOfficeLayout(plan), "place workstation " + number);
                }
                Check(!store.OpenRecruitment(ZooStore.StandbyPosting, store.NextRecruitDraw), "full level rejects overflow");
            }
            var expected = team.OfficeLayout();
            var names = team.keepers.Select(p => p.name).ToArray();
            Check(!store.ExpandOffice(5) && !store.SaveRoomLayout(11, OfficeFloor.InitialBedroom(11)) &&
                !team.CanUseFurniture(ZooState.WorkstationIndex(10), 0), "no eleventh room or workstation");
            store.Load();
            team = store.Data;
            Check(!store.Recovered && team.keepers.Count == 10 && team.OfficeLayout().SequenceEqual(expected) &&
                team.OfficeLayout().Skip(ZooState.FurnitureCount).Count(p => p.placed) == 10 &&
                Enumerable.Range(1, 10).All(room => team.BedroomReady(room) && team.RoomOwner(room)?.name == names[room - 1]),
                "all ten rooms, employees and placed desks survive reload");
            Debug.Log("ZL_FULL_OFFICE PASS | five levels, ten hired employees and desks, rollback and persistence");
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

        static void TestPersonnel(ZooStore store, string id, Func<FileStream> block, ref long now)
        {
            var team = store.Data;
            Check(store.SaveRoomLayout(2, OfficeFloor.InitialBedroom(2)) &&
                store.OpenRecruitment(ZooStore.JanitorPosting, 1), "recruit a cleaner");
            store.Load();
            team = store.Data;
            Check(!store.Recovered && team.recruitmentPen == ZooStore.JanitorPosting &&
                store.HireCandidate(team.applicants[0]), "hire from persisted janitor posting");
            var cleaner = team.keepers.Single(k => k.IsJanitor);
            Check(team.RoomOwner(2) == cleaner && team.keepers.Count == store.KeeperSlots &&
                team.ActiveJanitors(now) == 1 && !team.CanTendEggs(cleaner, now) &&
                !store.AssignKeeper(cleaner, id) && team.KeeperFor(id) != cleaner, "specialists share staff capacity");
            now += 96 * Minute;
            Check(!cleaner.Strained(now - 1, team.RestSeconds) && cleaner.Strained(now, team.RestSeconds) &&
                cleaner.Stress(now + 24 * Minute, team.RestSeconds) == 100 && team.EmployeeSatisfaction(cleaner, now) < 60,
                "stress reduces satisfaction");
            using (block())
                Check(!store.SendOnLeave(cleaner) && team.ActiveJanitors(now) == 1, "leave rollback");
            Check(ZooKeeper.LeaveSeconds == 10 * Minute && store.SendOnLeave(cleaner) && !store.SendOnLeave(cleaner) && team.ActiveJanitors(now) == 0,
                "leave excludes duplicate requests and cleaning");
            store.Load();
            team = store.Data;
            cleaner = team.RoomOwner(2);
            Check(!store.Recovered && cleaner.OnLeave(now) && !cleaner.OnDuty(now), "persist leave");
            now += ZooKeeper.LeaveSeconds;
            Check(team.ActiveJanitors(now) == 1 && cleaner.Stress(now, team.RestSeconds) == 0,
                "automatic return starts refreshed");
            var first = team.KeeperFor(id);
            var layout = team.OfficeLayout();
            using (block())
                Check(!store.DismissEmployee(first) && team.RoomOwner(1) == first &&
                    team.OfficeLayout().SequenceEqual(layout), "dismissal rollback");
            Check(store.DismissEmployee(first) && !store.DismissEmployee(first) && team.KeeperFor(id) == null &&
                team.RoomOwner(2) == cleaner && team.RoomOwner(1) == null && team.BedroomReady(1) &&
                team.OfficeLayout().Length == layout.Length - 1, "dismiss only the selected employee");
            store.Load();
            team = store.Data;
            Check(!store.Recovered && team.RoomOwner(2)?.IsJanitor == true && team.RoomOwner(1) == null &&
                team.RecruitingRoom(id) == 1, "vacant room reusable without moving the remaining employee");
            Debug.Log("ZL_PERSONNEL PASS | janitor, shared slots, leave, recovery, dismissal and room ownership");
        }

        static void TestRecruitment(ZooStore store, string id, Func<FileStream> block, ref long now)
        {
            var data = store.Data;
            int firstDesk = ZooState.WorkstationIndex(0);
            var empty = data.OfficeLayout();
            Check(empty.Length == firstDesk && !empty.Any(p => p.placed) && !data.bedroomSetupDone &&
                !data.RoomLayout(1).Any(p => p.placed) && !data.RoomLayout(2).Any(p => p.placed) &&
                !data.CanUseFurniture(StaffFurniture.Workstation, 0), "empty bedroom and lounge");
            var required = OfficeFloor.InitialBedroom(1);
            foreach (var item in new[] { StaffFurniture.Bed, StaffFurniture.Desk, StaffFurniture.LoungeChair })
            {
                var incomplete = (OfficePose[])required.Clone();
                incomplete[(int)item] = default;
                Check(store.SaveRoomLayout(1, incomplete) && !data.bedroomSetupDone && !store.OpenRecruitment(id, 0) &&
                    store.NextRecruitDraw == 0 && data.Gold == 500, "require " + item + " before drawing");
            }
            using (block())
                Check(!store.SaveRoomLayout(1, required) && !data.bedroomSetupDone, "tutorial completion rolls back");
            Check(store.SaveRoomLayout(1, required) && data.bedroomSetupDone && data.BedroomReady(1), "room ready");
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
            var removed = data.RoomLayout(1);
            removed[(int)StaffFurniture.LoungeChair] = default;
            Check(data.bedroomSetupDone && store.SaveRoomLayout(1, removed) && !store.HireCandidate(batch[0]) &&
                data.applicants.Count == 3 && data.bedroomSetupDone && store.SaveRoomLayout(1, required),
                "hire checks room again after draw and completed guide does not reset");
            Check(!store.RefreshRecruitment(batch) && data.applicants == batch && data.diamonds == 0,
                "refresh needs diamonds");
            data.diamonds = 50;
            using (block())
                Check(!store.RefreshRecruitment(batch) && data.applicants == batch && data.diamonds == 50 &&
                    !store.CloseRecruitment(batch) && data.applicants == batch && data.recruitmentPen == id &&
                    !store.HireCandidate(batch[1]) && data.keepers.Count == 0 && data.applicants == batch &&
                    data.OfficeLayout().SequenceEqual(empty) &&
                    profiles.SequenceEqual(batch.Select(p => JsonUtility.ToJson(p))),
                    "failed refresh, dismissal and hire restore the original candidates");
            Check(store.RefreshRecruitment(batch) && data.diamonds == 0 && store.NextRecruitDraw == 1 &&
                data.applicants.Count == 3 && data.applicants.All(ZooKeeperTable.Current.Matches) &&
                !data.applicants.Select(p => p.name).Intersect(batch.Select(p => p.name)).Any() &&
                data.OfficeLayout().SequenceEqual(empty) &&
                !store.HireCandidate(batch[0]), "refresh replaces the three candidates but not the draw count");
            var chosen = data.applicants[1];
            chosen.grade = 3;
            Check(store.HireCandidate(chosen) && data.KeeperFor(id) == chosen && !store.HireCandidate(chosen) &&
                data.Gold == 500 - chosen.DailyWage && data.applicants.Count == 0, "the selected person joins with one wage");
            var furnished = data.OfficeLayout();
            Check(furnished.Length == firstDesk + 1 && !furnished[firstDesk].placed, "first hire receives one stored computer");
            Check(data.FieldPhase(chosen, now) >= 0 && data.FieldPhase(chosen, now + 20) < 0 &&
                data.FieldPhase(chosen, now + 60) >= 0 && data.FieldPhase(chosen, now + ZooVisits.SecondsPerDay / 2) < 0,
                "field work alternates with desk time and stops at rest");
            furnished[firstDesk] = OfficeFloor.At(StaffFurniture.Workstation, new Vector3(5, 0, 2), 1);
            Check(store.SaveOfficeLayout(furnished), "customize the desk before replacing its owner");
            Check(store.OpenRecruitment(id, 1) && data.Gold == 440 - chosen.DailyWage && data.applicants.All(p => p.name != chosen.name) &&
                !store.AssignKeeper(chosen, ""), "one paid replacement draw locks the incumbent until resolved");
            var lower = data.applicants[0];
            lower.grade = 1;
            using (block())
                Check(!store.HireCandidate(lower) && data.KeeperFor(id) == chosen && lower.shiftOrigin == 0 &&
                    data.applicants.Contains(lower) && data.Gold == 440 - chosen.DailyWage && data.OfficeLayout().SequenceEqual(furnished),
                    "failed replacement leaves both people and the desk intact");
            Check(store.HireCandidate(lower) && data.keepers.Single() == lower && chosen.grade == 3 &&
                lower.grade == 1 && lower.shiftOrigin == chosen.shiftOrigin && data.OfficeLayout().SequenceEqual(furnished),
                "replacement inherits the same customized desk and shift");
            Check(!store.OpenRecruitment(id, 2) && data.diamonds == 0 && store.NextRecruitDraw == 2,
                "insufficient diamonds cannot consume a draw");
            data.diamonds = 200;
            using (block())
                Check(!store.OpenRecruitment(id, 2) && data.diamonds == 200 && store.NextRecruitDraw == 2,
                    "failed paid draw restores diamonds");
            Check(store.OpenRecruitment(id, 2) && data.diamonds == 150 &&
                store.CloseRecruitment(data.applicants) && data.applicants.Count == 0 &&
                data.KeeperFor(id) == lower && store.NextRecruitDraw == 3 && data.OfficeLayout().SequenceEqual(furnished),
                "dismissal preserves employee, desk and draw cost");
            Check(store.OpenRecruitment(id, 3) && data.diamonds == 100 && store.NextRecruitDraw == 4,
                "fourth draw costs fifty diamonds");
            batch = data.applicants;
            Check(store.RefreshRecruitment(batch) && data.diamonds == 50 && !store.RefreshRecruitment(batch) &&
                store.CloseRecruitment(data.applicants) && store.NextRecruitDraw == 4,
                "last draw also supports refresh, only once per submitted list");
            store.Load();
            data = store.Data;
            int untilMidnight = (ZooVisits.MinutesPerDay - ZooVisits.Opens) * Minute;
            data.visits.AdvanceClock(untilMidnight - 1);
            Check(!store.Recovered && data.OfficeLayout().SequenceEqual(furnished) &&
                store.NextRecruitDraw == 4 && !store.OpenRecruitment(id, 4) &&
                !store.OpenRecruitment(id, 0) && data.diamonds == 50 && data.Gold == 440 - chosen.DailyWage - lower.DailyWage,
                "daily cap persists through the final tick before in-game midnight");
            data.visits.AdvanceClock(1);
            Check(store.NextRecruitDraw == 0 && !store.OpenRecruitment(id, 3) && store.OpenRecruitment(id, 0) &&
                data.diamonds == 50 && data.Gold == 440 - chosen.DailyWage - lower.DailyWage && store.NextRecruitDraw == 1,
                "Park midnight restores free draw and rejects yesterday's quote");
            Debug.Log("ZL_RECRUIT PASS | three candidates, explicit hire, refresh, dismissal, currency, game midnight and rollback");
        }
    }

    // Run in batch mode without -quit. ZooParkPreview creates and cleans up the sandbox.
    public static class KeeperOfficeFlowChecks
    {
        const string Key = "ProjectZ.Check.KeeperOffice";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static string Folder => SessionState.GetString("ProjectZ.ParkSample.Folder", "");
        static int stage, frames, lastFrame = -1;
        static ZooMapView view;
        static ZooHerd herd;
        static ZooKeeper keeper;
        static string pen;

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (Application.isBatchMode && SessionState.GetInt(Key, 0) != 0)
                EditorApplication.update += Update;
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
            try
            {
                SessionState.SetInt(Key, 1);
                Resume();
                ZooParkPreview.Start();
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Keeper office: " + test);
        }

        static T Field<T>(string id) => (T)typeof(ZooMapView).GetField(id, Private).GetValue(view);
        static void Invoke(string id) => typeof(ZooMapView).GetMethod(id, Private).Invoke(view, null);
        static Button ButtonFor(string id)
        {
            var go = GameObject.Find(id);
            Check(go && go.GetComponent<Button>(), "missing button " + id);
            return go.GetComponent<Button>();
        }

        static bool Visible(string action) => Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
            .Any(m => m.sharedMesh && m.name == "Uniform" && m.transform.parent &&
                m.transform.parent.name == keeper.name + " / " + action && m.GetComponent<MeshRenderer>().enabled);

        static void Update()
        {
            int state = SessionState.GetInt(Key, 0);
            if (state >= 2)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && Folder.Length == 0)
                    EditorApplication.Exit(state == 2 ? 0 : 1);
                return;
            }
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            if (++frames < 4) return;
            try
            {
                Check(Folder.Length > 0 && frames < 900, "sandbox missing or stalled at " + stage);
                string scene = SceneManager.GetActiveScene().name;
                if (stage == 0 && scene == "ZooMain")
                {
                    view = Object.FindFirstObjectByType<ZooMapView>();
                    if (!view) return;
                    herd = Field<ZooHerd>("herd");
                    Check((string)typeof(ZooStore).GetField("path", Private).GetValue(herd.Store) ==
                        Path.Combine(Folder, "ZooMain.json"), "refusing to access a real save");
                    pen = herd.Data.animals.First(a => a.Exhibited).habitatId;
                    Check(!herd.Data.bedroomSetupDone && Enumerable.Range(0, herd.Data.Bedrooms + 1)
                        .All(r => herd.Data.RoomLayout(r).All(p => !p.placed)), "furniture in new office");
                    Check(!herd.Store.OpenRecruitment(pen, 0), "hiring in empty room");
                    Invoke("OpenOffice");
                }
                else if (stage == 1 && scene == "ZooOffice")
                {
                    Check(Field<bool>("preparingBedroom") && Field<int>("officeZone") == 1, "missing tutorial");
                    var save = ButtonFor("Save layout");
                    for (int count = 0; count < 3; ++count)
                    {
                        var place = ButtonFor("Place essential");
                        Check(!save.IsInteractable() && place.IsInteractable() &&
                            Field<OfficePose[]>("officeDraft").Count(p => p.placed) == count, "placement " + count);
                        place.onClick.Invoke();
                    }
                    Check(save.IsInteractable(), "completed layout cannot be saved");
                    save.onClick.Invoke();
                }
                else if (stage == 2 && scene == "ZooOffice")
                {
                    var store = herd.Store;
                    Check(herd.Data.bedroomSetupDone && herd.Data.BedroomReady(1) &&
                        !herd.Data.BedroomReady(2) && store.OpenRecruitment(pen, 0), "first room save");
                    keeper = herd.Data.applicants[0];
                    herd.Data.goldUnits += keeper.DailyWage * 36000L;
                    var complete = herd.Data.RoomLayout(1);
                    foreach (var piece in new[] { StaffFurniture.Bed, StaffFurniture.Desk, StaffFurniture.LoungeChair })
                    {
                        var incomplete = (OfficePose[])complete.Clone();
                        incomplete[(int)piece] = default;
                        Check(store.SaveRoomLayout(1, incomplete) && !store.HireCandidate(keeper),
                            "accepted missing " + piece);
                    }
                    Check(store.SaveRoomLayout(1, complete) && store.HireCandidate(keeper) &&
                        herd.Data.OfficeLayout().All(p => !p.placed), "hire or unwanted lounge furniture");
                    Invoke("LeaveOffice");
                }
                else if (stage == 3 && scene == "ZooMain" && !Field<bool>("officeTransition"))
                {
                    if (!Visible("Visit")) return;
                    var target = herd.Pen(pen);
                    var anchor = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
                        .First(m => m.name == "Uniform" && m.transform.parent &&
                            m.transform.parent.name == keeper.name + " / Visit").transform.parent;
                    var gate = target.Region.transform.Find("Wildlife exhibit/Keeper gate");
                    Check(anchor && gate && gate.childCount == 2, "missing keeper or sliding entrance");
                    var at = target.Region.transform.InverseTransformPoint(anchor.position);
                    Check(target.Fits(at,.25f) && !target.InWater(at,0), "working keeper is inside the enclosure");
                    // Advance just this employee to paperwork without waiting on a wall clock.
                    keeper.careFrom = keeper.shiftOrigin = herd.Store.Now - 22;
                    foreach (var animal in herd.Data.animals.Where(a => a.habitatId == pen))
                        animal.autoCareFrom = keeper.careFrom;
                    Check(herd.Data.FieldPhase(keeper, herd.Store.Now) < 0, "office phase");
                    Invoke("OpenOffice");
                }
                else if (stage == 4 && scene == "ZooOffice")
                {
                    Check(!Field<bool>("preparingBedroom") && !Visible("Visit") && Visible("Work"),
                        "repeated tutorial or keeper not at desk");
                    Invoke("ShowStaffInfo");
                    ButtonFor("Employee 0").onClick.Invoke();
                    Check(Field<ZooKeeper>("officeFocus") == keeper &&
                        Field<Text>("profileStress").text.Count(c => c == '%') == 2, "stress and satisfaction on profile");
                    herd.Data.goldUnits = 0;
                    herd.Data.visits.AdvanceClock(ZooVisits.SecondsPerDay);
                    Check(herd.Store.SettleWages() && keeper.Unpaid, "simulate an unpaid shift");
                    Invoke("RefreshTeam");
                    Check(!ButtonFor("Pay wage").IsInteractable() && !GameObject.Find("Dismiss"),
                        "shortfall disables payment and dismissal");
                    herd.Data.goldUnits = keeper.wageDue * 36000L;
                    Invoke("RefreshTeam");
                    Check(ButtonFor("Pay wage").IsInteractable(), "sufficient balance enables settlement");
                    ButtonFor("Pay wage").onClick.Invoke();
                    Check(!keeper.Unpaid && herd.Data.Gold == 0 && !GameObject.Find("Pay wage"),
                        "office payment reactivates the employee exactly once");
                    ButtonFor("Send on leave").onClick.Invoke();
                    Check(!keeper.OnLeave(herd.Store.Now), "leave needs confirmation");
                    ButtonFor("Confirm hiring").onClick.Invoke();
                    Check(keeper.OnLeave(herd.Store.Now) && !ButtonFor("Send on leave").IsInteractable(), "on leave");
                }
                else if (stage == 5 && scene == "ZooOffice")
                {
                    ButtonFor("Dismiss").onClick.Invoke();
                    ButtonFor("Cancel hiring").onClick.Invoke();
                    Check(herd.Data.keepers.Contains(keeper), "cancel dismissal");
                    ButtonFor("Dismiss").onClick.Invoke();
                    ButtonFor("Confirm hiring").onClick.Invoke();
                    Check(!herd.Data.keepers.Contains(keeper) && herd.Data.KeeperFor(pen) == null, "fire and free assignment");
                    Invoke("LeaveOffice");
                }
                else if (stage == 6 && scene == "ZooMain" && !Field<bool>("officeTransition"))
                {
                    herd.Data.goldUnits = 5000 * 36000L;
                    for (int expansion = herd.Data.officeExpansion + 1; expansion <= ZooState.MaxOfficeExpansion; expansion++)
                        Check(herd.Store.ExpandOfficeFinished(expansion), "prepare office level " + (expansion + 1));
                    Check(herd.Data.Bedrooms == 10 && herd.Store.SaveRoomLayout(10, OfficeFloor.InitialBedroom(10)),
                        "prepare tenth bedroom");
                    Invoke("OpenOffice");
                }
                else if (stage == 7 && scene == "ZooOffice" && !Field<bool>("officeTransition"))
                {
                    var center = OfficeFloor.Bedroom(10).center;
                    typeof(ZooMapView).GetMethod("TapOfficeZone", Private).Invoke(view,
                        new object[] { new Vector3(center.x, 0, center.y) });
                    Check(Field<int>("officeZone") == 10 && Field<Text>("bedroomCaption").text.Contains("10 / 10"),
                        "tapping the far front room selects room ten");
                    ButtonFor("Next room").onClick.Invoke();
                    Check(Field<int>("officeZone") == 1, "next wraps to first bedroom");
                    ButtonFor("Previous room").onClick.Invoke();
                    Check(Field<int>("officeZone") == 10, "previous wraps to last bedroom");
                    Debug.Log("ZL_OFFICE_FLOW PASS | bedroom setup, hire, desk, leave, dismissal and tenth room navigation");
                    SessionState.SetInt(Key, 2);
                    EditorApplication.ExitPlaymode();
                }
                else return;
                ++stage;
                frames = 0;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                SessionState.SetInt(Key, 3);
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
