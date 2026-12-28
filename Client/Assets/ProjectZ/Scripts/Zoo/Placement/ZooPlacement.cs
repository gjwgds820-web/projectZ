using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    /// <summary>Runtime layout. Replay confirmed moves in order to preserve the generated path connections.</summary>
    public sealed partial class ZooPlacement
    {
        public enum Problem { None, Outside, Fixed, Locked, Occupied, Road, Disconnected, NoChange, Storage, Restricted }

        public sealed class Item
        {
            public readonly MapFacility facility;
            public readonly HabitatRegion habitat;
            internal readonly ZooPen pen;
            public readonly Transform root;
            internal readonly List<Transform> rails = new List<Transform>();
            internal readonly List<Pose> railHomes = new();
            internal readonly List<Cell> footprint = new List<Cell>();
            internal readonly HabitatGate[] originalGates;
            internal readonly HashSet<Cell> initialCells = new HashSet<Cell>();
            internal readonly List<Vector3> offsets = new List<Vector3>();
            internal readonly List<Bounds> boxes = new();
            internal readonly Vector3 home;
            internal readonly Quaternion rotation;
            internal readonly Vector3 door;
            internal Material pasture;
            internal int turns;
            internal bool sideOffice;
            internal bool Office => facility && facility.kind == MapFacilityKind.StaffOffice && facility.threshold;
            public bool PrivateAccess => facility && facility.kind is MapFacilityKind.StaffOffice or MapFacilityKind.Shelter;
            public int Turns => turns;
            public bool CanRotate => facility != null || habitat != null;
            public bool IsDecoration => facility && facility.kind == MapFacilityKind.Decoration;
            public bool Installed { get; private set; } = true;
            public Vector3 Position => root.position;

            internal void SetInstalled(bool installed)
            {
                Installed = installed;
                root.gameObject.SetActive(installed);
                foreach (var rail in rails) rail.gameObject.SetActive(installed);
            }

            internal Item(Component source)
            {
                root = source.transform;
                facility = source as MapFacility;
                habitat = source as HabitatRegion;
                if (habitat)
                {
                    pen = ZooPen.For(habitat);
                    originalGates = habitat.gates.ToArray();
                }
                home = root.position;
                rotation = root.rotation;
                if (facility && !IsDecoration) door = root.InverseTransformPoint(facility.accessPoint.position);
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
        readonly Stack<(Action revert, Cell[] paving, Func<bool> blocked)> history = new();
        int undoFloor;
        bool SupportsService(Cell c) => store != null && (store.Data.visits.kiosks.Any(k => k.cell == c) ||
            store.Data.visits.ops.bins.Exists(p => CellAt(p) == c));
        readonly List<(MeshRenderer renderer, Cell cell, Vector3 centre, float radius)> decorations = new();
        readonly List<MeshRenderer> masked = new();
        readonly List<ZooPen> circuits = new();
        public IReadOnlyList<Item> Items => items;
        internal IReadOnlyList<ZooKiosk> InstalledKiosks => store?.Data.visits.kiosks;
        internal IReadOnlyList<Vector3> InstalledBins => store?.Data.visits.ops.bins;
        public IReadOnlyCollection<Cell> Roads => added;
        public bool HasAuthoredRoads { get; private set; } = true;
        public Cell EntryCell => CellAt(layout.entrance.position + map.transform.forward * (map.hexRadius * 1.5f));
        public IReadOnlyList<ZooPen> OpenPens => circuits;
        public Cell PenAccess(ZooPen pen)
        {
            var gate = pen.Region.gates[0];
            return map.NeighbourAcrossEdge(gate.coordinate, gate.edge);
        }
        public bool CanUndo => history.Count > undoFloor &&
            (store != null && store.Data.edits.Count > 0 && store.Data.edits[^1].paint ||
             !history.Peek().paving.Any(SupportsService))
            && history.Peek().blocked?.Invoke() != true;
        public Cell CellAt(Vector3 world) => HexGrid.Cell(map.transform.InverseTransformPoint(world), map.hexRadius, map.orientation);
        public Vector3 Centre(Cell cell) => map.transform.TransformPoint(map.CellPosition(cell));
        public bool IsRoad(Cell cell) => originalRoads.Contains(cell) || added.Contains(cell);
        public Vector3 RoadPoint(Cell cell) => roadAnchors.TryGetValue(cell, out var p) ? p : Centre(cell);
        public Item ItemAt(Cell cell) => occupants.TryGetValue(cell, out var item) ? item : null;
        public bool IsAdded(Cell cell) => added.Contains(cell);
        // Share one tie-break between routing, the placement guide and final paving.
        internal bool TryTrailAnchor(Cell cell, out Vector3 anchor)
        {
            anchor = default;
            if (originalRoads.Count == 0) return false;
            var origin = Centre(cell);
            float best = float.PositiveInfinity;
            foreach (var direction in HexGrid.Directions)
            {
                var next = cell + direction;
                if (!originalRoads.Contains(next)) continue;
                var point = RoadPoint(next);
                var delta = point - origin;
                delta.y = 0;
                float distance = delta.sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                anchor = point;
            }
            return !float.IsPositiveInfinity(best);
        }

        internal bool Changed(Item item) => item.Installed && (item.turns != 0 || item.Position != item.home);
        internal Cell DoorCell(Item item) => Access(item, item.Position, item.root.rotation, item.sideOffice);

        ZooStore store;
        bool replaying, replaySideOffice;
        internal bool Uses(ZooStore source) => store == source;
        static string Key(Item item) => item.facility ? item.facility.facilityId : item.habitat.habitatId;
        // Retired buildings are only present while replaying the old part of a save.
        bool ShopBuilding(Item item) => item.facility &&
            (replaying && item.facility.kind == MapFacilityKind.Transport || ZooStore.BuildingPrice(item.facility.kind) >= 0);

        // Build stable, inactive scene slots before constructing the store, so
        // validation can resolve residents, caretakers and edits by habitat ID.
        public static void PrepareLand(ZooMap map, ZooState state = null)
        {
            var regions = map.GetHabitats();
            var ids = regions.Select(r => r.habitatId).ToHashSet();
            foreach (var h in regions)
            {
                if (h.gates.Count == 0 || ZooStore.LandNumber(h.habitatId) != 1) continue;
                foreach (int number in ZooStore.LandNumbers(h.habitatId, h.environment, state))
                {
                    if (number < 2) continue;
                    string id = ZooStore.LandId(h.habitatId, number);
                    if (!ids.Add(id)) continue;
                    // Unpurchased land needs only a stable ID, shape and gate. Keep
                    // the authored trees, rocks and hidden lagoon on the template.
                    var slot = new GameObject(h.name + " " + number);
                    slot.SetActive(false);
                    slot.transform.SetParent(h.transform.parent, false);
                    slot.transform.SetLocalPositionAndRotation(h.transform.localPosition, h.transform.localRotation);
                    slot.transform.localScale = h.transform.localScale;
                    var copy = slot.AddComponent<HabitatRegion>();
                    copy.habitatId = id;
                    copy.displayName = h.displayName;
                    copy.capacity = h.capacity;
                    copy.environment = h.environment;
                    copy.editorColor = h.editorColor;
                    copy.expansionId = h.expansionId;
                    copy.initiallyUnlocked = false;
                    copy.gates = new List<HabitatGate>(h.gates);
                    var gate = UnityEngine.Object.Instantiate(h.transform.Find("Gate"), slot.transform, false);
                    gate.name = "Gate";
                    ZooPen.CopyShape(h, copy);
                }
            }
        }

        // Each copy has its own order ID. A paid, unplaced copy stays out of the
        // scene until selected, and its collider only becomes active on commit.
        public Item Decoration(string id)
        {
            if (store == null || string.IsNullOrEmpty(id)) return null;
            var order = store.Data.decorations.Find(d => d.id == id);
            if (order == null) return null;
            var existing = items.Find(i => i.IsDecoration && Key(i) == id);
            return existing ?? (order.installed ? null : CreateDecoration(order));
        }

        Item CreateDecoration(ZooDecoration order)
        {
            bool generated = ZooDecoration.DesignOf(order.sku).price > 0;
            var prefab = generated ? null : Resources.Load<GameObject>("ZooDecor/" + order.sku);
            if (!generated && (!prefab || !prefab.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)) return null;
            var root = new GameObject(order.sku, typeof(MapFacility), typeof(BoxCollider));
            root.SetActive(false);
            root.transform.SetParent(layout.buildings, false);
            root.transform.SetPositionAndRotation(Centre(Cell.zero), Quaternion.identity);
            var facility = root.GetComponent<MapFacility>();
            facility.kind = MapFacilityKind.Decoration;
            facility.facilityId = order.id;

            // Several authored prefabs carry offsets from their original plaza.
            // Centre the visible mesh on the hex, leaving buried planters buried.
            var model = generated ? ZooAmenityArt.On(map).Model(order.sku, root.transform, 1) :
                UnityEngine.Object.Instantiate(prefab, root.transform, false).transform;
            var box = model.GetComponent<MeshFilter>().sharedMesh.bounds;
            if (generated)
            {
                // Keep all four sampled corners inside the hex in any of the six rotations.
                // The placement mask, collider and rendered mesh must use the same scale.
                float reach = new Vector2(box.extents.x, box.extents.z).magnitude;
                model.localScale = Vector3.one * Mathf.Min(1f, map.hexRadius * .85f / reach);
            }
            box.center = Vector3.Scale(box.center, model.localScale);
            box.size = Vector3.Scale(box.size, model.localScale);
            var offset = new Vector3(-box.center.x, -Mathf.Max(0, box.min.y), -box.center.z);
            model.SetLocalPositionAndRotation(offset, Quaternion.identity);
            box.center += offset;
            var collider = root.GetComponent<BoxCollider>();
            collider.center = box.center;
            collider.size = box.size;
            var item = new Item(facility);
            item.SetInstalled(false);
            box.center += item.home;
            item.boxes.Add(box);
            // Sample corners and edge midpoints as well as the pivot for wide beds.
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    item.offsets.Add(new Vector3(box.extents.x * x, 0, box.extents.z * z));
            items.Add(item);
            return item;
        }

        static void MeasureBuilding(Item item)
        {
            item.offsets.Clear();
            item.boxes.Clear();
            // Include attached carts, wells and other accessories in the occupied footprint.
            foreach (var renderer in item.root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b = renderer.bounds;
                item.offsets.Add(item.root.InverseTransformPoint(b.center));
                item.boxes.Add(b);
                if (b.size.x < 2 && b.size.z < 2) continue;
                for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                        item.offsets.Add(item.root.InverseTransformPoint(b.center +
                            Vector3.Scale(b.extents, new Vector3(x * .50f, 0, z * .50f))));
            }
        }

        public void Restore(ZooStore source)
        {
            if (store != null || CanUndo) throw new InvalidOperationException("Restore requires a fresh map.");
            replaying = true;
            Item oldTransport = null;
            try
            {
                HasAuthoredRoads = !source.Data.customPark;
                // Existing staff buildings must replay with their original clearance.
                // New offices reserve the larger model's real bounds before placement.
                if(source.Data.sharedOfficeLayout || !source.Data.Placed(MapFacilityKind.StaffOffice))
                {
                    var office=items.Find(i=>i.facility && i.facility.kind==MapFacilityKind.StaffOffice);
                    var block=office?.root.Find("Model");
                    if(block)
                    {
                        block.localScale=Vector3.one*1.25f;
                        MeasureBuilding(office);
                        office.initialCells.Clear();
                        office.initialCells.UnionWith(Footprint(office,office.home,office.rotation));
                    }
                }
                if (!HasAuthoredRoads)
                {
                    // Keep the paths transform active. It hosts player paving and previews too.
                    foreach (var c in originalRoads) tiles[c].kind = MapTileKind.Decoration;
                    originalRoads.Clear();
                    roadAnchors.Clear();
                    foreach (Transform path in layout.paths) path.gameObject.SetActive(false);
                    // These props were laid out along the old road spline.
                    foreach (var group in new[] { "Fountain", "StreetLights", "Flowers", "Benches" })
                        layout.decorations.Find(group)?.gameObject.SetActive(false);
                    decorations.RemoveAll(d => !d.renderer.gameObject.activeInHierarchy);
                }
                // Register the other authored footprints before releasing any
                // tiles. Older saves without installation edits keep open pens
                // at their original positions until their first move.
                foreach (var h in map.GetHabitats().OrderBy(h => ZooStore.LandNumber(h.habitatId)))
                    if (h.gates.Count > 0 && !items.Exists(i => i.habitat == h))
                        AddHabitat(h);
                // Old parks started with buildings on site. A purchased building only begins
                // occupying land at its installation step, even when restoring a completed park.
                var installs = source.Data.edits.Where(e => e.install).Select(e => e.objectId).ToHashSet();
                if (source.Data.retiredTransportBoundary > 1)
                {
                    // The old installation log stores a pose, not the automatically laid route.
                    // Recreate the same footprint for every edit that depended on its presence.
                    var template = layout.buildings.GetComponentsInChildren<MapFacility>(true)
                        .Single(f => f.kind == MapFacilityKind.Transport);
                    oldTransport = new Item(template);
                    oldTransport.SetInstalled(true);
                    MeasureBuilding(oldTransport);
                    oldTransport.initialCells.UnionWith(Footprint(oldTransport, oldTransport.home, oldTransport.rotation));
                    items.Add(oldTransport);
                }
                foreach (var item in items)
                    if (ShopBuilding(item))
                        item.SetInstalled((item == oldTransport || source.Data.installed.Contains(item.facility.kind)) &&
                            !installs.Contains(Key(item)));

                // Legacy building edits recorded a pose, then reconstructed the
                // path around the fixed forest and lagoon. Keep those footprints
                // occupied until every edit from that version has been replayed.
                void ReleaseUnplaced()
                {
                    foreach (var item in items)
                    {
                        if (!item.habitat || source.Data.IsOpen(item.habitat) && !installs.Contains(Key(item))) continue;
                        ReleaseFootprint(item);
                        item.SetInstalled(false);
                    }
                }
                int legacy = source.Data.legacyLayoutCount;
                if (legacy == 0) ReleaseUnplaced();
                IndexOccupants();
                int expansionIndex = 0;
                for (int i = 0; i <= source.Data.edits.Count; ++i)
                {
                    if (oldTransport != null && source.Data.retiredTransportBoundary == i + 1)
                    {
                        // Keep the paths, including any later branches and kiosks using them.
                        oldTransport.SetInstalled(false);
                        items.Remove(oldTransport);
                        oldTransport = null;
                        undoFloor = history.Count;
                        IndexOccupants();
                    }
                    if (source.Data.retiredRoomBoundary == i + 1)
                    {
                        var room = items.Single(item => item.facility && item.facility.kind == MapFacilityKind.RestRoom);
                        room.SetInstalled(false);
                        undoFloor = history.Count;
                        IndexOccupants();
                    }
                    // Replay the map as it was when each route was chosen.
                    // Opening everything up front can change an old shortest path.
                    while (expansionIndex < source.Data.expansions.Count &&
                           source.Data.expansions[expansionIndex].editCount == i)
                        OpenGround(source.Data.expansions[expansionIndex++].id);
                    if (i == source.Data.edits.Count) break;
                    var edit = source.Data.edits[i];
                    if (edit.paint)
                    {
                        RestoreStroke(source.Data.edits, ref i, legacy);
                        continue;
                    }
                    if (edit.roadCount != 0)
                    {
                        int length = edit.roadCount;
                        if (i < legacy || length < 2 || length > tiles.Count || length > source.Data.edits.Count - i)
                            throw new System.IO.InvalidDataException("Invalid path length");
                        var cells = new Cell[length];
                        for (int j = 0; j < length; ++j)
                        {
                            var step = source.Data.edits[i+j];
                            if (step.install || step.erase || step.paint || !string.IsNullOrEmpty(step.objectId) ||
                                j > 0 && step.roadCount != 0 || Road(step.Cell, false) != Problem.None)
                                throw new System.IO.InvalidDataException("Invalid path segment");
                            cells[j] = step.Cell;
                        }
                        // During reconstruction keep rollback entries until the whole run is valid.
                        for (int j = 0; j < length; ++j) history.Pop();
                        RememberRoads(cells);
                        i += length - 1;
                        continue;
                    }
                    var item = items.Find(i => Key(i) == edit.objectId);
                    replaySideOffice = item != null && item.Office && !edit.frontSteps;
                    replayStaffApproach = edit.pathStyle == ZooPathStyle.Staff;
                    if (i < legacy && item?.habitat && (edit.install || !item.habitat.initiallyUnlocked))
                        throw new System.IO.InvalidDataException("Invalid legacy habitat edit");
                    Problem result;
                    if (edit.install)
                    {
                        if (item == null)
                        {
                            var order = source.Data.decorations.Find(d => d.id == edit.objectId);
                            if (order != null) item = CreateDecoration(order);
                        }
                        if (item == null || edit.erase || (item.habitat
                            ? !source.Data.IsOpen(item.habitat) || edit.turns < 0 || edit.turns >= 6
                            : !item.IsDecoration && item != oldTransport &&
                              (!ShopBuilding(item) || !source.Data.Placed(item.facility.kind))))
                            throw new System.IO.InvalidDataException("Invalid installation");
                        result = Install(item, edit.Cell, edit.turns);
                    }
                    else if(edit.erase && ZooDecoration.IsKey(edit.objectId)) result=StoreDecoration(item);
                    else result = string.IsNullOrEmpty(edit.objectId)
                        ? Road(edit.Cell, edit.erase)
                        : Move(item, edit.Cell, edit.turns);
                    if (result != Problem.None) throw new System.IO.InvalidDataException("Invalid layout edit " + result);
                    if (i + 1 == legacy)
                    {
                        ReleaseUnplaced();
                        IndexOccupants();
                    }
                }
                store = source;
            }
            catch
            {
                // A malformed replay must also roll back paid placements in this scene.
                while (history.Count > 0) history.Pop().revert();
                undoFloor = 0;
                foreach (var item in items)
                {
                    if (item.habitat && !item.pen.Template && !item.Installed)
                    {
                        ApplyPose(item, item.home, 0);
                        item.SetInstalled(true);
                    }
                    if (ShopBuilding(item)) item.SetInstalled(true);
                    if (!item.IsDecoration) continue;
                    item.SetInstalled(false);
                    if (Application.isPlaying) UnityEngine.Object.Destroy(item.root.gameObject);
                    else UnityEngine.Object.DestroyImmediate(item.root.gameObject);
                }
                items.RemoveAll(i => !i.root || i.IsDecoration);
                throw;
            }
            finally
            {
                if (oldTransport != null)
                {
                    oldTransport.SetInstalled(false);
                    items.Remove(oldTransport);
                }
                replaying = false;
                Refresh();
            }
        }

        public ZooPlacement(ZooMap map)
        {
            this.map = map;
            layout = map.GetComponent<ZooLayout>();
            tiles = map.GetSurfaceTiles().ToDictionary(t => t.coordinate);
            IndexAreas();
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
                MeasureBuilding(item);
                items.Add(item);
            }
            foreach (var h in map.GetHabitats())
                if (h.initiallyUnlocked && h.gates.Count > 0) AddHabitat(h);
            foreach (var item in items)
                if (item.facility) item.initialCells.UnionWith(Footprint(item, item.home, item.rotation));
            foreach (Transform group in layout.decorations)
            {
                if (group.name == "Fountain") continue;
                foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>())
                {
                    var b = renderer.bounds;
                    if (b.size.x > 10 || b.size.z > 10) continue;
                    var anchor = renderer.name.StartsWith("Plant_", StringComparison.Ordinal)
                        ? renderer.transform.position : b.center;
                    decorations.Add((renderer, CellAt(anchor), anchor,
                        Mathf.Max(b.extents.x,b.extents.z) + .13f));
                }
            }
            // The far bank and the north forest touch groves in the reserved
            // expansion. Only prune individual crowns at the edge of the walk.
            if (layout.expansion)
                foreach (var r in layout.expansion.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.name.StartsWith("tree_", StringComparison.Ordinal)) continue;
                    var box = r.bounds;
                    decorations.Add((r, CellAt(box.center), box.center,
                        Mathf.Max(box.extents.x, box.extents.z)*.86f));
                }
            IndexOccupants();
        }

        void AddHabitat(HabitatRegion h)
        {
            var item = new Item(h);
            if (item.pen.Template)
            {
                var template = items.First(i => i.habitat == item.pen.Template);
                item.footprint.AddRange(template.footprint);
                item.pasture = template.pasture;
                item.SetInstalled(false);
                items.Add(item);
                return;
            }
            var fences = map.GetComponentInChildren<GeneratedMapFences>();
            var origin = CellAt(item.home);
            foreach (var tile in h.GetTiles())
            {
                item.initialCells.Add(tile.coordinate);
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
                        if (delta.x * delta.x + delta.z * delta.z >= .001f) continue;
                        item.rails.Add(rail);
                        item.railHomes.Add(new Pose(rail.position, rail.rotation));
                    }
                }
            }
            items.Add(item);
        }

        // Positive Unity yaw turns clockwise on the XZ plane. Rotate the original
        // axial coordinates so replaying or undoing a move never rounds a world point.
        static Cell TurnCell(Cell offset, int turns)
        {
            for (int i = 0; i < turns; i++) offset = new Cell(offset.x + offset.y, -offset.x);
            return offset;
        }

        static int TurnCount(Item item, Quaternion rotation) =>
            Mathf.RoundToInt((rotation * Quaternion.Inverse(item.rotation)).eulerAngles.y / 60f) % 6;

        HabitatGate GateAt(Item item, int index, Cell dest, int turns)
        {
            var gate = item.originalGates[index];
            gate.coordinate = dest + TurnCell(gate.coordinate - CellAt(item.home), turns);
            gate.edge = (gate.edge + 6 - turns) % 6;
            return gate;
        }

        void ReleaseFootprint(Item item)
        {
            var origin = CellAt(item.Position);
            foreach (var offset in item.footprint)
            {
                var tile = tiles[origin + TurnCell(offset, item.turns)];
                if (tile.habitat != item.habitat) continue;
                tile.habitat = null;
                tile.kind = MapTileKind.Decoration;
                tile.GetComponentInChildren<MeshRenderer>(true).sharedMaterial = layout.meadow;
            }
        }

        HashSet<Cell> Footprint(Item item, Vector3 position, Quaternion rotation, bool sideOffice = false)
        {
            var origin = CellAt(position);
            var result = new HashSet<Cell>();
            if (item.habitat)
            {
                int turns = TurnCount(item, rotation);
                foreach (var offset in item.footprint) result.Add(origin + TurnCell(offset, turns));
            }
            else
            {
                result.Add(origin);
                foreach (var offset in item.offsets) result.Add(CellAt(position + rotation * offset));
                // A roof overhang or rotated facade may cover part of its own driveway.
                var door = Access(item, position, rotation, sideOffice);
                if (door != origin) result.Remove(door);
            }
            return result;
        }

        void IndexOccupants()
        {
            occupants.Clear();
            foreach (var item in items)
            {
                if (!item.Installed) continue;
                foreach (var cell in Footprint(item, item.Position, item.root.rotation, item.sideOffice))
                    occupants[cell] = item;
            }
        }

        public Problem CheckGround(Cell cell, Item moving = null) => CheckGround(cell, moving, false);

        Problem CheckGround(Cell cell, Item moving, bool approach)
        {
            if (!tiles.TryGetValue(cell, out var tile) || tile.level != 0) return Problem.Outside;
            Vector3 p = map.CellPosition(cell);
            if (store != null && store.Data.NeedsLand &&
                (moving == null || !moving.habitat || !store.Data.IsLandPurchased(moving.habitat))) return Problem.Locked;
            if (p.z <= -22 && Mathf.Abs(p.x) < 5.6f && (HasAuthoredRoads || cell != EntryCell)) return Problem.Fixed;
            if (!HasAuthoredRoads && moving != null && !approach && cell == EntryCell && !IsRoad(cell)) return Problem.Fixed;
            if (tile.habitat && store != null && !store.Data.IsOpen(tile.habitat)) return Problem.Locked;
            if (tile.kind == MapTileKind.Reserved || (store == null && !replaying && tile.habitat &&
                !tile.habitat.initiallyUnlocked)) return Problem.Locked;
            if (occupants.TryGetValue(cell, out var other) && other != moving) return Problem.Occupied;
            if (IsRoad(cell)) return Problem.Road;
            return Problem.None;
        }

        // A kiosk stands beside its road centre. A new branch can run through
        // its counter without touching its cell. Check the actual new segments,
        // including the curved original road's off-centre attachment.
        bool PavesOverKiosk(Cell cell)
        {
            // The roster is a snapshot of today's shops, not of the shops at
            // each historical edit. Apply these constraints to live edits only.
            if (replaying || store == null || InstalledKiosks.Count == 0 && InstalledBins.Count == 0) return false;
            var start = Centre(cell);
            foreach (var direction in HexGrid.Directions)
            {
                var neighbour = cell + direction;
                if (IsAdded(neighbour) && PavesOverKiosk(start, Centre(neighbour))) return true;
            }
            return TryTrailAnchor(cell, out var anchor) && PavesOverKiosk(start, anchor);
        }

        bool PavesOverKiosk(Vector3 start, Vector3 end)
        {
            if (replaying || store == null || InstalledKiosks.Count == 0 && InstalledBins.Count == 0) return false;
            var span = end - start;
            span.y = 0;
            float length = Mathf.Max(.0001f, span.sqrMagnitude);
            foreach (var bin in InstalledBins)
            {
                var offset = bin - start;
                offset.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(span, offset) / length);
                if ((offset - span*t).sqrMagnitude < ZooWalkways.BinGap * ZooWalkways.BinGap) return true;
            }
            if (InstalledKiosks.Count == 0) return false;
            kioskRoads ??= new ZooWalkways(map, this);
            foreach (var kiosk in store.Data.visits.kiosks)
            {
                var offset = kioskRoads.KioskPosition(kiosk.cell) - start;
                offset.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(span, offset) / length);
                if ((offset - span*t).sqrMagnitude < ZooWalkways.CounterGap * ZooWalkways.CounterGap) return true;
            }
            return false;
        }

        public Problem CheckRoad(Cell cell, bool erase, ZooPathStyle style = ZooPathStyle.Sandstone)
        {
            if (erase)
            {
                if (!added.Contains(cell) || SupportsService(cell)) return Problem.Fixed;
                if (!HasAuthoredRoads && cell == EntryCell && added.Count > 1) return Problem.Disconnected;
                if (items.Any(i => i.Installed && !i.IsDecoration && (HasAuthoredRoads || i.facility) &&
                    DoorCell(i) == cell)) return Problem.Disconnected;
                var remaining = new HashSet<Cell>(originalRoads);
                remaining.UnionWith(added);
                remaining.Remove(cell);
                if (remaining.Count > 0 && !HexGrid.IsConnected(remaining)) return Problem.Disconnected;
                if (!replaying && (circuits.Any(p => PenAccess(p) == cell) || !PublicAfterErase(cell)))
                    return Problem.Restricted;
                return Problem.None;
            }
            var problem = CheckGround(cell);
            if (problem != Problem.None) return problem;
            if (PavesOverKiosk(cell)) return Problem.Occupied;
            if (!HasAuthoredRoads && added.Count == 0) return cell == EntryCell ? Problem.None : Problem.Disconnected;
            return HexGrid.Directions.Any(d => AccessAllowed(cell + d, style == ZooPathStyle.Staff))
                ? Problem.None : Problem.Disconnected;
        }

        // Fixed neighbour order keeps the shortest connection identical during preview and placement.
        public Problem PlanRoad(Cell target, List<Cell> route, ZooPathStyle style = ZooPathStyle.Sandstone)
        {
            route.Clear();
            var issue = CheckRoad(target, false, style);
            if (issue == Problem.None) { route.Add(target); return issue; }
            if (issue != Problem.Disconnected) return issue;
            var queue = new Queue<Cell>();
            var parent = new Dictionary<Cell, Cell> { [target] = target };
            queue.Enqueue(target);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                var status = CheckRoad(cell, false, style);
                if (status == Problem.None)
                {
                    for (;; cell = parent[cell])
                    {
                        route.Add(cell);
                        if (cell == target) return Problem.None;
                    }
                }
                if (status != Problem.Disconnected) continue;
                foreach (var d in HexGrid.Directions)
                {
                    var next = cell + d;
                    if (parent.ContainsKey(next) || CheckGround(next) != Problem.None) continue;
                    parent[next] = cell;
                    queue.Enqueue(next);
                }
            }
            return Problem.Disconnected;
        }

        public Problem LayRoute(Cell target)
        {
            var path = new List<Cell>();
            var issue = PlanRoad(target, path);
            if (issue != Problem.None) return issue;
            if (path.Count == 1) return Road(target, false);
            var cells = path.ToArray();
            if (store != null && !store.SaveRoads(cells, false)) return Problem.Storage;
            foreach (var c in cells) SetRoad(c, true);
            RememberRoads(cells);
            Refresh();
            return Problem.None;
        }

        void RememberRoads(Cell[] cells) =>
            history.Push((() => { foreach (var c in cells) SetRoad(c, false); }, cells, null));

        public Problem Road(Cell cell, bool erase)
        {
            var result = CheckRoad(cell, erase);
            if (result != Problem.None) return result;
            if (store != null && !store.SaveEdit(new ZooEdit { q = cell.x, r = cell.y, erase = erase }, false))
                return Problem.Storage;
            var previous = Surface(cell);
            SetRoad(cell, !erase);
            history.Push((() => SetRoad(cell, erase, previous), erase ? Array.Empty<Cell>() : new[] { cell },
                () => erase && PavesOverKiosk(cell)));
            Refresh();
            return Problem.None;
        }

        void SetRoad(Cell cell, bool add, ZooPathStyle style = ZooPathStyle.Sandstone)
        {
            if (add && style != ZooPathStyle.Sandstone) finishes[cell] = style;
            else finishes.Remove(cell);
            if (add) added.Add(cell);
            else added.Remove(cell);
            tiles[cell].kind = add ? MapTileKind.Path : MapTileKind.Decoration;
        }

        Cell Access(Item item, Vector3 position, Quaternion rotation, bool sideOffice = false)
        {
            if (item.IsDecoration) return CellAt(position);
            if (item.habitat)
            {
                var gate = GateAt(item, 0, CellAt(position), TurnCount(item, rotation));
                return map.NeighbourAcrossEdge(gate.coordinate, gate.edge);
            }
            return CellAt(position + rotation * DoorOffset(item, position, rotation, sideOffice));
        }

        Vector3 DoorOffset(Item item, Vector3 position, Quaternion rotation, bool sideOffice = false)
        {
            bool home = position == item.home && Quaternion.Angle(rotation, item.rotation) < .01f;
            // The old plaza anchor is beside the flag, almost perpendicular to the
            // stairs. Reserve the hex in front of the actual scaled model instead.
            if (item.Office && !sideOffice && !(home && HasAuthoredRoads))
            {
                var steps = item.facility.threshold;
                return item.root.InverseTransformPoint(steps.position + steps.forward * (map.hexRadius * .6f));
            }
            if (home) return item.door;
            // Keep short entrances (notably the shelter) outside the occupied hex when snapping.
            if (CellAt(position + rotation * item.door) == CellAt(position))
                return item.door.normalized * (map.hexRadius * 1.73f);
            return item.door;
        }

        // The reserved road hex can be several metres from the visible door.
        // Preview, final paving and navigation all sample this same centreline.
        internal readonly struct EntranceWalk
        {
            public const int Steps = 10;
            public readonly Vector3 door, road, outward;
            readonly Vector3 first, last;

            public EntranceWalk(Vector3 door, Vector3 facing, Vector3 road)
            {
                road.y = door.y;
                this.door = door;
                this.road = road;
                outward = facing;
                var span = road - door;
                // Circular-arc Bézier handles keep the inside curb smooth on a side entrance.
                // Cap the sweep if an authored path starts behind the stairs.
                float cosine = Mathf.Max(-.25f, Vector3.Dot(facing, span.normalized));
                var handle = facing * (2 * span.magnitude / (3 * (1 + cosine)));
                first = door + handle;
                last = road + Vector3.Reflect(handle, span.normalized);
            }

            public Vector3 Point(int step)
            {
                float t = step / (float)Steps, s = 1 - t;
                return s*s*s*door + 3*s*s*t*first + 3*s*t*t*last + t*t*t*road;
            }
        }

        internal EntranceWalk Entrance(Item item, Cell access, Vector3 position, Quaternion rotation)
        {
            bool original = HasAuthoredRoads && position == item.home && Quaternion.Angle(rotation, item.rotation) < .01f;
            var road = original ? position + rotation * item.door : RoadPoint(access);
            var threshold = item.facility.threshold;
            if (!threshold)
            {
                var door = position + rotation * DoorOffset(item, position, rotation);
                road.y = door.y;
                return new EntranceWalk(door, (road - door).normalized, road);
            }
            // Use the live model scale, including upgraded shared offices, even on a rotated preview.
            var turn = rotation * Quaternion.Inverse(item.root.rotation);
            return new EntranceWalk(position + turn * (threshold.position - item.Position), turn * threshold.forward, road);
        }

        public bool SuggestLand(Item item, Vector3 focus, out Cell cell, int turns = 0)
        {
            cell = default;
            if (item == null || !item.habitat || !items.Contains(item)) return false;
            // The authored pivot is the gate hex. Centre the entire footprint
            // near the camera, checking the loop and entrance before suggesting it.
            var desired = focus - Quaternion.AngleAxis(60 * turns, Vector3.up) * item.rotation * item.pen.Centre;
            foreach (var tile in tiles.Values.Where(t => t.level == 0 && t.kind != MapTileKind.Reserved)
                .OrderBy(t => (Centre(t.coordinate) - desired).sqrMagnitude))
            {
                if (!Preview(item, tile.coordinate, turns).valid) continue;
                cell = tile.coordinate;
                return true;
            }
            return false;
        }

        public Plan Preview(Item item, Cell target, int turns)
        {
            if (item == null || !items.Contains(item))
                return new Plan { problem = Problem.Fixed };
            int count = item.CanRotate ? ((turns % 6) + 6) % 6 : 0;
            bool sideOffice = replaying && replaySideOffice;
            // The authored office sits off-centre on the old plaza. Keep that
            // precise pose only when its original path is actually present.
            bool original = target == CellAt(item.home) && (!item.Office || sideOffice || HasAuthoredRoads && count == 0);
            var plan = new Plan
            {
                item = item,
                position = original ? item.home : Centre(target),
                rotation = Quaternion.AngleAxis(60 * count, Vector3.up) * item.rotation,
                turns = count
            };
            plan.cells.UnionWith(Footprint(item, plan.position, plan.rotation, sideOffice));
            plan.access = Access(item, plan.position, plan.rotation, sideOffice);
            if (item.habitat && store != null && !(item.Installed ? store.Data.IsOpen(item.habitat)
                : store.Data.IsLandPurchased(item.habitat)))
            {
                plan.problem = Problem.Locked;
                return plan;
            }
            if (item.Installed && plan.position == item.Position && count == item.turns)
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
            if (BlocksTour(plan) || BlocksKiosk(item, plan.position, plan.rotation, plan.cells, sideOffice) || BlocksDecoration(plan))
            {
                plan.problem = Problem.Occupied;
                return plan;
            }
            if (item.IsDecoration) return plan;
            if (plan.cells.Contains(plan.access) && !IsRoad(plan.access))
            {
                plan.problem = Problem.Occupied;
                return plan;
            }
            if (!UsePrivateRoad(item) && IsStaffPath(plan.access)) plan.problem = Problem.Restricted;
            else if (!Connect(plan)) plan.problem = Problem.Disconnected;
            return plan;
        }

        // A roof, cart, long flower bed or curve in the paving can reach
        // across a hex edge. Check their horizontal projection as well.
        static Bounds Projected(Bounds bounds, Item item, Vector3 position, Quaternion rotation)
        {
            var turn = rotation * Quaternion.Inverse(item.rotation);
            var centre = position + turn * (bounds.center - item.home);
            var right = turn * Vector3.right * bounds.size.x;
            var forward = turn * Vector3.forward * bounds.size.z;
            centre.y = 0;
            return new Bounds(centre, new Vector3(Mathf.Abs(right.x) + Mathf.Abs(forward.x) + .1f, 1,
                Mathf.Abs(right.z) + Mathf.Abs(forward.z) + .1f));
        }

        bool BlocksDecoration(Plan plan)
        {
            var item = plan.item;
            if (!item.facility) return false;
            foreach (var other in items)
            {
                if (other == item || !other.Installed || !other.facility || !item.IsDecoration && !other.IsDecoration)
                    continue;
                foreach (var box in item.boxes)
                {
                    var proposal = Projected(box, item, plan.position, plan.rotation);
                    foreach (var obstacle in other.boxes)
                        if (proposal.Intersects(Projected(obstacle, other, other.Position, other.root.rotation))) return true;
                }
            }
            if (!item.IsDecoration) return false;
            var footprint = Projected(item.boxes[0], item, plan.position, plan.rotation);
            foreach (var entry in decorations)
            {
                var point = entry.centre;
                point.y = 0;
                if (plan.cells.Contains(entry.cell) || footprint.SqrDistance(point) < entry.radius * entry.radius)
                    return true;
            }
            // Replay already checks occupied path hexes. The rendered graph is
            // created after replay, once the full set of extensions is known.
            if (replaying) return false;
            kioskRoads ??= new ZooWalkways(map, this);
            foreach (var offset in item.offsets)
                if (kioskRoads.NearTrail(plan.position + plan.rotation * offset, 1.55f)) return true;
            return false;
        }

        public bool CanHostKiosk(Cell cell, ZooWalkways roads, ZooKiosk moving = null)
        {
            if (roads == null || !roads.Uses(this) || !roads.CanBuild(cell) || !IsRoad(cell) || occupants.ContainsKey(cell)) return false;
            if (moving != null && (moving.cell == cell || store == null || !store.Data.visits.kiosks.Contains(moving))) return false;
            var site = roads.KioskPosition(cell);
            if (OnCircuit(site, .85f)) return false;
            if (InstalledBins != null)
                foreach (var bin in InstalledBins)
                    if ((bin - site).sqrMagnitude < ZooWalkways.BinToStand * ZooWalkways.BinToStand) return false;
            foreach (var item in items)
                if (item.Installed && item.facility &&
                    (DoorCell(item) == cell || NearBuilding(site, item, item.Position, item.root.rotation))) return false;
            if (store != null)
                foreach (var kiosk in store.Data.visits.kiosks)
                    if (kiosk != moving && (kiosk.cell == cell || (roads.KioskPosition(kiosk.cell) - site).sqrMagnitude < 5)) return false;
            return true;
        }

        // The counter sits off centre within its path hex. Test world-space roof and
        // cart clearance as well as tile ownership, including a move back via Undo.
        static bool NearBuilding(Vector3 site, Item item, Vector3 position, Quaternion rotation)
        {
            var point = item.home + item.rotation * (Quaternion.Inverse(rotation) * (site - position));
            foreach (var box in item.boxes)
            {
                point.y = box.center.y;
                if (box.SqrDistance(point) < ZooWalkways.KioskClearance * ZooWalkways.KioskClearance) return true;
            }
            return false;
        }

        ZooWalkways kioskRoads;
        internal void RegisterWalkways(ZooWalkways roads) => kioskRoads = roads;

        bool BlocksKiosk(Item item, Vector3 position, Quaternion rotation, HashSet<Cell> cells = null, bool sideOffice = false)
        {
            if (store == null || InstalledKiosks.Count == 0 && InstalledBins.Count == 0) return false;
            cells ??= Footprint(item, position, rotation, sideOffice);
            var access = Access(item, position, rotation, sideOffice);
            if (!replaying)
                foreach (var bin in InstalledBins)
                    if (cells.Contains(CellAt(bin)) || (item.habitat
                        ? item.pen.Circuit.Overlaps(Quaternion.Inverse(rotation) * (bin - position), .55f)
                        : NearBuilding(bin, item, position, rotation))) return true;
            foreach (var kiosk in store.Data.visits.kiosks)
            {
                if (cells.Contains(kiosk.cell) || access == kiosk.cell) return true;
                // During a batch of edits the guest graph is only rebuilt on exit.
                kioskRoads ??= new ZooWalkways(map, this);
                var site = kioskRoads.KioskPosition(kiosk.cell);
                // A paid counter may have been installed after the last move.
                // Undo must keep its shoulder clear of the restored viewing loop.
                if (item.habitat)
                {
                    if (item.pen.Circuit.Overlaps(Quaternion.Inverse(rotation) * (site - position), .85f)) return true;
                }
                else if (NearBuilding(site, item, position, rotation)) return true;
            }
            if (item.facility && !item.IsDecoration)
            {
                var walk = Entrance(item, access, position, rotation);
                var prev = walk.door;
                for (int i = 1; i <= EntranceWalk.Steps; i++)
                {
                    var next = walk.Point(i);
                    if (PavesOverKiosk(prev, next)) return true;
                    prev = next;
                }
            }
            return false;
        }

        // The loop belongs to the habitat. It can cross a connecting spur but
        // buildings and adjacent exhibits must leave its through lane clear.
        bool BlocksTour(Plan plan)
        {
            if (plan.item.facility)
                return plan.item.offsets.Any(d => OnCircuit(plan.position + plan.rotation*d, .65f));
            var moving = plan.item.pen;
            // Existing edit logs precede circuit placement checks and are
            // validated against the map occupancy at each step of replay.
            if (replaying || store == null) return false;
            // Preview has already required a clear hex between fences. Two
            // exhibits may now share its paving, with seats cleared on commit.
            foreach (var point in moving.Circuit.Points)
            {
                var world = plan.position + plan.rotation*point;
                if (!tiles.TryGetValue(CellAt(world), out var tile) || tile.level != 0) return true;
                var local = map.transform.InverseTransformPoint(world);
                if (local.z < -21 && Mathf.Abs(local.x) < 7) return true;
                if (tile.kind == MapTileKind.Reserved && plan.position != plan.item.home) return true;
            }
            if (store != null)
                foreach (var shop in store.Data.visits.kiosks)
                    if (moving.Circuit.Overlaps(Quaternion.Inverse(plan.rotation) * (Centre(shop.cell) - plan.position), 2f))
                        return true;
            foreach (var other in items)
            {
                if (!other.Installed || !other.facility) continue;
                foreach (var offset in other.offsets)
                {
                    var p = other.root.TransformPoint(offset) - plan.position;
                    if (moving.Circuit.Overlaps(Quaternion.Inverse(plan.rotation)*p,.65f)) return true;
                }
            }
            return false;
        }

        // Find a shortest walkable spur. The proposed paving is shown before the move is committed.
        // On a tie, leave the front steps straight ahead or across a 60° turn
        // before considering a backtrack past the flag. Keep the original BFS
        // order everywhere else, including replays of older office edits.
        static readonly int[] FrontOrder = { 0, 1, 5, 2, 4, 3 };

        bool Connect(Plan plan)
        {
            // Building edits store their pose, not the route. Keep the BFS
            // deterministic for replay and reject a conflicting result rather
            // than silently computing a different path when the shop list changes.
            if (IsRoad(plan.access)) return AccessAllowed(plan.access, UsePrivateRoad(plan.item));
            if (CheckGround(plan.access, plan.item, true) != Problem.None) return false;
            var queue = new Queue<Cell>();
            var parents = new Dictionary<Cell, Cell> { [plan.access] = plan.access };
            int front = plan.item.Office && !(replaying && replaySideOffice)
                ? Array.IndexOf(HexGrid.Directions, plan.access - CellAt(plan.position)) : -1;
            queue.Enqueue(plan.access);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (!HasAuthoredRoads && added.Count == 0 && current == EntryCell)
                {
                    for (var c = current; ; c = parents[c])
                    {
                        plan.connection.Add(c);
                        if (c == plan.access) return !plan.connection.Any(PavesOverKiosk);
                    }
                }
                for (int i = 0; i < HexGrid.Directions.Length; i++)
                {
                    int direction = front >= 0 && current == plan.access ? (front + FrontOrder[i]) % 6 : i;
                    var next = current + HexGrid.Directions[direction];
                    if (parents.ContainsKey(next) || plan.cells.Contains(next)) continue;
                    if (AccessAllowed(next, UsePrivateRoad(plan.item)))
                    {
                        for (var c = current; ; c = parents[c])
                        {
                            plan.connection.Add(c);
                            if (c == plan.access) break;
                        }
                        return !plan.connection.Any(PavesOverKiosk);
                    }
                    if (CheckGround(next, plan.item, true) != Problem.None) continue;
                    parents.Add(next, current);
                    queue.Enqueue(next);
                }
            }
            return false;
        }

        public Problem Install(Item item, Cell target, int turns)
        {
            if (item == null || !items.Contains(item) || item.Installed || !item.habitat && !item.IsDecoration && !ShopBuilding(item))
                return Problem.Fixed;
            if (!replaying)
            {
                if (store == null) return Problem.Locked;
                bool purchased = item.habitat ? store.Data.IsLandPurchased(item.habitat) && !store.Data.IsOpen(item.habitat)
                    : item.IsDecoration ? store.Data.decorations.Exists(d => d.id == Key(item) && !d.installed)
                    : store.Data.IsPurchased(item.facility.kind);
                if (!purchased) return Problem.Locked;
            }
            return Commit(item, target, turns, true);
        }

        public Problem StoreDecoration(Item item)
        {
            if(item==null || !item.IsDecoration || !item.Installed || !items.Contains(item)) return Problem.Fixed;
            if(!replaying && (store==null || !store.StoreDecoration(Key(item)))) return Problem.Storage;
            item.SetInstalled(false);
            history.Push((()=>item.SetInstalled(true),Array.Empty<Cell>(),null));
            undoFloor=history.Count;
            Refresh();
            return Problem.None;
        }

        public Problem Move(Item item, Cell target, int turns)
        {
            if (item == null || !item.Installed) return Problem.Fixed;
            return Commit(item, target, turns, false);
        }

        Problem Commit(Item item, Cell target, int turns, bool install)
        {
            if (!replaying && store != null && !item.IsDecoration &&
                (install && (store.Data.HasWork || item.habitat && !store.HabitatRoom) ||
                store.Data.work.Active && store.Data.work.target == Key(item) ||
                store.Data.renovationHabitat == Key(item))) return Problem.Locked;
            var proposal = Preview(item, target, turns);
            if (!proposal.valid) return proposal.problem;
            if (store != null)
            {
                var edit = new ZooEdit { objectId = Key(item), q = target.x, r = target.y, turns = proposal.turns,
                    install = install, frontSteps = item.Office,
                    pathStyle = item.PrivateAccess ? ZooPathStyle.Staff : ZooPathStyle.Sandstone };
                bool saved = !install ? store.SaveEdit(edit, false) : item.habitat ?
                    store.InstallLand(item.habitat, edit) : item.IsDecoration ?
                    store.InstallDecoration(edit.objectId, edit) : store.InstallBuilding(item.facility.kind, edit);
                if (!saved) return Problem.Storage;
            }
            var oldPosition = item.Position;
            var oldRotation = item.root.rotation;
            int previous = item.turns;
            bool previousSide = item.sideOffice;
            ApplyPose(item, proposal.position, proposal.turns, sideOffice: replaying && replaySideOffice);
            bool staffSpur = item.PrivateAccess && (!replaying || replayStaffApproach);
            foreach (var c in proposal.connection)
                SetRoad(c, true, staffSpur && c != EntryCell ? ZooPathStyle.Staff : ZooPathStyle.Sandstone);
            if (install)
            {
                item.SetInstalled(true);
                if (item.habitat) circuits.Add(item.pen);
            }
            history.Push((() =>
            {
                foreach (var c in proposal.connection) SetRoad(c, false);
                // Installation can only be unwound during a failed replay.
                // Its original plot may now support another purchased pen.
                if (install && item.habitat) circuits.Remove(item.pen);
                ApplyPose(item, oldPosition, previous, install, previousSide);
                if (install) item.SetInstalled(false);
            }, proposal.connection.ToArray(), () => BlocksKiosk(item, oldPosition, oldRotation, sideOffice: previousSide)));
            // Later moves can be undone, but never revoke a paid installation or its access.
            if (install) undoFloor = history.Count;
            Refresh();
            return Problem.None;
        }

        void ApplyPose(Item item, Vector3 position, int turns, bool detach = false, bool sideOffice = false)
        {
            item.sideOffice = sideOffice;
            var rotation = Quaternion.AngleAxis(60 * turns, Vector3.up) * item.rotation;
            if (item.habitat)
            {
                var dest = CellAt(position);
                if (item.Installed) ReleaseFootprint(item);
                if (!detach)
                {
                    foreach (var offset in item.footprint)
                    {
                        var tile = tiles[dest + TurnCell(offset, turns)];
                        tile.habitat = item.habitat;
                        tile.kind = MapTileKind.Habitat;
                        tile.GetComponentInChildren<MeshRenderer>(true).sharedMaterial = item.pasture;
                    }
                }
                for (int i = 0; i < item.habitat.gates.Count; ++i)
                    item.habitat.gates[i] = GateAt(item, i, dest, turns);
                var turn = Quaternion.AngleAxis(60 * turns, Vector3.up);
                for (int i = 0; i < item.rails.Count; ++i)
                {
                    var home = item.railHomes[i];
                    item.rails[i].SetPositionAndRotation(position + turn * (home.position - item.home), turn * home.rotation);
                }
            }
            item.turns = turns;
            item.root.SetPositionAndRotation(position, rotation);
            if (item.facility && !item.IsDecoration)
                item.facility.accessPoint.position = position + rotation * DoorOffset(item, position, rotation, sideOffice);
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            if (store != null)
            {
                var cells = history.Peek().paving;
                bool batch = cells.Length > 1 && string.IsNullOrEmpty(store.Data.edits.Last().objectId);
                if (batch ? !store.SaveRoads(cells, true) : !store.SaveEdit(store.Data.edits.Last(), true)) return false;
            }
            history.Pop().revert();
            Refresh();
            return true;
        }

        public void SetExhibits(ZooHerd herd)
        {
            circuits.Clear();
            circuits.AddRange(herd.Pens.Where(herd.IsOpen));
            Refresh();
        }

        internal bool OnCircuit(Vector3 world, float radius)
        {
            foreach (var pen in circuits)
                if (pen.Circuit.Overlaps(pen.Region.transform.InverseTransformPoint(world), radius)) return true;
            return false;
        }

        // A hover may pass through a tree or lamp that is hidden on commit.
        // Suppress only its drawing, preserving selection, colliders and undo.
        internal void ClearMask()
        {
            foreach (var renderer in masked)
                if (renderer) renderer.forceRenderingOff = false;
            masked.Clear();
        }

        // A tree crown can overhang a bend even if its trunk is one tile away.
        // Use the same clearance for the preview, commit, erase and undo.
        bool OverPaving(Cell cell, Vector3 centre, float radius, HashSet<Cell> preview = null)
        {
            bool Paved(Cell c) => added.Contains(c) || preview != null && preview.Contains(c);
            if (Paved(cell)) return true;
            if (HasAuthoredRoads || added.Count == 0 && preview == null) return false;
            float clearance = radius + 1.55f;
            float limit = clearance * clearance;
            for (int i = 0; i < 6; ++i)
            {
                var a = cell + HexGrid.Directions[i];
                if (!Paved(a)) continue;
                var from = Centre(a);
                var delta = centre - from;
                delta.y = 0;
                if (delta.sqrMagnitude < limit) return true;
                var b = cell + HexGrid.Directions[(i+1)%6];
                if (!Paved(b)) continue;
                var span = Centre(b) - from;
                float t = Mathf.Clamp01(Vector3.Dot(delta, span) / span.sqrMagnitude);
                if ((delta - t*span).sqrMagnitude < limit) return true;
            }
            return false;
        }

        internal void MaskRoute(HashSet<Cell> preview)
        {
            foreach (var entry in decorations)
            {
                if (!entry.renderer.gameObject.activeInHierarchy || entry.renderer.forceRenderingOff ||
                    !OverPaving(entry.cell, entry.centre, entry.radius, preview)) continue;
                entry.renderer.forceRenderingOff = true;
                masked.Add(entry.renderer);
            }
        }

        internal void MaskPaving(Cell cell)
        {
            foreach (var entry in decorations)
            {
                if (cell != entry.cell || !entry.renderer.gameObject.activeInHierarchy || entry.renderer.forceRenderingOff) continue;
                entry.renderer.forceRenderingOff = true;
                masked.Add(entry.renderer);
            }
        }

        internal void MaskLand(Plan plan)
        {
            var inverse = Quaternion.Inverse(plan.rotation);
            foreach (var entry in decorations)
            {
                if (!entry.renderer.gameObject.activeInHierarchy || entry.renderer.forceRenderingOff) continue;
                if (!plan.cells.Contains(entry.cell) &&
                    !plan.item.pen.Circuit.Overlaps(inverse * (entry.centre - plan.position), entry.radius)) continue;
                entry.renderer.forceRenderingOff = true;
                masked.Add(entry.renderer);
            }
        }

        void Refresh()
        {
            ClearMask();
            IndexOccupants();
            kioskRoads = null;
            if (replaying) return;
            RefreshDistricts();
            foreach (var (renderer, cell, centre, radius) in decorations)
            {
                var obj = renderer.gameObject;
                bool busy = OverPaving(cell, centre, radius) || OnCircuit(centre, radius) ||
                    (occupants.TryGetValue(cell, out var owner) && (owner.habitat || !owner.initialCells.Contains(cell)));
                if (obj.activeSelf == busy) obj.SetActive(!busy);
            }
            Physics.SyncTransforms();
        }
    }
}
