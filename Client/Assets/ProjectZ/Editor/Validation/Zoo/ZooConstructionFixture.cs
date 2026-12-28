using System;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Helpers for checks whose subject is an operating facility. Always book
    // through the live API and exercise the real finish/save path. Advance only
    // this job's age so employee, animal and incubation fixture clocks stay exact.
    static class ZooConstructionFixture
    {
        static bool Finish(ZooStore store, ZooWorkKind expected)
        {
            var job = store.Data.work;
            int duration = ZooWork.Duration(expected);
            if (job.kind != expected || duration <= 0 || job.finish - job.start != duration ||
                store.Data.WorkRemaining(store.Now) <= 0 || store.FinishWork())
                throw new InvalidOperationException("Expected a timed booking for " + expected);

            long balance = store.Data.goldUnits;
            long diamonds = store.Data.diamonds;
            store.Data.work.start -= duration;
            store.Data.work.finish -= duration;
            if (store.Data.WorkRemaining(store.Now) != 0 || !store.FinishWork() || store.Data.HasWork ||
                store.Data.diamonds != diamonds || store.Data.goldUnits != balance)
                throw new InvalidOperationException("Failed to complete " + expected + " at expiry: " + store.Error);
            return true;
        }

        public static ZooPlacement.Problem InstallFinished(this ZooPlacement plan, ZooStore store,
            ZooPlacement.Item item, Vector2Int cell, int rotation)
        {
            var result = plan.Install(item, cell, rotation);
            if (result == ZooPlacement.Problem.None && !item.IsDecoration)
                Finish(store, item.habitat ? ZooWorkKind.Habitat :
                    item.facility.kind == MapFacilityKind.StaffOffice ? ZooWorkKind.Office : ZooWorkKind.Shelter);
            return result;
        }

        public static bool InstallKioskFinished(this ZooStore store, ZooPlacement plan, ZooWalkways roads, Vector2Int cell) =>
            store.InstallKiosk(plan, roads, cell) && Finish(store, ZooWorkKind.Kiosk);

        public static bool RestoreKioskFinished(this ZooStore store, ZooPlacement plan, ZooWalkways roads, ZooKiosk kiosk, Vector2Int cell) =>
            store.RestoreKiosk(plan, roads, kiosk, cell) && Finish(store, ZooWorkKind.Kiosk);

        public static bool UpgradeKioskFinished(this ZooStore store, ZooKiosk kiosk) =>
            store.UpgradeKiosk(kiosk) && Finish(store, ZooWorkKind.KioskUpgrade);

        public static bool UpgradePortFinished(this ZooStore store) =>
            store.UpgradePort() && Finish(store, ZooWorkKind.PortUpgrade);

        public static bool ExpandOfficeFinished(this ZooStore store, int stage) =>
            store.ExpandOffice(stage) && Finish(store, ZooWorkKind.OfficeExpansion);

        public static bool PlaceIncubatorFinished(this ZooStore store, int slot) =>
            store.PlaceIncubator(slot) && Finish(store, ZooWorkKind.Incubator);

        public static bool UpgradeIncubatorFinished(this ZooStore store, int slot) =>
            store.UpgradeIncubator(slot) && Finish(store, ZooWorkKind.IncubatorUpgrade);
    }
}
