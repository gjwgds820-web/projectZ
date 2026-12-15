using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    /// <summary>A world-space graph of the actual paving. Rebuild after layout edits.</summary>
    public sealed class ZooWalkways
    {
        const float PlazaRadius = 3.25f;
        const int RingSteps = 40;
        readonly Vector3 plaza;
        readonly ZooPlacement placement;
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<List<int>> edges = new List<List<int>>();
        readonly Dictionary<Cell, int> nodes = new Dictionary<Cell, int>();
        readonly Dictionary<Cell, (int stop, Vector3 site)> sites = new Dictionary<Cell, (int, Vector3)>();
        readonly int[] ring = new int[RingSteps];
        readonly float[] distance;
        readonly int[] previous;
        readonly SortedSet<(float cost, int node)> open = new SortedSet<(float, int)>();

        public Vector3 Gate { get; }
        public IEnumerable<Cell> Sites => sites.Keys;
        public bool CanBuild(Cell cell) => sites.ContainsKey(cell);
        public Vector3 Spot(Cell cell) => sites.TryGetValue(cell, out var site)
            ? points[site.stop] : points[Nearest(placement.Centre(cell))];
        public Vector3 KioskPosition(Cell cell) => sites.TryGetValue(cell, out var site)
            ? site.site : placement.Centre(cell);
        public Quaternion KioskRotation(Cell cell) => sites.TryGetValue(cell, out var site)
            ? Quaternion.LookRotation(Flat(points[site.stop] - site.site)) : Quaternion.identity;

        public ZooWalkways(ZooMap map, ZooPlacement placement)
        {
            this.placement = placement;
            var layout = map.GetComponent<ZooLayout>();
            plaza = layout.decorations.Find("Fountain").position;
            Gate = Raise(layout.entrance.position, .055f);
            for (int i = 0; i < ring.Length; i++)
            {
                float angle = i * 2 * Mathf.PI / RingSteps;
                ring[i] = Node(Raise(plaza + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * PlazaRadius, .088f));
            }
            for (int i = 0; i < ring.Length; i++) Link(ring[i], ring[(i + 1) % RingSteps]);
            ReadPaving(layout.paths.Find("MainRoad"));
            ReadPaving(layout.paths.Find("Walkway"));
            AddExtensions();
            IndexSites(layout);
            distance = new float[points.Count];
            previous = new int[points.Count];
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        Vector3 Raise(Vector3 p, float height)
        {
            p.y = plaza.y + height;
            return p;
        }

        int Node(Vector3 position)
        {
            // Consecutive ribbons and intersections share points but not mesh indices.
            Cell key = Vector2Int.RoundToInt(new Vector2(position.x, position.z) * 100);
            if (nodes.TryGetValue(key, out int found)) return found;
            nodes.Add(key, points.Count);
            edges.Add(new List<int>(3));
            points.Add(position);
            return points.Count - 1;
        }

        void Link(int a, int b)
        {
            if (a == b || edges[a].Contains(b)) return;
            edges[a].Add(b);
            edges[b].Add(a);
        }

        int PlazaNode(Vector3 radial)
        {
            float angle = Mathf.Atan2(radial.z, radial.x);
            int k = Mathf.RoundToInt(angle * RingSteps / (2 * Mathf.PI));
            return ring[(k + RingSteps) % RingSteps];
        }

        void ReadPaving(Transform path)
        {
            // The authored trails use a sand strip at y=.038 above two rim layers.
            // Each quad has triangle indices (a,b,c, a,c,d). Midpoints of its two
            // cross-sections recover the spline samples, excluding the round end caps.
            var mesh = path.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            var t = mesh.triangles;
            for (int i = 0; i + 5 < t.Length; i += 3)
            {
                if (t[i] != t[i + 3] || t[i + 2] != t[i + 4] ||
                    Mathf.Abs(v[t[i]].y - .038f) > .001f) continue;
                Vector3 a = Raise(path.TransformPoint((v[t[i]] + v[t[i + 5]]) * .5f), .055f);
                Vector3 b = Raise(path.TransformPoint((v[t[i + 1]] + v[t[i + 2]]) * .5f), .055f);
                if (a.z < Gate.z - .01f || b.z < Gate.z - .01f) continue;
                bool inA = Flat(a - plaza).sqrMagnitude < PlazaRadius * PlazaRadius;
                bool inB = Flat(b - plaza).sqrMagnitude < PlazaRadius * PlazaRadius;
                if (inA && inB) continue;
                // The original ribbons meet underneath the fountain. Walk around its rim.
                Link(inA ? PlazaNode(a - plaza) : Node(a), inB ? PlazaNode(b - plaza) : Node(b));
            }
        }

        void AddExtensions()
        {
            // Match ZooPlacementOverlay.Rebuild: all adjacent new cells, but only the
            // closest authored road anchor. Its anchor can be at the edge of the paving.
            int authored = points.Count;
            foreach (var cell in placement.Roads)
            {
                var start = Raise(placement.Centre(cell), .085f);
                int source = Node(start);
                Vector3 anchor = default;
                float best = float.PositiveInfinity;
                foreach (var direction in HexGrid.Directions)
                {
                    var next = cell + direction;
                    if (!placement.IsRoad(next)) continue;
                    Vector3 target = placement.RoadPoint(next);
                    if (placement.IsAdded(next))
                    {
                        Link(source, Node(Raise(target, .085f)));
                        continue;
                    }
                    float d = Flat(start - target).sqrMagnitude;
                    if (d < best) { best = d; anchor = target; }
                }
                if (float.IsPositiveInfinity(best)) continue;
                int join = Nearest(anchor, authored);
                int edge = Node(Raise(anchor, .085f));
                Link(source, edge);
                Link(edge, join);
            }
            foreach (var item in placement.Items)
            {
                if (!placement.Changed(item)) continue;
                var door = item.facility ? item.facility.accessPoint : item.root.Find("Gate");
                if (!door) continue;
                var point = placement.RoadPoint(placement.DoorCell(item));
                int join = Nearest(point);
                var delta = Flat(door.position - point);
                if (delta.magnitude < .7f) continue;
                int from = Node(Raise(point, .085f));
                Link(join, from);
                Link(from, Node(Raise(door.position - delta.normalized * .6f, .085f)));
            }
        }

        int Nearest(Vector3 point, int limit = int.MaxValue)
        {
            int result = 0;
            float best = float.PositiveInfinity;
            int count = Math.Min(limit, points.Count);
            for (int i = 0; i < count; ++i)
            {
                float d = Flat(point - points[i]).sqrMagnitude;
                if (d < best) { best = d; result = i; }
            }
            return result;
        }

        void IndexSites(ZooLayout layout)
        {
            var props = new List<Bounds>();
            foreach (var renderer in layout.decorations.GetComponentsInChildren<MeshRenderer>())
            {
                var box = renderer.bounds;
                if (box.size.y > .35f && box.size.x < 10 && box.size.z < 10) props.Add(box);
            }
            foreach (var item in placement.Items)
                if (item.facility)
                    foreach (var renderer in item.root.GetComponentsInChildren<MeshRenderer>())
                        props.Add(renderer.bounds);

            // Keep the stand within its chosen hex. A visitor can stop on the
            // centreline and look at the counter without blocking either lane.
            var scores = new Dictionary<Cell, float>();
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 stop = points[i];
                if (stop.z < Gate.z + 4 || Flat(stop - plaza).sqrMagnitude < 25) continue;
                Cell cell = placement.CellAt(stop);
                if (!placement.IsRoad(cell) || placement.ItemAt(cell) != null) continue;
                var centre = placement.Centre(cell);
                if (placement.IsAdded(cell) && Flat(stop - centre).sqrMagnitude > .01f) continue;
                foreach (int adjacent in edges[i])
                {
                    var normal = Vector3.Cross(Vector3.up, points[adjacent] - stop).normalized;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var site = Raise(stop + normal * (1.55f * side), placement.IsAdded(cell) ? .07f : .035f);
                        float score = Flat(stop - centre).sqrMagnitude + .45f * Flat(site - centre).sqrMagnitude;
                        if (scores.TryGetValue(cell, out float current) && score >= current) continue;
                        if (Flat(site - centre).sqrMagnitude > 1.75f * 1.75f || !Free(site, props)) continue;
                        sites[cell] = (i, site);
                        scores[cell] = score;
                    }
                }
            }
        }

        bool Free(Vector3 site, List<Bounds> props)
        {
            foreach (var box in props)
                if (box.SqrDistance(new Vector3(site.x, box.center.y, site.z)) < .84f * .84f) return false;
            for (int i = 0; i < points.Count; ++i)
            {
                var delta = Flat(site - points[i]);
                if (delta.sqrMagnitude < 1.27f * 1.27f) return false;
                // Short spline chords cannot intersect a nearby stand without a
                // nearby endpoint. Extensions can span a whole tile, so check those too.
                if (delta.sqrMagnitude > 9f * 9f) continue;
                foreach (int other in edges[i])
                {
                    if (other < i) continue;
                    var span = Flat(points[other] - points[i]);
                    float t = Mathf.Clamp01(Vector3.Dot(delta, span) / Mathf.Max(.0001f, span.sqrMagnitude));
                    if ((delta - span * t).sqrMagnitude < 1.27f * 1.27f) return false;
                }
            }
            return true;
        }

        // A* on the paving. Both endpoints snap onto the network, so an exhibit's
        // centre is a valid destination without ever drawing a segment into its pen.
        public List<Vector3> Route(Vector3 start, Vector3 end)
        {
            int source = Nearest(start), target = Nearest(end);
            var path = new List<Vector3>();
            open.Clear();
            Array.Fill(distance, float.PositiveInfinity);
            distance[source] = 0;
            open.Add((0, source));
            while (open.Count > 0)
            {
                var first = open.Min;
                open.Remove(first);
                int node = first.node;
                if (node == target)
                {
                    for (int j = target; ; j = previous[j])
                    {
                        path.Add(points[j]);
                        if (j == source) break;
                    }
                    path.Reverse();
                    return path;
                }
                foreach (var next in edges[node])
                {
                    float d = distance[node] + Vector3.Distance(points[node], points[next]);
                    if (d >= distance[next]) continue;
                    float h = Vector3.Distance(points[next], points[target]);
                    if (!float.IsPositiveInfinity(distance[next])) open.Remove((distance[next] + h, next));
                    distance[next] = d;
                    previous[next] = node;
                    open.Add((d + h, next));
                }
            }
            return path;
        }
    }
}
