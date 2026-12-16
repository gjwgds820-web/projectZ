using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooKeeper
    {
        public int grade;
        public string habitatId = "";
        public long shiftOrigin;
        public int Points => grade * 5;

        const long Shift = 12 * 60 * 60;

        // Each employee keeps the same work/rest cycle even while unassigned.
        public bool OnDuty(long now) => now >= shiftOrigin && (now - shiftOrigin) % (2 * Shift) < Shift;
        public long ShiftLeft(long now) => Shift - (now > shiftOrigin ? now - shiftOrigin : 0) % Shift;

        static int ChanceBonus(int level) => 3 * Math.Min(8, Math.Max(1, level) - 1);
        public static int SkilledChance(int level) => 18 + ChanceBonus(level);
        public static int ChiefChance(int level) => 2 + ChanceBonus(level);

        public static int GradeFor(int level, int roll)
        {
            if (roll < 0 || roll >= 100) throw new ArgumentOutOfRangeException(nameof(roll));
            int chief = ChiefChance(level);
            if (roll < chief) return 3;
            return roll < chief + SkilledChance(level) ? 2 : 1;
        }
    }

    public sealed partial class ZooState
    {
        public List<ZooKeeper> keepers = new();
        public int HireCost => keepers.Count == 0 ? 0 : 60;

        public ZooKeeper KeeperFor(string id) => string.IsNullOrEmpty(id) ? null :
            keepers.Find(employee => employee.habitatId == id);
        public bool OnDuty(string id, long now) => KeeperFor(id)?.OnDuty(now) == true;
    }

    public sealed partial class ZooStore
    {
        public int KeeperSlots => Data.IsInstalled(MapFacilityKind.StaffOffice) ? habitats.Values.Count(Data.IsOpen) : 0;

        bool ValidKeepers(ZooState s)
        {
            // During load the snapshot has not yet been published as Data.
            if (s.keepers == null || s.keepers.Count > habitats.Values.Count(s.IsOpen)) return false;
            var occupied = new HashSet<string>();
            foreach (var employee in s.keepers)
            {
                if (employee == null || employee.grade < 1 || employee.grade > 3 ||
                    employee.shiftOrigin <= 0 || employee.shiftOrigin > s.settledAt || employee.habitatId == null)
                    return false;
                string id = employee.habitatId;
                if (id.Length > 0 && (!occupied.Add(id) || !habitats.TryGetValue(id, out var region) || !s.IsOpen(region)))
                    return false;
            }
            return true;
        }

        bool CanStaff(string id) => !string.IsNullOrEmpty(id) && habitats.TryGetValue(id, out var region)
            && Data.IsOpen(region) && Data.KeeperFor(id) == null;

        public bool HireKeeper(string habitatId, int roll)
        {
            int cost = Data.HireCost;
            if (roll < 0 || roll >= 100 || Data.keepers.Count >= KeeperSlots ||
                Data.Gold < cost || !CanStaff(habitatId)) return false;

            long now = Now, previous = Data.settledAt;
            var employee = new ZooKeeper
            {
                grade = ZooKeeper.GradeFor(Data.Management(now).Level, roll),
                habitatId = habitatId,
                shiftOrigin = now
            };
            return Trade(-cost, () =>
            {
                Data.Settle(now);
                Data.keepers.Add(employee);
            }, () =>
            {
                Data.keepers.Remove(employee);
                Data.settledAt = previous;
            });
        }

        public bool AssignKeeper(ZooKeeper employee, string id)
        {
            if (employee == null || !Data.keepers.Contains(employee) || employee.habitatId == id ||
                (id != "" && !CanStaff(id))) return false;

            string from = employee.habitatId;
            long previous = Data.settledAt;
            return Trade(0, () =>
            {
                Data.Settle(Now);
                employee.habitatId = id;
            }, () =>
            {
                employee.habitatId = from;
                Data.settledAt = previous;
            });
        }
    }
}
