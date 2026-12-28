using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // The authored path meshes are also the source of navigation and placement
    // anchors. Leave them in place and replace only their visible surface.
    internal sealed class ZooParkPaving : IDisposable
    {
        readonly List<MeshRenderer> hidden = new();
        readonly List<V> centres = new();
        readonly GameObject surface;
        readonly Mesh mesh;
        internal readonly Material Stone;

        internal ZooParkPaving(ZooMap map, bool hasAuthoredRoads = true)
        {
            var layout = map.GetComponent<ZooLayout>();
            var road = layout.paths.Find("MainRoad");
            var walks = layout.paths.Find("Walkway");
            var plaza = layout.paths.Find("Plaza");
            if (!walks) return;
            Stone = MakeStone(walks.GetComponent<MeshRenderer>().sharedMaterial);
            if (!hasAuthoredRoads || !road || !plaza) return;

            var paving = new Paving();
            if (!paving.Read(road, map.transform, centres) || !paving.Read(walks, map.transform, centres)) return;
            V fountain = map.transform.InverseTransformPoint(layout.decorations.Find("Fountain").position);
            mesh = paving.Build(fountain);
            // Kept outside layout.paths so rebuilding the placement index still
            // reads exactly the same vertices as it did before the new finish.
            surface = new GameObject("Park promenades", typeof(MeshRenderer), typeof(MeshFilter));
            surface.transform.SetParent(map.transform, false);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { walks.GetComponent<MeshRenderer>().sharedMaterial, Stone };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var path in new[] { road, walks, plaza })
            {
                var source = path.GetComponent<MeshRenderer>();
                if (!source.enabled) continue;
                hidden.Add(source);
                source.enabled = false;
            }
        }

        // Reuse the same spline samples and joining distance as ZooWalkways.
        // A diagonal approach can otherwise leave the outer lane on grass.
        internal bool TryApproach(V deck, out V join)
        {
            join = default;
            float best = float.PositiveInfinity;
            foreach (var point in centres)
            {
                float x = point.x - deck.x, z = point.z - deck.z;
                float d = x*x + z*z;
                if (d >= best) continue;
                best = d;
                join = point;
            }
            return best > .01f && best <= 2.1f * 2.1f;
        }

        public void Dispose()
        {
            foreach (var source in hidden)
                if (source) source.enabled = true;
            if (surface) Object.Destroy(surface);
            if (mesh) Object.Destroy(mesh);
            ReleaseStone(Stone);
        }

        // A single continuous bond across turns, approach ramps and even the
        // curved walks of an older park. Rebuilding a junction never moves a joint.
        internal static Vector2 StoneUV(V p) => new Vector2(.8660254f*p.x - .5f*p.z, .5f*p.x + .8660254f*p.z) / 4.8f;

        // Build the seamless tile once per map. Mipmaps let the fine mortar
        // and bevels blend into an even, warm tone in the island overview.
        internal static Material MakeStone(Material park, ZooPathStyle style = ZooPathStyle.Sandstone)
        {
            const int size = 256, rise = 32;
            var pixels = new Color32[size * size];
            var random = new System.Random(827);
            var tones = style switch
            {
                ZooPathStyle.Terracotta => new[] { 0xCD7150, 0xDB8461, 0xD47A56, 0xCB704D, 0xDF8762, 0xCF754D },
                ZooPathStyle.Staff => new[] { 0x698BA0, 0x7596A7, 0x7696AA, 0x6C8CA2, 0x708EA3, 0x7D9BAD },
                _ => new[] { 0xE9B87A, 0xEABF85, 0xF2C489, 0xEBB677, 0xF1BE80, 0xF6C887 }
            };
            var mortar = ExhibitPaint.Tint(style switch
            {
                ZooPathStyle.Terracotta => 0xA95339, ZooPathStyle.Staff => 0x4B657C, _ => 0xCF965C
            });
            var light = ExhibitPaint.Tint(style == ZooPathStyle.Staff ? 0xC6E2E9 : 0xFFF1BF);
            for (int row = 0; row < size/rise; row++)
            {
                int start = row % 2 == 0 ? 0 : 26;
                for (int block = 0; block < 5; block++)
                {
                    int end = block == 4 ? size + (row % 2 == 0 ? 0 : 26) : start + random.Next(46, 56);
                    Color32 stone = ExhibitPaint.Tint(tones[random.Next(tones.Length)]);
                    var shade = Color32.Lerp(stone, mortar, .55f);
                    var bevel = Color32.Lerp(stone, light, .5f);
                    int width = end-start;
                    for (int v = 0; v < rise; v++)
                    for (int u = 0; u < width; u++)
                    {
                        int dx = Math.Min(u, width - 1 - u), dy = Math.Min(v, rise - 1 - v);
                        int edge = Math.Min(Math.Min(dx, dy), dx + dy - 3);
                        pixels[(row*rise + v)*size + ((u + start) % size)] =
                            edge <= 0 ? mortar : edge > 2 ? stone : v < 3 || u >= width-3 ? shade : bevel;
                    }
                    start = end;
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Park paving " + style, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            var material = new Material(park) { name = "Garden flagstones " + style };
            material.SetTexture("_BaseMap", texture);
            return material;
        }

        internal static void ReleaseStone(Material material)
        {
            if (!material) return;
            Object.Destroy(material.GetTexture("_BaseMap"));
            Object.Destroy(material);
        }

        static float Cross(V a, V b) => a.x*b.z - a.z*b.x;

        // Follow an actual curb, not the tangent of a single spline sample.
        static V Along(IReadOnlyList<V> edge, int span, int step, V point, float distance)
        {
            for (int i = step > 0 ? span+1 : span; i >= 0 && i < edge.Count; i += step)
            {
                float length = (edge[i]-point).magnitude;
                if (length >= distance) return V.Lerp(point, edge[i], distance / length);
                point = edge[i];
                distance -= length;
            }
            return point;
        }

        // Each curb meets many short road edges during a placement preview.
        // Reject whole runs before testing their individual line segments.
        internal sealed class EdgeIndex
        {
            internal const int Run = 8;
            readonly List<(V min, V max)> blocks = new();

            internal void Build(List<V> points)
            {
                blocks.Clear();
                for (int i = 0; i < points.Count-1; i += Run)
                {
                    V low = points[i], high = low;
                    int end = Math.Min(i + Run, points.Count-1);
                    for (int j = i + 1; j <= end; ++j)
                    {
                        low = V.Min(low, points[j]);
                        high = V.Max(high, points[j]);
                    }
                    blocks.Add((low, high));
                }
            }

            internal bool Outside(int segment, V low, V high)
            {
                var (min, max) = blocks[segment / Run];
                return min.x > high.x || max.x < low.x || min.z > high.z || max.z < low.z;
            }
        }

        internal static void Join(IReadOnlyList<V> a, V[] b, Action<V, V, V> fillet, EdgeIndex index = null)
        {
            V low = b[0], high = b[0];
            foreach (V p in b)
            {
                low = V.Min(low,p);
                high = V.Max(high,p);
            }
            for (int i = 0; i < a.Count-1; ++i)
            {
                if (index != null && i % EdgeIndex.Run == 0 && index.Outside(i, low, high))
                {
                    i += EdgeIndex.Run - 1;
                    continue;
                }
                // Most spans never enter the bounds of the other promenade.
                V min = V.Min(a[i],a[i+1]), max = V.Max(a[i],a[i+1]);
                if (min.x > high.x || max.x < low.x || min.z > high.z || max.z < low.z) continue;
                V u = a[i+1] - a[i];
                for (int j = 0; j < b.Length-1; ++j)
                {
                    V delta = b[j] - a[i], v = b[j+1] - b[j];
                    float determinant = Cross(u,v);
                    if (Mathf.Abs(determinant) < .00001f) continue;
                    float t = Cross(delta,v) / determinant, s = Cross(delta,u) / determinant;
                    if (t < 0 || t >= 1 || s < 0 || s >= 1) continue;

                    // Fill only the exterior wedge between the two curbs.
                    V corner = a[i] + u*t;
                    int sign = determinant > 0 ? 1 : -1;
                    float cosine = -V.Dot(u.normalized, v.normalized);
                    float reach = Mathf.Clamp(.88f + cosine*.54f, .38f, 1.3f);
                    V start = Along(a, i, -sign, corner, reach);
                    V end = Along(b, j, sign, corner, reach);
                    fillet(corner, start, end);
                }
            }
        }

        // Temporary construction data, released after the single static mesh is uploaded.
        sealed class Paving
        {
            const float SandHeight = .038f;
            readonly List<List<(V centre, V half)>> strips = new();
            readonly List<V> vertices = new(5000);
            readonly List<Vector2> uv = new(5000);
            readonly List<int> edgeIndices = new(13000), stoneIndices = new(5000);
            Vector2 swatch;
            bool stone;

            // ZooWalkways reads these same sand quads. Discard the old end discs
            // and painted flecks, retaining the original curved cross-sections.
            internal bool Read(Transform path, Transform root, List<V> centres)
            {
                var source = path.GetComponent<MeshFilter>().sharedMesh;
                var v = source.vertices;
                var t = source.triangles;
                var local = root.worldToLocalMatrix * path.localToWorldMatrix;
                List<(V centre, V half)> strip = null;
                (V centre, V half) Section(int left, int right)
                {
                    V a = local.MultiplyPoint3x4(v[left]), b = local.MultiplyPoint3x4(v[right]);
                    return ((a+b)*.5f, (a-b)*.5f);
                }
                for (int i = 0; i+5 < t.Length; i += 3)
                {
                    if (t[i] != t[i+3] || t[i+2] != t[i+4] || Mathf.Abs(v[t[i]].y - SandHeight) > .001f) continue;
                    var start = Section(t[i], t[i+5]);
                    if (strip == null || (strip[^1].centre - start.centre).sqrMagnitude > .0001f)
                    {
                        strip = new() { start };
                        strips.Add(strip);
                        centres.Add(start.centre);
                    }
                    var end = Section(t[i+1], t[i+2]);
                    strip.Add(end);
                    centres.Add(end.centre);
                    i += 3;
                }
                return strip != null;
            }

            internal Mesh Build(V fountain)
            {
                // Park_Palette's first row. Edges stay below the full-width sand
                // so no border is ever drawn across an intersecting route.
                Layer(.25f, .012f, 0);
                Layer(.19f, .020f, 1);
                Layer(.045f, .030f, 4);
                stone = true;
                Layer(0, SandHeight, 2);
                stone = false;
                Plaza(fountain);
                var result = new Mesh { name = "Promenades and fountain plaza" };
                result.SetVertices(vertices);
                result.SetUVs(0, uv);
                result.subMeshCount = 2;
                result.SetTriangles(edgeIndices, 0);
                result.SetTriangles(stoneIndices, 1);
                result.RecalculateNormals();
                return result;
            }

            void Paint(int index) => swatch = new Vector2((index+.5f)/16f, .5f/16f);

            int Add(V point)
            {
                vertices.Add(point);
                uv.Add(stone ? StoneUV(point) : swatch);
                return vertices.Count - 1;
            }

            void Triangle(int a, int b, int c)
            {
                float area = Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (Mathf.Abs(area) < .000001f) return;
                var indices = stone ? stoneIndices : edgeIndices;
                indices.Add(a);
                indices.Add(area < 0 ? b : c);
                indices.Add(area < 0 ? c : b);
            }

            void Layer(float margin, float height, int color)
            {
                Paint(color);
                var borders = new List<V[]>();
                foreach (var strip in strips)
                {
                    int n = strip.Count;
                    // Orient both curbs with the walkable surface on their right.
                    var left = new V[n];
                    var right = new V[n];
                    for (int i = 0; i < n; ++i)
                    {
                        var (centre, half) = strip[i];
                        centre.y = height;
                        half += half.normalized * margin;
                        int a = Add(left[i] = centre + half);
                        int b = Add(right[n-1-i] = centre - half);
                        if (i == 0) continue;
                        Triangle(a-2, a, b);
                        Triangle(a-2, b, b-2);
                    }
                    foreach (var border in borders)
                    {
                        Join(left, border, Fillet);
                        Join(right, border, Fillet);
                    }
                    borders.Add(left);
                    borders.Add(right);
                    Cap(left[0], right[^1]);
                    Cap(right[0], left[^1]);
                }
            }

            void Cap(V left, V right)
            {
                V centre = (left+right)*.5f;
                // A terminating branch needs no disc where it meets another path.
                int touches = 0;
                foreach (var strip in strips)
                    foreach (var section in strip)
                        if ((section.centre-centre).sqrMagnitude < .001f && ++touches > 1) return;
                V half = left - centre;
                V end = V.Cross(half, V.up);
                int hub = Add(centre), previous = Add(left);
                for (int i = 1; i <= 12; ++i)
                {
                    float angle = i * Mathf.PI / 12;
                    int next = Add(centre + half * Mathf.Cos(angle) + end * Mathf.Sin(angle));
                    Triangle(hub, previous, next);
                    previous = next;
                }
            }

            void Fillet(V corner, V start, V end)
            {
                V bisector = (start + end)*.5f - corner;
                int hub = Add(corner - bisector*.36f), previous = Add(start);
                for (int k = 1; k <= 8; ++k)
                {
                    float f = k/8f;
                    int next = Add(V.Lerp(V.Lerp(start, corner, f), V.Lerp(corner, end, f), f));
                    Triangle(hub, previous, next);
                    previous = next;
                }
            }

            // Flush concentric stone courses instead of stacked discs and painted dots.
            void Plaza(V centre)
            {
                const int sides = 64;
                void Course(float outer, float inner, int color, float floor, float top)
                {
                    Paint(color);
                    int hub = inner == 0 ? Add(centre + V.up*top) : -1;
                    int first = vertices.Count;
                    for (int i = 0; i < sides; ++i)
                    {
                        float angle = i * (2 * Mathf.PI / sides);
                        V d = new V(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                        int a = Add(centre + d*outer + V.up*floor);
                        int b = inner == 0 ? hub : Add(centre + d*inner + V.up*top);
                        if (i == 0) continue;
                        if (inner == 0) Triangle(hub, a-1, a);
                        else { Triangle(a-2,a,b); Triangle(a-2,b,b-2); }
                    }
                    int last = vertices.Count-1;
                    if (inner == 0) Triangle(hub,last,first);
                    else { Triangle(last-1,first,first+1); Triangle(last-1,first+1,last); }
                }
                Course(3.84f,3.67f,5,.052f,.06f);
                Course(3.67f,3.49f,6,.06f,.068f);
                Course(3.49f,2.70f,7,.068f,.076f);
                Course(2.70f,2.48f,6,.076f,.084f);
                Course(2.48f,2.29f,8,.084f,.092f);
                Course(2.29f,1.62f,6,.092f,.1f);
                Course(1.62f,0,9,.1f,.1f);
            }
        }
    }
}
