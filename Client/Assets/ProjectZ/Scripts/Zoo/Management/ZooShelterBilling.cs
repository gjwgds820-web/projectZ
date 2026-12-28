using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        public long shelterDebt;
        // Carry half a gold when an odd sale has been split. The next odd sale completes it.
        public bool shelterHalfGold;
    }

    public sealed partial class ZooStore
    {
        const long ShelterDay = ZooVisits.SecondsPerDay;
        long nextShelterCharge;

        public int DailyShelterFee(ZooAnimal animal) => ShelterFee(animal);
        public int DailyShelterTotal
        {
            get
            {
                int total = 0;
                foreach (var animal in Data.animals)
                    if (animal.Sheltered) total += DailyShelterFee(animal);
                return total;
            }
        }

        // Called on load, resume and the live clock, and before changing residence.
        // Each admission renews every 24 game hours, independent of the opening time.
        public bool SettleShelterFees() => BillShelter(true);

        bool BillShelter(bool publish)
        {
            long now = Now;
            if (now < nextShelterCharge) return true;
            long next = long.MaxValue, due = 0;
            List<(ZooAnimal resident, long prior)> renewals = null;
            foreach (var a in Data.animals)
            {
                if (!a.Sheltered) continue;
                long elapsed = now - a.shelterBilledAt;
                long days = elapsed / ShelterDay;
                if (days > 0)
                {
                    int fee = DailyShelterFee(a);
                    if (days > (long.MaxValue - due) / fee) return false;
                    due += days * fee;
                    renewals ??= new();
                    renewals.Add((a, a.shelterBilledAt));
                }
                long boundary = a.shelterBilledAt + days * ShelterDay;
                if (boundary <= long.MaxValue - ShelterDay) next = Math.Min(next, boundary + ShelterDay);
            }
            if (renewals == null) { nextShelterCharge = next; return true; }
            long paid = Math.Min(due, Data.Gold);
            if (due - paid > long.MaxValue - Data.shelterDebt) return false;
            var before = (Data.goldUnits, Data.shelterDebt, Data.settledAt);
            foreach (var (animal, prior) in renewals)
                animal.shelterBilledAt = prior + (now - prior) / ShelterDay * ShelterDay;
            Data.Settle(now);
            Data.goldUnits -= paid * 36000L;
            Data.shelterDebt += due - paid;
            if (!publish || Save())
            {
                nextShelterCharge = next;
                return true;
            }
            foreach (var (animal, prior) in renewals) animal.shelterBilledAt = prior;
            (Data.goldUnits, Data.shelterDebt, Data.settledAt) = before;
            return false;
        }

        public bool PayShelterDebt()
        {
            if (!SettleShelterFees()) return false;
            long payment = Math.Min(Data.Gold, Data.shelterDebt);
            if (payment == 0) return false;
            return SaveWithShelterPayment(payment, Data.shelterHalfGold);
        }

        // Only realized visitor revenue participates. Donations, adoption, refunds and
        // deferred hunt sales must not be withheld a second time.
        bool SaveOperatingIncome(long gross, out long withheld)
        {
            withheld = 0;
            if (Data.shelterDebt == 0 || gross <= 0) return Save();
            long split = gross + (Data.shelterHalfGold ? 1 : 0);
            long payment = Math.Min(Data.shelterDebt, split / 2);
            if (!SaveWithShelterPayment(payment, (split & 1) != 0)) return false;
            withheld = payment;
            return true;
        }

        // Callers stage gross revenue first and undo it if this entire snapshot fails.
        bool SaveWithShelterPayment(long payment, bool carry)
        {
            var before = (Data.goldUnits, Data.shelterDebt, Data.shelterHalfGold);
            Data.goldUnits -= payment * 36000L;
            Data.shelterDebt -= payment;
            Data.shelterHalfGold = Data.shelterDebt > 0 && carry;
            if (Save()) return true;
            (Data.goldUnits, Data.shelterDebt, Data.shelterHalfGold) = before;
            return false;
        }
    }
}
