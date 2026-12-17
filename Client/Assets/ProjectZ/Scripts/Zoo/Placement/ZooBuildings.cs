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
        public bool kioskPending;

        public bool IsPurchased(MapFacilityKind kind) => orders.Contains(kind) || IsInstalled(kind);
        public bool IsInstalled(MapFacilityKind kind) => installed.Contains(kind);

        internal void GrantOriginalBuildings()
        {
            orders = new();
            installed = new() { MapFacilityKind.StaffOffice, MapFacilityKind.RestRoom, MapFacilityKind.Shelter, MapFacilityKind.Transport };
            kioskPending = false;
        }

        internal bool ValidBuildings(Dictionary<string, HabitatRegion> habitats)
        {
            if (orders == null || installed == null) return false;
            var owned = new HashSet<MapFacilityKind>();
            foreach (var kind in orders.Concat(installed))
                if (ZooStore.BuildingPrice(kind) < 0 || !owned.Add(kind)) return false;
            if (keepers.Count > 0 && !IsInstalled(MapFacilityKind.StaffOffice) ||
                animals.Any(a => a.Sheltered) && !IsInstalled(MapFacilityKind.Shelter)) return false;
            var recorded = new HashSet<string>();
            foreach (var edit in edits)
                if (edit.install && !(version >= 9 && !string.IsNullOrEmpty(edit.objectId) && habitats.ContainsKey(edit.objectId)) &&
                    !(version >= 7 && ZooDecoration.IsKey(edit.objectId)) &&
                    (edit.erase || string.IsNullOrEmpty(edit.objectId) ||
                    !recorded.Add(edit.objectId) || !installed.Any(k => ZooStore.BuildingId(k) == edit.objectId))) return false;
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
            MapFacilityKind.Transport => 0,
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
            if (price < 0 || Data.IsPurchased(kind)) return false;
            return Trade(-price, () => Data.orders.Add(kind), () => Data.orders.Remove(kind));
        }

        // The edit and the operating state must reach disk together.
        internal bool InstallBuilding(MapFacilityKind kind, ZooEdit install)
        {
            int index = Data.orders.IndexOf(kind);
            if (index < 0 || !install.install || install.erase || Data.IsInstalled(kind) ||
                string.IsNullOrEmpty(install.objectId) || install.objectId != BuildingId(kind)) return false;
            return Trade(0, () =>
            {
                Data.orders.RemoveAt(index);
                Data.installed.Add(kind);
                Data.edits.Add(install);
            }, () =>
            {
                Data.edits.RemoveAt(Data.edits.Count - 1);
                Data.installed.Remove(kind);
                Data.orders.Insert(index, kind);
            });
        }

        public bool PurchaseKiosk() => !Data.kioskPending &&
            Trade(-ZooKiosk.BuildCost, () => Data.kioskPending = true, () => Data.kioskPending = false);

        public bool InstallKiosk(ZooPlacement placement, ZooWalkways roads, Vector2Int cell)
        {
            if (!Data.kioskPending || placement == null || !placement.Uses(this) ||
                !placement.CanHostKiosk(cell, roads)) return false;
            var kiosk = new ZooKiosk { cell = cell };
            roads.RememberSite(kiosk);
            var all = Data.visits.kiosks;
            return Trade(0, () => { all.Add(kiosk); Data.kioskPending = false; },
                () => { all.Remove(kiosk); Data.kioskPending = true; });
        }
    }
}
