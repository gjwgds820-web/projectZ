using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooOfficeRoom
    {
        // One floor anchor for picking, framing, the locked mat and the active station.
        public static V IncubatorPosition(int slot) => new V(-5.25f, 0, (1 - slot) * 4.45f);

        readonly MeshFilter[] incubatorBases = new MeshFilter[ZooIncubator.MaxCount];
        readonly MeshFilter[] incubatorEggs = new MeshFilter[ZooIncubator.MaxCount];
        Mesh warmer, vacantMat, lockedMat, warmingEgg, readyEgg;

        void BuildIncubators(ZooGuestArt.Builder builder)
        {
            warmer = BuildWarmer(builder);
            vacantMat = BuildVacantMat(builder, false);
            lockedMat = BuildVacantMat(builder, true);
            warmingEgg = BuildShell(builder, false);
            readyEgg = BuildShell(builder, true);
            for (int i = 0; i < incubatorBases.Length; ++i)
            {
                var station = Draw(root, $"Incubator {i + 1}", vacantMat, paint, false);
                station.localPosition = IncubatorPosition(i);
                var egg = Draw(station, "Egg", warmingEgg, paint, false);
                egg.gameObject.SetActive(false);
                incubatorBases[i] = station.GetComponent<MeshFilter>();
                incubatorEggs[i] = egg.GetComponent<MeshFilter>();
            }
        }

        void RefreshIncubators(ZooState data, long now)
        {
            var mat = data.PlacedIncubators >= data.IncubatorLimit ? lockedMat : vacantMat;
            for (int i = 0; i < incubatorBases.Length; ++i)
            {
                var machine = data.IncubatorAt(i);
                var model = machine == null ? mat : warmer;
                if (incubatorBases[i].sharedMesh != model) incubatorBases[i].sharedMesh = model;
                var egg = incubatorEggs[i];
                bool occupied = machine != null && machine.Occupied;
                if (egg.gameObject.activeSelf != occupied) egg.gameObject.SetActive(occupied);
                if (!occupied) continue;
                var shellMesh = machine.Ready(now) ? readyEgg : warmingEgg;
                if (egg.sharedMesh != shellMesh) egg.sharedMesh = shellMesh;
            }
        }

        void DisposeIncubators()
        {
            Object.Destroy(warmer);
            Object.Destroy(vacantMat);
            Object.Destroy(lockedMat);
            Object.Destroy(warmingEgg);
            Object.Destroy(readyEgg);
        }

        static Mesh BuildVacantMat(ZooGuestArt.Builder b, bool locked)
        {
            const int Deep = 0x29917D, White = 0xFFFAEC;
            int trim = locked ? 0x8BAFAE : 0x86CDBB;
            b.Disc(new V(0,.003f,0), 2.1f, 1.59f, .018f, trim, 32);
            b.Disc(new V(0,.021f,0), 2.03f, 1.52f, .008f, locked ? 0xC7DCD8 : 0xDAF6EE, 32);
            for (int i = 0; i < 24; i++)
            {
                V Stitch(float t) => new V(1.88f*Mathf.Cos(t), .033f, 1.39f*Mathf.Sin(t));
                float a = i * Mathf.PI / 12;
                b.Beam(Stitch(a-.075f), Stitch(a+.075f), .064f, .006f, trim);
            }
            b.Disc(new V(0,.03f,0), .735f, .735f, .034f, trim, 24);
            b.Disc(new V(0,.064f,0), .657f, .657f, .009f, White, 24);
            if (locked)
            {
                const int Slate = 0x587978;
                // The lock sits flat on the mat, facing the office camera.
                V Arch(float a) => new V(.222f*Mathf.Cos(a), .094f, .16f+.225f*Mathf.Sin(a));
                for (int i = 0; i < 8; ++i)
                    b.Beam(Arch(i*Mathf.PI/8), Arch((i+1)*Mathf.PI/8), .111f, .038f, Slate);
                for (int side = -1; side <= 1; side += 2)
                    b.Box(new V(side*.222f,.094f,.115f), .111f, .038f, .132f, Slate);
                b.Box(new V(0,.102f,-.13f), .735f, .053f, .48f, Slate);
                b.Disc(new V(0,.13f,-.086f), .085f, .085f, .015f, White);
                b.Box(new V(0,.142f,-.18f), .075f, .018f, .15f, White);
                return b.Bake("Incubator placement limit");
            }
            b.Box(new V(0,.085f,0), .83f, .024f, .208f, Deep);
            b.Box(new V(0,.086f,0), .208f, .026f, .83f, Deep);
            return b.Bake("Available incubator space");
        }

        // A broad base and a narrowing cap read as an egg even at whole-room zoom.
        // Once either finish line is met the cap parts along a luminous zigzag seam.
        static Mesh BuildShell(ZooGuestArt.Builder b, bool ready)
        {
            const int Ivory = 0xFFFAEC, Cream = 0xFFF1CC, Honey = 0xFFD257, Light = 0xFFF7AC;
            const int Teal = 0x239687, Mint = 0x80DABE, Amber = 0xE79C42;
            var centre = new V(.085f, 0, -.095f);
            var cap = centre + (ready ? new V(.061f, .153f, 0) : V.zero);
            void Layer(V origin, float y, float lower, float upper, float height, int shade) =>
                b.Disc(origin + V.up*y, lower, lower, height, shade, 16, upper/lower);
            b.Disc(centre + V.up*.892f, .47f, .44f, 0, Amber, 18);
            Layer(centre, .893f, .182f, .313f, .074f, Cream);
            Layer(centre, .967f, .313f, .402f, .117f, Cream);
            Layer(centre, 1.084f, .402f, .447f, .186f, Ivory);
            Layer(cap, 1.270f, .447f, .425f, .194f, Ivory);
            Layer(cap, 1.464f, .425f, .342f, .196f, Ivory);
            Layer(cap, 1.660f, .342f, .246f, .134f, Ivory);
            Layer(cap, 1.794f, .246f, .144f, .076f, Ivory);
            Layer(cap, 1.870f, .144f, .046f, .031f, Ivory);

            void Spot(V origin, float angle, float y, float r, float size, int rgb) =>
                b.Orb(origin + new V(Mathf.Sin(angle)*r, y, -Mathf.Cos(angle)*r),
                    size, size*1.05f, size, rgb);
            Spot(centre, -.26f, 1.137f, .352f, .105f, Teal);
            Spot(centre, .83f, 1.165f, .360f, .1f, Mint);
            Spot(cap, -.48f, 1.495f, .362f, .105f, Mint);
            Spot(cap, .31f, 1.541f, .311f, .136f, Teal);
            Spot(cap, .74f, 1.674f, .302f, .073f, Mint);
            Spot(cap, 1.30f, 1.425f, .373f, .103f, Teal);
            if (ready)
            {
                Layer(centre, 1.269f, .434f, .382f, .158f, Light);
                V Crack(int step)
                {
                    float a = step * Mathf.PI / 8;
                    var offset = (step & 1) == 0 ? centre : cap;
                    return offset + new V(.458f*Mathf.Sin(a), 1.270f, -.458f*Mathf.Cos(a));
                }
                for (int i = 0; i < 16; i++)
                    b.Beam(Crack(i), Crack(i + 1), .046f, .05f, Honey);
                void Spark(V p, float size)
                {
                    b.Orb(p, size*.38f, size, size*.38f, Honey);
                    b.Orb(p, size*.83f, size*.31f, size*.29f, Light);
                }
                Spark(centre + new V(.7f, 2.05f, -.04f), .31f);
                Spark(centre + new V(.94f, 1.72f, -.08f), .17f);
                Spark(centre + new V(-.59f, 1.61f, -.24f), .19f);
            }
            return b.Bake(ready ? "Hatch ready" : "Warming speckled egg");
        }
    }
}
