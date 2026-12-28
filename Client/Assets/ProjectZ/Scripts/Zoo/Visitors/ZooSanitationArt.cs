using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooGuestArt
    {
        Mesh recycling, droppedCup, cargoDeck, fishTank;

        // Clear, open deck. Low rails keep the animal visible from the map camera.
        internal void AddCargoDeck(Transform parent, bool aquatic)
        {
            if (!cargoDeck)
            {
                var b = builder;
                // Use two bare hulls so the seats and barrels of the passenger boat
                // cannot poke through the floor. Bow and stern have a white waterline.
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = side*.74f;
                    b.Disc(new V(0,-.25f,z),2.5f,.58f,.65f,Wood,12,1.17f);
                    b.Disc(new V(0,.12f,z),2.82f,.67f,.10f,Cream,12,1.025f);
                    b.Disc(new V(0,.4f,z),2.94f,.71f,.18f,Teal,12);
                    b.Disc(new V(0,.58f,z),2.96f,.73f,.05f,Honey,12);
                    b.Disc(new V(0,.63f,z),2.72f,.59f,.02f,Oak,12);
                }
                b.Box(new V(0,.69f,0),4.42f,.22f,2.67f,Teal);
                for (int i = -6; i <= 6; ++i)
                    b.Box(new V(i*.337f,.82f,0),.327f,.09f,2.53f,i%2 == 0 ? Oak : 0xE4A55F);
                foreach (int side in new[] { -1,1 })
                {
                    foreach (float z in new[] { -1.24f,1.24f })
                    {
                        b.Disc(new V(side*2.08f,.82f,z),.1f,.1f,.62f,Pine);
                        b.Disc(new V(side*2.08f,1.44f,z),.12f,.12f,.08f,Honey);
                    }
                    b.Box(new V(side*2.08f,1.29f,0),.1f,.1f,2.51f,Cream);
                    b.Box(new V(0,side > 0 ? 1.25f : .99f,side*1.24f),4.17f,.08f,.08f,Cream);
                    b.Box(new V(0,.68f,side*1.34f),4.26f,.075f,.04f,Honey);
                }
                // Supply crate at the stern.
                b.Box(new V(-1.73f,1.14f,.56f),.60f,.55f,.68f,Wood);
                b.Box(new V(-1.73f,1.44f,.56f),.66f,.09f,.75f,Honey);
                b.Box(new V(-1.73f,1.18f,.56f),.14f,.62f,.7f,Cream);
                cargoDeck = b.Bake("Animal carrier deck");
            }
            Part(parent, cargoDeck, V.zero);
            if (aquatic)
            {
                if (!fishTank)
                {
                    var b = builder;
                    b.Disc(new V(.18f,.86f,0),1.54f,.98f,.57f,Pine,20,1.06f);
                    b.Disc(new V(.18f,1.36f,0),1.69f,1.095f,.13f,Cream,20);
                    b.Disc(new V(.18f,1.49f,0),1.55f,.98f,.02f,Aqua,20);
                    b.Disc(new V(.18f,1.512f,0),1.29f,.78f,0,Teal,20);
                    b.Orb(new V(1.3f,1.54f,.31f),.13f,.04f,.07f,Snow);
                    b.Orb(new V(1.46f,1.55f,.09f),.07f,.05f,.06f,Snow);
                    fishTank = b.Bake("Transport pool");
                }
                Part(parent, fishTank, V.zero);
                return;
            }
            var shade = Part(parent, footprint, new V(0,.88f,0), true);
            shade.localScale = new V(1.55f,1,1.31f);
        }
        internal Transform StreetObject(Transform parent, bool bin)
        {
            var b = builder;
            if (bin && !recycling)
            {
                b.Disc(new V(0,.012f,0),.42f,.42f,.085f,Pine,12);
                b.Disc(new V(0,.08f,0),.33f,.33f,.77f,Teal,12,1.13f);
                b.Disc(new V(0,.82f,0),.425f,.425f,.09f,Honey,12);
                b.Disc(new V(0,.91f,0),.41f,.41f,.11f,Pine,12,.87f);
                b.Disc(new V(0,1.025f,0),.235f,.235f,.012f,0x112830,12);
                b.Box(new V(0,.50f,-.357f),.42f,.36f,.04f,Cream);
                b.Box(new V(0,.49f,-.388f),.175f,.16f,.03f,Teal);
                b.Box(new V(0,.60f,-.388f),.23f,.045f,.035f,Teal);
                recycling = b.Bake("Park recycling bin");
            }
            if (!bin && !droppedCup)
            {
                b.Disc(new V(0,.02f,0),.125f,.125f,.28f,Red,10,1.3f);
                b.Disc(new V(0,.13f,0),.146f,.146f,.068f,Cream,10);
                b.Disc(new V(0,.30f,0),.18f,.18f,.05f,Snow,10);
                b.Disc(new V(0,.35f,0),.028f,.028f,.16f,Red,6);
                b.Box(new V(.21f,.035f,.13f),.26f,.052f,.2f,Honey);
                b.Box(new V(.20f,.07f,.14f),.07f,.026f,.22f,Cream);
                b.Orb(new V(-.21f,.10f,.04f),.11f,.085f,.13f,Snow);
                droppedCup = b.Bake("Discarded drink and wrapper");
            }
            return Part(parent, bin ? recycling : droppedCup, V.zero);
        }

        internal void ReleaseStreetArt()
        {
            if (recycling) Object.Destroy(recycling);
            if (droppedCup) Object.Destroy(droppedCup);
            if (cargoDeck) Object.Destroy(cargoDeck);
            if (fishTank) Object.Destroy(fishTank);
        }
    }
}
