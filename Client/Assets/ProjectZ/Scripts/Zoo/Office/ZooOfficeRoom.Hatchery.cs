using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooOfficeRoom
    {
        // The fixed floor, partitions and wash station belong to the office shell.
        static void BuildHatchery(ZooGuestArt.Builder b)
        {
            NurseryFloor(b);
            NurseryCounter(b);
        }

        // The three machines share one mesh, positioned at their respective floor anchors.
        static Mesh BuildWarmer(ZooGuestArt.Builder b)
        {
            const int Pine = 0x185150, Teal = 0x239687, Mint = 0x80DABE, Ice = 0xBDE8DD;
            const int Brass = 0xF3AE46, Gold = 0xFFD257, Cream = 0xFFF1CC, White = 0xFFFAEC;
            const int Oak = 0xB26334, Straw = 0xE79C42, Wheat = 0xFFCE71, Coral = 0xED6C48;
            const int Glow = 0xFFF7AC, Sky = 0x99DAEA, Shade = 0x4BAA94;
            V P(float x, float y, float z) => new V(x, y, z);
            V Ring(float radius, float y, float angle) => P(radius*Mathf.Cos(angle), y, radius*Mathf.Sin(angle));
            void Plinth(float y, float radius, float height, int color, float taper = 1) =>
                b.Disc(P(0, y, 0), radius, radius, height, color, 24, taper);

            // Piped, stitched mat under the warmer.
            b.Disc(P(0,.002f,0), 2.1f, 1.59f, .03f, Teal, 32);
            b.Disc(P(0,.032f,0), 2.05f, 1.54f, .015f, Mint, 32);
            b.Disc(P(0,.047f,0), 1.88f, 1.38f, .01f, Ice, 32);
            for (int i = 0; i < 32; i++)
            {
                V Stitch(float t) => P(1.96f*Mathf.Cos(t), .051f, 1.46f*Mathf.Sin(t));
                float a = i * Mathf.PI / 16;
                b.Beam(Stitch(a-.05f), Stitch(a+.05f), .038f, .006f, Cream);
            }

            // Round insulated warmer with raised rim, brass trim and front controls.
            Plinth(.059f, 1.09f, 0, Shade);
            Plinth(.06f, .9f, .14f, Pine);
            Plinth(.20f, .94f, .4f, Teal, 1.04f);
            Plinth(.60f, .99f, .06f, Brass);
            Plinth(.66f, 1.03f, .12f, White);
            Plinth(.78f, .91f, .035f, Oak);
            b.Box(P(0,.41f,-.954f), 1.03f, .335f, .15f, White);
            b.Box(P(-.155f,.41f,-1.04f), .54f, .212f, .045f, Pine);
            for (int i = 0; i < 4; i++)
                b.Box(P(-.33f+.117f*i,.41f,-1.07f), .07f, .082f, .018f, Mint);
            b.Orb(P(.305f,.413f,-1.04f), .103f, .103f, .056f, Brass);

            // The removable egg sits in the centre of two alternating braids.
            Plinth(.815f, .77f, .037f, Straw);
            Plinth(.852f, .66f, .022f, Wheat);
            Plinth(.874f, .47f, .016f, Gold);
            for (int i = 0; i < 20; i++)
            {
                float angle = i * Mathf.PI / 10;
                bool raised = (i & 1) == 0;
                float lift = raised ? .045f : -.045f;
                b.Beam(Ring(.73f,.919f+lift,angle), Ring(.73f,.919f-lift,angle+.34f),
                    .17f, .125f, raised ? Oak : Straw);
                b.Beam(Ring(.75f,1.019f-lift,angle), Ring(.75f,1.019f+lift,angle+.34f),
                    .14f, .115f, raised ? Wheat : Straw);
                b.Beam(Ring(.62f,.98f,angle), Ring(.84f,1.085f,angle+.21f),
                    .052f, .044f, Wheat);
            }

            // Cantilever heat lamp. Its low canopy sits slightly behind the
            // bowl so both the lamp and the nest are visible even when zoomed out.
            var basePoint = P(-1.23f,.06f,.26f);
            b.Disc(basePoint, .37f, .37f, .11f, Pine, 12, .91f);
            b.Disc(basePoint+V.up*.11f, .22f, .22f, .28f, Teal, 12, .75f);
            var elbow = P(-1.23f,2.28f,.26f);
            var shoulder = P(-.82f,2.69f,.26f);
            var hook = P(-.34f,2.69f,.34f);
            b.Beam(P(-1.23f,.4f,.26f), elbow, .128f, .128f, Pine);
            b.Beam(elbow, shoulder, .128f, .128f, Pine);
            b.Beam(shoulder, hook, .128f, .128f, Pine);
            b.Orb(elbow, .135f, .135f, .135f, Brass);
            b.Orb(shoulder, .095f, .095f, .095f, Pine);
            b.Disc(hook-V.up*.23f, .146f, .146f, .295f, Brass, 12);
            b.Disc(hook-V.up*.52f, .59f, .59f, .32f, Coral, 16, .4f);
            b.Disc(hook-V.up*.58f, .62f, .62f, .078f, Brass, 16);
            b.Orb(hook-V.up*.56f, .32f, .19f, .32f, Glow);

            // Supplies stand with folded blankets and a capped bottle.
            var stand = P(1.52f,0,.54f);
            b.Box(stand+V.up*.083f, .878f, .167f, .72f, Pine);
            b.Box(stand+V.up*.48f, .93f, .63f, .80f, Teal);
            b.Box(stand+new V(0,.49f,-.413f), .83f, .527f, .044f, Mint);
            b.Box(stand+new V(0,.63f,-.46f), .36f, .063f, .069f, Pine);
            b.Box(stand+V.up*.849f, 1.036f, .125f, .92f, Cream);
            b.Box(stand+new V(-.16f,.98f,0), .57f, .136f, .59f, Sky);
            b.Box(stand+new V(-.16f,1.11f,0), .53f, .125f, .57f, White);
            b.Box(stand+new V(-.16f,1.224f,0), .48f, .105f, .54f, Brass);
            b.Disc(stand+new V(.293f,.91f,.127f), .119f, .119f, .36f, White);
            b.Disc(stand+new V(.293f,1.27f,.127f), .091f, .091f, .092f, Coral);
            return b.Bake("Incubator and woven nest");
        }

        // A flush ceramic floor and two wainscot-height screens keep the
        // clean room distinct while leaving an opening opposite the entrance.
        static void NurseryFloor(ZooGuestArt.Builder b)
        {
            const int Deep = 0x265B56, Teal = 0x4BAA94, Edge = 0x97D3C4;
            const int Cream = 0xFFF1CC, Wood = 0xC78753, Birch = 0xF2C688;
            var zone = OfficeFloor.Hatchery;
            const int columns = 7, rows = 20;
            float width = zone.width / columns, depth = zone.height / rows;
            b.Box(new V(zone.center.x, -.012f, zone.center.y), zone.width, .013f, zone.height, 0x94C5BB);
            for (int row = 0; row < rows; row++)
            for (int col = 0; col < columns; col++)
            {
                float x = zone.xMin + (col+.5f)*width, z = zone.yMin + (row+.5f)*depth;
                int glaze = (row+col)%2 == 0 ? 0xCCEBE3 : 0xC2E5DE;
                b.Box(new V(x, -.004f, z), width-.014f, .008f, depth-.014f, glaze);
            }
            b.Box(new V(zone.center.x, .006f, zone.yMin+.069f), zone.width, .018f, .138f, Teal);
            b.Box(new V(zone.xMax-.075f, .007f, zone.center.y), .15f, .017f, zone.height, Birch);

            void Partition(float from, float to, int bays)
            {
                float x = zone.xMax-.17f, z = (from+to)*.5f, span = to-from;
                b.Box(new V(x, .411f, z), .19f, .78f, span, Edge);
                b.Box(new V(x, .103f, z), .25f, .174f, span, Deep);
                b.Box(new V(x, .76f, z), .226f, .089f, span, Teal);
                b.Box(new V(x, .835f, z), .27f, .075f, span, Wood);
                b.Box(new V(x, .903f, z), .294f, .062f, span, Birch);
                for (int i = 0; i <= bays; i++)
                {
                    float at = from + span*i/bays;
                    b.Box(new V(x, .487f, at), .256f, .94f, .173f, Deep);
                    b.Box(new V(x, .986f, at), .306f, .089f, .238f, Cream);
                    if (i < bays)
                        b.Box(new V(x, .45f, at+span/(2*bays)), .206f, .51f, .056f, Teal);
                }
            }
            Partition(zone.yMin+.14f, -4.65f, 3);
            Partition(-2.15f, zone.yMax-.19f, 8);
        }

        // Wash basin and supply drawers on the back wall. The worktop stays
        // below the window sill and the passage from the door stays empty.
        static void NurseryCounter(ZooGuestArt.Builder b)
        {
            const int Deep = 0x185150, Teal = 0x239687, Mint = 0x80DABE, White = 0xFFFAEC;
            const int Brass = 0xF3AE46, Coral = 0xED6C48, Sky = 0x99DAEA, Cream = 0xFFF1CC;
            V P(float x, float y, float z) => new V(-5.28f+x, y, OfficeFloor.Hatchery.yMax-.67f+z);
            b.Box(P(0,.095f,0), 3.81f, .19f, .77f, Deep);
            b.Box(P(0,.502f,0), 3.91f, .694f, .89f, Teal);
            for (int i = -1; i <= 1; i++)
            {
                b.Box(P(i*1.29f,.51f,-.454f), 1.236f, .59f, .045f, Mint);
                b.Box(P(i*1.29f,.687f,-.503f), .429f, .075f, .086f, Deep);
            }
            b.Box(P(0,.903f,0), 4f, .114f, .962f, Cream);
            b.Box(P(-1.03f,.965f,-.055f), 1.27f, .03f, .65f, Teal);
            b.Box(P(-1.03f,.983f,-.055f), 1.125f, .013f, .555f, Sky);
            b.Beam(P(-1.03f,.96f,.323f), P(-1.03f,1.395f,.323f), .071f, .071f, Deep);
            b.Beam(P(-1.03f,1.36f,.323f), P(-1.03f,1.36f,.008f), .071f, .071f, Deep);
            b.Disc(P(-1.03f,1.266f,.028f), .058f, .058f, .093f, Brass);
            b.Box(P(.03f,1.103f,.128f), .181f, .285f, .17f, White);
            b.Box(P(.03f,1.276f,.128f), .135f, .066f, .114f, Coral);
            b.Box(P(1.1f,1.04f,0), 1.036f, .16f, .596f, White);
            b.Box(P(1.1f,1.192f,.01f), .99f, .146f, .555f, Sky);
            b.Box(P(1.1f,1.329f,0), .908f, .13f, .517f, White);
            b.Box(P(1.1f,1.275f,-.278f), .25f, .254f, .04f, Brass);
        }
    }
}
