using UnityEngine;

namespace ProjectZ.MapEdit
{
    internal sealed partial class ZooLanding
    {
        // Purchases extend the protective arms without moving an occupied berth.
        readonly Mesh[] docks = new Mesh[3];
        readonly Transform[] sections = new Transform[3];

        internal void SetLevel(int port)
        {
            for (int i = 0; i < sections.Length; i++)
                if (sections[i] && sections[i].gameObject.activeSelf != (i < port))
                    sections[i].gameObject.SetActive(i < port);
        }

        sealed partial class Builder
        {
            const float Block = 1.2f, Half = 16.8f, Arm = 18f;
            const int Sand = 0xFAD28F, Pale = 0xFFE4AA, Honey = 0xF4C886, Mortar = 0xA98A54;
            const float Plaza = Shore - 28 * Row, Front = Shore - 43 * Row;

            // Course numbers and joints are relative to the shore, never the section.
            // Each stone contributes only a top quad. The continuous foundation is the grout.
            void Pave(float center, float width, int first, int end)
            {
                float depth = Row * (end - first);
                float left = center - width / 2, right = center + width / 2;
                var axis = new Vector3(center, 0, Shore - Row * (first + end) / 2);
                surfaces.Add(new Bounds(axis - .30f * Vector3.up, new Vector3(width, 1f, depth)));
                Box(axis - .48f * Vector3.up, width, 1.28f, depth, Navy);
                Box(axis - .13f * Vector3.up, width + .012f, .15f, depth + .012f, Teal);
                Box(axis + .101f * Vector3.up, width, .168f, depth, Mortar);
                const float seam = .017f;
                for (int i = first; i < end; i++)
                {
                    float z = Shore - i * Row;
                    float shift = i % 2 == 0 ? 0 : Block * .5f;
                    for (int j = Mathf.FloorToInt((left - shift) / Block); ; j++)
                    {
                        float x = j * Block + shift;
                        if (x >= right - .001f) break;
                        float a = Mathf.Max(left, x) + seam;
                        float b = Mathf.Min(right, x + Block) - seam;
                        if (a >= b) continue;
                        int tint = ((i * 11 + j * 7 + 500) % 13) switch
                        {
                            1 or 6 => Pale,
                            3 or 4 or 10 => Honey,
                            _ => Sand
                        };
                        Face(tint, new Vector3(a, Deck, z - Row + seam), new Vector3(a, Deck, z - seam),
                            new Vector3(b, Deck, z - seam), new Vector3(b, Deck, z - Row + seam));
                    }
                }
            }

            void Cleat(float x, float z)
            {
                var p = new Vector3(x, Deck, z);
                Box(p + Vector3.up * .046f, .50f, .09f, .47f, Navy);
                Box(p + Vector3.up * .24f, .27f, .38f, .27f, Teal);
                Box(p + Vector3.up * .43f, .54f, .10f, .36f, Gold);
            }

            void Waymark(Vector3 center, int direction)
            {
                Disc(center, .50f, Cream);
                Disc(center + Vector3.up * .006f, .44f, direction > 0 ? Teal : Coral);
                Arrow(center + Vector3.up * .023f, direction, Cream);
            }

            void Paw(Vector3 p, float scale, int tint)
            {
                Disc(p - Vector3.forward * (.096f * scale), .18f * scale, tint);
                for (int i = -1; i <= 1; ++i)
                    Disc(p + new Vector3(.2f * i, 0, .19f - .09f * Mathf.Abs(i)) * scale, .083f * scale, tint);
            }

            public void Terminal()
            {
                Pave(0, 4 * Block, 0, 28);
                Pave(0, 2 * Half, 28, 43);
                // A full-width sloping threshold meets the entrance road on the island.
                Face(Sand, new Vector3(-2.4f, Deck, Shore), new Vector3(-2.13f, .05f, -22.12f),
                    new Vector3(2.13f, .05f, -22.12f), new Vector3(2.4f, Deck, Shore));
                foreach (int side in new[] { -1, 1 })
                {
                    int tint = side < 0 ? Coral : Teal;
                    float x = 2.26f * side, length = Shore - Plaza;
                    Box(new Vector3(x, Deck + .027f, Shore - length/2), .28f, .08f, length, Cream);
                    Box(new Vector3(2.055f * side, Deck + .009f, Shore - length/2), .095f, .015f, length, tint);
                    Box(new Vector3(2.41f * side, .014f, Shore - length/2), .04f, .14f, length, Cream);
                    var posts = new Vector3[7];
                    for (int i=0; i<posts.Length; i++)
                        posts[i] = new Vector3(x, Deck + .065f, Shore - .2f - (length-.4f) * i/6);
                    Railing(posts);
                    for (int i=0; i<3; i++)
                        Waymark(new Vector3(side * LaneX, Deck + .012f, -25.1f - i * 6.4f), side);
                    Box(new Vector3(side * 9.6f, Deck + .015f, Plaza - .12f), 14.4f, .07f, .24f, Cream);
                    Railing(new Vector3(2.75f*side, Deck, Plaza - .18f), new Vector3(6.3f*side, Deck, Plaza - .18f),
                        new Vector3(9.6f*side, Deck, Plaza - .18f));
                    Apron(side < 0 ? PassengerX : CargoX, side < 0);
                }

                // Guard the water between the two berths. Only the marked ramps open for boarding.
                Box(new Vector3(0, Deck+.022f, Front+.14f), 4.8f, .055f, .28f, Cream);
                Railing(new Vector3(-2.24f, Deck, Front+.14f), new Vector3(0, Deck, Front+.14f),
                    new Vector3(2.24f, Deck, Front+.14f));
                Railing(new Vector3(-.88f, Deck, -45.47f), new Vector3(-.75f, Deck, -43.34f),
                    new Vector3(-.5f, Deck, -41.16f));
                TicketLane();
            }

            void TicketLane()
            {
                Disc(Counter, .57f, Cream);
                Disc(Counter + Vector3.up * .004f, .49f, Teal);
                Paw(Counter + Vector3.up * .008f, 1, Cream);
                Arrow(new Vector3(-.42f, Deck + .021f, -46.14f), 1, Teal);
                // Two waiting rows are parallel to the seawall, north of the arriving guests.
                for (int i=0; i<10; i++)
                {
                    var p = Queue + new Vector3(QueueStep * i, .012f, 0);
                    Box(p - .48f * Vector3.forward, .60f, .014f, .112f, Coral);
                    Box(p + (QueueDepth + .48f) * Vector3.forward, .60f, .014f, .112f, Coral);
                }
                BoardingSign(Queue + new Vector3(-.66f, 0, 1.39f));
            }

            void Apron(float x, bool passengers)
            {
                int tint = passengers ? Teal : Coral;
                Pave(x, 11 * Block, 43, 48);
                foreach (int side in new[] { -1, 1 })
                {
                    float edge = x + side * 6.44f;
                    Box(new Vector3(edge, Deck+.015f, (Front + DockZ)/2), .29f, .06f, Front - DockZ, Cream);
                    Railing(new Vector3(edge, Deck, Front - .2f), new Vector3(edge, Deck, DockZ + .4f));
                    // Continuous colour band, paired cleats and dark rubber fenders bracket each berth.
                    float band = x + side * 3.66f;
                    Box(new Vector3(band, Deck+.018f, DockZ+.145f), 5.32f, .045f, .29f, tint);
                    Box(new Vector3(band, .026f, DockZ-.022f), 5.32f, .18f, .055f, tint);
                    Cleat(x + side*5.69f, DockZ+.46f);
                    Cleat(x + side*1.28f, DockZ+.46f);
                    for (int i=0;i<3;i++)
                    {
                        float offset = x + side * (1.31f + 2.14f*i);
                        Box(new Vector3(offset,-.347f,DockZ-.079f),.34f,1.06f,.16f,Navy);
                        Box(new Vector3(offset,-.137f,DockZ-.166f),.345f,.13f,.022f,Cream);
                    }
                    Box(new Vector3(x + side * .895f, Deck + .011f, DockZ+1.26f), .12f, .019f, 2.52f, tint);
                }
                var symbol = new Vector3(x, Deck+.012f, DockZ+1.86f);
                if (passengers) Waymark(symbol,1);
                else
                {
                    Disc(symbol, .72f, Cream);
                    Disc(symbol + Vector3.up*.004f, .635f, tint);
                    Paw(symbol + Vector3.up*.01f, 1.4f, Cream);
                }
            }

            void Beacon(float x, float z, int color)
            {
                Box(new Vector3(x,.36f,z),1.31f,.29f,1.31f,Navy);
                Box(new Vector3(x,1.23f,z),.81f,1.48f,.81f,Cream);
                Box(new Vector3(x,1.45f,z),.83f,.55f,.83f,color);
                Box(new Vector3(x,2,z),1.02f,.17f,1.02f,Navy);
                Box(new Vector3(x,2.36f,z),.59f,.59f,.59f,Gold);
                Box(new Vector3(x,2.69f,z),.85f,.14f,.85f,color);
                Box(new Vector3(x,2.85f,z),.50f,.19f,.50f,color);
            }

            void Shelter(float center, float z, int stripe)
            {
                for (int i=-1; i<=1; i+=2)
                    Box(new Vector3(center + 2.14f*i,1.56f,z),.17f,2.8f,.17f,Navy);
                for (int i=-4; i<=4; i++)
                {
                    float x = center+.56f*i;
                    Beam(new Vector3(x,3.08f,z+.56f),new Vector3(x,2.68f,z-1.96f),.56f,.14f,i%2==0 ? stripe : Cream);
                    Box(new Vector3(x,2.55f,z-1.96f),.56f,.27f,.12f,i%2==0 ? stripe : Cream);
                }
            }

            void Hoist()
            {
                var foot = new Vector3(13.86f, Deck, -48.60f);
                Box(foot + .12f * Vector3.up, 1.24f, .24f, 1.19f, Navy);
                Box(foot + 2.05f * Vector3.up, .47f, 3.95f, .47f, Gold);
                Beam(foot + 2.1f * Vector3.up, foot + new Vector3(-1.87f,3.76f,0), .22f,.22f, Coral);
                Box(foot + new Vector3(-1.06f,3.95f,0), 4.22f, .39f, .46f, Gold);
                Box(foot + new Vector3(.75f,3.83f,0), .76f, .79f, .69f, Navy);
                Box(foot + new Vector3(-2.89f,2.93f,0), .083f, 1.86f, .083f, Navy);
                Box(foot + new Vector3(-2.89f,1.89f,0), .38f, .39f, .36f, Coral);
                Box(foot + new Vector3(-2.89f,1.63f,0), .13f, .16f, .15f, Navy);
            }

            public void Marina(int level)
            {
                int first = level == 1 ? 28 : level == 2 ? 53 : 62;
                int end = level == 1 ? 53 : level == 2 ? 62 : 71;
                float startZ = Shore - first * Row, endZ = Shore - end * Row;
                foreach (int side in new[] { -1, 1 })
                {
                    float x = side * Arm;
                    Pave(x, 2 * Block, first, end);
                    float edge = x + side * 1.04f;
                    Box(new Vector3(edge, Deck+.055f, (startZ+endZ)/2), .31f, .13f, startZ-endZ, Cream);
                    Box(new Vector3(x - side*1.09f, Deck+.01f, endZ + 2.79f), .14f, .023f, 5.58f, Gold);
                    if(level == 1)
                    {
                        Railing(new Vector3(edge, Deck+.12f, startZ-.35f),new Vector3(edge, Deck+.12f,startZ-4.1f),
                            new Vector3(edge, Deck+.12f,startZ-8), new Vector3(edge, Deck+.12f,startZ-12),
                            new Vector3(edge, Deck+.12f,endZ+.4f));
                        Cleat(x,-48.4f);
                        Cleat(x,endZ+.8f);
                    }
                    else
                    {
                        Railing(new Vector3(edge, Deck+.12f, startZ-.22f),new Vector3(edge, Deck+.12f,(startZ+endZ)/2),
                            new Vector3(edge, Deck+.12f,endZ+.4f));
                        if (level == 3) Beacon(x,endZ+1.0f,side < 0 ? Coral : Teal);
                        else Cleat(x,endZ+.8f);
                    }
                }
                if (level == 2)
                {
                    Shelter(-6.77f,-43.35f,Teal);
                    Hoist();
                }
                if (level == 3) Shelter(6.96f,-42.37f,Coral);
            }
        }
    }
}
