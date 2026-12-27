using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooOfficeRoom
    {
        // Offsets are measured in the room camera's horizontal and vertical axes.
        // Keeping them in world units makes panning independent of the screen size.
        Vector2 pan;
        float fullHeight;
        public float Zoom { get; private set; } = 1;
        public const float MaxZoom = 5f;

        public Vector2 Project(Vector3 position)
        {
            Vector2 point = camera.WorldToViewportPoint(root.TransformPoint(position));
            return (point - viewport.min) / viewport.size;
        }

        Ray StageRay(Vector2 uv) => camera.ViewportPointToRay(viewport.min + Vector2.Scale(uv, viewport.size));

        public Vector3 FloorPoint(Vector2 uv)
        {
            var ray = StageRay(uv);
            var point = ray.GetPoint((root.position.y - ray.origin.y) / ray.direction.y);
            return root.InverseTransformPoint(point);
        }

        public int PickFurniture(Vector2 uv, OfficePose[] layout, bool personal = false)
        {
            var ray = StageRay(uv);
            ray.origin -= root.position;
            float nearest = float.MaxValue;
            int picked = -1;
            for (int i = 0; i < layout.Length; i++)
            {
                if (!layout[i].placed) continue;
                var kind = ZooState.FurnitureAt(i);
                var footprint = OfficeFloor.Bounds(kind, layout[i], personal);
                float height = kind switch
                {
                    StaffFurniture.Plants => 1.86f,
                    StaffFurniture.Desk => 1.32f,
                    StaffFurniture.Sofa => .98f,
                    StaffFurniture.Workstation => 1.55f,
                    StaffFurniture.MeetingTable => .81f,
                    StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2 => 1.02f,
                    _ => .7f
                };
                var box = new Bounds(new Vector3(footprint.center.x, height / 2, footprint.center.y),
                    new Vector3(footprint.width, height, footprint.height));
                if (!box.IntersectRay(ray, out float distance) || distance >= nearest) continue;
                nearest = distance;
                picked = i;
            }
            return picked;
        }

        Vector2 CameraAxes(Vector3 v) => new Vector2(Vector3.Dot(camera.transform.right, v),
            Vector3.Dot(camera.transform.up, v));

        public void LookAtArea(Vector3 point, float width, float height)
        {
            Fit();
            float zoom = 2 * fullHeight * Mathf.Min(viewport.width * aspect / width, viewport.height / height);
            FocusOn(point, Mathf.Max(1.1f, zoom));
        }

        public void FocusOn(Vector3 point, float zoom)
        {
            Zoom = Mathf.Clamp(zoom, 1, MaxZoom);
            pan = CameraAxes(point - shell.bounds.center);
            ApplyFrame();
        }

        public void ZoomAt(Vector2 uv, float factor)
        {
            float next = Mathf.Clamp(Zoom * factor, 1, MaxZoom);
            if (Mathf.Approximately(Zoom, next)) return;
            var anchor = FloorPoint(uv);
            Zoom = next;
            ApplyFrame();
            pan += CameraAxes(anchor - FloorPoint(uv));
            ApplyFrame();
        }

        public void Pan(Vector2 from, Vector2 to)
        {
            if (Zoom <= 1) return;
            pan += CameraAxes(FloorPoint(from) - FloorPoint(to));
            ApplyFrame();
        }

        void ApplyFrame()
        {
            if (fullHeight <= 0) return;
            float halfHeight = fullHeight / Zoom;
            var view = camera.transform;
            var bounds = shell.bounds;
            var e = bounds.extents;
            float Range(Vector3 v) => (Mathf.Abs(v.x)*e.x + Mathf.Abs(v.y)*e.y + Mathf.Abs(v.z)*e.z)
                * Mathf.Min(.92f, 1.4f * (1 - 1 / Zoom));
            var limits = new Vector2(Range(view.right), Range(view.up));
            pan = Vector2.Min(limits, Vector2.Max(-limits, pan));
            var offset = Vector2.one * .5f - viewport.center;
            camera.orthographicSize = halfHeight;
            view.position = root.TransformPoint(bounds.center) - view.forward * 38 +
                view.right * (pan.x + offset.x * aspect * 2 * halfHeight) +
                view.up * (pan.y + offset.y * 2 * halfHeight);
        }
    }
}
