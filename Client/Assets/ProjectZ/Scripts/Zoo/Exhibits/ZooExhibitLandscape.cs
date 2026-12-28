using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    /// <summary>Static planting and enrichment, in movable habitat space. The original props
    /// remain the obstruction proxies so earlier saves keep all of their valid positions.</summary>
    internal static class ZooExhibitLandscape
    {
        const int Clover = 0x8eba39, Leaf = 0x539839, Lime = 0xb6d64a, Jade = 0x268767;
        const int Bark = 0x76462f, Cedar = 0xbd7341, Sand = 0xf3d699, Ivory = 0xfff6d2;
        const int Gold = 0xffb736, Coral = 0xf26745;
        static readonly V Up = V.up;

        internal static void Build(ExhibitMesh b, ZooPen pen, int level, ExhibitDesign design)
        {
            // The authored local coordinates are identical for every copy.
            var root = pen.Template ? pen.Template.transform : pen.Region.transform;
            var environment = pen.Region.environment;
            bool shore = environment == HabitatEnvironment.Waterside;
            bool woods = environment == HabitatEnvironment.Forest;
            Floor(b, pen, design, shore, woods);
            var group = root.Find(shore ? "AfterClearing" : "Decorations");
            if (!group) return;
            // Read mesh centres even before the forest and lagoon have been revealed.
            // All tall features are anchored to obstructions, never to free animal slots.
            V? firstBale = null, secondBale = null;
            var bank = shore ? new List<V>(20) : null;
            int deck = -1, stone = 0;
            foreach (var filter in group.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh) continue;
                var bounds = filter.sharedMesh.bounds;
                V anchor = shore ? bounds.center + Up * bounds.extents.y : bounds.center;
                V p = root.InverseTransformPoint(filter.transform.TransformPoint(anchor));
                if (!shore) p.y = 0;
                if (filter.name == "haybale")
                {
                    if (firstBale.HasValue) secondBale = p;
                    else firstBale = p;
                }
                else if (filter.name == "trough_long")
                    Spring(b, p, woods, level);
                else if (filter.name == "rock_single_C")
                {
                    // Keep the skyline at the back; the visitor edge stays low and transparent.
                    bool tree = woods ? p.z > pen.Centre.z + 2 || p.x < pen.Centre.x - 3
                                      : p.x < pen.Centre.x;
                    if (tree) ShadeTree(b, p, woods, level, woods && p.z > pen.Centre.z + 2, design);
                    // The meadow's back rock sits at a concave corner. Set its cap
                    // back from the glass while keeping the same obstruction centre.
                    else Boulder(b, woods ? p : p + V.back * .28f, woods, stone++, level);
                }
                else if (shore && filter.name == "rock_single_B")
                {
                    // Reserve only the easternmost front boulder for the sun deck.
                    if (level >= 3 && p.z < pen.Centre.z && (deck < 0 || p.x > bank[deck].x))
                        deck = bank.Count;
                    bank.Add(p);
                }
                else if (shore && (level >= 3 || (pen.District & ZooDistrict.Pond) != 0) && filter.name == "waterlily_A")
                {
                    Bloom(b, p, .154f, 0xff8eab);
                    Bloom(b, p + Up * .031f, .104f, 0xffd1d6);
                    if ((pen.District & ZooDistrict.Pond) != 0)
                    {
                        Bloom(b, p + V.right * .26f, .122f, 0xfffaea);
                        Bloom(b, p + V.right * .26f + Up * .02f, .061f, Gold);
                    }
                }
            }
            if (firstBale.HasValue && secondBale.HasValue)
                Burrow(b, firstBale.Value, secondBale.Value, level);
            if (shore)
            {
                // The pool, waterfall, shore rocks and lily pads are authored
                // terrain. Plant the bank only once the viewing decks open.
                if (level == 1) return;
                Beach(b, pen.Centre);
                Grove(b, bank, pen.Centre, level, design);
                for (int i = 0; i < bank.Count; ++i)
                    if (i == deck) SunDeck(b, bank[i]);
                    else Bank(b, bank[i], pen, i + design.seed);
            }
            else Meadow(b, pen, woods, level, design);
        }

        static V Radial(float radians) => new V(Mathf.Cos(radians), 0, Mathf.Sin(radians));

        // Continue the hex pattern in each habitat's own colours. Keep the
        // edge in the floor mesh so it moves with the habitat, under the pool.
        static void Floor(ExhibitMesh b, ZooPen pen, ExhibitDesign design, bool shore, bool woods)
        {
            var map = pen.Region.Map;
            var height = Up * .003f;
            Color32 grass = ExhibitPaint.Tint(design.ground);
            int edgeColor = ((grass.r*83/100)<<16) | ((grass.g*89/100)<<8) | (grass.b*83/100);
            for (int i = 0; i < 6; ++i)
            {
                V a = HexGrid.Corner(i, map.hexRadius, map.orientation);
                V c = HexGrid.Corner((i + 1) % 6, map.hexRadius, map.orientation);
                foreach (var cell in pen.Cells)
                {
                    V centre = cell + height;
                    V innerA=centre+a*.976f, innerC=centre+c*.976f;
                    b.Tri(centre, innerC, innerA, design.ground);
                    b.Quad(innerA,innerC,centre+c,centre+a,edgeColor);
                }
            }

            // A broken band of darker soil along the walls anchors the posts.
            int rim = shore ? 0xEDC47C : woods ? 0x4C8E43 : 0x9AB841;
            int seed = design.seed;
            foreach (var edge in pen.Circuit.Bays)
            {
                ++seed;
                if (edge.gate || edge == pen.KeeperBay) continue;
                V start = edge.start + Up * .0045f, end = edge.end + Up * .0045f;
                float width = edge.normal.z > .5f ? .6f : .29f;
                V a = V.Lerp(start, end, .23f) - edge.normal * (width * (.83f + seed % 5 * .12f));
                V c = V.Lerp(start, end, .76f) - edge.normal * (width * (.78f + seed % 3 * .18f));
                b.Quad(start, a, c, end, rim);
                if ((pen.District & ZooDistrict.Garden) != 0 && !edge.lookout && seed % 2 == 0)
                {
                    Tuft(b, a, .26f, false);
                    Bloom(b, a + Up * .18f, .115f, seed % 4 == 0 ? Coral : Gold);
                }
                if (seed % 3 != 0 && edge.normal.z > .5f)
                {
                    Tuft(b, c, woods ? .47f : .31f, woods || shore);
                    Tuft(b, V.Lerp(a,c,.72f), .20f, woods || shore);
                }
            }
        }

        // Uneven silhouettes keep planted beds from reading as rings of repeated dots.
        static void Patch(ExhibitMesh b, V p, float width, float depth, int color, float phase = 0, float angle = 0)
        {
            V axis = Radial(angle), across = V.Cross(axis, Up);
            V Point(int i)
            {
                float a = (i % 13) * (2 * Mathf.PI / 13);
                float r = .905f + .093f * Mathf.Sin(3 * a + phase) + .071f * Mathf.Sin(5 * a);
                return p + axis * (Mathf.Cos(a) * width * r) + across * (Mathf.Sin(a) * depth * r);
            }
            V last = Point(0);
            for (int i = 1; i <= 13; ++i)
            {
                V next = Point(i);
                b.Tri(p, next, last, color);
                last = next;
            }
        }

        // Low grass sweeps over the tile joins. Their longer axes follow the path
        // from the meadow den to the spring and the sunlit gaps in the forest.
        static void Clearing(ExhibitMesh b, V centre, bool woods, int level)
        {
            void Sweep(float x, float z, float width, float depth, float angle, float layer)
            {
                V p = centre + new V(x,layer,z);
                V d = Radial(angle);
                Patch(b, p, width, depth, woods ? 0x68ae3b : 0xb6ce41, x + z, angle);
                V light = p + d * (width * .31f) + Up * .004f;
                Patch(b, light, width * .53f, depth * .63f, woods ? 0x78b743 : 0xc2d64b, z, angle + .22f);
                V edge = light + V.Cross(d, Up) * (depth * .55f);
                Tuft(b, edge, .235f, woods);
                Tuft(b, edge - d * .23f, .14f, woods);
                if (level >= 2) Bloom(b, edge + Up * .16f, .128f, woods ? 0xd5bcff : Ivory);
            }
            if (woods)
            {
                Sweep(-2.23f, .86f, 2.08f, 1.03f, .6f, .006f);
                Sweep(.86f, 2.47f, 1.85f, .84f, -.4f, .013f);
                Sweep(2.27f, -.83f, 2.09f, .97f, .84f, .006f);
                Sweep(-.91f, -1.91f, 1.83f, .9f, 3.45f, .013f);
            }
            else
            {
                Sweep(-2.05f, .44f, 1.96f, 1.09f, .56f, .006f);
                Sweep(1.39f, 1.13f, 1.64f, .81f, -.4f, .013f);
                Sweep(.79f, -1.36f, 1.67f, .89f, .43f, .006f);
            }

            // Lightly worn patches along an animal track, flush with the lawn.
            V start = centre + (woods ? new V(-.85f,0,3.65f) : new V(-3.06f,0,-1.26f));
            V run = woods ? new V(1.54f,0,-2.28f) : new V(2.48f,0,-.64f);
            for (int i = 0; i < 6; ++i)
            {
                float t = i / 5f;
                V p = start + run * t + V.Cross(run, Up) * (.14f * Mathf.Sin(t * Mathf.PI));
                float size = i % 3 == 0 ? .35f : i % 3 == 1 ? .23f : .14f;
                Patch(b, p + Up * (.029f + i % 2 * .003f), size, size * .63f, woods ? 0xa6b554 : 0xe3d46c, i, -.7f + t);
            }
        }

        static void Beach(ExhibitMesh b, V centre)
        {
            // Only the dry corners of the authored beach need dressing.
            void Sandbar(float x, float z, float angle, float width, float depth, int stones)
            {
                V p = centre + new V(x,0,z);
                V along = Radial(angle);
                Patch(b, p + Up * .009f, width, depth, 0xe6c476, x, angle);
                Patch(b, p + Up * .014f + along * .23f, width * .75f, depth * .74f, 0xffdc91, z, angle);
                V edge = p - along * .4f;
                Tuft(b, edge, .37f, true);
                Tuft(b, edge + V.right * .21f, .19f, true);
                for (int i = 0; i < stones; ++i)
                {
                    V pebble = p + along * (.32f * i) + V.forward * (i == 1 ? .1f : -.07f);
                    b.Ball(pebble + Up * .035f, new V(.19f,.083f,.154f) * (1 - .19f * i),
                        i == 1 ? Ivory : 0xa4b0af, 6, 3);
                }
            }
            Sandbar(-4.96f, -3.55f, .29f, 1.14f, .58f, 3);
            Sandbar(-4.82f, 3.94f, -.42f, 1.35f, .49f, 2);
            Sandbar(3.54f, -3.06f, 2.97f, 1.53f, .72f, 4);
        }

        static void Meadow(ExhibitMesh b, ZooPen pen, bool woods, int level, ExhibitDesign design)
        {
            Clearing(b, pen.Centre, woods, level);
            // A few broken sweeps of short grass, leaving the centre quiet behind the animals.
            for (int i = 0; i < pen.Cells.Count; ++i)
            {
                V cell = pen.Cells[i];
                V outwards = (cell - pen.Centre).normalized;
                if (outwards.sqrMagnitude < .5f) continue;
                V side = new V(outwards.z, 0, -outwards.x);
                float phase = i * 2.3f + design.seed * .17f;
                V bed = cell + outwards * 1.02f + side * (.52f * Mathf.Cos(phase));
                Patch(b, bed + Up * .009f, .83f, .55f, woods ? 0x6ba544 : 0xc3d954, i);
                Patch(b, bed + Up * .015f + side * .34f, .47f, .32f, woods ? 0x79b44b : 0xd0df65, i + 1);
                for (int j = 0; j < 4; ++j)
                {
                    V p = bed + side * ((j - 1.3f) * .38f) + outwards * (.21f * Mathf.Sin(j * 2 + phase));
                    Tuft(b, p, j == 0 ? .25f : .16f, woods);
                    if ((j == 1 && level >= 3) || (j == 3 && level >= 2))
                        Bloom(b, p + Up * .125f, .103f, woods ? 0xdda2ff : i % 2 == 0 ? Ivory : Gold);
                }
                // Low isolated accents break up exposed seams between the authored hex tiles.
                V grass = cell - outwards * .55f + side * .64f;
                Patch(b, grass + Up * .011f, .45f, .23f, woods ? 0x82b94a : 0xbcd251, i);
                Tuft(b, grass, .17f, woods);
                Tuft(b, grass + V.right * .26f, .10f, woods);
            }
        }

        // Folded broad leaves with a lit midrib, thin enough to walk through like ground cover.
        static void Tuft(ExhibitMesh b, V p, float length, bool cool)
        {
            for (int i = 0; i < 6; ++i)
            {
                V d = Radial(i * 2.4f + p.x);
                float span = length * (i % 2 == 0 ? .74f : 1);
                V tip = p + d * span + Up * (i % 2 == 0 ? span * 1.21f : span * .57f);
                V mid = (p + tip) * .5f + Up * (span * .29f);
                V edge = V.Cross(d, Up) * (span * .22f);
                V fold = mid + Up * (span * .09f);
                int light = cool ? 0x82cb70 : Lime, dark = cool ? Jade : Leaf;
                b.Tri(p, mid + edge, fold, dark);
                b.Tri(p, fold, mid - edge, light);
                b.Tri(fold, mid + edge, tip, dark);
                b.Tri(fold, tip, mid - edge, light);
            }
        }

        internal static void Bloom(ExhibitMesh b, V p, float size, int color)
        {
            for (int i = 0; i < 5; ++i)
            {
                var d = Radial(i * 1.256637f + p.z);
                var w = V.Cross(d, Up) * (size * .38f);
                var c = p + d * (size * .66f) + Up * (size * .15f);
                b.Quad(p, c + w, c + d * (size * .45f) + Up * (.21f * size), c - w, color);
            }
            b.Rod(p, p + Up * (size * .33f), size * .4f, size * .29f, color == Gold ? 0xb55526 : Gold, 6);
        }

        static void Boulder(ExhibitMesh b, V p, bool woods, int index, int level)
        {
            int baseRock = woods ? 0x758878 : 0xc89262;
            int topRock = woods ? 0xb1b699 : 0xf2ca90;
            Patch(b, p + Up * .026f + V.back * .14f, .87f, .61f, woods ? 0x558d45 : 0x8cb541);
            b.Ball(p + Up * .17f, new V(.5f,.41f,.44f), baseRock, 7, 4, Quaternion.Euler(14,index * 53,8));
            b.Ball(p + new V(-.29f,.13f,-.22f), new V(.28f,.24f,.25f), topRock, 6, 3);
            b.Ball(p + new V(.21f,.08f,-.4f), new V(.15f,.13f,.15f), topRock, 6, 3);
            Tuft(b, p + new V(.35f,0,.08f), .46f, woods);
            if (level == 1) return;
            Tuft(b, p + new V(-.1f,0,-.46f), .26f, woods);
            Bloom(b, p + new V(-.1f,.224f,-.46f), .126f, woods ? Ivory : Coral);
            if (level < 3) return;
            if (woods)
            {
                // A cluster of toadstools on the shaded side of the outcrop.
                for (int k = 0; k < 3; ++k)
                {
                    V stem = p + new V(.3f - k * .15f, .018f, -.33f - k * .076f);
                    float h = .32f - .075f * k;
                    b.Rod(stem, stem + Up * h, h * .21f, h * .13f, Ivory, 6);
                    b.Ball(stem + Up * h, new V(.5f,.33f,.5f) * h, k == 2 ? Gold : Coral, 7, 4);
                    for (int j = 0; j < 3; ++j)
                    {
                        V spot = stem + (Up * 1.21f + Radial(j * 2.1f) * .24f) * h;
                        b.Ball(spot, V.one * (h * .096f), Ivory, 5, 3);
                    }
                }
                return;
            }
            // A pair of sunny blooms on the rear bank of the meadow.
            for (int i = 0; i < 2; ++i)
            {
                V foot = p + new V(.22f + .18f * i,0,-.135f);
                V hub = foot + new V(.1f * i,.92f - i * .264f,0);
                b.Rod(foot, hub, .032f,.021f, Leaf, 6);
                var tilt = Quaternion.Euler(32, 15 - i * 32, 0);
                float size = .21f - i * .048f;
                for (int j = 0; j < 9; ++j)
                {
                    var rotation = tilt * Quaternion.AngleAxis(j * 40, V.forward);
                    b.Ball(hub + rotation * V.up * (size * .75f),
                        new V(.32f,.56f,.21f) * size, j % 2 == 0 ? 0xffda38 : Gold, 5, 3, rotation);
                }
                b.Ball(hub, new V(.55f,.55f,.31f) * size, Bark, 8, 4, tilt);
            }
        }

        static void Spring(ExhibitMesh b, V p, bool woods, int level)
        {
            // The carved water dish has two depth bands and an irregular stone lip.
            float s = woods ? .84f : 1;
            if (!woods) p.z += .145f;
            Patch(b, p + Up * .021f, 1.01f * s, .56f * s, woods ? 0x538b48 : 0x98b83f);
            b.Ball(p + Up * .052f, new V(.85f * s,.094f,.46f * s), 0x8d7657, 13, 4);
            Patch(b, p + Up * .157f, .82f * s, .43f * s, 0x66e4ce);
            Patch(b, p + Up * .166f, .69f * s, .29f * s, 0x21bcc5, 4);
            for (int i = 0; i < 13; ++i)
            {
                var d = Radial(i * (2 * Mathf.PI / 13));
                V rim = p + V.Scale(d, new V(.78f * s,0,.399f * s));
                b.Ball(rim + Up * .106f, new V(.223f * s,.144f + .045f * d.z,.141f * s),
                    i % 3 == 0 ? 0x978b77 : woods ? 0xaeb5a1 : 0xe3b579, 6, 3,
                    Quaternion.LookRotation(new V(.5f * d.x,0,d.z)));
            }
            b.Box(p + new V(-.13f,.173f,.023f), new V(.24f,.008f,.037f), 0xc0ffff);
            b.Box(p + new V(.088f,.173f,.097f), new V(.129f,.008f,.028f), 0xc0ffff);
            if (level == 1) return;
            Tuft(b, p + new V(-.47f * s,.112f,.327f * s), .36f, true);
            Tuft(b, p + new V(.68f * s,.095f,.285f * s), .21f, true);
            Bloom(b, p + new V(.348f,.173f,-.023f), .12f, Ivory);
        }

        static void ShadeTree(ExhibitMesh b, V p, bool woods, int level, bool rear, ExhibitDesign design)
        {
            // The rear tree sits in a shallow notch between two wall runs.
            if (rear) p.z -= .23f;
            float h = rear ? 2.54f : woods ? 1.67f : 1.85f;
            float growth = level switch { 1 => .75f, 2 => .93f, _ => 1.08f };
            h *= growth;
            V baseFork = p + new V(-.15f,h * .52f,.06f);
            Patch(b, p + Up * .026f, .95f, rear ? .54f : .81f, woods ? 0x4f884c : 0x8cac39);
            b.Rod(p, baseFork, .264f, .159f, Bark);
            for (int i = 0; i < 5; ++i)
                b.Rod(p + Radial(i * 1.26f) * .51f, p + Up * .29f, .087f, .143f, Bark, 5);
            // A high evergreen and a low deciduous tree leave an open sight line
            // into the clearing. In the meadow a broad acacia marks the horizon.
            if (rear)
            {
                int layers = level + 2;
                float height = h + .58f * growth;
                b.Rod(baseFork, p + Up * height, .16f, .07f, Bark, 7);
                for (int j = 0; j < layers; ++j)
                {
                    float t = (float)j / (layers - 1);
                    V basePoint = p + Up * (height * (.43f + t * .56f));
                    float radius = (1.26f - t * .65f) * growth;
                    int tint = j == 0 ? 0x17604B : j == layers - 1 ? 0x76BC57 :
                        design.variant == 1 ? 0x198367 : 0x2D8952;
                    b.Rod(basePoint, basePoint + Up * (1.02f * growth), radius, 0, tint, 8);
                }
            }
            else for (int i = 0; i < 4; ++i)
            {
                V d = Radial(i * 2.4f + .35f + design.variant * .87f);
                float rise = i switch { 0 => .06f, 1 => .25f, 2 => -.12f, _ => woods ? .66f : .41f };
                float offset = i == 3 ? .18f : woods ? .59f : .78f;
                V crown = p + d * (offset * growth) + Up * (h + rise * growth);
                b.Rod(baseFork, crown, .11f, .061f, Cedar, 6);
                int tint = i == 3 ? woods ? 0x82bc45 : 0xbfda43 : i == 2 ? woods ? 0x247654 : 0x72ac33
                    : woods ? 0x4c9e47 : 0x9ec739;
                if (design.variant == 1 && i != 2)
                    tint = woods ? (i == 3 ? 0xEFB04A : 0xCE6332) : (i == 3 ? 0xE0D149 : 0xA8AF37);
                if (design.variant == 2 && i != 2)
                    tint = woods ? (i == 3 ? 0xA6DA5B : 0x2C9468) : (i == 3 ? 0xA7D73A : 0x66A52D);
                V mass = woods ? new V(.84f,.74f,.73f) : new V(1.03f,.41f,.86f);
                b.Ball(crown, mass * growth, tint, 7, 4, Quaternion.Euler(4,i * 31,9));
                if (level >= 2 && i < 3)
                {
                    V fruit = crown + (d + V.back * .4f).normalized * .57f;
                    b.Rod(crown - Up * .12f, fruit - Up * .31f, .037f,.018f, Bark, 5);
                    b.Ball(fruit - Up * .31f, V.one * .13f, woods ? 0xeb6254 : Gold, 6, 3);
                    b.Ball(fruit - Up * .4f + V.right * .143f, V.one * .095f, woods ? 0xb34246 : Coral, 5, 3);
                }
            }
            Tuft(b, p + new V(-.31f,0,-.18f), .54f, woods);
            Tuft(b, p + new V(.28f,0,-.26f), .33f, woods);
            if (level < 3 || (woods && !rear)) return;
            // Rope-lashed play perch above the trunk footprint.
            V platform = p + new V(.045f,.65f,-.31f);
            b.Box(platform, new V(1.10f,.11f,.64f), Bark);
            for (int i = -2; i <= 2; ++i)
                b.Box(platform + new V(i * .219f,.082f,0), new V(.205f,.065f,.70f), i % 2 == 0 ? Cedar : 0xe4a45e);
            foreach (float x in new[] { -.45f, .45f })
            {
                V foot = platform + new V(x,0,-.237f);
                b.Rod(foot, baseFork + new V(x * .25f,h * .31f,0), .023f,.024f, Sand, 5);
                b.Rod(foot, p + Up * .30f, .061f,.044f, Cedar, 5);
            }
        }

        static void Burrow(ExhibitMesh b, V a, V c, int level)
        {
            if (a.z > c.z) (a,c) = (c,a);
            var side = (c - a).normalized;
            var front = V.Cross(Up, side);
            V centre = (a + c) * .5f;
            V At(float x, float y, float z) => centre + side * x + Up * y + front * z;
            var turn = Quaternion.LookRotation(-front);
            Patch(b, At(0,.024f,.21f), .92f, 1.04f, 0x8fb33f);
            b.Ball(At(0,.17f,-.045f), new V(1.11f,.86f,.62f), 0x945631, 12, 6, turn);
            b.Ball(At(.02f,.49f,-.064f), new V(1.08f,.64f,.689f), Leaf, 12, 6, turn);
            b.Ball(At(.05f,.72f,-.078f), new V(.952f,.49f,.633f), Clover, 10, 5, turn);
            // Recessed arched mouth surrounded by individually cut sandstone voussoirs.
            const int segments = 9;
            V Arch(int i, float radius, float depth)
            {
                float angle = i * Mathf.PI / segments;
                return At(-Mathf.Cos(angle) * radius, .30f + Mathf.Sin(angle) * radius, depth);
            }
            int[] arch = { 0xeeb672, 0xffda93, 0xffcc7c };
            b.Box(At(0,.17f,.621f), new V(.76f,.34f,.036f), 0x432926, turn);
            for (int i = 0; i < segments; ++i)
            {
                float r = i == 4 ? .612f : .557f;
                float face = i == 4 ? .751f : .711f;
                b.Tri(At(0,.298f,.641f), Arch(i,.383f,.641f), Arch(i + 1,.383f,.641f), 0x432926);
                V inner = Arch(i,.38f,face), outer = Arch(i,r,face);
                V next = Arch(i + 1,.38f,face), cap = Arch(i + 1,r,face);
                b.Quad(inner,outer,cap,next,arch[i % 3]);
                b.Quad(outer,Arch(i,r,.25f),Arch(i + 1,r,.25f),cap,0xd99157);
                b.Quad(inner,next,Arch(i + 1,.38f,.59f),Arch(i,.38f,.59f),0x9c5735);
            }
            foreach (float x in new[] { -.47f,.47f })
                b.Box(At(x,.151f,.472f),new V(.18f,.302f,.476f),Sand,turn);
            Tuft(b, At(-.69f,.12f,.36f), .32f, false);
            Tuft(b, At(.62f,.12f,.34f), .31f, false);
            if (level == 1) return;
            Tuft(b, At(.13f,1.148f,-.06f), .243f, false);
            Bloom(b, At(-.21f,1.186f,.041f), .143f, Ivory);
            Bloom(b, At(.23f,1.161f,.037f), .104f, Gold);
            if (level >= 3)
            {
                // A sheltered threshold with scalloped canvas over the den entrance.
                for (int i = -2; i <= 2; ++i)
                {
                    int stripe = i % 2 == 0 ? 0xf7ac3c : Ivory;
                    b.Box(At(i * .258f,1.003f,.532f), new V(.255f,.055f,.72f), stripe,
                        Quaternion.LookRotation(front - Up * .207f));
                    b.Ball(At(i * .258f,.914f,.883f), new V(.129f,.085f,.058f), stripe, 8, 4, turn);
                }
            }
        }

        static void Grove(ExhibitMesh b, List<V> bank, V centre, int level, ExhibitDesign design)
        {
            // Pick an existing rear shoreline obstruction. Do not put a trunk
            // in the swimming surface or the waterfall on the right.
            int prior = -1;
            for (int j = 0; j < level - 1; ++j)
            {
                int root = -1;
                float best = float.MaxValue;
                bool second = j > 0;
                V target = centre + (second ? new V(-4.7f, 0, 2.8f) : new V(-.22f, 0, 4.8f));
                for (int i = 0; i < bank.Count; ++i)
                {
                    V offset = bank[i] - centre;
                    if (offset.z < 2 || offset.x > 1.6f || i == prior) continue;
                    float delta = (bank[i] - target).sqrMagnitude;
                    if (delta >= best) continue;
                    root = i;
                    best = delta;
                }
                if (root < 0) break;
                float size = second ? .68f : level == 2 ? .8f : 1;
                float curl = (design.variant == 1 || second) ? -.46f : .46f;
                Palm(b, bank[root], size, curl, design.seed);
                prior = root;
            }
        }

        static void Palm(ExhibitMesh b, V p, float scale, float lean, int seed)
        {
            V Trunk(float t) => p + new V(lean * t * t, t * 2.52f - .18f, .1f * t) * scale;
            for (int j = 0; j < 6; ++j)
            {
                b.Rod(Trunk(j/6f), Trunk((j+1)/6f), (.19f - j*.01f)*scale, (.16f - j*.01f)*scale,
                      j % 2 == 0 ? 0xB8784D : 0x925739, 7);
            }
            V hub = Trunk(1);
            // Fold each frond along its midrib and arch it over the rock.
            for (int j = 0; j < 10; ++j)
            {
                V axis = Radial(j * 2.4f + seed * .25f);
                V side = V.Cross(axis, Up) * (.29f * scale);
                float rise = j % 2 == 0 ? .31f : .58f;
                V crest = hub + (axis * .61f + Up * rise) * scale;
                V tip = hub + (axis * (1.36f - rise * .37f) + Up * (rise * 1.7f - .83f)) * scale;
                V edge = crest - Up * (.115f * scale);
                int color = j % 2 == 0 ? 0x209264 : 0x7DCA55;
                b.Tri(hub, edge + side, crest, Jade);
                b.Tri(crest, edge + side, tip, Jade);
                b.Tri(hub, crest, edge - side, color);
                b.Tri(crest, tip, edge - side, color);
            }
            for (int i = -1; i <= 1; ++i)
                b.Ball(hub + new V(i*.14f,-.18f,-.14f)*scale, V.one*(.145f*scale), i==0 ? Gold : Coral, 6, 3);
        }

        static void Bank(ExhibitMesh b, V p, ZooPen pen, int i)
        {
            // Keep the lagoon's ripples visible, switching to waterside planting
            // where rocks back directly onto the habitat wall or waterfall.
            if (i % 3 == 2) return;
            // The raised waterfall covers the stones on the north-east bank.
            if (p.z > pen.Centre.z + 3.5f && p.x > pen.Centre.x + 1.8f) return;
            float root = Mathf.Max(.03f, p.y - .21f);
            p.y = 0;
            V d = (p - pen.Centre).normalized;
            V side = V.Cross(Up, d);
            V clump = p + d * (pen.Fits(p + d * .83f, .18f) ? .23f : -.36f);
            if (i % 3 == 1)
            {
                Tuft(b, clump + Up * root, .45f, true);
                for (int k = -1; k <= 1; ++k)
                {
                    V foot = clump + side * (k * .135f);
                    V top = foot + Up * (.935f - k * k * .214f) + side * (k * .09f);
                    b.Rod(foot, top, .023f,.019f, 0x68a54a, 5);
                    b.Rod(top - Up * .073f, top + Up * .142f, .049f,.043f, k == 0 ? Cedar : Gold, 6);
                }
            }
            else
            {
                Tuft(b, clump + Up * root, .36f, true);
                V flower = clump + Up * (root + .28f);
                b.Rod(clump, flower, .024f,.019f, Jade, 5);
                Bloom(b, flower, .135f, i % 2 == 0 ? Coral : Ivory);
            }
        }

        static void SunDeck(ExhibitMesh b, V p)
        {
            b.Box(p, new V(1.16f,.108f,.83f), Bark);
            for (int k = -2; k <= 2; ++k)
                b.Box(p + new V(k * .219f,.095f,0), new V(.206f,.093f,.88f), k % 2 == 0 ? Cedar : 0xe8ac64);
            foreach (float x in new[] { -.552f, .552f })
                b.Rod(p + V.right * x - Up * p.y, p + V.right * x + Up * .188f,.07f,.068f,Bark);
        }
    }
}
