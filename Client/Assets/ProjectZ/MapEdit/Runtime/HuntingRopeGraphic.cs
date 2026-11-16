using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // Screen-space rope follows the same bent projection as animal picking.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HuntingRopeGraphic : MaskableGraphic
    {
        readonly List<Vector2> line = new List<Vector2>();
        public float width = 5;
        public void SetLine(IReadOnlyList<Vector2> screenPoints)
        {
            line.Clear();
            foreach (var p in screenPoints)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, p, null, out var local);
                line.Add(local);
            }
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (int i = 1; i < line.Count; i++)
            {
                var direction = line[i] - line[i - 1];
                if (direction.sqrMagnitude < .001f) continue;
                var normal = new Vector2(-direction.y, direction.x).normalized;
                AddSegment(vh, line[i - 1], line[i], normal * (width + 3) * .5f, new Color(.12f, .07f, .025f, .85f));
                AddSegment(vh, line[i - 1], line[i], normal * width * .5f, i % 2 == 0 ? color : Color.Lerp(color, Color.white, .25f));
            }
        }
        static void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, Vector2 n, Color tint)
        {
            int first = vh.currentVertCount;
            vh.AddVert(a - n, tint, Vector2.zero); vh.AddVert(a + n, tint, Vector2.up);
            vh.AddVert(b + n, tint, Vector2.one); vh.AddVert(b - n, tint, Vector2.right);
            vh.AddTriangle(first, first + 1, first + 2); vh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
