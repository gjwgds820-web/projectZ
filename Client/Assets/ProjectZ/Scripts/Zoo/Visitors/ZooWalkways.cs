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
        internal const float KioskClearance = .84f;
        internal const float CounterGap = 1.27f;
        internal const float BinGap = 1.72f, BinToStand = 2.25f;
        const int RingSteps = 40;
        readonly Vector3 plaza;
        readonly ZooPlacement placement;
        readonly ZooMap map;
        readonly bool staff;
        ZooWalkways staffPaths;
        // Rebuilds are per layout edit, never per worker or frame. Keep office
        // steps and private shortcuts out of the visitor graph entirely.
        public ZooWalkways Staff => staff ? this : staffPaths ??= new ZooWalkways(map, placement, true);
        bool Usable(Cell cell) => staff || !placement.IsStaffPath(cell);
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<List<int>> edges = new List<List<int>>();
        readonly Dictionary<Cell, int> nodes = new Dictionary<Cell, int>();
        readonly Dictionary<ZooPen, int> approaches = new();
        readonly bool[] reachable;
        readonly Dictionary<Cell, (int stop, Vector3 site)> sites = new Dictionary<Cell, (int, Vector3)>();
        readonly HashSet<Cell> privateDoors = new();
        readonly List<Bounds> roadsideProps = new();
        readonly int[] ring = new int[RingSteps];
        readonly float[] distance;
        readonly int[] previous;
        readonly SortedSet<(float cost, int node)> open = new SortedSet<(float, int)>();

        public Vector3 Gate { get; }
        public bool HasEntrance { get; }
        public bool CanVisit(ZooPen pen) => pen != null && approaches.TryGetValue(pen, out int join) && reachable[join];
        // The path editor can connect an empty habitat. Admission and tours
        // require a resident on that same reachable plot.
        public bool CanView(ZooPen pen, ZooHerd herd)
        {
            if (!CanVisit(pen) || !herd.IsOpen(pen)) return false;
            foreach (var animal in herd.Data.animals)
                if (animal.habitatId == pen.Region.habitatId) return true;
            return false;
        }
        internal Vector3 Approach(ZooPen pen) => points[approaches[pen]];
        public IEnumerable<Cell> Sites => sites.Keys;
        internal bool Uses(ZooPlacement model) => placement == model;
        public bool CanBuild(Cell cell) => sites.ContainsKey(cell);
        public Vector3 Spot(Cell cell) => sites.TryGetValue(cell, out var site)
            ? points[site.stop] : Gate;
        public Vector3 KioskPosition(Cell cell) => sites.TryGetValue(cell, out var site)
            ? site.site : placement.Centre(cell);
        public Quaternion KioskRotation(Cell cell) => sites.TryGetValue(cell, out var site)
            ? Quaternion.LookRotation(Flat(points[site.stop] - site.site)) : Quaternion.identity;

        public ZooWalkways(ZooMap map, ZooPlacement placement) : this(map, placement, false) { }

        ZooWalkways(ZooMap map, ZooPlacement placement, bool staff)
        {
            this.staff = staff;
            this.map = map;
            this.placement = placement;
            var layout = map.GetComponent<ZooLayout>();
            plaza = placement.HasAuthoredRoads ? layout.decorations.Find("Fountain").position : map.transform.position;
            Gate = Raise(layout.entrance.position, .055f);
            if (placement.HasAuthoredRoads)
            {
                for (int i = 0; i < ring.Length; i++)
                {
                    float angle = i * 2 * Mathf.PI / RingSteps;
                    ring[i] = Node(Raise(plaza + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * PlazaRadius, .088f));
                }
                for (int i = 0; i < ring.Length; i++) Link(ring[i], ring[(i + 1) % RingSteps]);
                ReadPaving(layout.paths.Find("MainRoad"));
                ReadPaving(layout.paths.Find("Walkway"));
            }
            else if (placement.IsAdded(placement.EntryCell))
                Link(Node(Gate), Node(Raise(placement.Centre(placement.EntryCell), .085f)));
            AddExtensions();
            reachable = new bool[points.Count];
            if (nodes.TryGetValue(Key(Gate), out int entrance))
            {
                HasEntrance = true;
                MarkConnected(entrance);
            }
            if (!staff) IndexSites(layout);
            distance = new float[points.Count];
            previous = new int[points.Count];
            if (!staff) placement.RegisterWalkways(this);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        static Cell Key(Vector3 p) => Vector2Int.RoundToInt(new Vector2(p.x,p.z) * 100);
        Vector3 Raise(Vector3 p, float height)
        {
            p.y = plaza.y + height;
            return p;
        }

        int Node(Vector3 position)
        {
            // Consecutive ribbons and intersections share points but not mesh indices.
            Cell key = Key(position);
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

        void MarkConnected(int entrance)
        {
            var queue = new Queue<int>();
            reachable[entrance] = true;
            queue.Enqueue(entrance);
            while (queue.Count > 0)
                foreach (int next in edges[queue.Dequeue()])
                    if (!reachable[next])
                    {
                        reachable[next] = true;
                        queue.Enqueue(next);
                    }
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
                if (!Usable(cell)) continue;
                var start = Raise(placement.Centre(cell), .085f);
                int source = Node(start);
                foreach (var direction in HexGrid.Directions)
                {
                    var next = cell + direction;
                    if (placement.IsAdded(next) && Usable(next))
                        Link(source, Node(Raise(placement.RoadPoint(next), .085f)));
                }
                if (!placement.HasAuthoredRoads || !placement.TryTrailAnchor(cell, out var anchor)) continue;
                int join = Nearest(anchor, authored);
                int edge = Node(Raise(anchor, .085f));
                Link(source, edge);
                Link(edge, join);
            }
            foreach (var item in placement.Items)
            {
                if (!item.habitat || !placement.Changed(item) || !placement.IsPublicPath(placement.DoorCell(item))) continue;
                var door = item.root.Find("Gate");
                if (!door) continue;
                var point = placement.RoadPoint(placement.DoorCell(item));
                int join = Nearest(point);
                var delta = Flat(door.position - point);
                if (delta.magnitude < .7f) continue;
                int from = Node(Raise(point, .085f));
                Link(join, from);
                Link(from, Node(Raise(door.position - delta.normalized * .6f, .085f)));
            }
            foreach (var pen in placement.OpenPens)
            {
                if (!staff)
                {
                    privateDoors.Add(Key(pen.Region.transform.TransformPoint(pen.KeeperDoor)));
                    privateDoors.Add(Key(pen.Region.transform.TransformPoint(pen.KeeperLanding)));
                }
                var cell = placement.PenAccess(pen);
                if (!Usable(cell)) continue;
                var approach = pen.Region.transform.TransformPoint(pen.Circuit.Points[0] + Vector3.up * .071f);
                int join;
                if (placement.IsAdded(cell))
                {
                    // A road that merely brushes the rear of a habitat cannot serve its door.
                    if (!nodes.TryGetValue(Key(placement.Centre(cell)), out join)) continue;
                }
                else
                {
                    if (!placement.HasAuthoredRoads || authored == 0) continue;
                    join = Nearest(approach);
                    // The original forest spur meets the loop at a slant.
                    if (Flat(points[join]-approach).sqrMagnitude > 2.1f * 2.1f) continue;
                }
                int deck = Node(approach);
                Link(join, deck);
                approaches.Add(pen, deck);
            }
            // Add the short entrance branches last so a nearby pen can never
            // use a facility's front steps as its connection to the road.
            foreach (var item in placement.Items)
            {
                if (!item.Installed || !item.facility || item.IsDecoration) continue;
                if (!staff && item.PrivateAccess)
                {
                    if (item.facility.threshold) privateDoors.Add(Key(item.facility.threshold.position));
                    continue;
                }
                var access = placement.DoorCell(item);
                bool original = placement.HasAuthoredRoads && !placement.Changed(item);
                if (!original && !placement.IsRoad(access)) continue;
                var walk = placement.Entrance(item, access, item.Position, item.root.rotation);
                if ((walk.road - walk.door).sqrMagnitude < .01f) continue;
                int node = Nearest(walk.road, original || !placement.IsAdded(access) ? authored : points.Count);
                for (int i = ZooPlacement.EntranceWalk.Steps; i >= 0; i--)
                {
                    int next = Node(Raise(walk.Point(i), .085f));
                    Link(node, next);
                    node = next;
                }
            }
        }

        // Staff emerge onto the connected path closest to the office, even if a
        // nearer decorative strip is isolated from the habitat network.
        internal Vector3 NearestReachable(Vector3 point)
        {
            var result = Gate;
            float best = float.PositiveInfinity;
            for (int i = 0; i < points.Count; ++i)
            {
                if (!reachable[i]) continue;
                float d = Flat(point - points[i]).sqrMagnitude;
                if (d < best) { best = d; result = points[i]; }
            }
            return result;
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
            var props = roadsideProps;
            foreach (var renderer in layout.decorations.GetComponentsInChildren<MeshRenderer>())
            {
                var box = renderer.bounds;
                if (box.size.y > .35f && box.size.x < 10 && box.size.z < 10) props.Add(box);
            }
            foreach (var item in placement.Items)
                if (item.Installed && item.facility)
                    foreach (var renderer in item.root.GetComponentsInChildren<MeshRenderer>())
                        props.Add(renderer.bounds);

            // Keep the stand within its chosen hex. A visitor can stop on the
            // centreline and look at the counter without blocking either lane.
            var scores = new Dictionary<Cell, float>();
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 stop = points[i];
                if (!reachable[i] || stop.z < Gate.z + 4 ||
                    placement.HasAuthoredRoads && Flat(stop - plaza).sqrMagnitude < 25) continue;
                Cell cell = placement.CellAt(stop);
                if (!placement.IsPublicPath(cell) || placement.ItemAt(cell) != null) continue;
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
            // New intersections change the order of candidate shoulders. A
            // purchased counter keeps its exact spot even if a new one scores
            // slightly better, or if the edge it originally faced was removed.
            if (placement.InstalledKiosks == null) return;
            foreach (var kiosk in placement.InstalledKiosks)
            {
                var cell = kiosk.cell;
                kiosk.gateBonus = placement.GateBonus(cell, kiosk.kind);
                if (kiosk.kind != ZooKioskKind.Rest) kiosk.currentSite = placement.SitePrice(cell, kiosk.kind);
                // Grandfather the existing pitch on old saves. A stored counter keeps its paid tier.
                if (kiosk.kind != ZooKioskKind.Rest && kiosk.siteCredit == 0)
                    kiosk.siteCredit = placement.SitePrice(cell, kiosk.kind);
                if (!placement.IsPublicPath(cell)) continue;
                var centre = placement.Centre(cell);
                var stop = centre + new Vector3(kiosk.stopOffset.x, 0, kiosk.stopOffset.y);
                var site = Raise(centre + new Vector3(kiosk.counterOffset.x, 0, kiosk.counterOffset.y),
                    placement.IsAdded(cell) ? .07f : .035f);
                if (kiosk.counterOffset.sqrMagnitude <= 1.75f * 1.75f &&
                    kiosk.stopOffset.sqrMagnitude <= 3.3f * 3.3f && nodes.TryGetValue(Key(stop), out int i) && reachable[i] &&
                    Mathf.Abs(Flat(points[i] - site).magnitude - 1.55f) < .01f && Free(site, props))
                    sites[cell] = (i, site);
                else if (CanBuild(cell)) RememberSite(kiosk);
            }
        }

        internal void RememberSite(ZooKiosk kiosk)
        {
            var site = sites[kiosk.cell];
            kiosk.gateBonus = placement.GateBonus(kiosk.cell, kiosk.kind);
            if (kiosk.kind != ZooKioskKind.Rest) kiosk.currentSite = placement.SitePrice(kiosk.cell, kiosk.kind);
            var centre = placement.Centre(kiosk.cell);
            var stopDelta = points[site.stop] - centre;
            var counterDelta = site.site - centre;
            kiosk.stopOffset = new Vector2(stopDelta.x, stopDelta.z);
            kiosk.counterOffset = new Vector2(counterDelta.x, counterDelta.z);
        }

        bool Free(Vector3 site, List<Bounds> props)
        {
            foreach (var box in props)
                if (box.SqrDistance(new Vector3(site.x, box.center.y, site.z)) < KioskClearance * KioskClearance) return false;
            return !NearTrail(site, CounterGap);
        }

        // The bin is 0.85 m wide. Its centre must clear the 1.29 m kerb and
        // every connecting segment, including private paths at intersections.
        bool BinClear(Vector3 site, int moving)
        {
            var cell = placement.CellAt(site);
            if (!placement.IsPublicPath(cell) || placement.ItemAt(cell) != null ||
                site.z < Gate.z + 2.6f || placement.OnCircuit(site,.52f)) return false;
            // Three-way and larger crossings flare out to the edges of the
            // hex. Use the next straight section, never the widened plaza.
            if (placement.IsAdded(cell) && nodes.TryGetValue(Key(placement.Centre(cell)),out int centre) &&
                edges[centre].Count >= 3) return false;
            var bins = placement.InstalledBins;
            if (bins != null)
                for (int i=0; i<bins.Count; ++i)
                    if (i != moving && Flat(site - bins[i]).sqrMagnitude < 2.25f) return false;
            if (placement.InstalledKiosks != null)
                foreach (var kiosk in placement.InstalledKiosks)
                    if (Flat(site - KioskPosition(kiosk.cell)).sqrMagnitude < BinToStand * BinToStand) return false;
            foreach (var box in roadsideProps)
                if (box.SqrDistance(new Vector3(site.x, box.center.y, site.z)) < .55f * .55f) return false;
            return !Staff.NearTrail(site, BinGap);
        }

        // Project a tap onto a real public segment, then try both shoulders.
        // A diagonal tap near a junction never puts the bin on the crossing.
        public bool TryBinSpot(Vector3 tap, int moving, out Vector3 anchor)
        {
            anchor = default;
            return !placement.IsStaffPath(placement.CellAt(tap)) && FindShoulder(tap, moving, 3.5f, out anchor);
        }

        bool FindShoulder(Vector3 tap, int moving, float radius, out Vector3 anchor)
        {
            anchor = default;
            float best = radius * radius;
            var entrance = placement.Centre(placement.EntryCell);
            bool found = false;
            for (int i = 0; i < points.Count; ++i)
            {
                if (!reachable[i]) continue;
                foreach (int other in edges[i])
                {
                    if (other <= i) continue;
                    var span = Flat(points[other] - points[i]);
                    float length = span.magnitude;
                    if (length < .01f) continue;
                    var tangent = span / length;
                    float closest = Mathf.Clamp(Vector3.Dot(tap - points[i], tangent), 0, length);
                    if (Flat(points[i] + tangent*closest - tap).sqrMagnitude > (radius+2.3f)*(radius+2.3f)) continue;
                    var normal = Vector3.Cross(Vector3.up, tangent);
                    for (int j=0; j<=6; ++j)
                    {
                        float delta = (j%2 == 0 ? 1 : -1) * ((j+1)/2) * .65f;
                        var foot = points[i] + tangent * Mathf.Clamp(closest+delta,0,length);
                        var cell = placement.CellAt(foot);
                        if (!placement.IsPublicPath(cell)) continue;
                        float offset = 1.79f;
                        if (!placement.HasAuthoredRoads)
                            offset += Mathf.SmoothStep(.44f, 0, Mathf.InverseLerp(4f,16f,Flat(foot-entrance).magnitude));
                        for (int side=-1; side<=1; side+=2)
                        {
                            var site = Raise(foot + normal * (side * offset), .015f);
                            float cost = Flat(site - tap).sqrMagnitude;
                            if (cost >= best || placement.CellAt(site) != cell || !BinClear(site, moving)) continue;
                            best = cost;
                            anchor = site;
                            found = true;
                        }
                    }
                }
            }
            return found;
        }

        // Earlier builds saved bins in the lane. Keep the paid item and its
        // nearest available location; no charge and no change to the edit log.
        internal void RehomeBins(ZooOperations ops)
        {
            if (!HasEntrance) return;
            for (int i=0; i<ops.bins.Count; ++i)
            {
                var old = ops.bins[i];
                if (BinClear(old,i)) continue;
                if (TryBinSpot(old,i,out var spot) || FindShoulder(old,i,float.PositiveInfinity,out spot))
                    ops.bins[i] = spot;
                else
                {
                    // No valid shoulders on this legacy map. Keep the purchase
                    // available for free placement after a path is extended.
                    ops.bins.RemoveAt(i--);
                    ++ops.storedBins;
                }
            }
        }

        internal bool NearTrail(Vector3 site, float clearance)
        {
            float limit = clearance * clearance;
            for (int i = 0; i < points.Count; ++i)
            {
                var delta = Flat(site - points[i]);
                if (delta.sqrMagnitude < limit) return true;
                // Short spline chords cannot intersect a nearby stand without a
                // nearby endpoint. Extensions can span a whole tile, so check those too.
                if (delta.sqrMagnitude > 9f * 9f) continue;
                foreach (int other in edges[i])
                {
                    if (other < i) continue;
                    var span = Flat(points[other] - points[i]);
                    float t = Mathf.Clamp01(Vector3.Dot(delta, span) / Mathf.Max(.0001f, span.sqrMagnitude));
                    if ((delta - span * t).sqrMagnitude < limit) return true;
                }
            }
            return false;
        }

        // A shop can interrupt a walk halfway down a segment. Start the search
        // on THAT segment, not on a nearby node across a verge or a hairpin.
        bool Locate(Vector3 position, out int a, out int b)
        {
            b = -1;
            if (nodes.TryGetValue(Key(position), out a)) return reachable[a];
            for (int i = 0; i < points.Count; i++)
            {
                if (!reachable[i]) continue;
                var delta = Flat(position - points[i]);
                foreach (int j in edges[i])
                {
                    if (j <= i) continue;
                    var span = Flat(points[j] - points[i]);
                    float t = Vector3.Dot(delta, span) / span.sqrMagnitude;
                    if (t < 0 || t > 1 || (delta - span * t).sqrMagnitude > .0001f) continue;
                    a = i;
                    b = j;
                    return true;
                }
            }
            return false;
        }

        internal bool OnNetwork(Vector3 position) => Locate(position, out _, out _);

        // Only legacy map previews address their destinations by building centre.
        // Live guests head to the indexed door, counter or exit on the same network.
        public List<Vector3> Route(Vector3 start, Vector3 end) => Route(start, end, new List<Vector3>());

        // A group owns its route. Reuse the buffer when it has finished a leg.
        internal List<Vector3> Route(Vector3 start, Vector3 end, List<Vector3> path)
        {
            path.Clear();
            if (!HasEntrance || privateDoors.Contains(Key(end)) || !Locate(start, out int first, out int second)) return path;
            if (!nodes.TryGetValue(Key(end), out int target))
            {
                if (!placement.HasAuthoredRoads) return path;
                var cell = placement.CellAt(end);
                // Legacy previews may pass a building centre instead of a node.
                // Never snap a private destination onto a nearby public trail.
                if (!Usable(cell) || !staff && placement.ItemAt(cell)?.PrivateAccess == true) return path;
                target = Nearest(end);
            }
            if (!reachable[target]) return path;
            open.Clear();
            Array.Fill(distance, float.PositiveInfinity);
            void Seed(int source)
            {
                distance[source] = Vector3.Distance(start, points[source]);
                previous[source] = -1;
                open.Add((distance[source] + Vector3.Distance(points[source], points[target]), source));
            }
            Seed(first);
            if (second >= 0) Seed(second);
            while (open.Count > 0)
            {
                var candidate = open.Min;
                open.Remove(candidate);
                int node = candidate.node;
                if (node == target)
                {
                    for (int j = target; j >= 0; j = previous[j]) path.Add(points[j]);
                    if (second >= 0) path.Add(start);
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
