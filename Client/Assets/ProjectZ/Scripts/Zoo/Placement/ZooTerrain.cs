using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.Rendering;
using Cell = UnityEngine.Vector2Int;
using V = UnityEngine.Vector3;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit
{
    // Match the playable hexes exactly, including the island silhouette. Batch
    // the hex tops and their bevels without changing any placement colliders.
    internal sealed class ZooTerrain : IDisposable
    {
        readonly ZooMap map;
        readonly ZooPlacement model;
        readonly GameObject root;
        readonly List<MeshRenderer> originals = new();
        readonly Dictionary<Cell,MapTile> land = new();
        readonly ExhibitPaint paint = new();
        readonly Material turf;
        readonly Mesh surface = new() { name = "Hex meadow" };
        readonly Mesh edges = new() { name = "Hex bevels and shoreline" };
        readonly Mesh grid = new() { name = "Construction grid" };
        readonly Mesh herbs = new() { name = "Wildflower drifts" };
        readonly MeshRenderer gridView, herbView;
        readonly ExhibitMesh detail;
        readonly List<V> points = new();
        readonly List<int> indices = new();
        readonly List<Vector2> uv = new();
        MeshRenderer water;
        MaterialPropertyBlock oldWater;
        Texture2D coastDepth;

        public ZooTerrain(ZooMap map, ZooPlacement model)
        {
            this.map = map;
            this.model = model;
            root = new GameObject("Island landscape");
            root.transform.SetParent(map.transform,false);
            foreach (var tile in map.GetSurfaceTiles()) land.Add(tile.coordinate, tile);
            turf = new Material(paint.Solid) { name = "Meadow wash" };
            turf.SetTexture("_BaseMap",Grass());
            Add(surface,turf);
            Add(edges,paint.Solid);
            gridView = Add(grid,paint.Solid);
            herbView = Add(herbs,paint.Solid);
            detail = new ExhibitMesh(paint);
            Build();
            Editing(false);
        }

        MeshRenderer Add(Mesh mesh, Material material)
        {
            var go = new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(root.transform,false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }

        // Low-frequency and fine blades share a tileable noise field. Baked once,
        // no per-pixel noise shader or per-frame terrain updates on the phone.
        static Texture2D Grass()
        {
            const int n = 256;
            var tex = new Texture2D(n,n,TextureFormat.RGBA32,true) { name = "Summer meadow", wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[n*n];
            var rng = new System.Random(2671);
            Color32 dark = ExhibitPaint.Tint(0x77AF43), green = ExhibitPaint.Tint(0x96C651), sun = ExhibitPaint.Tint(0xB5D96B);
            for (int y=0;y<n;y++)
            for (int x=0;x<n;x++)
            {
                float u = x * (1f/n), v = y * (1f/n);
                float Field(float r)
                {
                    float a=u*r+22, b=v*r+16;
                    return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(a,b),Mathf.PerlinNoise(a-r,b),u),
                        Mathf.Lerp(Mathf.PerlinNoise(a,b-r),Mathf.PerlinNoise(a-r,b-r),u),v);
                }
                float t = Field(4)*.72f + Field(13)*.28f + (float)rng.NextDouble()*.035f;
                pixels[y*n+x] = t < .52f ? Color32.Lerp(dark,green,(t-.22f)*3.333f) : Color32.Lerp(green,sun,(t-.52f)*3.3f);
            }
            tex.SetPixels32(pixels);
            tex.Apply(true,true);
            return tex;
        }

        void Ground(V centre, V a, V b, Vector2 offset)
        {
            void Push(V p)
            {
                indices.Add(points.Count);
                points.Add(p);
                uv.Add(new Vector2(p.x,p.z)/48f + offset);
            }
            Push(centre); Push(b); Push(a);
        }

        internal void Build()
        {
            var shoreline = new List<(Vector2 a,Vector2 b)>();
            Vector2 SeaPoint(V p)
            {
                var world = map.transform.TransformPoint(p);
                return new Vector2(world.x,world.z);
            }
            var rim = new ExhibitMesh(paint);
            var lines = new ExhibitMesh(paint);
            var coast = new Dictionary<Vector3Int,(V sum,int n)>();
            // Corner coordinates are integral on the half-step hex lattice.
            Vector3Int Key(V p)
            {
                float step=2f/map.hexRadius;
                bool pointy=map.orientation==HexOrientation.PointyTop;
                return new Vector3Int(Mathf.RoundToInt(p.x*step/(pointy?Mathf.Sqrt(3):1)),0,
                    Mathf.RoundToInt(p.z*step/(pointy?1:Mathf.Sqrt(3))));
            }
            V Corner(int i) => HexGrid.Corner(i%6,map.hexRadius,map.orientation);
            foreach (var (cell,tile) in land)
            {
                var centre = map.CellPosition(cell);
                for(int i=0;i<6;i++)
                {
                    var id = Key(centre+Corner(i));
                    coast.TryGetValue(id,out var t);
                    coast[id]=(t.sum+centre,t.n+1);
                }
            }

            foreach (var (cell,tile) in land)
            {
                var renderer = tile.GetComponentInChildren<MeshRenderer>(true);
                if (!renderer) continue;
                if (renderer.enabled)
                {
                    originals.Add(renderer);
                    renderer.enabled = false;
                }
                var centre = map.CellPosition(cell);
                var lift = V.up*(tile.level*map.layerHeight);
                var top = centre+lift;
                // A different patch of the same grass texture per hex. Moving
                // buildings or toggling the editor keeps the pattern stable.
                var offset = new Vector2(cell.x*.073f,cell.y*.073f);
                for(int i=0;i<6;i++)
                {
                    V a = top+Corner(i), b = top+Corner(i+1);
                    var innerA = V.Lerp(a,top,.038f);
                    var innerB = V.Lerp(b,top,.038f);
                    Ground(top,innerA,innerB,offset);
                    // Inset each half of the joint into its own tile. The
                    // bevel sits below paths, shop floors and placement guides.
                    var middleA = V.Lerp(a,top,.021f) - V.up*.006f;
                    var middleB = V.Lerp(b,top,.021f) - V.up*.006f;
                    var lipA = a-V.up*.012f;
                    var lipB = b-V.up*.012f;
                    rim.Quad(innerA,innerB,middleB,middleA,i<3 ? 0x86B947 : 0x95C653);
                    rim.Quad(middleA,middleB,lipB,lipA,0x709F40);
                    var outside = map.NeighbourAcrossEdge(cell,i);
                    bool sea = !land.TryGetValue(outside,out var neighbour);
                    if (tile.level==0 && tile.kind!=MapTileKind.Reserved)
                    {
                        V move = V.up*.009f;
                        lines.Quad(V.Lerp(a,top,.025f)+move,V.Lerp(b,top,.025f)+move,
                            b+move,a+move,0xEFFFA9);
                    }
                    if (!sea && neighbour.level>=tile.level) continue;
                    if (!sea)
                    {
                        var down=V.down*((tile.level-neighbour.level)*map.layerHeight);
                        rim.Quad(lipA,lipB,lipB+down,lipA+down,0x759948);
                        continue;
                    }
                    // Use the same displaced vertex at both ends of adjoining
                    // shore spans. Even a tight inlet has a continuous strip.
                    V Bank(V p,int corner,float d,float h)
                    {
                        var (sum,count)=coast[Key(centre+Corner(corner))];
                        var outward=(p-lift-sum/count).normalized;
                        return p+outward*d+V.up*h;
                    }
                    shoreline.Add((SeaPoint(a),SeaPoint(b)));
                    V x=lipA,z=lipB;
                    void Band(float d,float h,int color)
                    {
                        V u=Bank(a,i,d,h), v=Bank(b,i+1,d,h);
                        rim.Quad(x,z,v,u,color);
                        x=u; z=v;
                    }
                    Band(.16f,-.10f,0x83AC51);
                    Band(.29f,-.24f,0xB69B61);
                    Band(.56f,-.30f,0xF2D596);
                    Band(.84f,-.49f,0xFFE6AE);
                    Band(.94f,-.62f-lift.y,0xB8E3C7);
                    Band(1.08f,-2.3f-lift.y,0x6BC5BA);
                }
            }
            surface.Clear();
            surface.SetVertices(points);
            surface.SetUVs(0,uv);
            surface.SetTriangles(indices,0);
            surface.RecalculateNormals();
            surface.UploadMeshData(false);
            points.Clear(); uv.Clear(); indices.Clear();
            rim.Upload(edges);
            lines.Upload(grid);
            var ocean = map.GetComponent<ZooLayout>().ocean;
            var seaTiles = ocean.Find("WaterTiles");
            // Expansion changes elevation only. The coast's XZ footprint stays put.
            if (!coastDepth && seaTiles && seaTiles.TryGetComponent(out water) && shoreline.Count>0) ShadeCoast(shoreline);
            var shore = ocean.Find("Shoreline");
            if (shore && shore.TryGetComponent<MeshRenderer>(out var old) && old.enabled)
            {
                originals.Add(old);
                old.enabled=false;
            }
            paint.Flush();
        }

        // One continuous water-depth lookup for the whole island. Only visit
        // texels in the shallow band of each segment, once when the map opens.
        void ShadeCoast(List<(Vector2 a,Vector2 b)> segments)
        {
            const int size=256;
            const float range=22f;
            Vector2 min=segments[0].a, max=min;
            foreach (var (a,b) in segments)
            {
                min=Vector2.Min(min,Vector2.Min(a,b));
                max=Vector2.Max(max,Vector2.Max(a,b));
            }
            min-=Vector2.one*(range+2);
            max+=Vector2.one*(range+2);
            var step=(max-min)/size;
            var dist=new float[size*size];
            Array.Fill(dist,range*range);
            foreach (var (a,b) in segments)
            {
                Vector2 d=b-a;
                float inv=1/Mathf.Max(.0001f,d.sqrMagnitude);
                var lo=(Vector2.Min(a,b)-Vector2.one*range-min)/step;
                var hi=(Vector2.Max(a,b)+Vector2.one*range-min)/step;
                int x0=Mathf.Max(0,Mathf.FloorToInt(lo.x)), x1=Mathf.Min(size,Mathf.CeilToInt(hi.x));
                int y0=Mathf.Max(0,Mathf.FloorToInt(lo.y)), y1=Mathf.Min(size,Mathf.CeilToInt(hi.y));
                for(int y=y0;y<y1;y++)
                for(int x=x0;x<x1;x++)
                {
                    var p=min+new Vector2((x+.5f)*step.x,(y+.5f)*step.y)-a;
                    var delta=p-d*Mathf.Clamp01(Vector2.Dot(p,d)*inv);
                    int i=y*size+x;
                    dist[i]=Mathf.Min(dist[i],delta.sqrMagnitude);
                }
            }
            var pixels=new Color32[dist.Length];
            for(int i=0;i<dist.Length;i++)
                pixels[i]=new Color32((byte)Mathf.RoundToInt(255f/range*Mathf.Sqrt(dist[i])),0,0,255);
            coastDepth=new Texture2D(size,size,TextureFormat.RGBA32,true,true)
                { name="Shore distance", wrapMode=TextureWrapMode.Clamp };
            coastDepth.SetPixels32(pixels);
            coastDepth.Apply(true,true);
            oldWater=new MaterialPropertyBlock();
            water.GetPropertyBlock(oldWater);
            var block=new MaterialPropertyBlock();
            water.GetPropertyBlock(block);
            block.SetTexture("_CoastDepth",coastDepth);
            var scale=Vector2.one/(max-min);
            block.SetVector("_CoastUV",new Vector4(scale.x,scale.y,-min.x*scale.x,-min.y*scale.y));
            water.SetPropertyBlock(block);
        }

        public void Editing(bool active)
        {
            gridView.enabled = active;
            herbView.enabled = !active;
        }

        public void Refresh()
        {
            foreach(var (cell,tile) in land)
            {
                if(tile.level!=0 || model.ItemAt(cell)!=null || model.IsRoad(cell) || tile.habitat) continue;
                int seed = unchecked(cell.x*73856093 ^ cell.y*19349663 ^ 317);
                if ((seed & 3)==0) continue;
                var rng = new System.Random(seed);
                float Next() => (float)rng.NextDouble();
                var p=map.CellPosition(cell)+new V(Next()-.5f,0,Next()-.5f)*2.36f;
                if (model.OnCircuit(map.transform.TransformPoint(p),1.15f)) continue;
                bool flower=Next()<.28f;
                bool stone=Next()<.11f;
                if(stone)
                    detail.Ball(p,new V(.29f,.18f,.25f),0xAAB79A,5,3);
                for(int j=0;j<5;j++)
                {
                    var q=p+new V(Next()-.5f,0,Next()-.5f)*1.28f;
                    float h=.085f+.19f*Next();
                    for(int k=-1;k<=1;k++)
                    {
                        V side=new V(.064f,0,.03f*k);
                        var tip=q+new V(k*.125f,h*(k==0?1:.75f),.05f);
                        detail.Tri(q+side, q-side,tip,k==0?0x649B43:0xB6D560);
                    }
                    if(flower && j<3)
                        detail.Ball(q+V.up*h,new V(.09f,.077f,.089f),j==1?0xFFB938:0xFFF6D4,5,2);
                }
            }
            detail.Upload(herbs);
            paint.Flush();
        }

        public void Dispose()
        {
            if(water && oldWater!=null) water.SetPropertyBlock(oldWater.isEmpty?null:oldWater);
            if(coastDepth) Object.Destroy(coastDepth);
            foreach(var r in originals) if(r) r.enabled=true;
            if(root) Object.Destroy(root);
            Object.Destroy(turf.GetTexture("_BaseMap"));
            Object.Destroy(turf);
            Object.Destroy(surface);
            Object.Destroy(edges);
            Object.Destroy(grid);
            Object.Destroy(herbs);
            paint.Dispose();
        }
    }
}
