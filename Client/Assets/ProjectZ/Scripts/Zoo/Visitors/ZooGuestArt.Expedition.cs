using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooGuestArt
    {
        Mesh expeditionBody, expeditionHead, expeditionArm, expeditionScarf;

        // Use the same faceted meshes and material as the park's visitors.
        // The high forehead goggles and red scarf read from the 45-degree map camera.
        internal Transform ExpeditionHero(Transform deck, out Transform head, out Transform arm, out Transform scarf)
        {
            if (!expeditionBody) BuildExpeditionArt();
            var hero = Part(deck, expeditionBody, new V(-1.35f, .872f, -.21f));
            hero.localRotation = Quaternion.Euler(0, 161, 0);
            hero.localScale = V.one * 1.14f;
            head = Part(hero, expeditionHead, new V(0, 1.17f, .02f));
            arm = Part(hero, expeditionArm, new V(.216f, .799f, 0));
            scarf = Part(hero, expeditionScarf, new V(.142f, .926f, -.126f));
            var shadow = Part(hero, footprint, V.zero, true);
            shadow.localScale = new V(1.78f, 1, 1.48f);
            return hero;
        }

        void ReleaseExpeditionArt()
        {
            if (expeditionBody) Object.Destroy(expeditionBody);
            if (expeditionHead) Object.Destroy(expeditionHead);
            if (expeditionArm) Object.Destroy(expeditionArm);
            if (expeditionScarf) Object.Destroy(expeditionScarf);
        }

        void BuildExpeditionArt()
        {
            var b = builder;
            const int leather = 0x935038, brass = 0xE39025, straw = 0xFFD278;
            // Staggered boots, rolled sleeves, leather belt and a rolled bed on the pack.
            for (int side = -1; side <= 1; side += 2)
            {
                var boot = new V(side*.131f, 0, side*.062f);
                b.Disc(boot + V.forward*.048f, .103f, .142f, .048f, Navy);
                b.Disc(boot + V.up*.043f, .098f, .099f, .173f, leather);
                b.Orb(boot + new V(0, .085f, .087f), .103f, .070f, .115f, Wood);
                b.Disc(boot + V.up*.174f, .109f, .109f, .044f, Oak);
                b.Beam(boot + V.up*.21f, new V(side*.097f, .49f, 0), .156f, .18f, Navy);
                b.Box(new V(side*.153f, .741f, .108f), .052f, .315f, .072f, leather);
                b.Box(new V(side*.153f, .751f, .154f), .066f, .056f, .019f, Honey);
            }
            b.Disc(V.up*.407f, .213f, .146f, .435f, Teal, 10, 1.07f);
            b.Disc(V.up*.493f, .225f, .159f, .091f, Wood, 10);
            b.Box(new V(0,.54f,.161f),.129f,.088f,.038f,Honey);
            b.Box(new V(0,.54f,.185f),.074f,.042f,.016f,Bark);
            b.Box(new V(.216f,.477f,.018f),.115f,.159f,.216f,leather);
            b.Box(new V(.225f,.521f,.119f),.111f,.071f,.042f,Oak);
            b.Box(new V(0,.67f,-.187f),.49f,.421f,.21f,Wood);
            b.Box(new V(0,.70f,-.296f),.421f,.238f,.078f,Oak);
            b.Beam(new V(-.32f,.843f,-.235f),new V(.32f,.843f,-.235f),.158f,.15f,Pine);
            for (int side = -1; side <= 1; side += 2)
                b.Box(new V(side*.17f,.843f,-.235f),.052f,.161f,.173f,Honey);
            b.Disc(V.up*.829f, .25f,.198f,.107f, Red,12,.89f);
            b.Beam(new V(-.16f,.884f,.125f),new V(.04f,.724f,.171f), .083f,.123f, Red);
            b.Orb(new V(.102f,.835f,.175f),.072f,.065f,.038f,Honey);

            // The non-waving hand carries two coiled loops with a bound free end.
            b.Beam(new V(-.18f,.806f,0),new V(-.294f,.614f,.067f),.169f,.178f,Teal);
            b.Beam(new V(-.274f,.656f,.05f),new V(-.304f,.601f,.074f),.186f,.181f,Cream);
            b.Beam(new V(-.294f,.614f,.067f),new V(-.305f,.585f,.246f),.133f,.136f,Skin[0]);
            b.Orb(new V(-.314f,.592f,.258f),.086f,.083f,.087f,leather);
            for (int coil=0; coil<2; coil++)
            {
                V Point(int step)
                {
                    float a = step * Mathf.PI / 8;
                    return new V(-.293f + (.166f-.032f*coil)*Mathf.Sin(a),
                        .459f+(.208f-.029f*coil)*Mathf.Cos(a),.298f+.038f*coil);
                }
                for (int i=0; i<16; i++)
                    b.Beam(Point(i), Point(i+1), .042f, .042f, i%3==0 ? brass : straw);
            }
            b.Box(new V(-.29f,.633f,.334f),.117f,.106f,.078f,Bark);
            b.Beam(new V(-.195f,.608f,.305f),new V(-.105f,.29f,.286f),.035f,.035f,Honey);
            expeditionBody = b.Bake("Expedition hero");

            // Articulated greeting and separate wind-blown scarf tails.
            b.Disc(V.down*.19f,.103f,.102f,.206f,Teal,8,.9f);
            b.Orb(V.zero,.102f,.091f,.099f,Teal);
            b.Disc(V.down*.221f,.111f,.111f,.069f,Cream);
            b.Disc(V.down*.37f,.073f,.073f,.16f,Skin[0]);
            b.Disc(V.down*.416f,.097f,.095f,.105f,leather);
            b.Disc(V.down*.343f,.101f,.101f,.033f,Honey);
            b.Orb(V.down*.47f,.092f,.111f,.071f,Skin[0]);
            b.Orb(new V(-.073f,-.439f,.018f),.047f,.064f,.055f,Skin[0]);
            expeditionArm = b.Bake("Greeting");
            b.Beam(V.zero,new V(.32f,-.11f,-.196f),.083f,.128f,Red);
            b.Beam(new V(.29f,-.097f,-.189f),new V(.554f,-.044f,-.28f),.065f,.126f,Red);
            b.Beam(V.zero,new V(.408f,-.259f,-.157f),.066f,.097f,0xB9382A);
            expeditionScarf = b.Bake("Red scarf");

            // Head is built at its own pivot, tilted up towards the player on arrival.
            b.Orb(V.zero,.291f,.27f,.265f,Skin[0]);
            b.Orb(new V(0,.087f,-.078f),.317f,.262f,.276f,Hair[0]);
            for (int side=-1;side<=1;side+=2)
            {
                b.Orb(new V(side*.281f,-.027f,.013f),.053f,.068f,.05f,Skin[0]);
                b.Orb(new V(side*.253f,.04f,.078f),.054f,.113f,.085f,Hair[0]);
                b.Orb(new V(side*.104f,.002f,.236f),.031f,.046f,.023f,Navy);
                b.Orb(new V(side*.108f,.023f,.253f),.012f,.014f,.011f,Snow);
                b.Orb(new V(side*.159f,-.058f,.196f),.039f,.021f,.019f,Blush);
                b.Beam(new V(0,-.103f,.228f),new V(side*.062f,-.078f,.23f),.022f,.018f,Bark);
            }
            b.Disc(V.up*.112f,.405f,.393f,.038f,brass,16,1.04f);
            b.Disc(V.up*.148f,.425f,.414f,.032f,straw,16,.96f);
            b.Disc(V.up*.17f,.318f,.305f,.216f,Honey,12,.765f);
            b.Disc(V.up*.382f,.246f,.236f,.046f,straw,12,.69f);
            b.Disc(V.up*.192f,.32f,.307f,.097f,leather,12,.90f);
            b.Beam(new V(-.155f,.293f,.279f),new V(.155f,.293f,.279f),.06f,.056f,Navy);
            for (int side=-1;side<=1;side+=2)
            {
                var lens = new V(side*.123f,.296f,.276f);
                b.Orb(lens,.116f,.113f,.074f,Navy);
                b.Orb(lens+V.forward*.036f,.091f,.089f,.054f,Teal);
                b.Orb(lens+V.forward*.06f,.074f,.072f,.043f,Aqua);
                b.Orb(lens+new V(.025f,.02f,.097f),.023f,.023f,.012f,Snow);
            }
            expeditionHead = b.Bake("Trail goggles");
        }
    }
}
