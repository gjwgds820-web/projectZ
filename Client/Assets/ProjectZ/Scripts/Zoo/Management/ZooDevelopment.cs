#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTZ_TEST_TOPUPS
using System;
using System.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        public bool TestSkip(long seconds, Func<string,bool> canView, Func<ZooKiosk,bool> canVisit,
            out ZooAwayReceipt receipt, ZooHarbor harbor = null, Func<string,ZooPen> pen = null)
        {
            receipt = default;
            if (seconds is < 1 or > 604800 || !Data.parkOpened || AwayPending || DeferHuntSales ||
                Data.testClockOffset < 0 || Data.testClockOffset > 315360000 - seconds || !Save()) return false;
            var prior = (Data.testClockOffset,Data.goldUnits,Data.settledAt,Data.shelterDebt,nextShelterCharge);
            var bills = Data.animals.Where(a=>a.Sheltered).Select(a=>(a,a.shelterBilledAt)).ToArray();
            awayFrom = Data.onlineThrough;
            Data.testClockOffset += seconds;
            bool saved = false;
            try
            {
                // Stage any charges with the advance and publish exactly one future snapshot.
                if (!BillShelter(false)) return false;
                saved = SettleAbsence(canView, canVisit, out receipt, harbor ? harbor.sailingSeconds : 15,
                    harbor ? harbor.dockSeconds : 30, harbor ? harbor.gapSeconds : 2, pen);
                return saved;
            }
            finally
            {
                if (!saved)
                {
                    (Data.testClockOffset,Data.goldUnits,Data.settledAt,Data.shelterDebt,nextShelterCharge) = prior;
                    foreach (var (animal, stamp) in bills) animal.shelterBilledAt = stamp;
                    awayFrom = 0;
                }
            }
        }

        public bool TestAnimalBoat() => Data.parkOpened && TraderAnimal == null && PrepareTradeOffer(new System.Random());

        public bool TestWallet(bool gems, int amount)
        {
            if (amount < 1 || amount > 10000000 || Data.NeedsLand) return false;
            if (!gems) return Trade(amount, () => {}, () => {});
            if (Data.diamonds > long.MaxValue - amount) return false;
            return Trade(0, () => Data.diamonds += amount, () => Data.diamonds -= amount);
        }

        public bool TestHatch(int number)
        {
            if (number < 0 || number > ZooIncubator.MaxCount || Data.NurseryKeeper == null) return false;
            var selected = Data.incubators.Where(unit => unit.Occupied && !unit.Ready(Now) &&
                (number == 0 || unit.bay == number)).Select(unit => (unit, delta:unit.RemainingTaps(Now))).ToArray();
            if (selected.Length == 0) return false;
            return Trade(0, () => { foreach (var x in selected) x.unit.AddTap(x.delta); },
                () => { foreach (var x in selected) x.unit.AddTap(-x.delta); });
        }
    }

    public sealed partial class ZooVisitors
    {
        internal bool TestPassengers()
        {
            if (parties.Exists(p => p.stage is Stage.Ramp or Stage.Counter or Stage.Embark) ||
                !Operating || !data.OpenNow || hunting || !herd.Data.parkOpened || data.pendingOpening ||
                herd.Data.Gold < data.ops.Fare(data.port)) return false;
            long next = Math.Max(data.voyage, Harbor.VisitIndex) + 1;
            // Force only the travel leg. The normal gate, manifests, fares and reviews still run.
            var old = data.CopyTraffic();
            Harbor.SetService(true);
            Harbor.SetLevel(data.port);
            Harbor.ResumeVisit(next * Harbor.VisitSeconds);
            Harbor.RecordVisit(data);
            if (!Harbor.Docked || data.voyage != next || !herd.Store.PayFerry(next,data.ship))
            {
                data.RestoreTraffic(old);
                Harbor.RestoreVisit(data);
                return false;
            }
            data.sailingWhileAway = 0;
            unloading = next;
            seat = data.issued;
            releaseIn = boardIn = 0;
            if (seat < data.PassengerLimit) Unload();
            return true;
        }
    }
}
#endif
