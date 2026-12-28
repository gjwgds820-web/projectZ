using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.Rendering;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    // Two reusable meshes. Neither the preview nor the new paving intercepts clicks.
    internal sealed class ZooPlacementOverlay
    {
        readonly ZooMap map;
        readonly ZooLayout layout;
        readonly ZooPlacement model;
        readonly ZooParkPaving finish;
        readonly Mesh roads;
        readonly Mesh hint;
        readonly MeshRenderer roadSurface;
        readonly Material ownedStone, terracotta, staffStone;
        ZooPathStyle surface, brush;
        ZooTerrain landscape;
        bool editing;

        internal void CreateLandscape() => landscape ??= new ZooTerrain(map,model);

        internal void RefreshLandscape()
        {
            landscape?.Build();
            Rebuild();
        }

        internal void SetEditing(bool active)
        {
            editing = active;
            landscape?.Editing(active);
            if (!active) landscape?.Refresh();
        }
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new();
        readonly List<Vector2> uv = new();
        readonly List<int>[] faces = { new(), new(), new(), new(), new(), new(), new() };
        readonly HashSet<Cell> proposed = new();
        readonly List<Vector3> branches = new(7);
        readonly List<(Vector3 start, Vector3 end)> spans = new();
        readonly List<(Vector3 centre, Vector3 normal, float flare)> sections = new();
        readonly List<Vector3> inner = new(), outer = new();
        readonly ZooParkPaving.EdgeIndex innerIndex = new(), outerIndex = new();
        readonly Vector3[] verge = new Vector3[2];
        static readonly Vector3[] circle = UnitCircle();
        const int Rim = 0, Ivory = 1, Inset = 4, Pine = 25;
        const int Stone = 5, Mint = 6, Red = 7, Gold = 8;
        const float Width = 1.04f, Edge = Width + .25f, StoneHeight = .043f, GuideHeight = .14f;
        static readonly (int color, float curb, float height)[] Profile =
        {
            (Rim, Edge - Width, .012f), (Ivory, .19f, .020f),
            (Inset, .045f, .030f), (Stone, 0, StoneHeight)
        };
        Transform ghost;
        ZooPlacement.Item source;

        internal ZooPlacementOverlay(ZooMap map, ZooPlacement model, ZooParkPaving finish = null)
        {
            this.map = map;
            this.model = model;
            this.finish = finish;
            layout = map.GetComponent<ZooLayout>();
            var paving = layout.paths.Find("Walkway").GetComponent<MeshRenderer>().sharedMaterial;
            if (finish == null) ownedStone = ZooParkPaving.MakeStone(paving);
            var stone = finish?.Stone ?? ownedStone;
            terracotta = ZooParkPaving.MakeStone(paving, ZooPathStyle.Terracotta);
            staffStone = ZooParkPaving.MakeStone(paving, ZooPathStyle.Staff);
            roads = MakeSurface("Visitor extensions", out roadSurface, paving, stone, terracotta, staffStone);
            hint = MakeSurface("Placement guide", out _, paving, stone, terracotta, staffStone, layout.allowed, layout.blocked, layout.route);
        }

        Mesh MakeSurface(string name, out MeshRenderer renderer, params Material[] materials)
        {
            var surface = new GameObject(name, typeof(MeshRenderer), typeof(MeshFilter));
            surface.transform.SetParent(layout.paths, false);
            renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            return mesh;
        }

        void Flush(Mesh mesh)
        {
            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = mesh == roads ? 4 : faces.Length;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                mesh.SetTriangles(faces[i], i, false);
                faces[i].Clear();
            }
            // Every road, marker and curb layer is horizontal. Reuse the same
            // up vectors across hovers instead of traversing all triangles.
            while (normals.Count < vertices.Count) normals.Add(Vector3.up);
            mesh.SetNormals(normals, 0, vertices.Count);
            mesh.RecalculateBounds();
            vertices.Clear();
            uv.Clear();
        }

        // Borders use the park palette. The walk itself is one projected stone surface.
        void Vertex(int color, Vector3 point)
        {
            // A promenade, entrance apron and road may share part of a junction.
            // Separate unlike finishes slightly to avoid coplanar flicker there.
            if (color == Stone) point.y += (int)surface * .003f;
            vertices.Add(point);
            uv.Add(color == Stone ? ZooParkPaving.StoneUV(point) :
                new Vector2((color % 16 + .5f) / 16f, (color / 16 + .5f) / 16f));
        }

        List<int> Indices(int color) => faces[color == Stone ? 1 + (int)surface :
            color is >= Mint and <= Gold ? 4 + color - Mint : 0];

        void Quad(int color, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var f = Indices(color);
            int n = vertices.Count;
            Vertex(color, a); Vertex(color, b); Vertex(color, c); Vertex(color, d);
            f.Add(n); f.Add(n + 1); f.Add(n + 2);
            f.Add(n); f.Add(n + 2); f.Add(n + 3);
        }

        void Stripe(int color, Vector3 a, Vector3 b, float width, float y)
        {
            a.y = b.y = y;
            if ((a - b).sqrMagnitude < .0001f) return;
            var right = Vector3.Cross(Vector3.up, (b - a).normalized) * width;
            Quad(color, a - right, b - right, b + right, a + right);
        }

        static Vector3[] UnitCircle()
        {
            var points = new Vector3[24];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = 2 * Mathf.PI * i / points.Length;
                points[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            return points;
        }

        void Disc(int color, Vector3 centre, float radius, float y)
        {
            centre.y = y;
            int n = vertices.Count;
            Vertex(color, centre);
            var f = Indices(color);
            for (int i = 0; i < circle.Length; i++)
            {
                Vertex(color, centre + circle[i] * radius);
                f.Add(n); f.Add(n + 1 + (i + 1) % circle.Length); f.Add(n + 1 + i);
            }
        }

        Vector3 Local(Vector3 point) => map.transform.InverseTransformPoint(point);

        internal void Rebuild()
        {
            Clear();
            Network(0);
            Flush(roads);
            if (!editing) landscape?.Refresh();
        }

        bool Paved(Cell cell) => model.IsRoad(cell) || proposed.Contains(cell);
        bool Extension(Cell cell) => model.IsAdded(cell) || proposed.Contains(cell);

        // A proposed extension can turn an existing end cap into a bend, a
        // junction or a wider forecourt. Preview that exact topology in place.
        void Network(int guide, ZooPlacement.Plan moving = null)
        {
            spans.Clear();
            foreach (var cell in model.Roads)
                if (!proposed.Contains(cell)) Pave(cell, 0);
            if (proposed.Count > 0) model.MaskRoute(proposed);
            foreach (var cell in proposed) Pave(cell, guide);
            surface = ZooPathStyle.Sandstone;
            if (!model.HasAuthoredRoads && Paved(model.EntryCell))
            {
                var gate = Local(layout.entrance.position);
                var quay = Local(layout.harbor.GetComponent<ZooHarbor>().ToGate[^2]);
                // Reach under the end plank without extending into the sea.
                quay.x = gate.x;
                quay.z -= .45f;
                int color = proposed.Contains(model.EntryCell) ? guide : 0;
                branches.Clear();
                branches.Add(quay);
                surface = Finish(model.EntryCell);
                Paint(gate, color);
                // Carry the wider entrance avenue through the arch in the same
                // projected bond. Taper back to the pier's width before the ramp.
                Forecourt(gate, color);
                surface = ZooPathStyle.Sandstone;
            }
            foreach (var pen in model.OpenPens)
                Promenade(pen, pen.Region == moving?.item.habitat ? moving : null);
            if (moving != null && moving.item.habitat && !moving.item.Installed)
                Promenade(moving.item.pen, moving);
            foreach (var item in model.Items)
            {
                if (item == moving?.item || !item.Installed || !item.facility || item.IsDecoration) continue;
                var access = model.DoorCell(item);
                if (!Paved(access) && !(model.HasAuthoredRoads && !model.Changed(item))) continue;
                surface = item.PrivateAccess ? ZooPathStyle.Staff : Finish(access);
                Approach(model.Entrance(item, access, item.Position, item.root.rotation), proposed.Contains(access) ? guide : 0);
                surface = ZooPathStyle.Sandstone;
            }
        }

        // Project both the permanent loop and a move preview in the same map
        // coordinates as the road. Crossing a mesh edge never restarts the bond.
        void Promenade(ZooPen pen, ZooPlacement.Plan move)
        {
            var root = pen.Region.transform;
            var pose = move == null ? root.localToWorldMatrix :
                Matrix4x4.TRS(move.position, move.rotation, root.lossyScale);
            var local = map.transform.worldToLocalMatrix * pose;
            var loop = pen.Circuit;
            var access = move?.access ?? model.PenAccess(pen);
            var entry = local.MultiplyPoint3x4(loop.Points[0]);
            Vector3 join = default;
            bool connected = Extension(access);
            if (connected) join = map.CellPosition(access);
            else if (model.HasAuthoredRoads && finish != null)
                connected = finish.TryApproach(entry, out join);
            join.y = entry.y = 0;

            // When a road runs across the gate, ease its outside curb around
            // the viewing area. Leave room for the passing lane at the forest.
            Vector3 frontage = Vector3.zero;
            if (Extension(access))
            {
                var facing = local.MultiplyVector(loop.Bays[0].normal);
                foreach (var d in HexGrid.Directions)
                {
                    if (!Extension(access+d) || !Extension(access-d)) continue;
                    var normal = Vector3.Cross(Vector3.up, map.CellPosition(access+d) - join).normalized;
                    if (Vector3.Dot(normal, facing) > .8f) { frontage = normal; break; }
                }
            }

            // Soften the hex corners only on the visible ribbon. The visitor
            // route, obstacle checks and deck positions keep their original samples.
            var bounds = new Bounds(entry, Vector3.zero);
            var path = loop.Points;
            int n = path.Length;
            sections.Clear();
            for (int i = 0; i < n; ++i)
            {
                Vector3 At(int offset) => path[(i + offset + n) % n];
                var centre = local.MultiplyPoint3x4((At(-2) + At(2) + 2*(At(-1) + At(1)) + 4*At(0)) * .1f);
                centre.y = 0;
                var tangent = local.MultiplyVector(At(2) - At(-2) + 2*(At(1) - At(-1)));
                float distance = (centre - join).magnitude;
                float flare = connected ? Mathf.SmoothStep(1, 0, distance / 2.75f) : 0;
                sections.Add((centre, Vector3.Cross(Vector3.up, tangent).normalized, flare));
                bounds.Encapsulate(centre);
            }
            bounds.Expand(2 * (map.hexRadius + 2 * Edge));

            const float walk = ZooCircuit.HalfWidth - .136f;
            const float scale = (ZooCircuit.HalfWidth - walk) / (Edge - Width);
            foreach (var (color, curb, y) in Profile)
            {
                float width = walk + curb * scale;
                float lane = Width + curb;
                // The forest and some old saves meet the loop at an angle.
                // Bridge only the offset, without crossing the viewing platform.
                if (connected && (join-entry).sqrMagnitude > 1.4f * 1.4f)
                    Stripe(color, join, entry, width, y);
                inner.Clear();
                outer.Clear();
                for (int i = 0; i <= n; ++i)
                {
                    var (centre, normal, flare) = sections[(i+n/2) % n];
                    var side = normal * Mathf.Lerp(width, lane, flare);
                    centre.y = y;
                    var outside = centre + side;
                    // Viewing pockets widen outwards, leaving the entire inner
                    // edge in its original position against the enclosure.
                    float pocket = 0;
                    foreach (int stop in loop.Stops)
                    {
                        int d = Mathf.Abs((i+n/2)%n - stop);
                        int steps = Mathf.Min(d,n-d);
                        if (steps < 8) pocket = Mathf.Max(pocket, Mathf.SmoothStep(.54f,0,steps/8f));
                    }
                    outside += normal * pocket;
                    if (Vector3.Dot(normal, frontage) > .5f)
                    {
                        float across = (centre - entry).magnitude;
                        float shoulder = Mathf.SmoothStep(.53f, 0, Mathf.InverseLerp(1.1f, 4.1f, across));
                        float depth = Vector3.Dot(outside-join, frontage);
                        if (across < 4.1f && depth > 0)
                            outside += frontage * Mathf.Max(0, lane + shoulder - depth);
                    }
                    if (i != 0) Quad(color, outer[^1], inner[^1], centre-side, outside);
                    inner.Add(centre-side);
                    outer.Add(outside);
                }
                RoundJunctions(bounds, color, lane, y);

                foreach (int stop in loop.Stops)
                {
                    var bay = loop.Bays[stop / ZooCircuit.Samples];
                    var near = local.MultiplyPoint3x4(bay.Centre + bay.normal * .89f);
                    var apron = local.MultiplyPoint3x4(bay.Centre + bay.normal * 1.47f);
                    var far = local.MultiplyPoint3x4(path[stop]);
                    float half = (bay.gate ? 1.02f : .66f) + curb * scale;
                    Stripe(color, near, apron, half, y);
                    Disc(color, apron, half, y);
                    Stripe(color, apron, Vector3.MoveTowards(far, apron, .24f), Mathf.Min(half, width), y);
                }
            }
        }

        // Walk both verges with paving on the right, as on the original
        // park paths. Round the exposed wedge where a player's path forks.
        void RoundJunctions(Bounds bounds, int color, float lane, float y)
        {
            outer.Reverse();
            innerIndex.Build(inner);
            outerIndex.Build(outer);
            System.Action<Vector3, Vector3, Vector3> round = (p, a, b) => Fillet(p, a, b, color);
            foreach (var (start, end) in spans)
            {
                if (!bounds.Contains((start+end)*.5f)) continue;
                var side = Vector3.Cross(Vector3.up, (end-start).normalized) * lane;
                var lift = Vector3.up*y;
                Join(start-side+lift, end-side+lift);
                Join(end+side+lift, start+side+lift);
            }
            void Join(Vector3 a, Vector3 b)
            {
                verge[0] = a;
                verge[1] = b;
                ZooParkPaving.Join(inner, verge, round, innerIndex);
                ZooParkPaving.Join(outer, verge, round, outerIndex);
            }
        }

        // Every tile owns half of each shared link. Both ends meet at the
        // same cross-section even if one has a curve and the other a fork.
        ZooPathStyle Finish(Cell cell)
        {
            if (!proposed.Contains(cell)) return model.Surface(cell);
            return brush == ZooPathStyle.Staff && cell == model.EntryCell ? ZooPathStyle.Sandstone : brush;
        }

        void Pave(Cell cell, int guide)
        {
            surface = Finish(cell);
            branches.Clear();
            var start = map.CellPosition(cell);
            bool anchored = model.TryTrailAnchor(cell, out var anchor);
            var join = anchored ? Local(anchor) : default;
            bool First(Cell direction) => direction.x > 0 || direction.x == 0 && direction.y > 0;
            var directions = HexGrid.Directions;
            for (int i = 0; i < directions.Length; i++)
            {
                var dir = directions[i];
                var next = cell + dir;
                if (Extension(next))
                {
                    var end = map.CellPosition(next);
                    branches.Add((start + end) * .5f);
                    if (surface == ZooPathStyle.Staff && Finish(next) != surface)
                        StaffThreshold(start, (start + end) * .5f);
                    if (First(dir)) spans.Add((start, end));
                    if (First(dir) && anchored && model.TryTrailAnchor(next, out var otherAnchor))
                        CloseSeam(start, end, join, Local(otherAnchor));
                    // Three adjacent paved hexes form a tiny triangular island between
                    // the strips. Cover it once, from the node drawing both branches.
                    var other = directions[(i + 1) % directions.Length];
                    if (First(dir) && First(other) && Extension(cell + other))
                    {
                        var third = map.CellPosition(cell + other);
                        if (surface == Finish(next) && surface == Finish(cell + other)) PavingTriangle(start, third, end);
                        else
                        {
                            var centre = (start + end + third) / 3f;
                            Sector(start, third, end, surface);
                            Sector(third, end, start, Finish(cell + other));
                            Sector(end, start, third, Finish(next));
                            surface = Finish(cell);

                            void Sector(Vector3 a, Vector3 b, Vector3 c, ZooPathStyle style)
                            {
                                surface = style;
                                PavingTriangle(a, (a + b) * .5f, centre);
                                PavingTriangle(a, centre, (a + c) * .5f);
                            }
                        }
                    }
                }
            }
            if (!model.HasAuthoredRoads && cell == model.EntryCell)
                branches.Add(Local(layout.entrance.position));
            if (anchored)
            {
                branches.Add(join);
                if (surface == ZooPathStyle.Staff) StaffThreshold(start, (start + join) * .5f);
            }
            Paint(start, guide, anchored);
            if (!anchored) Forecourt(start, guide);
        }

        // A short inset sill marks each public-to-staff boundary. The dashes
        // remain legible without colour and leave the walking lane unobstructed.
        void StaffThreshold(Vector3 inside, Vector3 edge)
        {
            var direction = (edge - inside).normalized;
            var side = Vector3.Cross(Vector3.up, direction);
            var mid = edge - direction * .22f;
            Stripe(Pine, mid - side * .88f, mid + side * .88f, .17f, .065f);
            for (int i = -2; i <= 2; i++)
            {
                var centre = mid + side * (i * .33f);
                var slash = side * .078f + direction * .102f;
                Stripe(Ivory, centre - slash, centre + slash, .057f, .075f);
            }
        }

        // Same world-aligned bond as the regular path. The entrance widens into
        // an avenue and tapers at shared midpoints. Keep the centre of a plaza
        // empty for pedestrians, with a clear outside radius inside the cell.
        void Forecourt(Vector3 centre, int guide)
        {
            if (branches.Count == 0) return;
            var entry = map.CellPosition(model.EntryCell);
            float archZ = Local(layout.entrance.position).z;
            float Extra(Vector3 p) => model.HasAuthoredRoads ? 0 :
                Mathf.SmoothStep(.44f,0,Mathf.InverseLerp(4f,16f,Vector3.Distance(entry,p))) *
                Mathf.InverseLerp(-6f, 0f, p.z - archZ);
            float extra = Extra(centre);
            bool square = branches.Count >= 3;
            bool shared = square && model.IsPlaza(HexGrid.Cell(centre, map.hexRadius, map.orientation));
            if (!square && extra == 0 && Vector3.Distance(entry,centre) > 19) return;
            if (model.HasAuthoredRoads && !square) return;
            foreach (var (color, curb, y) in Profile)
            {
                if (guide != 0 && color != Stone && color != Rim) continue;
                int face = guide != 0 && color == Rim ? guide : color;
                float height = face == guide && guide != 0 ? .033f : y;
                float core = (shared ? 2.05f : square ? 1.81f : Width + extra) + curb;
                Disc(face,centre,core,height);
                foreach (var b in branches)
                {
                    Vector3 a=centre, end=b;
                    a.y=end.y=height;
                    var direction=(end-a).normalized;
                    if(direction.sqrMagnitude < .1f) continue;
                    var side=Vector3.Cross(Vector3.up,direction);
                    var outer=side*(Width+curb+Extra(b));
                    var inner=side*core;
                    Quad(face,a-inner,end-outer,end+outer,a+inner);
                }
            }
        }

        // Two neighbouring extensions can return to the same curved path at
        // different angles. Bridge only a narrow median bounded by paved cells.
        void CloseSeam(Vector3 a, Vector3 b, Vector3 left, Vector3 right)
        {
            var along = (b - a).normalized;
            var normal = Vector3.Cross(Vector3.up, along);
            float u = Vector3.Dot(left - a, normal), v = Vector3.Dot(right - b, normal);
            if (u * v <= 0 || Vector3.Dot(right - left, along) < 0) return;
            if (Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) > map.hexRadius * 1.73f ||
                Mathf.Abs(u + v) * .5f > Width * 3f || (left - right).magnitude > map.hexRadius * 3) return;
            for (int i = 1; i <= 3; ++i)
            {
                var p = Vector3.Lerp(left, right, i * .25f);
                var cell = model.CellAt(map.transform.TransformPoint(p));
                if (!model.IsRoad(cell) || model.IsAdded(cell)) return;
            }
            PavingTriangle(a, b, right);
            PavingTriangle(a, right, left);
        }

        void PavingTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            float area = Vector3.Cross(b - a, c - a).y;
            if (Mathf.Abs(area) < .0001f) return;
            a.y = b.y = c.y = StoneHeight;
            int n = vertices.Count;
            Vertex(Stone, a); Vertex(Stone, b); Vertex(Stone, c);
            var f = Indices(Stone);
            f.Add(n);
            f.Add(n + (area > 0 ? 1 : 2));
            f.Add(n + (area > 0 ? 2 : 1));
        }

        void Approach(ZooPlacement.EntranceWalk walk, int guide)
        {
            if ((walk.road - walk.door).sqrMagnitude < .01f) return;
            // Start under the sill and flare out to the full street width.
            const int steps = ZooPlacement.EntranceWalk.Steps;
            var bounds = new Bounds(Local(walk.door), Vector3.zero);
            // On a spur shorter than its own width, keep the cross-sections
            // closer to the sill's orientation so the inside curb cannot fold.
            float turn = Mathf.Clamp01(Vector3.Distance(walk.road, walk.door) / (2 * Edge));
            sections.Clear();
            for (int i = 0; i <= steps; i++)
            {
                var point = Local(walk.Point(i));
                var tangent = i == 0 ? walk.outward : walk.Point(Mathf.Min(steps, i + 1)) - walk.Point(i - 1);
                tangent = Vector3.Lerp(walk.outward, tangent.normalized, turn);
                var normal = Vector3.Cross(Vector3.up, map.transform.InverseTransformVector(tangent)).normalized;
                sections.Add((point, normal, Mathf.SmoothStep(0, 1, i / (float)steps)));
                bounds.Encapsulate(point);
            }
            bounds.Expand(2 * (map.hexRadius + 2 * Edge));
            foreach (var (color, curb, y) in Profile)
            {
                if (guide != 0 && color != Rim && color != Stone) continue;
                int layer = guide != 0 && color == Rim ? guide : color;
                float height = layer == guide && guide != 0 ? .033f : y;
                inner.Clear();
                outer.Clear();
                foreach (var (point, normal, flare) in sections)
                {
                    var centre = point;
                    centre.y = height;
                    var side = normal * (Mathf.Lerp(.68f, Width, flare) + curb);
                    if (inner.Count > 0) Quad(layer, inner[^1], centre-side, centre+side, outer[^1]);
                    inner.Add(centre-side);
                    outer.Add(centre+side);
                }
                Disc(layer, sections[^1].centre, Width + curb, height);
                RoundJunctions(bounds, layer, Width + curb, height);
            }
        }

        void Paint(Vector3 start, int guide, bool anchored = false)
        {
            start.y = 0;
            bool bend = false;
            if (!anchored && branches.Count == 2)
            {
                var a = (branches[0] - start).normalized;
                var b = (branches[1] - start).normalized;
                float dot = Vector3.Dot(a,b);
                bend = dot > -.99f && dot < -.49f;
            }
            // Keep borders below every walkable surface, including exhibit loops.
            if (guide == 0)
            {
                foreach (var (color, curb, y) in Profile) Layer(color, Width + curb, y);
            }
            else
            {
                Layer(guide, Edge, .033f);
                Layer(Stone, Width, StoneHeight);
            }

            void Layer(int color, float width, float y)
            {
                if (bend)
                {
                    Bend(start, branches[0], branches[1], color, width, y);
                    return;
                }
                Disc(color, start, width, y);
                for (int i = 0; i < branches.Count; i++)
                {
                    var end = branches[i];
                    Stripe(color, start, end, width, y);
                    if (anchored && i == branches.Count-1) Disc(color, end, width, y);
                    for (int j = 0; j < i; j++)
                        RoundCorner(start, end, branches[j], color, width, y);
                }
            }
        }

        // Short quadratic easement at gentle turns. The centreline moves at
        // most 32 cm from the graph node, leaving both pedestrian lanes paved.
        void Bend(Vector3 node, Vector3 a, Vector3 b, int color, float width, float y)
        {
            node.y = a.y = b.y = y;
            var start = Vector3.MoveTowards(node,a,1.28f);
            var end = Vector3.MoveTowards(node,b,1.28f);
            Stripe(color, a, start, width, y);
            var last = start;
            var side = Vector3.Cross(Vector3.up, (node - a).normalized) * width;
            for (int i = 1; i <= 8; ++i)
            {
                float t = i / 8f;
                var before = Vector3.Lerp(start, node, t);
                var after = Vector3.Lerp(node, end, t);
                var next = Vector3.Lerp(before, after, t);
                var normal = Vector3.Cross(Vector3.up, (after - before).normalized) * width;
                Quad(color, last-side, next-normal, next+normal, last+side);
                side = normal;
                last = next;
            }
            Stripe(color, end, b, width, y);
        }

        // Round the inside of each fork. The outside follows the node disc.
        void RoundCorner(Vector3 point, Vector3 a, Vector3 b, int color, float width, float y)
        {
            a -= point;
            b -= point;
            float length = Mathf.Min(a.magnitude, b.magnitude);
            a.Normalize(); b.Normalize();
            float dot = Vector3.Dot(a, b);
            if (dot < -.96f || dot > .68f) return;
            var offset = (a + b).normalized * (width / Mathf.Sqrt(.5f * (1 - dot)));
            float reach = Mathf.Min(.83f, length - Vector3.Dot(offset, a));
            if (reach < .1f) return;
            var corner = point + offset;
            corner.y = y;
            Fillet(corner, corner + a * reach, corner + b * reach, color);
        }

        void Fillet(Vector3 corner, Vector3 start, Vector3 end, int color)
        {
            var a = start - corner;
            var b = end - corner;
            if (Vector3.Cross(a, b).y < 0) (a, b) = (b, a);
            var f = Indices(color);
            int n = vertices.Count;
            Vertex(color, corner - (a + b) * .18f);
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f, s = 1 - t;
                Vertex(color, corner + a * (s * s) + b * (t * t));
                if (i == 0) continue;
                f.Add(n); f.Add(n + i); f.Add(n + i + 1);
            }
        }

        void Marker(Cell cell, int color)
        {
            var centre = map.CellPosition(cell) + Vector3.up * GuideHeight;
            for (int i = 0; i < 6; i++)
            {
                var a = HexGrid.Corner(i, map.hexRadius, map.orientation);
                var b = HexGrid.Corner(i + 1, map.hexRadius, map.orientation);
                Quad(color, centre + a * .9f, centre + b * .9f, centre + b * .96f, centre + a * .96f);
            }
        }

        void Connections(Cell? exclude = null)
        {
            if (model.HasAuthoredRoads) return;
            var entry = model.EntryCell;
            if (entry != exclude && !Paved(entry))
            {
                Marker(entry, Mint);
                Cursor(entry, false);
            }
            foreach (var pen in model.OpenPens)
            {
                var access = model.PenAccess(pen);
                if (access != exclude && !Paved(access)) Marker(access, Gold);
            }
        }

        void Cursor(Cell cell, bool erase)
        {
            var centre = map.CellPosition(cell);
            var x = Vector3.right * .44f;
            var z = Vector3.forward * .44f;
            int color = erase ? Gold : Mint;
            Disc(color, centre, .79f, GuideHeight);
            Disc(Pine, centre, .67f, GuideHeight+.02f);
            Stripe(Ivory, centre - x, centre + x, .12f, GuideHeight+.04f);
            if (!erase) Stripe(Ivory, centre - z, centre + z, .12f, GuideHeight+.04f);
        }

        public void ShowConnections()
        {
            Clear();
            Connections();
            Flush(hint);
        }

        public void ShowRoute(IReadOnlyList<Cell> cells, ZooPathStyle style = ZooPathStyle.Sandstone)
        {
            Clear();
            brush = style;
            if (cells.Count > 0)
            {
                for (int i = 0; i < cells.Count; ++i) proposed.Add(cells[i]);
                roadSurface.enabled = false;
                Network(Mint);
                Cursor(cells[^1], false);
            }
            Connections();
            proposed.Clear();
            Flush(hint);
        }

        internal void ShowRoad(Cell cell, bool valid, bool erase)
        {
            Clear();
            if (!erase) Connections(cell);
            if (!valid) Marker(cell, Red);
            else
            {
                if (erase) Marker(cell, Gold);
                else
                {
                    brush = ZooPathStyle.Sandstone;
                    proposed.Add(cell);
                    roadSurface.enabled = false;
                    Network(Mint);
                    proposed.Clear();
                }
                Cursor(cell, erase);
            }
            Flush(hint);
        }

        internal void Show(ZooPlacement.Plan plan)
        {
            Clear();
            int color = plan.valid || plan.problem == ZooPlacement.Problem.NoChange ? Mint : Red;
            foreach (var c in plan.cells) Marker(c, color);
            if (plan.valid && !plan.item.IsDecoration)
            {
                brush = plan.item.PrivateAccess ? ZooPathStyle.Staff : ZooPathStyle.Sandstone;
                proposed.UnionWith(plan.connection);
                roadSurface.enabled = false;
                Network(Gold, plan);
                proposed.Clear();
                var entry = plan.item;
                if (entry.habitat) model.MaskLand(plan);
                if (entry.facility)
                    foreach (var cell in plan.cells)
                        if (!entry.initialCells.Contains(cell)) model.MaskPaving(cell);
                if (entry.facility)
                {
                    surface = entry.PrivateAccess ? ZooPathStyle.Staff : model.Surface(plan.access);
                    Approach(model.Entrance(entry, plan.access, plan.position, plan.rotation), Gold);
                    surface = ZooPathStyle.Sandstone;
                }
            }
            Flush(hint);

            var item = plan.item;
            if (plan.problem == ZooPlacement.Problem.NoChange) { HideGhost(); return; }
            if (source != item)
            {
                if (ghost) Object.Destroy(ghost.gameObject);
                source = item;
                ghost = new GameObject("Move preview").transform;
                ghost.SetParent(layout.paths, false);
                ghost.SetPositionAndRotation(item.Position, item.root.rotation);
                var exhibit = item.habitat ? item.root.Find("Wildlife exhibit") : null;
                if (exhibit)
                {
                    // Preview the finished exhibit without the locked forest,
                    // authored gates, resident animals or their colliders.
                    CopyVisuals(exhibit);
                    var lagoon = item.root.Find("AfterClearing");
                    if (lagoon) CopyVisuals(lagoon);
                }
                else
                {
                    CopyVisuals(item.root);
                    foreach (var rail in item.rails) CopyVisuals(rail);
                }
            }
            ghost.SetPositionAndRotation(plan.position, plan.rotation);
            ghost.gameObject.SetActive(true);
        }

        void CopyVisuals(Transform root)
        {
            // A newly purchased model stays inactive until the layout snapshot is saved.
            // Only clone renderers, so its preview has no colliders or facility actions.
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(!source.Installed))
            {
                if (!r.enabled || !r.TryGetComponent(out MeshFilter filter)) continue;
                var copy = new GameObject(r.name, typeof(MeshFilter), typeof(MeshRenderer));
                copy.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                copy.transform.localScale = r.transform.lossyScale;
                copy.transform.SetParent(ghost, true);
                copy.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = copy.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = r.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        void HideGhost() { if (ghost) ghost.gameObject.SetActive(false); }
        internal void Clear()
        {
            if (roadSurface) roadSurface.enabled = true;
            model.ClearMask();
            if (hint) hint.Clear();
            HideGhost();
        }

        internal void Dispose()
        {
            model.ClearMask();
            if (ghost) Object.Destroy(ghost.gameObject);
            if (layout)
                foreach (var filter in layout.paths.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh == hint || filter.sharedMesh == roads) Object.Destroy(filter.gameObject);
            Object.Destroy(hint);
            Object.Destroy(roads);
            landscape?.Dispose();
            ZooParkPaving.ReleaseStone(ownedStone);
            ZooParkPaving.ReleaseStone(terracotta);
            ZooParkPaving.ReleaseStone(staffStone);
        }
    }
}
