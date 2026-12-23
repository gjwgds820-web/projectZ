using System;
using UnityEngine;
using Object = UnityEngine.Object;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooOfficeRoom
    {
        internal const float WorkChairZ = -.56f, LoungeSeatY = .47f;

        // One set of meshes per room, also usable by the product icon camera.
        // The moving chairs and the keepers use the same local seating anchors.
        public sealed class FurnitureArt : IDisposable
        {
            const int Ink = 0x203C50, Steel = 0x426170, Pine = 0x1F655E, Teal = 0x378E84;
            const int Mint = 0x87CCAE, Birch = 0xE3AE71, Oak = 0xB56D42, Ivory = 0xFFEDCB;
            const int Paper = 0xFFFBEB, Stone = 0xC6D7D5, Honey = 0xF7B744, Coral = 0xE47750;
            readonly Texture2D palette;
            readonly Material finish;
            readonly Mesh workstation, table, chair;

            public FurnitureArt()
            {
                var b = new ZooGuestArt.Builder();
                palette = b.Palette;
                palette.name = "Staff furniture swatches";
                finish = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                    { name = "Staff furniture", enableInstancing = true };
                finish.SetTexture("_BaseMap", palette);
                finish.SetFloat("_Smoothness", .10f);
                workstation = BuildWorkstation(b);
                table = BuildTable(b);
                chair = BuildChair(b);
            }

            internal GameObject Create(StaffFurniture item, Transform parent)
            {
                var mesh = item switch
                {
                    StaffFurniture.MeetingTable => table,
                    StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2 => chair,
                    _ => workstation
                };
                var group = Draw(parent, item.ToString(), mesh, finish);
                if (mesh == workstation)
                {
                    var models = Models;
                    Model(group, models.chair, models.atlas, new V(0, 0, WorkChairZ), 0, new V(.66f, 1.12f, .74f));
                }
                return group.gameObject;
            }

            public void Dispose()
            {
                void Release(Object resource)
                {
                    if (!resource) return;
                    if (Application.isPlaying) Object.Destroy(resource);
                    else Object.DestroyImmediate(resource);
                }
                Release(workstation);
                Release(table);
                Release(chair);
                Release(finish);
                Release(palette);
            }

            static Mesh BuildWorkstation(ZooGuestArt.Builder b)
            {
                // Steel feet, rolling file cabinet, ash desktop and acoustic screens.
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = s * 1.02f;
                    b.Box(new V(x, .045f, .32f), .13f, .09f, .94f, Steel);
                    b.Box(new V(x, .37f, .41f), .103f, .71f, .19f, Stone);
                    b.Box(new V(x, .68f, .32f), .13f, .07f, .94f, Steel);
                    b.Box(new V(s*1.095f, 1.018f, .465f), .085f, .55f, .86f, Teal);
                    b.Box(new V(s*1.095f, 1.293f, .465f), .09f, .036f, .86f, Mint);
                }
                b.Box(new V(0, .495f, .80f), 2.08f, .42f, .073f, Steel);
                b.Box(new V(0, 1.073f, .85f), 2.14f, .615f, .087f, Pine);
                b.Box(new V(0, 1.08f, .799f), 2.108f, .55f, .026f, Teal);
                b.Box(new V(0, 1.39f, .85f), 2.14f, .049f, .096f, Mint);
                b.Box(new V(-.681f, .058f, .32f), .433f, .116f, .643f, Steel);
                b.Box(new V(-.681f, .379f, .32f), .515f, .593f, .759f, Stone);
                for (int i = 0; i < 3; ++i)
                {
                    float y = .186f + .19f*i;
                    b.Box(new V(-.681f, y, -.079f), .49f, .171f, .044f, Paper);
                    b.Box(new V(-.681f, y+.025f, -.115f), .179f, .032f, .039f, Steel);
                }
                b.Box(new V(0, .737f, .296f), 2.255f, .071f, 1.06f, Birch);
                b.Box(new V(0, .783f, .296f), 2.255f, .027f, 1.06f, Ivory);

                // Thin monitor, dashboard with a weekly chart, and input devices.
                b.Box(new V(0, .82f, .461f), .448f, .044f, .289f, Steel);
                b.Box(new V(0, .946f, .494f), .109f, .241f, .084f, Steel);
                b.Box(new V(0, 1.24f, .452f), 1.036f, .592f, .078f, Ink);
                b.Box(new V(0, 1.253f, .41f), .948f, .489f, .015f, 0x3C7DA0);
                b.Box(new V(0, 1.45f, .398f), .947f, .09f, .014f, 0xA2E7E8);
                b.Box(new V(-.23f, 1.45f, .387f), .408f, .035f, .013f, Paper);
                b.Box(new V(-.354f, 1.207f, .398f), .233f, .39f, .013f, Steel);
                for (int i = 0; i < 3; ++i)
                    b.Box(new V(-.354f, 1.322f-.08f*i, .387f), .16f, .033f, .016f, i == 0 ? Honey : Stone);
                for (int i = 0; i < 6; ++i)
                {
                    float h = .081f + i * .036f + (i % 2) * .04f;
                    b.Box(new V(-.137f+i*.103f, 1.045f+h*.5f, .395f), .066f, h, .022f, i == 5 ? Honey : Mint);
                }
                b.Box(new V(0, .81f, -.044f), .628f, .027f, .257f, Ink);
                for (int row = 0; row < 3; row++)
                    b.Box(new V(0, .827f, -.117f + row*.074f), row == 0 ? .29f : .562f,
                        .014f, .039f, row == 0 ? Stone : 0x92A4AD);
                b.Box(new V(.514f, .802f, .013f), .274f, .01f, .334f, Mint);
                b.Orb(new V(.505f, .835f, .016f), .064f, .049f, .106f, Ink);

                // Spine labels, divider notes and a small pencil cup at each desk.
                for (int i = 0; i < 3; ++i)
                {
                    float x = -.931f + i*.129f;
                    float h = .39f + (i%2)*.075f;
                    b.Box(new V(x, .797f+h*.5f, .53f), .117f, h, .356f, i == 0 ? Honey : i == 1 ? Coral : Ink);
                    b.Box(new V(x, .907f, .342f), .077f, .119f, .023f, Paper);
                }
                b.Box(new V(.727f, 1.229f, .777f), .22f, .194f, .023f, Honey);
                b.Box(new V(.901f, 1.126f, .757f), .154f, .147f, .023f, Paper);
                b.Disc(new V(.887f, .797f, .204f), .114f, .114f, .205f, Teal, 10);
                b.Disc(new V(.887f, 1.002f, .204f), .091f, .091f, 0, Pine, 10);
                for (int i = -1; i <= 1; i++)
                    b.Beam(new V(.887f+i*.037f, .999f, .204f), new V(.887f+i*.079f, 1.147f+i*.044f, .204f),
                        .034f, .033f, i == 0 ? Coral : Honey);
                return b.Bake("Office workstation");
            }

            static Mesh BuildTable(ZooGuestArt.Builder b)
            {
                // A two-place break table with a rounded edge and open knee space.
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = s * .73f;
                    b.Box(new V(x, .042f, 0), .153f, .083f, .936f, Pine);
                    b.Box(new V(x, .349f, 0), .122f, .69f, .217f, Teal);
                    b.Box(new V(x, .671f, 0), .143f, .075f, .87f, Pine);
                }
                b.Box(new V(0, .635f, 0), 1.46f, .111f, .104f, Pine);
                void Top(float y, float thickness, int tint)
                {
                    b.Box(new V(0, y + thickness*.5f, 0), 1.735f, thickness, 1.08f, tint);
                    for (int s = -1; s <= 1; s += 2)
                        b.Disc(new V(.864f*s, y, 0), .18f, .54f, thickness, tint, 20);
                }
                Top(.698f, .081f, Oak);
                Top(.779f, .028f, Ivory);
                return b.Bake("Break table");
            }

            static Mesh BuildChair(ZooGuestArt.Builder b)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    for (int end = -1; end <= 1; end += 2)
                        b.Beam(new V(s*.27f, 0, end*.266f), new V(s*.222f, .39f, end*.213f), .067f, .071f, Oak);
                    b.Beam(new V(s*.222f, .364f, -.213f), new V(s*.224f, .933f, -.309f), .067f, .074f, Oak);
                }
                b.Box(new V(0, .354f, 0), .561f, .077f, .528f, Birch);
                b.Box(new V(0, LoungeSeatY-.048f, 0), .602f, .096f, .559f, Teal);
                b.Box(new V(0, .828f, -.304f), .633f, .332f, .097f, Pine);
                b.Box(new V(0, .831f, -.242f), .575f, .274f, .059f, Mint);
                b.Box(new V(0, .999f, -.304f), .638f, .036f, .102f, Birch);
                return b.Bake("Lounge chair");
            }
        }
    }
}
