using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    /// <summary>Runtime layout. Replay confirmed moves in order to preserve the generated path connections.</summary>
    public sealed class ZooPlacement
    {
        public enum Problem { None, Outside, Fixed, Locked, Occupied, Road, Disconnected, NoChange, Storage }

        public sealed class Item
        {
            public readonly MapFacility facility;
            public readonly HabitatRegion habitat;
            public readonly Transform root;
            internal readonly List<Transform> rails = new List<Transform>();
            internal readonly List<Cell> footprint = new List<Cell>();
            internal readonly HashSet<Cell> initialCells = new HashSet<Cell>();
            internal readonly List<Vector3> offsets = new List<Vector3>();
            internal readonly Vector3 home;
            internal readonly Quaternion rotation;
            internal readonly Vector3 door;
            internal Material pasture;
            internal int turns;
            public int Turns => turns;
            public bool CanRotate => facility != null;
            public Vector3 Position => root.position;

            internal Item(Component source)
            {
                root = source.transform;
                facility = source as MapFacility;
                habitat = source as HabitatRegion;
                home = root.position;
                rotation = root.rotation;
                if (facility) door = root.InverseTransformPoint(facility.accessPoint.position);
            }
        }

        public sealed class Plan
        {
            public Item item { get; internal set; }
            public Vector3 position { get; internal set; }
            public Quaternion rotation { get; internal set; }
            public int turns { get; internal set; }
            public Cell access { get; internal set; }
            public Problem problem { get; internal set; }
            public bool valid => problem == Problem.None;
            public readonly HashSet<Cell> cells = new HashSet<Cell>();
            public readonly List<Cell> connection = new List<Cell>();
        }

        readonly ZooMap map;
        readonly ZooLayout layout;
        readonly Dictionary<Cell, MapTile> tiles;
        readonly Dictionary<Cell, Item> occupants = new Dictionary<Cell, Item>();
        readonly Dictionary<Cell, Vector3> roadAnchors = new Dictionary<Cell, Vector3>();
        readonly HashSet<Cell> originalRoads = new HashSet<Cell>();
        readonly HashSet<Cell> added = new HashSet<Cell>();
        readonly List<Item> items = new List<Item>();
        readonly Stack<(Action revert, Cell[] paving)> history = new();
        bool SupportsShop(Cell c) => store != null && store.Data.visits.kiosks.Any(k => k.cell == c);
        readonly List<(GameObject obj, Cell cell)> decorations = new List<(GameObject, Cell)>();
        public IReadOnlyList<Item> Items => items;
        public IReadOnlyCollection<Cell> Roads => added;
        public bool CanUndo => history.Count > 0 && !history.Peek().paving.Any(SupportsShop);
        public Cell CellAt(Vector3 world) => HexGrid.Cell(map.transform.InverseTransformPoint(world), map.hexRadius, map.orientation);
        public Vector3 Centre(Cell cell) => map.transform.TransformPoint(map.CellPosition(cell));
        public bool IsRoad(Cell cell) => originalRoads.Contains(cell) || added.Contains(cell);
        public Vector3 RoadPoint(Cell cell) => roadAnchors.TryGetValue(cell, out var p) ? p : Centre(cell);
        public Item ItemAt(Cell cell) => occupants.TryGetValue(cell, out var item) ? item : null;
        public bool IsAdded(Cell cell) => added.Contains(cell);
        internal bool Changed(Item item) => item.turns != 0 || item.Position != item.home;
        internal Cell DoorCell(Item item) => Access(item, item.Position, item.root.rotation);

        ZooStore store;
        bool replaying;
        static string Key(Item item) => item.facility ? item.facility.facilityId : item.habitat.habitatId;

        public void Restore(ZooStore source)
        {
            if (store != null || CanUndo) throw new InvalidOperationException("Restore requires a fresh map.");
            replaying = true;
            try
            {
                foreach (var edit in source.Data.edits)
                {
                    var result = string.IsNullOrEmpty(edit.objectId)
                        ? Road(edit.Cell, edit.erase)
                        : Move(items.Find(i => Key(i) == edit.objectId), edit.Cell, edit.turns);
                    if (result != Problem.None) throw new System.IO.InvalidDataException("Invalid layout edit " + result);
                }
                store = source;
            }
            catch
            {
                while (CanUndo) Undo();
                throw;
            }
            finally
            {
                replaying = false;
                Refresh();
            }
        }

        public ZooPlacement(ZooMap map)
        {
            this.map = map;
            layout = map.GetComponent<ZooLayout>();
            tiles = map.GetSurfaceTiles().ToDictionary(t => t.coordinate);
            foreach (var tile in tiles.Values)
                if (tile.kind == MapTileKind.Path) originalRoads.Add(tile.coordinate);

            // Anchor a new segment to the actual curved paving, including cells it only grazes.
            var best = new Dictionary<Cell, float>();
            foreach (var surface in layout.paths.GetComponentsInChildren<MeshFilter>())
            {
                foreach (var vertex in surface.sharedMesh.vertices)
                {
                    var p = surface.transform.TransformPoint(vertex);
                    Cell c = CellAt(p);
                    if (!originalRoads.Contains(c)) continue;
                    var centre = Centre(c);
                    p.y = centre.y;
                    float dist = (p - centre).sqrMagnitude;
                    if (best.TryGetValue(c, out float previous) && dist >= previous) continue;
                    roadAnchors[c] = p;
                    best[c] = dist;
                }
            }

            foreach (var f in map.GetFacilities())
            {
                if (f.kind == MapFacilityKind.Entrance || f.kind == MapFacilityKind.Decoration ||
                    !f.transform.IsChildOf(layout.buildings) || !f.accessPoint) continue;
                var item = new Item(f);
                // Include attached carts, wells and other accessories in the occupied footprint.
                foreach (var renderer in item.root.GetComponentsInChildren<MeshRenderer>())
                {
                    var b = renderer.bounds;
                    item.offsets.Add(item.root.InverseTransformPoint(b.center));
                    if (b.size.x < 2 && b.size.z < 2) continue;
                    for (int x = -1; x <= 1; x += 2)
                        for (int z = -1; z <= 1; z += 2)
                            item.offsets.Add(item.root.InverseTransformPoint(b.center +
                                Vector3.Scale(b.extents, new Vector3(x * .50f, 0, z * .50f))));
                }
                items.Add(item);
            }
            var fences = map.GetComponentInChildren<GeneratedMapFences>();
            foreach (var h in map.GetHabitats())
            {
                if (!h.initiallyUnlocked || h.gates.Count == 0) continue;
                var item = new Item(h);
                var origin = CellAt(item.home);
                foreach (var tile in h.GetTiles())
                {
                    item.footprint.Add(tile.coordinate - origin);
                    item.pasture = tile.GetComponentInChildren<MeshRenderer>(true).sharedMaterial;
                    for (int edge = 0; edge < 6; edge++)
                    {
                        var other = map.NeighbourAcrossEdge(tile.coordinate, edge);
                        if (h.IsGate(tile.coordinate, edge) || (tiles.TryGetValue(other, out var n) && n.habitat == h)) continue;
                        Vector3 midpoint = (Centre(tile.coordinate) + Centre(other)) * .5f;
                        foreach (Transform rail in fences.transform)
                        {
                            var delta = rail.position - midpoint;
                            if (delta.x * delta.x + delta.z * delta.z < .001f) item.rails.Add(rail);
                        }
                    }
                }
                items.Add(item);
            }
            foreach (var item in items)
                item.initialCells.UnionWith(Footprint(item, item.home, item.rotation));
            foreach (Transform group in layout.decorations)
            {
                if (group.name == "Fountain") continue;
                foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>())
                {
                    var b = renderer.bounds;
                    if (b.size.x > 10 || b.size.z > 10) continue;
                    var anchor = renderer.name.StartsWith("Plant_", StringComparison.Ordinal)
                        ? renderer.transform.position : b.center;
                    decorations.Add((renderer.gameObject, CellAt(anchor)));
                }
            }
            IndexOccupants();
        }

        HashSet<Cell> Footprint(Item item, Vector3 position, Quaternion rotation)
        {
            var origin = CellAt(position);
            var result = new HashSet<Cell>();
            if (item.habitat)
            {
                foreach (var offset in item.footprint) result.Add(origin + offset);
            }
            else
            {
                result.Add(origin);
                foreach (var offset in item.offsets) result.Add(CellAt(position + rotation * offset));
                // A roof overhang or rotated facade may cover part of its own driveway.
                var door = Access(item, position, rotation);
                if (door != origin) result.Remove(door);
            }
            return result;
        }

        void IndexOccupants()
        {
            occupants.Clear();
            foreach (var item in items)
            {
                foreach (var cell in Footprint(item, item.Position, item.root.rotation))
                    occupants[cell] = item;
            }
        }

        public Problem CheckGround(Cell cell, Item moving = null)
        {
            if (!tiles.TryGetValue(cell, out var tile) || tile.level != 0) return Problem.Outside;
            Vector3 p = map.CellPosition(cell);
            if (p.z <= -22 && Mathf.Abs(p.x) < 5.6f) return Problem.Fixed;
            if (tile.kind == MapTileKind.Reserved || (tile.habitat && !tile.habitat.initiallyUnlocked)) return Problem.Locked;
            if (occupants.TryGetValue(cell, out var other) && other != moving) return Problem.Occupied;
            if (IsRoad(cell)) return Problem.Road;
            return Problem.None;
        }

        public Problem CheckRoad(Cell cell, bool erase)
        {
            if (erase)
            {
                if (!added.Contains(cell) || SupportsShop(cell)) return Problem.Fixed;
                if (items.Any(i => Access(i, i.Position, i.root.rotation) == cell)) return Problem.Disconnected;
                var remaining = new HashSet<Cell>(originalRoads);
                remaining.UnionWith(added);
                remaining.Remove(cell);
                return HexGrid.IsConnected(remaining) ? Problem.None : Problem.Disconnected;
            }
            var problem = CheckGround(cell);
            if (problem != Problem.None) return problem;
            return HexGrid.Directions.Any(d => IsRoad(cell + d)) ? Problem.None : Problem.Disconnected;
        }

        public Problem Road(Cell cell, bool erase)
        {
            var result = CheckRoad(cell, erase);
            if (result != Problem.None) return result;
            if (store != null && !store.SaveEdit(new ZooEdit { q = cell.x, r = cell.y, erase = erase }, false))
                return Problem.Storage;
            SetRoad(cell, !erase);
            history.Push((() => SetRoad(cell, erase), erase ? Array.Empty<Cell>() : new[] { cell }));
            Refresh();
            return Problem.None;
        }

        void SetRoad(Cell cell, bool add)
        {
            if (add) added.Add(cell);
            else added.Remove(cell);
            tiles[cell].kind = add ? MapTileKind.Path : MapTileKind.Decoration;
        }

        Cell Access(Item item, Vector3 position, Quaternion rotation)
        {
            if (item.habitat)
            {
                var gate = item.habitat.gates[0];
                return map.NeighbourAcrossEdge(gate.coordinate + CellAt(position) - CellAt(item.Position), gate.edge);
            }
            return CellAt(position + rotation * DoorOffset(item, position, rotation));
        }

        Vector3 DoorOffset(Item item, Vector3 position, Quaternion rotation)
        {
            if (position == item.home && Quaternion.Angle(rotation, item.rotation) < .01f) return item.door;
            // Keep short entrances (notably the shelter) outside the occupied hex when snapping.
            if (CellAt(position + rotation * item.door) == CellAt(position))
                return item.door.normalized * (map.hexRadius * 1.73f);
            return item.door;
        }

        public Plan Preview(Item item, Cell target, int turns)
        {
            if (item == null || !items.Contains(item))
                return new Plan { problem = Problem.Fixed };
            int count = item.CanRotate ? ((turns % 6) + 6) % 6 : 0;
            var plan = new Plan
            {
                item = item,
                position = target == CellAt(item.home) ? item.home : Centre(target),
                rotation = Quaternion.AngleAxis(60 * count, Vector3.up) * item.rotation,
                turns = count
            };
            plan.cells.UnionWith(Footprint(item, plan.position, plan.rotation));
            plan.access = Access(item, plan.position, plan.rotation);
            if (plan.position == item.Position && count == item.turns)
            {
                plan.problem = Problem.NoChange;
                return plan;
            }
            foreach (var c in plan.cells)
            {
                var issue = CheckGround(c, item);
                if (issue == Problem.Road && item.initialCells.Contains(c) && originalRoads.Contains(c)
                    && plan.position == item.home && !item.habitat) continue;
                if (issue != Problem.None) { plan.problem = issue; return plan; }
                if (item.habitat && HexGrid.Directions.Any(d => tiles.TryGetValue(c + d, out var near) &&
                        near.habitat && near.habitat != item.habitat))
                {
                    plan.problem = Problem.Occupied;
                    return plan;
                }
            }
            if (plan.cells.Contains(plan.access) && !IsRoad(plan.access))
            {
                plan.problem = Problem.Occupied;
                return plan;
            }
            if (!Connect(plan)) plan.problem = Problem.Disconnected;
            return plan;
        }

        // Find a shortest walkable spur. The proposed paving is shown before the move is committed.
        bool Connect(Plan plan)
        {
            if (IsRoad(plan.access)) return true;
            if (CheckGround(plan.access, plan.item) != Problem.None) return false;
            var queue = new Queue<Cell>();
            var parents = new Dictionary<Cell, Cell> { [plan.access] = plan.access };
            queue.Enqueue(plan.access);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var d in HexGrid.Directions)
                {
                    var next = current + d;
                    if (parents.ContainsKey(next) || plan.cells.Contains(next)) continue;
                    if (IsRoad(next))
                    {
                        for (var c = current; ; c = parents[c])
                        {
                            plan.connection.Add(c);
                            if (c == plan.access) break;
                        }
                        return true;
                    }
                    if (CheckGround(next, plan.item) != Problem.None) continue;
                    parents.Add(next, current);
                    queue.Enqueue(next);
                }
            }
            return false;
        }

        public Problem Move(Item item, Cell target, int turns)
        {
            var proposal = Preview(item, target, turns);
            if (!proposal.valid) return proposal.problem;
            if (store != null && !store.SaveEdit(new ZooEdit { objectId = Key(item), q = target.x, r = target.y, turns = turns }, false))
                return Problem.Storage;
            var oldPosition = item.Position;
            int previous = item.turns;
            ApplyPose(item, proposal.position, proposal.turns);
            foreach (var c in proposal.connection) SetRoad(c, true);
            history.Push((() =>
            {
                foreach (var c in proposal.connection) SetRoad(c, false);
                ApplyPose(item, oldPosition, previous);
            }, proposal.connection.ToArray()));
            Refresh();
            return Problem.None;
        }

        void ApplyPose(Item item, Vector3 position, int turns)
        {
            item.turns = turns;
            Vector3 delta = position - item.Position;
            var rotation = Quaternion.AngleAxis(60 * turns, Vector3.up) * item.rotation;
            if (item.habitat)
            {
                var origin = CellAt(item.Position);
                var dest = CellAt(position);
                foreach (var offset in item.footprint)
                {
                    var tile = tiles[origin + offset];
                    tile.habitat = null;
                    tile.kind = MapTileKind.Decoration;
                    tile.GetComponentInChildren<MeshRenderer>(true).sharedMaterial = layout.meadow;
                }
                foreach (var offset in item.footprint)
                {
                    var tile = tiles[dest + offset];
                    tile.habitat = item.habitat;
                    tile.kind = MapTileKind.Habitat;
                    tile.GetComponentInChildren<MeshRenderer>(true).sharedMaterial = item.pasture;
                }
                for (int i = 0; i < item.habitat.gates.Count; ++i)
                {
                    var gate = item.habitat.gates[i];
                    gate.coordinate += dest - origin;
                    item.habitat.gates[i] = gate;
                }
                foreach (var rail in item.rails) rail.position += delta;
            }
            item.root.SetPositionAndRotation(position, rotation);
            if (item.facility) item.facility.accessPoint.position = position + rotation * DoorOffset(item, position, rotation);
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            if (store != null && !store.SaveEdit(store.Data.edits.Last(), true)) return false;
            history.Pop().revert();
            Refresh();
            return true;
        }

        void Refresh()
        {
            IndexOccupants();
            if (replaying) return;
            foreach (var (obj, cell) in decorations)
            {
                bool busy = added.Contains(cell) ||
                    (occupants.TryGetValue(cell, out var owner) && !owner.initialCells.Contains(cell));
                if (obj.activeSelf == busy) obj.SetActive(!busy);
            }
            Physics.SyncTransforms();
        }
    }
}
