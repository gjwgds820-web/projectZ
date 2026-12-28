using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    static class ZooOperationsChecks
    {
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Zoo operations: " + what);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            var rules = ZooOperatingRules.Current;
            var chance = rules.traderChance;
            var store = new ZooStore(path, species, map.GetHabitats(), () => 1900000000);
            try
            {
                store.Load();
                var p = store.Data;
                p.customPark = false;
                var herd = new ZooHerd(store, species, map);
                var pen = herd.Pens.Single(x => x.Region.initiallyUnlocked);
                var animal = species.Starter();
                p.animals.Add(animal);
                Check(herd.Place(animal, pen, herd.Suggest(animal, pen)) == ZooHerd.Reject.None, "first resident");
                p.parkOpened = true;
                p.goldUnits = 0;
                var v = p.visits;
                var ops = v.ops;
                var rates = new[] { 10, 20, 40, 80, 150 };
                for (int i = 0; i < rates.Length; i++)
                {
                    animal.rarity = (ZooRarity)(i+1);
                    var m = p.Management(store.Now);
                    Check(m.Ticket == 1000 + rates[i] + (m.Level-1) * rules.ticketPerLevel, "grade tariff");
                }
                animal.rarity = ZooRarity.Common;
                Check(p.TicketAt(store.Now, animal) == 0, "no ticket without residents");
                var fees = new ZooCommission();
                long charged = 0;
                for (int i = 0; i < 100; i++) charged += fees.Post(1,1,1);
                Check(charged == 15 && fees.tickets == 10 && fees.shops == 0 && fees.feed == 5 &&
                    fees.ticketCarry + fees.shopCarry + fees.feedCarry == 0, "tickets and feed retain commission");
                fees.shops = 70;
                fees.shopCarry = 63;
                Check(fees.Post(0, 100, 0) == 0 && fees.shops == 70 && fees.shopCarry == 63,
                    "historical shop commissions remain in the ledger without new charges");

                Check(store.PayFerry(1,1) && store.PayFerry(1,1) && ops.sailings == 1 &&
                    p.Gold == 0 && !store.PayFerry(2,1) && ops.stopped, "first free, insufficient balance stops next");
                p.goldUnits = 10000 * 36000L;
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.PayFerry(2,1) && p.Gold == 10000 && ops.stopped && ops.sailings == 1,
                        "rollback a failed docking");
                Check(store.PayFerry(2,1) && store.PayFerry(2,1) && p.Gold == 9950 && ops.transport == 50 &&
                    !ops.stopped && ops.sailings == 2, "resume and pay only once");
                Check(store.PlaceWasteBin(Vector3.zero) && !store.PlaceWasteBin(Vector3.zero) && p.Gold == 9900 &&
                    !ops.Drop(Vector3.right, 5) && ops.Drop(Vector3.right * 10, 5), "distance-sensitive bins");
                int dirty = p.GuestExperience(store.Now);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.CleanLitter(0) && p.Gold == 9900 && ops.litter.Count == 1, "cleanup rollback");
                Check(store.CleanLitter(0) && !store.CleanLitter(0) && p.Gold == 9910 &&
                    p.GuestExperience(store.Now) > dirty, "one manual reward and cleaner park");
                var good = ops.Copy();
                for (int i=0; i<100; ++i) { ops.Review(0,i); good.Review(100,i); }
                Check(ops.Reviews == 100 && good.Reviews == 100 && ops.stars[0] > good.stars[0] &&
                    ops.stars[4] < good.stars[4] && ops.Passengers(3,540) < good.Passengers(3,540) &&
                    good.Passengers(3,480) == 0, "individual reviews, demand and closing time");
                var sample = p.Conditions(store.Now);
                Check(sample.Quality == p.GuestExperience(store.Now) && ops.Review(sample,0) <= 3 &&
                    ops.recent[0].topic == ZooGuestReview.Topic.FewAnimals, "one exhibit, low rating and specific complaint");
                var copy = ops.Copy();
                copy.litter.AddRange(new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back });
                copy.Review(p.Conditions(store.Now,copy),0);
                Check(copy.recent[0].topic == ZooGuestReview.Topic.Litter &&
                    ops.recent.Count == 1 && ops.recent[0].topic == ZooGuestReview.Topic.FewAnimals,
                    "offline feedback uses the litter snapshot and never mutates the live list");
                for (int i=0;i<6;++i) ops.Review(sample,99);
                Check(ops.recent.Count == ZooOperations.ReviewLimit && ops.recent.All(r => r.stars >= 4 &&
                    r.topic is ZooGuestReview.Topic.Clean or ZooGuestReview.Topic.Healthy) && ops.Valid(),
                    "keep the last five comments and rate genuine strengths");
                var average = new ZooOperations();
                average.Review(0,0);
                average.Review(100,99);
                Check(average.OverallRating == 3 && average.Rating < 2, "cumulative stars are separate from turnout");

                rules.traderChance = 100;
                Check(!store.RollTradingBoat(), "no trader at 09:00");
                v.playSeconds = 23 * 60 * ZooVisits.SecondsPerMinute;
                Check(store.RollTradingBoat() && store.TraderAnimal.rarity > ZooRarity.Common, "08:00 premium offer");
                store.DeclineTradingBoat();
                Check(store.TraderAnimal == null && !store.RollTradingBoat() && p.Gold == 9910, "decline once");
                v.AdvanceClock(ZooVisits.SecondsPerDay);
                Check(store.RollTradingBoat(), "new day");
                int price = store.TraderPrice;
                if (herd.TraderDestination(store.TraderAnimal) == null)
                {
                    Check(!store.BuyTraderAnimal(out _) && p.Gold == 9910, "no charge without a destination");
                    Check(store.HoldTradingBoat() && store.OfferHeld, "hold while building");
                    var reader = new ZooStore(path,species,map.GetHabitats(),()=>1900000000);
                    reader.Load();
                    Check(!reader.Recovered && reader.TraderAnimal.id == store.TraderAnimal.id &&
                        reader.TraderPrice == price && reader.DeclineTradingBoat() && !reader.OfferHeld,
                        "held offer survives reload, decline remains available");
                }
                p.installed.Add(MapFacilityKind.Shelter);
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.BuyTraderAnimal(out _) && p.animals.Count == 1 && store.TraderPrice == price &&
                        p.Gold == 9910, "failed purchase retains the offer");
                Check(store.BuyTraderAnimal(out var bought) && bought.pending && !bought.IsCatch && price > 0 &&
                    !store.BuyTraderAnimal(out _) && p.Gold == 9910 - price, "single purchase to placement queue");
                store.Load();
                Check(!store.Recovered && store.Data.animals.Single(a => a.pending).id == bought.id &&
                    !store.RollTradingBoat() && store.PayFerry(2,1) && store.Data.Gold == 9910-price &&
                    store.Data.visits.ops.Reviews == 107 && store.Data.visits.ops.bins.Count == 1 &&
                    store.Data.visits.ops.recent.SequenceEqual(ops.recent), "operating ledger and review history reload");
                Debug.Log("ZL_OPERATIONS PASS | tariffs, commissions, sailings, bin proximity, ratings, cleanup and trader");
            }
            finally
            {
                rules.traderChance = chance;
                foreach (var suffix in new[] { "", ".tmp", ".bak", ".damaged" }) File.Delete(path + suffix);
            }
        }
    }
}
