using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // The rear stop has a wide deck. Keep the uprights on its side rails so the
    // central approach and the viewing point stay clear at every upgrade level.
    internal static class ZooExhibitLookout
    {
        const int Brass = 0xF8B746, Paper = 0xFFF2C7, Ink = 0x174646;

        internal static void Build(ExhibitMesh b, HabitatEnvironment theme, ExhibitDesign design, int level)
        {
            bool lagoon = theme == HabitatEnvironment.Waterside;
            bool woods = theme == HabitatEnvironment.Forest;
            int post = design.timber;
            float eave = level == 2 ? 1.94f : 2.19f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                V foot = new V(sign * 1.05f, .082f, .365f);
                V head = new V(foot.x, eave, foot.z);
                b.Rod(foot, head, .112f, .084f, post, 7);
                b.Rod(foot, foot + V.up * .265f, .152f, .14f, Ink, 7);
                b.Rod(head - V.up * .14f, head - V.up * .07f, .105f, .104f, Brass, 7);
                b.Beam(head - V.up * .54f, head + V.forward * .62f, .086f,.086f,post);
                b.Beam(head - V.up * .46f, head - V.right * (.41f * sign), .076f,.074f,post);
                b.Box(head + V.forward * .37f, new V(.137f,.103f,1.35f), post);
            }
            b.Box(new V(0,eave,.36f), new V(2.49f,.11f,.14f),post);
            b.Box(new V(0,eave,1.27f), new V(2.45f,.11f,.12f),post);
            if (level == 2)
            {
                // Upgrade I is an open slatted pergola. The roof, finials and
                // habitat-specific edge treatments arrive with the last upgrade.
                for (int j = 0; j < 6; ++j)
                {
                    var p = new V(0,eave+.081f,.14f+j*.232f);
                    b.Box(p,new V(2.54f,.065f,.119f),
                        j == 0 || j == 5 ? design.color : lagoon ? Paper : woods ? 0xB96B38 : 0xE4A462);
                }
                return;
            }
            if (lagoon) WaveRoof(b, design, eave);
            else if (woods) Lodge(b, design, eave);
            else Sail(b, design, eave);
        }

        // A low guide panel beside the railing, with no animal-specific icon.
        internal static void Details(ExhibitMesh b, HabitatEnvironment theme, ExhibitDesign design)
        {
            int side = design.variant == 1 ? -1 : 1;
            var top = new V(.85f * side, .76f, 1.07f);
            b.Rod(new V(.85f*side,.078f,1.07f),top,.068f,.055f,design.timber,6);
            var tilt = Quaternion.Euler(-39, -16 * side, 0);
            void Panel(V p, V size, int color) => b.Box(top + tilt*p,size,color,tilt);
            Panel(V.zero, new V(.61f,.37f,.068f), Ink);
            Panel(new V(0,0,.04f), new V(.55f,.31f,.028f), Paper);
            Panel(new V(-.126f,0,.061f), new V(.221f,.226f,.02f),design.color);
            Panel(new V(.119f,.047f,.061f), new V(.198f,.034f,.021f),Ink);
            Panel(new V(.09f,-.036f,.061f), new V(.14f,.034f,.021f),Ink);

            if (theme != HabitatEnvironment.Waterside) return;
            Buoy(b, new V(-.99f*side,.442f,.915f));
        }

        // The open centre of the lifebuoy is intentional.
        static void Buoy(ExhibitMesh b, V centre)
        {
            V Ring(int i) => centre + Quaternion.Euler(-18,0,30*i) * V.up * .23f;
            for (int i = 0; i < 12; ++i)
                b.Rod(Ring(i),Ring(i+1),.066f,.066f,i%3 == 0 ? Paper : 0xF35C34,6);
        }

        // Fabric dips toward the centre. A double-sided fan uses one accent
        // stripe per side, rather than another copy of the front kiosk canopy.
        static void Sail(ExhibitMesh b, ExhibitDesign design, float h)
        {
            int high = design.variant == 1 ? -1 : 1;
            float z = design.variant == 2 ? .89f : .65f;
            V Corners(int x, int end)
            {
                bool tall = (x == high) == (end == 0);
                return new V(x*1.24f,h + (tall ? .71f : .13f),end == 0 ? .034f : 1.45f);
            }
            V hub = new V(0,h+.19f,z);
            void Fabric(V a, V c, int color)
            {
                b.Tri(a,c,hub,color);
                b.Tri(c,a,hub,color);
                b.Beam(a,c,.045f,.045f,Paper);
            }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                V front = Corners(sign,0), back = Corners(sign,1);
                Fabric(front,back,design.color);
                V other = Corners(-sign,0);
                if (sign < 0) { other = Corners(1,1); front = back; }
                V a = V.Lerp(front,other,.18f), c = V.Lerp(front,other,.82f);
                Fabric(front,a,Paper);
                Fabric(a,c,design.variant == 1 ? 0xF5AC40 : 0xEE7930);
                Fabric(c,other,Paper);
                for (int end = 0; end <= 1; ++end)
                {
                    V pole = Corners(sign,end);
                    V foot = new V(1.05f*sign,h,end == 0 ? .12f : 1.27f);
                    b.Rod(foot,pole,.048f,.037f,design.timber,6);
                    b.Ball(pole,V.one*.084f,Brass,6,3);
                }
            }
        }

        // Two pitched cedar slopes and a continuous copper ridge.
        static void Lodge(ExhibitMesh b, ExhibitDesign design, float h)
        {
            float peak = h + (design.variant == 1 ? 1.14f : .94f);
            V ridge = new V(0,peak,.736f);
            for (int side = -1; side <= 1; side += 2)
            {
                V edge = new V(1.31f*side,h+.047f,.736f);
                V d = ridge-edge;
                var pitch = Quaternion.FromToRotation(V.right, d*side);
                for (int row = 0; row < 4; ++row)
                {
                    float t = (row+.5f)/4;
                    V p = V.Lerp(edge,ridge,t);
                    b.Box(p, new V(d.magnitude*.251f,.094f,1.55f),
                        row%2 == 0 ? design.color : 0x216952, pitch);
                    b.Box(p + d*.121f + V.up*.032f,
                        new V(.055f,.064f,1.58f), 0x135447, pitch);
                }
                for (int end = -1; end <= 1; end += 2)
                {
                    V delta = V.forward*(.788f*end);
                    b.Beam(edge+delta,ridge+delta,.092f,.09f,0xEFBB70);
                    b.Beam(new V(0,h,edge.z)+delta,edge+delta,.117f,.094f,design.timber);
                }
                // A pendant suspended outside the rails.
                V lamp = edge - V.forward*.48f;
                b.Rod(lamp,lamp-V.up*.23f,.018f,.018f,Ink,5);
                b.Rod(lamp-V.up*.39f,lamp-V.up*.23f,.09f,.13f,0xFFDF72,6);
                b.Rod(lamp-V.up*.23f,lamp-V.up*.16f,.153f,.051f,Ink,6);
            }
            b.Box(ridge + V.up*.045f,new V(.161f,.151f,1.75f),0xC27B41);
            b.Beam(new V(0,h,-.052f),new V(0,peak,-.052f),.096f,.096f,design.timber);
        }

        // Faceted barrel-vault, with a contrasting band along the crown.
        static void WaveRoof(ExhibitMesh b, ExhibitDesign design, float h)
        {
            V Point(int i)
            {
                float x = (i - 4)*.25f;
                float rise = design.variant == 2 ? .56f : .77f;
                return new V(x*1.32f,h+.092f+(1-x*x)*rise,.732f);
            }
            for (int i = 0; i < 8; ++i)
            {
                V a = Point(i), c = Point(i+1);
                int shade = i is 0 or 7 ? 0x0F7596 : i is 3 or 4 ? 0x92EAED : design.color;
                b.Box((a+c)*.5f,new V((c-a).magnitude+.018f,.081f,1.52f),shade,
                    Quaternion.FromToRotation(V.right,c-a));
                for (int end = -1; end <= 1; end += 2)
                {
                    V delta = V.forward*(end*.76f);
                    b.Beam(a+delta,c+delta,.067f,.092f,Paper);
                }
            }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                V p = new V(sign*1.045f,h,.732f);
                b.Box(p + V.up*.212f,new V(.11f,.45f,1.41f),Ink);
            }
            Buoy(b, new V(0,h+.36f,-.029f));
            b.Beam(new V(0,h,.028f),new V(0,h+.76f,.028f),.068f,.07f,Ink);
        }
    }
}
