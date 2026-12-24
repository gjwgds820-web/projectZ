using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        // The last wall-clock instant accounted for by the game clock. Independent
        // from settledAt, which also changes for inventory and shelter operations.
        public long onlineThrough;
    }

    public struct ZooAwayReceipt
    {
        public long seconds, visitors, tickets, shops, feed, shelterPayment;
        public int hungry, stressed, cared;
        public long Total => tickets + shops + feed;
    }

    public sealed partial class ZooStore
    {
        long awayFrom;
        public bool AwayPending => awayFrom > 0;

        void RestoreOfflineClock()
        {
            awayFrom = Data.parkOpened ? Data.onlineThrough : 0;
            foreach (var animal in Data.animals)
            {
                if (!animal.Exhibited || animal.lastMealAt != 0) continue;
                // Grandfather existing animals with a full meter. A migration
                // may save immediately, before the first simulation frame.
                Data.Settle(Now);
                animal.lastMealAt = Data.settledAt;
            }
        }

        void StampOnlineClock()
        {
            if (!Data.parkOpened || AwayPending) return;
            Data.Settle(Now);
            Data.onlineThrough = Data.settledAt;
        }

#if UNITY_EDITOR
        // Simulate a closed game for the deterministic offline economy checks.
        // Live sessions start an absence only via RestoreOfflineClock on load.
        public bool BeginAbsence()
        {
            if (!Data.parkOpened || AwayPending) return true;
            bool saved = Save();
            awayFrom = saved ? Data.onlineThrough : Now;
            return saved;
        }

#endif
        public bool SettleAbsence(Func<string, bool> canView, Func<ZooKiosk, bool> canVisit,
            out ZooAwayReceipt result, double authoredLeg = 15, double dock = 30, double gap = 2,
            Func<string, ZooPen> penFor = null)
        {
            result = default;
            if (!SettleShelterFees()) return false;
            if (!AwayPending) return true;
            long now = Now, from = awayFrom;
            if (now <= from || !Data.parkOpened) { awayFrom = 0; return true; }
            if (now > long.MaxValue - ZooCare.Duration * 2L || authoredLeg < 1 || dock < 1 || gap < 0) return false;
            var before = Data.visits.CopyTraffic();
            var trip = new AwayBusiness(Data, canView, canVisit, authoredLeg, dock, gap, penFor);
            if (!trip.Calculate(now - from)) return false;

            var anchor = (Data.settledAt, Data.onlineThrough, Data.goldUnits);
            bool saved = false;
            Data.Settle(now);
            StageCare(now);
            trip.Post(1);
            Data.visits.RestoreTraffic(trip.after);
            Data.goldUnits += trip.report.Total * 36000L;
            awayFrom = 0;
            try
            {
                saved = SaveOperatingIncome(trip.report.Total, out long payment);
                if (!saved) return false;
                result = trip.report;
                result.shelterPayment = payment;
                result.cared = priorCare.Count;
                result.hungry = Data.animals.Count(a => a.Hungry(now));
                result.stressed = Data.keepers.Count(k => k.Strained(now, Data.RestSeconds));
                return true;
            }
            finally
            {
                FinishCare(saved);
                if (!saved)
                {
                    awayFrom = from;
                    Data.visits.RestoreTraffic(before);
                    trip.Post(-1);
                    (Data.settledAt, Data.onlineThrough, Data.goldUnits) = anchor;
                }
            }
        }

        // Batch by ferry rather than ticking Unity movement, animations or colliders.
        // Build the weighted first stop and nearest-gate tour once per possible start.
        // The saved passenger prefix and position remain valid when live play resumes.
        sealed class AwayBusiness
        {
            readonly ZooState park;
            readonly ZooVisitorRules rules = ZooVisitorRules.Current;
            readonly ZooManagement management;
            readonly (ZooAnimal[] residents, ZooSetEffects effects, int weight)[] exhibits;
            readonly int[][] routes;
            readonly int totalWeight;
            readonly ZooKiosk[] kiosks;
            readonly int[] rates;
            readonly Dictionary<ZooKiosk, (long orders, long sales)> shopOrders = new();
            readonly Dictionary<string, (long orders, long sales)> feedOrders = new();
            readonly int initialCare;
            readonly double leg, dock, gap;
            readonly double cycle;
            public readonly ZooVisits after;
            public ZooAwayReceipt report;

            public AwayBusiness(ZooState park, Func<string, bool> canView, Func<ZooKiosk, bool> canVisit,
                double leg, double dock, double gap, Func<string, ZooPen> penFor)
            {
                this.park = park;
                this.leg = leg;
                this.dock = dock;
                this.gap = gap;
                cycle = leg * 2 + dock + gap;
                after = park.visits.CopyTraffic();
                management = park.Management(park.settledAt);
                initialCare = park.care.Count;
                exhibits = park.animals.Where(a => a.Exhibited).GroupBy(a => a.habitatId)
                    .Where(g => canView(g.Key)).Select(g => (g.ToArray(), park.SetsAt(g.Key),
                        Math.Max(1, ZooPopularity.VisitWeight(park, g.Key, penFor?.Invoke(g.Key))))).ToArray();
                totalWeight = exhibits.Sum(e => e.weight);
                var gates = exhibits.Select(e => penFor?.Invoke(e.residents[0].habitatId)?.Gate.position ?? default).ToArray();
                routes = new int[exhibits.Length][];
                for (int first = 0; first < routes.Length; ++first)
                {
                    var route = routes[first] = new int[gates.Length];
                    var seen = new bool[gates.Length];
                    route[0] = first;
                    seen[first] = true;
                    for (int next = 1; next < route.Length; ++next)
                    {
                        float min = float.PositiveInfinity;
                        for (int i = 0; i < gates.Length; ++i)
                        {
                            if (seen[i]) continue;
                            float distance = (gates[route[next - 1]] - gates[i]).sqrMagnitude;
                            if (distance >= min) continue;
                            min = distance;
                            route[next] = i;
                        }
                        seen[route[next]] = true;
                    }
                }
                kiosks = park.visits.kiosks.Where(canVisit).ToArray();
                rates = kiosks.Select(k => ZooPlacement.ServiceRate(park.visits.kiosks, k.cell, k.kind, k.level)).ToArray();
            }

            public bool Calculate(long seconds)
            {
                report.seconds = seconds;
                try
                {
                    if (exhibits.Length == 0) after.AdvanceClock(seconds);
                    else
                    {
                        const int day = ZooVisits.SecondsPerDay;
                        double left = seconds;
                        double start = after.playSeconds % day;
                        double first = Math.Min(day - start, left);
                        RunDay(start, first, 1);
                        left -= first;
                        // Sample up to twelve full days (24 wall hours) so ordinary
                        // overnight sessions still use distinct VIP and sales rolls.
                        // For longer gaps, repeat batches without discarding any time.
                        for (int groups = 12; left >= day; --groups)
                        {
                            long days = Math.Max(1, (long)(left / day) / groups);
                            RunDay(0, day, days);
                            left -= days * day;
                        }
                        if (left > 0) RunDay(0, left, 1);
                        after.AdvanceClock(seconds);
                        after.pendingOpening = after.playSeconds % day == 0;
                        after.sailingWhileAway = 0;
                    }
                    checked
                    {
                        after.admissions += report.visitors;
                        after.ticketRevenue += report.tickets;
                        long room = (long.MaxValue - park.goldUnits) / 36000 - park.pendingHunt.Total;
                        if (report.tickets + report.shops + report.feed > room ||
                            park.FeedRevenue > long.MaxValue - report.feed ||
                            park.visits.ShopRevenue > long.MaxValue - report.shops) return false;
                        foreach (var pair in shopOrders)
                            if (pair.Key.orders > long.MaxValue - pair.Value.orders) return false;
                    }
                    return after.Valid() && after.playSeconds > park.visits.playSeconds;
                }
                catch (OverflowException) { return false; }
            }

            // Each service day begins at opening. Convert the saved 15-second
            // path leg to the ship's actual speed and back, just like ZooHarbor.
            double Phase(double t, double sourceLeg, double destinationLeg)
            {
                if (t < sourceLeg) return t * destinationLeg / sourceLeg;
                if (t < sourceLeg + dock) return t + destinationLeg - sourceLeg;
                if (t < 2 * sourceLeg + dock)
                    return destinationLeg + dock + (t - sourceLeg - dock) * destinationLeg / sourceLeg;
                return t + 2 * (destinationLeg - sourceLeg);
            }

            void Arrive(double at)
            {
                int minute = ZooVisits.Opens + (int)(at / ZooVisits.SecondsPerMinute);
                int passengers = rules.Passengers(after.port, minute);
                long trip = checked(Math.Max(1, after.voyage + 1));
                int roll = new Random(unchecked((int)trip * 347)).Next(100);
                after.Arrive(trip, after.port, rules.VipSeatForPassengers(passengers, roll), passengers);
            }

            void RunDay(double at, double seconds, long copies)
            {
                const int close = (ZooVisits.Closes - ZooVisits.Opens) * ZooVisits.SecondsPerMinute;
                if (at >= close || seconds <= 0) return;
                bool newDay = at == 0 || after.pendingOpening || after.voyage < 0;
                if (newDay) Arrive(at);
                double end = Math.Min(close, at + seconds);
                double sail = rules.SailingSeconds(after.ship);
                double phase = newDay ? 0 : Phase((after.elapsed + leg) % cycle, leg, sail);
                long initial = after.voyage;
                while (at < end)
                {
                    double interval = 2 * sail + dock + gap;
                    double step = Math.Min(end - at, interval - phase);
                    // Offline sales are attributed to docking. Never resell a
                    // ticket already recorded live for this same manifest.
                    if (phase < sail + dock && phase + step >= sail && at + sail - phase < close)
                        Unload(copies);
                    phase += step;
                    at += step;
                    if (phase < interval - 1e-7) break;
                    phase = 0;
                    Arrive(at);
                    sail = rules.SailingSeconds(after.ship);
                }
                after.voyage = checked(after.voyage + (copies - 1) * (after.voyage - initial + 1));
                after.elapsed = after.voyage * cycle - leg + Phase(phase, sail, leg);
            }

            void Unload(long copies)
            {
                var sets = ZooSetRules.Current;
                checked
                {
                    for (int seat = after.issued; seat < after.PassengerLimit; ++seat)
                    {
                        var rng = new Random(unchecked((int)after.voyage * 16777619 + seat));
                        bool vip = after.IsVip(seat);
                        int factor = vip ? rules.vipMultiplier : 1;
                        long fare = (long)management.AdmissionPrice * factor;
                        int roll = rng.Next(totalWeight), first = 0;
                        while (roll >= exhibits[first].weight) roll -= exhibits[first++].weight;
                        int earned = 0, purchases = 0;
                        foreach (int stop in routes[first])
                        {
                            var (residents, effects, _) = exhibits[stop];
                            earned |= effects.Mask(sets.ticketThreshold);
                            if (purchases >= management.FeedLimit) continue;
                            var animal = residents[rng.Next(residents.Length)];
                            if (!vip && rng.Next(100) >= ZooFeedPass.ChanceFor(animal.rarity, effects)) continue;
                            ++purchases;
                            string id = animal.habitatId;
                            feedOrders.TryGetValue(id, out var row);
                            long total = copies * animal.feedPrice * factor;
                            feedOrders[id] = (row.orders + copies, row.sales + total);
                            report.feed += total;
                        }
                        long bonus = ((fare * sets.ticketPercent + 50) / 100) * ZooSetEffects.Bonuses(earned);
                        report.visitors += copies;
                        report.tickets += (fare + bonus) * copies;
                        after.setRevenue += bonus * copies;
                        if (vip) after.vipAdmissions += copies;
                        if (kiosks.Length == 0) continue;
                        int destination = rng.Next(kiosks.Length);
                        var kiosk = kiosks[destination];
                        if (!(vip && kiosk.UnitPrice > 0) && rng.Next(100) >= rates[destination]) continue;
                        shopOrders.TryGetValue(kiosk, out var record);
                        long sale = copies * kiosk.UnitPrice * factor;
                        shopOrders[kiosk] = (record.orders + copies, record.sales + sale);
                        report.shops += sale;
                    }
                }
                after.issued = after.PassengerLimit;
            }

            public void Post(int sign)
            {
                foreach (var pair in shopOrders)
                {
                    pair.Key.orders += sign * pair.Value.orders;
                    pair.Key.revenue += sign * pair.Value.sales;
                }
                foreach (var pair in feedOrders)
                {
                    var care = park.Care(pair.Key);
                    care.feedOrders += sign * pair.Value.orders;
                    care.feedRevenue += sign * pair.Value.sales;
                }
                if (sign < 0 && park.care.Count > initialCare)
                    park.care.RemoveRange(initialCare, park.care.Count - initialCare);
            }
        }
    }
}
