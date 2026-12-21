using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text expansionButton, expansionCount;
        RectTransform areaMap;
        readonly Text[] areaLabels = new Text[ZooExpansion.Count];
        readonly Vector3[] areaCentres = new Vector3[ZooExpansion.Count];
        readonly Bounds[] areaBounds = new Bounds[ZooExpansion.Count];
        readonly bool[] splitAreas = new bool[ZooExpansion.Count];
        ZooExpansionHighlight areaHighlight;
        int selectedArea;
        bool ShowCardOnLeft => page==Page.Expansion && (selectedArea&1)==1 && !narrow;

        void CreateExpansionUI()
        {
            expansionButton=ButtonAt(lifeUI,"Expand park",Word("지도 확장","Expand"),ZooIcon.Map,
                0,0,158,49,Honey,Ink,OpenExpansionMap,18);
            areaMap=At(lifeUI,"Expansion map",Mid,0,0,0,0);
            areaMap.anchorMin=BL;
            areaMap.anchorMax=TR;
            var footer=Panel(areaMap,"Choose area",Bottom,0,64,442,74,Ink,32);
            expansionCount=Copy(footer,"",-77,1,257,48,21,Cream,TextAnchor.MiddleCenter);
            ButtonAt(footer,"Close map",Word("닫기","Close"),ZooIcon.Cross,140,0,132,50,Cream,Forest,CloseJournal,18);
            for (int i=0;i<areaLabels.Length;i++)
            {
                int id=i;
                var cells=placement.AreaCells(id);
                if(cells.Count==0) continue;
                var bounds=new Bounds(placement.Centre(cells[0]),Vector3.zero);
                Vector3 sum=Vector3.zero;
                foreach(var c in cells)
                {
                    var p=placement.Centre(c);
                    bounds.Encapsulate(p);
                    sum+=p;
                }
                areaCentres[id]=sum/cells.Count;
                areaBounds[id]=bounds;
                splitAreas[id]=!HexGrid.IsConnected(cells.ToHashSet());
                areaLabels[id]=ButtonAt(areaMap,"Area "+id,"",ZooIcon.Lock,0,0,161,66,Cream,Forest,()=>ShowArea(id),17);
            }
            var root=At(lifeUI,"Selected land",Mid,0,0,0,0);
            root.anchorMin=BL;
            root.anchorMax=TR;
            root.SetAsFirstSibling();
            areaHighlight=root.gameObject.AddComponent<ZooExpansionHighlight>();
            areaHighlight.raycastTarget=false;
            areaHighlight.gameObject.SetActive(false);
        }

        void LayoutExpansion()
        {
            var size=wallet.localScale.x;
            expansionButton.transform.parent.localScale=wallet.localScale;
            Anchor(expansionButton,TL,new Vector2(20+285*size,-52-70*size));
            if(page==Page.ExpansionMap) FrameExpansionMap();
            else if(page==Page.Expansion) FrameArea();
        }

        void RefreshExpansionUI(bool home)
        {
            Show(expansionButton,home);
            bool overviewOpen=page==Page.ExpansionMap;
            areaMap.gameObject.SetActive(overviewOpen);
            areaHighlight.gameObject.SetActive(page==Page.Expansion);
            if(!overviewOpen) return;
            var data=herd.Data;
            int opened=data.expansions.Count;
            expansionCount.text=Word($"지도 확장   {opened} / {ZooExpansion.Count}",$"Park expansion   {opened} / {ZooExpansion.Count}");
            for(int id=0;id<areaLabels.Length;id++)
            {
                if(!areaLabels[id]) continue;
                bool open=data.AreaOpen(id), ready=data.CanExpand(id);
                string subtitle=open ? Word("해금 완료","Open") :
                    ready ? $"{ZooExpansion.Price(id):N0} G" :
                    data.zooLevel<ZooExpansion.Level(id) ? $"Lv.{ZooExpansion.Level(id)}" : Word("선행 구역 필요","Requires land");
                Change(areaLabels[id],ZooExpansion.Name(id,ko)+"\n"+subtitle,
                    open ? ZooIcon.Check : ready ? ZooIcon.Open : ZooIcon.Lock,
                    open ? Emerald : ready ? Honey : Cream, open ? Color.white : Ink);
            }
        }

        void PositionAreas(Rect area,float scale)
        {
            if(page==Page.Expansion)
            {
                areaHighlight.Project(view,area,scale);
                return;
            }
            if(page!=Page.ExpansionMap) return;
            for(int id=0;id<areaLabels.Length;id++)
            {
                if(!areaLabels[id]) continue;
                var label=(RectTransform)areaLabels[id].transform.parent;
                var focus=areaCentres[id];
                if(!herd.Data.AreaOpen(id)) focus.y= id==8 ? 14 : id>=4 ? 5 : 2;
                var p=view.WorldToScreenPoint(focus);
                bool visible=p.z>0 && p.x>area.xMin+79*scale && p.x<area.xMax-79*scale &&
                    p.y>area.yMin+115*scale && p.y<area.yMax-38*scale &&
                    !(p.y>area.yMax-118*scale && p.x<area.xMin+649*scale);
                label.gameObject.SetActive(visible);
                if(visible) label.anchoredPosition=((Vector2)p-area.center)/scale;
            }
        }

        void FrameExpansionMap()
        {
            Fly(map.transform.TransformPoint(new Vector3(0,0,37)),
                Mathf.Clamp(Mathf.Max(51,76/view.aspect),navigation.minZoom,navigation.maxZoom),false);
        }

        void OpenExpansionMap()
        {
            if(!savingEnabled || herd.Data.NeedsLand || editing || Shopping) return;
            if(!hasReturn)
            {
                returnFocus=navigation.focus;
                returnZoom=view.orthographicSize;
                hasReturn=true;
            }
            HideParkMenu();
            Visit(Page.ExpansionMap);
            FrameExpansionMap();
        }

        // Use the actual top collider for terraced land. Large scenery such as
        // the northern range has no individual tile colliders above the ground.
        bool TryAreaTap(Vector2 point)
        {
            if(herd.Data.NeedsLand) return false;
            var ray=view.ScreenPointToRay(point);
            int id=-1;
            if(Physics.Raycast(ray,out var hit,view.farClipPlane))
            {
                var tile=hit.collider.GetComponentInParent<MapTile>();
                if(tile && tile.Map==map) id=placement.AreaAt(tile.coordinate);
                else if(hit.collider.GetComponentInParent<MapFacility>() ||
                        hit.collider.GetComponentInParent<ZooResident>()) return false;
            }
            if(id<0 && !herd.Data.AreaOpen(8))
            {
                var peak=map.GetComponent<ZooLayout>().terrain.Find("Mountains/Northern_Range");
                if(peak && peak.TryGetComponent<MeshRenderer>(out var mountain) && mountain.bounds.IntersectRay(ray)) id=8;
            }
            if(id<0 || (page!=Page.ExpansionMap && herd.Data.AreaOpen(id))) return false;
            if(editing) ToggleEditing();
            ShowArea(id);
            return true;
        }

        void ShowArea(int id)
        {
            if(herd.Data.NeedsLand || editing || Shopping || placement.AreaCells(id).Count==0) return;
            selectedArea=id;
            HideParkMenu();
            Visit(Page.Expansion);
            areaHighlight.Select(map,view,placement.AreaCells(id),herd.Data.AreaOpen(id));
            FrameArea();
        }

        void FrameArea()
        {
            var bounds=areaBounds[selectedArea];
            bool open=herd.Data.AreaOpen(selectedArea);
            float offset=open ? 0 : selectedArea==8 ? 12 : 3;
            var centre=bounds.center+Vector3.forward*offset;
            float horizontal=(bounds.extents.x+7)/(view.aspect*(selectedArea==8 ? .43f : .62f));
            float vertical=(bounds.extents.z+offset+7)*.88f;
            Fly(centre,Mathf.Clamp(Mathf.Max(15,horizontal,vertical),navigation.minZoom,navigation.maxZoom));
        }

        void NextArea()
        {
            for(int i=1;i<ZooExpansion.Count;i++)
            {
                int next=(selectedArea+i)%ZooExpansion.Count;
                if(herd.Data.AreaOpen(next)) continue;
                ShowArea(next);
                return;
            }
            OpenExpansionMap();
        }

        int MissingArea()
        {
            foreach(int id in ZooExpansion.Requires(selectedArea))
                if(!herd.Data.AreaOpen(id)) return id;
            return -1;
        }

        void ExpansionCard()
        {
            var data=herd.Data;
            int id=selectedArea, level=ZooExpansion.Level(id), price=ZooExpansion.Price(id), missing=MissingArea();
            bool open=data.AreaOpen(id), ready=data.CanExpand(id);
            int count=placement.AreaCells(id).Count;
            string action=open ? Word("배치 편집","Edit park") :
                missing>=0 ? Word(ZooExpansion.Name(missing,ko)+" 보기","View "+ZooExpansion.Name(missing,ko)) :
                !ready ? Word($"동물원 Lv.{level} 필요",$"Requires zoo Lv.{level}") :
                data.Gold<price ? Word($"{price-data.Gold:N0} G 부족",$"Need {price-data.Gold:N0} G") :
                Word($"{price:N0} G로 해금",$"Unlock for {price:N0} G");
            string condition=open ? Word("이용 가능한 땅이에요","Ready to build") :
                missing>=0 ? Word(ZooExpansion.Name(missing,ko)+"부터 열어 주세요","Open "+ZooExpansion.Name(missing,ko)+" first") :
                !ready ? Word($"현재 동물원 Lv.{data.zooLevel}",$"Current zoo Lv.{data.zooLevel}") :
                data.Gold<price ? Word($"보유 골드  {data.Gold:N0} G",$"Balance  {data.Gold:N0} G") :
                Word($"해금 후 잔액  {data.Gold-price:N0} G",$"Remaining  {data.Gold-price:N0} G");
            int areas = data.expansions.Count + (open ? 0 : 1);
            int grassLimit = ZooStore.LandAtExpansion(HabitatEnvironment.Grassland, areas);
            int forestLimit = ZooStore.LandAtExpansion(HabitatEnvironment.Forest, areas);
            int shoreLimit = ZooStore.LandAtExpansion(HabitatEnvironment.Waterside, areas);
            string limits = open ? Word("한도", "Limit") : Word("확장 후", "New limit");
            Summary(Word("지도 확장","LAND EXPANSION")+$"   {data.expansions.Count} / {ZooExpansion.Count}",
                ZooExpansion.Name(id,ko),splitAreas[id] ? Word($"두 구역 · 총 {count}칸",$"2 plots · {count} hexes") :
                    Word($"육각 타일 {count}칸",$"{count} hexes"),
                open ? Word("해금 완료","Unlocked") : $"Lv.{level}   ·   {price:N0} G",
                condition,limits+Word($"  초원 {grassLimit}  숲 {forestLimit}  수변 {shoreLimit}",
                    $"  Grass {grassLimit}  Forest {forestLimit}  Water {shoreLimit}"),
                open ? ZooIcon.Check : ready ? ZooIcon.Map : ZooIcon.Lock);
            Change(firstAction,Word("전체 지도","All areas"),ZooIcon.Map,Mist,Forest);
            Change(secondAction,Word("다음 구역","Next area"),ZooIcon.Arrow,Mist,Forest);
            bool enabled=open || missing>=0 || ready && data.Gold>=price;
            Change(primary,action,open ? ZooIcon.Edit : missing>=0 ? ZooIcon.Focus : ready ? ZooIcon.Coin : ZooIcon.Lock,
                enabled ? Emerald : Mist,enabled ? Color.white : Faded,enabled);
        }

        void ConfirmExpansion()
        {
            if(page!=Page.Expansion || editing || Shopping) return;
            int id=selectedArea;
            if(herd.Data.AreaOpen(id)) { Close(); ToggleEditing(); return; }
            int missing=MissingArea();
            if(missing>=0) { ShowArea(missing); return; }
            if(!herd.Data.CanExpand(id) || herd.Data.Gold<ZooExpansion.Price(id)) { UpdateLifeUI(); return; }
            if(!placement.UnlockArea(id)) { Notify(SaveError); return; }
            overlay.RefreshLandscape();
            Close();
            Fly(areaCentres[id],Mathf.Max(16,areaBounds[id].extents.x/view.aspect+6),false);
            Notify(Word($"{ZooExpansion.Name(id,ko)}  ·  {placement.AreaCells(id).Count}칸 해금 완료",
                $"{ZooExpansion.Name(id,ko)}  ·  {placement.AreaCells(id).Count} hexes unlocked"));
        }
    }
}
