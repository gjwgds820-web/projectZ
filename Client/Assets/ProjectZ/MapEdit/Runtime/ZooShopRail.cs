using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // Keep each pair of items aligned after a touch swipe, mouse drag or wheel step.
    public sealed class ZooShopRail : ScrollRect
    {
        int steps, target;
        float start;
        bool sliding, held;

        public void Configure(int extraColumns, int first)
        {
            steps = extraColumns;
            held = sliding = false;
            StopMovement();
            horizontal = steps > 0;
            target = Mathf.Clamp(first,0,steps);
            horizontalNormalizedPosition = steps == 0 ? 0 : (float)target / steps;
        }

        public void Step(int direction)
        {
            if (steps == 0) return;
            SetTarget((sliding ? target : Mathf.RoundToInt(horizontalNormalizedPosition * steps)) + direction);
        }

        void SetTarget(int column)
        {
            StopMovement();
            target = Mathf.Clamp(column, 0, steps);
            sliding = true;
        }

        public override void OnScroll(PointerEventData e)
        {
            var delta = e.scrollDelta;
            float wheel = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? -delta.x : delta.y;
            if (wheel != 0) Step(wheel > 0 ? -1 : 1);
        }

        public override void OnBeginDrag(PointerEventData e)
        {
            if (steps == 0 || e.button != PointerEventData.InputButton.Left) return;
            held = true;
            sliding = false;
            start = horizontalNormalizedPosition * steps;
            base.OnBeginDrag(e);
        }

        public override void OnEndDrag(PointerEventData e)
        {
            base.OnEndDrag(e);
            if (!held || e.button != PointerEventData.InputButton.Left) return;
            held = false;
            float position = horizontalNormalizedPosition * steps;
            int end = Mathf.RoundToInt(position);
            if (Mathf.Abs(position - start) > .16f && end == Mathf.RoundToInt(start))
                end += position > start ? 1 : -1;
            SetTarget(end);
        }

        protected override void LateUpdate()
        {
            if (sliding && !held && steps > 0)
            {
                float end = (float)target / steps;
                float value = Mathf.Lerp(horizontalNormalizedPosition, end, 1 - Mathf.Exp(-17 * Time.unscaledDeltaTime));
                if (Mathf.Abs(value - end) < .001f) { value = end; sliding = false; }
                horizontalNormalizedPosition = value;
            }
            base.LateUpdate();
        }
    }
}
