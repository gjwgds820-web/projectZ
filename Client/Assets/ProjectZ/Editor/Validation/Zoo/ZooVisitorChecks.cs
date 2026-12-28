using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooVisitorChecks
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Visitor event: " + detail);
        }

        static void CheckServiceDay(ZooVisitorRules rules)
        {
            var clock = new ZooVisits();
            int day = clock.DayNumber;
            Check(clock.MinuteOfDay == 540 && clock.OpenNow, "first opening at 09:00");
            clock.AdvanceClock(300);
            Check(clock.MinuteOfDay == 600 && clock.DayNumber == 1, "five real minutes per hour");
            clock.AdvanceClock(2999.5);
            Check(clock.MinuteOfDay == 1199 && clock.OpenNow, "last admission minute");
            clock.AdvanceClock(.5);
            Check(clock.MinuteOfDay == 1200 && !clock.OpenNow, "closed at 20:00");
            clock.AdvanceClock(1200);
            Check(clock.DayNumber == day + 1 && clock.MinuteOfDay == 0 && !clock.OpenNow, "midnight rollover");
            clock.AdvanceClock(2699);
            Check(!clock.OpenNow, "closed at 08:59");
            clock.AdvanceClock(1);
            Check(clock.OpenNow && clock.MinuteOfDay == 540 && clock.playSeconds == 7200 && clock.pendingOpening,
                "two-hour day and fresh morning manifest");

            foreach (var (minute, small, medium, large) in new[]
            {
                (539, 0, 0, 0), (540, 3, 6, 10), (659, 3, 6, 10), (660, 4, 8, 14),
                (959, 4, 8, 14), (960, 3, 6, 10), (1079, 3, 6, 10), (1080, 2, 4, 6),
                (1199, 2, 4, 6), (1200, 0, 0, 0)
            })
            {
                var counts = new[] { small, medium, large };
                for (int ship = 1; ship <= counts.Length; ship++)
                {
                    int count = counts[ship - 1];
                    Check(rules.Passengers(ship, minute) == count && count % 4 != 1, "whole parties at " + minute);
                    int events = 0;
                    for (int roll = 0; roll < 100; roll++)
                    {
                        int seat = rules.VipSeatForPassengers(count, roll);
                        if (seat == 0) continue;
                        Check(seat < count && seat % 4 == 3, "VIP must occupy an available solo seat");
                        events++;
                    }
                    Check(events == (count < 4 ? 0 : rules.vipShipChance), "VIP chance on a partial manifest");
                }
            }
        }

        public static void Run(ZooMap map, ZooSpecies species, string path, Action<ZooStore,ZooSpecies> migrate)
        {
            var rules = ZooVisitorRules.Current;
            CheckServiceDay(rules);
            var harbor = map.GetComponentInChildren<ZooHarbor>(true);
            bool DueIn(double seconds) => Math.Abs(harbor.SecondsToChange - seconds) < .001;
            Check(harbor.dockSeconds == 30 && harbor.gapSeconds == 2 &&
                rules.PartyInterval(1) > rules.PartyInterval(15), "fixed berth, gap and separate party cadence");
            foreach (var (ship, leg) in new[] { (1, 90), (2, 60), (3, 45) })
            {
                harbor.RestoreVisit(new ZooVisits { port = ship });
                Check(!harbor.Docked && DueIn(leg) && harbor.SailingTime == leg &&
                    harbor.ServiceInterval == 2 * leg + 32, "one-way duration by ship " + ship);
                harbor.AdvanceTraffic(leg);
                Check(harbor.Docked && DueIn(30), "full dock stop " + ship);
                harbor.AdvanceTraffic(30 + leg + 1);
                Check(!harbor.Docked && DueIn(leg + 1) && harbor.fleet.All(f => !f.root.gameObject.activeSelf),
                    "offshore gap " + ship);
                harbor.AdvanceTraffic(leg + 1);
                Check(harbor.Docked && harbor.VisitIndex == 2 && DueIn(30), "next docking " + ship);
            }

            var manifest = new ZooVisits();
            harbor.RestoreVisit(manifest);
            harbor.AdvanceTraffic(45);
            harbor.RecordVisit(manifest);
            double halfway = harbor.Elapsed;
            long inbound = harbor.VisitIndex;
            harbor.enabled = false;
            harbor.AdvanceTraffic(180);
            Check(!harbor.Docked && harbor.Elapsed == halfway, "paused voyage");
            harbor.enabled = true;
            manifest.port = 2;
            harbor.SetLevel(manifest.port);
            Check(harbor.Elapsed == halfway && DueIn(45), "purchase keeps the rowboat's inbound speed");
            harbor.RestoreVisit(JsonUtility.FromJson<ZooVisits>(JsonUtility.ToJson(manifest)));
            Check(harbor.CurrentLevel == 1 && DueIn(45) && harbor.Elapsed == halfway, "restore inbound after upgrade");
            harbor.AdvanceTraffic(45 + 30 + 90 + 1);
            Check(harbor.CurrentLevel == 1 && DueIn(61), "rowboat returns before faster inbound ferry");
            harbor.AdvanceTraffic(11);
            Check(harbor.CurrentLevel == 2 && harbor.VisitIndex == inbound + 1 && DueIn(50), "carry time into new ship");
            harbor.AdvanceTraffic(50 + 30 + 15);
            harbor.RecordVisit(manifest);
            manifest.port = 3;
            harbor.SetLevel(manifest.port);
            harbor.RestoreVisit(JsonUtility.FromJson<ZooVisits>(JsonUtility.ToJson(manifest)));
            Check(harbor.CurrentLevel == 2 && DueIn(45 + 2 + 45), "restore outbound after upgrade");
            harbor.AdvanceTraffic(45 + 2 + 45);
            Check(harbor.CurrentLevel == 3 && harbor.VisitIndex == inbound + 2 && harbor.Docked && DueIn(30),
                "clipper docks after one 45-second leg");

            for (int ship = 1; ship <= 3; ship++)
            {
                int events = 0;
                for (int roll = 0; roll < 100; roll++)
                {
                    int seat = rules.VipSeat(ship, roll);
                    if (seat == 0) continue;
                    Check(seat % 4 == 3 && seat < ZooVisits.Capacity(ship), "VIP is a solo adult");
                    events++;
                }
                Check(events == rules.vipShipChance, "one VIP at most per manifest");
            }
            var store = new ZooStore(path, species, map.GetHabitats(), () => 1800000000);
            store.Load();
            migrate(store, species);
            var data = store.Data;
            var v = data.visits;
            int rate = rules.vipMultiplier;
            var animal = data.animals.Single();
            string grass = map.GetHabitats().First(h => h.initiallyUnlocked).habitatId;
            animal.habitatId = grass;
            data.zooLevel = 2;
            int fare = data.Ticket;
            v.Arrive(1, 1, 3);
            v.Arrive(1, 1);
            Check(v.IsVip(3) && !store.Issue(1, 0, 4, out _) &&
                store.Issue(1, 0, 2, out int family) && family == fare * 2 &&
                store.Issue(1, 2, 1, out int solo) && solo == fare, "ordinary fares unchanged");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Issue(1, 3, 1, out _, out _) && v.vipAdmissions == 0 && v.issued == 3 &&
                    data.Gold == fare * 3 - fare * 3 * ZooOperatingRules.Current.ticketFeePercent / 100, "rollback admission on I/O failure");
            Check(store.Issue(1, 3, 1, out int paid, out var pass) && pass.Vip &&
                paid == fare * rate && v.vipAdmissions == 1 && v.admissions == 4 &&
                !store.Issue(1, 3, 1, out _), "single VIP admission");
            var kiosk = new ZooKiosk { kind = ZooKioskKind.Gift, menuBits = 1, inventory = new[] { 1, 0, 0, 0, 0 } };
            var shade = new ZooKiosk { kind = ZooKioskKind.Rest, cell = Vector2Int.right };
            v.kiosks.Add(kiosk);
            v.kiosks.Add(shade);
            v.Arrive(2, 1);
            Check(!v.IsVip(3) && pass.Vip, "spending rate follows the guest, not the next ferry");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Sell(kiosk, 1, pass, out _) && !store.SellFeed(grass, animal, out _, pass) &&
                    kiosk.orders == 0 && kiosk.OnHand(0) == 1 && v.ShopRevenue == 0 && data.FeedRevenue == 0, "rollback optional sales");
            Check(store.Sell(shade, 1, pass, out int free) && free == 0 && shade.revenue == 0 &&
                store.Sell(kiosk, 1, pass, out int item) && item == rate * kiosk.UnitPrice && kiosk.orders == 1,
                "paid merchandise and free shade");
            Check(!kiosk.Serving && !store.Sell(kiosk, 1, pass, out _) && kiosk.orders == 1, "VIP respects sold out status");
            Check(store.SellFeed(grass, animal, out int feed, pass) && feed == rate * animal.feedPrice &&
                data.Care(grass).feedOrders == 1, "one premium feed purchase");
            long balance = data.Gold;
            Check(balance + v.ops.fees.Total == v.ticketRevenue + v.ShopRevenue + data.FeedRevenue, "one settlement per purchase");
            store.Load();
            var restored = store.Data;
            Check(!store.Recovered && restored.visits.vipAdmissions == 1 && restored.visits.admissions == 4 &&
                restored.Gold == balance && restored.FeedRevenue == feed &&
                restored.visits.ShopRevenue == rate * kiosk.UnitPrice, "VIP ledger survives reload");
            v = restored.visits;
            Check(v.PassengerLimit == ZooVisits.Capacity(v.ship), "legacy manifest defaults to full capacity");
            v.Arrive(3, 1, passengers: 3);
            v.AdvanceClock(602.5);
            long ticketCharges = v.ops.fees.tickets;
            Check(store.Issue(3, 0, 2, out int pair), "family admission across a demand change");
            store.Load();
            v = store.Data.visits;
            Check(!store.Recovered && v.playSeconds == 602.5 && v.MinuteOfDay == 660 &&
                v.PassengerLimit == 3 && v.issued == 2 && store.Data.Gold == balance + pair - (v.ops.fees.tickets - ticketCharges),
                "reload preserves time, partial manifest and paid seats");
            Check(!store.Issue(3, 2, 2, out _) && store.Issue(3, 2, 1, out _) &&
                !store.Issue(3, 3, 1, out _), "no sale beyond passenger limit");
            v.AdvanceClock(2697);
            v.Arrive(4, 1, passengers: 2);
            v.AdvanceClock(.5);
            balance = store.Data.Gold;
            Check(v.voyage == 4 && v.PassengerLimit == 2 && !store.Issue(4, 0, 2, out _) &&
                v.issued == 0 && store.Data.Gold == balance,
                "no ticket revenue after closing");
            // A v10 park stored a second per game minute. A second load must not convert it again.
            store.Data.version = 10;
            foreach (var resident in store.Data.animals) resident.needs = default;
            v.playSeconds = 1440 + 61.25;
            Check(store.Save(), "legacy clock fixture");
            store.Load();
            store.Load();
            v = store.Data.visits;
            Check(!store.Recovered && store.Data.version == ZooState.CurrentVersion &&
                v.playSeconds == 7506.25 && v.DayNumber == 2 && v.MinuteOfDay == 601 && store.Data.Gold == balance,
                "keep day, minute, subminute and cash when migrating the old clock");
            Debug.Log("ZL_VISITORS PASS | 90/60/45s sailing, upgraded voyage reload, dock, pause, VIP manifest, sales, rollback, replay, opening hours and passenger bands");
        }
    }
}
