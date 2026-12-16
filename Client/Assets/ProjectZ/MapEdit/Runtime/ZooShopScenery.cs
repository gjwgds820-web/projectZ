using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // An illustrated backdrop behind the actual in-game building cutouts.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooShopScenery : Image
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            Vector2 Point(float x, float y) => new Vector2(r.xMin + x, r.yMin + y);
            void Triangle(float x, float y, float w, float h, Color32 tint)
            {
                int n = mesh.currentVertCount;
                mesh.AddVert(Point(x-w,y), tint, Vector2.zero);
                mesh.AddVert(Point(x,y+h), tint, Vector2.zero);
                mesh.AddVert(Point(x+w,y), tint, Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);
            }
            void Oval(float x, float y, float w, float h, Color32 tint)
            {
                int n = mesh.currentVertCount;
                mesh.AddVert(Point(x,y), tint, Vector2.zero);
                for (int i=0; i<40; i++)
                {
                    float a = Mathf.PI * i / 20;
                    mesh.AddVert(Point(x+Mathf.Cos(a)*w,y+Mathf.Sin(a)*h), tint, Vector2.zero);
                    mesh.AddTriangle(n,n+1+(i+1)%40,n+1+i);
                }
            }
            void Cloud(float x, float y)
            {
                var white = new Color32(255,255,240,190);
                Oval(x-17,y,10,8,white); Oval(x+8,y,18,8,white);
                Oval(x-2,y+5,13,13,white); Oval(x,y-3,21,5,white);
            }
            void Pine(float x, float y, float h)
            {
                Triangle(x,y, h*.29f,h*.86f, new Color32(85,164,125,255));
                Triangle(x,y+h*.29f,h*.24f,h*.71f, new Color32(117,188,136,255));
                Triangle(x,y+h*.55f,h*.17f,h*.51f, new Color32(150,206,143,255));
            }
            Oval(377,163,26,26,new Color32(255,222,128,255));
            Cloud(344,146); Cloud(85,163);
            var far = new Color32(162,212,181,255);
            var near = new Color32(139,198,156,255);
            Triangle(108,53,106,78,far); Triangle(374,53,84,74,far);
            Triangle(57,55,56,41,near); Triangle(414,55,45,44,near);
            Oval(230,56,229,22,new Color32(189,221,143,255));
            Oval(230,40,230,34,new Color32(206,227,151,255));
            Pine(56,49,74); Pine(29,44,46); Pine(85,53,41);
            Pine(394,50,62); Pine(429,44,80); Pine(412,40,41);
            Oval(230,38,152,30,new Color32(174,208,117,255));
            Oval(230,45,152,30,new Color32(226,239,162,255));
            Oval(230,41,110,16,new Color32(90,124,79,54));
            Oval(230,40,82,11,new Color32(90,124,79,37));
            foreach (int x in new[] { 44,67,105,361,382,407 })
            {
                float y= x % 13 + 21;
                Oval(x,y,4,3,new Color32(255,248,201,255));
                Oval(x+7,y-4,2,2,new Color32(255,238,140,255));
            }
        }
    }
}
