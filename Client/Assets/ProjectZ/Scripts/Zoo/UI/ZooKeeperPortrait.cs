using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooKeeperPortrait : MaskableGraphic
    {
        static readonly Color32[] Skin =
        {
            new(255, 219, 176, 255), new(241, 177, 121, 255), new(199, 130, 89, 255),
            new(255, 196, 149, 255), new(147, 89, 66, 255)
        };
        static readonly Color32[] Hair =
        {
            new(60, 49, 51, 255), new(113, 63, 42, 255), new(86, 49, 38, 255),
            new(166, 76, 40, 255), new(206, 141, 69, 255), new(59, 56, 67, 255)
        };
        static readonly Color32[] Hats =
        {
            new(51, 154, 113, 255), new(236, 162, 68, 255), new(109, 158, 72, 255),
            new(55, 146, 159, 255), new(220, 114, 78, 255)
        };
        static readonly Color32 Ink = new(53, 39, 43, 255);
        static readonly Color32 Pine = new(31, 81, 71, 255);
        static readonly Color32 Cream = new(255, 245, 207, 255);
        static readonly Color32 Gold = new(255, 195, 65, 255);

        // Both the portrait and the staff room use the keeper's saved appearance.
        internal static (Color32 skin, Color32 hair, Color32 hat, int cut) Colors(int style)
        {
            int seed = Mathf.Abs(style);
            return (Skin[seed % Skin.Length], Hair[seed / 5 % Hair.Length], Hats[seed / 30 % Hats.Length], seed / 150 % 3);
        }

        bool female;
        int style, grade;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public void Set(bool female, int style, int grade)
        {
            if (this.female == female && this.style == style && this.grade == grade) return;
            this.female = female;
            this.style = style;
            this.grade = grade;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var box = rectTransform.rect;
            float scale = Mathf.Min(box.width, box.height) / 64f;
            if (scale <= 0) return;
            var origin = box.center - Vector2.one * (32 * scale);
            Color tint = color;

            // A narrow transparent rim softens silhouettes at both card sizes.
            void Oval(float x, float y, float rx, float ry, Color paint)
            {
                int start = vh.currentVertCount;
                Color32 fill = paint * tint;
                Color32 edge = fill;
                edge.a = 0;
                var centre = origin + new Vector2(x, y) * scale;
                vh.AddVert(centre, fill, Vector2.zero);
                int sides = rx >= 14 ? 32 : rx >= 5 ? 20 : 12;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * (Mathf.PI * 2 / sides);
                    Vector2 unit = new(Mathf.Cos(angle), Mathf.Sin(angle));
                    var point = centre + new Vector2(unit.x * rx, unit.y * ry) * scale;
                    vh.AddVert(point - unit * (.26f * scale), fill, Vector2.zero);
                    vh.AddVert(point + unit * (.52f * scale), edge, Vector2.zero);
                    int a = start + 1 + 2 * i, b = start + 1 + 2 * ((i + 1) % sides);
                    vh.AddTriangle(start, b, a);
                    vh.AddTriangle(a, b, a + 1);
                    vh.AddTriangle(a + 1, b, b + 1);
                }
            }

            // Style is saved with the keeper. Painting never consumes gameplay RNG.
            var (skin, hair, cap, cut) = Colors(style);
            Color shade = Color.Lerp(skin, Ink, .22f);
            Color darkCap = Color.Lerp(cap, Pine, .5f);
            var background = grade == 3 ? new Color32(255, 227, 145, 255) :
                grade == 2 ? new Color32(185, 231, 222, 255) : new Color32(232, 235, 198, 255);
            Oval(32, 32, 31.5f, 31.5f, background);

            Oval(32, 31, 21, 19, hair);
            if (female)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Oval(32 + side * 16, 23, 7, 11, hair);
                    if (cut == 1) Oval(32 + side * 19, 18, 6.5f, 6.5f, hair);
                    if (cut == 2)
                    {
                        Oval(32 + side * 15, 15, 5, 7, hair);
                        Oval(32 + side * 15, 15, 4.8f, 1.7f, cap);
                    }
                }
            }
            Oval(32, 10, 17, 8.8f, darkCap);
            Oval(32, 10, 13, 6, cap);
            Oval(32, 12, 10, 6.8f, Cream);
            Oval(32, 14, 7, 6.5f, shade);
            for (int side = -1; side <= 1; side += 2)
            {
                Oval(32 + side * 18, 28, 4.4f, 4.8f, skin);
                Oval(32 + side * 18, 28, 2.3f, 2.4f, shade);
            }
            Oval(32, 28, 18.6f, 16.4f, shade);
            Oval(32, 29, 18.6f, 16.3f, skin);
            for (int side = -1; side <= 1; side += 2)
            {
                Oval(32 + side * 17, 36, female ? 3.3f : 2.4f, female ? 8 : 6, hair);
                Oval(32 + side * 11, 23, 3.7f, 2.2f, Color.Lerp(skin, new Color32(246, 110, 94, 255), .54f));
                float eye = 32 + side * 7.6f;
                Oval(eye, 27.5f, 2.15f, 3.05f, Ink);
                Oval(eye - .45f, 28.8f, .77f, .82f, Color.white);
                Oval(eye, 33.3f, 2.55f, .85f, hair);
            }
            Oval(32, 22, 3.7f, 2.9f, Ink);
            Oval(32, 23.5f, 4.5f, 2.55f, skin);
            if (cut == 0) Oval(25, 40, 10, 4.6f, hair);
            if (cut == 1) Oval(39, 40, 10, 4.6f, hair);
            if (cut == 2)
                for (int i = -1; i <= 1; i++) Oval(32 + i * 8, 39.5f, 5.2f, 4, hair);

            // Safari hat with one to three brass studs on its band.
            Oval(32, 44, 17.7f, 14.8f, cap);
            Oval(28, 55, 5.4f, 1.4f, Color.Lerp(cap, Cream, .37f));
            Oval(32, 47.4f, 17.6f, 4.1f, Pine);
            Oval(32, 41.5f, 25.7f, 4.2f, darkCap);
            Oval(32, 43.1f, 25.6f, 3.1f, cap);
            for (int i = 0; i < grade; i++)
                Oval(32 + (2 * i - grade + 1) * 3.3f, 48.4f, 2.1f, 2.1f, grade == 3 ? Gold : Cream);
        }
    }
}
