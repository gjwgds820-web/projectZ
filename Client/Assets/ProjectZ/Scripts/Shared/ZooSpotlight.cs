using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // A single canvas-local mesh. The hole follows the real button, including safe-area
    // scaling, panel animations and scrolling. The button keeps its original click handler.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooSpotlight : MaskableGraphic, ICanvasRaycastFilter
    {
        const string LayerName = "Tutorial spotlight";
        readonly Vector3[] corners = new Vector3[4];
        public RectTransform Target { get; private set; }
        bool shade, pointFromLeft, dialogue;
        Vector2 pointerViewport;
        bool side, above, mirrored;
        float plateRadius;
        static readonly Color32 Gold = new(255, 206, 70, 255);
        static readonly Color32 Ink = new(16, 63, 51, 255);

        public static void Focus(Transform canvas, RectTransform target, bool dim = true, bool fromLeft = false, bool dialogue = false)
        {
            if (!canvas || !target) return;
            var layer = canvas.Find(LayerName);
            ZooSpotlight cue;
            if (!layer)
            {
                var go = new GameObject(LayerName, typeof(RectTransform), typeof(ZooSpotlight));
                cue = go.GetComponent<ZooSpotlight>();
                var rt = cue.rectTransform;
                rt.SetParent(canvas, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            else cue = layer.GetComponent<ZooSpotlight>();
            if (cue.Target == target && cue.shade == dim && cue.pointFromLeft == fromLeft && cue.dialogue == dialogue && cue.gameObject.activeSelf) return;
            cue.dialogue = dialogue;
            cue.pointFromLeft = fromLeft;
            cue.Target = target;
            cue.pointerViewport = default;
            cue.plateRadius = dialogue && target.TryGetComponent<ZooPlate>(out var plate) ? plate.radius : 0;
            cue.raycastTarget = cue.shade = dim;
            cue.gameObject.SetActive(true);
            cue.transform.SetAsLastSibling();
            cue.SetVerticesDirty();
        }

        public static void Clear(Transform canvas)
        {
            if (!canvas) return;
            var layer = canvas.Find(LayerName);
            if (!layer || !layer.gameObject.activeSelf) return;
            layer.GetComponent<ZooSpotlight>().Target = null;
            layer.gameObject.SetActive(false);
        }

        public bool IsRaycastLocationValid(Vector2 point, Camera eventCamera) =>
            shade && Target && Target.gameObject.activeInHierarchy &&
            !RectTransformUtility.RectangleContainsScreenPoint(Target, point, eventCamera);

        void LateUpdate()
        {
            if (!Target || !Target.gameObject.activeInHierarchy) { gameObject.SetActive(false); return; }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!Target) return;
            Target.GetWorldCorners(corners);
            Vector2 lo = rectTransform.InverseTransformPoint(corners[0]);
            Vector2 hi = rectTransform.InverseTransformPoint(corners[2]);
            if (hi.x <= lo.x || hi.y <= lo.y) return;
            var screen = rectTransform.rect;
            float k = Mathf.Clamp(screen.height / 780, .68f, 1.12f);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 4.2f);
            float scale = (hi.y - lo.y) / Mathf.Max(1, Target.rect.height);
            var pad = Vector2.one * (dialogue ? 0 : 5 * k);
            var edge = Rect.MinMaxRect(lo.x - pad.x, lo.y - pad.y, hi.x + pad.x, hi.y + pad.y);
            // The same translucent ink covers the entire screen, including the title,
            // message and portrait. Fit the cutout to the actual rounded button.
            Color32 veil = dialogue ? new Color32(4, 20, 24, 132) : new Color32(4, 20, 24, 191);
            if (shade)
            {
                Fill(vh, screen.xMin, screen.yMin, screen.xMax, edge.yMin, veil);
                Fill(vh, screen.xMin, edge.yMax, screen.xMax, screen.yMax, veil);
                Fill(vh, screen.xMin, edge.yMin, edge.xMin, edge.yMax, veil);
                Fill(vh, edge.xMax, edge.yMin, screen.xMax, edge.yMax, veil);
            }
            float radius = Mathf.Min(Mathf.Min(edge.height * .48f, edge.width * .45f),
                plateRadius > 0 ? plateRadius * scale + pad.x : 23 * k);
            // Batch the entire dimmer before the rim. Interleaving veil triangles with
            // rim strokes lets the next triangle darken the previous stroke at each corner.
            const int arcSteps = 10;
            if (shade)
            {
                for (int i = 0; i < 4; ++i)
                {
                    var sign = new Vector2(i == 0 || i == 3 ? 1 : -1, i < 2 ? 1 : -1);
                    var corner = edge.center + Vector2.Scale(edge.size * .5f, sign);
                    var center = corner - sign * radius;
                    Vector2 previous = default;
                    for (int j = 0; j <= arcSteps; ++j)
                    {
                        float angle = (i + j / (float)arcSteps) * Mathf.PI * .5f;
                        var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                        if (j > 0) Quad(vh, corner, previous, point, corner, veil);
                        previous = point;
                    }
                }
            }
            Vector2 start = default, last = default, startOut = default, lastOut = default;
            for (int i = 0; i < 4; ++i)
            {
                var sign = new Vector2(i == 0 || i == 3 ? 1 : -1, i < 2 ? 1 : -1);
                Vector2 corner = edge.center + Vector2.Scale(edge.size * .5f, sign);
                Vector2 center = corner - sign * radius;
                // Match the plate tessellation so the button rim and cutout share an edge.
                for (int j = 0; j <= arcSteps; ++j)
                {
                    float angle = (i + j / (float)arcSteps) * Mathf.PI * .5f;
                    var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var a = center + radius * dir;
                    // Overlap the guide face by one pixel so no dimmed seam appears
                    // during sub-pixel movement of the dialogue card.
                    var b = a + dir * ((3.5f + pulse * 2.3f) * k);
                    if (dialogue) a -= dir * Mathf.Max(1f, k);
                    if (i == 0 && j == 0) { start = a; startOut = b; }
                    else
                    {
                        Quad(vh, last, lastOut, b, a, Gold);
                    }
                    last = a;
                    lastOut = b;
                }
            }
            Quad(vh, last, lastOut, startOut, start, Gold);

            // Choose a direction once per focus or viewport change. Rechecking which
            // half contains a centered, animated button can mirror the hand every frame.
            if (pointerViewport != screen.size)
            {
                pointerViewport = screen.size;
                side = pointFromLeft && edge.xMin - screen.xMin > 84 * k;
                above = edge.yMin - screen.yMin < 76 * k;
                mirrored = !dialogue && edge.xMax > screen.xMax - 60 * k;
            }
            float y = above ? -1 : 1;
            float x = mirrored ? -1 : 1;
            // Only the outline pulses. Keep the fingertip anchored to the button.
            float reach = 5 * k;
            var tip = side ? new Vector2(edge.xMin + reach, edge.center.y + 10 * k) :
                new Vector2(edge.center.x - x * Mathf.Min(27*k, edge.width*.14f),
                    (y > 0 ? edge.yMin : edge.yMax) + y * reach);
            Vector2 Point(float dx, float dy) => tip + (side
                ? new Vector2(dy, -dx)
                : new Vector2((dx - .26f * dy) * x, dy * y)) * k;
            void Stroke(float x0,float y0,float x1,float y1,float width,Color32 color)
                => Capsule(vh, Point(x0,y0),Point(x1,y1),width*k,color);
            for (int pass=0;pass<2;pass++)
            {
                float r = pass == 0 ? 3.6f : 0;
                Color32 c = pass == 0 ? Ink : new Color32(255,254,240,255);
                Stroke(0,-4,0,-40,7+r,c);
                Stroke(13,-26,13,-43,7+r,c);
                Stroke(26,-30,26,-44,7+r,c);
                Stroke(38,-35,38,-46,6+r,c);
                Stroke(-15,-35,4,-53,7+r,c);
                Stroke(8,-45,29,-45,15+r,c);
                Stroke(12,-53,26,-53,12+r,c);
            }
            Stroke(6,-64,32,-64,6.7f,Ink);
            Stroke(6,-64,32,-64,3.8f,Gold);
        }

        static void Capsule(VertexHelper vh, Vector2 a, Vector2 b, float r, Color32 color)
        {
            Vector2 axis = (b-a).normalized * r, side = new(-axis.y, axis.x);
            Quad(vh,a+side,b+side,b-side,a-side,color);
            for (int end = 0; end < 2; ++end)
            {
                var center = end == 0 ? a : b;
                var last = center + side;
                for (int i = 1; i <= 8; i++)
                {
                    float t = Mathf.PI*i/8;
                    var p = center + side*Mathf.Cos(t) + axis*(end==0 ? -Mathf.Sin(t) : Mathf.Sin(t));
                    Quad(vh,center,last,p,center,color);
                    last = p;
                }
            }
        }

        static void Fill(VertexHelper vh, float x, float y, float right, float top, Color32 color)
        {
            if (right > x && top > y) Quad(vh,new(x,y),new(x,top),new(right,top),new(right,y),color);
        }
        static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int i = vh.currentVertCount;
            vh.AddVert(a,color,Vector2.zero);
            vh.AddVert(b,color,Vector2.zero);
            vh.AddVert(c,color,Vector2.zero);
            vh.AddVert(d,color,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2);
            vh.AddTriangle(i,i+2,i+3);
        }
    }
}
