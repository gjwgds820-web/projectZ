using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.UI;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    // ZooMain uses a north-facing orthographic camera. Each half of a pointy
    // hex spans exactly one vertical strip. In this projection the far edge
    // of each tile is a straight line, even when neighbouring heights differ.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ZooExpansionHighlight : MaskableGraphic
    {
        const float Epsilon = .0001f;
        readonly List<(Vector2 a, Vector2 b, Vector2 c, Vector2 d)> fills = new();
        readonly List<(Vector2 a, Vector2 b)> verticals = new();
        Transform island;
        Vector2 origin, right, forward;
        bool opened;

        ZooExpansionHighlight() { useLegacyMeshGeneration = false; }

        // Each pair holds the heights of the left and right endpoints.
        readonly struct Slice
        {
            public readonly Vector2 near, far;
            public readonly bool selected;

            public Slice(Vector2 near, Vector2 far, bool selected)
            {
                this.near = near;
                this.far = far;
                this.selected = selected;
            }
        }

        internal void Select(ZooMap map, Camera view, IReadOnlyList<Cell> cells, bool isOpen)
        {
            island = map.transform;
            opened = isOpen;
            fills.Clear();
            verticals.Clear();
            var selected = new HashSet<Cell>(cells);
            float radius = map.hexRadius, width = Mathf.Sqrt(3) * radius * .5f;
            var cameraUp = view.transform.up;
            float lift = map.layerHeight * Vector3.Dot(cameraUp, island.TransformVector(Vector3.up))
                / Vector3.Dot(cameraUp, island.TransformVector(Vector3.forward));

            // Only project columns through the selection. Keep unselected tiles
            // within these columns, since their front edges can obscure a cliff.
            var columns = new Dictionary<int, List<Slice>>();
            foreach (var cell in cells)
            {
                int x = cell.x * 2 + cell.y;
                if (!columns.ContainsKey(x-1)) columns.Add(x-1, new List<Slice>());
                if (!columns.ContainsKey(x)) columns.Add(x, new List<Slice>());
            }
            foreach (var tile in map.GetSurfaceTiles())
            {
                var cell = tile.coordinate;
                int x = cell.x * 2 + cell.y;
                var centre = Vector2.one * (cell.y * 1.5f * radius);
                var top = centre + Vector2.one * (tile.level * lift);
                var extent = new Vector2(radius * .5f, radius);
                if (columns.TryGetValue(x-1, out var left))
                    left.Add(new Slice(centre - extent, top + extent, selected.Contains(cell)));
                extent = new Vector2(radius, radius * .5f);
                if (columns.TryGetValue(x, out var column))
                    column.Add(new Slice(centre - extent, top + extent, selected.Contains(cell)));
            }

            var sides = new Dictionary<int, List<float>>();
            var cuts = new List<float>();
            foreach (var (x, column) in columns)
            {
                column.Sort((a,b) => a.near.x.CompareTo(b.near.x));
                cuts.Clear();
                cuts.Add(0);
                cuts.Add(1);
                // A higher foreground hex can hide only part of a rear hex.
                // Split where projected edges cross so coverage order is fixed.
                for (int i = 0; i < column.Count; ++i)
                for (int j = i+1; j < column.Count; ++j)
                {
                    Cut(column[i].far - column[j].near);
                    Cut(column[i].far - column[j].far);
                }
                cuts.Sort();
                float start = 0;
                foreach (float end in cuts)
                {
                    if (end - start <= Epsilon) continue;
                    Trace(column, x, width, start, end, sides);
                    start = end;
                }
            }

            // At a shared vertical edge, intervals covered on both sides are
            // interior. Pairing sorted endpoints leaves only the exposed parts.
            foreach (var (x, heights) in sides)
            {
                heights.Sort();
                for (int i = 0; i < heights.Count; i += 2)
                    if (heights[i+1] - heights[i] > Epsilon)
                        verticals.Add((new Vector2(x * width, heights[i]), new Vector2(x * width, heights[i+1])));
            }
            SetVerticesDirty();

            void Cut(Vector2 gap)
            {
                if (gap.x * gap.y >= 0) return;
                float t = gap.x / (gap.x - gap.y);
                if (t > Epsilon && t < 1 - Epsilon) cuts.Add(t);
            }
        }

        void Trace(List<Slice> column, int x, float width, float start, float end, Dictionary<int, List<float>> sides)
        {
            float mid = (start + end) * .5f;
            float At(Vector2 line) => Mathf.Lerp(line.x, line.y, mid);
            Vector2 Point(Vector2 line, float t) => new((x+t) * width, Mathf.Lerp(line.x, line.y, t));
            var lower = Vector2.zero;
            var horizon = Vector2.zero;
            bool visible = false, first = true;
            foreach (var slice in column)
            {
                if (!first && At(slice.far) <= At(horizon) + Epsilon) continue;
                bool gap = first || At(slice.near) > At(horizon) + Epsilon;
                if (gap || !slice.selected) Finish();
                // Extend the fill down a visible cliff, stopping at the first
                // foreground tile or at sea level. Never bridge an unowned tile.
                if (slice.selected && !visible)
                {
                    lower = gap ? slice.near : horizon;
                    visible = true;
                }
                horizon = slice.far;
                first = false;
            }
            Finish();

            void Finish()
            {
                if (!visible) return;
                visible = false;
                var a = Point(lower, start);
                var b = Point(lower, end);
                var c = Point(horizon, end);
                var d = Point(horizon, start);
                fills.Add((a, b, c, d));
                if (start == 0) Side(x, a.y, d.y);
                if (end == 1) Side(x+1, b.y, c.y);
            }

            void Side(int key, float lo, float hi)
            {
                if (!sides.TryGetValue(key, out var points)) sides[key] = points = new List<float>();
                points.Add(lo);
                points.Add(hi);
            }
        }

        internal void Project(Camera view, Rect area, float scale)
        {
            if (!island) return;
            Vector2 zero = view.WorldToScreenPoint(island.position);
            var o = (zero - area.center) / scale;
            var r = ((Vector2)view.WorldToScreenPoint(island.TransformPoint(Vector3.right)) - zero) / scale;
            var f = ((Vector2)view.WorldToScreenPoint(island.TransformPoint(Vector3.forward)) - zero) / scale;
            if (o == origin && r == right && f == forward) return;
            origin = o;
            right = r;
            forward = f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Vector2 ScreenPoint(Vector2 p) => origin + p.x * right + p.y * forward;
            var fill = opened ? new Color32(73,218,157,56) : new Color32(255,208,71,65);
            var line = opened ? new Color32(153,255,219,255) : new Color32(255,238,123,255);
            const float stroke = 3.6f;
            foreach (var face in fills)
            {
                var a = ScreenPoint(face.a);
                var b = ScreenPoint(face.b);
                var c = ScreenPoint(face.c);
                var d = ScreenPoint(face.d);
                Quad(a, d, c, b, fill);
                // A free hex behind a cliff can project to a gap of only a few
                // pixels. Keep both strokes inside their selected trapezoid.
                Quad(a, Vector2.MoveTowards(a,d,stroke), Vector2.MoveTowards(b,c,stroke), b, line);
                Quad(c, Vector2.MoveTowards(c,b,stroke), Vector2.MoveTowards(d,a,stroke), d, line);
            }
            foreach (var (p,q) in verticals)
            {
                var a = ScreenPoint(p);
                var b = ScreenPoint(q);
                var dir = (b-a).normalized;
                var side = new Vector2(-dir.y,dir.x) * (stroke * .5f);
                a -= dir;
                b += dir;
                Quad(a+side, b+side, b-side, a-side, line);
            }

            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
            {
                int i = vh.currentVertCount;
                vh.AddVert(a,tint,Vector2.zero);
                vh.AddVert(b,tint,Vector2.zero);
                vh.AddVert(c,tint,Vector2.zero);
                vh.AddVert(d,tint,Vector2.zero);
                vh.AddTriangle(i,i+1,i+2);
                vh.AddTriangle(i,i+2,i+3);
            }
        }
    }
}
