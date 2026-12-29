using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectZ.MapEdit
{
    public enum WaterPresentation
    {
        [InspectorName("2. 현재 상태 유지 (연속 수면)")] Continuous = 0,
        [InspectorName("1. 육각 수면")] Hexagonal = 1
    }

    // Visual ocean only. Original hex meshes and colliders remain the navigation surface.
    [ExecuteAlways, DefaultExecutionOrder(200), DisallowMultipleComponent]
    public sealed class HuntingOceanSurface : MonoBehaviour
    {
        [Header("Water Version")]
        public WaterPresentation presentation = WaterPresentation.Continuous;
        [Range(.005f, .08f), Tooltip("육각 반지름 대비 경계 두께입니다.")]
        public float hexEdgeWidth = .025f;
        [Range(0, 1), Tooltip("육각 경계의 진하기입니다. 물색은 두 버전이 공유합니다.")]
        public float hexEdgeStrength = .5f;
        [Header("Shared Water")]
        public ZooMap map;
        public Camera waterCamera;
        public Material waterMaterial;
        [Tooltip("Waterless coast meshes A through E, in order.")]
        public Mesh[] waterlessCoastMeshes = new Mesh[5];
        [Min(.2f)] public float vertexSpacing = .65f;
        [Min(4)] public float chunkSize = 16;
        [Min(0)] public float oceanMargin = 12;
        public float surfaceOffset = .003f;

        readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        readonly List<bool> originalVisibility = new List<bool>();
        readonly List<Mesh> generatedMeshes = new List<Mesh>();
        readonly List<MeshRenderer> beaches = new();
        bool landscapeShore;
        internal void UseLandscapeShore(bool active)
        {
            landscapeShore = active;
            foreach (var beach in beaches) if (beach) beach.forceRenderingOff = active;
        }
        GameObject generatedRoot;
        Material renderMaterial;
        int destination;
        bool appearanceDirty;
        bool rebuildWhenLoaded;
        WaterPresentation appliedPresentation;
        UniversalAdditionalCameraData cameraData;
        CameraOverrideOption originalDepth;
        bool configuredCamera;
        public int HiddenTileCount { get; private set; }
        public int CoastCount { get; private set; }
        public int ChunkCount => generatedMeshes.Count;
        public float WaterHeight { get; private set; }

        void OnEnable() { Rebuild(); }
        void OnValidate() { appearanceDirty = true; }
        void Update()
        {
            if (rebuildWhenLoaded && gameObject.scene.IsValid() && gameObject.scene.isLoaded) Rebuild();
            if (appearanceDirty || appliedPresentation != presentation) RefreshAppearance();
        }

        // Both versions share geometry/navigation; switching changes only shader parameters.
        public void SetPresentation(WaterPresentation value)
        {
            presentation = value;
            RefreshAppearance();
        }

        internal void SetDestination(int mapVariantId)
        {
            destination = mapVariantId;
            RefreshAppearance();
        }

        public void RefreshAppearance()
        {
            appearanceDirty = false;
            appliedPresentation = presentation;
            if (renderMaterial == null || waterMaterial == null || map == null) return;
            renderMaterial.SetColor("_WaterColor", destination == 2 ? new Color32(51, 158, 162, 255)
                : destination == 4 ? new Color32(67, 180, 222, 255) : waterMaterial.GetColor("_WaterColor"));
            renderMaterial.SetFloat("_LakeReflection", destination == 4 ? 1 : 0);
            renderMaterial.SetColor("_FoamColor", destination == 4 ? new Color32(255, 221, 186, 255)
                : waterMaterial.GetColor("_FoamColor"));
            renderMaterial.SetFloat("_HexGridEnabled", presentation == WaterPresentation.Hexagonal ? 1 : 0);
            renderMaterial.SetFloat("_HexEdgeWidth", Mathf.Clamp(hexEdgeWidth, .005f, .08f));
            renderMaterial.SetFloat("_HexEdgeStrength", Mathf.Clamp01(hexEdgeStrength));
            renderMaterial.SetFloat("_HexRadius", Mathf.Max(.01f, map.hexRadius));
            renderMaterial.SetFloat("_HexPointy", map.orientation == HexOrientation.PointyTop ? 1 : 0);
            renderMaterial.SetMatrix("_WaterWorldToGrid", map.transform.worldToLocalMatrix);
        }
        void OnDisable() { rebuildWhenLoaded = false; Release(); }

        [ContextMenu("Rebuild Water Surface")]
        public void Rebuild()
        {
            Release();
            rebuildWhenLoaded = false;
            if (!isActiveAndEnabled || !gameObject.scene.IsValid()) return;
            // ExecuteAlways.OnEnable can run before a reloaded scene becomes queryable.
            if (!gameObject.scene.isLoaded) { rebuildWhenLoaded = true; return; }
            if (map == null) map = GetComponent<ZooMap>();
            if (waterCamera == null) waterCamera = Camera.main;
            if (map == null || waterMaterial == null || waterMaterial.shader == null || !waterMaterial.shader.isSupported || !gameObject.scene.IsValid()) return;
            var tiles = map.GetSurfaceTiles();
            bool found = false;
            Bounds bounds = default;
            float height = float.NegativeInfinity;
            foreach (var tile in tiles)
            {
                if (!tile.gameObject.activeInHierarchy || tile.sourcePrefab == null || tile.sourcePrefab.name != "hex_water") continue;
                var filter = tile.GetComponentInChildren<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var b = PhysicalBounds(filter);
                if (!found) { bounds = b; found = true; } else bounds.Encapsulate(b);
                height = Mathf.Max(height, b.max.y);
            }
            if (!found) return;
            WaterHeight = height + surfaceOffset;
            // One owned material keeps both the source asset and SRP batching intact.
            renderMaterial = new Material(waterMaterial) { name = "Hunting Ocean (runtime)", hideFlags = HideFlags.DontSave };
            RefreshAppearance();
            generatedRoot = new GameObject("Ocean Surface (generated)") { hideFlags = HideFlags.DontSave };
            // A scene-root visual container avoids inheriting map scale or rotation.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(generatedRoot, gameObject.scene);

            foreach (var tile in tiles)
            {
                if (!tile.gameObject.activeInHierarchy || tile.sourcePrefab == null) continue;
                string name = tile.sourcePrefab.name;
                if (name == "hex_water")
                {
                    foreach (var renderer in tile.GetComponentsInChildren<Renderer>()) Hide(renderer);
                    HiddenTileCount++;
                }
                else if (name.StartsWith("hex_coast_", StringComparison.Ordinal) && !name.EndsWith("_waterless", StringComparison.Ordinal))
                {
                    int index = name.Length > 10 ? name[10] - 'A' : -1;
                    if (index < 0 || index >= waterlessCoastMeshes.Length || waterlessCoastMeshes[index] == null) continue;
                    var filter = tile.GetComponentInChildren<MeshFilter>();
                    var source = filter != null ? filter.GetComponent<MeshRenderer>() : null;
                    if (source == null) continue;
                    var coast = Visual("Waterless Coast", waterlessCoastMeshes[index], source.sharedMaterials);
                    coast.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
                    coast.transform.localScale = filter.transform.lossyScale;
                    var beach = coast.GetComponent<MeshRenderer>();
                    beach.shadowCastingMode = source.shadowCastingMode;
                    beach.forceRenderingOff = landscapeShore;
                    beaches.Add(beach);
                    Hide(source);
                    CoastCount++;
                }
            }

            float margin = oceanMargin;
            foreach (var sceneRoot in gameObject.scene.GetRootGameObjects())
            {
                var wildlife = sceneRoot.GetComponentInChildren<HuntingWildlifeArea>();
                if (wildlife != null && wildlife.map == map) margin = Mathf.Max(margin, wildlife.extraSeaWidth + 4);
            }
            float minX = bounds.min.x - margin, minZ = bounds.min.z - margin;
            float maxX = bounds.max.x + margin, maxZ = bounds.max.z + margin;
            float size = Mathf.Max(4, chunkSize), spacing = Mathf.Max(.2f, vertexSpacing);
            int columns = Mathf.CeilToInt((maxX - minX) / size), rows = Mathf.CeilToInt((maxZ - minZ) / size);
            for (int z = 0; z < rows; z++)
                for (int x = 0; x < columns; x++)
                    BuildChunk(minX + x * size, minZ + z * size,
                        Mathf.Min(size, maxX - minX - x * size), Mathf.Min(size, maxZ - minZ - z * size), spacing);

            if (waterCamera != null)
            {
                cameraData = waterCamera.GetComponent<UniversalAdditionalCameraData>();
                if (cameraData != null)
                {
                    originalDepth = cameraData.requiresDepthOption;
                    cameraData.requiresDepthOption = CameraOverrideOption.On;
                    configuredCamera = true;
                }
            }
            CurvedWorldController.ApplyTo(generatedRoot);
        }

        void Hide(Renderer renderer)
        {
            hiddenRenderers.Add(renderer);
            originalVisibility.Add(renderer.forceRenderingOff);
            // No changes to serialized enabled state, source meshes, source materials or collision.
            renderer.forceRenderingOff = true;
        }

        GameObject Visual(string label, Mesh mesh, Material[] materials)
        {
            var visual = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            visual.transform.SetParent(generatedRoot.transform, false);
            visual.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visual.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return visual;
        }

        void BuildChunk(float x, float z, float width, float depth, float spacing)
        {
            int nx = Mathf.CeilToInt(width / spacing), nz = Mathf.CeilToInt(depth / spacing);
            var vertices = new Vector3[(nx + 1) * (nz + 1)];
            var normals = new Vector3[vertices.Length];
            var indices = new int[nx * nz * 6];
            for (int j = 0; j <= nz; j++)
                for (int i = 0; i <= nx; i++)
                {
                    int k = j * (nx + 1) + i;
                    vertices[k] = new Vector3(i * width / nx, 0, j * depth / nz);
                    normals[k] = Vector3.up;
                }
            int t = 0;
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int k = j * (nx + 1) + i;
                    indices[t++] = k; indices[t++] = k + nx + 1; indices[t++] = k + 1;
                    indices[t++] = k + 1; indices[t++] = k + nx + 1; indices[t++] = k + nx + 2;
                }
            var mesh = new Mesh { name = "Continuous Water Grid", hideFlags = HideFlags.DontSave };
            if (vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices; mesh.normals = normals; mesh.triangles = indices;
            mesh.RecalculateBounds();
            generatedMeshes.Add(mesh);
            var chunk = Visual("Water Chunk", mesh, new[] { renderMaterial });
            chunk.transform.localPosition = new Vector3(x, WaterHeight, z);
        }

        static Bounds PhysicalBounds(MeshFilter filter)
        {
            var b = filter.sharedMesh.bounds;
            var result = new Bounds(filter.transform.TransformPoint(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                result.Encapsulate(filter.transform.TransformPoint(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return result;
        }

        void Release()
        {
            beaches.Clear();
            for (int i = 0; i < hiddenRenderers.Count; i++)
                if (hiddenRenderers[i] != null) hiddenRenderers[i].forceRenderingOff = originalVisibility[i];
            hiddenRenderers.Clear(); originalVisibility.Clear();
            HiddenTileCount = CoastCount = 0;
            if (configuredCamera && cameraData != null) cameraData.requiresDepthOption = originalDepth;
            configuredCamera = false; cameraData = null;
            if (generatedRoot != null) { generatedRoot.SetActive(false); Dispose(generatedRoot); }
            generatedRoot = null;
            foreach (var mesh in generatedMeshes) Dispose(mesh);
            generatedMeshes.Clear();
            Dispose(renderMaterial);
            renderMaterial = null;
        }

        static void Dispose(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
    }
}
