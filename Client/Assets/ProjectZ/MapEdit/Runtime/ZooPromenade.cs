using UnityEngine;
using ProjectZ.MapAuthoring;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // Same sand and limestone as the main walk. The outline runs below both
    // kinds of paving so no line cuts across the entrance or a player-built spur.
    internal static class ZooPromenade
    {
        const int Sand = 0xEDBD7B, Limestone = 0xFFF0B9, Edge = 0xA98A54;
        const int Jade = 0x17665C, Ink = 0x234748, Gold = 0xF4B845;

        internal static void Pave(ExhibitMesh b, ZooPen pen, int level)
        {
            var loop = pen.Circuit;
            b.Frame(V.zero, Quaternion.identity);
            var points = loop.Points;
            for (int i = 0; i < points.Length; i++)
            {
                int j = (i+1)%points.Length;
                var a = points[i];
                var c = points[j];
                var n = loop.Normal(i);
                var m = loop.Normal(j);
                void Strip(float width, float height, int color)
                {
                    var y = V.up*height;
                    b.Quad(a+n*width+y,a-n*width+y,c-m*width+y,c+m*width+y,color);
                }
                Strip(ZooCircuit.HalfWidth,.021f,Edge);
                Strip(ZooCircuit.HalfWidth-.055f,.032f,Limestone);
                Strip(ZooCircuit.HalfWidth-.136f,.053f,Sand);
            }
            for (int stop = 0; stop < loop.Stops.Length; ++stop)
            {
                int i = loop.Stops[stop];
                var bay = loop.Bays[i/ZooCircuit.Samples];
                // The slanted approach to the forest can leave a sliver of lawn
                // at a chamfered corner. Carry the paving under every threshold.
                b.Frame(V.zero, Quaternion.identity);
                var near = bay.Centre + bay.normal*.89f;
                var far = points[i];
                var apron = bay.Centre + bay.normal*1.47f;
                var axis = V.Cross(V.up,bay.normal);
                void Threshold(float w, float y, int tint)
                {
                    var lift = V.up*y;
                    b.Quad(near+lift-axis*w,apron+lift-axis*w,apron+lift+axis*w,near+lift+axis*w,tint);
                    var side = V.Cross(V.up,(far-apron).normalized) * w;
                    b.Quad(apron+lift-side,far+lift-side,far+lift+side,apron+lift+side,tint);
                    var hub = apron+lift;
                    var previous = hub+V.right*w;
                    for (int k = 1; k <= 20; k++)
                    {
                        float angle = k*Mathf.PI/10;
                        var next = hub+new V(Mathf.Cos(angle),0,Mathf.Sin(angle))*w;
                        b.Tri(hub,next,previous,tint);
                        previous = next;
                    }
                }
                Threshold(.783f,.024f,Edge);
                Threshold(.73f,.034f,Limestone);
                Threshold(.66f,.048f,Sand);
                if (level < 2 || Mathf.Abs(bay.normal.x) < .9f) continue;
                var n = loop.Normal(i);
                b.Frame(loop.Points[i],Quaternion.LookRotation(n));
                Seat(b,pen.Region.environment,bay.normal.x > 0);
                if (level >= 3) Shade(b,ZooExhibitEntry.Accent(pen.Region.environment));
            }
        }

        // A seat recessed outside the passing lane faces each side window.
        static void Seat(ExhibitMesh b, HabitatEnvironment environment, bool right)
        {
            int flower = environment switch
            {
                HabitatEnvironment.Forest => 0xD689FA,
                HabitatEnvironment.Waterside => 0xFF859C,
                _ => 0xFF8641
            };
            var pad = new V(0, .012f, .87f);
            b.Box(pad,new V(2.10f,.045f,.57f),Edge);
            b.Box(pad+V.up*.021f,new V(2.04f,.052f,.51f),Limestone);
            b.Box(new V(0,.029f,.81f),new V(1.82f,.041f,.49f),Sand);
            foreach (int sign in new[] { -1, 1 })
            {
                var p = new V(sign*.527f,.037f,1.054f);
                b.Box(p+new V(0,.146f,.04f),new V(.098f,.32f,.32f),Ink);
                b.Box(p+new V(0,.346f,.19f),new V(.086f,.69f,.081f),Jade);
                b.Box(p+new V(0,.67f,.19f),new V(.10f,.033f,.10f),Gold);
                var soil = new V(sign*.99f,.05f,1.18f);
                b.Ball(soil,new V(.338f,.39f,.31f),0x238859,7,4);
                b.Ball(soil+V.right*(sign*.215f)+V.up*.05f,new V(.26f,.32f,.24f),0x83BF45,6,4);
                ZooExhibitLandscape.Bloom(b,soil+new V(.028f,.368f,-.044f),.149f,flower);
            }
            for (int i = 0; i < 3; i++)
                b.Box(new V(0,.344f,.952f+.095f*i),new V(1.47f,.065f,.087f),i == 1 ? 0xD49351 : 0xE4A565);
            for (int i = 0; i < 2; i++)
                b.Box(new V(0,.526f+.117f*i,1.19f),new V(1.47f,.098f,.063f),i==0 ? 0xBC7140 : 0xD48A4B);
            // Small park lanterns are offset so they never sit in the viewing axis.
            if (!right) return;
            var foot = new V(1.37f,0,1.08f);
            void Post(float y,float h,float bottom,float top,int color) =>
                b.Rod(foot+V.up*y,foot+V.up*(y+h),bottom,top,color,6);
            Post(0,.22f,.13f,.097f,Ink);
            Post(.22f,.94f,.063f,.052f,Jade);
            Post(1.16f,.084f,.087f,.174f,Gold);
            Post(1.244f,.252f,.154f,.193f,0xFFF0A5);
            Post(1.496f,.187f,.235f,.056f,Ink);
            Post(1.683f,.069f,.054f,.036f,Gold);
        }

        // The outer bench posts carry a curved fabric hood. Keep the supports
        // behind the seat and the leading edge clear of the walking lanes.
        static void Shade(ExhibitMesh b, int accent)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                var foot = new V(.724f*s,.025f,1.294f);
                var top = foot + V.up*1.577f;
                b.Rod(foot,top,.053f,.045f,Ink);
                b.Rod(top-V.up*.226f,top-V.up*.175f,.064f,.063f,Gold);
                b.Beam(top-V.up*.28f,top+V.back*.348f,.059f,.059f,Jade);
                b.Beam(top+V.forward*.052f,top+V.back*.598f,.058f,.065f,Ink);
            }
            b.Box(new V(0,1.596f,1.312f),new V(1.76f,.074f,.076f),Jade);
            const float stripe = .218f;
            for (int i = -4; i <= 4; ++i)
            {
                int cloth = i % 2 == 0 ? accent : Limestone;
                var back = new V(i*stripe,1.635f,1.387f);
                var ridge = back + new V(0,.079f,-.285f);
                var front = back + new V(0,-.039f,-.785f);
                void Cover(V a, V c)
                {
                    b.Box((a+c)*.5f,new V(stripe,.047f,(c-a).magnitude+.008f),cloth,
                        Quaternion.LookRotation(a-c));
                }
                Cover(back,ridge);
                Cover(ridge,front);
                b.Box(front-V.up*.053f,new V(stripe,.119f,.038f),cloth);
                b.Ball(front-V.up*.106f,new V(stripe*.50f,.057f,.021f),cloth,8,4);
            }
        }

        // The starter observation pads share the deck threshold and floor
        // height so an upgrade never displaces a family already watching.
        internal static void StoneLanding(ExhibitMesh b, bool gate)
        {
            float width = gate ? 2.26f : 1.91f;
            float depth = gate ? 1.19f : 1.5f;
            float mid = (depth+.12f)*.5f;
            b.Box(new V(0,.039f,mid),new V(width,.078f,depth-.12f),0xB89D73);
            float slab = (width-.055f)/3;
            for (int i = -1; i <= 1; ++i)
                b.Box(new V(i*slab,.083f,mid),new V(slab-.015f,.012f,depth-.17f),
                    i == 0 ? 0xE8CF9C : 0xDFC699);
        }

        // Small timber platforms project from the inside edge of the path.
        // A low profile keeps the rear viewing position open to the main camera.
        internal static void Lookout(ExhibitMesh b, bool rear)
        {
            float width = rear ? 2.37f : 2.18f;
            float Half(float z) => width*.5f - Mathf.Max(0,z-1.05f)*.64f;
            void Board(float z, float end, float y, float inset, int color)
            {
                float w = Half(z) - inset, h = Half(end) - inset;
                b.Quad(new V(-w,y,z),new V(-h,y,end),new V(h,y,end),new V(w,y,z),color);
            }
            Board(.08f,1.05f,.076f,0,Ink);
            Board(1.05f,1.67f,.076f,0,Ink);
            for (int j = 0; j < 9; ++j)
            {
                float z = .167f + j*.16f;
                Board(z+j*.003f, z+.148f+j*.003f, .086f, .057f,
                    j%3 == 1 ? 0xE4AE6E : j%3 == 2 ? 0xD09459 : 0xDB9E5C);
            }
            Board(1.622f,1.67f,.089f,0,Jade);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var foot = new V(sign*(width*.5f-.09f),.056f,.81f);
                b.Rod(foot,foot+V.up*.108f,.116f,.112f,Jade);
                b.Rod(foot+V.up*.106f,foot+V.up*.445f,.083f,.073f,Ink);
                b.Rod(foot+V.up*.432f,foot+V.up*.51f,.098f,.087f,Gold);
                b.Rod(foot+V.up*.51f,foot+V.up*.546f,.089f,.056f,Limestone);
                b.Box(foot+new V(0,.335f,-.308f),new V(.075f,.085f,.61f),Jade);
            }
        }
    }
}
