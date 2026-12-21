using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // One canvas mesh, no particle prefab, camera layer, shader or random-state changes.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooFireworks : MaskableGraphic
    {
        float seconds;
        public float Seconds { set { seconds = value; SetVerticesDirty(); } }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Vector2 size = rectTransform.rect.size;
            float scale = Mathf.Min(size.x / 1280, size.y / 720);
            Burst(mesh, new Vector2(-.23f * size.x, .17f * size.y), seconds - .46f, scale, new Color32(255,201,71,255));
            Burst(mesh, new Vector2(.23f * size.x, .11f * size.y), seconds - .87f, scale, new Color32(110,255,212,255));
            Burst(mesh, new Vector2(.02f * size.x, .26f * size.y), seconds - 1.26f, scale, new Color32(255,139,109,255));
            Burst(mesh, new Vector2(-.34f * size.x, .06f * size.y), seconds - 1.65f, .75f * scale, new Color32(143,215,255,255));
            Burst(mesh, new Vector2(.33f * size.x, .16f * size.y), seconds - 1.95f, .85f * scale, new Color32(255,218,94,255));
        }

        static void Burst(VertexHelper mesh, Vector2 centre, float t, float scale, Color tint)
        {
            if (t < -.42f || t > 1.75f) return;
            if (t < 0)
            {
                var head = centre + Vector2.up * ((400*t - 620*t*t) * scale);
                Stroke(mesh, head - Vector2.up * (58*scale), head, 2*scale, tint);
                return;
            }
            for (int i = 0; i < 46; ++i)
            {
                float angle = i * 2.399963f;
                var v = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * ((i%3==0 ? 136 : 238) + i%7*9);
                float life = 1.1f + i%6 * .12f;
                if (t > life) continue;
                Vector2 At(float age) => centre + scale * (v * ((1 - Mathf.Exp(-age*2.4f)) / 2.4f) + Vector2.down * (68*age*age));
                Vector2 a = At(Mathf.Max(0,t-.135f)), b = At(t);
                Color c = Color.Lerp(tint, Color.white, (i%5)*.15f);
                c.a = Mathf.Clamp01((life-t)*1.8f);
                Stroke(mesh,a,b,3.5f*scale,new Color(c.r,c.g,c.b,c.a*.27f));
                Stroke(mesh,a,b,1.55f*scale,c);
                Stroke(mesh,b-Vector2.up*scale*2,b+Vector2.up*scale*2,2*scale,new Color(1,1,.89f,c.a));
            }
        }

        static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float radius, Color c)
        {
            Vector2 across = Vector2.Perpendicular((b-a).normalized)*radius;
            var fade = new Color(c.r,c.g,c.b,0);
            int i = mesh.currentVertCount;
            mesh.AddVert(a-across,fade,Vector2.zero);
            mesh.AddVert(a+across,fade,Vector2.zero);
            mesh.AddVert(b+across,c,Vector2.zero);
            mesh.AddVert(b-across,c,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }
    }
}
