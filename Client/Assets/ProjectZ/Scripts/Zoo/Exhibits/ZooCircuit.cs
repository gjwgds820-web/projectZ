using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // All positions are in pen space. The path, the windows and the visitor route
    // therefore survive a relocation and a save/reload without a second path graph.
    public sealed class ZooCircuit
    {
        internal sealed class Bay
        {
            internal int index;
            internal V start, end, normal;
            internal bool gate, lookout;
            internal V Centre => (start + end) * .5f;
        }

        internal readonly List<Bay> Bays = new();
        internal const int Samples = 8;
        public readonly V[] Points;
        public readonly int[] Stops;
        readonly Bounds extent;
        const float Offset = 2f;
        internal const float HalfWidth = .85f;

        internal ZooCircuit(ZooPen pen)
        {
            var region = pen.Region;
            var map = region.Map;
            var cells = region.GetTiles().Select(t => t.coordinate).ToHashSet();
            var next = new Dictionary<Vector3Int, Bay>();
            Bay first = null;
            foreach (var cell in cells)
            {
                var p = region.transform.InverseTransformPoint(map.transform.TransformPoint(map.CellPosition(cell)));
                for (int i = 0; i < 6; ++i)
                {
                    if (cells.Contains(map.NeighbourAcrossEdge(cell,i))) continue;
                    var a = HexGrid.Corner(i,map.hexRadius,map.orientation);
                    var b = HexGrid.Corner(i+1,map.hexRadius,map.orientation);
                    var bay = new Bay { index = i, start = p+a, end = p+b, normal = (a+b).normalized, gate = region.IsGate(cell,i) };
                    if (bay.gate) first = bay;
                    next.Add(Vector3Int.RoundToInt(bay.start * 100), bay);
                }
            }

            // Follow shared corners instead of sorting by angle, including the inlets
            // in the shore. Starting at the gate makes the stop order deterministic.
            var edge = first;
            do
            {
                Bays.Add(edge);
                edge = next[Vector3Int.RoundToInt(edge.end * 100)];
            }
            while (edge != first);

            foreach (int side in new[] { -1, 1 })
                Bays.Where(e => !e.gate && e.normal.x * side > .9f)
                    .OrderByDescending(e => e.Centre.x * side).First().lookout = true;
            // Offset the rear window from the waterfall and the forest canopy.
            float aim = region.environment == HabitatEnvironment.Waterside ? -4.1f : 3.3f;
            Bays.Where(e => e.normal.z > .5f)
                .OrderBy(e => Mathf.Abs(e.Centre.x - pen.Centre.x - aim) - e.Centre.z).First().lookout = true;
            Stops = Enumerable.Range(0, Bays.Count).Where(i => Bays[i].lookout || Bays[i].gate)
                .Select(i => i * Samples).ToArray();

            // Intersect the shifted edge lines, then round each join with a quadratic
            // curve from midpoint to midpoint. Both halves share the same tangent.
            int count = Bays.Count;
            var corners = new V[count];
            for (int i = 0; i < count; i++)
            {
                var a = Bays[i];
                var b = Bays[(i+1)%count];
                corners[i] = a.end + (a.normal+b.normal) * (Offset / (1 + V.Dot(a.normal,b.normal)));
            }
            // A short edge between two re-entrant corners (the lagoon inlet)
            // would fold the inner kerb. Bridge that notch before rounding.
            for (int i = 0; i < count; i++)
            {
                int prev = (i+count-1)%count;
                if ((corners[i]-corners[prev]).sqrMagnitude >= 1) continue;
                corners[prev] = V.MoveTowards(corners[prev], corners[(prev+count-1)%count], 1.62f);
                corners[i] = V.MoveTowards(corners[i], corners[(i+1)%count], 1.62f);
            }
            Points = new V[count*Samples];
            for (int i = 0; i < count; i++)
            {
                var q = corners[i];
                var a = (corners[(i+count-1)%count]+q)*.5f;
                var b = (corners[(i+1)%count]+q)*.5f;
                for (int j = 0; j < Samples; j++)
                {
                    float t = j/(float)Samples, s = 1-t;
                    Points[i*Samples+j] = s*s*a + 2*t*s*q + t*t*b;
                }
            }
            // Reduce the scalloping of long hex runs. Round inlets more than
            // headlands so the inside edge still clears the artificial rock.
            var curve = (V[])Points.Clone();
            int n = Points.Length;
            for (int i = 0; i < n; ++i)
            {
                var chord = (curve[(i+n-5)%n]+curve[(i+5)%n])*.5f;
                var outward = V.Cross(V.up,curve[(i+1)%n]-curve[(i+n-1)%n]).normalized;
                float distance = V.Dot(chord-curve[i],outward);
                Points[i] += outward * Mathf.Clamp(distance*.52f,-.19f,.39f);
                // Leave a passing lane beyond the outer end of the main deck,
                // including the level-four bench on the inside of the turn.
                var delta = Points[i] - first.Centre;
                float depth = V.Dot(delta,first.normal);
                if (depth > 0 && depth < 2.23f)
                {
                    float across = Mathf.Abs(V.Dot(delta, V.Cross(V.up,first.normal)));
                    float weight = 1 - Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.6f,3.65f,across));
                    Points[i] += first.normal * ((2.23f-depth)*weight);
                }
            }
            // With 45 enclosures a placement update can compare thousands of
            // distant props and seats. Reject them before sampling each curve.
            var bounds = new Bounds(Points[0], V.zero);
            foreach (var point in Points) bounds.Encapsulate(point);
            foreach (var bay in Bays) bounds.Encapsulate(bay.Centre);
            for (int i = 0; i < Stops.Length; ++i)
            {
                bounds.Encapsulate(View(i));
                bounds.Encapsulate(Points[Stops[i]] + Normal(Stops[i])*1.1f);
            }
            extent = bounds;
        }

        internal V Normal(int i)
        {
            int n = Points.Length;
            return V.Cross(V.up, Points[(i+1)%n] - Points[(i+n-1)%n]).normalized;
        }

        internal V View(int stop)
        {
            var bay = Bays[Stops[stop]/Samples];
            return bay.Centre + bay.normal * (bay.gate ? .73f : .84f) + V.up * .094f;
        }

        internal V Facing(int stop) => -Bays[Stops[stop]/Samples].normal;

        // Walk out of the viewing recess before turning onto the through lane.
        internal List<V> Leg(Transform root, int from, int direction, out int to)
        {
            to = (from+direction+Stops.Length)%Stops.Length;
            var path = new List<V>(Points.Length/2);
            path.Add(root.TransformPoint(View(from)-Facing(from)*.85f));
            int i = Stops[from];
            while (i != Stops[to])
            {
                path.Add(root.TransformPoint(Points[i]+V.up*.071f));
                i = (i+direction+Points.Length)%Points.Length;
            }
            path.Add(root.TransformPoint(Points[i]+V.up*.071f));
            if (to != 0)
            {
                path.Add(root.TransformPoint(View(to)-Facing(to)*.67f));
                path.Add(root.TransformPoint(View(to)));
            }
            return path;
        }

        internal bool Overlaps(V centre, float radius)
        {
            centre.y = 0;
            float reach = radius + Mathf.Max(HalfWidth,1.28f);
            if (extent.SqrDistance(centre) > reach*reach) return false;
            float limit = radius+HalfWidth;
            foreach (var p in Points)
                if ((p-centre).sqrMagnitude < limit*limit) return true;
            foreach (var bay in Bays)
                if ((bay.Centre-centre).sqrMagnitude < limit*limit) return true;
            for (int i = 0; i < Stops.Length; ++i)
            {
                if ((View(i)-centre).sqrMagnitude < limit*limit) return true;
                if (Mathf.Abs(Facing(i).x) < .9f) continue;
                var seat = Points[Stops[i]] + Normal(Stops[i])*1.1f;
                if ((seat-centre).sqrMagnitude < (radius+1.28f)*(radius+1.28f)) return true;
            }
            return false;
        }
    }
}
