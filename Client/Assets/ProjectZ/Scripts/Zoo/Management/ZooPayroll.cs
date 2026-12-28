using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        // Settle in roster order. A shortfall suspends only that employee, and
        // locks one invoice until the player pays it in the office.
        sealed class Payroll
        {
            readonly ZooState park;
            readonly List<(ZooKeeper person, int day, int due)> before = new();
            Action restoreEggs;

            public Payroll(ZooState park)
            {
                this.park = park;
                foreach (var person in park.keepers)
                    before.Add((person, person.wageDay, person.wageDue));
            }

            public void Rollback()
            {
                foreach (var record in before)
                    (record.person.wageDay, record.person.wageDue) = (record.day, record.due);
                restoreEggs?.Invoke();
            }

            public long Bill(int day, long now, long budget)
            {
                long paid = 0;
                foreach (var person in park.keepers)
                {
                    if (person.Unpaid || person.wageDay >= day) continue;
                    person.wageDay = day;
                    int price = person.DailyWage;
                    if (price <= budget - paid)
                    {
                        paid += price;
                        continue;
                    }
                    // Preserve actual staffed daylight before suspending a shared nursery.
                    if (person.IsIncubating)
                        foreach (var unit in park.incubators) restoreEggs += unit.Checkpoint(now);
                    person.wageDue = price;
                }
                return paid;
            }
        }

        // Zero dates are staff recruited before payroll existed. Do not
        // retroactively charge for any date through their last save.
        void InitializeWages()
        {
            foreach (var person in Data.keepers)
                if (person.wageDay == 0) person.wageDay = Data.visits.DayNumber;
        }

        public bool SettleWages()
        {
            InitializeWages();
            int through = Data.visits.KioskDay;
            int paidThrough = through;
            foreach (var person in Data.keepers)
                if (!person.Unpaid) paidThrough = Math.Min(paidThrough, person.wageDay);
            if (paidThrough == through) return true;

            var payroll = new Payroll(Data);
            long paid = 0;
            while (paidThrough < through)
            {
                long amount = payroll.Bill(++paidThrough, Now, Data.Gold - paid);
                paid += amount;
                if (amount == 0 && !Data.keepers.Exists(k => !k.Unpaid && k.wageDay < through)) break;
            }
            Data.goldUnits -= paid * 36000L;
            if (Save()) return true;
            Data.goldUnits += paid * 36000L;
            payroll.Rollback();
            return false;
        }

        public bool PayWage(ZooKeeper person)
        {
            if (person == null || !person.Unpaid || !Data.keepers.Contains(person)) return false;
            long now = Now;
            var prior = (person.wageDay, person.wageDue, person.careFrom);
            return ChangeStaffSchedule(now, () =>
            {
                person.wageDay = Data.visits.DayNumber;
                person.wageDue = 0;
                // Never replay rounds that fell inside the unpaid interval.
                person.careFrom = now;
            }, () => (person.wageDay, person.wageDue, person.careFrom) = prior, person.wageDue);
        }
    }
}
