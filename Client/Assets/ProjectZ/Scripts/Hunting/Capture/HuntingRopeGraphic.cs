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
        bool showEnds;
        public float width = 5;
        public void SetLine(IReadOnlyList<Vector2> screenPoints, bool showEnds = false)
        {
            int count = screenPoints.Count;
            if (count == 0 && line.Count == 0) return;
            bool changed = this.showEnds != showEnds || line.Count != count;
            this.showEnds = showEnds;
            var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            for (int i = 0; i < count; i++)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoints[i], camera, out var local);
                if (i >= line.Count) line.Add(local);
                else if (local != line[i]) { line[i] = local; changed = true; }
            }
            if (line.Count > count) line.RemoveRange(count, line.Count - count);
            if (changed) SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var outline = showEnds ? new Color(.03f, .15f, .19f, .94f) : new Color(.12f, .07f, .025f, .85f);
            for (int i = 1; i < line.Count; i++)
            {
                var direction = line[i] - line[i - 1];
                if (direction.sqrMagnitude < .001f) continue;
                var normal = new Vector2(-direction.y, direction.x).normalized;
                AddSegment(vh, line[i - 1], line[i], normal * (width + 3) * .5f, outline);
                AddSegment(vh, line[i - 1], line[i], normal * width * .5f,
                    showEnds || i % 2 == 0 ? color : Color.Lerp(color, Color.white, .25f));
            }
            if (showEnds && line.Count == 2)
            {
                AddEnd(vh, line[0], outline);
                AddEnd(vh, line[1], outline);
            }
        }
        void AddEnd(VertexHelper vh, Vector2 center, Color outline)
        {
            AddDisc(vh, center, width + 1, outline);
            AddDisc(vh, center, width - 1, Color.Lerp(color, Color.white, .22f));
        }
        static void AddDisc(VertexHelper vh, Vector2 center, float radius, Color tint)
        {
            const int steps = 12;
            int first = vh.currentVertCount;
            vh.AddVert(center, tint, Vector2.zero);
            for (int i = 0; i < steps; i++)
            {
                float angle = i * Mathf.PI * 2 / steps;
                vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint, Vector2.zero);
                vh.AddTriangle(first, first + 1 + (i + 1) % steps, first + 1 + i);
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
