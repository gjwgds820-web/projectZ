using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // A single nine-slice-independent rounded control, including lip, top highlight and soft edge.
    public sealed class ZooPlate : Image
    {
        public float radius = 19;
        public bool raised = true;
        public bool flat;
        const int Steps = 10;
        const int N = (Steps + 1) * 4;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            float round = Mathf.Min(radius, .5f * Mathf.Min(r.width, r.height));
            if (r.width <= 0 || r.height <= 0) return;
            Vector2 Point(int i, float inset)
            {
                int quadrant = i / (Steps + 1);
                float angle = (quadrant + (i % (Steps + 1)) / (float)Steps) * Mathf.PI * .5f;
                var origin = new Vector2(quadrant == 0 || quadrant == 3 ? r.xMax - round : r.xMin + round,
                    quadrant < 2 ? r.yMax - round : r.yMin + round);
                return origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (round - inset);
            }
            void Fill(float inset, float down, Color bottom, Color top)
            {
                int start = vh.currentVertCount;
                vh.AddVert(r.center + Vector2.down * down, Color.Lerp(bottom, top, .5f), Vector2.zero);
                for (int i = 0; i < N; i++)
                {
                    Vector2 p = Point(i, inset);
                    var c = Color.Lerp(bottom, top, Mathf.InverseLerp(r.yMin, r.yMax, p.y));
                    vh.AddVert(p + Vector2.down * down, c, Vector2.zero);
                    c.a = 0;
                    vh.AddVert(Point(i, inset - 1.3f) + Vector2.down * down, c, Vector2.zero);
                }
                for (int i = 0; i < N; i++)
                {
                    int a = start + 1 + i * 2, b = start + 1 + (i + 1) % N * 2;
                    vh.AddTriangle(start, b, a);
                    vh.AddTriangle(a, b, b + 1);
                    vh.AddTriangle(a, b + 1, a + 1);
                }
            }
            var c = color;
            if (flat) { Fill(0, 0, c, c); return; }
            var shadow = new Color(.025f, .13f, .12f, .18f * c.a);
            Fill(-2, raised ? 6 : 4, shadow, shadow);
            var lip = new Color(c.r * .73f, c.g * .71f, c.b * .69f, c.a);
            if (raised) Fill(0, 3, lip, lip);
            var light = Color.Lerp(c, new Color(1, 1, 1, c.a), .29f);
            Fill(0, 0, c, light);
            Fill(1.5f, 1, c, Color.Lerp(c, light, .14f));
        }
    }
}
