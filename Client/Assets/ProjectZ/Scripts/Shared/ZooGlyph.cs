using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public enum ZooIcon { Paw, Leaf, Coin, Keeper, Carrot, Broom, Lock, Open, Focus, Arrow, Check, Heart, Cross, Move, Sun, Home, Chart, Anchor, Map, Tag, Edit, Info, Star, Clock, Upgrade, Shop, Grid, Storage, Diamond, Options, Mail, Binoculars, Egg, Turn, Female, Male, Droppings }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooGlyph : Image
    {
        public ZooIcon icon;
        static readonly Color32 Green = new Color32(39, 133, 96, 255);
        static readonly Color32 Gold = new Color32(255, 191, 63, 255);
        static readonly Color32 Coral = new Color32(244, 111, 92, 255);
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            float unit = Mathf.Min(rect.width, rect.height) / 32;
            Vector2 P(float x, float y) => rect.center + new Vector2(x - 16, y - 16) * unit;
            void Dot(float x, float y, float w, float h, Color c)
            {
                int k = vh.currentVertCount;
                vh.AddVert(P(x, y), c, Vector2.zero);
                for (int i = 0; i < 24; i++)
                {
                    float a = i * Mathf.PI / 12;
                    vh.AddVert(P(x + w * Mathf.Cos(a), y + h * Mathf.Sin(a)), c, Vector2.zero);
                }
                for (int i = 0; i < 24; i++) vh.AddTriangle(k, k + (i + 1) % 24 + 1, k + i + 1);
            }
            void Shape(Color c, params float[] xy)
            {
                int k = vh.currentVertCount;
                for (int i = 0; i < xy.Length; i += 2)
                {
                    vh.AddVert(P(xy[i], xy[i + 1]), c, Vector2.zero);
                    if (i >= 4) vh.AddTriangle(k, k + i / 2 - 1, k + i / 2);
                }
            }
            void Line(float x, float y, float u, float v, float w, Color c)
            {
                var normal = new Vector2(y - v, u - x).normalized * (w * .5f);
                Shape(c, x + normal.x, y + normal.y, u + normal.x, v + normal.y, u - normal.x, v - normal.y, x - normal.x, y - normal.y);
                Dot(x, y, w * .5f, w * .5f, c); Dot(u, v, w * .5f, w * .5f, c);
            }
            var c = color;
            switch (icon)
            {
                case ZooIcon.Droppings:
                    Dot(16, 9, 13, 5, c);
                    Dot(16, 16.5f, 9.5f, 4.2f, c);
                    Dot(16, 23, 5.6f, 3.6f, c);
                    Shape(c, 11, 24, 19, 30, 20, 24);
                    break;
                case ZooIcon.Female:
                case ZooIcon.Male:
                {
                    // Leave the centre open so the same symbol works on any card colour.
                    bool female = icon == ZooIcon.Female;
                    float x = female ? 16 : 12, y = female ? 20.75f : 12;
                    const float stroke = 3.75f;
                    int start = vh.currentVertCount;
                    for (int i = 0; i < 24; ++i)
                    {
                        float angle = i * Mathf.PI / 12, dx = Mathf.Cos(angle), dy = Mathf.Sin(angle);
                        vh.AddVert(P(x + dx * 10.25f, y + dy * 10.25f), c, Vector2.zero);
                        vh.AddVert(P(x + dx * 6.5f, y + dy * 6.5f), c, Vector2.zero);
                    }
                    for (int i = 0; i < 24; ++i)
                    {
                        int a = start + i * 2, b = start + (i + 1) % 24 * 2;
                        vh.AddTriangle(a, a + 1, b);
                        vh.AddTriangle(b, a + 1, b + 1);
                    }
                    if (female)
                    {
                        Line(16, 12, 16, 2.5f, stroke, c);
                        Line(10.5f, 7, 21.5f, 7, stroke, c);
                    }
                    else
                    {
                        Line(18, 18, 29, 29, stroke, c);
                        Line(19, 29, 29, 29, stroke, c);
                        Line(29, 29, 29, 19, stroke, c);
                    }
                    break;
                }
                case ZooIcon.Mail:
                    Shape(c,2,5,30,5,30,26,2,26);
                    Line(2,25,16,13,2.4f,Green); Line(30,25,16,13,2.4f,Green);
                    break;
                case ZooIcon.Options:
                    for(int row=0;row<3;row++)
                    {
                        int y=6+10*row;
                        Line(3,y,29,y,3,c);
                        Dot(row==1?22:10,y,4,4,row==1?Gold:c);
                    }
                    break;
                case ZooIcon.Binoculars:
                    Line(10,23,22,23,6,c);
                    for(int i=0;i<2;i++)
                    {
                        float x=8+16*i;
                        Line(11+10*i,24,x,11,10,c);
                        Dot(x,10,8,8,c); Dot(x,10,5,5,Green);
                        Dot(x-1.5f,12,1.7f,1.7f,Color.white);
                    }
                    break;
                case ZooIcon.Diamond:
                    Shape(new Color32(32,115,210,255), 1,19,8,28,24,28,31,19,16,2);
                    Shape(new Color32(66,213,255,255), 2,19,9,27,23,27,30,19);
                    Shape(new Color32(195,255,253,255), 8,19,16,27,24,19);
                    Shape(new Color32(50,178,249,255), 8,19,24,19,16,3);
                    Shape(new Color32(98,238,254,255), 2,19,8,19,16,3);
                    Shape(Color.white,5,20,10,26,13,26,8,20);
                    break;
                case ZooIcon.Storage:
                    Shape(c,4,19,28,19,28,5,4,5);
                    Shape(c,2,27,30,27,30,21,2,21);
                    Line(13,15,19,15,3,Gold);
                    break;
                case ZooIcon.Grid:
                    for (int j=0;j<4;j++)
                    {
                        int x=4+j%2*14, y=4+j/2*14;
                        Shape(c,x,y,x,y+10,x+10,y+10,x+10,y);
                    }
                    break;
                case ZooIcon.Shop:
                    Shape(c, 4,3,4,19,28,19,28,3);
                    Shape(new Color32(255,242,190,255), 7,8,7,16,15,16,15,8);
                    Shape(Gold,18,3,18,16,25,16,25,3);
                    for (int i=0; i<5; ++i)
                    {
                        var stripe = i%2==0 ? Coral : new Color32(255,252,224,255);
                        float x=1+6*i, u=5+i*4.4f;
                        Shape(stripe,x,21,u,28,u+4.4f,28,x+6,21);
                        Dot(x+3,21,3,3,stripe);
                    }
                    Line(6,28,26,28,2,c); break;
                case ZooIcon.Clock:
                    Dot(16,16,14,14,c); Dot(16,16,10.5f,10.5f,new Color32(255,248,218,255));
                    Line(16,16,16,23,3,Green); Line(16,16,21,13,3,Green); Dot(16,16,2,2,Gold);break;
                case ZooIcon.Upgrade:
                    Line(6,16,16,26,5,c); Line(16,26,26,16,5,c); Line(16,25,16,11,5,c);
                    Line(7,5,25,5,4,c);break;
                case ZooIcon.Paw:
                    Dot(16,11,8,6.5f,c);Dot(11,8,5,4,c);Dot(21,8,5,4,c);
                    Dot(5,18,3.1f,4.2f,c);Dot(12,24,3.3f,4.7f,c);Dot(20,24,3.3f,4.7f,c);Dot(27,18,3.1f,4.2f,c);break;
                case ZooIcon.Leaf:
                    Shape(Green,6,10,6,16,10,23,28,29,26,14,21,8,14,6);
                    Shape(new Color32(136,198,66,255),6,10,6,16,10,23,28,29);
                    Line(4,4,20,20,3,c);break;
                case ZooIcon.Coin:
                    Dot(16,15,14,14,new Color32(194,121,31,255));Dot(16,17,14,14,Gold);
                    Dot(16,17,10,10,new Color32(247,153,22,255));
                    Shape(new Color32(255,243,159,255),16,25,22,17,16,9,10,17);
                    Line(7,23,11,27,2.5f,Color.white);break;
                case ZooIcon.Keeper:
                    Dot(16,13,9,10,new Color32(248,192,119,255));Dot(16,21,10,8,c);
                    Shape(c,3,17,29,17,26,22,6,22); Line(3,18,29,18,3,c);
                    Line(8,23,24,23,3,Gold);Dot(12,13,1.25f,1.8f,c);Dot(20,13,1.25f,1.8f,c);break;
                case ZooIcon.Carrot:
                    Line(20,21,20,29,5,Green); Line(20,21,28,27,5,Green);Line(20,21,28,19,4,Green);
                    Shape(new Color32(255,137,30,255),3,3,10,22,16,24,23,17,21,11);
                    Line(11,16,14,13,2.4f,Gold);Line(8,10,10,8,2,Gold);break;
                case ZooIcon.Broom:
                    Line(14,13,26,29,4,c);Shape(Gold,1,9,12,16,20,10,16,2,7,4);
                    Line(12,16,20,10,4,Coral);Line(4,10,9,6,2,Color.white);break;
                case ZooIcon.Open:
                case ZooIcon.Lock:
                    Line(10,16,10,24,3,c);Line(10,24,14,28,3,c);Line(14,28,19,28,3,c);Line(19,28,22,24,3,c);
                    if(icon==ZooIcon.Lock)Line(22,24,22,16,3,c);
                    Shape(c,6,18,26,18,26,4,6,4);Dot(16,12,2.8f,2.8f,Color.white);Line(16,12,16,8,2,Color.white);break;
                case ZooIcon.Egg:
                    Dot(16,15,10,12,new Color32(239,156,43,255));
                    Dot(16,17,9,12,new Color32(255,239,190,255));
                    Dot(13,21,2.8f,3.5f,Gold); Dot(20,14,2.4f,2.5f,Gold);
                    Dot(13,10,1.8f,1.8f,Coral);
                    Line(5,9,9,5,3,Gold); Line(9,5,23,5,3,Gold); Line(23,5,27,9,3,Gold);
                    break;
                case ZooIcon.Turn:
                    for (int i=0;i<17;i++)
                    {
                        float a=i*.29f+.66f, b=a+.29f;
                        Line(16+10*Mathf.Cos(a),16+10*Mathf.Sin(a),16+10*Mathf.Cos(b),16+10*Mathf.Sin(b),3,c);
                    }
                    Shape(c,17,21,28,18,28,29);
                    break;
                case ZooIcon.Focus:
                    for(int i=0;i<4;i++){int x=i%2==0?1:-1,y=i<2?1:-1;
                        Line(16+x*12,16+y*12,16+x*5,16+y*12,3,c);Line(16+x*12,16+y*12,16+x*12,16+y*5,3,c);}
                    Dot(16,16,4,4,c);break;
                case ZooIcon.Check:Line(4,16,12,8,4,c);Line(12,8,28,25,4,c);break;
                case ZooIcon.Heart:Dot(10,20,7,7,Coral);Dot(22,20,7,7,Coral);Shape(Coral,3,19,29,19,16,4);break;
                case ZooIcon.Cross:Line(7,7,25,25,3.6f,c);Line(25,7,7,25,3.6f,c);break;
                case ZooIcon.Move:
                    Line(4,16,28,16,3,c);Line(16,4,16,28,3,c);
                    Shape(c,1,16,8,22,8,10);Shape(c,31,16,24,22,24,10);
                    Shape(c,16,31,10,24,22,24);Shape(c,16,1,10,8,22,8);break;
                case ZooIcon.Sun: Dot(16,16,8,8,Gold);for(int i=0;i<8;i++){float a=i*Mathf.PI/4;Dot(16+Mathf.Cos(a)*13,16+Mathf.Sin(a)*13,1.9f,1.9f,Gold);}break;
                case ZooIcon.Home: Shape(c,1,16,16,30,31,16);Shape(c,6,17,26,17,26,4,6,4);break;
                case ZooIcon.Chart:Line(6,6,6,13,5,c);Line(16,6,16,21,5,c);Line(26,6,26,27,5,c);break;
                case ZooIcon.Anchor:
                    Dot(16,25,4,4,c);Line(16,25,16,4,3,c);Line(9,18,23,18,3,c);
                    Line(16,4,5,11,3,c);Line(16,4,27,11,3,c);Shape(c,2,16,4,7,10,14);Shape(c,30,16,28,7,22,14);break;
                case ZooIcon.Map:
                    Shape(c,3,4,3,24,10,28,10,8);Shape(c,13,8,13,28,20,24,20,4);Shape(c,23,4,23,24,30,28,30,8);break;
                case ZooIcon.Tag:Shape(c,3,27,29,27,29,9,20,9,12,3,12,9,3,9);
                    for(int i=0;i<3;i++)Dot(9+i*7,18,2,2,Green);break;
                case ZooIcon.Edit:Line(7,7,23,23,8,c);Shape(c,2,2,4,12,12,4);Line(24,28,28,24,4,c);break;
                case ZooIcon.Star:
                {
                    int start=vh.currentVertCount;
                    vh.AddVert(P(16,16),c,Vector2.zero);
                    for(int i=0;i<10;i++)
                    {
                        float a=i*Mathf.PI/5, r=i%2==0?16:8;
                        vh.AddVert(P(16+Mathf.Sin(a)*r,15+Mathf.Cos(a)*r),c,Vector2.zero);
                    }
                    for(int i=0;i<10;i++) vh.AddTriangle(start,start+i+1,start+(i+1)%10+1);
                    break;
                }
                case ZooIcon.Info:Dot(16,25,2.8f,2.8f,c);Line(16,17,16,6,5,c);break;
                default:Line(12,6,22,16,4,c);Line(22,16,12,26,4,c);break;
            }
        }
    }
}
