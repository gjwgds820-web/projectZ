using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooConstructionChecks
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Construction: " + detail);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            try
            {
                const int minute = ZooVisits.SecondsPerMinute;
                foreach (ZooWorkKind kind in Enum.GetValues(typeof(ZooWorkKind)))
                {
                    int minutes = kind switch
                    {
                        ZooWorkKind.None => 0,
                        ZooWorkKind.Office or ZooWorkKind.OfficeExpansion or ZooWorkKind.PortUpgrade => 2,
                        _ => 1
                    };
                    Check(ZooWork.Duration(kind) == minutes * minute, "game-minute duration for " + kind);
                }
                long clock = 1890000000;
                var store = new ZooStore(path, species, map.GetHabitats(), () => clock);
                store.Load();
                var herd = new ZooHerd(store,species,map);
                var pen = herd.Pens.Single(p=>p.Region.initiallyUnlocked);
                var layout = new ZooPlacement(map);
                layout.Restore(store);
                var item = layout.Items.Single(i=>i.habitat == pen.Region);
                Check(herd.PurchaseLand(pen) && layout.Install(item,new Vector2Int(3,-4),0) == ZooPlacement.Problem.None &&
                    !herd.IsOpen(pen) && store.Data.HasWork && store.Data.work.tutorial && !store.FinishWork() &&
                    store.Data.WorkRemaining(clock) == minute && store.Data.RushPrice(clock) == 0,
                    "paid first site reserved but unavailable");
                store.Load();
                Check(!store.Recovered && store.Data.work.tutorial && store.FinishWork(true) && herd.IsOpen(pen)
                    && store.Data.diamonds==0 && !store.FinishWork(true),"guided free finish persisted once");
                store.Data.firstHuntRewarded=true;
                store.Data.goldUnits=100000L*36000;
                var before=store.Data.visits.port;
                Check(store.UpgradePort() && store.Data.visits.port==before && store.Data.RushPrice(clock)==2,
                    "harbor upgrade reserved");
                long balance=store.Data.Gold;
                Check(!store.UpgradePort() && !herd.Renovate(pen,1) && !store.FinishWork(true) &&
                    store.Data.Gold==balance && store.Data.diamonds==0,"one crew and insufficient diamonds");
                clock += minute - 1;
                Check(store.Data.RushPrice(clock) == 2, "round a partial game minute up");
                ++clock;
                store.Load();
                Check(!store.Recovered && store.Data.WorkRemaining(clock)==minute && store.Data.RushPrice(clock)==1 &&
                    store.Data.visits.port==before && store.Data.Gold==balance,"countdown across restart");
                // A v13 port expansion took 120 wall seconds. Keep the half already paid and built.
                store.Data.version = 13;
                store.Data.Settle(clock);
                store.Data.work.start = clock - 60;
                store.Data.work.finish = clock + 60;
                Check(store.Save(), "legacy construction checkpoint");
                store.Load();
                Check(!store.Recovered && store.Data.version == ZooState.CurrentVersion &&
                    store.Data.work.finish - store.Data.work.start == 2 * minute &&
                    store.Data.WorkRemaining(clock) == minute && store.Data.RushPrice(clock) == 1 &&
                    store.Data.Gold == balance, "legacy construction retains fractional progress");
                store.Data.diamonds=10;
                using(File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                    Check(!store.FinishWork(true) && store.Data.HasWork && store.Data.diamonds==10 &&
                        store.Data.visits.port==before,"failed save restores work and currency");
                Check(store.FinishWork(true) && store.Data.diamonds==9 && store.Data.visits.port==before+1 &&
                    !store.FinishWork(true) && store.Data.diamonds==9,"rush paid once");
                Check(herd.Renovate(pen,1) && !store.UpgradePort() && store.FinishWork(true) &&
                    store.Data.diamonds==8 && store.Data.Care(pen.Region.habitatId).ExhibitLevel==2,
                    "habitat shares crew and rush");
                store.Data.parkOpened=true;
                var resident=species.Starter();
                store.Data.animals.Add(resident);
                Check(herd.Place(resident,pen,herd.Suggest(resident,pen))==ZooHerd.Reject.None,"exhibit");
                Check(store.UpgradePort() && store.BeginAbsence(),"reserve final port level");
                clock += 2 * minute + 1;
                store.Load();
                Check(store.AwayPending && store.Data.HasWork && store.SettleAbsence(id=>true,k=>true,out var report)
                    && report.seconds == 2 * minute + 1,"bring forward only arrivals after upgrade");
                Check(!store.Recovered && !store.Data.HasWork && store.Data.visits.port==before+2 &&
                    store.Data.diamonds==8 && !store.UpgradePort(),"natural completion on load");
                // No other species can live in the occupied meadow. Reserve a transport
                // without charging and let a real shelter installation span a reload.
                for (int i=0; i<20 && store.TraderAnimal==null; ++i)
                {
                    Check(store.TestAnimalBoat(),"offer");
                    if (herd.TraderDestination(store.TraderAnimal)!=null) store.DeclineTradingBoat();
                }
                Check(store.TraderAnimal!=null && !store.BuyTraderAnimal(out _) && store.HoldTradingBoat(),"reserve cargo");
                string cargo=store.TraderAnimal.id;
                int cost=store.TraderPrice;
                var shelter=layout.Items.Single(i=>i.facility && i.facility.kind==MapFacilityKind.Shelter);
                Check(store.PurchaseBuilding(MapFacilityKind.Shelter),"purchase shelter");
                var cell=map.GetSurfaceTiles().Select(t=>t.coordinate).First(c=>layout.Preview(shelter,c,0).valid);
                Check(layout.Install(shelter,cell,0)==ZooPlacement.Problem.None &&
                    store.Data.work.kind==ZooWorkKind.Shelter && !store.Data.IsInstalled(MapFacilityKind.Shelter) &&
                    !store.BuyTraderAnimal(out _),"no charge during shelter construction");
                long wallet=store.Data.Gold;
                store.Load();
                Check(!store.Recovered && store.OfferHeld && store.TraderAnimal.id==cargo && store.TraderPrice==cost &&
                    !store.BuyTraderAnimal(out _) && store.FinishWork(true) && store.Data.Gold==wallet &&
                    store.BuyTraderAnimal(out var accepted) && accepted.id==cargo && !store.OfferHeld &&
                    store.Data.Gold==wallet-cost && !store.BuyTraderAnimal(out _),"one purchase after shelter completion");
                Debug.Log("ZL_RESERVED_BOAT PASS | legal site required, shelter booking, reload, price, acceptance once");
                Debug.Log("ZL_CONSTRUCTION PASS | install, persistence, reservation, paid/free finishes, rollback and expiry");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".bak", ".damaged", ".tmp" }) File.Delete(path + suffix);
            }
        }
    }
}
