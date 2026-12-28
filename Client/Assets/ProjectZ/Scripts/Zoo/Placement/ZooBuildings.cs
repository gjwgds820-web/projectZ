using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        public List<MapFacilityKind> orders = new();
        public List<MapFacilityKind> installed = new();
        public bool sharedOfficeLayout;
        // One-based edit boundary. Historical roads were routed around this building.
        public int retiredTransportBoundary;
        public bool kioskPending;
        public bool juicePending, giftPending, restPending;
        public ZooKioskKind pendingKioskKind;
        public List<ZooKiosk> storedKiosks => visits.storedKiosks;
        public int KioskStock => storedKiosks.Count + (kioskPending ? 1 : 0) + (juicePending ? 1 : 0) +
            (giftPending ? 1 : 0) + (restPending ? 1 : 0);

        public bool HasKioskOrder(ZooKioskKind kind) => kind switch
        {
            ZooKioskKind.Snack => kioskPending,
            ZooKioskKind.Juice => juicePending,
            ZooKioskKind.Gift => giftPending,
            ZooKioskKind.Rest => restPending,
            _ => false
        };

        internal void SetKioskOrder(ZooKioskKind kind, bool value)
        {
            switch (kind)
            {
                case ZooKioskKind.Snack: kioskPending = value; break;
                case ZooKioskKind.Juice: juicePending = value; break;
                case ZooKioskKind.Gift: giftPending = value; break;
                case ZooKioskKind.Rest: restPending = value; break;
            }
        }

        public bool IsPurchased(MapFacilityKind kind) => orders.Contains(kind) || Placed(kind);
        public bool IsInstalled(MapFacilityKind kind) => Placed(kind) && !work.Blocks(kind);
        internal bool Placed(MapFacilityKind kind) => installed.Contains(kind) ||
            kind == MapFacilityKind.StaffOffice && installed.Contains(MapFacilityKind.RestRoom);

        internal void GrantOriginalBuildings()
        {
            orders = new();
            installed = new() { MapFacilityKind.StaffOffice, MapFacilityKind.RestRoom, MapFacilityKind.Shelter, MapFacilityKind.Transport };
            kioskPending = juicePending = giftPending = restPending = false;
            pendingKioskKind = ZooKioskKind.Snack;
        }

        internal void RetireTransport()
        {
            orders.Remove(MapFacilityKind.Transport);
            if (installed.Remove(MapFacilityKind.Transport))
                retiredTransportBoundary = edits.Count + 1;
        }

        internal bool ValidBuildings(Dictionary<string, HabitatRegion> habitats)
        {
            if (orders == null || installed == null || ZooKiosk.Cost(pendingKioskKind) < 0 || !ValidStaffRoom()) return false;
            var owned = new HashSet<MapFacilityKind>();
            foreach (var kind in orders.Concat(installed))
                if ((kind != MapFacilityKind.Transport && ZooStore.BuildingPrice(kind) < 0) || !owned.Add(kind)) return false;
            if (retiredTransportBoundary < 0 || retiredTransportBoundary > edits.Count + 1 ||
                retiredTransportBoundary > 0 && owned.Contains(MapFacilityKind.Transport)) return false;
            if (keepers.Count > 0 && !IsInstalled(MapFacilityKind.StaffOffice) ||
                animals.Any(a => a.Sheltered) && !IsInstalled(MapFacilityKind.Shelter)) return false;
            var recorded = new HashSet<string>();
            for (int i = 0; i < edits.Count; i++)
            {
                var edit = edits[i];
                if (retiredTransportBoundary > 0 && (i < retiredTransportBoundary - 1
                    ? edit.roadCount > retiredTransportBoundary - 1 - i
                    : edit.objectId == ZooStore.BuildingId(MapFacilityKind.Transport))) return false;
                if (!edit.install || version >= 9 && !string.IsNullOrEmpty(edit.objectId) && habitats.ContainsKey(edit.objectId) ||
                    version >= 7 && ZooDecoration.IsKey(edit.objectId)) continue;
                if (edit.erase || string.IsNullOrEmpty(edit.objectId) || !recorded.Add(edit.objectId)) return false;
                if (retiredTransportBoundary > 0 && edit.objectId == ZooStore.BuildingId(MapFacilityKind.Transport)) continue;
                if (!installed.Any(k => ZooStore.BuildingId(k) == edit.objectId)) return false;
            }
            return true;
        }
    }

    public sealed partial class ZooStore
    {
        public static int BuildingPrice(MapFacilityKind kind) => kind switch
        {
            MapFacilityKind.StaffOffice => 20,
            MapFacilityKind.RestRoom => 15,
            MapFacilityKind.Shelter => 25,
            _ => -1
        };

        internal static string BuildingId(MapFacilityKind kind) => kind switch
        {
            MapFacilityKind.StaffOffice => "staff_office",
            MapFacilityKind.RestRoom => "rest_room",
            MapFacilityKind.Shelter => "shelter",
            MapFacilityKind.Transport => "transport",
            _ => null
        };

        // The receipt is durable before the player starts choosing a site.
        public bool PurchaseBuilding(MapFacilityKind kind)
        {
            int price = BuildingPrice(kind);
            if (kind == MapFacilityKind.RestRoom || price < 0 || Data.IsPurchased(kind)) return false;
            return Trade(-price, () => Data.orders.Add(kind), () => Data.orders.Remove(kind));
        }

        // The edit and the operating state must reach disk together.
        internal bool InstallBuilding(MapFacilityKind kind, ZooEdit install)
        {
            int index = Data.orders.IndexOf(kind);
            if (kind == MapFacilityKind.RestRoom || BuildingPrice(kind) < 0 || index < 0 || !install.install || install.erase || Data.IsInstalled(kind) ||
                string.IsNullOrEmpty(install.objectId) || install.objectId != BuildingId(kind)) return false;
            bool previousOfficeLayout=Data.sharedOfficeLayout;
            var job = Order(kind == MapFacilityKind.StaffOffice ? ZooWorkKind.Office : ZooWorkKind.Shelter, install.objectId);
            return Book(0, job, () =>
            {
                if(kind==MapFacilityKind.StaffOffice) Data.sharedOfficeLayout=true;
                Data.orders.RemoveAt(index);
                Data.installed.Add(kind);
                Data.edits.Add(install);
            }, () =>
            {
                Data.edits.RemoveAt(Data.edits.Count - 1);
                Data.installed.Remove(kind);
                Data.sharedOfficeLayout=previousOfficeLayout;
                Data.orders.Insert(index, kind);
            });
        }

        public bool PurchaseKiosk(ZooKioskKind kind = ZooKioskKind.Snack)
        {
            int price = ZooKiosk.Cost(kind);
            if (price < 0 || Data.HasKioskOrder(kind)) return false;
            var previous = Data.pendingKioskKind;
            return Trade(-price, () =>
            {
                Data.SetKioskOrder(kind, true);
                Data.pendingKioskKind = kind;
            }, () =>
            {
                Data.SetKioskOrder(kind, false);
                Data.pendingKioskKind = previous;
            });
        }

        public bool InstallKiosk(ZooPlacement placement, ZooWalkways roads, Vector2Int cell)
        {
            var kind = Data.pendingKioskKind;
            if (!Data.HasKioskOrder(kind) || placement == null || !placement.Uses(this) ||
                !placement.CanHostKiosk(cell, roads)) return false;
            int due = placement.SiteBalance(cell, kind);
            var kiosk = new ZooKiosk { cell = cell, kind = kind, constructing = true,
                siteCredit = kind == ZooKioskKind.Rest ? 0 : placement.SitePrice(cell, kind) };
            kiosk.InitializeRetail(Data.visits.KioskDay);
            roads.RememberSite(kiosk);
            var all = Data.visits.kiosks;
            return Book(due, Order(ZooWorkKind.Kiosk, cell:cell), () => { all.Add(kiosk); Data.SetKioskOrder(kind, false); },
                () => { all.Remove(kiosk); Data.SetKioskOrder(kind, true); });
        }

        public bool StoreKiosk(ZooKiosk kiosk)
        {
            if (kiosk == null || Data.work.AtKiosk(kiosk) || !Data.visits.Valid() || !SettleKioskRent() || kiosk.rent.debt != 0) return false;
            var active = Data.visits.kiosks;
            int index = active.IndexOf(kiosk);
            if (index < 0) return false;
            var before = (kiosk.cell, kiosk.counterOffset, kiosk.stopOffset);
            return Trade(0, () =>
            {
                active.RemoveAt(index);
                kiosk.cell = default;
                kiosk.counterOffset = kiosk.stopOffset = default;
                Data.storedKiosks.Add(kiosk);
            }, () =>
            {
                Data.storedKiosks.Remove(kiosk);
                (kiosk.cell, kiosk.counterOffset, kiosk.stopOffset) = before;
                active.Insert(index, kiosk);
            });
        }

        public bool MoveKiosk(ZooPlacement placement, ZooWalkways roads, ZooKiosk kiosk, Vector2Int cell) =>
            PlaceKioskCopy(placement, roads, kiosk, cell, restoring: false);

        public bool RestoreKiosk(ZooPlacement placement, ZooWalkways roads, ZooKiosk kiosk, Vector2Int cell) =>
            PlaceKioskCopy(placement, roads, kiosk, cell, restoring: true);

        // Keep the old counter live during a move preview. Only the final, valid
        // site is committed, without consuming a separate unplaced purchase.
        bool PlaceKioskCopy(ZooPlacement placement, ZooWalkways roads, ZooKiosk kiosk, Vector2Int cell, bool restoring)
        {
            if (kiosk == null || Data.work.AtKiosk(kiosk) || restoring && Data.HasWork || placement == null || !placement.Uses(this) || !Data.visits.Valid()) return false;
            var active = Data.visits.kiosks;
            int index = (restoring ? Data.storedKiosks : active).IndexOf(kiosk);
            if (index < 0 || !placement.CanHostKiosk(cell, roads, restoring ? null : kiosk)) return false;
            if (!SettleKioskRent() || kiosk.rent.debt != 0) return false;
            var before = (kiosk.cell, kiosk.counterOffset, kiosk.stopOffset, kiosk.siteCredit, kiosk.gateBonus,
                kiosk.rent, kiosk.currentSite);
            int due = placement.SiteBalance(cell, kiosk.kind, kiosk);
            return Trade(-due, () =>
            {
                // Moving to a cheaper pitch never refunds gold or resets the paid allowance.
                if (kiosk.kind != ZooKioskKind.Rest)
                    kiosk.siteCredit = System.Math.Max(kiosk.siteCredit, placement.SitePrice(cell, kiosk.kind));
                kiosk.Relocate(Data.visits.KioskDay, placement.SitePrice(cell, kiosk.kind));
                kiosk.cell = cell;
                roads.RememberSite(kiosk);
                if (!restoring) return;
                kiosk.constructing = true;
                Data.work = Order(ZooWorkKind.Kiosk, cell:cell);
                Data.storedKiosks.RemoveAt(index);
                active.Add(kiosk);
            }, () =>
            {
                (kiosk.cell, kiosk.counterOffset, kiosk.stopOffset, kiosk.siteCredit, kiosk.gateBonus,
                    kiosk.rent, kiosk.currentSite) = before;
                if (!restoring) return;
                Data.work = default;
                kiosk.constructing = false;
                active.Remove(kiosk);
                Data.storedKiosks.Insert(index, kiosk);
            });
        }
    }
}
