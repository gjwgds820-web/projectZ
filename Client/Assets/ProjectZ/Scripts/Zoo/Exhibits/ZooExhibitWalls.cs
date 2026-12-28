using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // Each authored boundary bay is 2.6 m wide. +Z is the public side of a bay.
    internal sealed class ZooExhibitWalls
    {
        const int Jade = 0x17665C, Dark = 0x234748, Ivory = 0xFFEFC6, Brass = 0xFFBA46;
        readonly ExhibitMesh b, glass;
        readonly HashSet<Vector3Int> posts = new();
        readonly HabitatEnvironment theme;
        readonly ExhibitDesign design;
        readonly V deck;
        readonly int level, stone, face, ledge, leaf, tip, accent;
        readonly bool reinforced, epic;
        readonly float top;

        internal ZooExhibitWalls(ExhibitMesh b, ExhibitMesh glass, ZooPen pen,
            int level, bool reinforced, bool epic, ExhibitDesign design)
        {
            this.b = b;
            this.glass = glass;
            theme = pen.Region.environment;
            deck = pen.Gate.localPosition + pen.Gate.localRotation * V.back * .76f;
            this.level = level;
            this.reinforced = reinforced;
            this.epic = epic;
            this.design = design;
            top = reinforced ? 1.65f : level == 1 ? 1.06f : 1.24f;
            (stone,face,ledge,leaf,tip,accent) = theme switch
            {
                HabitatEnvironment.Forest => (0x656B5B,0x848972,0xA5AA8B,0x20794D,0x8BC647,0x9ED348),
                HabitatEnvironment.Waterside => (0x546681,0x7D91A3,0xABBFCA,0x1A927F,0x71CD92,0x32DADD),
                _ => (0xB47448,0xD99960,0xF4BE7F,0x689435,0xB2CB46,0xFFC044)
            };
        }

        internal void Edge(ZooCircuit.Bay bay, int seed, bool staffGate)
        {
            if (!staffGate && !bay.gate && !bay.lookout && bay.normal.z > .5f)
            {
                Escarpment(seed);
                return;
            }

            Post(1.3f, bay.start);
            Post(-1.3f, bay.end);
            if (staffGate)
            {
                KeeperEntry();
                return;
            }
            if (level == 1)
            {
                StarterWall(bay.gate || bay.lookout);
                if (bay.gate)
                {
                    ZooExhibitEntry.Verge(b,theme);
                    ZooExhibitEntry.FeedStand(b,theme,level);
                }
                if (bay.gate || bay.lookout) ZooPromenade.StoneLanding(b,bay.gate);
                if (bay.gate && epic) Crest();
                return;
            }

            if (bay.gate)
            {
                ZooExhibitEntry.Build(b, glass, theme, level, top, design);
                if (epic) Crest();
                return;
            }

            // The first upgrade lowers the sill and opens the full bay to the view.
            b.Box(new V(0,.1f,0),new V(2.36f,.2f,.24f),stone);
            for (int i = -1; i <= 1; i++)
                b.Box(new V(.77f*i,.105f,0),new V(.754f,.17f,.258f),i == 0 ? face : ledge);
            bool side = !bay.lookout && Mathf.Abs(bay.normal.z) < .5f;
            b.Box(new V(0,.228f,0),new V(2.36f,.065f,.288f),side ? ledge : Ivory);
            Window(side);
            if (!side)
            {
                b.Box(new V(0,top,0),new V(2.39f,.065f,.101f),design.timber);
                b.Box(new V(0,top+.039f,0),new V(2.39f,.028f,.121f),epic || level >= 3 ? Brass : 0xE5CF9C);
            }
            if (bay.lookout)
            {
                bool rear = bay.normal.z > .5f;
                ZooPromenade.Lookout(b, rear);
                if (rear) ZooExhibitLookout.Build(b, theme, design, level);
                else if (level >= 3) ZooExhibitLookout.Details(b, theme, design);
            }
            else if (side)
            {
                Scrub(new V(.29f,0,.38f),.56f);
                Scrub(new V(-.45f,0,.41f),.37f);
                if (level >= 3) Broadleaf(new V(-.12f,0,.47f), .9f);
            }
            // The forest trail terminates in an inside corner. Leave enough room
            // for the extended deck, bench and sign at the neighbouring window.
            else if (bay.normal.x < 0 && (bay.Centre+bay.normal*.35f-deck).sqrMagnitude > 2.2f*2.2f)
                Border(seed);
        }

        // Split sliding doors run in front of the fixed side panels. Leave a
        // real opening so the keeper never walks through a wall or glass.
        void KeeperEntry()
        {
            for (int sign=-1; sign<=1; sign+=2)
            {
                float x = sign * .855f;
                b.Box(new V(x,.14f,0),new V(.59f,.28f,.21f),face);
                b.Box(new V(x,(top+.28f)/2,0),new V(.60f,top-.28f,.092f),design.timber);
                b.Box(new V(x,top,0),new V(.63f,.07f,.14f),Ivory);
                b.Box(new V(sign*.57f,.895f,0),new V(.132f,1.79f,.155f),Dark);
                b.Box(new V(sign*.57f,1.71f,0),new V(.155f,.09f,.19f),Brass);
            }
            b.Box(new V(0,1.84f,.08f),new V(1.77f,.145f,.425f),Jade);
            b.Box(new V(0,1.926f,.08f),new V(1.82f,.05f,.45f),Ivory);
            // Amber service stripes on the lintel and a matching sill.
            for (int i=-1; i<=1; i++)
                b.Box(new V(i*.176f,1.84f,.302f),new V(.105f,.122f,.021f),Brass,Quaternion.Euler(0,0,-22));
            b.Box(new V(0,.024f,.03f),new V(1.04f,.048f,1.15f),Dark);
            b.Box(new V(0,.052f,.50f),new V(.97f,.012f,.071f),Brass);
            b.Box(new V(0,.024f,.87f),new V(1.04f,.05f,.55f),ledge);
        }

        internal static void SlidingPanel(ExhibitMesh leaf)
        {
            leaf.Box(new V(0,.43f,0),new V(.51f,.78f,.085f),Jade);
            for (int sign=-1; sign<=1; sign+=2)
                leaf.Box(new V(sign*.226f,.89f,0),new V(.054f,1.68f,.084f),Dark);
            for (int i=-1; i<=1; ++i)
                leaf.Box(new V(i*.119f,1.23f,0),new V(.029f,.87f,.042f),Dark);
            leaf.Box(new V(0,1.69f,0),new V(.508f,.075f,.092f),Jade);
            leaf.Box(new V(0,.808f,0),new V(.508f,.054f,.105f),Brass);
            leaf.Box(new V(0,.457f,.055f),new V(.318f,.435f,.023f),Ivory);
            leaf.Box(new V(0,.455f,.073f),new V(.244f,.365f,.022f),Jade);
        }

        // The four active viewing bays have low sills from day one. Elsewhere a
        // solid plinth and short split lights give way to panoramic glass later.
        void StarterWall(bool viewing)
        {
            bool lagoon = theme == HabitatEnvironment.Waterside;
            float sill = lagoon ? .22f : viewing ? .28f : .42f;
            b.Box(new V(0,sill*.5f,0),new V(2.39f,sill,.27f),face);
            b.Box(new V(0,sill,0),new V(2.4f,.064f,.325f),ledge);
            if (theme == HabitatEnvironment.Forest)
                b.Rod(new V(-1.2f,top,0),new V(1.2f,top,0),.078f,.074f,design.timber,6);
            else b.Box(new V(0,top,0),new V(2.4f,.085f,.117f),design.timber);
            if (!viewing && !lagoon)
                b.Box(new V(0,(top+sill)*.5f,0),new V(.075f,top-sill,.081f),design.timber);
            if (reinforced)
                b.Box(new V(0,top-.102f,0),new V(2.4f,.035f,.097f),Dark);
            glass.Quad(new V(-1.19f,sill,0),new V(1.19f,sill,0),
                new V(1.19f,top,0),new V(-1.19f,top,0),lagoon ? 0x63D7F6 : 0xA8D6CF);
        }

        void Window(bool side)
        {
            int tint = theme == HabitatEnvironment.Waterside ? 0x54E7FF : 0x9AE6E5;
            void Pane(V a, V c)
            {
                void Rail(float y, float h, float width, int color)
                {
                    var q = Quaternion.LookRotation(V.Cross(c-a, V.up));
                    b.Box((a+c)*.5f + V.up*y,new V((c-a).magnitude+.006f,h,width),color,q);
                }
                glass.Quad(a+V.up*.26f,c+V.up*.26f,c+V.up*top,a+V.up*top,tint);
                Rail(.275f,.044f,.09f,Jade);
                if (reinforced) Rail(top-.102f,.035f,.09f,Dark);
                if (!side) return;
                Rail(.213f,.094f,.18f,face);
                Rail(top,.075f,.114f,design.timber);
                Rail(top+.04f,.024f,.071f,epic ? Brass : 0x72BDAD);
            }
            var end = V.right*1.19f;
            if (side)
            {
                // Faceted bay windows keep a visible thickness even at the fixed camera's
                // glancing angle. A recessed stone base ties the bay to the straight sill.
                var peak = V.forward*.245f;
                b.Box(new V(0,.09f,.13f),new V(1.46f,.18f,.197f),stone);
                Pane(-end,peak);
                Pane(peak,end);
                b.Box(new V(0,top,.245f),new V(.068f,.113f,.14f),Brass);
            }
            else Pane(-end,end);
            if (reinforced)
                for (int i = -1; i <= 1; i += 2)
                    b.Box(new V(i*1.08f,top-.076f,0),new V(.093f,.18f,.115f),Brass);
        }

        void Border(int seed)
        {
            int bloom = theme switch
            {
                HabitatEnvironment.Forest => 0xD989F9,
                HabitatEnvironment.Waterside => 0xFF7592,
                _ => 0xFF7743
            };
            b.Box(new V(0,.073f,.32f),new V(1.81f,.14f,.43f),stone);
            b.Box(new V(0,.149f,.329f),new V(1.87f,.055f,.45f),ledge);
            for (int i = -2; i <= 2; ++i)
            {
                float size = .24f + (seed+i)%3*.038f;
                var p = new V(i*.338f,.195f,(i%2==0 ? .32f : .38f));
                b.Ball(p,new V(.334f,size*.67f,.244f),i%2==0 ? leaf : tip,7,4);
                ZooExhibitLandscape.Bloom(b,p+new V(-.068f,size*.63f,.035f),.123f,i%2==0 ? bloom : Ivory);
                if (i%2 == 0) ZooExhibitLandscape.Bloom(b,p+new V(.116f,.112f,.093f),.084f,accent);
            }
        }

        void Post(float x, V corner)
        {
            // A shared corner occurs in two local coordinate frames.
            if (!posts.Add(Vector3Int.RoundToInt(corner*100))) return;
            void Segment(float y, float h, float low, float high, int color)
                => b.Rod(new V(x,y,0), new V(x,y+h,0),low,high,color);
            float r = reinforced ? .171f : .14f;
            if (level == 1)
            {
                Segment(0,.32f,.199f,.19f,stone);
                Segment(.32f,top-.29f,r,r,design.timber);
                Segment(top+.03f,.035f,r+.012f,r,ledge);
                return;
            }
            Segment(0,.26f,.218f,.206f,face);
            Segment(.26f,.085f,.22f,.20f,Ivory);
            Segment(.345f,top-.345f,r+.015f,r,design.timber);
            Segment(top-.11f,.05f,r+.009f,r+.009f,epic ? Brass : accent);
            Segment(top,.083f,r+.045f,r+.045f,design.timber);
            Segment(top+.083f,.08f,r+.045f,r-.008f,epic || level >= 3 ? Brass : Ivory);
            if (level >= 3 || epic)
            {
                Segment(top+.163f,.069f,.10f,.085f,epic ? 0xFFEB79 : accent);
                Segment(top+.232f,.039f,.116f,.075f,Dark);
            }
        }

        // Enamel medallion on the public rail, with a raised four-point star.
        void Crest()
        {
            var tilt = Quaternion.Euler(-38,0,0);
            var n = tilt * V.forward;
            var p = new V(0,top,.04f) + n*.125f;
            b.Rod(p-n*.145f,p,.244f,.217f,Brass,8);
            b.Rod(p,p+n*.018f,.192f,.179f,Jade,8);
            for (int i = 0; i < 4; i++)
            {
                var d = tilt * Quaternion.AngleAxis(i*90,V.forward);
                var o = p+n*.022f;
                b.Quad(o,d*new V(.052f,-.052f,0)+o,d*V.right*.144f+o,d*new V(.052f,.052f,0)+o,0xFFF38D);
            }
        }

        void Escarpment(int seed)
        {
            // Keeps the inner toe near the authored boundary, with the taller slabs receding
            // away from the animals. Neighbouring slabs overlap at both convex and concave joins.
            bool woods = theme == HabitatEnvironment.Forest;
            float h = (woods ? 1.44f : 1.02f) + seed%11*.079f;
            if (level == 1) h = 1.02f + (h - 1.02f)*.38f;
            if (reinforced) h += .38f;
            float split = (seed%7-3)*.148f;
            float left = -.72f+split*.5f, right = .72f+split*.5f;
            float other = Mathf.Max(1,h*(.58f+seed%6*.106f));
            Rock(left,.96f+split*.5f,.42f,h,seed);
            Rock(right,.96f-split*.5f,.39f,other,seed+11);
            if (level == 1) return;
            if (seed%3 != 0) Rock(split,.60f,.12f,h*.5f,seed+23);
            Scrub(new V(split+(seed%3==0 ? 0 : .38f),0,-.084f),.38f+seed%4*.07f);
            if ((level >= 3 || woods) && seed%4 != 2)
            {
                bool onRight = seed%2 == 0;
                float y = onRight ? other : h;
                float x = onRight ? right : left;
                var crown = new V(x,y-.09f,.42f);
                Broadleaf(crown, .56f+seed%5*.128f);
                if (seed%3 != 1) Scrub(crown-V.up*.08f, .37f+seed%3*.06f);
                if (woods)
                {
                    for (int i = 0; i < 2; ++i)
                    {
                        var p = new V(x-.14f+i*.3f,y-.06f,.172f);
                        for (int j = 0; j < 4+(seed+i*3)%5; ++j)
                        {
                            var end = p + new V(.061f*Mathf.Sin(j+i),-.124f,j<3 ? -.131f : -.009f);
                            b.Beam(p,end,.033f,.031f,leaf);
                            var d = new V(j%2==0 ? -.12f : .12f,-.139f,-.055f);
                            b.Ball(end+d*.46f,new V(.092f,.158f,.077f),j%3==1 ? tip : leaf,
                                5,3,Quaternion.FromToRotation(V.down,d));
                            p = end;
                        }
                    }
                }
            }
        }

        // Two bevels and an inclined crown make each outcrop read as one cut rock.
        void Rock(float x, float w, float z, float h, int seed)
        {
            var origin = new V(x,-.04f,z);
            var shift = new V((seed%9-4)*.038f,0,.046f);
            float depth = z > .2f ? .613f : .38f;
            float slope = (seed%5-2)*.119f;
            float bevel = .54f+seed%6*.052f;
            bool band = level >= 2 && theme == HabitatEnvironment.Grassland && seed%3 == 0 && z > .2f;
            int cap = theme == HabitatEnvironment.Forest && seed%3 != 0 ? 0x799946 : ledge;
            V Edge(int i)
            {
                float a = (i%7 + seed%11*.094f)*Mathf.PI*2/7;
                return new V(Mathf.Cos(a)*w,0,Mathf.Sin(a)*depth);
            }
            var centre = origin+shift+V.up*h;
            V Shoulder(V d) => origin + shift*.7f + d*.94f + V.up*(h*.77f+d.x*slope);
            V Rim(V d) => centre+d*bevel+V.up*(d.x*slope);
            V Band(V d, float t) => V.Lerp(origin+d, Shoulder(d), t+d.z*.117f);
            var a = Edge(0);
            for (int i = 1; i <= 7; i++)
            {
                var d = Edge(i);
                int color = (i+seed)%4==0 ? stone : face;
                if (band)
                {
                    b.Quad(origin+a,Band(a,.54f),Band(d,.54f),origin+d,color);
                    b.Quad(Band(a,.54f),Band(a,.68f),Band(d,.68f),Band(d,.54f),ledge);
                    b.Quad(Band(a,.68f),Shoulder(a),Shoulder(d),Band(d,.68f),color);
                }
                else b.Quad(origin+a,Shoulder(a),Shoulder(d),origin+d,color);
                b.Quad(Shoulder(a),Rim(a),Rim(d),Shoulder(d),(i+seed)%3==0 ? face : ledge);
                b.Tri(centre,Rim(d),Rim(a),cap);
                a = d;
            }
        }

        void Scrub(V p,float scale)
        {
            b.Ball(p+V.up*scale*.42f,new V(1,.78f,.78f)*scale,leaf,7,4);
            b.Ball(p+new V(-.65f,.63f,.12f)*scale,new V(.64f,.7f,.61f)*scale,tip,6,3);
        }

        void Broadleaf(V p,float scale)
        {
            for (int i = 0; i < 9; i++)
            {
                var q = Quaternion.AngleAxis(i*137,V.up);
                var reach = q*V.forward*scale;
                var peak = p + reach*(.29f+i%3*.12f)+ V.up*((.94f-i%3*.27f)*scale);
                var bend = V.up*scale*.139f;
                var mid = (peak+p)*.5f+bend;
                var w = q*V.right*(.128f*scale);
                b.Quad(p,mid-w,peak,mid+bend*.27f,leaf);
                b.Quad(p,mid+bend*.27f,peak,mid+w,tip);
            }
        }
    }
}
