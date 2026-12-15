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
                var centre = habitat.transform.TransformPoint(new ZooPen(habitat).Centre);
                RoundTrip(paths, centre, habitat.transform.Find("Gate").position);
            }
            foreach (var item in placement.Items.Where(i => i.facility))
                RoundTrip(paths, item.facility.accessPoint.position, item.facility.accessPoint.position);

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
