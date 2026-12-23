using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // The four corners are projected from the same world-space bounds used by
    // the placement validator. The marker therefore follows both rotation and zoom.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooFurnitureFootprint : MaskableGraphic
    {
        readonly Vector2[] corners = new Vector2[4];

        public void Show(ZooOfficeRoom room, Rect bounds, bool allowed)
        {
            var rect = rectTransform.rect;
            Vector2 Corner(float x, float z) =>
                rect.min + Vector2.Scale(room.Project(new Vector3(x, .03f, z)), rect.size);
            corners[0] = Corner(bounds.xMin, bounds.yMin);
            corners[1] = Corner(bounds.xMin, bounds.yMax);
            corners[2] = Corner(bounds.xMax, bounds.yMax);
            corners[3] = Corner(bounds.xMax, bounds.yMin);
            color = allowed ? new Color32(0, 153, 99, 255) : new Color32(219, 60, 43, 255);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
            {
                int start = vh.currentVertCount;
                vh.AddVert(a, tint, Vector2.zero);
                vh.AddVert(b, tint, Vector2.zero);
                vh.AddVert(c, tint, Vector2.zero);
                vh.AddVert(d, tint, Vector2.zero);
                vh.AddTriangle(start, start+1, start+2);
                vh.AddTriangle(start, start+2, start+3);
            }
            void Line(Vector2 a, Vector2 b, float width, Color tint)
            {
                var n = Vector2.Perpendicular((b - a).normalized) * width;
                Quad(a+n,b+n,b-n,a-n,tint);
            }
            var fill = color;
            fill.a = .13f;
            Quad(corners[0],corners[1],corners[2],corners[3],fill);
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < 4; i++)
                    Line(corners[i], corners[(i+1)%4], pass == 0 ? 3.3f : 2f, pass == 0 ? Color.white : color);
        }
    }
}
