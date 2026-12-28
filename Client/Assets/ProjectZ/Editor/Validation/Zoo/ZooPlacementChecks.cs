using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit.Editor
{
    // Work on an isolated prefab instance so validation never moves objects in the author's open scene.
    public static class ZooPlacementChecks
    {
        static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Zoo placement " + detail);
        }

        [MenuItem("Tools/Project Z/Map/Validate Zoo Placement")]
        public static void Run()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectZ/Maps/ZooMap_Main.prefab");
                var map = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<ZooMap>();
                Check(map);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        internal static void CheckOfficeFront(ZooPlacement model, ZooPlacement.Plan plan)
        {
            var office = plan.item;
            var steps = office.facility.threshold;
            var turn = plan.rotation * Quaternion.Inverse(office.root.rotation);
            var door = plan.position + turn * (steps.position - office.Position);
            var span = Vector3.ProjectOnPlane(model.Centre(plan.access) - door, Vector3.up);
            Require(span.magnitude < 2.35f && Vector3.Dot(span.normalized, turn * steps.forward) > .90f,
                "office must connect in front of the steps, clear of the flag, turn " + plan.turns);
        }

        static void Check(ZooMap map)
        {
            var model = new ZooPlacement(map);
            var layout = map.GetComponent<ZooLayout>();
            var tiles = map.GetSurfaceTiles();
            var cells = tiles.Where(t => t.level == 0 && t.kind == MapTileKind.Decoration)
                .OrderBy(t => t.transform.position.sqrMagnitude).Select(t => t.coordinate).ToArray();
            var original = tiles.ToDictionary(t => t.coordinate, t => (t.kind, t.habitat));
            var entry = layout.entrance.position;
            var pier = layout.harbor.Find("Pier").position;
            Require(model.Items.Count == 4 && model.Items.All(i => i.root != layout.entrance &&
                (!i.facility || i.facility.kind != MapFacilityKind.Transport)), "movable objects");
            Require(model.Road(model.CellAt(entry), false) == Problem.Fixed, "fixed entry");
            Require(model.Road(model.CellAt(pier), false) != Problem.None, "pier");
            Require(model.Road(new Cell(100, 100), false) == Problem.Outside, "sea");
            Require(tiles.Where(t => t.kind == MapTileKind.Reserved).All(t =>
                model.CheckGround(t.coordinate) == Problem.Locked), "reserved plots");
            Require(tiles.Where(t => t.habitat && !t.habitat.initiallyUnlocked).All(t =>
                model.CheckGround(t.coordinate) == Problem.Locked), "locked habitats");
            var first = cells.First(c => model.CheckRoad(c, false) == Problem.None &&
                HexGrid.Directions.Any(d => model.CheckRoad(c + d, false) == Problem.Disconnected));
            Require(model.Road(first, false) == Problem.None, "lay path");
            var second = HexGrid.Directions.Select(d => first + d).First(c =>
                model.CheckRoad(c, false) == Problem.None &&
                HexGrid.Directions.All(d => c + d == first || !model.IsRoad(c + d)));
            Require(model.Road(second, false) == Problem.None, "extend");
            Require(model.Road(first, true) == Problem.Disconnected, "protect link");
            Require(model.Road(second, true) == Problem.None, "erase end");
            model.Undo(); model.Undo(); model.Undo();
            Require(model.Roads.Count == 0 && !model.CanUndo, "undo road edits");
            int rotations = 0;
            foreach (var item in model.Items)
            {
                var pos = item.Position;
                var rot = item.root.rotation;
                var rails = map.GetComponentInChildren<GeneratedMapFences>().transform.Cast<Transform>()
                    .ToDictionary(t => t, t => t.position);
                var gate = item.habitat ? item.habitat.gates[0] : default;
                for (int turn = 0; turn < (item.CanRotate ? 6 : 1); turn++)
                {
                    var dest = cells.Where(c => c != model.CellAt(pos)).Select(c => model.Preview(item, c, turn))
                        .FirstOrDefault(plan => plan.valid && plan.connection.Count > 0);
                    Require(dest != null, "no destination " + item.root.name + " " + turn);
                    if (item.facility && item.facility.kind == MapFacilityKind.StaffOffice)
                        CheckOfficeFront(model, dest);
                    var target = model.CellAt(dest.position);
                    Require(model.Move(item, target, turn) == Problem.None, "move");
                    Require(model.ItemAt(target) == item && model.IsRoad(dest.access), "occupancy and door");
                    Require(model.Road(dest.access, true) != Problem.None, "protect access");
                    Require(HexGrid.IsConnected(tiles.Where(t => t.kind == MapTileKind.Path).Select(t => t.coordinate).ToHashSet()), "road network");
                    if (item.habitat)
                    {
                        var movedGate = item.habitat.gates[0];
                        Require(item.habitat.GetTiles().Count == 4 && movedGate.coordinate == target &&
                            movedGate.edge == (gate.edge + 6 - turn) % 6 &&
                            map.NeighbourAcrossEdge(movedGate.coordinate, movedGate.edge) == dest.access &&
                            dest.cells.SetEquals(item.habitat.GetTiles().Select(t => t.coordinate)), "rotated footprint and gate");
                        var rotation = Quaternion.AngleAxis(60 * turn, Vector3.up);
                        Require(rails.Count(pair => Vector3.Distance(pair.Key.position,
                            dest.position + rotation * (pair.Value - pos)) < .0001f) >= 13, "rotated fence count");
                    }
                    else
                    {
                        Require(Quaternion.Angle(item.root.rotation, Quaternion.AngleAxis(turn * 60, Vector3.up) * rot) < .1f, "rotation");
                        Require(model.CellAt(item.facility.accessPoint.position) == dest.access, "door alignment");
                        var threshold = item.facility.threshold;
                        Require(threshold && threshold.IsChildOf(item.root.Find("Model")), "door follows the visible model");
                        var graph = new ZooWalkways(map, model);
                        if (item.PrivateAccess)
                        {
                            Require(dest.connection.All(model.IsStaffPath), "new office or shelter spur is staff only");
                            Require(graph.Route(graph.Gate, threshold.position).Count == 0, "visitors cannot enter a staff door");
                            if (model.IsStaffPath(dest.access))
                                Require(!graph.CanBuild(dest.access), "no shop on a private spur");
                            graph = graph.Staff;
                        }
                        var route = graph.Route(graph.Gate, threshold.position);
                        Require(route.Count > 1 && Vector3.ProjectOnPlane(route.Last() - threshold.position, Vector3.up).magnitude < .02f,
                            "road ends at the rotated door " + item.root.name + " " + turn);
                        var approach = Vector3.ProjectOnPlane(route[^2] - threshold.position, Vector3.up).normalized;
                        Require(Vector3.Dot(approach, threshold.forward) > .90f, "approach door from outside");
                        rotations++;
                    }
                    Require(map.ValidateMap().Count == 0, "map after move");
                    model.Undo();
                    Require(item.Position == pos && Quaternion.Angle(rot, item.root.rotation) < .1f, "undo pose");
                    Require(rails.All(kv => kv.Key.position == kv.Value), "undo fences");
                    if (item.habitat) Require(item.habitat.gates[0].coordinate == gate.coordinate, "undo gate");
                    Require(tiles.All(t => original[t.coordinate] == (t.kind, t.habitat)), "undo tile state");
                }
            }
            Require(entry == layout.entrance.position && layout.harbor.Find("Pier").position == pier, "fixed objects");
            Debug.Log($"ZOO_PLACEMENT PASS: {rotations} building poses, habitat, access, paths, exclusions, undo");
        }
    }
}
