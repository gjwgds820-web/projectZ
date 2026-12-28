using UnityEngine;

namespace ProjectZ.MapEdit
{
    internal sealed partial class ZooLanding
    {
        // A purchase extends the existing stone arms even if the next ferry has not arrived.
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
            const int Stone = 0xA9B8B2, Oak = 0xD39157, Pine = 0xFCC475;

            // Solid quays sit below the waterline. Cap stones are independent of the planks.
            void Quay(float x, float z, float width, float length, int columns, int rows)
            {
                Box(new Vector3(x, -.55f, z), width, 1.31f, length, Navy);
                Box(new Vector3(x, -.08f, z), width + .04f, .15f, length + .04f, Teal);
                float w = width / columns, d = length / rows;
                for (int row = 0; row < rows; row++)
                    for (int col = 0; col < columns; col++)
                        Box(new Vector3(x - width/2 + (col + .5f)*w, .16f, z - length/2 + (row + .5f)*d),
                            w - .048f, .115f, d - .048f, (col + 2 * row) % 5 == 1 ? 0x9BABAF : Stone);
                // Pale coping marks the exposed quay edges, leaving joints visible under sunlight.
                if (length > 5f)
                {
                    Box(new Vector3(x + Mathf.Sign(x) * (width/2 - .14f), .27f, z), .26f, .14f, length, 0xDBF0F9);
                    Box(new Vector3(x - Mathf.Sign(x) * (width/2 - .18f), .226f, z), .09f, .018f, length, Cream);
                }
            }

            void Cleat(float x, float z)
            {
                var p = new Vector3(x, .22f, z);
                Box(p + Vector3.up * .046f, .50f, .09f, .47f, Navy);
                Box(p + Vector3.up * .24f, .27f, .38f, .27f, Teal);
                Box(p + Vector3.up * .43f, .54f, .10f, .36f, Gold);
            }

            public void ArrivalApron()
            {
                Quay(-1, -50.865f, 9.6f, 3.45f, 8, 3);
                // The centre post in the old pier stays to the right of the passenger lane.
                for (int i = 0; i < 9; i++)
                    Box(new Vector3(-1, .222f, -48.75f - .325f*i), 1.72f, .018f, .308f, i%2==0 ? Pine : 0xF4C886);
                Arrow(new Vector3(-1, .244f, -50.57f), 1, Teal);
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = -1 + side * 4.49f;
                    Cleat(edge,-52.19f);
                    Cleat(-1 + side*1.16f,-52.19f);
                    Box(new Vector3(-1 + side * 2.85f, .23f, -52.41f), 3.37f, .025f, .13f, Gold);
                    Box(new Vector3(-1 + side * .865f,.237f,-50.27f),.075f,.028f,2.87f, Cream);
                    Railing(new Vector3(edge,.219f,-51.54f),new Vector3(edge,.219f,-49.54f));
                    for (int i = 0; i < 3; i++)
                    {
                        float offset = -1 + side * (1.5f + 1.33f*i);
                        Box(new Vector3(offset,-.36f,-52.655f),.36f,1.12f,.17f,Oak);
                        Box(new Vector3(offset,-.05f,-52.755f),.37f,.17f,.058f,Cream);
                    }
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

            public void Marina(int level)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * 23.5f;
                    if (level == 1)
                    {
                        Quay(side*18.87f,-45.02f,6.68f,2.62f,6,2);
                        Quay(x,-50.02f,2.65f,13.78f,2,11);
                        Railing(new Vector3(side*16.3f,.22f,-43.98f),new Vector3(side*19.6f,.22f,-43.98f),
                            new Vector3(side*22.87f,.22f,-43.98f));
                        Cleat(x,-48.4f);
                        Cleat(x,-52.3f);
                        Beacon(x,-55.7f,side < 0 ? Coral : Teal);
                    }
                    else if (level == 2)
                    {
                        // The two small pontoons sit inside the arms, outside the passenger fairway.
                        Quay(x,-61.05f,2.65f,8.29f,2,7);
                        Box(new Vector3(side*20.85f,-.55f,-51.16f),2.66f,.91f,1.92f,Navy);
                        for (int k=0; k<8; k++)
                            Box(new Vector3(side*(19.68f+.335f*k),.045f,-51.16f),.31f,.28f,1.96f,k%2 == 0 ? Pine : Oak);
                        Cleat(side*20,-51.16f);
                        Railing(new Vector3(side*24.45f,.22f,-56.9f),new Vector3(side*24.45f,.22f,-60.61f),
                            new Vector3(side*24.45f,.22f,-64.74f));
                        Cleat(x,-64.42f);
                    }
                    else
                    {
                        Quay(x,-68.82f,2.65f,7.26f,2,6);
                        Quay(side*20.88f,-71.13f,2.61f,2.63f,2,2);
                        Beacon(side*20.88f,-71.13f,side < 0 ? Coral : Teal);
                        for (int i=0; i<3; i++) Cleat(x,-66.34f-2.31f*i);
                    }
                }
                if (level < 2) return;
                // A striped shelter over each waiting area, open along the quay.
                float center = level == 2 ? -8.7f : 6.78f;
                int stripe = level == 2 ? Teal : Coral;
                for (int i=-1; i<=1; i+=2)
                    Box(new Vector3(center + 2.14f*i,1.56f,-45.82f),.17f,2.8f,.17f,Navy);
                for (int i=-4; i<=4; i++)
                {
                    float x = center+.56f*i;
                    Beam(new Vector3(x,3.08f,-45.35f),new Vector3(x,2.68f,-47.87f),.559f,.14f,i%2==0 ? stripe : Cream);
                    Box(new Vector3(x,2.55f,-47.86f),.559f,.27f,.12f,i%2==0 ? stripe : Cream);
                }
            }
        }
    }
}
