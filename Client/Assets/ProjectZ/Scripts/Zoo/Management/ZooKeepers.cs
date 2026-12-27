using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooKeeper
    {
        public string rosterId, name;
        public bool female;
        public int style, grade;
        public HabitatEnvironment specialty;
        public string habitatId = "";
        public long shiftOrigin, careFrom, cycleStart;
        public int Points => grade * 5;
        internal const long Shift = 12 * 60 * 60;
        public static int CareMinutes(int grade) => grade switch
        {
            1 => 20, 2 => 15, 3 => 10,
            _ => throw new ArgumentOutOfRangeException(nameof(grade))
        };
        public int MinutesIn(HabitatEnvironment habitat, int reduction = 0) =>
            Math.Max(1, CareMinutes(grade) * (specialty == habitat ? 4 : 5) / 5 - reduction);
        public bool CanPet => grade >= 2;
        public bool HasRelief => grade == 3;
        // Derive stress from the saved work cycle so rest also counts while the app is closed.
        const long StressLimit = 10 * 3600;
        public int Stress(long now, long rest)
        {
            if (now < shiftOrigin || string.IsNullOrEmpty(habitatId)) return 0;
            long phase = now - CycleAt(now, rest);
            return phase < Shift ? (int)Math.Min(100L, phase * 100 / StressLimit) :
                (int)Math.Min(99L, (Shift + rest - phase) * 100 / rest);
        }
        public bool Strained(long now, long rest) => OnDuty(now, rest) && Stress(now, rest) == 100;
        internal long CycleAt(long now, long rest)
        {
            long origin = Math.Max(shiftOrigin, cycleStart);
            return origin + Math.Max(0, now - origin) / (Shift + rest) * (Shift + rest);
        }
        public bool OnDuty(long now, long rest = Shift) => now >= shiftOrigin && now - CycleAt(now, rest) < Shift;
        public long ShiftLeft(long now, long rest = Shift)
        {
            long elapsed = Math.Max(0, now - CycleAt(now, rest));
            return (elapsed < Shift ? Shift : Shift + rest) - elapsed;
        }

        static int LevelBonus(int level) => Math.Min(9, Math.Max(1, level)) - 1;
        public static int SkilledChance(int level) => 18 + 3 * LevelBonus(level);
        public static int ChiefChance(int level) => 1 + LevelBonus(level) / 4;
        public static int GradeFor(int level, int roll)
        {
            if (roll < 0 || roll >= 100) throw new ArgumentOutOfRangeException(nameof(roll));
            int chief = ChiefChance(level);
            return roll < chief ? 3 : roll < chief + SkilledChance(level) ? 2 : 1;
        }

        internal bool ValidPerson => grade >= 1 && grade <= 3 && style >= 0 && style < 10000 &&
            !string.IsNullOrWhiteSpace(name) && name.Length <= 12 &&
            (specialty == HabitatEnvironment.Grassland || specialty == HabitatEnvironment.Forest ||
             specialty == HabitatEnvironment.Waterside);
    }

    public sealed partial class ZooState
    {
        public List<ZooKeeper> keepers = new();
        public List<ZooKeeper> applicants = new();
        public string recruitmentPen = "";
        public long recruitmentDay;
        public int recruitDraws, recruitmentLevel;

        public ZooKeeper KeeperFor(string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (var keeper in keepers)
                    if (keeper.habitatId == id) return keeper;
            return null;
        }
        public bool OnDuty(string id, long now) => KeeperFor(id)?.OnDuty(now, RestSeconds) == true;

        // Both scenes project the same shift, including after a pause or reassignment.
        // A 30-second round straddles each minute boundary, then 30 seconds of
        // paperwork. Only AutoCare commits a meal or affection change.
        public int FieldPhase(ZooKeeper keeper, long now)
        {
            if (keeper == null || string.IsNullOrEmpty(keeper.habitatId) || !keeper.OnDuty(now, RestSeconds)) return -1;
            long start = Math.Max(keeper.CycleAt(now, RestSeconds), keeper.careFrom);
            if (now < start) return -1;
            bool populated = false;
            foreach (var animal in animals)
            {
                if (!animal.Exhibited || animal.habitatId != keeper.habitatId) continue;
                populated = true;
                if (animal.lastMealAt >= start && animal.lastMealAt <= now && animal.lastMealAt == animal.autoCareFrom)
                    start = animal.lastMealAt;
            }
            if (!populated) return -1;
            int t = (int)((now - start + 15) % 60);
            return t < 30 ? t : -1;
        }
    }

    public sealed partial class ZooStore
    {
        readonly Random recruitmentRandom = new Random();
        public const int RecruitGold = 60;
        public const int RecruitGems = 50;
        public const int RefreshGems = 50;
        public const int DailyDraws = 4;
        public int KeeperSlots => Data.IsInstalled(MapFacilityKind.StaffOffice)
            ? Math.Min(habitats.Values.Count(Data.IsOpen), Math.Max(Data.keepers.Count, ZooState.BedroomsAt(ZooState.MaxOfficeExpansion)))
            : 0;
        // Daily opening quota follows Korea Standard Time, independent of the device time zone.
        static long RecruitmentDay(long seconds) => seconds / 86400 + (seconds % 86400 >= 15 * 3600 ? 1 : 0);
        public int NextRecruitDraw => Data.recruitmentDay == RecruitmentDay(Now) ? Data.recruitDraws : 0;

        bool ValidKeepers(ZooState s)
        {
            if (s.keepers == null || s.keepers.Count > habitats.Values.Count(s.IsOpen)) return false;
            var occupied = new HashSet<string>();
            var names = new HashSet<string>();
            var rosterIds = new HashSet<string>();
            bool UniquePerson(ZooKeeper person) => person.ValidPerson && names.Add(person.name) &&
                (string.IsNullOrEmpty(person.rosterId) || rosterIds.Add(person.rosterId));
            foreach (var employee in s.keepers)
            {
                if (employee == null || employee.grade < 1 || employee.grade > 3 ||
                    employee.shiftOrigin <= 0 || employee.shiftOrigin > s.settledAt || employee.habitatId == null ||
                    employee.cycleStart != 0 && (employee.cycleStart < employee.shiftOrigin || employee.cycleStart > s.settledAt) ||
                    employee.careFrom != 0 && (employee.careFrom < employee.shiftOrigin || employee.careFrom > s.settledAt))
                    return false;
                if (s.version >= 10 && !UniquePerson(employee)) return false;
                string id = employee.habitatId;
                if (id.Length > 0 && (!occupied.Add(id) || !habitats.TryGetValue(id, out var region) || !s.IsOpen(region)))
                    return false;
            }
            if (s.version < 10) return true;
            if (s.recruitmentDay < 0 || s.recruitmentDay > RecruitmentDay(s.settledAt) ||
                s.recruitDraws < 0 || s.recruitDraws > DailyDraws || s.applicants == null) return false;
            if (s.applicants.Count == 0) return string.IsNullOrEmpty(s.recruitmentPen) && s.recruitmentLevel == 0;
            return s.applicants.Count == 3 && s.recruitDraws > 0 && s.recruitmentLevel > 0 &&
                !string.IsNullOrEmpty(s.recruitmentPen) && habitats.TryGetValue(s.recruitmentPen, out var pen) &&
                s.IsOpen(pen) && s.IsInstalled(MapFacilityKind.StaffOffice) &&
                s.applicants.All(a => a != null && UniquePerson(a) && a.shiftOrigin == 0 &&
                    a.careFrom == 0 && a.cycleStart == 0 && string.IsNullOrEmpty(a.habitatId));
        }

        bool CanStaff(string id) => !string.IsNullOrEmpty(id) && habitats.TryGetValue(id, out var region)
            && Data.IsOpen(region) && Data.KeeperFor(id) == null;

        public bool AssignKeeper(ZooKeeper employee, string id)
        {
            if (Data.applicants.Count != 0 || employee == null || !Data.keepers.Contains(employee) ||
                employee.habitatId == id || (id != "" && !CanStaff(id))) return false;
            string from = employee.habitatId;
            long previousCare = employee.careFrom;
            return Trade(0, () =>
            {
                employee.habitatId = id;
                employee.careFrom = Now;
            }, () =>
            {
                employee.habitatId = from;
                employee.careFrom = previousCare;
            });
        }

        public bool CanRecruit(ZooKeeper current) => current != null &&
            Data.KeeperFor(current.habitatId) == current && Data.keepers.Count == KeeperSlots;

        bool HiringAt(string id) => Data.BedroomReady(Data.RecruitingRoom(id)) &&
            (CanRecruit(Data.KeeperFor(id)) || Data.keepers.Count < KeeperSlots && CanStaff(id));

        List<ZooKeeper> DrawApplicants(int level) =>
            ZooKeeperTable.Current.Draw(level, recruitmentRandom, Data.keepers, Data.applicants);

        // Charge for the three-person list. Choosing a person never rolls again or charges twice.
        public bool OpenRecruitment(string habitatId, int expectedDraw)
        {
            long day = RecruitmentDay(Now);
            int draw = day == Data.recruitmentDay ? Data.recruitDraws : 0;
            if (Data.applicants.Count != 0 || !HiringAt(habitatId) || expectedDraw != draw || draw >= DailyDraws)
                return false;
            int gold = draw == 1 ? RecruitGold : 0;
            int gems = draw >= 2 ? RecruitGems : 0;
            if (Data.diamonds < gems || Data.Gold < gold) return false;
            int level = Data.Management(Now).Level;
            var batch = DrawApplicants(level);
            if (batch == null) return false;
            var before = (Data.recruitmentDay, Data.recruitDraws, Data.diamonds, Data.applicants, Data.recruitmentPen, Data.recruitmentLevel);
            return Trade(-gold, () =>
            {
                Data.recruitmentDay = day;
                Data.recruitDraws = draw + 1;
                Data.diamonds -= gems;
                Data.applicants = batch;
                Data.recruitmentPen = habitatId;
                Data.recruitmentLevel = level;
            }, () => (Data.recruitmentDay, Data.recruitDraws, Data.diamonds, Data.applicants, Data.recruitmentPen, Data.recruitmentLevel) = before);
        }

        public bool RefreshRecruitment(List<ZooKeeper> expected)
        {
            if (expected != Data.applicants || expected.Count != 3 || Data.diamonds < RefreshGems ||
                !HiringAt(Data.recruitmentPen)) return false;
            int prior = Data.recruitmentLevel;
            int level = Data.Management(Now).Level;
            var batch = DrawApplicants(level);
            if (batch == null) return false;
            return Trade(0, () =>
            {
                Data.diamonds -= RefreshGems;
                Data.applicants = batch;
                Data.recruitmentLevel = level;
            }, () =>
            {
                Data.diamonds += RefreshGems;
                Data.applicants = expected;
                Data.recruitmentLevel = prior;
            });
        }

        public bool CloseRecruitment(List<ZooKeeper> expected) => expected == Data.applicants &&
            expected.Count == 3 && FinishRecruitment(null);

        public bool HireCandidate(ZooKeeper candidate) => candidate != null && Data.applicants.Contains(candidate) &&
            HiringAt(Data.recruitmentPen) && FinishRecruitment(candidate);

        bool FinishRecruitment(ZooKeeper candidate)
        {
            var batch = Data.applicants;
            string id = Data.recruitmentPen;
            int level = Data.recruitmentLevel;
            var old = Data.KeeperFor(id);
            int index = old != null ? Data.keepers.IndexOf(old) : -1;
            // A replacement inherits the same employee slot, including a moved or stored desk.
            var previous = Data.officePoses;
            bool previousSchema = Data.officeStaffLayout;
            var next = candidate != null && old == null ? Data.WithNewWorkstation() : null;
            long now = Now;
            return Trade(0, () =>
            {
                Data.applicants = new List<ZooKeeper>();
                Data.recruitmentPen = "";
                Data.recruitmentLevel = 0;
                if (candidate == null) return;
                candidate.habitatId = id;
                candidate.shiftOrigin = old?.shiftOrigin ?? now;
                candidate.cycleStart = old?.cycleStart ?? 0;
                candidate.careFrom = now;
                if (old == null)
                {
                    Data.keepers.Add(candidate);
                    Data.officePoses = next;
                    Data.officeStaffLayout = true;
                }
                else Data.keepers[index] = candidate;
            }, () =>
            {
                Data.applicants = batch;
                Data.recruitmentPen = id;
                Data.recruitmentLevel = level;
                if (candidate == null) return;
                candidate.habitatId = "";
                candidate.shiftOrigin = candidate.careFrom = candidate.cycleStart = 0;
                if (old == null)
                {
                    Data.keepers.Remove(candidate);
                    Data.officePoses = previous;
                    Data.officeStaffLayout = previousSchema;
                }
                else Data.keepers[index] = old;
            });
        }
    }
}
