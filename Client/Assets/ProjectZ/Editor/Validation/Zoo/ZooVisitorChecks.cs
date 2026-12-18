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

        public static void Run(ZooMap map, ZooSpecies species, string path, Action<ZooStore,ZooSpecies> migrate)
        {
            var rules = ZooVisitorRules.Current;
            var harbor = map.GetComponentInChildren<ZooHarbor>(true);
            var manifest = new ZooVisits();
            int last = rules.sailingSecondsByLevel.Length;
            int slow = rules.SailingSeconds(1), fast = rules.SailingSeconds(last);
            Check(slow > fast && fast > harbor.sailingSeconds && fast == rules.SailingSeconds(last + 100) &&
                rules.PartyInterval(1) > rules.PartyInterval(last), "ferry and party cadence");
            harbor.RestoreVisit(manifest);
            Check(!harbor.Docked && Math.Abs(harbor.SecondsToChange - slow) < .001, "start at sea");
            harbor.AdvanceTraffic(slow * .5, 1);
            harbor.RecordVisit(manifest);
            double halfway = harbor.Elapsed;
            long inbound = harbor.VisitIndex;
            harbor.enabled = false;
            harbor.AdvanceTraffic(180, 1);
            Check(!harbor.Docked && harbor.Elapsed == halfway, "paused voyage");
            harbor.enabled = true;
            harbor.AdvanceTraffic(0, last);
            Check(harbor.Elapsed == halfway && !harbor.Docked &&
                Math.Abs(harbor.SecondsToChange - fast * .5) < .001, "speed changes without teleporting");
            harbor.RestoreVisit(manifest, last);
            harbor.AdvanceTraffic(fast * .5 + .1, last);
            Check(harbor.Docked && harbor.VisitIndex == inbound &&
                Math.Abs(harbor.SecondsToChange - (harbor.dockSeconds - .1)) < .001, "restore inbound and dock");
            harbor.AdvanceTraffic(harbor.ServiceInterval - .2, last);
            Check(!harbor.Docked && harbor.VisitIndex == inbound + 1 &&
                Math.Abs(harbor.SecondsToChange - .1) < .001, "one real service interval");
            harbor.AdvanceTraffic(.2, last);
            Check(harbor.Docked && harbor.VisitIndex == inbound + 1, "next docking");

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
                    data.Gold == fare * 3, "rollback admission on I/O failure");
            Check(store.Issue(1, 3, 1, out int paid, out var pass) && pass.Vip &&
                paid == fare * rate && v.vipAdmissions == 1 && v.admissions == 4 &&
                !store.Issue(1, 3, 1, out _), "single VIP admission");
            var kiosk = new ZooKiosk { kind = ZooKioskKind.Gift };
            var shade = new ZooKiosk { kind = ZooKioskKind.Rest, cell = Vector2Int.right };
            v.kiosks.Add(kiosk);
            v.kiosks.Add(shade);
            v.Arrive(2, 1);
            Check(!v.IsVip(3) && pass.Vip, "spending rate follows the guest, not the next ferry");
            using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                Check(!store.Sell(kiosk, 1, pass, out _) && !store.SellFeed(grass, animal, out _, pass) &&
                    kiosk.orders == 0 && v.ShopRevenue == 0 && data.FeedRevenue == 0, "rollback optional sales");
            Check(store.Sell(shade, 1, pass, out int free) && free == 0 && shade.revenue == 0 &&
                store.Sell(kiosk, 1, pass, out int item) && item == rate * kiosk.UnitPrice && kiosk.orders == 1,
                "paid merchandise and free shade");
            Check(store.SellFeed(grass, animal, out int feed, pass) && feed == rate * animal.feedPrice &&
                data.Care(grass).feedOrders == 1, "one premium feed purchase");
            long balance = data.Gold;
            Check(balance == v.ticketRevenue + v.ShopRevenue + data.FeedRevenue, "one settlement per purchase");
            store.Load();
            var restored = store.Data;
            Check(!store.Recovered && restored.visits.vipAdmissions == 1 && restored.visits.admissions == 4 &&
                restored.Gold == balance && restored.FeedRevenue == feed &&
                restored.visits.ShopRevenue == rate * kiosk.UnitPrice, "VIP ledger survives reload");
            Debug.Log("ZL_VISITORS PASS | inbound delay, level speed, dock, pause, VIP manifest, sales, rollback and replay");
        }
    }
}
