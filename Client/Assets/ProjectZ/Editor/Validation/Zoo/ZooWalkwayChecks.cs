using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit.Editor
{
    /// <summary>Run against a fresh preview instance of ZooMap_Main.</summary>
    public static class ZooWalkwayChecks
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Zoo walkways: " + message);
        }

        static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0, p.z);

        public static void Run(ZooMap map)
        {
            var placement = new ZooPlacement(map);
            var paths = new ZooWalkways(map, placement);
            var layout = map.GetComponent<ZooLayout>();
            var fountain = layout.decorations.Find("Fountain").position;
            Require(Flat(paths.Gate - layout.entrance.position).magnitude < .1f, "gate under arch");
            Require(!paths.CanBuild(placement.CellAt(paths.Gate)) && !paths.CanBuild(placement.CellAt(fountain)),
                "protect entrance and fountain");

            void RoundTrip(ZooWalkways graph, Vector3 destination, Vector3 stop, bool extension = false)
            {
                var route = graph.Route(graph.Gate, destination);
                Require(route.Count > 1 && Vector3.Distance(route[0], graph.Gate) < .1f, "start at arch");
                Require(Flat(route.Last() - stop).magnitude < .3f, "stop at " + stop);
                var back = graph.Route(route.Last(), graph.Gate);
                Require(back.Count > 1 && Vector3.Distance(back[0], route.Last()) < .1f &&
                    Vector3.Distance(back.Last(), graph.Gate) < .1f, "return to gate");
                foreach (var path in new[] { route, back })
                {
                    for (int i = 1; i < path.Count; i++)
                    {
                        var span = Flat(path[i] - path[i - 1]);
                        Require(span.sqrMagnitude > 0 && span.magnitude < (extension ? 7.5f : 2f), "paving continuity");
                        // Check the whole segment. An edge spanning opposite sides of
                        // the fountain would pass an endpoint-only clearance test.
                        var toPlaza = Flat(fountain - path[i - 1]);
                        float t = Mathf.Clamp01(Vector3.Dot(toPlaza, span) / span.sqrMagnitude);
                        Require((toPlaza - span * t).magnitude > 3.1f, "do not cut through fountain");
                    }
                }
            }

            foreach (var habitat in map.GetHabitats())
            {
                var pen = new ZooPen(habitat);
                RoundTrip(paths, habitat.transform.TransformPoint(pen.Centre), pen.Gate.position);
                var loop = pen.Circuit;
                Require(loop.Stops.Length == 4 && loop.Stops[0] == 0, "four viewing stops starting at the gate");
                var service = new System.Collections.Generic.List<Vector3>();
                pen.AppendKeeperEntry(service);
                Require(service.Count > 3 && !loop.Stops.Contains(pen.KeeperBayIndex * 8) &&
                    Flat(habitat.transform.InverseTransformPoint(service[^2]) - pen.KeeperDoor).magnitude < .01f &&
                    Flat(habitat.transform.InverseTransformPoint(service[^1]) - pen.KeeperLanding).magnitude < .01f &&
                    pen.Fits(pen.KeeperLanding, .30f) && !pen.InWater(pen.KeeperLanding, 0),
                    "service gate leads to a dry interior spot away from all public windows " + habitat.name);
                Require((service[^2]-service[^3]).magnitude < 1 && (service[^1]-service[^2]).magnitude < 1.5f,
                    "walk through the private threshold without teleporting");
                for (int i = 0; i < loop.Points.Length; i++)
                {
                    var a = loop.Points[i];
                    var b = loop.Points[(i+1)%loop.Points.Length];
                    Require((a-b).sqrMagnitude > .00001f && (a-b).sqrMagnitude < 1f, "continuous loop " + habitat.name);
                    Require(pen.Cells.All(c => Flat(a-c).magnitude > map.hexRadius + .88f),
                        "walk clear of the enclosure " + habitat.name);
                }
                for (int i = 0; i < loop.Stops.Length; i++)
                {
                    var a = loop.Points[loop.Stops[i]];
                    for (int j = 0; j < i; j++)
                        Require((a-loop.Points[loop.Stops[j]]).sqrMagnitude > 9, "separate viewing angles");
                }
            }
            Debug.Log("ZL_CIRCUITS PASS | closed paths, enclosure clearance and 12 viewing stations");
            foreach (var item in placement.Items.Where(i => i.facility))
            {
                var network = item.PrivateAccess ? paths.Staff : paths;
                RoundTrip(network, item.facility.accessPoint.position, item.facility.accessPoint.position);
                Require(item.facility.threshold, "missing threshold on " + item.root.name);
                if (item.PrivateAccess)
                    Require(paths.Route(paths.Gate, item.facility.threshold.position).Count == 0, "no visitor access to " + item.root.name);
                RoundTrip(network, item.facility.threshold.position, item.facility.threshold.position);
            }

            void CheckSite(ZooWalkways graph, Cell cell, bool extension)
            {
                var stop = graph.Spot(cell);
                var site = graph.KioskPosition(cell);
                Require(graph.CanBuild(cell) && placement.IsRoad(cell) && placement.CellAt(site) == cell,
                    "stand beside the selected road");
                var counter = Flat(stop - site);
                Require(counter.magnitude > 1.2f && counter.magnitude < 2 &&
                    Vector3.Dot(counter.normalized, graph.KioskRotation(cell) * Vector3.forward) > .99f,
                    "counter faces pedestrians");
                RoundTrip(graph, stop, stop, extension);
            }

            var sites = paths.Sites.ToHashSet();
            Require(sites.Count > 0, "buildable stands");
            foreach (var cell in sites) CheckSite(paths, cell, false);
            Require(sites.Any(c => paths.TryBinSpot(paths.Spot(c), -1, out var site) &&
                placement.IsPublicPath(placement.CellAt(site)) && Flat(site - paths.Spot(c)).magnitude > 1.7f),
                "a direct centreline tap resolves to a free shoulder");
            Require(!paths.TryBinSpot(paths.Gate + Vector3.back * 10, -1, out _), "no roadside bin at sea");

            // Find a legal extension with a free shoulder. Test the first suitable
            // cell and undo even when an assertion fails, keeping the fixture pristine.
            bool tested = false;
            var candidates = map.GetSurfaceTiles()
                .Where(t => t.kind == MapTileKind.Decoration && placement.CheckRoad(t.coordinate, false) == ZooPlacement.Problem.None)
                .Select(t => t.coordinate)
                .Where(c => Flat(placement.Centre(c) - fountain).magnitude > 10)
                .OrderBy(c => placement.Centre(c).sqrMagnitude);
            foreach (var cell in candidates)
            {
                Require(placement.Road(cell, false) == ZooPlacement.Problem.None, "extend road");
                try
                {
                    var extended = new ZooWalkways(map, placement);
                    if (!extended.CanBuild(cell)) continue;
                    CheckSite(extended, cell, true);
                    Require(Flat(extended.Spot(cell) - placement.Centre(cell)).magnitude < .1f, "added road stop");
                    var tile = new[] { cell };
                    if (placement.CheckPaint(tile, ZooPathStyle.Staff) != ZooPlacement.Problem.None) continue;
                    Require(placement.PaintPath(tile, ZooPathStyle.Staff) == ZooPlacement.Problem.None,
                        "turn a spur into a staff path");
                    var restricted = new ZooWalkways(map, placement);
                    var centre = placement.Centre(cell);
                    Require(!restricted.CanBuild(cell) && restricted.Route(restricted.Gate, centre).Count == 0,
                        "no visitor route or sales pitch on a staff-only spur");
                    RoundTrip(restricted.Staff, centre, centre, true);
                    Require(placement.Road(cell, true) == ZooPlacement.Problem.None && placement.Undo() &&
                        placement.IsStaffPath(cell), "erase and restore private access");
                    Require(placement.PaintPath(tile, ZooPathStyle.Terracotta) == ZooPlacement.Problem.None &&
                        new ZooWalkways(map, placement).CanBuild(cell), "reopen a public brick spur");
                    Require(placement.Undo() && placement.IsStaffPath(cell) && placement.Undo() &&
                        placement.Surface(cell) == ZooPathStyle.Sandstone, "restore both paving colours in order");
                    tested = true;
                    break;
                }
                finally { Require(placement.Undo(), "undo added road"); }
            }
            Require(tested && !placement.CanUndo && placement.Roads.Count == 0, "added site and rollback");
            Require(sites.SetEquals(new ZooWalkways(map, placement).Sites), "restore sites");
            Debug.Log($"ZL_WALKWAYS PASS | habitat and facility round trips, fountain, {sites.Count} sites, road extension and undo");
        }
    }
}
