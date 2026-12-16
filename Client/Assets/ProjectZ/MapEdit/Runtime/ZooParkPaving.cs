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
        readonly GameObject surface;
        readonly Mesh mesh;

        internal ZooParkPaving(ZooMap map)
        {
            var layout = map.GetComponent<ZooLayout>();
            var road = layout.paths.Find("MainRoad");
            var walks = layout.paths.Find("Walkway");
            var plaza = layout.paths.Find("Plaza");
            if (!road || !walks || !plaza) return;

            var paving = new Paving();
            if (!paving.Read(road, map.transform) || !paving.Read(walks, map.transform)) return;
            V fountain = map.transform.InverseTransformPoint(layout.decorations.Find("Fountain").position);
            mesh = paving.Build(fountain);
            // Kept outside layout.paths so rebuilding the placement index still
            // reads exactly the same vertices as it did before the new finish.
            surface = new GameObject("Park promenades", typeof(MeshRenderer), typeof(MeshFilter));
            surface.transform.SetParent(map.transform, false);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = walks.GetComponent<MeshRenderer>().sharedMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var path in new[] { road, walks, plaza })
            {
                var source = path.GetComponent<MeshRenderer>();
                if (!source.enabled) continue;
                hidden.Add(source);
                source.enabled = false;
            }
        }

        public void Dispose()
        {
            foreach (var source in hidden)
                if (source) source.enabled = true;
            if (surface) Object.Destroy(surface);
            if (mesh) Object.Destroy(mesh);
        }

        // Temporary construction data, released after the single static mesh is uploaded.
        sealed class Paving
        {
            const float SandHeight = .038f;
            readonly List<List<(V centre, V half)>> strips = new();
            readonly List<V> vertices = new(5000);
            readonly List<Vector2> uv = new(5000);
            readonly List<int> indices = new(13000);
            Vector2 swatch;

            // ZooWalkways reads these same sand quads. Discard the old end discs
            // and painted flecks, retaining the original curved cross-sections.
            internal bool Read(Transform path, Transform root)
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
                    }
                    strip.Add(Section(t[i+1], t[i+2]));
                    i += 3;
                }
                return strip != null;
            }

            internal Mesh Build(V fountain)
            {
                // Park_Palette's first row. Edges stay below the full-width sand
                // so no border is ever drawn across an intersecting route.
                Layer(.18f, .016f, 0);
                Layer(.10f, .027f, 1);
                Layer(0, SandHeight, 2);
                Plaza(fountain);
                var result = new Mesh { name = "Promenades and fountain plaza" };
                result.SetVertices(vertices);
                result.SetUVs(0, uv);
                result.SetTriangles(indices, 0);
                result.RecalculateNormals();
                return result;
            }

            void Paint(int index) => swatch = new Vector2((index+.5f)/16f, .5f/16f);

            int Add(V point)
            {
                vertices.Add(point);
                uv.Add(swatch);
                return vertices.Count - 1;
            }

            static float Cross(V a, V b) => a.x*b.z - a.z*b.x;

            void Triangle(int a, int b, int c)
            {
                float area = Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (Mathf.Abs(area) < .000001f) return;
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
                        Join(left, border);
                        Join(right, border);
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

            // Follow an actual curb, not the tangent of a single spline sample.
            static V Along(V[] edge, int span, int step, V point, float distance)
            {
                for (int i = step > 0 ? span+1 : span; i >= 0 && i < edge.Length; i += step)
                {
                    float length = (edge[i]-point).magnitude;
                    if (length >= distance) return V.Lerp(point, edge[i], distance / length);
                    point = edge[i];
                    distance -= length;
                }
                return point;
            }

            void Join(V[] a, V[] b)
            {
                V low = b[0], high = b[0];
                foreach (V p in b)
                {
                    low = V.Min(low,p);
                    high = V.Max(high,p);
                }
                for (int i = 0; i < a.Length-1; ++i)
                {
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
                        Fillet(corner, start, end);
                    }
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
