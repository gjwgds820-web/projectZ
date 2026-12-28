using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public enum ZooAge { Adult, Senior, Child }

    // The park uses flat, faceted shapes with a point-filtered palette. Share each outfit
    // between visitors and keep only the shoulders and hips separate for the walking cycle.
    public sealed partial class ZooGuestArt : IDisposable
    {
        const int Cream = 0xFFF1C3, Snow = 0xFFF9EC, Navy = 0x243953, Pine = 0x13474D;
        const int Red = 0xE64C3D, Honey = 0xFFBC38, Teal = 0x259C90, Aqua = 0x45C9D0;
        const int Wood = 0x814832, Oak = 0xC67C3D, Bark = 0x553A2E, Blush = 0xF58875;
        static readonly int[] Skin = { 0xFFC79D, 0xE69F75, 0xB76D50, 0xF7B080 };
        static readonly int[] Hair = { 0x3F2F38, 0xA55333, 0x643431, 0xDE943D };
        static readonly int[] Outfits =
        {
            0xE84E4D, 0x2188D0, Honey, Teal, 0x8664CC, 0xF75F87, 0x77AC2B, 0xF77D2B,
            0x42BEDC, 0xCA527C, 0x208886, 0x686CBA
        };

        readonly Dictionary<int, Mesh[]> guests = new();
        readonly Dictionary<int, Mesh> booths = new();
        readonly Material paint, shadow;
        readonly Mesh footprint, portion;
        Mesh vipStar;
        Mesh playBall;
        readonly Builder builder = new();

        public ZooGuestArt()
        {
            paint = new Material(Shader.Find("Universal Render Pipeline/Lit"))
            {
                name = "Island colour swatches", enableInstancing = true
            };
            paint.SetTexture("_BaseMap", builder.Palette);
            paint.SetFloat("_Smoothness", .06f);

            // A shared material keeps URP's transparent Unlit variant in the player build.
            shadow = Resources.Load<Material>("ZooGuestShadow");
            builder.Disc(new V(0, .014f, 0), .19f, .145f, 0, Snow, 10);
            footprint = builder.Bake("Footprint");

            // A single shared handful, in the same colours as the pellets on the tray.
            builder.Orb(new V(-.047f, -.014f, 0), .064f, .062f, .057f, Honey);
            builder.Orb(new V(.045f, -.014f, .026f), .061f, .056f, .058f, 0xEE6737);
            builder.Orb(new V(.012f, .048f, -.026f), .056f, .053f, .059f, 0xA3CC38);
            portion = builder.Bake("Feed pellets");
            BuildProps();
        }

        public void Dispose()
        {
            ReleaseStreetArt();
            foreach (var rig in guests.Values)
                foreach (var mesh in rig) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in booths.Values) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(footprint);
            UnityEngine.Object.Destroy(portion);
            if (vipStar) UnityEngine.Object.Destroy(vipStar);
            if (playBall) UnityEngine.Object.Destroy(playBall);
            foreach (var mesh in props) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(paint);
            UnityEngine.Object.Destroy(builder.Palette);
        }

        static Transform Node(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        Transform Part(Transform parent, Mesh mesh, V at, bool contact = false)
        {
            var t = Node(parent, mesh.name);
            t.localPosition = at;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = contact ? shadow : paint;
            renderer.shadowCastingMode = contact ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.receiveShadows = !contact;
            return t;
        }

        internal Transform BondProp(Transform parent, bool treat)
        {
            if (treat) return Part(parent, portion, V.zero);
            if (!playBall)
            {
                builder.Orb(V.zero, .21f, .21f, .21f, Red);
                builder.Orb(V.zero, .225f, .14f, .225f, Cream);
                builder.Orb(V.zero, .229f, .07f, .229f, Aqua);
                playBall = builder.Bake("Play ball");
            }
            return Part(parent, playBall, V.zero);
        }

        public Transform Guest(Transform parent, ZooAge age, int seed, bool vip = false)
        {
            int outfit = vip ? 0 : (int)((uint)seed % Outfits.Length);
            int key = vip ? -1 : (int)age * Outfits.Length + outfit;
            if (!guests.TryGetValue(key, out var rig))
                guests.Add(key, rig = BuildOutfit(age, outfit, vip));
            var root = Node(parent, vip ? "VIP" : age.ToString());
            root.localScale = V.one * (age == ZooAge.Child ? .72f : age == ZooAge.Senior ? .93f : 1f);
            var body = Part(root, rig[0], V.zero);
            Part(body, rig[1], new V(-.067f, .34f, 0));
            Part(body, rig[1], new V(.067f, .34f, 0));
            Part(body, rig[2], new V(-.153f, .58f, 0));
            Part(body, rig[2], new V(.153f, .58f, 0));
            Part(root, footprint, V.zero, true);
            return root;
        }

        internal Transform VipBadge(Transform guest)
        {
            if (!vipStar) vipStar = builder.Star();
            // Keep the walking rig, camera, snacks and thrown pellets independent.
            // The footprint is the only fixed, unanimated node on this rig.
            var badge = Part(guest.GetChild(1), vipStar, V.zero);
            var renderer = badge.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return badge;
        }

        internal void PoseVipBadge(Transform badge, Transform guest, Camera view)
        {
            float scale = Mathf.Clamp(view.orthographicSize * .088f, .73f, 3.4f);
            float lift = .41f + .035f * Mathf.Sin(Time.time * 3.4f);
            badge.localScale = V.one * scale;
            badge.SetPositionAndRotation(guest.position + V.up * 1.23f + view.transform.up * (lift * scale),
                view.transform.rotation);
        }

        public void Pose(Transform guest, float stride, bool walking, bool performing = false)
        {
            var body = guest.GetChild(0);
            body.localRotation = Quaternion.identity;
            if (!performing) HideProps(body);
            if (walking && guest.childCount > 2 && guest.GetChild(2).gameObject.activeSelf)
                guest.GetChild(2).gameObject.SetActive(false);
            float swing = walking ? Mathf.Sin(stride) : 0;
            body.localPosition = V.up * (.025f * swing * swing);
            body.GetChild(0).localRotation = Quaternion.Euler(swing * 27, 0, 0);
            body.GetChild(1).localRotation = Quaternion.Euler(-swing * 27, 0, 0);
            body.GetChild(2).localRotation = Quaternion.Euler(-swing * 23 - 5, 0, -7);
            body.GetChild(3).localRotation = Quaternion.Euler(swing * 23 - 5, 0, 7);
        }

        // Layer over the standing pose, facing the viewing window. The visitor owns
        // its pellet mesh instance, including when a group is removed mid-throw.
        public void FeedPose(Transform guest, V dispenser, V target, float phase)
        {
            var body = guest.GetChild(0);
            var food = guest.childCount > 2 ? guest.GetChild(2) : Part(guest, portion, V.zero);
            bool visible = phase > .16f && phase < .93f;
            if (food.gameObject.activeSelf != visible) food.gameObject.SetActive(visible);
            if (phase <= 0 || phase >= 1)
            {
                Pose(guest, 0, false);
                return;
            }

            float Blend(float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, phase));
            float reach = Blend(0, .17f) * (1 - Blend(.23f, .35f));
            float wind = Blend(.23f, .35f) * (1 - Blend(.35f, .45f));
            float follow = Blend(.45f, .51f) * (1 - Blend(.51f, .73f));
            int side = V.Dot(dispenser - guest.position, guest.right) < 0 ? -1 : 1;
            var arm = body.GetChild(side < 0 ? 2 : 3);
            var free = body.GetChild(side < 0 ? 3 : 2);
            body.localRotation = Quaternion.Euler(7 * reach - 6 * wind + 9 * follow,
                side * (12 * reach + 16 * wind - 12 * follow), -side * 9 * reach);
            free.localRotation = Quaternion.Euler(-5 - 22 * wind + 13 * follow, 0, -side * (7 + 14 * reach));
            var rest = Quaternion.Euler(-5, 0, side * 7) * V.down;
            var grip = dispenser + V.up * .06f;
            var pickup = body.InverseTransformDirection(grip - arm.position).normalized;
            var backswing = new V(side * .78f, .08f, -.62f).normalized;
            var release = new V(side * .77f, .64f, .02f).normalized;
            var extend = new V(side * .29f, .26f, .92f).normalized;
            V direction = phase < .23f ? V.Slerp(rest, pickup, reach) :
                phase < .35f ? V.Slerp(pickup, backswing, wind) :
                phase < .45f ? V.Slerp(backswing, release, Blend(.35f, .45f)) :
                phase < .51f ? V.Slerp(release, extend, follow) : V.Slerp(extend, rest, 1 - follow);
            arm.localRotation = Quaternion.FromToRotation(V.down, direction);
            if (!visible) return;

            const float palm = .272f;
            if (phase < .45f)
            {
                var hand = arm.TransformPoint(V.down * palm);
                food.position = V.Lerp(grip, hand, Blend(.18f, .26f));
                food.localRotation = Quaternion.identity;
                food.localScale = V.one * Blend(.16f, .21f);
                return;
            }
            // Reconstruct the exact release pose every frame, independent of frame
            // rate. A steep initial tangent clears the reinforced glass even for a
            // child. The parabola ends at the resident's current feeding point.
            var launch = guest.TransformPoint(arm.localPosition + release * palm);
            float span = V.ProjectOnPlane(target - launch, V.up).magnitude;
            float height = 1.55f + .36f * span;
            float t = (phase - .45f) / (.93f - .45f);
            var point = V.Lerp(launch, target, t) + V.up * (4 * height * t * (1 - t));
            food.SetPositionAndRotation(point, guest.rotation * Quaternion.Euler(540 * t, 180 * t, 0));
            food.localScale = V.one * (1 - Blend(.89f, .93f));
        }

        Mesh[] BuildOutfit(ZooAge age, int index, bool vip)
        {
            var b = builder;
            bool kid = age == ZooAge.Child, senior = age == ZooAge.Senior;
            int shirt = vip ? Navy : Outfits[index], accent = Outfits[(index + 4) % Outfits.Length];
            int skin = Skin[(index * 3 + (int)age) % Skin.Length];
            int hair = senior ? (index % 2 == 0 ? 0xEBE7DB : 0xAFB7B7) : Hair[index / 3];
            int trousers = vip ? Pine : index % 4 == 0 ? 0xA67D53 : index % 3 == 1 ? 0x405782 : Navy;
            int style = (index + (int)age) % 4;
            float radius = kid ? .213f : .19f;
            var face = new V(0, .823f, senior ? .038f : .012f);

            b.Disc(new V(0, .298f, 0), .139f, .105f, .077f, trousers, 8);
            b.Disc(new V(0, .35f, 0), .153f, .122f, .245f, shirt, 8, .92f);
            b.Disc(new V(0, .595f, 0), .141f, .112f, .055f, shirt, 8, .55f);
            b.Disc(new V(0, .627f, 0), .12f, .095f, .024f, Cream, 8, .76f);
            if (vip)
            {
                b.Box(new V(0, .565f, .108f), .076f, .112f, .012f, Snow);
                for (int side = -1; side <= 1; side += 2)
                    b.Orb(new V(side * .035f, .606f, .126f), .04f, .028f, .017f, Red);
                b.Orb(new V(0, .606f, .142f), .019f, .019f, .012f, Honey);
                b.Disc(new V(0, .402f, 0), .154f, .124f, .021f, Honey, 8);
            }
            else if (style % 2 == 0)
                b.Disc(new V(0, .41f, 0), .155f, .124f, .035f, Cream, 8);
            if (!senior && (kid || style != 0))
            {
                b.Box(new V(0, .486f, -.135f), .206f, .244f, .095f, accent);
                b.Box(new V(0, .454f, -.188f), .161f, .092f, .035f, Cream);
                b.Box(new V(0, .546f, -.184f), .191f, .033f, .02f, Navy);
                foreach (int side in new[] { -1, 1 })
                    b.Box(new V(side * .094f, .548f, 0), .027f, .164f, .195f, accent);
            }
            b.Orb(face, radius, radius, radius * .94f, skin);
            b.Orb(face + new V(0, .078f, -.041f), radius + .011f, .148f, radius, hair);
            if (style == 1 || style == 3)
            {
                b.Orb(face + new V(0, -.008f, -.108f), radius, .157f, radius * .62f, hair);
                if (style == 1) b.Orb(face + new V(0, .151f, -.158f), .096f, .091f, .096f, hair);
            }
            foreach (int side in new[] { -1, 1 })
            {
                b.Orb(face + new V(side * radius * .92f, -.02f, 0), .034f, .048f, .038f, skin);
                b.Orb(face + new V(side * .069f, -.013f, radius * .87f), .017f, .029f, .017f, Navy);
                b.Orb(face + new V(side * .1f, -.052f, radius * .72f), .023f, .013f, .014f, Blush);
                if (senior && style % 2 == 1)
                {
                    var eye = face + new V(side * .069f, -.013f, .183f);
                    b.Box(eye, .106f, .065f, .013f, Pine);
                    b.Box(eye + new V(-.015f, .01f, .009f), .045f, .013f, .009f, Aqua);
                }
            }
            if (senior && style % 2 == 1) b.Box(face + new V(0, -.013f, .184f), .046f, .013f, .015f, Pine);
            if (vip)
            {
                b.Disc(face + V.up * .118f, .244f, .233f, .027f, Navy, 12);
                b.Disc(face + V.up * .145f, .183f, .173f, .205f, Navy, 12, 1.09f);
                b.Disc(face + V.up * .156f, .189f, .179f, .058f, Honey, 12, 1.03f);
                b.Orb(face + new V(.102f, .186f, .152f), .039f, .039f, .022f, Aqua);
            }
            else if (style == 0 || (kid && style == 2))
            {
                b.Orb(face + V.up * .129f, radius + .023f, .106f, radius + .02f, accent);
                b.Disc(face + new V(0, .09f, .152f), .17f, .135f, .021f, accent);
                b.Box(face + new V(0, .161f, radius + .003f), .071f, .055f, .01f, Cream);
            }
            else if (style == 3)
            {
                b.Disc(face + V.up * .092f, .248f, .241f, .021f, Cream);
                b.Disc(face + V.up * .108f, .174f, .174f, .119f, Honey, 10, .8f);
                b.Disc(face + V.up * .115f, .177f, .177f, .041f, shirt, 10, .95f);
            }
            var body = b.Bake(vip ? "VIP visitor" : "Visitor");
            b.Disc(new V(0, -.274f, 0), .049f, .054f, .289f, kid ? skin : trousers, 6, 1.19f);
            if (kid) b.Box(new V(0, -.066f, 0), .116f, .151f, .121f, trousers);
            b.Box(new V(0, -.294f, .026f), .103f, .066f, .159f, Cream);
            b.Box(new V(0, -.323f, .026f), .11f, .024f, .167f, Bark);
            var leg = b.Bake("Shoes");
            b.Disc(new V(0, -.213f, 0), .043f, .043f, .206f, skin, 6);
            b.Disc(new V(0, -.132f, 0), .058f, .065f, .151f, shirt, 6, .94f);
            b.Orb(new V(0, -.213f, 0), .051f, .055f, .052f, skin);
            return new[] { body, leg, b.Bake("Sleeve") };
        }

        public Transform Booth(Transform parent, bool ticket, int level)
        {
            level = Mathf.Clamp(level, 1, 3);
            int key = ticket ? level : -level;
            if (!booths.TryGetValue(key, out var mesh))
                booths.Add(key, mesh = BuildBooth(ticket, level));
            var stand = Part(parent, mesh, V.zero);
            Part(stand, footprint, V.zero, true).localScale = new V(4.3f, 1, 4.15f);
            return stand;
        }

        Mesh BuildBooth(bool ticket, int level)
        {
            var b = builder;
            int accent = ticket ? Teal : Red;
            int trim = ticket ? Pine : 0x9C3131;
            int hardware = level == 3 ? Honey : Oak;
            b.Box(new V(0, .058f, 0), 1.42f, .116f, 1.054f, Wood);
            b.Box(new V(0, .287f, 0), 1.33f, .449f, .95f, accent);
            b.Box(new V(0, .177f, 0), 1.38f, .043f, 1, Cream);
            b.Box(new V(0, .512f, -.028f), 1.402f, .072f, .94f, Wood);
            b.Box(new V(0, .55f, .357f), 1.5f, .085f, .461f, hardware);
            b.Box(new V(0, .865f, -.456f), 1.29f, .666f, .054f, trim);
            b.Box(new V(0, .84f, -.42f), 1.106f, .499f, .026f, Cream);
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float z in new[] { .392f, -.414f })
                {
                    b.Box(new V(side * .641f, .86f, z), .085f, .777f, .09f, Wood);
                    b.Box(new V(side * .641f, .696f, z), .105f, .202f, .104f, hardware);
                }
                b.Box(new V(side * .678f, .335f, 0), .044f, .191f, .61f, Cream);
                b.Box(new V(side * .708f, .335f, 0), .023f, .124f, .53f, trim);
                b.Disc(new V(side * .525f, .083f, .49f), .115f, .043f, .12f, Wood, 8);
            }
            b.Box(new V(0, .352f, .487f), .768f, .238f, .042f, trim);
            int stars = level;
            for (int i = 0; i < stars; ++i)
            {
                float x = (i - (stars - 1) * .5f) * .214f;
                b.Box(new V(x, .352f, .523f), .04f, .168f, .023f, Honey);
                b.Box(new V(x, .352f, .523f), .145f, .045f, .023f, Honey);
            }

            // Clerk, apron, peaked cap and till.
            b.Disc(new V(-.102f, .55f, -.123f), .133f, .125f, .162f, accent, 8);
            b.Box(new V(-.102f, .641f, .006f), .149f, .133f, .027f, Snow);
            var face = new V(-.102f, .833f, -.114f);
            b.Orb(face, .153f, .151f, .154f, Skin[0]);
            b.Orb(face + new V(0, .055f, -.048f), .171f, .131f, .15f, Bark);
            b.Disc(face + V.up * .076f, .191f, .187f, .089f, accent, 10, .68f);
            b.Disc(face + new V(0, .066f, .14f), .142f, .103f, .021f, Honey);
            foreach (int side in new[] { -1, 1 })
            {
                b.Box(face + new V(side * .061f, -.016f, .132f), .023f, .046f, .018f, Navy);
                b.Orb(new V(-.102f + side * .126f, .613f, .161f), .052f, .044f, .068f, Skin[0]);
            }
            b.Box(new V(.403f, .667f, .337f), .249f, .149f, .218f, Navy);
            b.Box(new V(.403f, .686f, .451f), .181f, .059f, .022f, Aqua);
            b.Box(new V(.403f, .768f, .298f), .117f, .059f, .051f, Snow);

            // Nine alternating canvas panels with scalloped ends.
            b.Box(new V(0, 1.14f, 0), 1.41f, .068f, 1.02f, trim);
            for (int i = -4; i <= 4; i++)
            {
                float x = i * .172f;
                int color = i % 2 == 0 ? accent : Cream;
                b.Beam(new V(x, 1.395f, -.059f), new V(x, 1.151f, -.573f), .172f, .067f, color);
                b.Beam(new V(x, 1.395f, -.059f), new V(x, 1.132f, .564f), .172f, .067f, color);
                b.Box(new V(x, 1.101f, .56f), .172f, .109f, .068f, color);
                b.Orb(new V(x, 1.058f, .559f), .086f, .071f, .037f, color);
            }
            b.Box(new V(0, 1.393f, -.058f), 1.546f, .072f, .074f, hardware);

            if (ticket)
            {
                b.Box(new V(0, 1.463f, .097f), .831f, .407f, .087f, Pine);
                b.Box(new V(0, 1.463f, .145f), .737f, .325f, .037f, Honey);
                b.Box(new V(-.171f, 1.463f, .172f), .023f, .301f, .02f, Cream);
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Orb(new V(s * .368f, 1.463f, .167f), .076f, .072f, .024f, Pine);
                    b.Box(new V(.071f, 1.463f + s * .053f, .17f), .243f, .04f, .023f, Pine);
                }
                for (int j = 0; j < 3; j++)
                    b.Box(new V(-.45f + j * .029f, .61f + j * .03f, .366f), .186f, .032f, .162f, j == 1 ? Snow : Honey);
            }
            else
            {
                var cone = new V(0, 1.264f, .209f);
                b.Disc(cone, .028f, .028f, .281f, Honey, 9, 5.62f);
                b.Disc(cone + V.up * .254f, .165f, .165f, .048f, Oak, 9);
                b.Orb(cone + V.up * .368f, .185f, .167f, .175f, 0xFF91AF);
                b.Orb(cone + V.up * .472f, .12f, .115f, .119f, Snow);
                b.Orb(cone + V.up * .592f, .056f, .055f, .056f, Red);
                b.Box(new V(-.422f, .623f, .345f), .264f, .055f, .203f, Cream);
                b.Orb(new V(-.461f, .682f, .374f), .071f, .061f, .076f, Honey);
                b.Orb(new V(-.358f, .674f, .331f), .065f, .07f, .065f, Red);
            }
            if (level >= 2)
            {
                b.Box(new V(0, .817f, -.319f), 1.201f, .041f, .146f, Wood);
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int i = 0; i < 3; i++)
                        b.Disc(new V((.297f + i * .103f) * side, .833f, -.311f), .044f, .044f, .112f, i == 0 ? Aqua : i == 1 ? Red : Honey, 6);
                    b.Beam(new V(.641f * side, 1.416f, -.059f), new V(.641f * side, 1.16f, .56f), .079f, .066f, hardware);
                    b.Beam(new V(.641f * side, 1.416f, -.059f), new V(.641f * side, 1.187f, -.567f), .079f, .066f, hardware);
                    b.Orb(new V(.641f * side, 1.468f, -.052f), .093f, .091f, .091f, Honey);
                    b.Box(new V(.641f * side, 1.349f, -.045f), .04f, .246f, .04f, hardware);
                }
            }
            if (level == 3)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    b.Box(new V(.64f * side, 1.639f, -.039f), .043f, .568f, .046f, Honey);
                    b.Box(new V(.488f * side, 1.785f, -.039f), .313f, .192f, .04f, accent);
                    b.Box(new V(.488f * side, 1.785f, -.039f), .133f, .053f, .05f, Cream);
                    b.Orb(new V(.64f * side, 1.946f, -.039f), .057f, .056f, .059f, Honey);
                }
                for (int i = -3; i <= 3; i++)
                    b.Orb(new V(i * .172f, 1.109f, .596f), .035f, .035f, .031f, i % 2 == 0 ? Honey : Snow);
            }
            return b.Bake((ticket ? "Ticket booth " : "Snack stand ") + level);
        }

        internal sealed class Builder
        {
            public readonly Texture2D Palette;
            public Builder(int paletteWidth = 8)
            {
                Palette = new Texture2D(paletteWidth, 8, TextureFormat.RGBA32, false)
                {
                    name = "Visitor palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
            }
            readonly Dictionary<int, Vector2> colors = new();
            readonly List<V> points = new();
            readonly List<int> indices = new();
            readonly List<Vector2> uv = new();
            bool dirty;

            Vector2 Swatch(int rgb)
            {
                if (colors.TryGetValue(rgb, out var coord)) return coord;
                int i = colors.Count;
                if (i >= Palette.width * Palette.height) throw new InvalidOperationException("Visitor palette is full.");
                int x = i % Palette.width, y = i / Palette.width;
                Palette.SetPixel(x, y, new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
                coord = new Vector2((x + .5f) / Palette.width, (y + .5f) / Palette.height);
                colors.Add(rgb, coord);
                dirty = true;
                return coord;
            }

            void Face(int color, V a, V b, V c, V? d = null)
            {
                int i = points.Count;
                var sample = Swatch(color);
                points.Add(a); points.Add(b); points.Add(c);
                uv.Add(sample); uv.Add(sample); uv.Add(sample);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
                if (d.HasValue)
                {
                    points.Add(d.Value);
                    uv.Add(sample);
                    indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
                }
            }

            public void Box(V center, float x, float height, float depth, int color) =>
                Beam(center - V.right * (x / 2), center + V.right * (x / 2), depth, height, color);

            public Mesh Star()
            {
                V Point(int i, float size)
                {
                    float angle = i * Mathf.PI / 5;
                    float r = (i % 2 == 0 ? .29f : .15f) * size;
                    return new V(Mathf.Sin(angle) * r, Mathf.Cos(angle) * r, 0);
                }
                for (int i = 0; i < 10; i++)
                {
                    var a = Point(i, .79f);
                    var b = Point(i + 1, .79f);
                    Face(Navy, a, Point(i, 1), Point(i + 1, 1), b);
                    Face(i % 2 == 0 ? Honey : Cream, V.back * .038f, a, b);
                }
                return Bake("VIP gold star");
            }

            public void Beam(V a, V b, float width, float depth, int color)
            {
                V axis = (b - a).normalized;
                V z = V.Cross(axis, Mathf.Abs(axis.y) > .95f ? V.forward : V.up).normalized * (width / 2);
                V y = V.Cross(z, axis).normalized * (depth / 2);
                Face(color, a-y-z, a-y+z, a+y+z, a+y-z);
                Face(color, b-y-z, b+y-z, b+y+z, b-y+z);
                Face(color, a+y-z, a+y+z, b+y+z, b+y-z);
                Face(color, a-y+z, a-y-z, b-y-z, b-y+z);
                Face(color, a-y-z, a+y-z, b+y-z, b-y-z);
                Face(color, a-y+z, b-y+z, b+y+z, a+y+z);
            }

            public void Disc(V p, float rx, float rz, float height, int color, int count = 8, float taper = 1)
            {
                V top = p + V.up * height;
                V a = new V(rx, 0, 0);
                for (int i = 1; i <= count; i++)
                {
                    float angle = i * (2 * Mathf.PI / count);
                    var b = new V(rx * Mathf.Cos(angle), 0, rz * Mathf.Sin(angle));
                    Face(color, top, top + b * taper, top + a * taper);
                    if (height > 0)
                    {
                        Face(color, p + a, top + a * taper, top + b * taper, p + b);
                        Face(color, p, p + a, p + b);
                    }
                    a = b;
                }
            }

            public void Orb(V p, float rx, float ry, float rz, int color)
            {
                V a = new V(rx, 0, 0), cap = V.up * (.7071f * ry);
                for (int i = 1; i <= 8; i++)
                {
                    float angle = i * Mathf.PI / 4;
                    var b = new V(rx * Mathf.Cos(angle), 0, rz * Mathf.Sin(angle));
                    var near = p + a * .7071f;
                    var far = p + b * .7071f;
                    Face(color, p + V.up * ry, far + cap, near + cap);
                    Face(color, p + a, near + cap, far + cap, p + b);
                    Face(color, p + a, p + b, far - cap, near - cap);
                    Face(color, p - V.up * ry, near - cap, far - cap);
                    a = b;
                }
            }

            public Mesh Bake(string name)
            {
                if (dirty) { Palette.Apply(false, false); dirty = false; }
                var mesh = new Mesh { name = name };
                if (points.Count > ushort.MaxValue) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(points);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                points.Clear(); indices.Clear(); uv.Clear();
                return mesh;
            }
        }
    }
}
