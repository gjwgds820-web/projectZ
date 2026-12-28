using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    /// <summary>Walkable union of the pen's hexes, expressed relative to its movable root.</summary>
    public sealed class ZooPen
    {
        // Capture the authored shape before its tiles are released for free
        // placement. Both placement and the herd use the same local geometry,
        // regardless of which is constructed first. It lives only with this map.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HabitatRegion, ZooPen> shapes = new();
        internal static ZooPen For(HabitatRegion region) => shapes.GetValue(region, h => new ZooPen(h));
        internal static void CopyShape(HabitatRegion template, HabitatRegion copy) =>
            shapes.Add(copy, new ZooPen(For(template), copy));

        public readonly HabitatRegion Region;
        internal readonly HabitatRegion Template;
        public readonly Transform Gate;
        public readonly ZooCircuit Circuit;
        public ZooDistrict District { get; internal set; }
        internal int SharedWindows;
        public readonly Vector3 Centre;
        public readonly List<Vector3> Cells = new List<Vector3>();
        readonly List<(Vector3 a, Vector3 b)> edges = new List<(Vector3, Vector3)>();
        readonly List<(Vector2 a, Vector2 b)> waterline = new();
        readonly List<Bounds> obstacles = new List<Bounds>();
        readonly float apothem;
        readonly Vector3[] normals;

        // The staffed gate belongs to a plain fence bay, never the feeding
        // window or a lookout. Choose a dry landing after loading obstacles.
        int serviceIndex = -1;
        public int KeeperBayIndex => serviceIndex < 0 ? serviceIndex = PickKeeperBay() : serviceIndex;
        internal ZooCircuit.Bay KeeperBay => Circuit.Bays[KeeperBayIndex];
        public Vector3 KeeperDoor => KeeperBay.Centre;
        public Vector3 KeeperLanding => KeeperDoor - KeeperBay.normal * 1.36f;
        internal bool KeeperCanStand(Vector3 local) => Fits(local, .30f) && !InWater(local, 0f);

        int PickKeeperBay()
        {
            int best = -1;
            float least = float.PositiveInfinity;
            var bays = Circuit.Bays;
            for (int i = 1; i < bays.Count; ++i)
            {
                var b = bays[i];
                if (b.gate || b.lookout) continue;
                float cost = Mathf.Min(i, bays.Count - i);
                if (b.normal.z > .5f) cost += 12; // rear escarpment
                if (cost < 2) cost += 4; // leave the public feed counter clear
                for (int step=1; step<=4; ++step)
                    if (!KeeperCanStand(b.Centre - b.normal * (.34f * step))) cost += 100;
                if (cost < least) { best = i; least = cost; }
            }
            return best;
        }

        // Start at the visitor connection, follow the shortest side of the
        // viewing loop and turn inward only at the private gate.
        public void AppendKeeperEntry(List<Vector3> path)
        {
            var root = Region.transform;
            var points = Circuit.Points;
            int end = KeeperBayIndex * ZooCircuit.Samples;
            int direction = end <= points.Length / 2 ? 1 : -1;
            for (int i=0;; i=(i+direction+points.Length)%points.Length)
            {
                var point = root.TransformPoint(points[i] + Vector3.up * .071f);
                if (path.Count == 0 || (path[^1] - point).sqrMagnitude > .0001f) path.Add(point);
                if (i == end) break;
            }
            path.Add(root.TransformPoint(KeeperDoor + KeeperBay.normal * .73f + Vector3.up * .063f));
            path.Add(root.TransformPoint(KeeperDoor + Vector3.up * .055f));
            path.Add(root.TransformPoint(KeeperLanding + Vector3.up * .023f));
        }

        // The terrain has only one authored set of tiles. Other copies inherit
        // its immutable local outline, never the template's active map cells.
        ZooPen(ZooPen source, HabitatRegion copy)
        {
            Region = copy;
            Template = source.Region;
            Gate = copy.transform.Find("Gate");
            Circuit = source.Circuit;
            serviceIndex = source.KeeperBayIndex;
            Centre = source.Centre;
            Cells.AddRange(source.Cells);
            edges.AddRange(source.edges);
            waterline = source.waterline;
            obstacles.AddRange(source.obstacles);
            apothem = source.apothem;
            normals = source.normals;
        }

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
                    var vertices = mesh.vertices;
                    ReadWaterline(vertices, mesh.triangles, local);
                    foreach (var v in vertices)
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

        void ReadWaterline(Vector3[] vertices, int[] triangles, Matrix4x4 local)
        {
            // Lagoon.asset has concentric surface fans. The lowest fan is the
            // outer shore, with its centre first in each non-degenerate triangle.
            static bool OnShore(Vector3 v) => Mathf.Abs(v.y - .018f) < .001f;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var centre = vertices[triangles[i]];
                if (!OnShore(centre)) continue;
                var b = vertices[triangles[i + 1]];
                var c = vertices[triangles[i + 2]];
                if (!OnShore(b) || !OnShore(c) || Vector3.Cross(b - centre, c - centre).y < .001f) continue;
                b = local.MultiplyPoint3x4(b);
                c = local.MultiplyPoint3x4(c);
                waterline.Add((new Vector2(b.x, b.z), new Vector2(c.x, c.z)));
            }
        }

        public bool InWater(Vector3 point, float radius)
        {
            var p = new Vector2(point.x, point.z);
            bool inside = false;
            foreach (var (a, b) in waterline)
            {
                var edge = b - a;
                var along = Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude);
                if ((a + along * edge - p).sqrMagnitude < radius * radius) return false;
                if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + edge.x * (p.y - a.y) / edge.y)
                    inside = !inside;
            }
            return inside;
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
        public enum Reject { None, Ownership, Locked, Environment, Capacity, Space, Save, Species, ShelterDebt }
        public readonly ZooStore Store;
        public readonly ZooSpecies Catalog;
        public readonly List<ZooPen> Pens;
        public ZooState Data => Store.Data;
        public ZooHerd(ZooStore store, ZooSpecies catalog, ZooMap map)
        {
            Store = store;
            Catalog = catalog;
            Pens = map.GetHabitats().Select(ZooPen.For).ToList();
        }

        public ZooPen Pen(string id) => Pens.Find(p => p.Region.habitatId == id);
        public bool IsOpen(ZooPen pen) => pen != null && Data.IsOpen(pen.Region) && !Data.Constructing(pen.Region.habitatId);

        public int Cost(ZooPen pen) => ZooStore.LandPrice(pen.Region.environment);

        public bool PurchaseLand(ZooPen pen) => Pens.Contains(pen) && Store.PurchaseLand(pen.Region);

        public bool Renovate(ZooPen pen, int expectedLevel)
        {
            if (Data.HasWork || !Pens.Contains(pen) || !IsOpen(pen)) return false;
            var care = Data.Care(pen.Region.habitatId);
            return care.ExhibitLevel == expectedLevel && Store.Renovate(care);
        }

        public int Count(ZooPen p)
        {
            string id = p.Region.habitatId;
            int count = 0;
            foreach (var a in Data.animals)
                if (a.habitatId == id) ++count;
            return count;
        }

        // A pen takes its species from its residents. Removing the last one
        // immediately frees the pen, including after a rolled-back placement.
        public string SpeciesKey(ZooPen pen)
        {
            if (pen == null) return null;
            string id = pen.Region.habitatId;
            foreach (var a in Data.animals)
                if (a.habitatId == id) return a.prefabKey;
            return null;
        }

        public bool AcceptsSpecies(ZooAnimal animal, ZooPen pen)
        {
            if (animal == null || pen == null) return false;
            string key = SpeciesKey(pen);
            return key == null || key == animal.prefabKey;
        }

        public float Radius(ZooAnimal a) => Catalog.Visual(a.prefabKey).Radius + .12f;
        public bool Free(ZooAnimal a, ZooPen p, Vector3 point)
        {
            float radius = Radius(a);
            if (!p.Fits(point, radius)) return false;
            if (a.prefabKey == "Goldfish" && !p.InWater(point, radius)) return false;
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
            return CheckSite(a,p,point);
        }

        // Arrival offers are evaluated before ownership or payment, using exactly
        // the same environment, species, capacity and geometry checks as placement.
        public ZooPen TraderDestination(ZooAnimal animal) =>
            animal == null ? null : Pens.FirstOrDefault(p => IsOpen(p) && animal.allowed.Contains(p.Region.environment) &&
                CheckSite(animal,p,Suggest(animal,p)) == Reject.None);

        Reject CheckSite(ZooAnimal a, ZooPen p, Vector3 point)
        {
            if (a == Data.OpeningZebra) return Reject.Locked;
            if (p == null || !Pens.Contains(p) || !IsOpen(p)) return Reject.Locked;
            if (!a.allowed.Contains(p.Region.environment)) return Reject.Environment;
            if (!AcceptsSpecies(a, p)) return Reject.Species;
            if (a.habitatId != p.Region.habitatId && Count(p) >= p.Region.capacity) return Reject.Capacity;
            return Free(a, p, point) ? Reject.None : Reject.Space;
        }

        public Vector3 Suggest(ZooAnimal a, ZooPen p)
        {
            if (!AcceptsSpecies(a, p) || (a.habitatId != p.Region.habitatId && Count(p) >= p.Region.capacity)
                || Free(a, p, p.Centre)) return p.Centre;
            // Reserve room for a pair on each hex. A resident at the exact
            // middle can otherwise block both halves of a small habitat.
            float radius = Radius(a);
            foreach (var cell in p.Cells)
            {
                var tangent = Vector3.Cross(Vector3.up, cell - p.Centre).normalized * (radius + .02f);
                if (Free(a, p, cell + tangent)) return cell + tangent;
                if (Free(a, p, cell - tangent)) return cell - tangent;
            }
            foreach (var cell in p.Cells)
            {
                if (Free(a, p, cell)) return cell;
                for (int i = 0; i < 12; i++)
                {
                    Vector3 point = cell + Quaternion.Euler(0, 30 * i, 0) * Vector3.right * 1.12f;
                    if (Free(a, p, point)) return point;
                }
            }
            // Residents wander away from their original positions. Search
            // the remaining gaps, including those between adjacent hexes.
            const float step = .25f;
            foreach (var cell in p.Cells)
            for (int x = -10; x <= 10; x++)
            for (int z = -10; z <= 10; z++)
            {
                var point = cell + new Vector3(x * step, 0, z * step);
                if (Free(a, p, point)) return point;
            }
            return p.Centre;
        }

        public Reject Place(ZooAnimal a, ZooPen p, Vector3 point)
        {
            var reason = Check(a, p, point);
            if (reason != Reject.None) return reason;
            if (!Store.SettleShelterFees()) return Reject.Save;
            if (a.pending && Data.shelterDebt > 0) return Reject.ShelterDebt;
            long now = Store.Now;
            long previousTime = Data.settledAt;
            Data.Settle(now);
            var before = (a.habitatId, a.x, a.z, a.yaw, a.pending, a.shelterSince, a.shelterBilledAt, a.autoCareFrom, a.lastMealAt);
            var previousNeeds = a.needs;
            a.shelterSince = a.shelterBilledAt = 0;
            if (a.habitatId != p.Region.habitatId) a.autoCareFrom = now;
            if (!a.Exhibited && a.lastMealAt == 0)
            {
                a.lastMealAt = now;
                a.SetFullness(now, ZooAnimal.MealSeconds);
            }
            a.pending = false;
            a.habitatId = p.Region.habitatId;
            a.x = point.x; a.z = point.z; a.yaw = 205;
            if (Store.Save()) return Reject.None;
            Data.settledAt = previousTime;
            a.needs = previousNeeds;
            (a.habitatId, a.x, a.z, a.yaw, a.pending, a.shelterSince, a.shelterBilledAt, a.autoCareFrom, a.lastMealAt) = before;
            return Reject.Save;
        }
    }
}
