using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Points are local to 01_Harbor. The quay is 20 cm high, the promenade 19 cm.
    internal sealed partial class ZooLanding : IDisposable
    {
        internal const float Extension = 3.2f;
        internal static readonly Vector3 RampTop = new Vector3(-1f, .236f, -51.65f);
        internal static readonly Vector3 Approach = new Vector3(-.25f, .212f, -46.42f);
        internal static readonly Vector3 Counter = new Vector3(.08f, .215f, -44.25f);
        internal static readonly Vector3 Booth = new Vector3(1.39f, .192f, -44.25f);
        internal static readonly Vector3 Queue = new Vector3(-3.02f, .215f, -47.32f);
        // Keep the promenading visitors and the painted directions on the same axes.
        internal const float LaneX = 1.22f, QuayEnd = -41.15f, ShoreEnd = -22.7f;
        const int Cream = 0xFFF1C9, Gold = 0xFFBC38, Navy = 0x173F53, Teal = 0x168D96, Coral = 0xF04C36;

        readonly Mesh fixedMesh, rampMesh;
        readonly Transform ramp;
        Vector3 lastFoot;

        internal static ZooLanding Create(Transform harbor)
        {
            var pier = harbor.Find("Pier");
            if (!pier || !pier.TryGetComponent<MeshRenderer>(out var surface)) return null;
            var paint = surface.sharedMaterial;
            if (!paint || !(paint.GetTexture("_BaseMap") is Texture2D palette) || !palette.isReadable) return null;
            return new ZooLanding(harbor, paint, palette);
        }

        ZooLanding(Transform harbor, Material material, Texture2D palette)
        {
            // Match the existing low-poly dock. Reuse its palette and batch all static detail into one draw.
            var b = new Builder(palette);
            b.Railing(new Vector3(-.21f, .2f, -48.25f), new Vector3(.54f, .2f, -46.69f), new Vector3(.86f, .2f, -45.51f));
            b.Railing(new Vector3(-.96f, .2f, -46.51f), new Vector3(-.76f, .19f, -44.85f), new Vector3(-.73f, .19f, -42.91f));
            b.Disc(Counter, .57f, Cream);
            b.Disc(Counter + Vector3.up * .004f, .49f, Teal);
            b.Disc(Counter + new Vector3(0, .008f, -.092f), .176f, Cream);
            for (int i = -1; i <= 1; ++i)
                b.Disc(Counter + new Vector3(.20f * i, .008f, .19f - .09f * Mathf.Abs(i)), .083f, Cream);
            b.Arrow(new Vector3(-.55f, .218f, -47.30f), 1, Cream);
            b.Arrow(new Vector3(-.09f, .218f, -45.67f), 1, Cream);
            b.CentralWalk();
            b.ArrivalApron();

            // Outbound passengers wait to the west, clear of the incoming ticket line.
            for (int i = 0; i < 10; ++i)
                foreach (int side in new[] { -1, 1 })
                {
                    var p = Queue + new Vector3(-.83f * i, 0, side * .54f);
                    b.Box(p, .59f, .014f, .088f, i % 2 == 0 ? Cream : Gold);
                }
            b.BoardingSign(Queue + new Vector3(-.42f, 0, .92f));
            fixedMesh = b.Finish(harbor, material, "Ticket lane", out _);

            for (int i = 0; i < docks.Length; i++)
            {
                b.Marina(i + 1);
                docks[i] = b.Finish(harbor, material, "Breakwater " + (i + 1), out sections[i]);
            }

            // A single hinged gangway fits all three deck heights and retracts at departure.
            b.Box(new Vector3(0, -.062f, -.5f), 1.54f, .091f, 1, Navy);
            for (int i = 0; i < 7; ++i)
                b.Box(new Vector3(0, -.012f, -(i + .5f) / 7), 1.49f, .039f, .126f, i % 2 == 0 ? 0xFCC475 : 0xD39157);
            foreach (int side in new[] { -1, 1 })
                b.Box(new Vector3(.724f * side, .029f, -.5f), .073f, .094f, 1, Gold);
            rampMesh = b.Finish(harbor, material, "Gangway", out ramp);
            ramp.localPosition = RampTop;
            ramp.gameObject.SetActive(false);
        }

        internal void SetGangway(bool lowered, Vector3 foot)
        {
            if (!ramp) return;
            if (lowered && foot != lastFoot)
            {
                lastFoot = foot;
                var delta = RampTop - foot;
                ramp.localRotation = Quaternion.LookRotation(delta);
                ramp.localScale = new Vector3(1, 1, delta.magnitude);
            }
            if (ramp.gameObject.activeSelf != lowered) ramp.gameObject.SetActive(lowered);
        }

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

            public void CentralWalk()
            {
                // Landing.asset has 5.2 m wide planks at y=.19. Flush inlaid pavers
                // leave both boarding lanes clear and meet the existing entrance road.
                const float start = -43.72f, end = -22.58f, top = .204f;
                void Strip(float left, float right, float from, float to, int tint)
                {
                    Face(tint, new Vector3(left, top, from), new Vector3(left, top, to),
                        new Vector3(right, top, to), new Vector3(right, top, from));
                }
                const int rows = 30;
                const float step = (end - start) / rows;
                for (int i = 0; i < rows; ++i)
                {
                    float z = start + step * i, joint = i % 2 == 0 ? .146f : -.146f;
                    Strip(-.492f, joint - .009f, z, z + step - .018f, i % 3 == 0 ? 0xFFE4AA : 0xFAD28F);
                    Strip(joint + .009f, .492f, z, z + step - .018f, i % 3 == 2 ? 0xFAD28F : 0xF4C886);
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = side * .55f;
                    Strip(edge - .047f, edge + .047f, start, end, Cream);
                    for (int i = 0; i < 3; ++i)
                    {
                        var center = new Vector3(side * LaneX, top, Mathf.Lerp(QuayEnd, ShoreEnd, .05f + .40f * i));
                        Disc(center, .50f, Cream);
                        Disc(center + Vector3.up * .006f, .44f, side > 0 ? Teal : Coral);
                        Arrow(center + Vector3.up * .023f, side, Cream);
                    }
                }
                // A short bevel bridges the height change from the last plank to the path.
                Face(0xFAD28F, new Vector3(-.60f, top, end), new Vector3(-.86f, .05f, -22.22f),
                    new Vector3(.86f, .05f, -22.22f), new Vector3(.60f, top, end));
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
                points.Clear(); uv.Clear(); triangles.Clear();
                return mesh;
            }
        }
    }
}
