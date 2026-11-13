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
        public int LandNodeCount { get; private set; }
        public int SeaNodeCount { get; private set; }
        public IReadOnlyList<HuntingWildlifeAgent> Animals => animals;

        sealed class Node
        {
            public Vector2Int cell;
            public Vector3 point;
            public WildlifeHabitat habitat;
            public bool coast;
            public Collider surface;
            public readonly List<int> neighbours = new List<int>(6);
        }
        readonly List<Node> nodes = new List<Node>();
        readonly Dictionary<Vector2Int, int> lookup = new Dictionary<Vector2Int, int>();
        readonly List<Vector3> trunks = new List<Vector3>();
        readonly List<Bounds> rocks = new List<Bounds>();
        readonly List<HuntingWildlifeAgent> animals = new List<HuntingWildlifeAgent>();
        readonly Queue<int> frontier = new Queue<int>();
        readonly List<int> candidates = new List<int>();
        readonly List<int> crossingCandidates = new List<int>();
        readonly List<Vector3> reversePath = new List<Vector3>();
        int[] parents, depth;
        bool built;
        float waterHeight;

        void Awake() => Rebuild();
        public void Register(HuntingWildlifeAgent animal)
        {
            if (!animals.Contains(animal)) animals.Add(animal);
        }
        public void Unregister(HuntingWildlifeAgent animal) => animals.Remove(animal);

        public void Rebuild()
        {
            nodes.Clear(); lookup.Clear(); trunks.Clear(); rocks.Clear();
            LandNodeCount = SeaNodeCount = 0;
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
            foreach (var tile in map.GetSurfaceTiles())
            {
                if (!tile.gameObject.activeInHierarchy || tile.sourcePrefab == null) continue;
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
            // Erode map edges/cliffs, but connect land and sea through the coast tiles.
            foreach (var pair in surfaces)
            {
                var node = pair.Value;
                bool safe = ClearOfObstacles(node.point);
                foreach (var direction in HexGrid.Directions)
                    if (!surfaces.TryGetValue(node.cell + direction, out var other) ||
                        Mathf.Abs(other.point.y - node.point.y) > maxStepHeight)
                    { safe = false; break; }
                if (!safe) continue;
                lookup[node.cell] = nodes.Count;
                nodes.Add(node);
                if (node.habitat == WildlifeHabitat.Land) LandNodeCount++; else SeaNodeCount++;
            }
            foreach (var node in nodes)
                foreach (var direction in HexGrid.Directions)
                    if (lookup.TryGetValue(node.cell + direction, out int index))
                    {
                        var other = nodes[index];
                        if (Mathf.Abs(node.point.y - other.point.y) <= maxStepHeight &&
                            IsSegmentSafe(node.point, other.point)) node.neighbours.Add(index);
                    }
            parents = new int[nodes.Count]; depth = new int[nodes.Count];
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
                if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return false;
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
            return ClearOfObstacles(surface);
        }
        public bool IsPointSafe(Vector3 point, WildlifeHabitat habitat)
            => TrySampleSurface(point, out _, out var current) && current == habitat;
        public bool IsSegmentSafe(Vector3 from, Vector3 to)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .2f));
            float previousHeight = from.y;
            for (int i = 0; i <= steps; i++)
            {
                if (!TrySampleSurface(Vector3.Lerp(from, to, i / (float)steps), out var surface, out _) ||
                    Mathf.Abs(surface.y - previousHeight) > maxStepHeight) return false;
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
        public bool TryCreateRoute(Vector3 from, System.Random random, List<Vector3> route)
        {
            route.Clear();
            int start = Nearest(from);
            if (start < 0 || !IsSegmentSafe(from, nodes[start].point)) return false;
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
                    if (parents[next] == -1)
                    {
                        parents[next] = current; depth[next] = depth[current] + 1; frontier.Enqueue(next);
                    }
            }
            if (candidates.Count == 0) return false;
            var choices = crossingCandidates.Count > 0 && random.NextDouble() < .35 ? crossingCandidates : candidates;
            int destination = choices[random.Next(choices.Count)];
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
                    if (IsSegmentSafe(last, reversePath[i])) farthest = i;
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
            if (largest.Count >= 8) foreach (int i in largest) result.Add(nodes[i].point);
            return result;
        }
    }
}