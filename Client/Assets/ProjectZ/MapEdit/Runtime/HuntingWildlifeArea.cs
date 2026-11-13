using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum WildlifeHabitat { Land, Sea }

    // Shared navigation cache built once from the visible hex surfaces.
    [DisallowMultipleComponent]
    public sealed class HuntingWildlifeArea : MonoBehaviour
    {
        public ZooMap map;
        [Tooltip("Tree/cave clearance including the largest animal's body.")]
        [Min(.5f)] public float obstacleClearance = 1.4f;
        public int LandNodeCount { get; private set; }
        public int SeaNodeCount { get; private set; }
        public IReadOnlyList<HuntingWildlifeAgent> Animals => animals;

        sealed class Node
        {
            public Vector2Int cell;
            public Vector3 point;
            public WildlifeHabitat habitat;
            public readonly List<int> neighbours = new List<int>(6);
        }
        readonly List<Node> nodes = new List<Node>();
        readonly Dictionary<Vector2Int, int> lookup = new Dictionary<Vector2Int, int>();
        readonly List<Vector3> trunks = new List<Vector3>();
        readonly List<Bounds> rocks = new List<Bounds>();
        readonly List<HuntingWildlifeAgent> animals = new List<HuntingWildlifeAgent>();
        readonly Queue<int> frontier = new Queue<int>();
        readonly List<int> candidates = new List<int>();
        readonly List<Vector3> reversePath = new List<Vector3>();
        int[] parents, depth;
        bool built;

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
                    var b = renderer.bounds;
                    b.Expand(new Vector3(obstacleClearance * 2, 0, obstacleClearance * 2));
                    rocks.Add(b);
                }
            var surfaces = new Dictionary<Vector2Int, Node>();
            foreach (var tile in map.GetSurfaceTiles())
            {
                if (!tile.gameObject.activeInHierarchy || tile.sourcePrefab == null) continue;
                var name = tile.sourcePrefab.name;
                if (name != "hex_grass" && name != "hex_water") continue;
                var renderer = tile.GetComponentInChildren<Renderer>();
                if (renderer == null) continue;
                var p = tile.transform.position;
                p.y = renderer.bounds.max.y;
                surfaces[tile.coordinate] = new Node { cell = tile.coordinate, point = p,
                    habitat = name == "hex_water" ? WildlifeHabitat.Sea : WildlifeHabitat.Land };
            }
            // Erode one boundary ring to keep bodies clear of beaches, cliffs and map edges.
            foreach (var pair in surfaces)
            {
                var node = pair.Value;
                bool safe = ClearOfObstacles(node.point, node.habitat);
                foreach (var direction in HexGrid.Directions)
                    if (!surfaces.TryGetValue(node.cell + direction, out var other) ||
                        other.habitat != node.habitat || Mathf.Abs(other.point.y - node.point.y) > .15f)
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
                        if (other.habitat == node.habitat && Mathf.Abs(node.point.y - other.point.y) < .15f &&
                            IsSegmentSafe(node.point, other.point, node.habitat))
                            node.neighbours.Add(index);
                    }
            parents = new int[nodes.Count]; depth = new int[nodes.Count];
        }

        bool ClearOfObstacles(Vector3 p, WildlifeHabitat habitat)
        {
            if (habitat == WildlifeHabitat.Sea) return true;
            foreach (var trunk in trunks)
                if (HorizontalDistanceSquared(p, trunk) < obstacleClearance * obstacleClearance) return false;
            foreach (var b in rocks)
                if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return false;
            return true;
        }
        public static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
            => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);

        public bool IsPointSafe(Vector3 point, WildlifeHabitat habitat)
        {
            if (!built) Rebuild();
            if (map == null) return false;
            var cell = HexGrid.Cell(map.transform.InverseTransformPoint(point), map.hexRadius, map.orientation);
            return lookup.TryGetValue(cell, out int index) && nodes[index].habitat == habitat &&
                   ClearOfObstacles(point, habitat);
        }
        public bool IsSegmentSafe(Vector3 from, Vector3 to, WildlifeHabitat habitat)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .2f));
            for (int i = 0; i <= steps; i++)
                if (!IsPointSafe(Vector3.Lerp(from, to, i / (float)steps), habitat)) return false;
            return true;
        }
        int Nearest(Vector3 point, WildlifeHabitat habitat)
        {
            if (!built) Rebuild();
            int best = -1;
            float distance = float.MaxValue;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].habitat != habitat || nodes[i].neighbours.Count == 0) continue;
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
        public bool TryCreateRoute(Vector3 from, WildlifeHabitat habitat, System.Random random, List<Vector3> route)
        {
            route.Clear();
            int start = Nearest(from, habitat);
            if (start < 0 || !IsSegmentSafe(from, nodes[start].point, habitat)) return false;
            for (int i = 0; i < parents.Length; i++) parents[i] = -1;
            frontier.Clear(); candidates.Clear(); reversePath.Clear();
            parents[start] = start; depth[start] = 0; frontier.Enqueue(start);
            int maxSteps = random.Next(8, 16);
            while (frontier.Count > 0)
            {
                int current = frontier.Dequeue();
                if (depth[current] >= 3) candidates.Add(current);
                if (depth[current] >= maxSteps) continue;
                foreach (int next in nodes[current].neighbours)
                    if (parents[next] == -1)
                    {
                        parents[next] = current; depth[next] = depth[current] + 1; frontier.Enqueue(next);
                    }
            }
            if (candidates.Count == 0) return false;
            int destination = candidates[random.Next(candidates.Count)];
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
                    if (IsSegmentSafe(last, reversePath[i], habitat)) farthest = i;
                    else break;
                last = reversePath[farthest];
                route.Add(last); cursor = farthest + 1;
            }
            return route.Count > 0;
        }

        // Spawn only in the largest connected region of each habitat, avoiding isolated mountaintops.
        public List<Vector3> GetSpawnPoints(WildlifeHabitat habitat)
        {
            if (!built) Rebuild();
            var visited = new HashSet<int>();
            var largest = new List<int>();
            var queue = new Queue<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].habitat != habitat || visited.Contains(i)) continue;
                var component = new List<int>();
                queue.Enqueue(i); visited.Add(i);
                while (queue.Count > 0)
                {
                    int current = queue.Dequeue(); component.Add(current);
                    foreach (int next in nodes[current].neighbours)
                        if (visited.Add(next)) queue.Enqueue(next);
                }
                if (component.Count > largest.Count) largest = component;
            }
            var result = new List<Vector3>();
            if (largest.Count >= 8) foreach (int i in largest) result.Add(nodes[i].point);
            return result;
        }
    }
}
