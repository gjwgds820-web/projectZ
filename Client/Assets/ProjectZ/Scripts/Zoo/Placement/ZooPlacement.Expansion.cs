using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooPlacement
    {
        readonly List<Cell>[] areas = new List<Cell>[ZooExpansion.Count];
        readonly Dictionary<Cell,int> areaIndex = new();
        readonly Transform[] groves = new Transform[4];

        public int AreaAt(Cell cell) => areaIndex.TryGetValue(cell,out int id) ? id : -1;
        public IReadOnlyList<Cell> AreaCells(int id) =>
            (uint)id < areas.Length ? areas[id] : Array.Empty<Cell>();

        void IndexAreas()
        {
            for(int id=0;id<areas.Length;id++) areas[id]=new List<Cell>();
            void Register(Cell cell,int id)
            {
                if (areaIndex.TryAdd(cell,id)) areas[id].Add(cell);
            }
            // The four original groves are irregular. In particular the north
            // ones have holes where players could already build paths.
            const string plots = "ADBC";
            for(int i=0;layout.expansion && i<plots.Length;i++)
            {
                var plot = layout.expansion.Find(plots[i].ToString());
                if (!plot) continue;
                groves[i]=plot.Find("Trees");
                foreach(var tile in plot.GetComponentsInChildren<MapTile>(true))
                    if(tile.kind==MapTileKind.Reserved) Register(tile.coordinate,i);
            }
            // Axial rows on ZooMap_Main. Keep the low coastal ledges with the
            // adjoining forest, so the last strip of each shore can be used.
            foreach(var (cell,tile) in tiles)
            {
                if(tile.level<=0) continue;
                int east = map.CellPosition(cell).x < 0 ? 0 : 1;
                Register(cell,cell.y>=15 ? 8 : cell.y>=11 ? 6+east : cell.y>=5 ? 4+east : east);
            }
        }

        public bool UnlockArea(int id)
        {
            if (store==null || replaying || AreaCells(id).Count==0 || !store.BuyExpansion(id)) return false;
            OpenGround(id);
            Refresh();
            return true;
        }

        void OpenGround(int id)
        {
            // Permanent purchases form a boundary in the reversible edit log.
            undoFloor=history.Count;
            var columns=new Dictionary<Cell,MapTile>();
            foreach(var cell in areas[id])
            {
                var tile=tiles[cell];
                if(tile.level>0) columns.Add(cell,tile);
                tile.kind=MapTileKind.Decoration;
                var renderer=tile.GetComponentInChildren<MeshRenderer>(true);
                if(renderer) renderer.sharedMaterial=layout.meadow;
            }
            map.LowerToGround(columns);
            var grove=id<groves.Length ? groves[id] : null;
            if (grove) grove.gameObject.SetActive(false);

            // Remove the same obstacles from both visibility and placement
            // checks. Refresh must not restore a felled tree after moving a pen.
            decorations.RemoveAll(d =>
            {
                var tr=d.renderer.transform;
                if (grove && tr.IsChildOf(grove)) return true;
                if (tr.IsChildOf(layout.expansion) || AreaAt(CellAt(tr.position))!=id) return false;
                tr.gameObject.SetActive(false);
                return true;
            });

            var mountains=layout.terrain.Find("Mountains");
            if(!mountains) return;
            foreach(Transform peak in mountains)
            {
                if(peak.name=="Northern_Range")
                {
                    if(id==8) peak.gameObject.SetActive(false);
                    else if((id==6 || id==7) && peak.TryGetComponent<MeshFilter>(out var range) && range.sharedMesh)
                    {
                        // The authored mountain base extends into row 14. As the
                        // plateaus recede, keep the far coast fixed and pull its
                        // front edge behind the last buildable hex corners.
                        var bounds=range.sharedMesh.bounds;
                        float edge=map.CellPosition(new Cell(0,14)).z+map.hexRadius;
                        float depth=Mathf.Clamp01((bounds.max.z-edge)/bounds.size.z);
                        peak.localScale=new Vector3(1,1,depth);
                        peak.localPosition=Vector3.forward*(bounds.max.z*(1-depth));
                    }
                    continue;
                }
                if(AreaAt(CellAt(peak.position))==id) peak.gameObject.SetActive(false);
            }
        }
    }
}
