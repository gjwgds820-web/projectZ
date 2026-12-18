using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // ScrollRect handles flick velocity and deceleration. Only an explicit arrow
    // tap has a destination, and dragging immediately takes control back.
    public sealed class ZooShopRail : ScrollRect
    {
        int steps;
        float target;
        bool sliding;

        public void Configure(int extraColumns, int first)
        {
            steps=extraColumns;
            sliding=false;
            StopMovement();
            horizontal=steps>0;
            horizontalNormalizedPosition=steps==0 ? 0 : Mathf.Clamp01((float)first/steps);
        }

        public void Step(int direction)
        {
            if(steps==0) return;
            StopMovement();
            target=Mathf.Clamp01((sliding ? target : horizontalNormalizedPosition)+(float)direction/steps);
            sliding=true;
        }

        public override void OnScroll(PointerEventData e)
        {
            if(steps==0) return;
            sliding=false;
            var delta=e.scrollDelta;
            float wheel=Mathf.Abs(delta.x)>Mathf.Abs(delta.y) ? delta.x : -delta.y;
            float width=viewport.rect.width;
            float speed=Mathf.Clamp(velocity.x-wheel*width*.31f,-width*2,width*2);
            velocity=new Vector2(speed,0);
        }

        public override void OnInitializePotentialDrag(PointerEventData e)
        {
            sliding=false;
            base.OnInitializePotentialDrag(e);
        }

        public override void OnBeginDrag(PointerEventData e)
        {
            sliding=false;
            base.OnBeginDrag(e);
        }

        protected override void LateUpdate()
        {
            if(sliding)
            {
                float p=Mathf.Lerp(horizontalNormalizedPosition,target,1-Mathf.Exp(-15*Time.unscaledDeltaTime));
                if(Mathf.Abs(p-target)<.0005f){ p=target; sliding=false; }
                horizontalNormalizedPosition=p;
            }
            base.LateUpdate();
        }
    }
}
