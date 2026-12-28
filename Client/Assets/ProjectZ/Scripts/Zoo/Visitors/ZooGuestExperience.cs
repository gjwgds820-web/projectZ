using System;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooVisitors
    {
        internal bool Foreground = true;
        internal Transform AnimalCarrier(bool aquatic)
        {
            var ship = new GameObject("Animal transport").transform;
            ship.SetParent(Harbor.transform, false);
            art.AddCargoDeck(ship, aquatic);
            return ship;
        }
        internal Transform StreetProp(bool bin) => art.StreetObject(root, bin);
        internal int LatestReview { get; private set; }
        internal Vector3 ReviewLocation { get; private set; }
        internal float ReviewUntil { get; private set; }

        void TickParkServices(double from, double dt)
        {
            if (dt <= 0) return;
            if ((long)(from / ZooVisits.SecondsPerDay) != (long)(data.playSeconds / ZooVisits.SecondsPerDay) &&
                (!herd.Store.SettleKioskRent() || !herd.Store.SettleWages())) failed();
            if ((long)from != (long)data.playSeconds)
            {
                long now = herd.Store.Now;
                herd.Store.AdvanceAnimalNeeds(from, data.playSeconds, now);
                if (data.ops.litter.Count != 0)
                    data.ops.Sweep((long)data.playSeconds - (long)from, herd.Data.ActiveJanitors(now));
            }
            if (herd.Store.TraderAnimal != null && !herd.Store.TraderPresented && data.DayNumber > herd.Store.TraderOfferDay)
                herd.Store.DeclineTradingBoat();
            if (Foreground && data.MinuteOfDay == 8 * 60 &&
                from < (Math.Floor(data.playSeconds / ZooVisits.SecondsPerDay) * ZooVisits.SecondsPerDay +
                    ZooVisits.SecondsPerDay - 60 * ZooVisits.SecondsPerMinute))
                herd.Store.RollTradingBoat();
        }

        void DropLitter(Party p)
        {
            p.checkedLitter = true;
            var rng = new System.Random(unchecked((int)p.trip * 14561 + p.seat));
            for (int i = 0; i < p.Count; i++)
                data.ops.Drop(p.pos + Vector3.right * (i * .7f), rng.Next(100));
        }

        // Live parties are transient. Complete the outstanding paid seats once when
        // restoring a park, without retroactively rating pre-update admissions.
        void ResumeReviews()
        {
            var ops = data.ops;
            if (ops.pendingReviews == 0) return;
            var random = new System.Random(unchecked((int)data.admissions * 7919));
            var quality = herd.Data.Conditions(herd.Store.Now);
            int seats = ops.pendingReviews;
            ops.pendingReviews = 0;
            while (seats > 0)
            {
                int copies = Math.Max(1, seats / 256);
                ops.Review(quality, random.Next(100), copies);
                seats -= copies;
            }
        }

        void ReviewVisit(Party party)
        {
            if (party.setPass == null || party.reviewed) return;
            party.reviewed = true;
            data.ops.pendingReviews = Math.Max(0, data.ops.pendingReviews - party.Count);
            if (!party.checkedLitter) DropLitter(party);
            var quality = herd.Data.Conditions(herd.Store.Now);
            var rng = new System.Random(unchecked((int)party.trip * 7829 + party.seat));
            for (int i = 0; i < party.Count; i++)
                LatestReview = data.ops.Review(quality, rng.Next(100));
            if (hunting) return;
            ReviewLocation = party.pos + Vector3.up * 1.8f;
            ReviewUntil = Time.unscaledTime + 2.6f;
        }
    }
}
