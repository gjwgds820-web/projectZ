using UnityEngine;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        bool grabbedPlacement, draggingPlacement;
        Cell grabOrigin;
        Vector3 grabPoint;

        bool GroundPoint(Vector2 point,out Vector3 world)
        {
            var ray=view.ScreenPointToRay(point);
            bool hit=new Plane(map.transform.up,map.transform.position).Raycast(ray,out float distance);
            world=ray.GetPoint(distance);
            return hit;
        }

        bool OverPlacement(Vector2 screen)
        {
            if(!isActiveAndEnabled || !canvas || !canvas.enabled || Shopping) return false;
            if (CanStartPath(screen)) return true;
            bool kiosk=page==Page.Site && shopPreview && shopCell.HasValue;
            if(!kiosk && (!editing || selected==null || proposal==null)) return false;
            if(!GroundCell(screen,out var cell)) return false;
            if(!kiosk && proposal.cells.Contains(cell)) return true;
            var at=kiosk ? shopPreview.position : proposal.position;
            Vector2 centre=view.WorldToScreenPoint(at);
            float radius=Mathf.Max(30*canvas.scaleFactor,map.hexRadius*view.pixelHeight/(2*view.orthographicSize));
            // Include the upper silhouette of small buildings as well as their base.
            var d=screen-centre;
            return Mathf.Abs(d.x)<radius && d.y>-.75f*radius && d.y<1.55f*radius;
        }

        void DragPlacement(Vector2 point,bool pan)
        {
            if(!editing && (page!=Page.Site || !shopPreview || !shopCell.HasValue)) return;
            if(editing && selected==null) return;
            Rect area=lastSafeArea;
            if(pan && area.width>0 && area.height>0)
            {
                float margin=Mathf.Min(75*canvas.scaleFactor,area.height*.12f);
                float Push(float fromEdge) => Mathf.Clamp01(1-fromEdge/margin);
                var motion=new Vector3(Push(area.xMax-point.x)-Push(point.x-area.xMin),0,
                    Push(area.yMax-point.y)-Push(point.y-area.yMin));
                if(motion.sqrMagnitude>0)
                {
                    navigation.focus+=motion*(view.orthographicSize*1.35f*Mathf.Min(.05f,Time.unscaledDeltaTime));
                    navigation.ApplyView();
                }
            }
            if(!GroundPoint(point,out var now)) return;
            // Preserve the point grabbed, even if the user picked up the corner of an exhibit.
            var dest=placement.Centre(grabOrigin)+now-grabPoint;
            if(editing)
            {
                var next=placement.CellAt(dest);
                if(next==target) return;
                target=next;
                PreviewMove();
                return;
            }
            float best=map.hexRadius*map.hexRadius*3;
            var candidate=shopCell.Value;
            foreach(var site in sites)
            {
                var distance=(placement.Centre(site.cell)-dest).sqrMagnitude;
                if(distance>=best) continue;
                best=distance;
                candidate=site.cell;
            }
            if(candidate==shopCell.Value) return;
            bool firstChoice = !SiteChosen;
            shopCell=candidate;
            shopPreview.SetPositionAndRotation(guests.Roads.KioskPosition(candidate),guests.Roads.KioskRotation(candidate));
            if (firstChoice) UpdateLifeUI();
        }
    }
}
