using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectZ.MapEdit
{
    // Flat faces share a palette and the island's curved-world shader. Keep each batch
    // within 16-bit indices and keep generated scenery out of the physics scene.
    internal sealed class GroundMesh : System.IDisposable
    {
        const int Width = 128;
        readonly Color32[] swatches = new Color32[Width * Width];
        readonly Dictionary<int, Vector2> indices = new();
        readonly List<Vector3> points = new(48000), normals = new(48000);
        readonly List<Vector2> uv = new(48000);
        readonly List<int> tris = new(72000);
        readonly List<MeshFilter> batches = new();
        readonly Transform root;
        readonly Material material;
        readonly Texture2D palette;
        int count;

        internal GroundMesh(Transform map, Material template)
        {
            root = new GameObject("Hunting landscape") { hideFlags = HideFlags.DontSave }.transform;
            root.SetParent(map, false);
            palette = new Texture2D(Width, Width, TextureFormat.RGBA32, false)
            {
                name = "Habitat colours", filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
            };
            material = new Material(template)
            {
                name = "Hunting landscape", mainTexture = palette, hideFlags = HideFlags.DontSave
            };
            material.SetFloat("_Smoothness", 0f);
        }

        Vector2 Swatch(Color32 c)
        {
            // Quantize small lighting variations so even a dense forest fits this small atlas.
            int key = (c.r >> 2) + ((c.g >> 2) << 6) + ((c.b >> 2) << 12);
            if (indices.TryGetValue(key, out var at)) return at;
            int i = indices.Count;
            if (i >= swatches.Length) throw new System.InvalidOperationException("Hunting palette is full.");
            swatches[i] = c;
            return indices[key] = new Vector2((i % Width + .5f) / Width, (i / Width + .5f) / Width);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color32 color)
        {
            if (points.Count >= 60000) Flush();
            int i = points.Count;
            var normal = Vector3.Cross(b - a, c - a).normalized;
            var at = Swatch(color);
            points.Add(a); points.Add(b); points.Add(c);
            normals.Add(normal); normals.Add(normal); normals.Add(normal);
            uv.Add(at); uv.Add(at); uv.Add(at);
            tris.Add(i); tris.Add(i+1); tris.Add(i+2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            Tri(a, b, c, color);
            points.Add(d);
            normals.Add(normals[^1]);
            uv.Add(uv[^1]);
            int i = points.Count;
            tris.Add(i-4); tris.Add(i-2); tris.Add(i-1);
        }

        public void Rock(Vector3 center, Vector3 radii, Color32 color, int sides = 6, float angle = 0)
        {
            var up = Vector3.up * radii.y;
            Vector3 Edge(int i, float shift)
            {
                float a = angle + (i + shift) * (2 * Mathf.PI / sides);
                return new Vector3(Mathf.Cos(a) * radii.x, 0, Mathf.Sin(a) * radii.z);
            }
            var lo = center - .36f * up + Edge(0,0);
            var hi = center + .46f * up + Edge(0,.15f) * .85f;
            for (int i = 1; i <= sides; i++)
            {
                var nextLo = center - .36f * up + Edge(i,0);
                var nextHi = center + .46f * up + Edge(i,.15f) * .85f;
                Tri(center + up, nextHi, hi, color);
                Quad(lo, hi, nextHi, nextLo, color);
                Tri(center - up, lo, nextLo, color);
                lo = nextLo; hi = nextHi;
            }
        }

        public void Stem(Vector3 bottom, Vector3 top, float bottomRadius, float topRadius, Color32 color, int sides = 5)
        {
            Vector3 axis = (top-bottom).normalized;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.z) < .85f ? Vector3.forward : Vector3.right).normalized;
            var v = Vector3.Cross(u, axis);
            var prev = u;
            for (int i = 1; i <= sides; i++)
            {
                float a = i * (2 * Mathf.PI / sides);
                var dir = Mathf.Cos(a)*u + Mathf.Sin(a)*v;
                Quad(bottom + bottomRadius * prev, top + topRadius * prev, top + topRadius * dir, bottom + bottomRadius * dir, color);
                if (i > 1 && i < sides && topRadius > 0)
                    Tri(top + u*topRadius, top + dir*topRadius, top + prev*topRadius, color);
                prev = dir;
            }
        }

        internal void Flush()
        {
            if (points.Count == 0) return;
            if (count == batches.Count)
            {
                var go = new GameObject("Habitat batch " + count, typeof(MeshFilter), typeof(MeshRenderer))
                    { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(root, false);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                var filter = go.GetComponent<MeshFilter>();
                filter.sharedMesh = new Mesh { name = go.name, hideFlags = HideFlags.DontSave };
                batches.Add(filter);
            }
            var batch = batches[count++];
            batch.gameObject.SetActive(true);
            var mesh = batch.sharedMesh;
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            // The shader bends vertices downward past the camera focus.
            var bounds = mesh.bounds;
            bounds.Encapsulate(bounds.min - Vector3.up * 42);
            mesh.bounds = bounds;
            points.Clear(); normals.Clear(); uv.Clear(); tris.Clear();
        }

        internal void Finish()
        {
            Flush();
            palette.SetPixels32(swatches);
            palette.Apply(false, false);
            for (int i = count; i < batches.Count; i++) batches[i].gameObject.SetActive(false);
            count = 0;
            indices.Clear();
        }

        public void Dispose()
        {
            foreach (var batch in batches)
                if (batch && batch.sharedMesh) Object.Destroy(batch.sharedMesh);
            if (root) Object.Destroy(root.gameObject);
            Object.Destroy(material);
            Object.Destroy(palette);
        }
    }
}
