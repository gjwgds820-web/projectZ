using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // Keep all of the animated egg in one UI mesh. It only rebuilds during
    // a short bounce or when the shell reaches a new stage of cracking.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooIncubatorEgg : MaskableGraphic
    {
        Color shell;
        int cracks;
        bool hatched;
        float pulse;

        public void Show(ZooRarity grade, float progress, bool ready)
        {
            Color tint = grade == ZooRarity.Common ? new Color32(254, 188, 71, 255) : ZooGrades.ColorFor(grade);
            int stage = Mathf.FloorToInt(4 * progress);
            if (stage == cracks && hatched == ready && tint == shell) return;
            shell = tint;
            cracks = stage;
            hatched = ready;
            SetVerticesDirty();
        }

        public void Bounce()
        {
            pulse = 1;
            SetVerticesDirty();
        }

        void Update()
        {
            if (pulse <= 0) return;
            pulse = Mathf.Max(0, pulse - 4 * Time.unscaledDeltaTime);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float swing = Mathf.Sin(pulse * 2 * Mathf.PI) * pulse;
            var shadow = new Color32(50, 93, 63, 43);
            var gold = new Color32(252, 176, 51, 255);
            var outline = new Color32(153, 80, 37, 255);
            var straw = new Color32(255, 222, 137, 255);
            Vector2 Egg(float x, float y) =>
                new Vector2(x + y * swing * .16f, y * (1 + swing * .08f) + 4 * pulse);
            void Oval(Vector2 center, float w, float h, Color tint, float taper = 0)
            {
                const int sides = 32;
                int start = vh.currentVertCount;
                vh.AddVert(center, tint, Vector2.zero);
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    float sin = Mathf.Sin(a);
                    var p = center + new Vector2(w * Mathf.Cos(a) * (1 - sin * taper), h * sin);
                    vh.AddVert(p, tint, Vector2.zero);
                }
                for (int i = 0; i < sides; i++)
                    vh.AddTriangle(start, start + 1 + (i + 1) % sides, start + 1 + i);
            }
            void Line(Vector2 a, Vector2 b, float width, Color tint)
            {
                var n = Vector2.Perpendicular((b-a).normalized) * width * .5f;
                int i = vh.currentVertCount;
                vh.AddVert(a+n, tint, Vector2.zero);
                vh.AddVert(b+n, tint, Vector2.zero);
                vh.AddVert(b-n, tint, Vector2.zero);
                vh.AddVert(a-n, tint, Vector2.zero);
                vh.AddTriangle(i, i+1, i+2);
                vh.AddTriangle(i, i+2, i+3);
            }
            Oval(new Vector2(0, -53), 79, 11, shadow);
            Oval(new Vector2(0, -34), 66, 23, outline);
            Oval(new Vector2(0, -32), 65, 21, gold);
            Oval(new Vector2(0, -32), 53, 16, outline);

            var rim = Color.Lerp(outline, shell, .46f);
            float height = 52 * (1 + swing * .08f);
            Oval(Egg(0,8), 42, height, rim, .15f);
            Oval(Egg(0,9), 39, height - 3, Color.Lerp(shell, Color.white, .44f), .15f);
            Oval(Egg(-2,14), 36, height - 9, Color.Lerp(shell, Color.white, .77f), .15f);
            Oval(Egg(-13,28), 9, 11, shell);
            Oval(Egg(22,11), 8, 9, shell);
            Oval(Egg(14,-13), 6, 7, shell);
            Oval(Egg(-23,-8), 7, 8, shell);
            Oval(Egg(-10,44), 6, 4, Color.white);
            if (cracks >= 1)
            {
                Line(Egg(11,56), Egg(-1,35), 3, rim);
                Line(Egg(-2,36), Egg(7,30), 3, rim);
                Line(Egg(6,31), Egg(2,18), 3, rim);
            }
            if (cracks >= 2)
            {
                Line(Egg(-38,13), Egg(-23,4), 3, rim);
                Line(Egg(-24,4), Egg(-14,10), 3, rim);
                Line(Egg(-15,10), Egg(-5,0), 3, rim);
            }
            if (cracks >= 3)
            {
                Line(Egg(-6,0), Egg(6,7), 3, rim);
                Line(Egg(5,7), Egg(19,-2), 3, rim);
                Line(Egg(18,-2), Egg(41,6), 3, rim);
            }

            for (int i = -5; i <= 5; i++)
            {
                float y = -46 + i*i*.55f;
                Line(new Vector2(11*i-7, y+7), new Vector2(11*i+6, y-4), 10, gold);
                Line(new Vector2(11*i-7, y+6), new Vector2(11*i+5, y), 6, straw);
            }
            if (!hatched && pulse <= 0) return;
            for (int i = 0; i < 6; ++i)
            {
                int sign = i % 2 == 0 ? -1 : 1;
                var point = new Vector2(sign * (66 + 9 * (i/2%2)), i/2 * 30 - 17 - 12 * pulse);
                float size = (hatched ? 9 : 7 * pulse) * (i%3 == 1 ? 1 : .68f);
                Line(point+Vector2.up*size, point-Vector2.up*size, size*.47f, gold);
                Line(point+Vector2.right*size, point-Vector2.right*size, size*.47f, gold);
            }
        }
    }
}
