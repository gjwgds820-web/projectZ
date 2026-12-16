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
        readonly Mesh roads;
        readonly Mesh hint;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new();
        readonly List<int>[] faces = { new(), new(), new(), new() };
        readonly HashSet<Cell> proposed = new();
        readonly List<(Vector3 end, bool draw, bool cap)> branches = new(6);
        const int Rim = 0, Ivory = 1, Sand = 2, Mint = 3, Red = 4, Gold = 5;
        const float Edge = 1.22f, Width = 1.04f, SandHeight = .040f, GuideHeight = .075f;
        Transform ghost;
        ZooPlacement.Item source;

        internal ZooPlacementOverlay(ZooMap map, ZooPlacement model)
        {
            this.map = map;
            this.model = model;
            layout = map.GetComponent<ZooLayout>();
            var paving = layout.paths.Find("Walkway").GetComponent<MeshRenderer>().sharedMaterial;
            roads = MakeSurface("Visitor extensions", paving);
            hint = MakeSurface("Placement guide", paving, layout.allowed, layout.blocked, layout.route);
        }

        Mesh MakeSurface(string name, params Material[] materials)
        {
            var surface = new GameObject(name, typeof(MeshRenderer), typeof(MeshFilter));
            surface.transform.SetParent(layout.paths, false);
            var renderer = surface.GetComponent<MeshRenderer>();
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
            mesh.subMeshCount = mesh == roads ? 1 : faces.Length;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                mesh.SetTriangles(faces[i], i, false);
                faces[i].Clear();
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            vertices.Clear();
            uv.Clear();
        }

        // The first three squares in Park's 16 x 16 atlas are the authored path colours.
        void Vertex(int color, Vector3 point)
        {
            vertices.Add(point);
            uv.Add(new Vector2((color + .5f) / 16f, .5f / 16f));
        }

        List<int> Indices(int color) => faces[color <= Sand ? 0 : color - Sand];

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

        void Disc(int color, Vector3 centre, float radius, float y)
        {
            const int count = 24;
            centre.y = y;
            int n = vertices.Count;
            Vertex(color, centre);
            var f = Indices(color);
            for (int i = 0; i < count; i++)
            {
                float angle = 2 * Mathf.PI * i / count;
                Vertex(color, centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius);
                f.Add(n); f.Add(n + 1 + (i + 1) % count); f.Add(n + 1 + i);
            }
        }

        Vector3 Local(Vector3 point) => map.transform.InverseTransformPoint(point);

        internal void Rebuild()
        {
            foreach (var cell in model.Roads) Pave(cell, 0);
            foreach (var item in model.Items)
            {
                if (item.IsDecoration || !model.Changed(item)) continue;
                var door = item.facility ? item.facility.accessPoint : item.root.Find("Gate");
                if (door) Approach(model.DoorCell(item), door.position, 0);
            }
            Flush(roads);
        }

        // Use the same branches for a hover, a proposed driveway and committed paving.
        // ZooWalkways.AddExtensions connects all new neighbours but just one original trail.
        void Pave(Cell cell, int guide, bool erase = false)
        {
            branches.Clear();
            var start = map.CellPosition(cell);
            bool anchored = model.TryTrailAnchor(cell, out var anchor);
            var join = Local(anchor);
            bool Extension(Cell c) => model.IsAdded(c) || proposed.Contains(c);
            bool Draw(Cell direction) => guide != 0 && !proposed.Contains(cell + direction) ||
                direction.x > 0 || direction.x == 0 && direction.y > 0;
            var directions = HexGrid.Directions;
            for (int i = 0; i < directions.Length; i++)
            {
                var dir = directions[i];
                var next = cell + dir;
                if (Extension(next))
                {
                    bool draw = Draw(dir);
                    branches.Add((map.CellPosition(next), draw, false));
                    if (!erase && draw && anchored && model.TryTrailAnchor(next, out var otherAnchor))
                        CloseSeam(start, map.CellPosition(next), join, Local(otherAnchor));
                    // Three adjacent paved hexes form a tiny triangular island between
                    // the strips. Cover it once, from the node drawing both branches.
                    var other = directions[(i + 1) % directions.Length];
                    if (!erase && draw && Draw(other) && Extension(cell + other))
                    {
                        PavingTriangle(start, map.CellPosition(cell + other), map.CellPosition(next));
                    }
                }
            }
            if (anchored) branches.Add((join, true, true));
            Paint(start, guide, erase);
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
            a.y = b.y = c.y = SandHeight;
            int n = vertices.Count;
            Vertex(Sand, a); Vertex(Sand, b); Vertex(Sand, c);
            faces[0].Add(n);
            faces[0].Add(n + (area > 0 ? 1 : 2));
            faces[0].Add(n + (area > 0 ? 2 : 1));
        }

        void Approach(Cell access, Vector3 door, int guide)
        {
            var start = Local(model.RoadPoint(access));
            var end = Local(door);
            end.y = start.y;
            if ((start - end).sqrMagnitude < .01f) return;
            branches.Clear();
            // A flat termination keeps the paving outside the gate and under the deck.
            branches.Add((end, true, false));
            Paint(start, guide);
        }

        void Paint(Vector3 start, int guide, bool erase = false)
        {
            // Keep the rims below the original sand at .038 so no line cuts across a join.
            if (guide == 0)
            {
                Layer(Rim, Edge, .018f);
                Layer(Ivory, Width + .1f, .029f);
            }
            else Layer(guide, Edge, .033f);
            if (!erase) Layer(Sand, Width, SandHeight);

            void Layer(int color, float width, float y)
            {
                Disc(color, start, width, y);
                for (int i = 0; i < branches.Count; i++)
                {
                    var (end, draw, cap) = branches[i];
                    if (draw) Stripe(color, start, end, width, y);
                    if (cap) Disc(color, end, width, y);
                    for (int j = 0; j < i; j++)
                        RoundCorner(start, end, branches[j].end, color, width, y);
                }
            }
        }

        // Round the inside of turns between hex centres. The outside follows the node disc.
        void RoundCorner(Vector3 point, Vector3 a, Vector3 b, int color, float width, float y)
        {
            a -= point;
            b -= point;
            float length = Mathf.Min(a.magnitude, b.magnitude);
            a.Normalize(); b.Normalize();
            float dot = Vector3.Dot(a, b);
            if (dot < -.96f || dot > .68f) return;
            if (Vector3.Cross(a, b).y < 0) (a, b) = (b, a);
            var offset = (a + b).normalized * (width / Mathf.Sqrt(.5f * (1 - dot)));
            float reach = Mathf.Min(.83f, length - Vector3.Dot(offset, a));
            if (reach < .1f) return;
            var corner = point + offset;
            corner.y = y;
            var f = Indices(color);
            int n = vertices.Count;
            Vertex(color, corner);
            for (int i = 0; i <= 5; i++)
            {
                float t = i * .2f, s = 1 - t;
                Vertex(color, corner + (a * (s * s) + b * (t * t)) * reach);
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

        internal void ShowRoad(Cell cell, bool valid, bool erase)
        {
            model.ClearMask();
            HideGhost();
            if (!valid) Marker(cell, Red);
            else
            {
                if (!erase) model.MaskPaving(cell);
                int color = erase ? Gold : Mint;
                Pave(cell, color, erase);
                var centre = map.CellPosition(cell);
                var x = Vector3.right * .41f;
                var z = Vector3.forward * .41f;
                Stripe(color, centre - x, centre + x, .093f, GuideHeight);
                if (!erase) Stripe(color, centre - z, centre + z, .093f, GuideHeight);
            }
            Flush(hint);
        }

        internal void Show(ZooPlacement.Plan plan)
        {
            model.ClearMask();
            int color = plan.valid || plan.problem == ZooPlacement.Problem.NoChange ? Mint : Red;
            foreach (var c in plan.cells) Marker(c, color);
            if (plan.valid && !plan.item.IsDecoration)
            {
                proposed.UnionWith(plan.connection);
                foreach (var c in plan.connection)
                {
                    model.MaskPaving(c);
                    Pave(c, Gold);
                }
                proposed.Clear();
                var entry = plan.item;
                if (entry.facility)
                    foreach (var cell in plan.cells)
                        if (!entry.initialCells.Contains(cell)) model.MaskPaving(cell);
                // Returning home restores the original entrance without a spur.
                bool moved = plan.position != entry.home || plan.turns != 0;
                if (moved && entry.facility)
                {
                    // Short entrances are extended into the neighbouring tile on a move.
                    var door = plan.position + plan.rotation * entry.door;
                    if (model.CellAt(door) != plan.access)
                        door = plan.position + plan.rotation * entry.door.normalized * (map.hexRadius * 1.73f);
                    Approach(plan.access, door, Gold);
                }
                else if (moved)
                {
                    var gate = entry.root.Find("Gate");
                    if (gate) Approach(plan.access, gate.position + (plan.position - entry.Position), Gold);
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
                CopyVisuals(item.root);
                foreach (var rail in item.rails) CopyVisuals(rail);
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
        internal void Clear() { model.ClearMask(); hint.Clear(); HideGhost(); }

        internal void Dispose()
        {
            model.ClearMask();
            if (ghost) Object.Destroy(ghost.gameObject);
            if (layout)
                foreach (var filter in layout.paths.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh == hint || filter.sharedMesh == roads) Object.Destroy(filter.gameObject);
            Object.Destroy(hint);
            Object.Destroy(roads);
        }
    }
}
