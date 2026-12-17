using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class KayKitHexSetup
    {
        public const string Source = "Assets/ThirdParty/KayKit/Packs/KayKit - Medieval Hexagon Pack (for Unity)/Prefabs/tiles";
        public const string PalettePath = "Assets/ProjectZ/MapAuthoring/Samples/KayKit_HexPalette.asset";
        public const string StarterPath = "Assets/ProjectZ/Maps/HuntingGround_Island.prefab";

        [MenuItem("Tools/Project Z/Map/Create or Refresh KayKit Hex Palette")]
        public static void RefreshPaletteMenu()
        {
            Selection.activeObject = CreatePalette();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        public static HexTilePalette CreatePalette()
        {
            if (!AssetDatabase.IsValidFolder(Source))
                throw new InvalidOperationException("KayKit Medieval Hexagon Pack의 Prefabs/tiles 폴더를 찾지 못했습니다.");
            var grass = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "/base/hex_grass.prefab");
            if (grass == null) throw new InvalidOperationException("hex_grass.prefab이 필요합니다.");
            var bounds = LocalMeshBounds(grass);
            float radius = Mathf.Max(bounds.size.x, bounds.size.z) * .5f;
            if (radius < .01f || bounds.size.y < .01f) throw new InvalidOperationException("기준 타일 크기를 측정하지 못했습니다.");
            float scale = 1 / radius;
            bool pointy = bounds.size.z > bounds.size.x;
            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { Source })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).StartsWith("hex_", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            var palette = AssetDatabase.LoadAssetAtPath<HexTilePalette>(PalettePath);
            bool isNew = palette == null;
            if (isNew) palette = ScriptableObject.CreateInstance<HexTilePalette>();
            else Undo.RecordObject(palette, "KayKit 팔레트 갱신");
            palette.layerHeight = bounds.size.y * scale;
            palette.tiles.Clear();
            foreach (string path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                string relative = path.Substring(Source.Length + 1);
                palette.tiles.Add(new HexTileBrush {
                    prefab = prefab, label = prefab.name,
                    category = relative.Substring(0, relative.IndexOf('/')),
                    offset = new Vector3(0, -bounds.max.y * scale, 0),
                    euler = new Vector3(0, pointy ? -30 : 0, 0),
                    scale = Vector3.one * scale
                });
            }
            if (isNew) AssetDatabase.CreateAsset(palette, PalettePath);
            EditorUtility.SetDirty(palette);
            AssetDatabase.SaveAssets();
            Debug.Log("KayKit hex palette: " + paths.Length + " prefabs, layer height " + palette.layerHeight);
            return palette;
        }

        public static Bounds LocalMeshBounds(GameObject prefab)
        {
            bool first = true;
            var result = new Bounds();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var b = filter.sharedMesh.bounds;
                var matrix = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = matrix.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (first) { result = new Bounds(corner, Vector3.zero); first = false; }
                    else result.Encapsulate(corner);
                }
            }
            return result;
        }

        public static void ApplyPalette(ZooMap map, HexTilePalette palette)
        {
            if (palette == null) throw new InvalidOperationException("KayKit 팔레트를 먼저 생성하세요.");
            Undo.RecordObject(map, "KayKit 팔레트 적용");
            map.tilePalette = palette;
            map.layerHeight = palette.layerHeight * map.hexRadius;
            PrefabUtility.RecordPrefabInstancePropertyModifications(map);
            MapAuthoringTools.SnapTiles(map);
        }

        [MenuItem("Tools/Project Z/Map/Create KayKit Map Prefab")]
        public static void CreateStarterMenu()
        {
            string path = CreateStarter(CreatePalette());
            PrefabStageUtility.OpenPrefab(path);
        }

        public static string CreateStarter(HexTilePalette palette)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("ZooMap_KayKit");
                SceneManager.MoveGameObjectToScene(root, scene);
                var map = root.AddComponent<ZooMap>();
                map.mapId = "zoo_kaykit";
                map.tilePalette = palette;
                map.layerHeight = palette.layerHeight;
                var grass = palette.tiles.First(t => t.label == "hex_grass");
                map.tilePrefab = grass.prefab;
                MapAuthoringTools.AddTile(map, Vector2Int.zero, MapTileKind.Decoration, null, grass);
                foreach (var direction in HexGrid.Directions)
                    MapAuthoringTools.AddTile(map, direction, MapTileKind.Decoration, null, grass);
                MapAuthoringTools.AddTile(map, Vector2Int.zero, MapTileKind.Decoration, null, grass);
                MapAuthoringTools.AddTile(map, Vector2Int.zero, MapTileKind.Decoration, null, grass);
                MapAuthoringTools.AddTile(map, new Vector2Int(1, 0), MapTileKind.Decoration, null, grass);
                string path = AssetDatabase.GenerateUniqueAssetPath(StarterPath);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
                return path;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
