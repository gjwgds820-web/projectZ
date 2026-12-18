using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // One cache belongs to the park, so additive shop transitions reuse the same
    // opaque meshes, swatch material and previews. No renderer per leaf or slat.
    [DisallowMultipleComponent]
    internal sealed class ZooAmenityArt : MonoBehaviour
    {
        readonly Dictionary<(string, int), Mesh> forms = new();
        readonly Dictionary<string, Texture2D> previews = new();
        ExhibitPaint paint;
        ExhibitMesh shapes;
        ZooModelPreview painter;

        internal static ZooAmenityArt On(ZooMap map) =>
            map.TryGetComponent<ZooAmenityArt>(out var art) ? art : map.gameObject.AddComponent<ZooAmenityArt>();

        internal static string Sku(ZooKioskKind kind) => kind switch
        {
            ZooKioskKind.Juice => "JuiceBar",
            ZooKioskKind.Gift => "GiftShop",
            ZooKioskKind.Rest => "ShadeRest",
            _ => "Kiosk"
        };

        internal static Transform Create(ZooKioskKind kind, Transform parent, V position, Quaternion rotation, int level)
        {
            var model = On(parent.GetComponentInParent<ZooMap>()).Model(Sku(kind), parent, level);
            model.SetPositionAndRotation(position, rotation);
            return model;
        }

        internal Transform Model(string sku, Transform parent, int level)
        {
            var mesh = Shape(sku, level);
            var obj = new GameObject(sku, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = paint.Solid;
            return obj.transform;
        }

        internal Texture2D Preview(string sku)
        {
            if (previews.TryGetValue(sku, out var preview)) return preview;
            var mesh = Shape(sku, 1);
            painter ??= new ZooModelPreview();
            return previews[sku] = painter.Draw(mesh, (Texture2D)paint.Solid.GetTexture("_BaseMap"));
        }

        void OnDestroy()
        {
            foreach (var model in forms.Values) Release(model);
            foreach (var image in previews.Values) Release(image);
            if (paint == null) return;
            if (Application.isPlaying) paint.Dispose();
            else
            {
                Release(paint.Solid.GetTexture("_BaseMap"));
                Release(paint.Solid);
                Release(paint.Glass);
            }
        }

        static void Release(UnityEngine.Object asset)
        {
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }

        Mesh Shape(string sku, int level)
        {
            if (forms.TryGetValue((sku, level), out var mesh)) return mesh;
            if (paint == null)
            {
                paint = new ExhibitPaint();
                paint.Solid.enableInstancing = true;
                shapes = new ExhibitMesh(paint);
            }
            switch (sku)
            {
                case "PlazaFountain": Fountain(); break;
                case "LilyPond": Pond(false); break;
                case "Cascade": Pond(true); break;
                case "CranePair": Cranes(); break;
                case "TrailMap": Directory(); break;
                case "Gazebo": Pavilion(); break;
                case "RoseArch": Arch(); break;
                case "PicnicTable": Picnic(); break;
                case "FlowerCart": Cart(); break;
                case "Pennants": Flags(); break;
                case "PawHedge": Hedge(); break;
                case "BambooGrove": Bamboo(); break;
                case "BirchGrove": Trees(false); break;
                case "IslandPalms": Palms(); break;
                case "CherryTree": Trees(true); break;
                case "JuiceBar": Stand(false, level); break;
                case "GiftShop": Stand(true, level); break;
                case "ShadeRest": Shelter(level); break;
                default: throw new ArgumentOutOfRangeException(nameof(sku), sku, "Missing park model");
            }
            mesh = new Mesh { name = sku + " " + level };
            shapes.Upload(mesh);
            paint.Flush();
            return forms[(sku, level)] = mesh;
        }

        const int Pine = 0x155747, Mint = 0x46B999, Lime = 0xA9D64A, Leaf = 0x60AC43, Fir = 0x297B56;
        const int Tide = 0x36C7D6, Sea = 0x177D90, Foam = 0xC3FFF4, Sky = 0x77E4F4;
        const int Cream = 0xFFE9B1, Ivory = 0xFFF8E4, Clay = 0xB25738, Rose = 0xFF7594;
        const int Ink = 0x273A44, Bronze = 0x456F67, Gold = 0xFFBA30, Coral = 0xF0543D, Plum = 0x9F3864;
        const int Bark = 0x694039, Teak = 0xAB623D, Oak = 0xD28B4D, Sand = 0xEDB675;
        const int Rock = 0x82958B, Pebble = 0xB8C4AD, Shade = 0x506C67, Water = 0x36ADCF;
        static readonly int[] Festive = { Coral, Gold, Mint, Rose, Tide, Ivory };
        static readonly int[] Foliage = { Fir, Leaf, 0x7CC34D, 0x9BD25A };
        static readonly int[] Petal = { 0xD95173, 0xF97591, 0xFF96AC, 0xFFB3BC };
        static readonly int[] Stone = { Rock, Pebble, 0x91A092, 0xCDC8A9 };

        static V Circle(int i, int n, float r, float y = 0)
        {
            float a = 2 * Mathf.PI * i / n;
            return new V(r * Mathf.Cos(a), y, r * Mathf.Sin(a));
        }
        void Post(V at, float h, float r, int c, int sides = 8, float top = -1) =>
            shapes.Rod(at, at + V.up*h, r, top < 0 ? r : top, c, sides);
        void Disc(float y, float h, float r, int c, int sides = 12, float top = -1) =>
            Post(V.up*y, h, r, c, sides, top);
        void Orb(V at, float r, int color) => shapes.Ball(at, V.one*r, color, 6, 3);
        void Stonework(V at, V size, int c, float yaw = 0) =>
            shapes.Ball(at, size, c, 7, 4, Quaternion.Euler(0,yaw,0));
        void Box(float x, float y, float z, float w, float h, float d, int c) =>
            shapes.Box(new(x,y,z), new(w,h,d), c);
        void Bloom(V at, float width, int c)
        {
            Post(at, width*.28f, width*.4f, c, 6, width);
            Post(at + V.up * (width*.28f), width*.24f, width*.42f, Gold, 5);
        }
        void Rim(int n, float radius, float y, float width, float height, int a, int b)
        {
            float length = 2 * radius * Mathf.Tan(Mathf.PI / n);
            for (int i = 0; i < n; ++i)
                shapes.Box(Circle(i,n,radius,y), new(width,height,length*.99f), i % 2 == 0 ? a : b,
                    Quaternion.Euler(0, -i * 360f / n, 0));
        }

        void Fountain()
        {
            Disc(0,.13f,1.68f,Shade,16,1.6f);
            Disc(.13f,.21f,1.52f,Sand,16,1.55f);
            Disc(.34f,.03f,1.54f,Water,16);
            Rim(16,1.52f,.375f,.26f,.16f,Cream,0xFFE49F);
            Disc(.36f,.18f,.46f,Pebble,10,.31f);
            Disc(.54f,.48f,.26f,Ivory,10,.19f);
            Disc(.97f,.27f,.32f,Teak,12,.82f);
            Disc(1.22f,.09f,.84f,Cream);
            Disc(1.31f,.025f,.78f,Tide);
            Disc(1.33f,.31f,.18f,Gold,8,.08f);
            for (int i = 0; i < 6; i++)
            {
                var a = Circle(i,6,.07f,1.63f);
                var b = Circle(i,6,.42f,2.02f);
                var c = Circle(i,6,.71f,1.92f);
                var d = Circle(i,6,1.09f,.41f);
                shapes.Rod(a,b,.052f,.047f,Sky,5);
                shapes.Rod(b,c,.047f,.041f,Foam,5);
                shapes.Rod(c,Vector3.Lerp(c,d,.34f)+V.right*.015f,.04f,.028f,Sky,5);
                for (int j=0;j<3;j++) Orb(V.Lerp(c,d,.49f+j*.2f),.045f+j*.008f,j==1?Foam:Sky);
                Stonework(d, new(.18f,.09f,.13f), Foam);
            }
        }

        void Pond(bool cascade)
        {
            Disc(0,.1f,1.72f,Fir,14,1.66f);
            Disc(.1f,.07f,1.53f,Sea,14);
            Disc(.17f,.016f,1.42f,Tide,14);
            for(int i=0;i<17;i++)
            {
                var p = Circle(i,17,1.52f,.16f);
                Stonework(p, new(.28f,.19f+i%3*.045f,.37f), Stone[i%4], -360f*i/17);
                if(i%5!=0)continue;
                for(int j=0;j<3;j++)
                {
                    var basePt = p*.86f + V.right*((j-1)*.11f);
                    var tip = basePt + new V((j-1)*.09f,.62f-j*.12f,.04f);
                    shapes.Rod(basePt,tip,.037f,.026f,Leaf,5);
                    Post(tip,.19f,.05f,Teak,5);
                }
            }
            for(int i=0;i<5;i++)
            {
                var p = Circle(i,10,.83f+i%2*.2f,.187f);
                Post(p,.023f,.24f-i%2*.05f,i%2==0?Leaf:Lime,9);
                if(i%2==0) Bloom(p+V.up*.024f,.133f,Rose);
            }
            if(!cascade) return;
            for(int i=0;i<3;i++)
            {
                float h = 1.28f-i*.33f, z = -.99f+i*.42f;
                Box(0,h*.5f,z,1.46f,h,.62f,Stone[i]);
                Stonework(new(-.82f,h*.54f,z),new(.4f,h*.65f,.4f),Stone[3-i]);
                Stonework(new(.86f,h*.43f,z),new(.45f,h*.55f,.37f),Stone[i]);
                Box(0,h+.015f,z,.85f,.045f,.63f,Tide);
                for(int j=0;j<5;j++)
                    Box((j-2)*.17f,h-.16f,z+.33f,.17f,.4f,.088f,j%2==0?Sky:Tide);
                Stonework(new(0,h-.34f,z+.37f),new(.53f,.08f,.17f),Foam);
            }
            Stonework(new(0,.22f,.37f),new(.61f,.1f,.2f),Foam);
        }

        void Cranes()
        {
            Disc(0,.16f,1.29f,Shade);
            Disc(.16f,.1f,1.2f,Gold);
            Disc(.26f,.15f,1.16f,Bronze);
            Disc(.41f,.05f,1.19f,Mint);
            for (int s=-1;s<=1;s+=2)
            {
                shapes.Frame(new V(s*.47f,0,s*.13f), Quaternion.Euler(0,-s*53,0));
                float h = s==1?1.4f:1.18f;
                for(int i=-1;i<=1;i+=2)
                    shapes.Rod(new(.105f*i,.45f,i*.12f),new(.11f*i,h,0),.039f,.054f,Gold,6);
                Stonework(new(0,h,0),new(.27f,.31f,.54f),Bronze);
                for(int i=-1;i<=1;i+=2)
                    Stonework(new(i*.2f,h+.07f,-.095f),new(.107f,.195f,.46f),Mint);
                shapes.Rod(new(0,h,.24f),new(0,h+.42f,.45f),.16f,.093f,Bronze);
                shapes.Rod(new(0,h+.42f,.45f),new(0,h+.8f,.34f),.095f,.073f,Bronze);
                Orb(new(0,h+.8f,.37f),.178f,Gold);
                shapes.Rod(new(0,h+.8f,.44f),new(0,h+.77f,.82f),.08f,0,Bronze,6);
                Orb(new(.13f,h+.82f,.42f),.031f,Ink);
                Orb(new(-.13f,h+.82f,.42f),.031f,Ink);
            }
        }

        void Directory()
        {
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*.9f,1,0,.16f,2,.16f,Bark);
                Box(s*.9f,.14f,0,.29f,.28f,.28f,Rock);
            }
            Box(0,1.28f,0,1.78f,1.18f,.13f,Teak);
            Box(0,1.28f,.075f,1.57f,.99f,.047f,Cream);
            Box(0,1.28f,.104f,1.42f,.85f,.017f,Lime);
            Box(-.29f,1.48f,.118f,.66f,.27f,.032f,Leaf);
            Box(.33f,1.18f,.118f,.52f,.4f,.032f,Tide);
            Box(-.19f,1.23f,.14f,.09f,.72f,.019f,Ivory);
            Box(0,1.28f,.14f,1.41f,.089f,.019f,Ivory);
            Orb(new(-.19f,1.13f,.17f),.13f,Coral);
            for(int s=-1;s<=1;s+=2)
                shapes.Box(new(0,2,.21f*s),new(2.35f,.135f,.56f),Pine,Quaternion.Euler(s*24,0,0));
            Box(0,2.14f,0,2.4f,.13f,.12f,Gold);
            Box(0,.3f,.24f,1.55f,.36f,.45f,Oak);
            for(int i=0;i<8;i++) Bloom(new((i-3.5f)*.17f,.51f,.23f),.14f,i%2==0?Rose:Ivory);
        }

        void Pavilion()
        {
            Disc(0,.19f,1.59f,Shade,8);
            Disc(.19f,.1f,1.52f,Sand,8);
            for(int i=0;i<8;i++)
            {
                V p = Circle(i,8,1.29f,.29f);
                Post(p,1.7f,.088f,Teak);
                Post(p,.24f,.126f,Bronze);
                Post(p+V.up*1.52f,.16f,.145f,Gold);
                if(i==1 || i==2)continue;
                V q = Circle(i+1,8,1.29f,.29f);
                shapes.Beam(p+V.up*.62f,q+V.up*.62f,.107f,.1f,Oak);
                for(int j=1;j<=3;j++)Post(V.Lerp(p,q,j*.25f),.6f,.032f,Pine,4);
            }
            Disc(1.97f,.13f,1.72f,Bark,8);
            Disc(2.1f,.55f,1.77f,Pine,8,.48f);
            Disc(2.64f,.23f,.61f,Mint,8,.11f);
            for(int i=0;i<8;i++)shapes.Rod(Circle(i,8,1.77f,2.11f),Circle(i,8,.43f,2.68f),.043f,.03f,Gold,5);
            Orb(V.up*2.92f,.142f,Gold);
        }

        void Arch()
        {
            V prev=default;
            for(int i=0;i<=8;i++)
            {
                var theta = Mathf.PI*i/8;
                var p = new V(1.07f*Mathf.Cos(theta),1.49f+Mathf.Sin(theta)*.97f,0);
                if(i==0 || i==8)
                {
                    Box(p.x,.77f,0,.205f,1.54f,.24f,Cream);
                    Box(p.x,.22f,0,.72f,.44f,.77f,Clay);
                    for(int j=0;j<4;j++)
                    {
                        var side = new V(p.x+.08f*(j%2),j*.26f+.54f,.095f);
                        Stonework(side,new(.26f,.27f,.28f),Foliage[j]);
                        Orb(side+V.forward*.22f,.125f,j%2==0?Rose:Plum);
                    }
                }
                if(i>0) shapes.Beam(prev,p,.26f,.27f,Cream);
                Stonework(p,new(.31f,.25f,.32f),Foliage[i%4]);
                Orb(p+V.forward*.25f,.18f,i%2==0?Rose:Coral);
                Orb(p+new V(-.12f,.14f,.195f),.11f,Ivory);
                prev=p;
            }
        }

        void Picnic()
        {
            for (int s=-1;s<=1;s+=2)
            {
                Box(0,.48f,s*.81f,2.03f,.13f,.38f,Sand);
                for(int i=-1;i<=1;i+=2)
                {
                    Box(i*.73f,.23f,s*.81f,.18f,.46f,.28f,Teak);
                    shapes.Beam(new(i*.73f,0,s*.49f),new(i*.73f,.78f,-s*.34f),.145f,.14f,Bark);
                }
            }
            for(int i=-1;i<=1;i++)Box(0,.8f,i*.26f,2.1f,.12f,.245f,Oak);
            Disc(.86f,1.54f,.055f,Pine);
            for(int j=0;j<10;j++)
            {
                var a = Circle(j,10,1.43f,1.98f);
                var b = Circle(j+1,10,1.43f,1.98f);
                int c=j%2==0?Coral:Ivory;
                shapes.Tri(V.up*2.42f,b,a,c);
                shapes.Quad(a,b,b-V.up*.13f,a-V.up*.13f,c);
            }
            Orb(V.up*2.44f,.11f,Gold);
        }

        void Cart()
        {
            for(int side=-1;side<=1;side+=2)
            {
                V c = new(-.38f,.47f,.565f*side);
                for(int i=0;i<10;i++)
                {
                    float angle=i*Mathf.PI/5;
                    V Spoke(float a)=>new(.446f*Mathf.Cos(a),.446f*Mathf.Sin(a),0);
                    shapes.Beam(c+Spoke(angle),c+Spoke(angle+Mathf.PI/5),.09f,.088f,Bark);
                    shapes.Beam(c,c+Spoke(angle),.04f,.04f,Sand);
                }
                shapes.Rod(c-V.forward*.07f,c+V.forward*.07f,.115f,.115f,Gold);
                Box(.64f,.31f,.37f*side,.13f,.62f,.13f,Teak);
                shapes.Beam(new(.6f,.55f,.37f*side),new(1.42f,.74f,.37f*side),.11f,.11f,Teak);
            }
            Box(0,.78f,0,1.79f,.48f,1,Oak);
            Box(0,1.01f,0,1.89f,.115f,1.09f,Cream);
            for(int i=-2;i<=2;i++)
                for(int j=-1;j<=1;j++)
                {
                    V p = new(i*.36f,1.12f+(i+j+4)%3*.045f,j*.31f);
                    Stonework(p,new(.23f,.19f,.22f),Foliage[(i+j+4)%4]);
                    Bloom(p+V.up*.14f,.172f,Festive[(i+5+j*2)%6]);
                }
        }

        void Flags()
        {
            for(int side=-1;side<=1;side+=2)
            {
                V at = new(side*1.47f,0,0);
                Post(at,2.28f,.069f,Bark);
                Post(at,.35f,.18f,Rock,6,.115f);
                Orb(at+V.up*2.34f,.128f,Gold);
            }
            V Edge(int i) => new((i-4.5f)*.327f,1.75f+.021f*(i-4.5f)*(i-4.5f),0);
            for(int i=0;i<9;i++)
            {
                V a = Edge(i), b = Edge(i+1), c = (a+b)*.5f - V.up*.39f;
                shapes.Beam(a,b,.032f,.032f,Teak);
                shapes.Tri(a,b,c,Festive[i%6]);
                shapes.Tri(c,b,a,Festive[i%6]);
            }
        }

        void Hedge()
        {
            Disc(0,.14f,1.38f,Shade);
            Disc(.14f,.14f,1.33f,Cream);
            Disc(.28f,.055f,1.22f,Fir);
            Stonework(new(0,.56f,.26f),new(.75f,.49f,.72f),Leaf);
            for(int i=0;i<4;i++)
            {
                float x = (i-1.5f)*.535f;
                var p = new V(x,.47f,Mathf.Abs(x)*.39f-.856f);
                Stonework(p,new(.265f,.35f,.325f),0x91CB46);
            }
            for(int i=0;i<10;i++)
            {
                var p = Circle(i,20,1.07f,.34f);
                Bloom(p,.094f,i%2==0?Rose:Ivory);
            }
        }

        void Bamboo()
        {
            Disc(0,.2f,1.14f,Shade,10,1.21f);
            Disc(.2f,.067f,1.09f,Pebble,10);
            for(int i=0;i<7;i++)
            {
                V start = Circle(i,7,.45f,.22f);
                V dir = Circle(i,7,.036f,.38f+i%3*.086f);
                for(int j=0;j<5;j++)
                {
                    V p = start+dir*j, q=p+dir;
                    shapes.Rod(p,q,.066f,.062f,Foliage[(i+1)%3]);
                    shapes.Rod(q-dir*.09f,q,.084f,.084f,Lime);
                    if(j<2) continue;
                    V tip = q+Circle(i*3+j,7,.46f,.14f);
                    shapes.Rod(q,tip,.128f,.006f,Foliage[(i+j)%4],5);
                }
                Stonework(Circle(i,7,.845f,.25f), new(.27f,.26f,.22f),Stone[i%4]);
            }
        }

        void Trees(bool cherry)
        {
            Disc(0,.14f,1.37f,Fir,11,1.32f);
            Disc(.14f,.04f,1.32f,Leaf,11);
            for(int i=0;i<10;i++)
            {
                V p=Circle(i,10,1.13f,.19f);
                Stonework(p,new(.27f,.215f,.26f),Foliage[i%4]);
                Bloom(p + V.up*.175f,.108f,i%2==0?Ivory:Gold);
            }
            if(cherry)
            {
                shapes.Rod(V.up*.18f,new(.12f,1.19f,0),.26f,.177f,Bark);
                for(int i=0;i<6;i++)
                {
                    V p = Circle(i,6,.85f,1.8f+i%3*.23f);
                    shapes.Rod(new(.11f,.95f,0),p,.133f,.08f,Bark);
                    Stonework(p,new(.69f,.57f,.73f),Petal[i%3],i*30);
                    Stonework(p+V.up*.29f,new(.52f,.38f,.5f),Petal[2+i%2],i*37);
                }
                Stonework(new(0,2.65f,0),new(.96f,.63f,.99f),Petal[3]);
                return;
            }
            for(int i=0;i<3;i++)
            {
                V at = Circle(i,3,.66f,.16f);
                float h = 1.47f+i*.46f;
                Post(at,h,.126f,Ivory,7,.068f);
                for(int j=1;j<=4;j++)Post(at+V.up*(j*.273f),.065f-j*.005f,.132f-j*.006f,Shade,7);
                Stonework(at+V.up*h,new(.72f,.81f,.69f),Foliage[i],i*34);
                Stonework(at+V.up*(h+.66f),new(.56f,.61f,.58f),Foliage[i+1]);
            }
        }

        void Palms()
        {
            Disc(0,.25f,1.04f,Clay,12,1.15f);
            Disc(.25f,.08f,1.175f,Sand);
            Disc(.33f,.04f,1.12f,Cream);
            for(int s=-1;s<=1;s+=2)
            {
                var p=new V(s*.24f,.33f,0);
                var rise = new V(.063f*s,.267f,s*.03f);
                for(int i=0;i<7+s;i++)
                {
                    shapes.Rod(p,p+rise,.13f,.095f,i%2==0?Oak:Teak);
                    p+=rise;
                }
                for(int j=0;j<8;j++)
                {
                    V q = p + Circle(j,8,.53f,.33f);
                    V end = p + Circle(j,8,.994f,-.27f+(j%3)*.14f);
                    V d = Circle(j+2,8,.21f);
                    int color=Foliage[j%4];
                    var mid=q+V.up*.133f;
                    shapes.Tri(p,q+d,mid,color);
                    shapes.Tri(p,mid,q-d,color);
                    shapes.Tri(q+d,end,mid,Foliage[(j+1)%4]);
                    shapes.Tri(q-d,mid,end,Foliage[(j+1)%4]);
                }
                Orb(p+new V(.13f,0,.1f),.174f,Clay);
                Orb(p+new V(-.15f,0,.1f),.173f,Teak);
            }
            for(int i=0;i<6;i++) Stonework(Circle(i,6,.77f,.39f),new(.32f,.23f,.36f),Foliage[i%4]);
        }

        void Stand(bool gift, int level)
        {
            int accent = gift ? Plum : Sea, stripe = gift ? Rose : Mint, trim = level==1 ? Cream : Gold;
            Box(0,.085f,0,1.52f,.17f,1.01f,Bark);
            Box(0,.33f,0,1.42f,.42f,.91f,accent);
            Box(0,.57f,.033f,1.52f,.092f,1.063f,Sand);
            for(int j=-3;j<=3;j++)Box(j*.18f,.325f,.457f,.142f,.283f,.018f,stripe);
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*.642f,.89f,-.32f,.111f,1.04f,.123f,Teak);
                Box(s*.642f,1.06f,-.32f,.144f,.08f,.152f,trim);
                if(level>1)
                {
                    Box(s*.608f,.22f,.49f,.26f,.31f,.26f,Clay);
                    Orb(new(s*.608f,.458f,.48f),.163f,Lime);
                }
            }
            Box(0,.94f,-.404f,1.22f,.57f,.082f,Oak);
            Box(0,.95f,-.37f,1.18f,.061f,.28f,Cream);
            // A clerk peeking out over the display.
            Box(-.2f,.727f,-.074f,.26f,.258f,.21f,accent);
            Orb(new(-.2f,.96f,-.052f),.172f,0xFFC79D);
            Post(new(-.2f,1.042f,-.03f),.089f,.188f,stripe,8,.124f);
            for(int s=-1;s<=1;s+=2)Box(-.2f+s*.061f,.963f,.086f,.026f,.04f,.021f,Ink);

            Box(0,1.245f,0,1.49f,.082f,1.053f,accent);
            for(int i=-4;i<=4;i++)
            {
                int cloth = i%2==0 ? stripe : Ivory;
                shapes.Box(new(i*.173f,1.32f,.092f),new(.173f,.1f,1.27f),cloth,Quaternion.Euler(9,0,0));
                Box(i*.173f,1.15f,.702f,.173f,.117f,.051f,cloth);
            }
            Box(0,1.407f,-.16f,.73f,.089f,.65f,accent);
            if(gift)
            {
                // Ribboned parcels and a giant wrapped present as a rooftop sign.
                for(int i=0;i<4;i++) Parcel(new((i-1.5f)*.294f,.628f,.302f),.225f,Festive[i]);
                Parcel(new(0,1.461f,-.18f),.58f,Coral);
            }
            else
            {
                for(int i=0;i<5;i++)
                {
                    var p = new V((i-2)*.231f,.63f,.35f);
                    Post(p,.17f,.066f,Festive[i],7,.079f);
                    Post(p+V.up*.17f,.033f,.093f,Ivory,7);
                }
                Post(new(0,1.445f,-.14f),.474f,.18f,Gold,10,.236f);
                Post(new(0,1.72f,-.14f),.067f,.226f,Ivory,10);
                Post(new(0,1.91f,-.14f),.065f,.267f,Ivory,10);
                shapes.Rod(new(0,1.95f,-.14f),new(-.135f,2.293f,-.14f),.032f,.032f,Coral,6);
                Orb(new(.211f,2,-.14f),.132f,0xFF8329);
            }
            if(level>=3)
                for(int i=-1;i<=1;i+=2)
                {
                    Box(i*.58f,1.61f,-.28f,.036f,.5f,.041f,Teak);
                    Box(i*.58f,1.81f,-.28f,.21f,.31f,.121f,Gold);
                    Orb(new(i*.58f,1.875f,-.28f),.13f,trim);
                }
        }

        void Parcel(V p, float w, int c)
        {
            shapes.Box(p+V.up*w*.44f,new(w,w*.88f,w),c);
            shapes.Box(p+V.up*w*.825f,new(w*1.08f,w*.21f,w*1.08f),c);
            shapes.Box(p+V.up*w*.48f,new(w*.2f,w*.96f,w*1.1f),Gold);
            shapes.Box(p+V.up*w*.48f,new(w*1.1f,w*.96f,w*.2f),Gold);
            for(int s=-1;s<=1;s+=2) Orb(p+new V(s*.174f*w,w,0),w*.173f,Cream);
        }

        void Shelter(int level)
        {
            Box(0,.063f,0,1.52f,.126f,1.026f,Bark);
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*.66f,.93f,-.191f,.103f,1.86f,.121f,Teak);
                Box(s*.66f,.261f,-.19f,.16f,.45f,.173f,Gold);
                shapes.Beam(new(s*.66f,1.18f,-.191f),new(s*.66f,1.71f,.71f),.07f,.09f,Teak);
                Box(s*.66f,1.71f,.51f,.108f,.125f,2.03f,Bark);
                if(level>=2)
                {
                    Box(s*.57f,.244f,.36f,.32f,.32f,.326f,Clay);
                    Stonework(new(s*.57f,.47f,.36f),new(.201f,.237f,.21f),Leaf);
                    if(level==3) Bloom(new(s*.57f,.67f,.36f),.143f,Rose);
                }
            }
            for(int i=-1;i<=1;i++)
            {
                Box(0,.52f,i*.113f,1.25f,.083f,.1f,Oak);
                Box(0,.79f+i*.111f,-.16f,1.25f,.093f,.071f,Sand);
            }
            for(int i=-1;i<=1;i+=2)Box(i*.381f,.331f,0,.136f,.381f,.216f,Pine);
            for(int j=-4;j<=4;j++)
            {
                int cloth=j%2==0 ? (level>1?Sea:Fir) : Ivory;
                shapes.Box(new(j*.171f,1.86f,.63f),new(.171f,.066f,2.17f),cloth,Quaternion.Euler(4,0,0));
                Box(j*.171f,1.72f,1.696f,.171f,.148f,.041f,cloth);
            }
            if(level==3)
            {
                Box(0,1.997f,-.36f,1.51f,.124f,.17f,Gold);
                for(int i=-2;i<=2;i++)
                    Orb(new(i*.261f,1.619f,1.648f),.068f,i%2==0?Gold:Tide);
            }
        }
    }
}
