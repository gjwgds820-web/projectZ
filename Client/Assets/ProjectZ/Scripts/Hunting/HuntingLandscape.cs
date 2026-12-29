using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using V = UnityEngine.Vector3;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    // One axial grid, three authored watersheds. A site describes both the walkable
    // surface used by wildlife and the mesh, including the islands in the lake.
    internal sealed class HuntingLandscape : IDisposable
    {
        sealed class Site
        {
            internal Cell cell;
            internal int level, seed;
            internal V p;
            internal float original;
            internal bool coast, water, shore, tree, reserve;
        }

        readonly HuntingWildlifeArea area;
        readonly HuntingOceanSurface ocean;
        readonly GroundMesh g;
        readonly Dictionary<Cell,Site> sites = new();
        readonly List<Renderer> replaced = new();
        readonly List<V> authoredTrunks = new();
        readonly List<V> protectedPoints = new();
        readonly List<Site> ordered = new();
        readonly Cell[] neighbour = new Cell[6];
        readonly V[] corners = new V[6];
        internal readonly List<V> Trunks = new();
        int island = -1;
        readonly float water;
        readonly Transform grid;
        readonly float radius;
        readonly HexOrientation orientation;
        bool Meadow => island == 0;
        bool Forest => island == 2;
        bool Lake => island == 4;
        internal bool HasLake => Lake;
        internal bool InLake(Cell cell) => sites.TryGetValue(cell, out var site) && site.water;
        static readonly V Up = V.up;

        internal HuntingLandscape(HuntingWildlifeArea area, HuntingOceanSurface ocean, Material template)
        {
            this.area = area;
            this.ocean = ocean;
            var map = area.map;
            grid = map.transform;
            radius = map.hexRadius;
            orientation = map.orientation;
            g = new GroundMesh(grid, template);
            // The ocean's generated render plane may still be waiting for its
            // first Update in an additive scene. Use the physical map elevation.
            water = area.SeaLevel;
            for (int i = 0; i < 6; i++)
            {
                corners[i] = HexGrid.Corner(i, radius, orientation);
                neighbour[i] = HexGrid.NeighbourAcrossEdge(Cell.zero, i, orientation);
            }

            foreach (var tile in map.GetSurfaceTiles())
            {
                if (!tile.gameObject.activeInHierarchy || !tile.sourcePrefab) continue;
                bool coast = tile.sourcePrefab.name.StartsWith("hex_coast_", StringComparison.Ordinal);
                if (!coast && tile.sourcePrefab.name != "hex_grass") continue;
                var renderer = tile.GetComponentInChildren<MeshRenderer>();
                if (!renderer) continue;
                var point = tile.transform.position;
                point.y = HuntingWildlifeArea.FlatBounds(renderer).max.y;
                var cell = tile.coordinate;
                var site = new Site {cell = cell, original = point.y, p = point, level = tile.level,
                    coast = coast, seed = (cell.x + 100) * 251 + cell.y + 100};
                sites.Add(cell, site);
                ordered.Add(site);
                Replace(renderer);
            }
            ordered.Sort((a,b) => a.seed.CompareTo(b.seed));
            var trees = grid.Find("Decorations/Trees_Pass01");
            if (trees)
                foreach (var tree in trees.GetComponentsInChildren<Renderer>())
                {
                    authoredTrunks.Add(tree.transform.position);
                    Replace(tree);
                }
            if (area.refugeRoot)
                foreach (var zone in area.refugeRoot.GetComponentsInChildren<WildlifeRefugeZone>())
                    if (zone.kind != WildlifeRefugeKind.DeepSea && zone.entrance && zone.hidePoint && zone.exitPoint)
                    {
                        protectedPoints.Add(zone.entrance.position);
                        protectedPoints.Add(zone.hidePoint.position);
                        protectedPoints.Add(zone.exitPoint.position);
                    }
            foreach (var s in ordered)
                s.reserve = Near(s.p, protectedPoints, 2.45f) || InCave(s.p);
            ocean.UseLandscapeShore(true);
        }

        void Replace(Renderer r)
        {
            if (r.forceRenderingOff) return;
            replaced.Add(r);
            r.forceRenderingOff = true;
        }

        internal void Sample(Cell cell, ref V point, out bool flooded)
        {
            flooded = false;
            if (!sites.TryGetValue(cell, out var s)) return;
            flooded = s.water;
            point.y = s.p.y;
        }

        // Keep the ground groups and spacing in the wildlife table. For waterfowl
        // and swimmers, pick from the lake itself instead of the eastern open sea.
        internal bool InSpawnArea(V p, WildlifeHabitat habitat, V center, float range)
        {
            if (Lake && habitat == WildlifeHabitat.Sea)
                return Ellipse(p, 2, -1, 13.8f, 13f) < 1f;
            if (Lake) { center = new V(0,0,0); range = Mathf.Min(range, 18); }
            if (Forest) center = new V(-2,0,0);
            return HuntingWildlifeArea.HorizontalDistanceSquared(p,center) <= range * range;
        }

        static bool InCave(V p) => Mathf.Abs(p.x) < 4.5f && p.z > 11 && p.z < 22;
        static bool Near(V p,List<V> list,float range)
        {
            float threshold = range * range;
            foreach (var item in list)
                if (HuntingWildlifeArea.HorizontalDistanceSquared(p,item) < threshold) return true;
            return false;
        }
        static float Ellipse(V p, float x, float z, float w, float d)
        {
            float u = (p.x-x)/w, v = (p.z-z)/d;
            return u*u + v*v;
        }
        static float Random01(int seed, int salt)
        {
            unchecked
            {
                uint n = (uint)seed * 0x9e3779b9u + (uint)salt * 0x85ebca6bu;
                n = (n ^ n >> 16) * 0x7feb352du;
                n = (n ^ n >> 15) * 0x846ca68bu;
                return (n ^ n >> 16) / 4294967296f;
            }
        }
        static float Noise(V p,float s) => Mathf.PerlinNoise(48+p.x*s, 61+p.z*s);
        static float Stream(float z) => -6 + Mathf.Sin(z*.27f)*2.45f - Mathf.SmoothStep(0,7,Mathf.InverseLerp(3,11,z));

        bool Flood(Site s)
        {
            if (s.reserve || s.level > 1) return false;
            var p = s.p;
            if (Meadow)
                return Ellipse(p,-13.5f,-1.5f,3.7f,5.4f) < 1 || Ellipse(p,-11,1,3.3f,2.7f) < 1;
            if (Forest)
                return (p.z < 13 && Mathf.Abs(p.x - Stream(p.z)) <
                        1.65f + Noise(p,.16f)*1.4f + Mathf.InverseLerp(-18,-32,p.z)*5)
                    || Ellipse(p,25,0,8,8) < 1
                    || Ellipse(p,-9,7,4.5f,4f) < 1 || Ellipse(p,-5,-9,4,3.7f) < 1;
            // A broad inlet with two spits of land, an islet and an outlet. The
            // channel is open so the lake and the sea share a connected water graph.
            if (Ellipse(p,2,0,2.4f,3.3f) < 1 || Ellipse(p,-7,8,3.4f,3.4f) < 1) return false;
            return Ellipse(p,1,-1,11.8f,12.5f) < .90f + .3f * Noise(p,.14f)
                || Ellipse(p,-4,-10,5.6f,6.8f)<1 || Ellipse(p,8,7,6,5.6f)<1
                || p.x > 7 && Mathf.Abs(p.z + 3 + Mathf.Sin(p.x*.28f)*2) < 4.1f + Noise(p,.1f)*1.4f;
        }

        bool Land(Cell c) => sites.TryGetValue(c, out var s) && !s.water;
        internal void Build(int variant)
        {
            if (island == variant) return;
            island = variant;
            Trunks.Clear();
            foreach (var s in ordered)
            {
                s.water = Flood(s);
                s.p.y = s.water ? water : s.original;
                s.tree = s.shore = false;
            }
            foreach (var s in ordered)
            {
                for (int i=0; i<6; i++)
                    if (Land(s.cell+neighbour[i]) == s.water) { s.shore = true; break; }
                if (!s.water) DrawTile(s);
            }
            g.Flush();
            foreach (var trunk in authoredTrunks)
            {
                var cell = HexGrid.Cell(grid.InverseTransformPoint(trunk), radius, orientation);
                if (!sites.TryGetValue(cell,out var s) || s.water) continue;
                var p = trunk;
                p.y = s.p.y;
                Plant(s, p, Meadow ? .66f : .74f, Trunks.Count);
            }
            foreach (var s in ordered)
            {
                if (s.water || s.tree || s.reserve || s.coast) continue;
                V p = s.p;
                float patch = Noise(p, .119f);
                float chance;
                if (s.level > 1)
                    chance = s.level > 6 ? .02f : Forest ? .48f : Lake ? .32f : .14f;
                else if (Forest)
                {
                    bool clearing = Ellipse(p, 0,0,4.5f,7) < 1 || Ellipse(p,-12,-5,4,4.5f)<1 ||
                        Ellipse(p,8,5,6,5)<1 || Ellipse(p,3,-10,6,5)<1;
                    chance = clearing ? 0 : .085f + Mathf.Max(0,patch-.31f)*.9f;
                }
                else if (Lake)
                    chance = s.shore ? .19f : .025f + Mathf.Max(0,patch-.55f)*.6f;
                else chance = Ellipse(p,0,7,7,9)<1 ? 0 : .013f + Mathf.Max(0,patch-.61f)*.31f;

                if (Random01(s.seed,2)>chance || Near(p,Trunks, Forest ? 2.4f : 3f)) continue;
                Plant(s,p,Meadow ? 1.04f : .86f,s.seed);
            }
            foreach (var s in ordered) Dress(s);
            g.Finish();
            area.Landscape = this;
            // The spawner rebuilds the navigation graph before each departure.
        }

        static Color32 C(int rgb) => new((byte)(rgb >> 16),(byte)(rgb >> 8),(byte)rgb,255);
        static Color32 Mix(int a,int b,float f) => Color32.Lerp(C(a),C(b),Mathf.Clamp01(f));
        static Color32 Shade(Color32 c,float k) => new((byte)Mathf.Min(255,c.r*k),
            (byte)Mathf.Min(255,c.g*k),(byte)Mathf.Min(255,c.b*k),255);

        Color32 Turf(Site s)
        {
            V p = s.p;
            float f = .68f * Noise(p,.08f) + .24f * Noise(p,.24f) + .08f * Random01(s.seed,3);
            if (s.coast || (Lake && s.shore && s.level == 1)) return Mix(0xE1AC6D,0xFFE3A1,f);
            if (s.level >= 7) return Mix(0x877E79,0xE3CEAC, f + (s.level-8)*.14f);
            if (Forest)
            {
                float moss = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.31f,.65f,f));
                return Mix(0xB76A30,0x98BA55, moss);
            }
            if (Lake) return Mix(0x499960,0xC3D36A,2*f-.46f);
            return Mix(0x71B949,0xD5DA6A,2*f-.44f);
        }

        void DrawTile(Site s)
        {
            var p = s.p;
            var grass = Turf(s);
            var lip = Shade(grass, .91f);
            var cliff = Forest ? C(0x97543C) : Lake ? C(0x846666) : C(0xA07851);
            var cliffLight = Forest ? C(0xC9824C) : Lake ? C(0xBD8771) : C(0xC79B62);
            for (int i=0; i<6; i++)
            {
                V ca = corners[i], cb = corners[(i+1)%6];
                V a = p+ca, b = p+cb;
                V x = p + ca * .978f, y = p + cb * .978f;
                g.Tri(p,y,x,grass);
                g.Quad(a,x,y,b,lip);
                bool shore = !sites.TryGetValue(s.cell + neighbour[i], out var next) || next.water;
                float low = shore ? water-.10f : next.p.y;
                if (low >= p.y-.01f) continue;
                float edge = Mathf.Min(.125f, (p.y-low)*.48f);
                V first = Up*edge, bottom = Up*(p.y-low);
                g.Quad(a,b,b-first,a-first,Shade(grass,.84f));
                if (shore && s.level == 1)
                {
                    g.Quad(a-first,b-first,b-bottom,a-bottom,C(0xFFDB97));
                    V foot = Up*(p.y-water-.027f);
                    var rim = Lake ? C(0xffe1a6) : C(0xe4f4ce);
                    g.Quad(a-foot,b-foot,b-foot+cb*.12f,a-foot+ca*.12f,rim);
                }
                else
                {
                    var split = Vector3.Lerp(first,bottom,.34f);
                    g.Quad(a-first,b-first,b-split,a-split,cliffLight);
                    g.Quad(a-split,b-split,b-bottom,a-bottom,cliff);
                }
            }
        }

        void Plant(Site s, V p, float factor, int seed)
        {
            s.tree = true;
            Trunks.Add(p);
            int key = s.seed + seed * 103;
            float scale = factor * (.77f + .48f * Random01(key,5));
            // A low contact patch anchors the tree even on low-shadow mobile tiers.
            var shade = Shade(Turf(s), .73f);
            V basePoint = p + Up*.025f;
            for (int i=0; i<6; i++)
                g.Tri(basePoint,basePoint + corners[(i+1)%6]*.77f,basePoint + corners[i]*.77f,shade);
            if (Meadow) HuntingFlora.Acacia(g,p,scale,key);
            else if (Forest) HuntingFlora.Maple(g,p,scale,key);
            else HuntingFlora.Willow(g,p,scale,key);
        }

        void Dress(Site s)
        {
            int seed = s.seed;
            float n = Random01(seed,17), size = .62f+Random01(seed,19)*.58f;
            V p = s.p;
            V offset = new V(Random01(seed,21)-.5f,0,Random01(seed,12)-.5f)*.72f;
            if (s.water)
            {
                if (s.shore && n < (Lake ? .34f : .18f))
                    HuntingFlora.Lily(g,p+offset, size,seed);
                return;
            }
            if (InCave(p)) return;
            if (s.level > 6)
            {
                if (n < .62f) g.Rock(p,new V(.75f,.55f+n,.8f)*size,Mix(0x807674,0xD7C7A8,n));
                return;
            }
            if (s.coast || s.shore)
            {
                if (n < .28f && s.level == 1)
                    HuntingFlora.Reeds(g,p + offset,size*.84f,seed);
                else if (n > .82f)
                    Pebbles(p+offset,seed,size);
                return;
            }
            if (Forest)
            {
                if (n<.24f) HuntingFlora.Fern(g,p + offset,size,seed);
                else if (n<.64f) HuntingFlora.Leaves(g,p + offset,size,seed);
            }
            else if (n<.16f || n<.40f && Noise(p,.2f)>.6f)
                HuntingFlora.Flowers(g,p + offset,size,seed);
            else if (n>.955f) Pebbles(p+offset,seed,size*.6f);
            else if (n>.66f)
            {
                var blade = Shade(Turf(s),.77f);
                for (int i = 0; i < 4; i++)
                {
                    V foot = p + offset + corners[(i+2)%6] * .08f;
                    V tip = foot + corners[(i+2)%6] * .14f + Up * (.12f + .15f * Random01(seed,i));
                    g.Tri(foot, foot + V.forward*.095f,tip,blade);
                }
            }
        }

        void Pebbles(V p, int seed, float size)
        {
            g.Rock(p,new V(.32f,.26f,.39f)*size, Mix(0x85736C,0xBBADA0,Random01(seed,18)),5);
            g.Rock(p + corners[seed%6]*.4f,new V(.17f,.14f,.19f)*size,C(0xDBC9A2),5);
        }

        public void Dispose()
        {
            if (area && area.Landscape == this) area.Landscape = null;
            if (ocean) ocean.UseLandscapeShore(false);
            foreach (var renderer in replaced) if (renderer) renderer.forceRenderingOff = false;
            g.Dispose();
        }
    }
}
