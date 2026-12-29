using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Local to 01_Harbor. Both aprons are built on the same grid as the promenade.
    internal sealed partial class ZooLanding : IDisposable
    {
        internal const float PassengerX = -9f, CargoX = 9f, Deck = .2f;
        const float Shore = -22.59f, Row = .625f;
        internal const float DockZ = Shore - 48 * Row;
        internal static readonly Vector3 RampTop = new Vector3(PassengerX, Deck + .028f, DockZ + .94f);
        internal static readonly Vector3 CargoRampTop = new Vector3(CargoX, Deck + .028f, DockZ + .94f);
        internal static readonly Vector3 Approach = new Vector3(-1.18f, Deck, -48.30f);
        internal static readonly Vector3 Counter = new Vector3(.08f, Deck + .015f, -44.25f);
        internal static readonly Vector3 Booth = new Vector3(1.39f, Deck, -44.25f);
        internal static readonly Vector3 Queue = new Vector3(-9.68f, Deck, -46.26f);
        internal static readonly Vector3 ExitTurn = new Vector3(-1.50f, Deck, -44.36f);
        internal const float QueueStep = .83f, QueueDepth = .85f;
        // Keep the promenading visitors and the painted directions on the same axes.
        internal const float LaneX = 1.22f, QuayEnd = -41.15f, ShoreEnd = -22.7f;
        const int Cream = 0xFFF1C9, Gold = 0xFFBC38, Navy = 0x173F53, Teal = 0x168D96, Coral = 0xF04C36;

        readonly Mesh fixedMesh, rampMesh;
        readonly Transform ramp, cargoRamp;
        Vector3 loweredFoot;

        internal static ZooLanding Create(Transform harbor)
        {
            var pier = harbor.Find("Pier");
            if (!pier || !pier.TryGetComponent<MeshRenderer>(out var surface)) return null;
            var paint = surface.sharedMaterial;
            if (!paint || !(paint.GetTexture("_BaseMap") is Texture2D palette) || !palette.isReadable) return null;
            var result = new ZooLanding(harbor, paint, palette);
            // The legacy mesh is a single baked combination of planks, posts and ropes.
            // The upper deck replaces it in full so no old post sticks through a walkway.
            surface.enabled = false;
            foreach (var old in pier.GetComponents<BoxCollider>()) old.enabled = false;
            return result;
        }

        ZooLanding(Transform harbor, Material material, Texture2D palette)
        {
            // Match the existing low-poly dock. Reuse its palette and batch all static detail into one draw.
            var b = new Builder(palette);
            b.Terminal();
            fixedMesh = b.Finish(harbor, material, "Ticket lane", out _);

            for (int i = 0; i < docks.Length; i++)
            {
                b.Marina(i + 1);
                docks[i] = b.Finish(harbor, material, "Breakwater " + (i + 1), out sections[i]);
            }

            // Share the hinged ramp mesh, but allow independent boarding at both berths.
            b.Box(new Vector3(0, -.062f, -.5f), 1.54f, .091f, 1, Navy);
            for (int i = 0; i < 7; ++i)
                b.Box(new Vector3(0, -.012f, -(i + .5f) / 7), 1.49f, .039f, .126f, i % 2 == 0 ? Cream : 0xFFE4AA);
            foreach (int side in new[] { -1, 1 })
                b.Box(new Vector3(.724f * side, .029f, -.5f), .073f, .094f, 1, Gold);
            rampMesh = b.Finish(harbor, material, "Gangway", out ramp);
            ramp.localPosition = RampTop;
            ramp.gameObject.SetActive(false);
            cargoRamp = UnityEngine.Object.Instantiate(ramp, harbor, false);
            cargoRamp.name = "Cargo gangway";
            cargoRamp.localPosition = CargoRampTop;
            PreparePier(harbor);
        }

        static void PreparePier(Transform harbor)
        {
            // Move the old cargo props away from the new waiting line. They stay on the
            // cargo side of the hall and leave an unobstructed path to the unloading ramp.
            var decor = harbor.Find("Decorations");
            if (!decor) return;
            foreach (Transform prop in decor)
            {
                var p = prop.localPosition;
                if (prop.name == "Buoys") prop.localPosition = Vector3.back * 24;
                if (p.x >= 0 || p.x < -11 || (prop.name != "barrel" && !prop.name.StartsWith("crate_", StringComparison.Ordinal))) continue;
                prop.localPosition = new Vector3(p.x + 11.65f, p.y, p.z - .78f);
            }
        }

        static void Hinge(Transform bridge, bool lowered, Vector3 foot)
        {
            if (!bridge) return;
            if (lowered)
            {
                var delta = bridge.localPosition - foot;
                bridge.localRotation = Quaternion.LookRotation(delta);
                bridge.localScale = new Vector3(1, 1, delta.magnitude);
            }
            if (bridge.gameObject.activeSelf != lowered) bridge.gameObject.SetActive(lowered);
        }

        internal void SetGangway(bool lowered, Vector3 foot)
        {
            if (ramp && ramp.gameObject.activeSelf == lowered && (!lowered || loweredFoot == foot)) return;
            loweredFoot = foot;
            Hinge(ramp, lowered, foot);
        }
        internal void SetCargoGangway(bool lowered, Vector3 foot) => Hinge(cargoRamp, lowered, foot);
        public void Dispose()
        {
            foreach (var mesh in docks) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(fixedMesh);
            UnityEngine.Object.Destroy(rampMesh);
        }

        sealed partial class Builder
        {
            readonly List<Vector3> points = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> triangles = new List<int>();
            readonly List<Bounds> surfaces = new List<Bounds>();
            readonly Dictionary<int, Vector2> colors = new Dictionary<int, Vector2>();

            public Builder(Texture2D palette)
            {
                var pixels = palette.GetPixels32();
                for (int i = 0; i < pixels.Length; ++i)
                {
                    var c = pixels[i];
                    colors[(c.r << 16) | (c.g << 8) | c.b] = new Vector2(
                        (i % palette.width + .5f) / palette.width, (i / palette.width + .5f) / palette.height);
                }
            }

            void Face(int color, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
            {
                int n = points.Count;
                colors.TryGetValue(color, out var tint);
                points.Add(a); points.Add(b); points.Add(c);
                uv.Add(tint); uv.Add(tint); uv.Add(tint);
                triangles.Add(n); triangles.Add(n + 1); triangles.Add(n + 2);
                if (!d.HasValue) return;
                points.Add(d.Value); uv.Add(tint);
                triangles.Add(n); triangles.Add(n + 2); triangles.Add(n + 3);
            }

            void Beam(Vector3 a, Vector3 b, float width, float height, int color)
            {
                var x = (b - a).normalized;
                var z = Vector3.Cross(x, Mathf.Abs(x.y) > .95f ? Vector3.forward : Vector3.up).normalized * (width * .5f);
                var y = Vector3.Cross(z, x).normalized * (height * .5f);
                Face(color, a-y-z, a-y+z, a+y+z, a+y-z);
                Face(color, b-y-z, b+y-z, b+y+z, b-y+z);
                Face(color, a+y-z, a+y+z, b+y+z, b+y-z);
                Face(color, a-y+z, a-y-z, b-y-z, b-y+z);
                Face(color, a-y-z, a+y-z, b+y-z, b-y-z);
                Face(color, a-y+z, b-y+z, b+y+z, a+y+z);
            }

            public void Box(Vector3 center, float w, float h, float depth, int color)
            {
                var edge = Vector3.right * (w * .5f);
                Beam(center - edge, center + edge, depth, h, color);
            }

            public void Disc(Vector3 p, float r, int color)
            {
                Vector3 Rim(float angle) => p + new Vector3(Mathf.Cos(angle) * r, 0, Mathf.Sin(angle) * r);
                const float step = Mathf.PI / 6;
                for (int i = 0; i < 12; ++i) Face(color, p, Rim((i + 1) * step), Rim(i * step));
            }

            public void Arrow(Vector3 p, int direction, int color)
            {
                for (int side = -1; side <= 1; side += 2)
                    Beam(p + new Vector3(side * .29f, 0, -.12f * direction), p + Vector3.forward * (.13f * direction), .112f, .015f, color);
            }

            public void Railing(params Vector3[] bases)
            {
                for (int i = 0; i < bases.Length; ++i)
                {
                    var p = bases[i];
                    Box(p + .044f * Vector3.up, .24f, .088f, .24f, Navy);
                    Box(p + .33f * Vector3.up, .104f, .6f, .104f, Teal);
                    Box(p + .59f * Vector3.up, .15f, .14f, .15f, Gold);
                    if (i == 0) continue;
                    Vector3 Rope(float t) => Vector3.Lerp(bases[i - 1], p, t) + Vector3.up * (.5f - .12f * Mathf.Sin(t * Mathf.PI));
                    for (int j = 0; j < 6; ++j) Beam(Rope(j / 6f), Rope((j + 1) / 6f), .063f, .063f, Cream);
                }
            }

            public void BoardingSign(Vector3 p)
            {
                Box(p + Vector3.up * .65f, .13f, 1.3f, .13f, Navy);
                var center = p + Vector3.up * 1.36f;
                Box(center, 1.44f, .91f, .14f, Cream);
                Box(center - .08f * Vector3.forward, 1.35f, .82f, .04f, Navy);
                var icon = center - .12f * Vector3.forward;
                Box(icon + Vector3.up * .045f, .58f, .28f, .05f, Cream);
                Box(icon + Vector3.up * .24f, .75f, .092f, .07f, Coral);
                Box(icon - Vector3.up * .17f, .83f, .16f, .05f, Gold);
                for (int i = -1; i <= 1; i++)
                    Box(icon + new Vector3(.18f * i, .052f, -.035f), .105f, .135f, .034f, Teal);
            }

            public Mesh Finish(Transform parent, Material material, string label, out Transform t)
            {
                var mesh = new Mesh { name = label };
                mesh.SetVertices(points);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                t = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                t.SetParent(parent, false);
                t.GetComponent<MeshFilter>().sharedMesh = mesh;
                t.GetComponent<MeshRenderer>().sharedMaterial = material;
                // Placement-mode taps follow the real deck, including the gap between
                // the berths. An inactive expansion also disables its two colliders.
                foreach (var surface in surfaces)
                {
                    var hit = t.gameObject.AddComponent<BoxCollider>();
                    hit.center = surface.center;
                    hit.size = surface.size;
                }
                surfaces.Clear();
                points.Clear(); uv.Clear(); triangles.Clear();
                return mesh;
            }
        }
    }
}
