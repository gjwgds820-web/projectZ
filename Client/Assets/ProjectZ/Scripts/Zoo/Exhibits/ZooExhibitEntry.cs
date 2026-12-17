using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // Local +Z faces the visitors. The glass spans the opening between the two perimeter posts.
    internal static class ZooExhibitEntry
    {
        const int Jade = 0x17665C, Ink = 0x203F43, Ivory = 0xFFEFC6, Brass = 0xF5B849;
        const int Paper = 0xFFFAE6, Coral = 0xEE6737, Mint = 0x78CAB0;

        // The forest approach comes in from +X. Leave that lane open.
        static int StandSide(HabitatEnvironment theme) => theme == HabitatEnvironment.Waterside ? 1 : -1;

        // In the gate bay's frame (+Z faces the public), shared with the pickup animation.
        internal static V FeedPickup(HabitatEnvironment theme) => new V(.824f * StandSide(theme), .54f, .692f);

        internal static int Accent(HabitatEnvironment theme) => theme switch
        {
            HabitatEnvironment.Forest => 0x80BF46,
            HabitatEnvironment.Waterside => 0x22BACC,
            _ => 0xFFB332
        };

        internal static void Build(ExhibitMesh b, ExhibitMesh glass, HabitatEnvironment theme, int level, float top)
        {
            int accent = Accent(theme);
            b.Box(new V(0, .106f, 0), new V(2.39f, .212f, .23f), 0xD8AD80);
            b.Box(new V(0, .227f, 0), new V(2.39f, .058f, .25f), Ivory);
            b.Box(new V(0, .265f, 0), new V(2.38f, .034f, .1f), Jade);
            glass.Quad(new V(-1.18f, .26f, 0), new V(1.18f, .26f, 0),
                new V(1.18f, top, 0), new V(-1.18f, top, 0), 0x9AE6E5);
            b.Box(new V(0, top, 0), new V(2.38f, .055f, .086f), Jade);
            b.Box(new V(0, top + .037f, 0), new V(2.38f, .029f, .119f), Ivory);
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(new V(side * 1.11f, (top + .26f) * .5f, 0), new V(.074f, top - .26f, .078f), Jade);
                b.Box(new V(side * 1.11f, top + .008f, 0), new V(.091f, .097f, .129f), Brass);
                b.Box(new V(side * 1.11f, .31f, 0), new V(.099f, .109f, .119f), Brass);
            }
            Verge(b, theme);
            Deck(b, level);
            int signSide = StandSide(theme);
            FeedStand(b, theme, level);
            if (level >= 3)
            {
                Bench(b, signSide);
                Awning(b, signSide, accent);
                Telescope(b, -signSide, accent);
            }
            else Planter(b, signSide, accent);
        }

        // The original footpath ends in a round cap on the far side of the window.
        // A shallow bank keeps the path outside the habitat while retaining its route.
        internal static void Verge(ExhibitMesh b, HabitatEnvironment theme)
        {
            int color = theme switch
            {
                HabitatEnvironment.Forest => 0x68AE3B,
                HabitatEnvironment.Waterside => 0xF8D486,
                _ => 0xB5CE41
            };
            var o = new V(0, .053f, 0);
            var a = o + V.right * 1.34f;
            for (int i = 1; i <= 12; i++)
            {
                float t = Mathf.PI*i/12;
                var d = new V(Mathf.Cos(t),0,-Mathf.Sin(t));
                var c = o + d * (1.34f + Mathf.Sin(t*4)*.066f);
                b.Tri(o,a,c,color);
                b.Quad(a, a-V.up*.06f, c-V.up*.06f,c,color);
                a = c;
            }
            for (int i = 0; i < 4; i++)
            {
                var p = o + new V(.58f-.17f*i,0,-.45f-.135f*i);
                b.Ball(p,new V(.135f,.039f,.084f)*(1-i*.12f),i%2==0 ? 0xE3BB76 : 0xF4D490,6,3);
            }
        }

        static void Deck(ExhibitMesh b, int level)
        {
            // The deck sits just above both the authored path and player-built path extensions.
            // Shorten the final boards to chamfer the corners where they meet the trail.
            bool expanded = level >= 3;
            int boards = expanded ? 8 : 7;
            float width = expanded ? 3.16f : 2.98f;
            float depth = expanded ? 1.38f : 1.19f;
            float chamfer = expanded ? .18f : .24f;
            float shoulder = depth - chamfer;
            float step = (depth - .14f) / boards;
            float Half(float z) => width * .5f - Mathf.Max(0, z - shoulder);
            void Strip(float start, float end, float y, float inset, int color)
            {
                float a = Half(start) - inset, c = Half(end) - inset;
                b.Quad(new V(-a, y, start), new V(-c, y, end), new V(c, y, end), new V(a, y, start), color);
            }
            b.Box(new V(0, .042f, shoulder * .5f + .02f), new V(width, .084f, shoulder - .04f), Ink);
            Strip(shoulder, depth, .084f, 0, Ink);
            b.Box(new V(0, .047f, depth - .024f), new V(width - 2 * chamfer, .094f, .048f), Jade);
            for (int i = 0; i < boards; ++i)
            {
                float z = .14f + step * i;
                Strip(z, z + step - .012f, .089f, .065f, (i % 3) switch
                {
                    0 => 0xD49658, 1 => 0xE5AD6C, _ => 0xDA9E61
                });
            }
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(new V((width * .5f - .033f) * side, .055f, (shoulder + .13f) * .5f),
                    new V(.065f, .08f, shoulder - .13f), Jade);
                b.Box(new V((width * .5f - chamfer * .5f - .032f) * side, .045f, depth - chamfer * .5f - .01f),
                    new V(.07f, .1f, 1.39f * chamfer), Jade,
                    Quaternion.Euler(0, -45 * side, 0));
                for (int i = 0; i < 4; ++i)
                {
                    float z = .21f + 2 * step * i;
                    var p = new V((Half(z) - .132f) * side, .088f, z);
                    b.Rod(p, p + .006f * V.up, .018f, .018f, 0x885336, 6);
                }
            }
            // Jade paw prints mark the children's viewing position below the handrail.
            for (int side = -1; side <= 1; side += 2)
            {
                var p = new V(.38f * side, .087f, .925f + .085f * side);
                b.Rod(p, p + V.up * .01f, .095f, .095f, Jade);
                for (int i = -1; i <= 1; ++i)
                {
                    var toe = p + new V(.094f * i, 0, -.148f + .035f * i * i);
                    b.Rod(toe, toe + V.up * .01f, .048f, .048f, Jade, 6);
                }
            }
        }

        internal static void FeedStand(ExhibitMesh b, HabitatEnvironment theme, int level)
        {
            int side = StandSide(theme);
            bool basic = level == 1;
            var pickup = FeedPickup(theme);

            // Slim cabinet with a coin slot and push button. The tray faces the
            // centre of the deck and clears both the flower pot and the bench.
            var basePoint = new V(side*.929f,.089f,.431f);
            void Case(float x, float y, float z, float w, float h, float d, int color) =>
                b.Box(basePoint + new V(side*x,y,z),new V(w,h,d),color);
            Case(0,.032f,0,.399f,.066f,.331f,Ink);
            Case(0,.296f,0,.363f,.477f,.269f,basic ? 0x4E7671 : Jade);
            Case(0,.55f,0,.39f,.052f,.304f,basic ? Mint : Brass);
            Case(.111f,.358f,.138f,.098f,.207f,.022f,Ivory);
            Case(.111f,.407f,.153f,.069f,.023f,.016f,Ink);
            var button = basePoint + new V(.111f*side,.321f,.15f);
            b.Rod(button,button+V.forward*.031f,.036f,.03f,Coral);
            b.Box(pickup-V.up*.142f,new V(.286f,.043f,.305f),Ink);
            b.Box(pickup-V.up*.114f,new V(.267f,.016f,.292f),basic ? Mint : Brass);
            b.Rod(pickup-V.up*.106f,pickup+V.up*.006f,.067f,.095f,Paper,12);
            b.Rod(pickup-V.up*.071f,pickup-V.up*.033f,.079f,.089f,Coral,12);
            b.Rod(pickup,pickup+V.up*.022f,.104f,.104f,Ivory,12);
            for (int i = 0; i < 6; ++i)
            {
                var d = Quaternion.AngleAxis(i*72,V.up) * V.forward;
                var p = pickup + (i == 5 ? V.up*.057f : d*.053f + V.up*.024f);
                b.Ball(p,V.one*.036f,i % 3 == 0 ? 0xA3CC38 : i % 3 == 1 ? 0xCE712F : Brass,6,3);
            }

            // The tilted header remains legible at the park camera's angle.
            // The inboard pictogram matches the physical cup underneath.
            var origin = new V(side*(basic ? .942f : 1.02f),.841f,.524f);
            var slope = Quaternion.Euler(-31,-18*side,0);
            float scale = basic ? .8f : 1;
            b.Beam(basePoint+V.up*.55f,origin-slope*V.forward*.022f,.129f,.085f,Ink);
            V Point(float x, float y, float z) => origin + slope * (new V(x,y,z)*scale);
            void Panel(float x,float y,float z,float w,float h,float d,int color) =>
                b.Box(Point(x,y,z),new V(w,h,d)*scale,color,slope);
            Panel(0,0,0,.866f,.446f,.082f,Ink);
            Panel(0,0,.046f,.819f,.398f,.032f,Ivory);
            float cup = -.217f * side;
            Panel(cup,0,.066f,.33f,.326f,.018f,Jade);
            V Icon(float x,float y,float z) => Point(cup+x,y,z);
            b.Quad(Icon(-.077f,-.116f,.082f),Icon(.077f,-.116f,.082f),
                Icon(.117f,.039f,.082f),Icon(-.117f,.039f,.082f),Paper);
            Panel(cup,-.053f,.09f,.188f,.046f,.012f,Coral);
            for (int i = -1; i <= 1; ++i)
                b.Ball(Icon(i*.069f,i == 0 ? .089f : .062f,.09f),V.one*(.047f*scale),
                    i < 0 ? Brass : i > 0 ? 0xA3CC38 : Coral,8,4);
            Panel(cup,.035f,.127f,.258f,.037f,.014f,Ivory);
            HabitatBadge(b,theme,Point(.197f*side,0,.061f),slope,scale,basic);
        }

        // Environment emblems are independent of the first animal placed here.
        static void HabitatBadge(ExhibitMesh b, HabitatEnvironment theme, V origin, Quaternion tilt, float scale, bool basic)
        {
            V P(float x,float y,float z) => origin + tilt * (new V(x,y,z)*scale);
            void Disk(float x,float y,float z,float r,int color) =>
                b.Rod(P(x,y,z),P(x,y,z+.016f),r*scale,r*scale,color,16);
            int field = theme == HabitatEnvironment.Waterside ? 0x096B98 :
                theme == HabitatEnvironment.Forest ? 0xC7EE84 : 0xFFD86A;
            Disk(0,0,0,.235f,Ink);
            Disk(0,0,.015f,.216f,basic ? Ivory : Brass);
            Disk(0,0,.03f,.192f,field);
            if (theme == HabitatEnvironment.Forest)
            {
                b.Box(P(0,-.101f,.053f),new V(.046f,.119f,.012f)*scale,0x8D492C,tilt);
                for (int i = 0; i < 3; i++)
                {
                    float w = .135f-.026f*i, y = -.094f+.074f*i;
                    b.Tri(P(-w,y,.064f+i*.006f),P(w,y,.064f+i*.006f),P(0,y+.115f,.064f+i*.006f),
                        i == 2 ? 0x26935C : i == 1 ? Jade : Ink);
                }
                return;
            }
            if (theme == HabitatEnvironment.Waterside)
            {
                Disk(0,.021f,.055f,.084f,0x68EBFF);
                b.Tri(P(-.071f,.066f,.074f),P(.071f,.066f,.074f),P(0,.163f,.074f),0x68EBFF);
                Disk(-.032f,.025f,.081f,.024f,Paper);
                V Wave(int j) => P((j-4)*.036f,-.094f+.021f*Mathf.Sin(j*1.57f),.062f);
                for (int i = 0; i < 8; ++i)
                    b.Beam(Wave(i),Wave(i+1),.032f*scale,.032f*scale,Paper);
                return;
            }
            Disk(0,.037f,.056f,.103f,0xFF7C2A);
            Disk(0,.037f,.071f,.071f,Paper);
            b.Quad(P(-.084f,-.14f,.091f),P(.087f,-.14f,.091f),
                P(.179f,-.043f,.091f),P(-.18f,.011f,.091f),0x8EB331);
            b.Quad(P(-.082f,-.139f,.102f),P(.077f,-.139f,.102f),
                P(.182f,.006f,.102f),P(-.127f,-.099f,.102f),0x28815A);
        }

        static void Planter(ExhibitMesh b, int side, int accent)
        {
            var p = new V(1.227f * side, .089f, .908f);
            b.Rod(p, p + .213f * V.up, .165f, .209f, 0xD5A072);
            b.Rod(p + .19f * V.up, p + .252f * V.up, .228f, .224f, Ivory);
            b.Rod(p + .25f * V.up, p + .255f * V.up, .19f, .188f, 0x734632);
            for (int i = 0; i < 7; i++)
            {
                var r = Quaternion.Euler(0, i * 137, 0);
                var leaf = p + r * new V(0, .32f, .11f);
                b.Ball(leaf, new V(.061f, .151f, .038f), i % 2 == 0 ? 0x70B544 : 0x208F65,
                    5, 3, r * Quaternion.Euler(46, 0, 0));
            }
            b.Ball(p + new V(.055f, .408f, .027f), new V(.098f, .073f, .091f), accent, 6, 3);
            b.Ball(p + new V(-.069f, .379f, .071f), new V(.068f, .052f, .065f), Paper, 6, 3);
        }

        static void Telescope(ExhibitMesh b, int side, int accent)
        {
            var p = new V(side * 1.194f, .089f, .352f);
            b.Rod(p, p + .091f * V.up, .176f, .14f, Ink);
            b.Rod(p, p + .846f * V.up, .072f, .055f, Jade);
            b.Rod(p + .727f * V.up, p + .801f * V.up, .084f, .084f, Brass);
            var axis = new V(.32f * side, .087f, 1).normalized;
            var head = p + .853f * V.up;
            b.Rod(head - axis * .216f, head + axis * .108f, .127f, .096f, accent);
            b.Rod(head - axis * .256f, head - axis * .189f, .147f, .147f, Ink);
            b.Rod(head + axis * .08f, head + axis * .202f, .077f, .084f, Ink);
            b.Rod(head + axis * .2f, head + axis * .212f, .063f, .054f, Mint);
        }

        static void Bench(ExhibitMesh b, int side)
        {
            // Face the guide and leave the centre lane open. Both feet sit on the extended boards.
            float x = 1.102f * side;
            for (int s = -1; s <= 1; s += 2)
            {
                float leg = x + s * .261f;
                b.Box(new V(leg, .117f, 1.088f), new V(.107f, .062f, .373f), Ink);
                b.Box(new V(leg, .225f, 1.092f), new V(.084f, .207f, .257f), Jade);
                b.Box(new V(leg, .436f, 1.252f), new V(.051f, .41f, .048f), Ink);
                b.Rod(new V(leg, .586f, 1.27f), new V(leg, .586f, 1.288f), .021f, .021f, Brass, 6);
            }
            for (int i = 0; i < 3; ++i)
                b.Box(new V(x, .346f, .966f + i * .106f), new V(.759f, .065f, .096f),
                    i == 1 ? 0xE3A35F : 0xFFCA79);
            b.Box(new V(x, .565f, 1.217f), new V(.772f, .151f, .05f), Jade);
            b.Box(new V(x, .651f, 1.233f), new V(.778f, .036f, .084f), Ivory);
        }

        static void Awning(ExhibitMesh b, int side, int accent)
        {
            var anchor = new V(side * 1.016f, 0, .192f);
            b.Rod(anchor, anchor + V.up * 1.497f, .048f, .048f, Ink);
            b.Beam(anchor + V.up * 1.138f, anchor + new V(0, 1.418f, .366f), .056f, .062f, Brass);
            var slope = Quaternion.Euler(10, 0, 0);
            for (int i = -3; i <= 3; ++i)
            {
                var middle = anchor + new V(i * .154f, 1.489f, .169f);
                int fabric = i % 2 == 0 ? Ivory : accent;
                b.Box(middle, new V(.154f, .049f, .612f), fabric, slope);
                b.Box(middle + new V(0, -.091f, .29f), new V(.154f, .093f, .031f), fabric);
            }
            b.Box(anchor + new V(0, 1.53f, -.121f), new V(1.12f, .065f, .063f), Jade);
        }
    }
}
