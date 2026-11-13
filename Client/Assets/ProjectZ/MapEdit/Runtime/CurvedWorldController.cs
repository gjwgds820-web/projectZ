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
        [Tooltip("0 = flat. The original quadratic world-bending formula.")]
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
        readonly HashSet<Renderer> registered = new HashSet<Renderer>();
        readonly Dictionary<Material, Material> replacements = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Material> originals = new Dictionary<Material, Material>();
        static readonly int OriginId = Shader.PropertyToID("_ProjectZCurveOrigin");
        static readonly int StrengthId = Shader.PropertyToID("_ProjectZCurveStrength");
        Vector3 lastOrigin;
        float lastStrength = -1;
        [SerializeField, HideInInspector] bool originalOcclusion = true;
        [SerializeField, HideInInspector] Camera occlusionOwner;
        Vector3 previousRenderOrigin, renderOrigin;
        float previousRenderStrength, renderStrength;
        int renderedFrame = -1;
        static readonly int PreviousOriginId = Shader.PropertyToID("_ProjectZPreviousCurveOrigin");
        static readonly int PreviousStrengthId = Shader.PropertyToID("_ProjectZPreviousCurveStrength");
        Camera configuredCamera;
        public int RendererCount => entries.Count;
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
            if (root == null) return;
            foreach (var sceneRoot in root.scene.GetRootGameObjects())
            {
                var controller = sceneRoot.GetComponentInChildren<CurvedWorldController>();
                if (controller != null && controller.isActiveAndEnabled)
                {
                    controller.ApplyHierarchy(root, true);
                    controller.UpdateBounds(true);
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
                    else if (originals.ContainsKey(shared[i])) curved = true;
                }
                if (changed) renderer.sharedMaterials = shared;
                if (curved && registered.Add(renderer))
                {
                    renderer.ResetBounds();
                    entries.Add(new Entry { renderer = renderer, flatBounds = renderer.bounds,
                        dynamic = dynamic || renderer is SkinnedMeshRenderer });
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
            entries.Clear(); registered.Clear(); lastStrength = -1;
        }
        void LateUpdate() { UpdateBounds(false); }
        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            bool applies = camera == targetCamera || (previewInSceneView && camera.cameraType == CameraType.SceneView);
            if (applies)
            {
                if (renderedFrame != Time.frameCount)
                {
                    previousRenderOrigin = renderedFrame < 0 ? Origin : renderOrigin;
                    previousRenderStrength = renderedFrame < 0 ? curvature : renderStrength;
                    renderedFrame = Time.frameCount;
                }
                renderOrigin = Origin; renderStrength = curvature;
            }
            Shader.SetGlobalVector(PreviousOriginId, Application.isPlaying ? previousRenderOrigin : Origin);
            Shader.SetGlobalFloat(PreviousStrengthId, !applies ? 0 : Application.isPlaying ? previousRenderStrength : curvature);
            Shader.SetGlobalVector(OriginId, Origin);
            Shader.SetGlobalFloat(StrengthId, applies ? curvature : 0);
            if (applies) UpdateBounds(false);
        }
        void UpdateBounds(bool force)
        {
            var origin = Origin;
            bool changed = force || origin != lastOrigin || curvature != lastStrength;
            foreach (var entry in entries)
            {
                var r = entry.renderer;
                if (r == null) continue;
                if (entry.dynamic)
                {
                    // Bounds override disables automatic updates, so query fresh skinned/world bounds first.
                    r.ResetBounds(); entry.flatBounds = r.bounds;
                }
                if (!changed && !entry.dynamic) continue;
                var b = entry.flatBounds;
                var min = b.min; var max = b.max;
                float dx = Mathf.Max(Mathf.Abs(min.x - origin.x), Mathf.Abs(max.x - origin.x));
                float dz = Mathf.Max(Mathf.Abs(min.z - origin.z), Mathf.Abs(max.z - origin.z));
                // Union of flat and bent bounds: safe for Scene view, color and shadow culling.
                min.y -= curvature * (dx * dx + dz * dz);
                min -= Vector3.one * .05f;
                max += Vector3.one * .05f;
                b.SetMinMax(min, max);
                r.bounds = b;
            }
            lastOrigin = origin; lastStrength = curvature;
        }
        public Vector3 BendPoint(Vector3 flatPoint)
        {
            var d = flatPoint - Origin;
            return flatPoint - Vector3.up * (curvature * (d.x * d.x + d.z * d.z));
        }
        public bool TryGroundPoint(Ray ray, out Vector3 point)
        {
            // Inverse picking against the displayed curved ground, returned in flat gameplay space.
            var pivot = Origin;
            var d = ray.direction;
            var r = ray.origin - pivot;
            float a = curvature * (d.x * d.x + d.z * d.z);
            float b = d.y + 2 * curvature * (r.x * d.x + r.z * d.z);
            float c = ray.origin.y - groundHeight + curvature * (r.x * r.x + r.z * r.z);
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
            point = ray.GetPoint(t); point.y = groundHeight;
            return true;
        }
    }
}
