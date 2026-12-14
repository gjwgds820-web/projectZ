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
        readonly List<int>[] faces = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        const int Sand = 0, Rim = 1, Mint = 2, Red = 3, Gold = 4;
        Transform ghost;
        ZooPlacement.Item source;

        internal ZooPlacementOverlay(ZooMap map, ZooPlacement model)
        {
            this.map = map;
            this.model = model;
            layout = map.GetComponent<ZooLayout>();
            roads = MakeSurface("Visitor extensions");
            hint = MakeSurface("Placement guide");
        }

        Mesh MakeSurface(string name)
        {
            var surface = new GameObject(name, typeof(MeshRenderer), typeof(MeshFilter));
            surface.transform.SetParent(layout.paths, false);
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { layout.pathSurface, layout.pathEdge, layout.allowed, layout.blocked, layout.route };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            return mesh;
        }

        void Flush(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.subMeshCount = faces.Length;
            for (int i = 0; i < faces.Length; i++)
            {
                mesh.SetTriangles(faces[i], i, false);
                faces[i].Clear();
            }
            mesh.RecalculateBounds();
            vertices.Clear();
        }

        void Quad(int color, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var f = faces[color];
            int n = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            f.Add(n); f.Add(n + 1); f.Add(n + 2);
            f.Add(n); f.Add(n + 2); f.Add(n + 3);
        }

        void Stripe(int color, Vector3 a, Vector3 b, float width, float y)
        {
            a.y = b.y = y;
            var right = Vector3.Cross(Vector3.up, (b - a).normalized) * width;
            Quad(color, a - right, b - right, b + right, a + right);
        }

        void Ring(int color, Vector3 centre, float outer, float inner, float y, int count = 6)
        {
            centre.y = y;
            Vector3 Corner(int i) => count == 6 ? HexGrid.Corner(i, 1, map.orientation) :
                Quaternion.Euler(0, -360f * i / count, 0) * Vector3.right;
            for (int i = 0; i < count; i++)
            {
                var a = Corner(i);
                var b = Corner(i + 1);
                Quad(color, centre + a * inner, centre + a * outer, centre + b * outer, centre + b * inner);
            }
        }

        Vector3 Local(Vector3 point) => map.transform.InverseTransformPoint(point);

        internal void Rebuild()
        {
            foreach (var cell in model.Roads)
            {
                var start = map.CellPosition(cell);
                Ring(Rim, start, 1.19f, 0, .065f, 16);
                Ring(Sand, start, 1.04f, 0, .074f, 16);
                float distance = float.MaxValue;
                Vector3 join = default;
                foreach (var dir in HexGrid.Directions)
                {
                    var next = cell + dir;
                    if (!model.IsRoad(next)) continue;
                    var target = Local(model.RoadPoint(next));
                    if (!model.IsAdded(next))
                    {
                        float d = (target - start).sqrMagnitude;
                        if (d < distance) { distance = d; join = target; }
                        continue;
                    }
                    if (dir.x < 0 || dir.x == 0 && dir.y < 0) continue;
                    Segment(start, target);
                }
                if (distance < float.MaxValue) Segment(start, join);
            }
            // Finish the approach at the moved entrance instead of the centre of its road tile.
            foreach (var item in model.Items)
            {
                if (!model.Changed(item)) continue;
                var door = item.facility ? item.facility.accessPoint : item.root.Find("Gate");
                if (door) Segment(Local(model.RoadPoint(model.DoorCell(item))), Local(door.position));
            }
            Flush(roads);
        }

        void Segment(Vector3 start, Vector3 target)
        {
            if ((start - target).sqrMagnitude < .01f) return;
            Stripe(Rim, start, target, 1.19f, .065f);
            Stripe(Sand, start, target, 1.04f, .074f);
            Ring(Sand, target, 1.04f, 0, .074f, 16);
            for (int i = 1; i < 5; i++)
            {
                var p = Vector3.Lerp(start, target, i * .2f);
                p += Vector3.Cross(Vector3.up, (target - start).normalized) * (i % 2 == 0 ? .48f : -.23f);
                Ring(Rim, p, i == 2 ? .105f : .072f, 0, .08f);
            }
        }

        void Marker(Cell cell, int color, float radius = .96f)
        {
            Ring(color, map.CellPosition(cell), map.hexRadius * radius, map.hexRadius * (radius - .095f), .16f);
        }

        internal void ShowRoad(Cell cell, bool valid, bool erase)
        {
            HideGhost();
            int color = !valid ? Red : erase ? Gold : Mint;
            Marker(cell, color);
            if (valid)
            {
                foreach (var dir in HexGrid.Directions)
                    if (model.IsRoad(cell + dir))
                        Stripe(color, map.CellPosition(cell), Local(model.RoadPoint(cell + dir)), .14f, .14f);
            }
            Flush(hint);
        }

        internal void Show(ZooPlacement.Plan plan)
        {
            int color = plan.valid || plan.problem == ZooPlacement.Problem.NoChange ? Mint : Red;
            foreach (var c in plan.cells) Marker(c, color);
            foreach (var c in plan.connection) Marker(c, Gold, .76f);
            var access = map.CellPosition(plan.access);
            Ring(Gold, access, .73f, .35f, .24f, 12);
            Stripe(Gold, Local(plan.position), access, .13f, .23f);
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
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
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
        internal void Clear() { hint.Clear(); HideGhost(); }

        internal void Dispose()
        {
            if (ghost) Object.Destroy(ghost.gameObject);
            if (layout)
                foreach (var filter in layout.paths.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh == hint || filter.sharedMesh == roads) Object.Destroy(filter.gameObject);
            Object.Destroy(hint);
            Object.Destroy(roads);
        }
    }
}
