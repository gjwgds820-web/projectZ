using UnityEngine;
using UnityEngine.UI;
using Habitat = ProjectZ.MapAuthoring.HabitatEnvironment;
using V = UnityEngine.Vector2;

namespace ProjectZ.MapEdit
{
    // Reuse one vector illustration in both the shelf and the receipt.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooFeedBag : MaskableGraphic
    {
        ZooKeeperFeed feed;

        internal void Set(ZooKeeperFeed item)
        {
            feed = item;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (feed == null) return;
            float scale = Mathf.Min(rectTransform.rect.width / 130, rectTransform.rect.height / 138);
            Color32 C(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            void Point(V point, int rgb) => mesh.AddVert(point * scale, C(rgb), V.zero);
            void Tri(V a, V b, V c, int rgb)
            {
                int i = mesh.currentVertCount;
                Point(a, rgb); Point(b, rgb); Point(c, rgb);
                mesh.AddTriangle(i, i + 1, i + 2);
            }
            void Band(float y, float top, float bottom, float h, int rgb)
            {
                int i = mesh.currentVertCount;
                Point(new V(-top, y), rgb); Point(new V(top, y), rgb);
                Point(new V(bottom, y - h), rgb); Point(new V(-bottom, y - h), rgb);
                mesh.AddTriangle(i, i + 1, i + 2);
                mesh.AddTriangle(i, i + 2, i + 3);
            }
            void Disc(float x, float y, float w, float h, int rgb, int stars = 0)
            {
                int n = stars == 0 ? 32 : 10;
                int start = mesh.currentVertCount;
                Point(new V(x, y), rgb);
                for (int j = 0; j < n; j++)
                {
                    float angle = Mathf.PI * 2 * j / n;
                    float r = stars != 0 && j % 2 == 1 ? .49f : 1;
                    Point(new V(x + w * r * Mathf.Sin(angle), y + h * r * Mathf.Cos(angle)), rgb);
                }
                for (int j = 0; j < n; j++)
                    mesh.AddTriangle(start, start + j + 1, start + (j + 1) % n + 1);
            }

            const int cream = 0xFFF6D7;
            int field = feed.Environment == Habitat.Grassland ? 0xD97829 :
                feed.Environment == Habitat.Forest ? 0x248963 : 0x298DB3;
            int dark = feed.Environment == Habitat.Grassland ? 0x803F26 :
                feed.Environment == Habitat.Forest ? 0x174E43 : 0x205375;
            int grade = feed.Grade == 1 ? 0x94613E : feed.Grade == 2 ? 0x477495 : 0x633D80;

            // Sewn top, kraft paper folds, habitat band and a grade ribbon.
            Band(60, 43, 36, 17, dark);
            Band(48, 38, 50, 91, dark);
            Band(-43, 50, 44, 13, dark);
            Band(56, 39, 33, 15, 0xF2D3A4);
            Band(45, 35, 46, 88, cream);
            Band(-43, 46, 41, 10, 0xD8B083);
            Band(31, 37, 44, 55, field);
            Band(32, 37, 37, 3, dark);
            Tri(new V(31,45),new V(47,-44),new V(36,-45),0xCF9C68);
            Tri(new V(-35,45),new V(-32,-43),new V(-46,-43),0xE7C490);
            Band(-24, 43, 46, 20, grade);
            Band(57, 40, 40, 8, grade);
            for (int n = -6; n <= 6; n++) Disc(n * 6, 53, 1.7f, .8f, cream);
            for (int n = 0; n < feed.Grade; n++)
                Disc((n - (feed.Grade - 1) * .5f) * 18, -34, 7, 7, 0xFFDD64, 1);

            Disc(0, 4, 24, 24, dark);
            Disc(0, 5, 21, 21, cream);
            switch (feed.Environment)
            {
                case Habitat.Forest:
                    Band(6, 2, 2, 15, dark);
                    Tri(new V(0,22), new V(9,6), new V(-9,6), field);
                    Tri(new V(0,15), new V(13,-4), new V(-13,-4), dark);
                    break;
                case Habitat.Waterside:
                    Tri(new V(-15,13), new V(-4,5), new V(-15,-3), dark);
                    Disc(3,5,11,8,field);
                    Disc(8,7,1.8f,1.8f,dark);
                    break;
                default:
                    Tri(new V(-12,13), new V(0,-10), new V(10,9), dark);
                    Tri(new V(-10,12), new V(-1,-8), new V(6,9), field);
                    Tri(new V(-6,19), new V(-7,11), new V(1,9), 0x378954);
                    Tri(new V(8,18), new V(0,10), new V(-1,16), 0x6C9F39);
                    break;
            }
        }
    }
}
