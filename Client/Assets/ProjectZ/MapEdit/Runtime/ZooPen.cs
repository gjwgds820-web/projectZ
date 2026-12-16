using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    /// <summary>Walkable union of the pen's hexes, expressed relative to its movable root.</summary>
    public sealed class ZooPen
    {
        public readonly HabitatRegion Region;
        public readonly Transform Gate;
        public readonly ZooCircuit Circuit;
        public readonly Vector3 Centre;
        public readonly List<Vector3> Cells = new List<Vector3>();
        readonly List<(Vector3 a, Vector3 b)> edges = new List<(Vector3, Vector3)>();
        readonly List<Bounds> obstacles = new List<Bounds>();
        readonly float apothem;
        readonly Vector3[] normals;

        public ZooPen(HabitatRegion region)
        {
            Region = region;
            var map = region.Map;
            var cells = region.GetTiles().Select(t => t.coordinate).ToHashSet();
            var root = region.transform;
            Gate = root.Find("Gate");
            normals = HexGrid.Directions.Select(d => map.CellPosition(d).normalized).ToArray();
            apothem = map.hexRadius * Mathf.Sqrt(3) * .5f;
            foreach (var cell in cells.OrderBy(c => c.y).ThenBy(c => c.x))
            {
                var p = root.InverseTransformPoint(map.transform.TransformPoint(map.CellPosition(cell)));
                Cells.Add(p);
                Centre += p;
                for (int i = 0; i < 6; i++)
                {
                    // Keep animals inside even across the open visitor gate.
                    if (cells.Contains(map.NeighbourAcrossEdge(cell, i))) continue;
                    edges.Add((p + HexGrid.Corner(i, map.hexRadius, map.orientation),
                               p + HexGrid.Corner(i + 1, map.hexRadius, map.orientation)));
                }
            }
            if (Cells.Count > 0) Centre /= Cells.Count;
            Circuit = new ZooCircuit(this);
            var decor = root.Find("Decorations");
            if (decor)
                foreach (var r in decor.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.name.StartsWith("Plant_") || r.bounds.size.y < .18f) continue;
                    var b = r.bounds;
                    var p = root.InverseTransformPoint(b.center);
                    p.y = 0;
                    obstacles.Add(new Bounds(p, b.size));
                }

            // The lagoon starts hidden. Use mesh coordinates so an unlocked shore and a reload agree.
            var shore = root.Find("AfterClearing");
            if (!shore) return;
            foreach (var filter in shore.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh) continue;
                var local = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Bounds? bounds = null;
                void Add(Vector3 point)
                {
                    var p = local.MultiplyPoint3x4(point);
                    var b = bounds ?? new Bounds(p, Vector3.zero);
                    b.Encapsulate(p);
                    bounds = b;
                }
                if (filter.name == "Lagoon")
                {
                    // The water and waterfall are one mesh. Only the raised formation blocks movement.
                    if (!mesh.isReadable) continue;
                    foreach (var v in mesh.vertices)
                        if (local.MultiplyPoint3x4(v).y > .2f) Add(v);
                }
                else for (int i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    Add(mesh.bounds.center + Vector3.Scale(mesh.bounds.extents, sign));
                }
                if (!bounds.HasValue || bounds.Value.size.y < .18f) continue;
                var c = bounds.Value.center;
                c.y = 0;
                obstacles.Add(new Bounds(c, bounds.Value.size));
            }
        }

        public bool Fits(Vector3 point, float radius)
        {
            if (float.IsNaN(point.x) || float.IsNaN(point.z) || float.IsInfinity(point.x) || float.IsInfinity(point.z)) return false;
            point.y = 0;
            bool inTile = false;
            foreach (var centre in Cells)
            {
                var offset = point - centre;
                bool inside = true;
                foreach (var normal in normals)
                {
                    if (Vector3.Dot(offset, normal) > apothem + .0001f) { inside = false; break; }
                }
                if (inside) { inTile = true; break; }
            }
            if (!inTile) return false;
            float r2 = radius * radius;
            foreach (var (a, b) in edges)
            {
                var d = b - a;
                var nearest = a + d * Mathf.Clamp01(Vector3.Dot(point - a, d) / d.sqrMagnitude);
                if ((nearest - point).sqrMagnitude < r2) return false;
            }
            foreach (var obstacle in obstacles)
                if (obstacle.SqrDistance(point) < r2) return false;
            return true;
        }
    }

    public sealed class ZooHerd
    {
        public enum Reject { None, Ownership, Locked, Environment, Capacity, Space, Save, Expired }
        public readonly ZooStore Store;
        public readonly ZooSpecies Catalog;
        public readonly List<ZooPen> Pens;
        public ZooState Data => Store.Data;
        public ZooHerd(ZooStore store, ZooSpecies catalog, ZooMap map)
        {
            Store = store;
            Catalog = catalog;
            Pens = map.GetHabitats().Select(h => new ZooPen(h)).ToList();
        }

        public ZooPen Pen(string id) => Pens.Find(p => p.Region.habitatId == id);
        public bool IsOpen(ZooPen pen) => pen != null && Data.IsOpen(pen.Region);

        public int Cost(ZooPen pen) => pen.Region.environment switch
        {
            HabitatEnvironment.Forest => 60,
            HabitatEnvironment.Waterside => 240,
            _ => 0
        };

        public bool Open(ZooPen pen)
        {
            if (!Pens.Contains(pen) || IsOpen(pen) || Cost(pen) == 0) return false;
            Data.Settle(Store.Now);
            int cost = Cost(pen);
            if (Data.Gold < cost) return false;
            var before = (Data.goldUnits, Data.forestOpen, Data.shoreOpen);
            Data.goldUnits -= cost * 36000L;
            if (pen.Region.environment == HabitatEnvironment.Forest) Data.forestOpen = true;
            else Data.shoreOpen = true;
            if (Store.Save()) return true;
            (Data.goldUnits, Data.forestOpen, Data.shoreOpen) = before;
            return false;
        }

        public bool Renovate(ZooPen pen, int expectedLevel)
        {
            if (Data.HasRenovation || !Pens.Contains(pen) || !IsOpen(pen)) return false;
            var care = Data.Care(pen.Region.habitatId);
            return care.ExhibitLevel == expectedLevel && Store.Renovate(care);
        }

        public int Count(ZooPen p) => Data.animals.Count(a => a.habitatId == p.Region.habitatId);
        public float Radius(ZooAnimal a) => Catalog.Visual(a.prefabKey).Radius + .12f;
        public bool Free(ZooAnimal a, ZooPen p, Vector3 point)
        {
            float radius = Radius(a);
            if (!p.Fits(point, radius)) return false;
            foreach (var other in Data.animals)
            {
                if (other == a || other.habitatId != p.Region.habitatId) continue;
                float distance = radius + Radius(other);
                if ((other.Offset - point).sqrMagnitude < distance * distance) return false;
            }
            return true;
        }

        public Reject Check(ZooAnimal a, ZooPen p, Vector3 point)
        {
            if (a == null || !Data.animals.Contains(a)) return Reject.Ownership;
            if (a.Expired(Store.Now)) return Reject.Expired;
            if (p == null || !Pens.Contains(p) || !IsOpen(p)) return Reject.Locked;
            if (!a.allowed.Contains(p.Region.environment)) return Reject.Environment;
            if (a.habitatId != p.Region.habitatId && Count(p) >= p.Region.capacity) return Reject.Capacity;
            return Free(a, p, point) ? Reject.None : Reject.Space;
        }

        public Vector3 Suggest(ZooAnimal a, ZooPen p)
        {
            if (Free(a, p, p.Centre)) return p.Centre;
            foreach (var cell in p.Cells)
            {
                if (Free(a, p, cell)) return cell;
                for (int i = 0; i < 12; i++)
                {
                    Vector3 point = cell + Quaternion.Euler(0, 30 * i, 0) * Vector3.right * 1.12f;
                    if (Free(a, p, point)) return point;
                }
            }
            return p.Centre;
        }

        public Reject Place(ZooAnimal a, ZooPen p, Vector3 point)
        {
            var reason = Check(a, p, point);
            if (reason != Reject.None) return reason;
            long now = Store.Now;
            if (a.Expired(now)) return Reject.Expired;
            Data.Settle(now);
            var before = (a.habitatId, a.x, a.z, a.yaw, a.pending, a.shelterSince, a.shelterUsed);
            if (a.Sheltered)
            {
                a.shelterUsed = ZooAnimal.StayLimit - a.Remaining(now);
                a.shelterSince = 0;
            }
            a.pending = false;
            a.habitatId = p.Region.habitatId;
            a.x = point.x; a.z = point.z; a.yaw = 205;
            if (Store.Save()) return Reject.None;
            (a.habitatId, a.x, a.z, a.yaw, a.pending, a.shelterSince, a.shelterUsed) = before;
            return Reject.Save;
        }
    }
}
