using System;
using System.Linq;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        public int ActiveJanitors(long now)
        {
            if (!IsInstalled(MapFacilityKind.StaffOffice)) return 0;
            int count = 0;
            foreach (var person in keepers)
                if (person.IsJanitor && person.OnDuty(now, RestSeconds)) ++count;
            return count;
        }

        public ZooKeeper NurseryKeeper
        {
            get
            {
                foreach (var person in keepers)
                    if (person.IsIncubating) return person;
                return null;
            }
        }

        public bool HasIncubatingEggs => Array.Exists(incubators, unit => unit.Occupied);

        // The current (or next) work shift may fall entirely outside nursery hours.
        // Rest bonuses can move the next shift, so check its actual start each time.
        public bool HasDaylightShift(ZooKeeper person, long now)
        {
            if (person == null) return false;
            long rest = RestSeconds;
            long start = person.CycleAt(now, rest);
            if (now - start >= ZooKeeper.Shift) start += ZooKeeper.Shift + rest;
            const int day = ZooVisits.SecondsPerDay;
            const int open = (ZooVisits.Closes - ZooVisits.Opens) * ZooVisits.SecondsPerMinute;
            long phase = ((long)visits.playSeconds + (start - now)) % day;
            if (phase < 0) phase += day;
            return phase < open || phase + ZooKeeper.Shift > day;
        }

        public bool CanTendEggs(ZooKeeper person, long now) =>
            person != null && !person.Unpaid && !person.IsJanitor && !person.OnLeave(now) && keepers.Contains(person) &&
            applicants.Count == 0;
    }

    public sealed partial class ZooStore
    {
        // Candidate lists for office roles do not reserve an enclosure.
        public const string JanitorPosting = "@janitor";
        public const string StandbyPosting = "@office";
        internal static bool IsOfficePosting(string id) => id == JanitorPosting || id == StandbyPosting;

        bool Manages(ZooKeeper person) => person != null && !person.Unpaid && Data.keepers.Contains(person) &&
            Data.IsInstalled(MapFacilityKind.StaffOffice) && Data.applicants.Count == 0;

        public bool SendOnLeave(ZooKeeper person)
        {
            long now = Now;
            if (!Manages(person) || person.OnLeave(now) || now > long.MaxValue - ZooKeeper.LeaveSeconds) return false;
            var old = (person.leaveUntil, person.cycleStart, person.careFrom);
            return ChangeStaffSchedule(now, () =>
            {
                person.leaveUntil = now + ZooKeeper.LeaveSeconds;
                person.cycleStart = person.careFrom = now;
            }, () => (person.leaveUntil, person.cycleStart, person.careFrom) = old);
        }

        public bool DismissEmployee(ZooKeeper person)
        {
            if (!Manages(person) || person.IsIncubating && Data.HasIncubatingEggs) return false;
            int index = Data.keepers.IndexOf(person);
            var originalRooms = Data.keepers.Select(k => k.bedroom).ToArray();
            var old = (Data.officePoses, Data.officeStaffLayout);
            var before = Data.OfficeLayout();
            int removed = ZooState.WorkstationIndex(index);
            var after = new OfficePose[before.Length - 1];
            Array.Copy(before, after, removed);
            Array.Copy(before, removed + 1, after, removed, after.Length - removed);
            return Trade(0, () =>
            {
                foreach (var member in Data.keepers) member.bedroom = Data.EmployeeRoom(member);
                Data.keepers.RemoveAt(index);
                Data.officePoses = after;
                Data.officeStaffLayout = true;
            }, () =>
            {
                Data.keepers.Insert(index, person);
                for (int i = 0; i < originalRooms.Length; ++i) Data.keepers[i].bedroom = originalRooms[i];
                (Data.officePoses, Data.officeStaffLayout) = old;
            });
        }
    }
}
