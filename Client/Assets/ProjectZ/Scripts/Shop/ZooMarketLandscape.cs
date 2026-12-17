using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // The skyline follows the viewport. Landmarks keep their proportions at
    // either edge, leaving the middle quiet behind the merchandise.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooMarketLandscape : Image
    {
        static Color32 Tint(int rgb, byte alpha = 255) =>
            new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float w = rect.width, h = rect.height;
            if (w <= 0 || h <= 0) return;
            float s = Mathf.Min(w, h) / 840f;

            void Vertex(float x, float y, Color32 tint) =>
                mesh.AddVert(new Vector2(rect.xMin + x, rect.yMin + y), tint, Vector2.zero);

            void Band(float ax, float bx, float y, float cx, float dx, float top, Color32 foot, Color32 crest)
            {
                int n = mesh.currentVertCount;
                Vertex(ax, y, foot); Vertex(cx, top, crest); Vertex(dx, top, crest); Vertex(bx, y, foot);
                mesh.AddTriangle(n, n+1, n+2); mesh.AddTriangle(n, n+2, n+3);
            }

            void Oval(float x, float y, float rx, float ry, Color32 tint, int sides = 16)
            {
                int n = mesh.currentVertCount;
                Vertex(x, y, tint);
                for (int i = 0; i < sides; i++)
                {
                    float a = i * (2 * Mathf.PI / sides);
                    Vertex(x + rx * Mathf.Cos(a), y + ry * Mathf.Sin(a), tint);
                    mesh.AddTriangle(n, n+1+(i+1)%sides, n+1+i);
                }
            }

            void Cloud(float x, float y, float size)
            {
                var ivory = Tint(0xfffef0);
                Oval(x, y-size, 58*size, 10*size, Tint(0xe9f8ea), 28);
                Oval(x, y+3*size, 58*size, 9*size, ivory, 28);
                Oval(x-22*size, y+10*size, 21*size, 14*size, ivory);
                Oval(x+5*size, y+15*size, 24*size, 23*size, ivory, 24);
                Oval(x+30*size, y+9*size, 16*size, 13*size, ivory);
            }

            void Peak(float x, float y, float span)
            {
                float baseY = .46f*h;
                Band(x-span, x-span*.19f, baseY, x, x, y, Tint(0xcde8ca), Tint(0x9dd4cb));
                Band(x-span*.19f, x+span, baseY, x, x, y, Tint(0xcde8ca), Tint(0xb5e1d1));
            }

            void Hills(float level, float rise, float offset, Color32 foot, Color32 crest)
            {
                int start = mesh.currentVertCount;
                for (int i = 0; i <= 40; ++i)
                {
                    float u = i / 40f;
                    float wave = .56f * Mathf.Cos(6.28f * u + offset) + .44f * Mathf.Cos(15 * u + offset);
                    Vertex(u*w, 0, foot);
                    Vertex(u*w, h*(level + rise*wave), crest);
                    if (i == 0) continue;
                    int n = start + 2*i;
                    mesh.AddTriangle(n-2, n-1, n+1); mesh.AddTriangle(n-2, n+1, n);
                }
            }

            void Pine(float x, float y, float size, bool distant = false)
            {
                Oval(x+size*.07f, y, .33f*size, .053f*size, Tint(0x386e47, 46));
                Band(x-size*.044f, x+size*.044f, y, x-size*.03f, x+size*.03f, y+size*.32f,
                    Tint(0x977353), Tint(0x70553c));
                for (int i = 0; i < 3; ++i)
                {
                    float b = y + size * (.14f + .21f*i);
                    float peak = b + size * (.51f - .035f*i);
                    float radius = size * (.278f - .047f*i);
                    var light = Tint(i == 0 ? 0x429974 : i == 1 ? 0x55af7b : 0x7bc887);
                    var shade = Tint(i == 0 ? 0x308167 : i == 1 ? 0x37986f : 0x4aac78);
                    if (distant) light = shade = Tint(0x77bd99);
                    int n = mesh.currentVertCount;
                    Vertex(x-radius, b, shade); Vertex(x, peak, shade); Vertex(x+.02f*size, b-.029f*size, shade);
                    Vertex(x+.02f*size, b-.029f*size, light); Vertex(x, peak, light); Vertex(x+radius, b, light);
                    mesh.AddTriangle(n,n+1,n+2); mesh.AddTriangle(n+3,n+4,n+5);
                }
            }

            void Flowers(float x, float y, float size)
            {
                for (int i = -1; i <= 1; ++i)
                {
                    float bx = x + i * 18 * size, by = y + (i == 0 ? 10 : i * 3) * size;
                    var petal = Tint(i == 0 ? 0xff9873 : 0xfff9d9);
                    Oval(bx-4*size, by-5*size, 7*size, 3*size, Tint(0x72ac50), 8);
                    Oval(bx+5*size, by-4*size, 6*size, 3*size, Tint(0x95c55a), 8);
                    for (int p = 0; p < 5; ++p)
                    {
                        float a = p * (2*Mathf.PI/5);
                        Oval(bx+size*4*Mathf.Sin(a), by+size*4*Mathf.Cos(a), 3.4f*size, 3.4f*size, petal, 7);
                    }
                    Oval(bx, by, 3*size, 3*size, Tint(0xffc139), 8);
                }
            }

            Band(0,w,0,0,w,h,Tint(0xfff9c8),Tint(0xaee6ee));
            float sunX = w - 65*s, sunY = h - 146*s;
            Oval(sunX,sunY,61*s,61*s,Tint(0xfff8c5,75),48);
            Oval(sunX,sunY,48*s,48*s,Tint(0xfff4ac,120),48);
            Oval(sunX,sunY,36*s,36*s,Tint(0xffdb76),48);
            Cloud(w-107*s,sunY-25*s,.73f*s);
            Cloud(72*s,h-164*s,1.13f*s);
            Cloud(164*s,h-181*s,.46f*s);

            Peak(.12f*w,.749f*h,.27f*w);
            Peak(.015f*w,.716f*h,.19f*w);
            Peak(.908f*w,.77f*h,.3f*w);
            Peak(.984f*w,.731f*h,.19f*w);
            Hills(.616f,.072f,.2f,Tint(0xccebc3),Tint(0x9bd4bd));
            Hills(.513f,.085f,-1.2f,Tint(0xc6e6a4),Tint(0x81c49f));
            Pine(26*s,.387f*h,89*s,true);
            Pine(73*s,.393f*h,114*s,true);
            Pine(w-26*s,.375f*h,103*s,true);
            Pine(w-61*s,.356f*h,77*s,true);
            Hills(.335f,.057f,.45f,Tint(0xa2d36f),Tint(0xbedf81));
            Hills(.237f,.059f,-.9f,Tint(0xd4e887),Tint(0x99cf73));

            // A narrowing path with a sunlit lip sweeps up from the lower edge.
            for (int pass = 0; pass < 2; ++pass)
            {
                float x = 0, y = 0, radius = 0;
                for (int i = 0; i <= 28; ++i)
                {
                    float t = i / 28f;
                    float nx = w*(.445f - .135f*Mathf.Cos(4.5f*t));
                    float ny = h*.212f*t;
                    float nr = (.115f*w + (pass == 0 ? 6*s : 0)) * (1-t);
                    var sand = pass == 0 ? Tint(0xffedb6) : Color32.Lerp(Tint(0xf4c47c),Tint(0xfade9b),t);
                    if (i != 0) Band(x-radius,x+radius,y,nx-nr,nx+nr,ny,sand,sand);
                    x = nx; y = ny; radius = nr;
                }
            }
            Pine(64*s,.185f*h,153*s);
            Pine(13*s,.153f*h,188*s);
            Pine(w-14*s,.182f*h,201*s);
            Pine(w-67*s,.161f*h,134*s);
            Pine(102*s,.055f*h,96*s);
            Pine(w-132*s,.037f*h,93*s);
            for (int i = 0; i < 11; ++i)
            {
                float x = w * (.017f + i*.095f), y = s*(13 + i*31 % 46);
                if (x > .185f*w && x < .58f*w) continue;
                var green = Tint(0x90be57);
                Band(x-2*s,x+3*s,y,x-7*s,x-7*s,y+9*s,green,green);
                Band(x,x+5*s,y,x+8*s,x+8*s,y+13*s,green,green);
            }
            Flowers(39*s, .104f*h, .89f*s);
            Flowers(.087f*w,19*s,.74f*s);
            Flowers(w-45*s, .106f*h, .83f*s);
            Flowers(w-76*s,30*s,1.12f*s);
            Flowers(.776f*w,51*s,.75f*s);
        }
    }
}
