using System.Collections.Generic;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // Compact orthographic renderer for the shop. Reads the very same model and
    // colour swatches as placement, with no Camera.Render/ReadPixels on mobile.
    // Only generated once per design per park, with a shared scratch buffer.
    internal sealed class ZooModelPreview
    {
        const int Width = 288, Height = 216;
        readonly Color32[] rgba = new Color32[Width * Height];
        readonly float[] depth = new float[Width * Height];
        readonly List<V> points = new();
        readonly List<Vector2> uv = new();
        readonly List<int> triangles = new();
        static readonly V Eye = new V(.57f,.72f,1).normalized;
        static readonly V Right = V.Cross(Eye, V.up).normalized;
        static readonly V Up = V.Cross(Right, Eye);
        static readonly V Key = new V(-.32f,1,.48f).normalized;

        public Texture2D Draw(Mesh mesh, Texture2D palette)
        {
            mesh.GetVertices(points);
            mesh.GetUVs(0, uv);
            mesh.GetTriangles(triangles,0);
            System.Array.Clear(rgba,0,rgba.Length);
            System.Array.Clear(depth,0,depth.Length);
            var colors = palette.GetPixels32();
            int w = palette.width, h = palette.height;
            V min = V.positiveInfinity, max = V.negativeInfinity;
            for(int i = 0; i < points.Count; i++)
            {
                var world = points[i];
                var projected = new V(V.Dot(world,Right), V.Dot(world,Up), V.Dot(world,Eye));
                points[i] = projected;
                min = V.Min(projected, min);
                max = V.Max(projected, max);
            }
            float scale = Mathf.Min((Width - 21) / (max.x - min.x), (Height - 24) / (max.y - min.y));
            V offset = new(Width*.5f - scale*(min.x+max.x)*.5f, 14 - scale*min.y, 1 - scale*min.z);
            for(int i=0; i<points.Count; i++) points[i] = points[i]*scale + offset;
            var light = new V(V.Dot(Key,Right), V.Dot(Key,Up), V.Dot(Key,Eye));
            for (int t=0;t<triangles.Count;t+=3)
            {
                int a = triangles[t];
                var v = uv[a];
                Color32 swatch = colors[(int)(v.y*h)*w + (int)(v.x*w)];
                Paint(points[a],points[triangles[t+1]],points[triangles[t+2]],light,swatch);
            }
            var image = new Texture2D(Width,Height,TextureFormat.RGBA32,true)
            {
                name = mesh.name + " display",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            image.SetPixels32(rgba);
            image.Apply(true,true);
            return image;
        }

        void Paint(V a, V b, V c, V light, Color32 swatch)
        {
            var e = b-a;
            var f = c-a;
            var normal = V.Cross(f,e);
            if (normal.z < .0001f) return; // Rear-facing or edge-on.
            float value = .77f + .31f*Mathf.Clamp01(V.Dot(normal.normalized,light));
            var color = new Color32((byte)Mathf.Min(255,swatch.r*value),
                (byte)Mathf.Min(255,swatch.g*value),(byte)Mathf.Min(255,swatch.b*value),255);
            int x0 = Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
            int x1 = Mathf.Min(Width-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
            int y0 = Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
            int y1 = Mathf.Min(Height-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
            float inv = 1f/normal.z;
            for(int y=y0;y<=y1;y++)
            {
                float py = y+.5f-a.y;
                float u = (py*f.x-(x0+.5f-a.x)*f.y)*inv;
                float v = ((x0+.5f-a.x)*e.y-py*e.x)*inv;
                for(int x=x0;x<=x1;x++,u-=f.y*inv,v+=e.y*inv)
                {
                    if (u<-.00001f || v<-.00001f || u+v>1.00001f) continue;
                    int index = y*Width+x;
                    float z = a.z + u*e.z + v*f.z;
                    if (depth[index]>=z) continue;
                    depth[index]=z;
                    rgba[index]=color;
                }
            }
        }
    }
}
