using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooGuestArt
    {
        enum Prop { Camera, Flash, Heart, Drink, Cone, Bag, Stool }
        readonly Mesh[] props = new Mesh[(int)Prop.Stool + 1];

        void BuildProps()
        {
            var b = builder;
            b.Box(V.zero, .235f, .136f, .085f, Navy);
            b.Box(V.up * .067f, .091f, .044f, .07f, Navy);
            b.Box(new V(.074f, .07f, 0), .036f, .028f, .048f, Red);
            b.Box(V.back * .043f, .15f, .086f, .016f, Aqua);
            b.Orb(V.forward * .054f, .072f, .066f, .045f, Cream);
            b.Orb(V.forward * .081f, .056f, .056f, .046f, Pine);
            b.Orb(V.forward * .11f, .034f, .034f, .026f, Aqua);
            props[(int)Prop.Camera] = b.Bake("Visitor camera");

            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * .25f;
                var ray = new V(Mathf.Cos(angle), Mathf.Sin(angle), 0) * ((i & 1) == 0 ? .25f : .17f);
                b.Beam(-ray, ray, .035f, .035f, i % 2 == 0 ? Snow : Honey);
            }
            b.Orb(V.zero, .113f, .113f, .11f, Snow);
            props[(int)Prop.Flash] = b.Bake("Shutter sparkle");

            const int rose = 0xF83A60;
            for (int side = -1; side <= 1; side += 2)
            {
                b.Orb(new V(.086f * side, .051f, 0), .115f, .113f, .072f, rose);
                b.Beam(new V(.117f * side, .035f, 0), new V(0, -.108f, 0), .085f, .136f, rose);
            }
            b.Orb(new V(-.104f, .086f, -.062f), .026f, .019f, .017f, Snow);
            props[(int)Prop.Heart] = b.Bake("Delight");

            b.Disc(V.down * .085f, .057f, .057f, .155f, Teal, 8, 1.24f);
            b.Disc(V.down * .02f, .068f, .068f, .045f, Cream);
            b.Disc(V.up * .068f, .079f, .079f, .025f, Snow);
            b.Beam(V.up * .085f, new V(-.035f, .17f, -.028f), .02f, .02f, Red);
            props[(int)Prop.Drink] = b.Bake("Juice cup");

            b.Disc(V.down * .089f, .022f, .022f, .163f, Oak, 8, 3.3f);
            b.Orb(V.up * .083f, .082f, .074f, .078f, 0xFF91AF);
            b.Orb(V.up * .138f, .053f, .047f, .05f, Snow);
            props[(int)Prop.Cone] = b.Bake("Ice cream");

            b.Box(V.down * .132f, .174f, .174f, .114f, Honey);
            b.Box(V.down * .132f, .039f, .179f, .12f, Red);
            for (int side = -1; side <= 1; side += 2)
                b.Beam(new V(side * .058f, -.045f, 0), V.up * .013f, .018f, .018f, Cream);
            props[(int)Prop.Bag] = b.Bake("Souvenir");

            for (int side = -1; side <= 1; side += 2)
            {
                float x = .138f * side;
                b.Beam(new V(x, 0, -.105f), new V(x, .18f, .097f), .033f, .029f, Wood);
                b.Beam(new V(x, 0, .105f), new V(x, .18f, -.097f), .033f, .029f, Oak);
                b.Orb(new V(x, .09f, 0), .02f, .021f, .021f, Honey);
            }
            b.Box(V.up * .189f, .337f, .034f, .227f, Teal);
            b.Box(V.up * .181f, .181f, .038f, .229f, Cream);
            props[(int)Prop.Stool] = b.Bake("Folding stool");
        }

        // Two extra slots after the limbs. Props are allocated only on first use
        // and share meshes across guests. Feed pellets remain independent in world space.
        void ShowProp(Transform body, Prop kind, V position, Quaternion rotation, float scale, int slot = 4)
        {
            if (scale <= .002f)
            {
                HideProps(body, slot);
                return;
            }
            var mesh = props[(int)kind];
            Transform prop;
            if (body.childCount > slot)
            {
                prop = body.GetChild(slot);
                var filter = prop.GetComponent<MeshFilter>();
                if (filter.sharedMesh != mesh) filter.sharedMesh = mesh;
                if (!prop.gameObject.activeSelf) prop.gameObject.SetActive(true);
            }
            else prop = Part(body, mesh, position);
            prop.SetLocalPositionAndRotation(position, rotation);
            prop.localScale = V.one * scale;
        }

        static void HideProps(Transform body, int from = 4)
        {
            for (int i = from; i < body.childCount; i++)
            {
                var prop = body.GetChild(i).gameObject;
                if (prop.activeSelf) prop.SetActive(false);
            }
        }

        static float Ease(float phase, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, phase));

        static V PointArm(Transform body, int side, V direction, float progress)
        {
            var arm = body.GetChild(side < 0 ? 2 : 3);
            arm.localRotation = Quaternion.Slerp(arm.localRotation,
                Quaternion.FromToRotation(V.down, direction), progress);
            return arm.localPosition + arm.localRotation * (V.down * .226f);
        }

        internal void WatchPose(Transform guest, ZooReaction action, float phase, float shutter,
            Quaternion view, bool leader)
        {
            var body = guest.GetChild(0);
            float raise = Ease(phase, .06f, .3f) * (1 - Ease(phase, .69f, .93f));
            if (action == ZooReaction.Photo)
            {
                body.localRotation = Quaternion.Euler(4 * raise, 0, 0);
                var direction = new V(-.055f, .119f, .185f);
                var right = PointArm(body, 1, direction, raise);
                var left = PointArm(body, -1, V.Reflect(direction, V.right), raise);
                V camera = (right + left) * .5f + new V(0, .046f, .047f);
                ShowProp(body, Prop.Camera, camera, Quaternion.identity, raise);
                float flash = Ease(phase, shutter - .02f, shutter) * (1 - Ease(phase, shutter, shutter + .094f));
                ShowProp(body, Prop.Flash, camera + new V(.04f, .133f, .121f),
                    Quaternion.Inverse(body.rotation) * view, flash, 5);
            }
            else if (action == ZooReaction.Cheer)
            {
                float wave = Mathf.Sin(phase * Mathf.PI * 8);
                float hop = Mathf.Max(0, wave) * raise;
                body.localPosition = V.up * (hop * (leader ? .063f : .11f));
                body.localRotation = Quaternion.Euler(-4 * raise, 0, 5 * raise * wave);
                PointArm(body, 1, new V(.61f + wave * .28f, .8f, .34f), raise);
                PointArm(body, -1, new V(-.65f + wave * .28f, .76f, .34f), raise);
                if (leader)
                    ShowProp(body, Prop.Heart, V.up * (1.19f + phase * .52f),
                        Quaternion.Inverse(body.rotation) * view, raise);
            }
            else
            {
                body.localRotation = Quaternion.Euler(6 * raise, -8 * raise, 0);
                PointArm(body, -1, new V(.1f, .11f, .95f), raise);
            }
        }

        internal void EnjoyPose(Transform guest, ZooKioskKind kind, float phase, bool seated)
        {
            var body = guest.GetChild(0);
            float raise = Ease(phase, 0, .23f) * (1 - Ease(phase, .75f, 1));
            if (kind == ZooKioskKind.Rest)
            {
                if (seated)
                {
                    // Keep the folding seat flat on the paving as the hips settle.
                    float open = Ease(phase, 0, .10f) * (1 - Ease(phase, .90f, 1));
                    float sit = Ease(phase, .10f, .32f) * (1 - Ease(phase, .68f, .90f));
                    float pitch = 55 * sit;
                    float rad = pitch * Mathf.Deg2Rad;
                    float drop = .335f * (1 - Mathf.Cos(rad)) - .055f * Mathf.Sin(rad);
                    body.localPosition = V.down * drop;
                    for (int i = 0; i < 2; i++)
                        body.GetChild(i).localRotation = Quaternion.Euler(-pitch, 0, 0);
                    PointArm(body, -1, new V(-.14f, -.81f, .55f), sit);
                    PointArm(body, 1, new V(.14f, -.81f, .55f), sit);
                    ShowProp(body, Prop.Stool, V.up * drop + V.back * (.045f + .28f * (1 - open)),
                        Quaternion.identity, open);
                    return;
                }
                // Stretch under the canopy without stepping off the paved shoulder.
                body.localRotation = Quaternion.Euler(-8 * raise, 0, Mathf.Sin(phase * 6.28f) * 9 * raise);
                PointArm(body, -1, new V(-.45f, .9f, -.12f), raise);
                PointArm(body, 1, new V(.45f, .9f, -.12f), raise);
                return;
            }
            if (kind == ZooKioskKind.Gift)
            {
                var hand = PointArm(body, 1, new V(.23f, -.45f, .96f), raise);
                ShowProp(body, Prop.Bag, hand, Quaternion.Euler(0, 17, 0), raise);
                return;
            }
            float sip = Ease(phase, .24f, .41f) * (1 - Ease(phase, .61f, .74f));
            body.localRotation = Quaternion.Euler(-6 * sip, 0, 0);
            var palm = PointArm(body, 1, new V(-.11f, -.082f + sip * .11f, .225f), raise);
            bool drink = kind == ZooKioskKind.Juice;
            ShowProp(body, drink ? Prop.Drink : Prop.Cone, palm + V.forward * .045f,
                Quaternion.Euler((drink ? -16 : -22) * sip, 0, 9 * sip), raise);
        }
    }
}
