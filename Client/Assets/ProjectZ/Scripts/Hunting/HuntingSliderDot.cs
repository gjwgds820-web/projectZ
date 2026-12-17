using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // A resolution-independent round slider handle; no texture asset required.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HuntingSliderDot : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = GetPixelAdjustedRect();
            var center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * .5f;
            vh.AddVert(center, color, Vector2.one * .5f);
            const int segments = 40;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                vh.AddVert(center + direction * radius, color, direction * .5f + Vector2.one * .5f);
                if (i > 0) vh.AddTriangle(0, i, i + 1);
            }
        }
    }
}