using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooOfficeRoom
    {
        static Mesh BuildDesk(ZooGuestArt.Builder b)
        {
            const int Oak = 0xB26334, Birch = 0xF2C688, Pine = 0x276D60;
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                b.Box(new V(i*.68f, .35f, .34f+j*.29f), .103f, .7f, .103f, Oak);
            b.Box(new V(0, .59f, .34f), 1.43f, .16f, .59f, Pine);
            b.Box(new V(0, .688f, .34f), 1.62f, .085f, .8f, Birch);
            b.Box(new V(0, .73f, .34f), 1.55f, .017f, .75f, 0xFFF1CC);
            b.Box(new V(.36f, .596f, .026f), .59f, .122f, .045f, 0x94C7A1);
            b.Box(new V(.36f, .598f, -.012f), .21f, .047f, .045f, 0xF3AE46);
            return b.Bake("Bedroom writing desk");
        }

        GameObject WritingDesk()
        {
            var group = Child(root, "Personal writing desk");
            Draw(group, "Desk", writingDesk, paint);
            var models = Models;
            Model(group, models.chair, models.atlas, new V(.09f, 0, -.43f), 8, new V(.62f, 1.12f, .73f));
            return group.gameObject;
        }

        void BuildSuites(ZooGuestArt.Builder b)
        {
            const int Pine = 0x276D60, Timber = 0xC78753, Cream = 0xFFF1CC;
            const float aisle = OfficeFloor.Aisle, depth = OfficeFloor.OuterDepth;
            int[] textiles = { 0x93CFC6, 0xF9BB90, 0xB6BDE4, 0xA6D69D, 0xE9ADBD, 0xA7CBDE };

            void Screen(float x, float z, float length, bool alongZ, float h, int tone)
            {
                void Trim(float y, float rise, float width, int rgb) =>
                    b.Box(new V(x, y, z), alongZ ? width : length, rise, alongZ ? length : width, rgb);
                Trim(h*.5f,h,.13f,tone);
                Trim(.067f,.134f,.165f,Pine);
                Trim(h-.06f,.075f,.17f,Cream);
                Trim(h+.024f,.074f,.19f,Timber);
                int n = Mathf.Max(1,Mathf.RoundToInt(length/1.4f));
                for (int i = 0; i <= n; i++)
                {
                    float shift = length * (i/(float)n - .5f);
                    var at = new V(x + (alongZ ? 0 : shift), 0, z + (alongZ ? shift : 0));
                    b.Box(at + V.up*(h*.5f), .176f, h+.1f, .176f, Pine);
                    b.Box(at + V.up*(h+.081f), .207f, .068f, .207f, Cream);
                }
            }

            // Every bay is a front/back pair. Room numbers match keeper slots
            // and stay stable when a new pair is built on the right.
            for (int i = 1; i <= ZooState.BedroomsAt(Expansion); i++)
            {
                bool rear = i%2 == 1;
                float direction = rear ? 1 : -1;
                var room = OfficeFloor.Bedroom(i);
                float x = room.center.x, z = room.center.y;
                int tone = textiles[i - 1];
                b.Box(new V(x,.002f,z),room.width-.05f,.006f,room.height-.04f,tone);
                b.Box(new V(x,.006f,z),room.width-.34f,.004f,room.height-.33f,Cream);
                for (int row=0;row<10;row++)
                    b.Box(new V(x,.009f, z+(row-4.5f)*.5f),room.width-.48f,.004f,.492f,0xF9EBC7);
                b.Box(new V(x,.012f,direction*(aisle+1.07f)), 2.06f,.003f,1.22f,tone);
                for (int s = -1; s <= 1; s+=2)
                {
                    float xx = x + s*1.92f;
                    Screen(xx,direction*aisle,2.15f,false,rear ? .66f : .97f,tone);
                    b.Box(new V(x,.015f,direction*(aisle+1.07f)+s*.48f),1.92f,.003f,.048f,Cream);
                }
                Screen(room.xMin,z,depth-aisle,true,1.01f,tone);
                if ((i-1)/2 == Expansion) Screen(room.xMax,z,depth-aisle,true,.70f,tone);
                if (!rear) Screen(x,-depth,room.width,false,.34f,tone);
            }
        }
    }
}
