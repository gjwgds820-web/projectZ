using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectZ.MapEdit
{
    [ExecuteAlways, DefaultExecutionOrder(10000), DisallowMultipleComponent]
    public sealed class CurvedWorldController : MonoBehaviour
    {
        [Serializable] public sealed class MaterialPair { public Material original; public Material curved; }
        public Camera targetCamera;
        [Tooltip("0 = flat. Bends only along the camera forward direction; no sideways curvature.")]
        [Range(0, .015f)] public float curvature = .004f;
        [Tooltip("Keep the center of the camera's ground view flat while panning.")]
        public bool followCameraFocus = true;
        public Transform fixedOrigin;
        public float groundHeight;
        [Tooltip("Off keeps Scene view convenient for authoring. Game view is always curved.")]
        public bool previewInSceneView;
        public List<MaterialPair> materials = new List<MaterialPair>();

        sealed class Entry
        {
            public Renderer renderer;
            public Bounds flatBounds;
            public bool dynamic;
        }
        readonly List<Entry> entries = new List<Entry>();
        readonly List<Entry> moving = new List<Entry>();
        readonly Dictionary<Renderer, Entry> registered = new Dictionary<Renderer, Entry>();
        readonly Dictionary<Material, Material> replacements = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Material> originals = new Dictionary<Material, Material>();
        static readonly int OriginId = Shader.PropertyToID("_ProjectZCurveOrigin");
        static readonly int StrengthId = Shader.PropertyToID("_ProjectZCurveStrength");
        static readonly int DirectionId = Shader.PropertyToID("_ProjectZCurveDirection");
        Vector3 lastOrigin, lastDirection;
        float lastStrength = -1;
        [SerializeField, HideInInspector] bool originalOcclusion = true;
        [SerializeField, HideInInspector] Camera occlusionOwner;
        Vector3 previousRenderOrigin, renderOrigin;
        Vector3 previousRenderDirection, renderDirection;
        float previousRenderStrength, renderStrength;
        int renderedFrame = -1;
        static readonly int PreviousOriginId = Shader.PropertyToID("_ProjectZPreviousCurveOrigin");
        static readonly int PreviousStrengthId = Shader.PropertyToID("_ProjectZPreviousCurveStrength");
        static readonly int PreviousDirectionId = Shader.PropertyToID("_ProjectZPreviousCurveDirection");
        Camera configuredCamera;
        bool refreshWhenLoaded;
        public int RendererCount => entries.Count;
        public Vector3 BendDirection
        {
            get
            {
                if (targetCamera == null) return Vector3.forward;
                var direction = Vector3.ProjectOnPlane(targetCamera.transform.forward, Vector3.up);
                if (direction.sqrMagnitude < .000001f)
                    direction = Vector3.ProjectOnPlane(targetCamera.transform.up, Vector3.up);
                return direction.normalized;
            }
        }
        public Vector3 Origin
        {
            get
            {
                if (fixedOrigin != null) return fixedOrigin.position;
                var cam = targetCamera;
                if (cam == null) return transform.position;
                if (followCameraFocus)
                {
                    var ray = new Ray(cam.transform.position, cam.transform.forward);
                    if (new Plane(Vector3.up, new Vector3(0, groundHeight, 0)).Raycast(ray, out float t))
                        return ray.GetPoint(t);
                }
                return new Vector3(cam.transform.position.x, groundHeight, cam.transform.position.z);
            }
        }
        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            Refresh();
        }
        void OnDisable()
        {
            refreshWhenLoaded = false;
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            Shader.SetGlobalFloat(StrengthId, 0);
            Restore();
            if (configuredCamera != null) configuredCamera.useOcclusionCulling = originalOcclusion;
            configuredCamera = null; renderedFrame = -1;
        }
        void OnValidate()
        {
            curvature = Mathf.Clamp(curvature, 0, .015f);
            lastStrength = -1;
        }
        [ContextMenu("Refresh Scene Renderers")]
        public void Refresh()
        {
            if (!isActiveAndEnabled || !gameObject.scene.IsValid()) return;
            // Scene reload invokes ExecuteAlways.OnEnable before GetRootGameObjects is legal.
            if (!gameObject.scene.isLoaded) { refreshWhenLoaded = true; return; }
            refreshWhenLoaded = false;
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera != configuredCamera)
            {
                if (configuredCamera != null) configuredCamera.useOcclusionCulling = originalOcclusion;
                configuredCamera = targetCamera;
                if (configuredCamera != null)
                {
                    if (occlusionOwner != configuredCamera)
                    {
                        originalOcclusion = configuredCamera.useOcclusionCulling;
                        occlusionOwner = configuredCamera;
                    }
                    configuredCamera.useOcclusionCulling = false;
                }
            }
            replacements.Clear(); originals.Clear();
            foreach (var pair in materials)
            {
                if (pair == null || pair.original == null || pair.curved == null) continue;
                replacements[pair.original] = pair.curved;
                originals[pair.curved] = pair.original;
            }
            foreach (var root in gameObject.scene.GetRootGameObjects()) ApplyHierarchy(root);
            UpdateBounds(true);
        }
        public static void ApplyTo(GameObject root)
        {
            if (root == null || !root.scene.IsValid() || !root.scene.isLoaded) return;
            foreach (var sceneRoot in root.scene.GetRootGameObjects())
            {
                var controller = sceneRoot.GetComponentInChildren<CurvedWorldController>();
                if (controller != null && controller.isActiveAndEnabled)
                {
                    controller.ApplyHierarchy(root, true);
                    controller.UpdateBounds(false);
                    return;
                }
            }
        }
        public void ApplyHierarchy(GameObject root, bool dynamic = false)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var shared = renderer.sharedMaterials;
                bool curved = false, changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    if (replacements.TryGetValue(shared[i], out var replacement))
                    {
                        shared[i] = replacement; changed = true; curved = true;
                    }
                    else if (originals.ContainsKey(shared[i]) || shared[i].shader.name == "ProjectZ/Curved World/Water") curved = true;
                }
                if (changed) renderer.sharedMaterials = shared;
                if (!curved) continue;
                if (!registered.TryGetValue(renderer, out var entry))
                {
                    renderer.ResetBounds();
                    entry = new Entry { renderer = renderer, flatBounds = renderer.bounds };
                    registered.Add(renderer, entry);
                    entries.Add(entry);
                }
                // ApplyTo can be called on scenery that has since become movable.
                if (!entry.dynamic && (dynamic || renderer is SkinnedMeshRenderer))
                {
                    entry.dynamic = true;
                    moving.Add(entry);
                }
            }
        }
        void Restore()
        {
            foreach (var entry in entries)
            {
                if (entry.renderer == null) continue;
                var shared = entry.renderer.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                    if (shared[i] != null && originals.TryGetValue(shared[i], out var original)) shared[i] = original;
                entry.renderer.sharedMaterials = shared;
                entry.renderer.ResetBounds();
            }
            entries.Clear(); moving.Clear(); registered.Clear(); lastStrength = -1;
        }
        void LateUpdate()
        {
            if (refreshWhenLoaded)
            {
                if (gameObject.scene.IsValid() && gameObject.scene.isLoaded) Refresh();
                return;
            }
            UpdateBounds(false);
        }
        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            bool applies = camera == targetCamera || (previewInSceneView && camera.cameraType == CameraType.SceneView);
            if (applies)
            {
                if (renderedFrame != Time.frameCount)
                {
                    previousRenderOrigin = renderedFrame < 0 ? Origin : renderOrigin;
                    previousRenderStrength = renderedFrame < 0 ? curvature : renderStrength;
                    previousRenderDirection = renderedFrame < 0 ? BendDirection : renderDirection;
                    renderedFrame = Time.frameCount;
                }
                renderOrigin = Origin; renderStrength = curvature; renderDirection = BendDirection;
            }
            Shader.SetGlobalVector(PreviousOriginId, Application.isPlaying ? previousRenderOrigin : Origin);
            Shader.SetGlobalFloat(PreviousStrengthId, !applies ? 0 : Application.isPlaying ? previousRenderStrength : curvature);
            Shader.SetGlobalVector(PreviousDirectionId, Application.isPlaying ? previousRenderDirection : BendDirection);
            Shader.SetGlobalVector(DirectionId, BendDirection);
            Shader.SetGlobalVector(OriginId, Origin);
            Shader.SetGlobalFloat(StrengthId, applies ? curvature : 0);
            if (applies) UpdateBounds(false);
        }
        void UpdateBounds(bool force)
        {
            var origin = Origin;
            var direction = BendDirection;
            bool changed = force || origin != lastOrigin || direction != lastDirection || curvature != lastStrength;
            // A stationary camera only needs refreshed bounds on moving meshes.
            bool stale = false;
            foreach (var entry in changed ? entries : moving)
            {
                var r = entry.renderer;
                if (r == null) { stale = true; continue; }
                if (entry.dynamic)
                {
                    // Bounds override disables automatic updates, so query fresh skinned/world bounds first.
                    r.ResetBounds(); entry.flatBounds = r.bounds;
                }
                var b = entry.flatBounds;
                var min = b.min; var max = b.max;
                float centerDepth = Vector3.Dot(b.center - origin, direction);
                float depthExtent = Mathf.Abs(direction.x) * b.extents.x + Mathf.Abs(direction.z) * b.extents.z;
                float maxDepth = Mathf.Abs(centerDepth) + depthExtent;
                // Union of flat and bent bounds: safe for Scene view, color and shadow culling.
                min.y -= curvature * maxDepth * maxDepth;
                min -= Vector3.one * .05f;
                max += Vector3.one * .05f;
                b.SetMinMax(min, max);
                r.bounds = b;
            }
            if (stale)
            {
                entries.RemoveAll(e =>
                {
                    if (e.renderer != null) return false;
                    registered.Remove(e.renderer);
                    return true;
                });
                moving.RemoveAll(e => e.renderer == null);
            }
            lastOrigin = origin; lastDirection = direction; lastStrength = curvature;
        }
        public Vector3 BendPoint(Vector3 flatPoint)
        {
            float depth = Vector3.Dot(flatPoint - Origin, BendDirection);
            return flatPoint - Vector3.up * (curvature * depth * depth);
        }
        public bool TryGroundPoint(Ray ray, out Vector3 point)
            => TryGroundPoint(ray, groundHeight, out point);

        public bool TryGroundPoint(Ray ray, float height, out Vector3 point)
        {
            // Inverse picking against the displayed curved ground, returned in flat gameplay space.
            var pivot = Origin;
            var d = ray.direction;
            var r = ray.origin - pivot;
            var axis = BendDirection;
            float rayDepth = Vector3.Dot(d, axis);
            float originDepth = Vector3.Dot(r, axis);
            float a = curvature * rayDepth * rayDepth;
            float b = d.y + 2 * curvature * originDepth * rayDepth;
            float c = ray.origin.y - height + curvature * originDepth * originDepth;
            float t;
            if (Mathf.Abs(a) < .0000001f)
            {
                if (Mathf.Abs(b) < .0000001f) { point = default; return false; }
                t = -c / b;
            }
            else
            {
                float discriminant = b * b - 4 * a * c;
                if (discriminant < 0) { point = default; return false; }
                float squareRoot = Mathf.Sqrt(discriminant);
                // Stable quadratic solve avoids cancellation as curvature tends to zero.
                float q = -.5f * (b + (b >= 0 ? squareRoot : -squareRoot));
                float t1 = q / a;
                float t2 = Mathf.Abs(q) > .0000001f ? c / q : float.PositiveInfinity;
                t = t1 >= 0 && t2 >= 0 ? Mathf.Min(t1, t2) : Mathf.Max(t1, t2);
            }
            if (t < 0 || float.IsNaN(t) || float.IsInfinity(t)) { point = default; return false; }
            point = ray.GetPoint(t); point.y = height;
            return true;
        }
    }
}
