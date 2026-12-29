using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // Emit directly into the terrain's shared batches. A plant never consumes
    // an encounter roll or needs a separate renderer, transform or update.
    internal static class HuntingFlora
    {
        const float Full = Mathf.PI * 2;
        static readonly V Up = V.up;
        static Color32 C(int rgb) => new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), 255);
        static V Radial(float angle) => new V(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        static V Side(V dir) => new V(-dir.z, 0, dir.x);

        static float Sample(int seed, int slot)
        {
            unchecked
            {
                uint n = (uint)seed + 0x9e3779b9u * (uint)(slot + 1);
                n = (n ^ (n >> 16)) * 0x7feb352du;
                n = (n ^ (n >> 15)) * 0x846ca68bu;
                return ((n ^ (n >> 16)) & 0xffffffu) / 16777216f;
            }
        }

        static void Roots(GroundMesh g, V p, float scale, float angle, Color32 wood)
        {
            for (int i = 0; i < 4; i++)
            {
                var d = Radial(angle + i * Full / 4);
                var tip = p + (d * (i % 2 == 0 ? .51f : .37f) - Up * .02f) * scale;
                var side = Side(d) * (.16f * scale);
                var ridge = p + (Up * .45f + d * .12f) * scale;
                g.Tri(p + side, tip, ridge, wood);
                g.Tri(p - side, ridge, tip, wood);
            }
        }

        internal static void Acacia(GroundMesh g, V p, float scale, int seed)
        {
            var angle = Full * Sample(seed, 0);
            var wood = C(0x925635);
            var bark = C(0x754130);
            var lean = Radial(angle) * (.21f * scale);
            var fork = p + lean + Up * (1.29f * scale);
            var crown = p - lean * .42f + Up * (2.92f * scale);
            Roots(g, p, scale, angle, bark);
            g.Stem(p - Up * (.03f * scale), fork, .235f * scale, .153f * scale, bark);
            g.Stem(fork - Up * (.09f * scale), crown, .171f * scale, .073f * scale, wood);
            Color32 leaf = Color32.Lerp(C(0x61A32E), C(0x9BC82F), Sample(seed, 1));
            for (int i = 0; i < 4; i++)
            {
                var d = Radial(angle + i * Full / 4 + .25f * Sample(seed, 2 + i));
                var top = p + (d * .88f + Up * (2.16f + .55f * Sample(seed, 6 + i))) * scale;
                var elbow = V.Lerp(fork, top, .67f) - Up * (.22f * scale);
                g.Stem(fork, elbow, .128f * scale, .09f * scale, wood, 4);
                g.Stem(elbow - d * (.045f * scale), top, .095f * scale, .04f * scale, wood, 4);
                var tint = Color32.Lerp(C(0x468833), leaf, .45f + .14f * i);
                g.Rock(top, new V(.78f, .365f, .7f) * scale, tint, 5, angle + i);
            }
            // A wide, shallow umbrella above the four separated lower branches.
            g.Rock(crown, new V(1.21f, .48f, 1.16f) * scale,
                Color32.Lerp(leaf, C(0xCBDF42), .44f), 7, angle);
        }

        internal static void Maple(GroundMesh g, V p, float scale, int seed)
        {
            float angle = Full * Sample(seed, 0);
            float hue = Sample(seed, 1);
            Color32 lower = hue < .42f ? C(0xB73125) : hue < .76f ? C(0xD24E16) : C(0xDB7915);
            Color32 upper = hue < .42f ? C(0xFF6830) : hue < .76f ? C(0xFFAB21) : C(0xFFDB3C);
            var wood = C(0x74382C);
            var fork = p + (Up * 1.18f + Radial(angle) * .12f) * scale;
            var top = p + Up * (3.03f * scale) - Radial(angle) * (.14f * scale);
            Roots(g, p, scale, angle, wood);
            g.Stem(p - Up * (.03f * scale), fork, .25f * scale, .166f * scale, wood);
            g.Stem(fork - Up * (.07f * scale), top, .177f * scale, .049f * scale, wood);
            for (int i = 0; i < 4; i++)
            {
                float a = angle + i * Full / 4 + .32f * Sample(seed, 2 + i);
                var offset = Radial(a) * (.77f - i * .055f);
                var cluster = p + (offset + Up * (1.72f + .273f * i + .2f * Sample(seed, 6 + i))) * scale;
                var joint = V.Lerp(fork, top, .115f * i);
                g.Stem(joint, cluster, .107f * scale, .056f * scale, wood, 4);
                var tint = Color32.Lerp(lower, upper, .07f + i * .16f);
                g.Rock(cluster, new V(.84f, .74f, .82f) * scale, tint, 6, a);
            }
            g.Rock(top, new V(.97f, .9f, .94f) * scale, upper, 6, angle);
            g.Rock(top + (Radial(angle + .7f) * .58f - Up * .33f) * scale,
                new V(.65f, .72f, .65f) * scale, Color32.Lerp(lower, upper, .77f), 5, angle + .5f);
        }

        internal static void Willow(GroundMesh g, V p, float scale, int seed)
        {
            var angle = Full * Sample(seed, 0);
            var wood = C(0x785440);
            var fork = p + (Up * 1.23f - Radial(angle) * .25f) * scale;
            var head = p + (Up * 2.73f + Radial(angle) * .12f) * scale;
            Roots(g, p, scale, angle, wood);
            g.Stem(p - Up * (.035f * scale), fork, .27f * scale, .168f * scale, wood);
            g.Stem(fork - Up * (.065f * scale), head, .191f * scale, .071f * scale, wood);
            var green = Color32.Lerp(C(0x27956B), C(0x6AB451), Sample(seed, 1));
            for (int i = 0; i < 3; i++)
            {
                float a = angle + i * Full / 3;
                var branch = p + (Radial(a) * .69f + Up * (2.21f + .24f * Sample(seed, i + 2))) * scale;
                g.Stem(fork, branch, .13f * scale, .05f * scale, wood, 4);
                g.Rock(branch, new V(.86f, .74f, .85f) * scale, green, 5, a);
                // Layer the drooping leaves from inside each lobe, leaving
                // breaks between lobes so the bent trunk still reads.
                for (int j = 0; j < 5; j++)
                {
                    int k = i * 5 + j;
                    V outwards = Radial(a + (j - 2) * .61f);
                    V side = Side(outwards) * (.22f * scale);
                    V root = branch + (outwards * .26f + Up * .48f) * scale;
                    V bend = branch + outwards * (.894f * scale);
                    V tip = bend + (outwards * .064f - Up * (.86f + .83f * Sample(seed, k + 8))) * scale;
                    var tint = Color32.Lerp(C(0x16836A), green, Sample(seed, k + 32));
                    g.Quad(root - side, root + side, bend + side, bend - side, green);
                    g.Tri(bend - side, bend + side, tip, tint);
                    g.Tri(bend + side, bend - side, tip, C(0x217C63));
                }
            }
            g.Rock(head, new V(1.12f, .84f, 1.09f) * scale,
                Color32.Lerp(green, C(0xB5D94A), .33f), 6, angle);
        }

        // Upward-facing blade with a crease and a tapered point.
        static void Blade(GroundMesh g, V p, V d, float length, float height, float width, Color32 tint)
        {
            V tip = p + d * length + Up * height;
            V center = V.Lerp(p, tip, .51f) + Up * (width * 1.4f);
            V edge = Side(d) * width;
            g.Tri(p, center + edge, tip, tint);
            g.Tri(p, tip, center - edge, tint);
        }

        internal static void Reeds(GroundMesh g, V p, float scale, int seed)
        {
            float angle = Full * Sample(seed, 0);
            for (int i = 0; i < 10; i++)
            {
                V d = Radial(angle + i * Full / 10);
                var tint = Color32.Lerp(C(0x53913D), C(0xC0D355), Sample(seed, i + 1));
                Blade(g, p + d * (.11f * scale), d, (.29f + .21f * Sample(seed, i + 11)) * scale,
                    (.47f + .47f * Sample(seed, i + 21)) * scale, .082f * scale, tint);
            }
            for (int i = 0; i < 2; i++)
            {
                V d = Radial(angle * .25f - .84f) * (i == 0 ? 1 : -1);
                V foot = p + d * (.128f * scale);
                V tip = p + (d * .19f + Up * (.8f + .2f * i)) * scale;
                V edge = V.right * (.024f * scale);
                g.Quad(foot - edge, tip - edge, tip + edge, foot + edge, C(0xA5AE36));
                g.Stem(tip, tip + (Up + .1f * d) * (.262f * scale), .072f * scale,
                    .052f * scale, C(0x924628), 3);
            }
        }

        internal static void Lily(GroundMesh g, V p, float scale, int seed)
        {
            float angle = Full * Sample(seed, 0);
            V dir = Radial(angle);
            V pad = p + (Up * .053f - dir * .185f) * scale;
            void Leaf(V center, float radius, Color32 tint, int count)
            {
                // Leave a V-shaped notch at the exposed rim.
                V a = center + Radial(angle + .4f) * radius;
                for (int i = 1; i < count; i++)
                {
                    V b = center + Radial(angle + .4f + i * Full / count) * radius;
                    g.Tri(center + Up * (.055f * radius), b, a, tint);
                    a = b;
                }
            }
            Leaf(pad, .455f * scale, C(0x50AC60), 11);
            Leaf(p + (dir * .385f + Up * .04f) * scale, .302f * scale, C(0x2E8A5C), 8);
            V bloom = pad + Up * (.043f * scale);
            for (int i = 0; i < 7; i++)
                Blade(g, bloom, Radial(angle + i * Full / 7), .257f * scale, .134f * scale, .074f * scale,
                    i % 2 == 0 ? C(0xFFE3DC) : C(0xFF92B1));
            g.Stem(bloom, bloom + Up * (.142f * scale), .092f * scale, .078f * scale, C(0xFFD447), 5);
        }

        internal static void Flowers(GroundMesh g, V p, float scale, int seed)
        {
            float angle = Full * Sample(seed, 0);
            for (int i = 0; i < 6; i++)
                Blade(g, p, Radial(angle + Full * i / 6), .39f * scale, .19f * scale, .069f * scale, C(0x599335));
            var petals = Sample(seed, 1) > .55f ? C(0xFFDF38) : C(0xFFFBE9);
            for (int i = 0; i < 3; i++)
            {
                V d = Radial(angle + i * Full / 3);
                V foot = p + d * (.153f * scale);
                V bud = p + (d * .28f + Up * (.245f + .171f * Sample(seed, i + 2))) * scale;
                V edge = V.right * (.021f * scale);
                g.Quad(foot - edge, bud - edge, bud + edge, foot + edge, C(0x4F8D3A));
                for (int j = 0; j < 5; j++)
                {
                    V v = Radial(angle + j * Full / 5);
                    V tip = bud + (v * .155f + Up * .04f) * scale;
                    V spread = Side(v) * (.087f * scale);
                    g.Tri(bud, tip + spread, tip - spread, petals);
                }
                V disk = bud + Up * (.04f * scale);
                g.Tri(disk - (V.right + V.forward) * (.063f * scale), disk + V.forward * (.087f * scale),
                    disk + (V.right - V.forward) * (.063f * scale), C(0xEC8925));
            }
        }

        internal static void Fern(GroundMesh g, V p, float scale, int seed)
        {
            float angle = Full * Sample(seed, 0);
            for (int i = 0; i < 5; i++)
            {
                V d = Radial(angle + Full * i / 5);
                V tip = p + (d * .67f + Up * (.18f + .21f * Sample(seed, i + 1))) * scale;
                V ridge = V.Lerp(p, tip, .52f) + Up * (.255f * scale);
                var tint = Color32.Lerp(C(0x348844), C(0xA7CB46), Sample(seed, i + 7));
                for (int j = -1; j <= 1; j += 2)
                {
                    V side = Side(d) * (j * .157f * scale);
                    V near = V.Lerp(p, ridge, .81f) + side;
                    V far = V.Lerp(ridge, tip, .61f) + .85f * side;
                    V notch = ridge + .41f * side - Up * (.066f * scale);
                    V start = j > 0 ? p : tip, end = j > 0 ? tip : p;
                    V a = j > 0 ? near : far, b = j > 0 ? far : near;
                    g.Tri(start, a, ridge, tint);
                    g.Tri(a, notch, ridge, tint);
                    g.Tri(notch, b, ridge, tint);
                    g.Tri(b, end, ridge, tint);
                }
            }
        }

        internal static void Leaves(GroundMesh g, V p, float scale, int seed)
        {
            float angle = Full * Sample(seed, 0);
            for (int i = 0; i < 6; i++)
            {
                V center = p + (Radial(angle + Full * i / 6) * (.12f + .315f * Sample(seed, i + 1)) +
                    Up * (.024f + .009f * i)) * scale;
                float facing = Full * Sample(seed, i + 7);
                float size = (.166f + Sample(seed, i + 14) * .093f) * scale;
                var tint = i % 3 == 0 ? C(0xEC5927) : i % 3 == 1 ? C(0xFFBC28) : C(0xD64520);
                V root = center - Radial(facing) * (.42f * size);
                V a = center + Radial(facing - 2.13f) * (.77f * size);
                for (int j = 1; j <= 6; j++)
                {
                    V b = center + Radial(facing + (j - 3) * .71f) * ((j % 2 == 0 ? .77f : .47f) * size);
                    if (j == 3) b += (Radial(facing) * .68f + Up * .26f) * size;
                    g.Tri(root, b, a, tint);
                    a = b;
                }
            }
        }
    }
}
