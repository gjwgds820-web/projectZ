using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        // Simulation checkpoint and the matching device timestamp. A paused
        // game must not gain timer progress just because the device clock ran.
        public long onlineThrough, savedWallTime;
    }

    public struct ZooAwayReceipt
    {
        public long seconds, visitors, tickets, shops, feed;
        public long shelterBilled, shelterPaid, shelterPayment;
        public long shelterDebt, wageDebt, rentDebt, balance;
        public int hungry, stressed, cared, portions, unpaidStaff, unpaidKiosks;
        public bool stopped;
        public long commission, transport, kioskRent, wages;
        public long Gross => checked(tickets + shops + feed);
        public long Fees => commission + transport + kioskRent;
        public long Total => Gross - shelterPaid - shelterPayment - wages - Fees;
    }

    public sealed partial class ZooStore
    {
        long awayFrom;
        public bool AwayPending => awayFrom > 0;

        void RestoreOfflineClock()
        {
            InitializeWages();
            awayFrom = Data.parkOpened ? Data.onlineThrough : 0;
            AlignParkTime();
            foreach (var kiosk in Data.visits.kiosks) kiosk.InitializeRetail(Data.visits.KioskDay);
            foreach (var kiosk in Data.storedKiosks) kiosk.InitializeRetail(Data.visits.KioskDay);
            foreach (var animal in Data.animals)
            {
                if (!animal.Exhibited || animal.lastMealAt != 0) continue;
                // Grandfather existing animals with a full meter. A migration
                // may save immediately, before the first simulation frame.
                Data.Settle(Now);
                animal.lastMealAt = Data.settledAt;
                animal.SetFullness(Data.settledAt, ZooAnimal.MealSeconds);
            }
        }

        void StampOnlineClock()
        {
            if (!Data.parkOpened || AwayPending) return;
            Data.Settle(Now);
            Data.onlineThrough = Data.settledAt;
            Data.savedWallTime = WallNow;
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
            if (!AwayPending) return SettleShelterFees();
            long now = Now, from = awayFrom;
            if (now <= from || !Data.parkOpened) { awayFrom = 0; return SettleShelterFees(); }
            if (now > long.MaxValue - ZooCare.Duration * 2L || authoredLeg < 1 || dock < 1 || gap < 0) return false;
            if (!TryShelterBill(now, out var bill)) return false;
            InitializeWages();
            var before = Data.visits.CopyTraffic();
            var anchor = (Data.settledAt, Data.onlineThrough, Data.goldUnits, Data.shelterDebt, Data.shelterHalfGold);
            int food = Data.keeperFeed + Data.feedStock.Sum();
            long wageLimit = long.MaxValue, rentLimit = long.MaxValue;
            // Normally the full interval is affordable in one pass. On a shortfall
            // replay from the same snapshot with a strictly lower spending limit.
            // This stops care, incubation and sales on the actual missed 09:00,
            // without counting a forecast as a second sale or granting free care.
            while (true)
            {
                var trip = new AwayBusiness(this, canView, canVisit, authoredLeg, dock, gap, penFor);
                bool saved = false, posted = false;
                CaptureAnimalNeeds();
                try
                {
                    StageCare(from);
                    if (!trip.Calculate(now - from, wageLimit, rentLimit)) return false;
                    ref var receipt = ref trip.report;
                    // Reserve only the unavoidable charges on sales and trips already
                    // made. Rent, unlike those charges, can go into arrears.
                    long available = Data.Gold + receipt.Gross - receipt.transport - receipt.commission;
                    if (available < 0) return false;
                    receipt.shelterBilled = bill.due;
                    receipt.shelterPaid = Math.Min(available, bill.due);
                    available -= receipt.shelterPaid;
                    long split = receipt.Gross + (Data.shelterHalfGold ? 1 : 0);
                    receipt.shelterPayment = Math.Min(available, Math.Min(Data.shelterDebt, split / 2));
                    available -= receipt.shelterPayment;
                    if (receipt.wages > available) { wageLimit = available; continue; }
                    available -= receipt.wages;
                    if (receipt.kioskRent > available) { rentLimit = available; continue; }

                    long oldDebt = Data.shelterDebt - receipt.shelterPayment;
                    long newDebt = bill.due - receipt.shelterPaid;
                    if (newDebt > long.MaxValue - oldDebt) return false;
                    Data.shelterDebt = oldDebt + newDebt;
                    Data.shelterHalfGold = oldDebt > 0 && (split & 1) != 0;
                    bill.Stamp(true);
                    Data.Settle(now);
                    trip.Post(1);
                    posted = true;
                    Data.visits.RestoreTraffic(trip.after);
                    Data.goldUnits += receipt.Total * 36000L;
                    awayFrom = 0;
                    saved = Save();
                    if (!saved) return false;
                    nextShelterCharge = bill.next;
                    result = receipt;
                    result.balance = Data.Gold;
                    result.shelterDebt = Data.shelterDebt;
                    result.wageDebt = Data.keepers.Sum(k => (long)k.wageDue);
                    result.rentDebt = Data.visits.kiosks.Sum(k => k.rent.debt);
                    result.stopped = Data.visits.ops.stopped;
                    result.unpaidStaff = Data.UnpaidStaff;
                    result.unpaidKiosks = Data.visits.kiosks.Count(k => k.rent.debt > 0);
                    result.portions = food - Data.keeperFeed - Data.feedStock.Sum();
                    result.cared = priorCare.Count;
                    result.hungry = Data.animals.Count(a => a.Hungry(now));
                    result.stressed = Data.keepers.Count(k => k.Strained(now, Data.RestSeconds));
                    return true;
                }
                finally
                {
                    FinishCare(saved);
                    FinishAnimalNeeds(saved);
                    if (!saved)
                    {
                        awayFrom = from;
                        trip.RollbackRetail();
                        Data.visits.RestoreTraffic(before);
                        if (posted) trip.Post(-1);
                        bill.Stamp(false);
                        (Data.settledAt, Data.onlineThrough, Data.goldUnits, Data.shelterDebt, Data.shelterHalfGold) = anchor;
                    }
                }
            }
        }

        // Batch by ferry rather than ticking Unity movement, animations or colliders.
        // Build the weighted first stop and nearest-gate tour once per possible start.
        // The saved passenger prefix and position remain valid when live play resumes.
        sealed class AwayBusiness
        {
            readonly ZooStore store;
            readonly ZooState park;
            readonly Payroll payroll;
            readonly ZooVisitorRules rules = ZooVisitorRules.Current;
            ZooManagement management;
            ZooWork completedWork;
            readonly (ZooAnimal[] residents, ZooSetEffects effects, int weight)[] exhibits;
            readonly int[][] routes;
            readonly int totalWeight;
            readonly UnityEngine.Vector3[] gates;
            readonly long departure;
            readonly double startSeconds;
            long through;
            long wageBudget, rentBudget;
            readonly ZooKiosk[] kiosks;
            readonly List<(ZooKiosk kiosk, int[] stock, ZooKiosk.KioskRent rent)> priorRetail = new();
            readonly Dictionary<ZooKiosk, (long orders, long sales)> shopOrders = new();
            readonly Dictionary<string, (long orders, long sales)> feedOrders = new();
            readonly int initialCare;
            readonly double leg, dock, gap;
            readonly double cycle;
            public readonly ZooVisits after;
            public ZooAwayReceipt report;

            public AwayBusiness(ZooStore store, Func<string, bool> canView, Func<ZooKiosk, bool> canVisit,
                double leg, double dock, double gap, Func<string, ZooPen> penFor)
            {
                this.store = store;
                park = store.Data;
                payroll = new Payroll(park);
                departure = through = store.awayFrom;
                startSeconds = park.visits.playSeconds;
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
                gates = exhibits.Select(e => penFor?.Invoke(e.residents[0].habitatId)?.Gate.position ?? default).ToArray();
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
            }

            public void RollbackRetail()
            {
                payroll.Rollback();
                if (completedWork.Active) store.ApplyCompletion(completedWork,-1);
                foreach (var row in priorRetail)
                    (row.kiosk.inventory, row.kiosk.rent) = (row.stock, row.rent);
            }

            public bool Calculate(long seconds, long wageLimit, long rentLimit)
            {
                wageBudget = wageLimit;
                rentBudget = rentLimit;
                report.seconds = seconds;
                if (startSeconds + seconds >= (int.MaxValue - 1d) * ZooVisits.SecondsPerDay) return false;
                try
                {
                    foreach (var kiosk in park.visits.kiosks)
                    {
                        if (kiosk.kind == ZooKioskKind.Rest) continue;
                        priorRetail.Add((kiosk, kiosk.inventory, kiosk.rent));
                        kiosk.InitializeRetail(park.visits.KioskDay);
                        kiosk.inventory = (int[])kiosk.inventory.Clone();
                    }
                    BillOpening(startSeconds, departure);
                    if (exhibits.Length == 0)
                    {
                        AdvanceServices(seconds);
                        after.AdvanceClock(seconds);
                    }
                    else
                    {
                        const int day = ZooVisits.SecondsPerDay;
                        double left = seconds;
                        double start = after.playSeconds % day;
                        double first = Math.Min(day - start, left);
                        RunDay(start, first, 1, 0);
                        left -= first;
                        // Sample up to twelve full days (24 wall hours) so ordinary
                        // overnight sessions still use distinct VIP and sales rolls.
                        // For longer gaps, repeat batches without discarding any time.
                        for (int groups = 12; left >= day; --groups)
                        {
                            long days = Math.Max(1, (long)(left / day) / groups);
                            RunDay(0, day, days, seconds - left);
                            left -= days * day;
                        }
                        if (left > 0) RunDay(0, left, 1, seconds - left);
                        AdvanceServices(seconds);
                        after.AdvanceClock(seconds);
                        after.pendingOpening = after.playSeconds % day == 0;
                        after.sailingWhileAway = 0;
                    }
                    checked
                    {
                        after.admissions += report.visitors;
                        after.ticketRevenue += report.tickets;
                        long room = (long.MaxValue - park.goldUnits) / 36000 - park.pendingHunt.Total;
                        if (report.Gross > room ||
                            park.FeedRevenue > long.MaxValue - report.feed ||
                            park.visits.ShopRevenue > long.MaxValue - report.shops) return false;
                        foreach (var pair in shopOrders)
                            if (pair.Key.orders > long.MaxValue - pair.Value.orders) return false;
                    }
                    return after.Valid() && after.playSeconds > startSeconds;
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

            // A ferry already at sea keeps its passenger manifest. New departures
            // and shop visits see a new level only after the recorded finish time.
            void CompleteTradingWork(double elapsed)
            {
                var job = park.work;
                if (!job.AffectsTrading || job.finish - departure > elapsed) return;
                completedWork = job;
                store.ApplyCompletion(job,1);
                after.port = park.visits.port;
                management = park.Management(park.settledAt);
            }

            void Arrive(double at, double elapsed)
            {
                CompleteTradingWork(elapsed);
                int minute = ZooVisits.Opens + (int)(at / ZooVisits.SecondsPerMinute);
                int passengers = after.ops.Passengers(after.port, minute);
                long trip = checked(Math.Max(1, after.voyage + 1));
                int roll = new Random(unchecked((int)trip * 347)).Next(100);
                after.Arrive(trip, after.port, rules.VipSeatForPassengers(passengers, roll), passengers);
            }

            // Integrate the occupied part of each shift. Leave and sleep contribute zero,
            // even when a compressed interval spans many complete shift cycles.
            static long Worked(ZooKeeper person, long at, long rest)
            {
                long origin = Math.Max(person.leaveUntil, Math.Max(person.shiftOrigin, person.cycleStart));
                long elapsed = Math.Max(0, at - origin);
                long cycle = ZooKeeper.Shift + rest;
                return elapsed / cycle * ZooKeeper.Shift + Math.Min(elapsed % cycle, ZooKeeper.Shift);
            }

            void BillOpening(double parkTime, long now)
            {
                int day = 1 + (int)(parkTime / ZooVisits.SecondsPerDay);
                report.wages += payroll.Bill(day, now, wageBudget - report.wages);
                foreach (var row in priorRetail)
                    report.kioskRent += row.kiosk.BillThrough(day, rentBudget - report.kioskRent);
            }

            void AdvanceServices(double elapsed)
            {
                long offset = Math.Min(report.seconds, (long)Math.Floor(elapsed));
                CompleteTradingWork(offset);
                if (departure + offset <= through) return;
                // A ferry checkpoint can span the entire night. Keep all care
                // earned before 09:00 and stop an unpaid employee at opening,
                // even though sales from the entire absence fund the invoice.
                double end = startSeconds + offset;
                const int day = ZooVisits.SecondsPerDay;
                double opening = (Math.Floor(park.visits.playSeconds / day) + 1) * day;
                for (; opening <= end; opening += day)
                {
                    long at = departure + (long)Math.Ceiling(opening - startSeconds);
                    AdvanceStaff(at - 1);
                    double prior = park.visits.playSeconds;
                    park.visits.playSeconds = opening;
                    BillOpening(opening, at);
                    park.visits.playSeconds = prior;
                    AdvanceStaff(at);
                }
                AdvanceStaff(departure + offset);
            }

            void AdvanceStaff(long checkpoint)
            {
                if (checkpoint <= through) return;
                if (after.ops.litter.Count > 0)
                {
                    long work = 0;
                    if (park.IsInstalled(MapAuthoring.MapFacilityKind.StaffOffice))
                    {
                        long rest = park.RestSeconds;
                        foreach (var keeper in park.keepers)
                            if (keeper.IsJanitor && !keeper.Unpaid)
                                work += Worked(keeper, checkpoint, rest) - Worked(keeper, through, rest);
                    }
                    after.ops.Sweep(work, work > 0 ? 1 : 0);
                }
                store.StageCare(checkpoint, continuing: true);
                double current = startSeconds + (checkpoint - departure);
                store.AdvanceAnimalNeeds(park.visits.playSeconds, current, checkpoint);
                // GuestExperience reads the current park clock. Traffic is restored on
                // every failed transaction, including a rejected simulation before posting.
                park.visits.playSeconds = current;
                through = checkpoint;
            }

            void RunDay(double at, double seconds, long copies, double elapsed)
            {
                const int close = (ZooVisits.Closes - ZooVisits.Opens) * ZooVisits.SecondsPerMinute;
                double start = at;
                if (at >= close || seconds <= 0) return;
                bool newDay = at == 0 || after.pendingOpening || after.voyage < 0;
                if (newDay) Arrive(at,elapsed);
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
                    {
                        // Apply any shift or trading cutoff before this ferry unloads.
                        AdvanceServices(elapsed + (at - start + Math.Max(0, sail - phase)) * copies);
                        if (!PaySailing(copies))
                        {
                            after.elapsed = after.voyage * cycle - leg + Phase(phase, sail, leg);
                            return;
                        }
                        long tickets = report.tickets, food = report.feed, shop = report.shops;
                        Unload(copies);
                        report.commission += after.ops.fees.Post(report.tickets - tickets,
                            report.shops - shop, report.feed - food);
                    }
                    phase += step;
                    at += step;
                    if (phase < interval - 1e-7) break;
                    phase = 0;
                    Arrive(at,elapsed+(at-start)*copies);
                    sail = rules.SailingSeconds(after.ship);
                }
                long extraTrips = checked((copies - 1) * (after.voyage - initial + 1));
                after.voyage = checked(after.voyage + extraTrips);
                if (after.ops.lastPaidVoyage >= initial) after.ops.lastPaidVoyage += extraTrips;
                after.elapsed = after.voyage * cycle - leg + Phase(phase, sail, leg);
            }

            bool PaySailing(long copies)
            {
                var ops = after.ops;
                if (ops.Paid(after.voyage)) return true;
                // Copies repeat identical days only after twelve complete simulated days.
                long cost = checked(ops.Fare(after.ship) * copies);
                if (cost > checked(park.Gold + report.Gross - report.commission - report.transport))
                {
                    ops.stopped = true;
                    return false;
                }
                ops.stopped = false;
                ops.lastPaidVoyage = after.voyage;
                ops.sailings += copies;
                ops.transport += cost;
                report.transport += cost;
                return true;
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
                        var review = new Random(unchecked((int)after.voyage * 45217 + seat));
                        var place = gates[first] + new UnityEngine.Vector3((float)review.NextDouble() - .5f,
                            0, (float)review.NextDouble() - .5f);
                        after.ops.Drop(place, review.Next(100));
                        after.ops.Review(park.Conditions(through, after.ops),
                            review.Next(100), copies);
                        if (kiosks.Length == 0) continue;
                        int destination = rng.Next(kiosks.Length);
                        var kiosk = kiosks[destination];
                        if (!kiosk.Serving || (!(vip && kiosk.kind != ZooKioskKind.Rest) &&
                            rng.Next(100) >= ZooPlacement.ServiceRate(park.visits.kiosks, kiosk))) continue;
                        shopOrders.TryGetValue(kiosk, out var record);
                        long sale = kiosk.Fulfill(rng, copies, true, out long served) * factor;
                        shopOrders[kiosk] = (record.orders + served, record.sales + sale);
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
