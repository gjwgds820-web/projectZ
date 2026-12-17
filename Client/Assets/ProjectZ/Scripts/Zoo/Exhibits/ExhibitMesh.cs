using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // One shared, point-filtered texture lets the opaque geometry use the park's usual
    // URP lighting, shadow caster and depth passes without a material per paint colour.
    internal sealed class ExhibitPaint : IDisposable
    {
        readonly Dictionary<int, Vector2> swatches = new();
        readonly Texture2D palette = new(64, 64, TextureFormat.RGBA32, false)
        {
            name = "Exhibit swatches", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        public readonly Material Solid;
        public readonly Material Glass;
        bool dirty;

        public ExhibitPaint()
        {
            Solid = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Exhibit finishes" };
            Solid.SetTexture("_BaseMap", palette);
            Solid.SetFloat("_Smoothness", .075f);
            Glass = new Material(Resources.Load<Shader>("ZooExhibitGlass")) { name = "Viewing glass" };
        }

        public Vector2 UV(int color)
        {
            if (swatches.TryGetValue(color, out var uv)) return uv;
            int x = swatches.Count % palette.width, y = swatches.Count / palette.width;
            if (y >= palette.height) throw new InvalidOperationException("Too many exhibit colours");
            palette.SetPixel(x, y, Tint(color));
            dirty = true;
            return swatches[color] = new Vector2((x + .5f) / palette.width, (y + .5f) / palette.height);
        }

        internal static Color32 Tint(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public void Flush()
        {
            if (dirty) palette.Apply(false);
            dirty = false;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(Solid);
            UnityEngine.Object.Destroy(Glass);
            UnityEngine.Object.Destroy(palette);
        }
    }

    // Flat faces share vertices within each quad. Coordinates are relative to the
    // current wall, the entry, or the habitat root. No GameObjects per detail.
    internal sealed class ExhibitMesh
    {
        readonly List<V> vertices = new();
        readonly List<int> indices = new();
        readonly List<Vector2> uv = new();
        readonly List<Color32> tint = new();
        readonly ExhibitPaint paint;
        readonly bool glass;
        Matrix4x4 frame = Matrix4x4.identity;

        public ExhibitMesh(ExhibitPaint paint, bool glass = false)
        {
            this.paint = paint;
            this.glass = glass;
        }

        public void Frame(V origin, Quaternion rotation) => frame = Matrix4x4.TRS(origin, rotation, V.one);

        void Vertex(V p, Vector2 corner, int color)
        {
            vertices.Add(frame.MultiplyPoint3x4(p));
            uv.Add(glass ? corner : paint.UV(color));
            if (glass) tint.Add(ExhibitPaint.Tint(color));
        }

        public void Tri(V a, V b, V c, int color)
        {
            int n = vertices.Count;
            Vertex(a, Vector2.zero, color);
            Vertex(b, Vector2.right, color);
            Vertex(c, Vector2.one, color);
            indices.Add(n); indices.Add(n+1); indices.Add(n+2);
        }

        public void Quad(V a, V b, V c, V d, int color)
        {
            int n = vertices.Count;
            Tri(a, b, c, color);
            Vertex(d, Vector2.up, color);
            indices.Add(n); indices.Add(n+2); indices.Add(n+3);
        }

        public void Box(V centre, V size, int color, Quaternion rotation = default)
        {
            if (rotation.Equals(default(Quaternion))) rotation = Quaternion.identity;
            var x = rotation * V.right * (size.x * .5f);
            var y = rotation * V.up * (size.y * .5f);
            var z = rotation * V.forward * (size.z * .5f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var p = centre + z * sign;
                var u = x * sign;
                Quad(p-u-y,p+u-y,p+u+y,p-u+y,color);
                p = centre + x * sign;
                var w = z * sign;
                Quad(p+w-y,p-w-y,p-w+y,p+w+y,color);
                p = centre + y * sign;
                Quad(p-x+w,p+x+w,p+x-w,p-x-w,color);
            }
        }

        public void Beam(V a, V b, float width, float depth, int color)
        {
            var axis = b-a;
            Box((a+b)*.5f, new V(width,axis.magnitude,depth),color,Quaternion.FromToRotation(V.up,axis));
        }

        static V Radial(int i, int sides)
        {
            float angle = 2 * Mathf.PI * (i % sides) / sides;
            return new V(Mathf.Cos(angle),0,Mathf.Sin(angle));
        }

        public void Rod(V start, V end, float radiusStart, float radiusEnd, int color, int sides = 8)
        {
            var q = Quaternion.FromToRotation(V.up, end-start);
            V a = q * V.right;
            for (int i = 1; i <= sides; ++i)
            {
                V b = q * Radial(i,sides);
                var v0 = start + a*radiusStart;
                var v1 = end + a*radiusEnd;
                var v2 = end + b*radiusEnd;
                var v3 = start + b*radiusStart;
                if (radiusStart == 0) Tri(start,v1,v2,color);
                else if (radiusEnd == 0) Tri(v0,end,v3,color);
                else Quad(v0,v1,v2,v3,color);
                if (radiusStart > 0) Tri(start,v0,v3,color);
                if (radiusEnd > 0) Tri(end,v2,v1,color);
                a = b;
            }
        }

        public void Ball(V centre, V radii, int color, int sides = 8, int rings = 4, Quaternion rotation = default)
        {
            if (rotation.Equals(default(Quaternion))) rotation = Quaternion.identity;
            V At(V dir, float y, float radius) => centre + rotation * V.Scale(radii, dir * radius + V.up*y);
            float y0 = -1, r0 = 0;
            for (int j = 1; j <= rings; j++)
            {
                float lat = Mathf.PI*(j/(float)rings-.5f);
                float y1 = Mathf.Sin(lat), r1 = j == rings ? 0 : Mathf.Cos(lat);
                var a = V.right;
                for (int i = 1; i <= sides; i++)
                {
                    var b = Radial(i,sides);
                    V p = At(a,y0,r0), q = At(a,y1,r1), r = At(b,y1,r1), s = At(b,y0,r0);
                    if (j == 1) Tri(p,q,r,color);
                    else if (j == rings) Tri(p,q,s,color);
                    else Quad(p,q,r,s,color);
                    a = b;
                }
                y0 = y1; r0 = r1;
            }
        }

        public void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            if (glass) mesh.SetColors(tint);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            vertices.Clear(); indices.Clear(); uv.Clear(); tint.Clear();
            frame = Matrix4x4.identity;
        }
    }
}
