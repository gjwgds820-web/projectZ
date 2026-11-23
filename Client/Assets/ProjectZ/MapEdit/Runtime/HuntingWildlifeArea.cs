using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum WildlifeHabitat { Land, Sea }

    // Shared navigation over physical (unbent) hex surfaces, including beaches.
    [DisallowMultipleComponent]
    public sealed class HuntingWildlifeArea : MonoBehaviour
    {
        public ZooMap map;
        [Tooltip("Tree/cave clearance including the largest animal's body.")]
        [Min(.5f)] public float obstacleClearance = 1.4f;
        [Min(.05f)] public float maxStepHeight = .3f;
        [Header("Open Sea and Refuges")]
        [Range(0, 60)] public float extraSeaWidth = 30;
        [Min(3)] public float deepSeaDistance = 12;
        [Min(.1f), Tooltip("Clearance above the floor; overhead cave rocks do not block walking.")]
        public float navigationHeight = 1.8f;
        [Min(1)] public float fleeSpeedMultiplier = 2f;
        public Transform refugeRoot;
        public Bounds OriginalMapBounds { get; private set; }
        public Bounds ExpandedSeaBounds { get; private set; }
        public int ExteriorNodeCount { get; private set; }
        public int DeepSeaNodeCount { get; private set; }
        public IReadOnlyList<WildlifeRefuge> Refuges => refuges;
        public int LandNodeCount { get; private set; }
        public int SeaNodeCount { get; private set; }
        public IReadOnlyList<HuntingWildlifeAgent> Animals => animals;

        sealed class Node
        {
            public Vector2Int cell;
            public Vector3 point;
            public WildlifeHabitat habitat;
            public bool coast, exterior, mainComponent;
            public int shoreSteps;
            public Collider surface;
            public readonly List<int> neighbours = new List<int>(6);
        }
        readonly List<WildlifeRefuge> refuges = new List<WildlifeRefuge>();
        readonly List<Node> nodes = new List<Node>();
        readonly Dictionary<Vector2Int, int> lookup = new Dictionary<Vector2Int, int>();
        readonly List<Vector3> trunks = new List<Vector3>();
        readonly List<Bounds> rocks = new List<Bounds>();
        readonly List<HuntingWildlifeAgent> animals = new List<HuntingWildlifeAgent>();
        readonly Queue<int> frontier = new Queue<int>();
        readonly List<int> candidates = new List<int>();
        readonly List<int> crossingCandidates = new List<int>();
        readonly List<Vector3> reversePath = new List<Vector3>();
        static readonly float[] YieldAngles = { 70, -70, 35, -35, 0 };
        const float AnimalClearance = .12f;
        int[] parents, depth;
        bool built;
        float waterHeight;
        HuntingFieldGear fieldGear;

        void Awake() => Rebuild();
        public void Register(HuntingWildlifeAgent animal)
        {
            if (!animals.Contains(animal)) animals.Add(animal);
        }
        public void Unregister(HuntingWildlifeAgent animal) => animals.Remove(animal);

        public void RegisterFieldGear(HuntingFieldGear gear) => fieldGear = gear;

        public void UnregisterFieldGear(HuntingFieldGear gear)
        {
            if (fieldGear == gear) fieldGear = null;
        }

        public void Rebuild()
        {
            nodes.Clear(); lookup.Clear(); trunks.Clear(); rocks.Clear();
            LandNodeCount = SeaNodeCount = ExteriorNodeCount = DeepSeaNodeCount = 0;
            refuges.Clear();
            built = true;
            if (map == null) return;
            var treeRoot = map.transform.Find("Decorations/Trees_Pass01");
            if (treeRoot != null)
                foreach (var renderer in treeRoot.GetComponentsInChildren<Renderer>())
                    trunks.Add(renderer.transform.position);
            var cave = map.transform.Find("Cave_Natural");
            if (cave != null)
                foreach (var renderer in cave.GetComponentsInChildren<Renderer>())
                {
                    var b = FlatBounds(renderer);
                    b.Expand(new Vector3(obstacleClearance * 2, 0, obstacleClearance * 2));
                    rocks.Add(b);
                }
            var surfaces = new Dictionary<Vector2Int, Node>();
            waterHeight = float.NegativeInfinity;
            bool foundBounds = false;
            Bounds mapBounds = default;
            foreach (var tile in map.GetSurfaceTiles())
            {
                if (!tile.gameObject.activeInHierarchy || tile.sourcePrefab == null) continue;
                var physicalRenderer = tile.GetComponentInChildren<Renderer>();
                if (physicalRenderer != null)
                {
                    var b = FlatBounds(physicalRenderer);
                    if (!foundBounds) { mapBounds = b; foundBounds = true; } else mapBounds.Encapsulate(b);
                }
                var name = tile.sourcePrefab.name;
                bool coast = name.StartsWith("hex_coast_");
                if (name != "hex_grass" && name != "hex_water" && !coast) continue;
                var renderer = tile.GetComponentInChildren<Renderer>();
                if (renderer == null) continue;
                var p = tile.transform.position;
                p.y = FlatBounds(renderer).max.y;
                if (name == "hex_water") waterHeight = Mathf.Max(waterHeight, p.y);
                surfaces[tile.coordinate] = new Node { cell = tile.coordinate, point = p,
                    coast = coast, surface = coast ? tile.GetComponentInChildren<Collider>() : null,
                    habitat = name == "hex_water" ? WildlifeHabitat.Sea : WildlifeHabitat.Land };
            }
            OriginalMapBounds = mapBounds;
            ExpandedSeaBounds = mapBounds;
            if (foundBounds && !float.IsNegativeInfinity(waterHeight)) AddExteriorSea(surfaces);
            // Erode only the new outer edge/cliffs; the original water edge now connects outward.
            foreach (var pair in surfaces)
            {
                var node = pair.Value;
                bool safe = node.exterior || ClearOfObstacles(node.point);
                foreach (var direction in HexGrid.Directions)
                    if (!surfaces.TryGetValue(node.cell + direction, out var other) ||
                        Mathf.Abs(other.point.y - node.point.y) > maxStepHeight)
                    { safe = false; break; }
                if (!safe) continue;
                lookup[node.cell] = nodes.Count;
                nodes.Add(node);
                if (node.exterior) ExteriorNodeCount++;
                if (node.habitat == WildlifeHabitat.Land) LandNodeCount++; else SeaNodeCount++;
            }
            foreach (var node in nodes)
                foreach (var direction in HexGrid.Directions)
                    if (lookup.TryGetValue(node.cell + direction, out int index))
                    {
                        var other = nodes[index];
                        if (Mathf.Abs(node.point.y - other.point.y) <= maxStepHeight &&
                            ((node.exterior && other.exterior) || IsSegmentSafe(node.point, other.point))) node.neighbours.Add(index);
                    }
            parents = new int[nodes.Count]; depth = new int[nodes.Count];
            FindMainComponent();
            BuildRefuges(cave, treeRoot);
        }

        // Curved World changes Renderer.bounds for culling; navigation must stay unbent.
        static Bounds FlatBounds(Renderer renderer)
        {
            var local = renderer.localBounds;
            var result = new Bounds(renderer.transform.TransformPoint(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                result.Encapsulate(renderer.transform.TransformPoint(local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return result;
        }
        bool ClearOfObstacles(Vector3 p)
        {
            foreach (var trunk in trunks)
                if (HorizontalDistanceSquared(p, trunk) < obstacleClearance * obstacleClearance) return false;
            foreach (var b in rocks)
                if (b.max.y > p.y + .05f && b.min.y < p.y + navigationHeight
                    && p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return false;
            return true;
        }
        public static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
            => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);

        public bool TrySampleSurface(Vector3 point, out Vector3 surface, out WildlifeHabitat habitat)
        {
            if (!built) Rebuild();
            surface = point; habitat = WildlifeHabitat.Land;
            if (map == null) return false;
            var cell = HexGrid.Cell(map.transform.InverseTransformPoint(point), map.hexRadius, map.orientation);
            if (!lookup.TryGetValue(cell, out int index)) return false;
            var node = nodes[index];
            surface.y = node.point.y;
            habitat = node.habitat;
            if (node.coast && node.surface != null)
            {
                var ray = new Ray(new Vector3(point.x, node.point.y + 2, point.z), Vector3.down);
                if (!node.surface.Raycast(ray, out var hit, 4)) return false;
                surface.y = hit.point.y;
                habitat = surface.y <= waterHeight + .055f ? WildlifeHabitat.Sea : WildlifeHabitat.Land;
            }
            return node.exterior || ClearOfObstacles(surface);
        }
        public bool IsPointSafe(Vector3 point, WildlifeHabitat habitat)
            => TrySampleSurface(point, out _, out var current) && current == habitat;
        public bool IsSegmentSafe(Vector3 from, Vector3 to)
        {
            Vector3 travel = to - from; travel.y = 0;
            float lengthSquared = travel.sqrMagnitude;
            foreach (var trunk in trunks)
            {
                var offset = trunk - from; offset.y = 0;
                float t = lengthSquared > .000001f ? Mathf.Clamp01(Vector3.Dot(offset, travel) / lengthSquared) : 0;
                if (HorizontalDistanceSquared(from + travel * t, trunk) < obstacleClearance * obstacleClearance) return false;
            }
            Vector3 side = lengthSquared > .000001f ? Vector3.Cross(Vector3.up, travel).normalized * .02f : Vector3.zero;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .2f));
            float previousHeight = from.y;
            for (int i = 0; i <= steps; i++)
            {
                if (!TrySampleSurface(Vector3.Lerp(from, to, i / (float)steps), out var surface, out _) ||
                    Mathf.Abs(surface.y - previousHeight) > maxStepHeight) return false;
                // A shortcut along a missing hex's exact border is unstable under floating-point movement.
                if (side != Vector3.zero && (!TrySampleSurface(surface + side, out _, out _) || !TrySampleSurface(surface - side, out _, out _))) return false;
                previousHeight = surface.y;
            }
            return true;
        }
        int Nearest(Vector3 point, WildlifeHabitat? habitat = null)
        {
            if (!built) Rebuild();
            int best = -1;
            float distance = float.MaxValue;
            for (int i = 0; i < nodes.Count; i++)
            {
                if ((habitat.HasValue && (nodes[i].habitat != habitat.Value || nodes[i].coast)) ||
                    nodes[i].neighbours.Count == 0) continue;
                float d = (point - nodes[i].point).sqrMagnitude;
                if (d < distance) { distance = d; best = i; }
            }
            return best;
        }
        public bool TryGetNearest(Vector3 point, WildlifeHabitat habitat, out Vector3 result)
        {
            int index = Nearest(point, habitat);
            result = index < 0 ? point : nodes[index].point;
            return index >= 0;
        }
        // Planning, smoothing and movement use the same swept body clearance.
        // Already-overlapping animals may separate, but cannot move farther into one another.
        public bool IsAnimalSegmentClear(Vector3 from, Vector3 to, HuntingWildlifeAgent owner,
            out HuntingWildlifeAgent blocker)
        {
            blocker = null;
            if (owner == null) return true;
            Vector3 travel = to - from; travel.y = 0;
            float lengthSquared = travel.sqrMagnitude;
            if (lengthSquared < .00000001f) return true;
            foreach (var other in animals)
            {
                if (other == null || other == owner || !other.isActiveAndEnabled || other.IsHidden) continue;
                Vector3 offset = from - other.transform.position; offset.y = 0;
                float clearance = owner.SeparationRadius + other.SeparationRadius + AnimalClearance;
                float before = offset.sqrMagnitude;
                float along = Vector3.Dot(offset, travel);
                if (before < clearance * clearance && along >= 0) continue;
                float t = Mathf.Clamp01(-along / lengthSquared);
                if ((offset + travel * t).sqrMagnitude < clearance * clearance)
                { blocker = other; return false; }
            }
            return true;
        }
        bool CanTravel(Vector3 from, Vector3 to, HuntingWildlifeAgent owner)
            => IsTravelSegmentClear(from, to, owner, out _) && IsSegmentSafe(from, to);

        public bool IsTravelSegmentClear(Vector3 from, Vector3 to, HuntingWildlifeAgent owner,
            out HuntingWildlifeAgent blocker)
            => IsAnimalSegmentClear(from, to, owner, out blocker)
                && (fieldGear == null || !fieldGear.BlocksMovement(from, to, owner != null ? owner.SeparationRadius : 0f));

        int AccessibleStart(Vector3 from, HuntingWildlifeAgent owner)
        {
            int nearest = Nearest(from);
            if (nearest >= 0 && CanTravel(from, nodes[nearest].point, owner)) return nearest;
            // The nearest hex centre can be behind the blocking animal or across a corner.
            int best = -1;
            float distance = 36;
            for (int i = 0; i < nodes.Count; i++)
            {
                float d = HorizontalDistanceSquared(from, nodes[i].point);
                if (nodes[i].neighbours.Count == 0 || d >= distance || !CanTravel(from, nodes[i].point, owner)) continue;
                best = i; distance = d;
            }
            return best;
        }

        internal bool TryGetYieldPoint(Vector3 from, HuntingWildlifeAgent owner, HuntingWildlifeAgent other, out Vector3 point)
        {
            point = from;
            Vector3 away = from - other.transform.position; away.y = 0;
            if (away.sqrMagnitude < .0001f) away = owner.GetInstanceID() < other.GetInstanceID() ? Vector3.right : Vector3.left;
            away.Normalize();

            // A shoulder can fit between tile centres. Check short continuous sidesteps first.
            float clearance = owner.SeparationRadius + other.SeparationRadius + AnimalClearance;
            foreach (float angle in YieldAngles)
            {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * away;
                Vector3 candidate = from + direction * (clearance + .25f);
                if (!TrySampleSurface(candidate, out candidate, out _) || !Unoccupied(candidate, owner)
                    || !CanTravel(from, candidate, owner)) continue;
                point = candidate;
                return true;
            }

            Vector3 side = Vector3.Cross(Vector3.up, away);
            float best = float.NegativeInfinity;
            foreach (var node in nodes)
            {
                Vector3 delta = node.point - from; delta.y = 0;
                float distance = delta.magnitude;
                if (distance < 1.5f || distance > 6 || node.neighbours.Count == 0) continue;
                float retreat = Vector3.Dot(delta, away);
                if (retreat < -.01f) continue;
                float lateral = Mathf.Abs(Vector3.Dot(delta, side));
                float score = lateral * 2 + retreat * .5f - distance * .35f;
                if (score <= best || !Unoccupied(node.point, owner) || !CanTravel(from, node.point, owner)) continue;
                best = score; point = node.point;
            }
            return !float.IsNegativeInfinity(best);
        }

        public bool TryCreateRoute(Vector3 from, System.Random random, List<Vector3> route, HuntingWildlifeAgent owner = null)
        {
            route.Clear();
            int start = AccessibleStart(from, owner);
            if (start < 0) return false;
            for (int i = 0; i < parents.Length; i++) parents[i] = -1;
            frontier.Clear(); candidates.Clear(); crossingCandidates.Clear(); reversePath.Clear();
            parents[start] = start; depth[start] = 0; frontier.Enqueue(start);
            int maxSteps = random.Next(12, 25);
            while (frontier.Count > 0)
            {
                int current = frontier.Dequeue();
                if (depth[current] >= 3)
                {
                    candidates.Add(current);
                    if (!nodes[current].coast && nodes[current].habitat != nodes[start].habitat)
                        crossingCandidates.Add(current);
                }
                if (depth[current] >= maxSteps) continue;
                foreach (int next in nodes[current].neighbours)
                    if (parents[next] == -1 && IsTravelSegmentClear(nodes[current].point, nodes[next].point, owner, out _))
                    {
                        parents[next] = current; depth[next] = depth[current] + 1; frontier.Enqueue(next);
                    }
            }
            if (candidates.Count == 0) return false;
            var choices = crossingCandidates.Count > 0 && random.NextDouble() < .35 ? crossingCandidates : candidates;
            int destination = choices[random.Next(choices.Count)];
            return BuildRoute(from, start, destination, route, owner);
        }

        public bool TryCreateRouteTo(Vector3 from, Vector3 target, List<Vector3> route, HuntingWildlifeAgent owner = null)
        {
            route.Clear();
            if (TrySampleSurface(target, out var direct, out _) && CanTravel(from, direct, owner))
            { route.Add(direct); return true; }
            int start = AccessibleStart(from, owner), destination = Nearest(target);
            if (start < 0 || destination < 0) return false;
            for (int i = 0; i < parents.Length; i++) parents[i] = -1;
            frontier.Clear(); parents[start] = start; frontier.Enqueue(start);
            while (frontier.Count > 0 && parents[destination] < 0)
            {
                int current = frontier.Dequeue();
                foreach (int next in nodes[current].neighbours)
                    if (parents[next] < 0 && IsTravelSegmentClear(nodes[current].point, nodes[next].point, owner, out _))
                    { parents[next] = current; frontier.Enqueue(next); }
            }
            if (parents[destination] < 0 || !TrySampleSurface(target, out var arrival, out _) ||
                !CanTravel(nodes[destination].point, arrival, owner)) return false;
            if (!BuildRoute(from, start, destination, route, owner)) return false;
            if (HorizontalDistanceSquared(route[route.Count - 1], arrival) > .000001f) route.Add(arrival);
            return true;
        }

        bool BuildRoute(Vector3 from, int start, int destination, List<Vector3> route, HuntingWildlifeAgent owner)
        {
            reversePath.Clear();
            for (int current = destination; current != start; current = parents[current])
                reversePath.Add(nodes[current].point);
            reversePath.Add(nodes[start].point);
            reversePath.Reverse();
            // Only shortcut across verified surfaces, avoiding hex-by-hex zigzags.
            Vector3 last = from;
            int cursor = 0;
            while (cursor < reversePath.Count)
            {
                int farthest = cursor;
                for (int i = cursor; i < reversePath.Count; i++)
                    if (CanTravel(last, reversePath[i], owner)) farthest = i;
                    else break;
                last = reversePath[farthest];
                route.Add(last); cursor = farthest + 1;
            }
            return route.Count > 0;
        }

        // The initial 7/3 spawn split stays habitat-specific, even though travel is shared.
        public List<Vector3> GetSpawnPoints(WildlifeHabitat habitat)
        {
            if (!built) Rebuild();
            var visited = new HashSet<int>();
            var largest = new List<int>();
            var queue = new Queue<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].habitat != habitat || nodes[i].coast || visited.Contains(i)) continue;
                var component = new List<int>();
                queue.Enqueue(i); visited.Add(i);
                while (queue.Count > 0)
                {
                    int current = queue.Dequeue(); component.Add(current);
                    foreach (int next in nodes[current].neighbours)
                        if (nodes[next].habitat == habitat && !nodes[next].coast && visited.Add(next)) queue.Enqueue(next);
                }
                if (component.Count > largest.Count) largest = component;
            }
            var result = new List<Vector3>();
            if (largest.Count >= 8) foreach (int i in largest) if (!nodes[i].exterior) result.Add(nodes[i].point);
            return result;
        }
        void AddExteriorSea(Dictionary<Vector2Int, Node> surfaces)
        {
            float margin = Mathf.Clamp(extraSeaWidth, 0, 60);
            if (margin <= 0) return;
            var expanded = OriginalMapBounds;
            expanded.Expand(new Vector3(margin * 2, 0, margin * 2));
            ExpandedSeaBounds = expanded;
            int minQ = int.MaxValue, maxQ = int.MinValue, minR = int.MaxValue, maxR = int.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var p = new Vector3(i % 2 == 0 ? expanded.min.x : expanded.max.x, waterHeight,
                    i / 2 == 0 ? expanded.min.z : expanded.max.z);
                var c = HexGrid.Cell(map.transform.InverseTransformPoint(p), map.hexRadius, map.orientation);
                minQ = Mathf.Min(minQ, c.x); maxQ = Mathf.Max(maxQ, c.x);
                minR = Mathf.Min(minR, c.y); maxR = Mathf.Max(maxR, c.y);
            }
            for (int q = minQ - 2; q <= maxQ + 2; q++)
                for (int r = minR - 2; r <= maxR + 2; r++)
                {
                    var cell = new Vector2Int(q, r);
                    if (surfaces.ContainsKey(cell)) continue;
                    var point = map.transform.TransformPoint(map.CellPosition(cell)); point.y = waterHeight;
                    // Never fill interior holes, mountain tiles or caves with artificial water.
                    if (ContainsXZ(OriginalMapBounds, point) || !ContainsXZ(expanded, point)) continue;
                    surfaces.Add(cell, new Node { cell = cell, point = point, habitat = WildlifeHabitat.Sea, exterior = true });
                }
        }

        public bool IsBeyondOriginalMap(Vector3 point) => !ContainsXZ(OriginalMapBounds, point);
        static bool ContainsXZ(Bounds b, Vector3 p) => p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;

        void FindMainComponent()
        {
            var seen = new bool[nodes.Count];
            var largest = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (seen[i]) continue;
                var component = new List<int>();
                frontier.Clear(); frontier.Enqueue(i); seen[i] = true;
                while (frontier.Count > 0)
                {
                    int current = frontier.Dequeue(); component.Add(current);
                    foreach (int next in nodes[current].neighbours)
                        if (!seen[next]) { seen[next] = true; frontier.Enqueue(next); }
                }
                if (component.Count > largest.Count) largest = component;
            }
            foreach (int i in largest) nodes[i].mainComponent = true;
        }
        bool TryReachableLand(Vector3 requested, out Vector3 point)
        {
            point = requested; float best = float.PositiveInfinity;
            foreach (var node in nodes)
            {
                if (!node.mainComponent || node.habitat != WildlifeHabitat.Land || node.coast || node.neighbours.Count == 0) continue;
                float d = HorizontalDistanceSquared(requested, node.point);
                if (d < best) { best = d; point = node.point; }
            }
            return !float.IsPositiveInfinity(best);
        }

        void BuildRefuges(Transform cave, Transform treeRoot)
        {
            // Multi-source distance from dry land/beaches marks offshore water without extra colored bands.
            frontier.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                bool shore = nodes[i].habitat == WildlifeHabitat.Land || nodes[i].coast;
                nodes[i].shoreSteps = shore ? 0 : int.MaxValue;
                if (shore) frontier.Enqueue(i);
            }
            while (frontier.Count > 0)
            {
                int current = frontier.Dequeue();
                foreach (int next in nodes[current].neighbours)
                    if (nodes[next].shoreSteps > nodes[current].shoreSteps + 1)
                    { nodes[next].shoreSteps = nodes[current].shoreSteps + 1; frontier.Enqueue(next); }
            }
            foreach (var n in nodes) if (IsDeepSea(n)) DeepSeaNodeCount++;
            if (refugeRoot != null)
            {
                foreach (var zone in refugeRoot.GetComponentsInChildren<WildlifeRefugeZone>())
                    if (zone.isActiveAndEnabled && zone.area == this && zone.TryResolve(out var refuge)) refuges.Add(refuge);
                return;
            }
            // Old scenes only; editor setup converts these to editable zones.
            if (cave != null)
            {
                Vector3 requested = Vector3.zero;
                {
                    var renderers = cave.GetComponentsInChildren<Renderer>();
                    foreach (var r in renderers) requested += r.transform.position;
                    if (renderers.Length > 0) requested /= renderers.Length;
                    requested -= cave.forward * 3.5f;
                }
                if (TryReachableLand(requested, out var mouth))
                    refuges.Add(new WildlifeRefuge("Cave", WildlifeRefugeKind.Cave, mouth, 2.2f));
            }
            if (treeRoot != null)
                foreach (Transform group in treeRoot)
                {
                    var renderers = group.GetComponentsInChildren<Renderer>();
                    if (renderers.Length < 3) continue;
                    Vector3 center = Vector3.zero;
                    foreach (var r in renderers) center += r.transform.position;
                    center /= renderers.Length;
                    if (!TryReachableLand(center, out var safe) || HorizontalDistanceSquared(center, safe) > 49) continue;
                    bool overlaps = false;
                    foreach (var zone in refuges) if (HorizontalDistanceSquared(zone.point, safe) < 49) { overlaps = true; break; }
                    if (!overlaps) refuges.Add(new WildlifeRefuge("Forest/" + group.name, WildlifeRefugeKind.Forest, safe, 3));
                }
        }

        bool IsDeepSea(Node node) => node.mainComponent && node.habitat == WildlifeHabitat.Sea && !node.coast
            && node.shoreSteps != int.MaxValue && node.shoreSteps * map.hexRadius * 1.73205f * map.transform.lossyScale.x >= deepSeaDistance;

        public bool TryGetRefuge(Vector3 point, out WildlifeRefuge refuge)
        {
            if (!built) Rebuild();
            foreach (var zone in refuges)
                if (HorizontalDistanceSquared(point, zone.point) <= zone.radius * zone.radius)
                { refuge = zone; return true; }
            var cell = HexGrid.Cell(map.transform.InverseTransformPoint(point), map.hexRadius, map.orientation);
            if (lookup.TryGetValue(cell, out int index) && IsDeepSea(nodes[index]))
            { refuge = new WildlifeRefuge("DeepSea", WildlifeRefugeKind.DeepSea, nodes[index].point, 1); return true; }
            refuge = default; return false;
        }

        public bool TryGetNearestRefuge(Vector3 point, WildlifeRefugeKind kind, out WildlifeRefuge refuge)
        {
            if (!built) Rebuild();
            refuge = default; float best = float.PositiveInfinity;
            foreach (var zone in refuges)
            {
                if (zone.kind != kind) continue;
                float d = HorizontalDistanceSquared(point, zone.point);
                if (d < best) { best = d; refuge = zone; }
            }
            return !float.IsPositiveInfinity(best);
        }

        public bool TryResolveRefugePoint(Vector3 requested, WildlifeHabitat habitat, out Vector3 point)
        {
            point = requested;
            if (!TrySampleSurface(requested, out point, out var actual) || actual != habitat) return false;
            var cell = HexGrid.Cell(map.transform.InverseTransformPoint(point), map.hexRadius, map.orientation);
            return lookup.TryGetValue(cell, out int i) && nodes[i].mainComponent && nodes[i].neighbours.Count > 0;
        }
        public bool IsDeepSeaPoint(Vector3 point)
        {
            if (!built) Rebuild();
            var cell = HexGrid.Cell(map.transform.InverseTransformPoint(point), map.hexRadius, map.orientation);
            return lookup.TryGetValue(cell, out int i) && IsDeepSea(nodes[i]);
        }
        public bool TryNearestDeepSeaPoint(Vector3 requested, out Vector3 point)
        {
            if (!built) Rebuild();
            float best = float.PositiveInfinity; point = requested;
            foreach (var n in nodes)
            {
                if (!IsDeepSea(n)) continue;
                float d = HorizontalDistanceSquared(n.point, requested);
                if (d < best) { best = d; point = n.point; }
            }
            return !float.IsPositiveInfinity(best);
        }
        public bool TryCreateRefugeRoute(Vector3 from, WildlifeRefuge refuge, List<Vector3> route, HuntingWildlifeAgent owner = null)
        {
            route.Clear();
            if (HorizontalDistanceSquared(from, refuge.point) <= refuge.radius * refuge.radius && IsSegmentSafe(from, refuge.point))
                return TryCreateRouteTo(from, refuge.point, route, owner);
            var inner = new List<Vector3>();
            if (!TryCreateRouteTo(from, refuge.entrance, route, owner) || !TryCreateRouteTo(refuge.entrance, refuge.point, inner, owner))
            { route.Clear(); return false; }
            route.AddRange(inner); return true;
        }
        public bool TryFindEscapeRefuge(Vector3 from, out WildlifeRefuge refuge, HuntingWildlifeAgent owner = null)
        {
            if (!built) Rebuild();
            refuge = default;
            var candidateRoute = new List<Vector3>();
            float best = float.PositiveInfinity;
            // Animals can cross shorelines. Choose the nearest reachable exit by route
            // length, including offshore deep sea, rather than preferring a habitat.
            foreach (var candidate in refuges)
            {
                if (Vector3.Distance(from, candidate.point) >= best
                    || !TryCreateRefugeRoute(from, candidate, candidateRoute, owner)) continue;
                float length = 0; Vector3 previous = from;
                foreach (var p in candidateRoute) { length += Vector3.Distance(previous, p); previous = p; }
                if (length < best) { best = length; refuge = candidate; }
            }
            return !float.IsPositiveInfinity(best);
        }

        public bool TryRevealPoint(Vector3 origin, WildlifeHabitat habitat, HuntingWildlifeAgent owner, out Vector3 point)
        {
            point = origin;
            if (TrySampleSurface(origin, out point, out var actual) && actual == habitat && Unoccupied(point, owner)) return true;
            float best = 36; int found = -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                float d = HorizontalDistanceSquared(origin, n.point);
                if (!n.mainComponent || n.habitat != habitat || n.coast || n.neighbours.Count == 0 || d >= best
                    || !Unoccupied(n.point, owner) || !IsSegmentSafe(origin, n.point)) continue;
                best = d; found = i;
            }
            if (found < 0) return false;
            point = nodes[found].point; return true;
        }
        bool Unoccupied(Vector3 point, HuntingWildlifeAgent owner)
        {
            foreach (var other in animals)
            {
                if (other == null || other == owner || !other.isActiveAndEnabled || other.IsHidden) continue;
                float clearance = owner.SeparationRadius + other.SeparationRadius + AnimalClearance;
                if (HorizontalDistanceSquared(point, other.transform.position) < clearance * clearance) return false;
            }
            return true;
        }

        void OnDrawGizmosSelected()
        {
            if (!built || map == null) return;
            Gizmos.color = new Color(0, .65f, 1, .6f);
            Gizmos.DrawWireCube(ExpandedSeaBounds.center, new Vector3(ExpandedSeaBounds.size.x, .1f, ExpandedSeaBounds.size.z));
            foreach (var zone in refuges)
            {
                Gizmos.color = zone.kind == WildlifeRefugeKind.Cave ? Color.yellow : Color.green;
                Gizmos.DrawWireSphere(zone.point, zone.radius);
            }
        }
    }
}
