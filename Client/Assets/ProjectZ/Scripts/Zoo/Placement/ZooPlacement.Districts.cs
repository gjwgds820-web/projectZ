using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    [Flags]
    public enum ZooDistrict { None = 0, Loop = 1, Plaza = 2, Pond = 4, Garden = 8, Access = 16 }

    // Derived only from the committed layout. Never save bonuses, so moving,
    // storing, undoing or replaying an item cannot leave a stale effect.
    public sealed partial class ZooPlacement
    {
        readonly HashSet<Cell> plazas = new();
        readonly Dictionary<Cell,string> plants = new();
        readonly HashSet<Cell> visitedPlants = new();
        readonly List<Cell> cluster = new();
        readonly HashSet<ZooPen> nearby = new();
        readonly HashSet<Cell> frontier = new();

        public bool IsPlaza(Cell cell) => plazas.Contains(cell);
        public int PlazaCount => plazas.Count;
        public int GardenCount { get; private set; }
        internal int DistrictVersion { get; private set; }

        public static bool PairedService(IReadOnlyList<ZooKiosk> shops, Cell site, ZooKioskKind kind, ZooKiosk moving = null)
        {
            if (shops == null) return false;
            for (int i = 0; i < shops.Count; i++)
            {
                var other = shops[i];
                if (other.constructing || other == moving || (other.kind == ZooKioskKind.Rest) == (kind == ZooKioskKind.Rest)) continue;
                if (Distance(site, other.cell) == 1) return true;
            }
            return false;
        }

        public static int ServiceRate(IReadOnlyList<ZooKiosk> shops, Cell site, ZooKioskKind kind, int level, ZooKiosk moving = null)
            => Math.Min(100, ZooKiosk.Rate(kind, level) + (PairedService(shops,site,kind,moving) ? 10 : 0));

        // Use stable axial distance, not the current number of roads or unlocked parcels.
        // The central price band has the base 5% visit chance. The outer bands vary it by ±2 points.
        int SiteBand(Cell cell) => Math.Max(0, 4 - Distance(EntryCell, cell) / 4);
        internal int GateBonus(Cell cell, ZooKioskKind kind) => kind == ZooKioskKind.Rest ? 0 : SiteBand(cell) - 2;
        public int SitePrice(Cell cell, ZooKioskKind kind) =>
            kind == ZooKioskKind.Rest ? ZooKiosk.Cost(kind) : (1 + SiteBand(cell)) * ZooKiosk.BuildCost;

        public int SiteBalance(Cell cell, ZooKioskKind kind, ZooKiosk copy = null)
        {
            int credit = Math.Max(ZooKiosk.Cost(kind), copy?.siteCredit ?? 0);
            int price = SitePrice(cell, kind);
            return Math.Max(0, price - credit) + (copy?.RelocationRent(store.Data.visits.KioskDay, price) ?? 0);
        }

        public static int ServiceRate(IReadOnlyList<ZooKiosk> shops, ZooKiosk kiosk) =>
            !kiosk.Serving ? 0 : MenuRate(shops, kiosk.cell, kiosk.kind, kiosk.level, kiosk, kiosk.gateBonus, kiosk.StockedMenu);

        public int PreviewServiceRate(IReadOnlyList<ZooKiosk> shops, Cell site, ZooKioskKind kind,
            int level, ZooKiosk copy = null, int bits = 0) =>
            MenuRate(shops, site, kind, level, copy, GateBonus(site, kind), bits == 0 ? copy?.Products ?? 1 : bits);

        static int MenuRate(IReadOnlyList<ZooKiosk> shops, Cell site, ZooKioskKind kind, int level,
            ZooKiosk copy, int bonus, int bits) =>
            Math.Clamp(ServiceRate(shops, site, kind, level, copy) + bonus + ZooKiosk.MenuDemand(kind, bits), 1, 100);

        static int Distance(Cell a, Cell b)
        {
            var d = a - b;
            return Math.Max(Math.Abs(d.x + d.y), Math.Max(Math.Abs(d.x), Math.Abs(d.y)));
        }

        void NearbyPens(Cell site)
        {
            // A walkway occupies the first ring. A garden or pond can abut
            // its outer edge in the second ring without blocking a visitor.
            nearby.Clear();
            for (int q = -2; q <= 2; q++)
                for (int r = Math.Max(-2, -2 - q); r <= Math.Min(2, 2 - q); r++)
                    if (occupants.TryGetValue(site + new Cell(q,r), out var item) && item.habitat &&
                        IsPublicPath(PenAccess(item.pen))) nearby.Add(item.pen);
        }

        void RefreshDistricts()
        {
            DistrictVersion++;
            plazas.Clear();
            plants.Clear();
            visitedPlants.Clear();
            GardenCount = 0;
            foreach (var item in items)
            {
                if (!item.Installed) continue;
                var origin = CellAt(item.Position);
                if (item.IsDecoration)
                {
                    string key = item.root.name;
                    if (ZooDecoration.DesignOf(key).garden) plants[origin] = key;
                    continue;
                }
                if (!item.habitat) continue;

                var pen = item.pen;
                pen.District = ZooDistrict.None;
                pen.SharedWindows = SharedSeats(pen);
                if (!IsPublicPath(PenAccess(pen))) continue;
                frontier.Clear();
                int sides = 0;
                foreach (var offset in item.footprint)
                    for (int i = 0; i < 6; ++i)
                    {
                        var road = origin + TurnCell(offset, item.Turns) + HexGrid.Directions[i];
                        if (!IsPublicPath(road)) continue;
                        frontier.Add(road);
                        sides |= 1 << i;
                    }

                // Count separated roads as well as orientations. Three paving
                // hexes along one straight run are not a completed circuit.
                bool opposite = false;
                int directions = 0;
                for (int i = 0; i < 6; i++)
                    if ((sides & (1 << i)) != 0)
                    {
                        directions++;
                        opposite |= (sides & (1 << ((i + 3) % 6))) != 0;
                    }
                if (opposite && frontier.Count >= 2) pen.District |= ZooDistrict.Access;
                if (opposite && directions >= 3 && frontier.Count >= 4) pen.District |= ZooDistrict.Loop;
            }

            foreach (var cell in added)
            {
                if (IsStaffPath(cell)) continue;
                int roads = 0;
                foreach (var d in HexGrid.Directions) if (IsPublicPath(cell + d)) roads++;
                if (roads < 3) continue;
                NearbyPens(cell);
                if (nearby.Count < 3) continue;
                plazas.Add(cell);
                foreach (var pen in nearby) pen.District |= ZooDistrict.Plaza;
            }

            foreach (var (site, sku) in plants)
            {
                if (sku == "LilyPond")
                {
                    NearbyPens(site);
                    foreach (var pen in nearby)
                        if (pen.Region.environment == HabitatEnvironment.Waterside) pen.District |= ZooDistrict.Pond;
                }
                if (!visitedPlants.Add(site)) continue;
                cluster.Clear();
                cluster.Add(site);
                for (int i = 0; i < cluster.Count; i++)
                    foreach (var d in HexGrid.Directions)
                    {
                        var n = cluster[i] + d;
                        if (plants.TryGetValue(n, out var other) && other == sku && visitedPlants.Add(n)) cluster.Add(n);
                    }
                if (cluster.Count < 3) continue;
                GardenCount++;
                foreach (var garden in cluster)
                {
                    NearbyPens(garden);
                    foreach (var pen in nearby) pen.District |= ZooDistrict.Garden;
                }
            }
        }

        int SharedSeats(ZooPen pen)
        {
            var loop = pen.Circuit;
            int omit = 0;
            for (int i = 0; i < loop.Stops.Length; i++)
            {
                int k = loop.Stops[i];
                if (Math.Abs(loop.Bays[k / ZooCircuit.Samples].normal.x) < .9f) continue;
                var seat = pen.Region.transform.TransformPoint(loop.Points[k] + loop.Normal(k)*1.1f);
                if (OverPaving(CellAt(seat),seat,1.3f))
                {
                    omit |= 1 << i;
                    continue;
                }
                foreach (var other in circuits)
                {
                    if (pen == other) continue;
                    if (!other.Circuit.Overlaps(other.Region.transform.InverseTransformPoint(seat), 1.3f)) continue;
                    omit |= 1 << i;
                    break;
                }
            }
            return omit;
        }
    }
}
