using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class MapSampleFactory
    {
        const string Samples = "Assets/ProjectZ/MapAuthoring/Samples";

        [MenuItem("Tools/Project Z/Map/Create Editable Map Prefab")]
        public static void CreateFromMenu()
        {
            string path = CreateSample();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EditorGUIUtility.PingObject(Selection.activeObject);
            PrefabStageUtility.OpenPrefab(path);
        }

        public static string CreateSample()
        {
            Directory.CreateDirectory(Samples);
            AssetDatabase.Refresh();
            var grass = MaterialAsset("Grass", new Color(.48f, .72f, .32f));
            var forest = MaterialAsset("Forest", new Color(.24f, .52f, .32f));
            var water = MaterialAsset("Water", new Color(.32f, .65f, .82f));
            var pathMaterial = MaterialAsset("Path", new Color(.81f, .72f, .52f));
            var wood = MaterialAsset("Fence", new Color(.55f, .33f, .16f));
            var grassTile = TilePrefab("Hex_Grass", grass);
            var forestTile = TilePrefab("Hex_Forest", forest);
            var waterTile = TilePrefab("Hex_Water", water);
            var pathTile = TilePrefab("Hex_Path", pathMaterial);
            var fence = FencePrefab(wood);
            var scene = EditorSceneManager.NewPreviewScene();
            GameObject root = null;
            try
            {
                root = new GameObject("ZooMap_Editable");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
                var map = root.AddComponent<ZooMap>();
                map.fencePrefab = fence;
                var region = MapAuthoringTools.AddHabitat(map);
                region.displayName = "초원 · 4타일";
                region.environment = HabitatEnvironment.Grassland;
                region.capacity = 5;
                map.tilePrefab = grassTile;
                foreach (var p in new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(1, 1) })
                    MapAuthoringTools.AddTile(map, p, MapTileKind.Habitat, region);
                region.gates.Add(new HabitatGate { coordinate = Vector2Int.zero, edge = 4 });
                region = MapAuthoringTools.AddHabitat(map);
                region.displayName = "숲 · 7타일";
                region.environment = HabitatEnvironment.Forest;
                region.editorColor = new Color(.2f, .65f, .4f, .7f);
                region.capacity = 6;
                region.initiallyUnlocked = false;
                region.expansionId = "land_forest";
                map.tilePrefab = forestTile;
                var centre = new Vector2Int(4, 0);
                MapAuthoringTools.AddTile(map, centre, MapTileKind.Habitat, region);
                foreach (var d in HexGrid.Directions) MapAuthoringTools.AddTile(map, centre + d, MapTileKind.Habitat, region);
                region = MapAuthoringTools.AddHabitat(map);
                region.displayName = "수변 · 9타일";
                region.environment = HabitatEnvironment.Waterside;
                region.editorColor = new Color(.2f, .65f, .95f, .7f);
                region.capacity = 8;
                region.initiallyUnlocked = false;
                region.expansionId = "land_water";
                map.tilePrefab = waterTile;
                for (int q = 7; q < 10; q++) for (int r = -1; r < 2; r++)
                    MapAuthoringTools.AddTile(map, new Vector2Int(q, r), MapTileKind.Habitat, region);
                map.tilePrefab = pathTile;
                for (int q = 0; q < 10; q++) MapAuthoringTools.AddTile(map, new Vector2Int(q, -3), MapTileKind.Path, null);
                AddFacility(map, MapFacilityKind.Entrance, new Vector2Int(0, -4));
                AddFacility(map, MapFacilityKind.RestRoom, new Vector2Int(2, -4));
                AddFacility(map, MapFacilityKind.Shelter, new Vector2Int(4, -4));
                AddFacility(map, MapFacilityKind.StaffOffice, new Vector2Int(6, -4));
                AddFacility(map, MapFacilityKind.Transport, new Vector2Int(8, -4));
                map.tilePrefab = grassTile;
                MapAuthoringTools.RebuildFences(map);
                string output = AssetDatabase.GenerateUniqueAssetPath(Samples + "/ZooMap_Editable.prefab");
                PrefabUtility.SaveAsPrefabAsset(root, output);
                AssetDatabase.SaveAssets();
                return output;
            }
            finally { if (root != null) UnityEngine.Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void AddFacility(ZooMap map, MapFacilityKind kind, Vector2Int cell)
        {
            var facility = MapAuthoringTools.AddFacility(map, kind);
            facility.transform.localPosition = map.CellPosition(cell);
        }

        static Material MaterialAsset(string name, Color color)
        {
            string path = Samples + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = Shader.Find("Project Z/Map Preview");
            if (shader == null) throw new InvalidOperationException("MapPreview.shader가 import될 때까지 기다려주세요.");
            var mat = new Material(shader) { name = name, color = color };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static GameObject TilePrefab(string name, Material material)
        {
            string path = Samples + "/" + name + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            string meshPath = Samples + "/Hex_Preview.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Hex_Preview" };
                var vertices = new Vector3[13];
                var colors = new Color[13];
                var indices = new int[54];
                colors[0] = Color.white;
                for (int i = 0; i < 6; i++)
                {
                    vertices[1 + i] = HexGrid.Corner(i, 1, HexOrientation.FlatTop);
                    vertices[7 + i] = vertices[1 + i] - Vector3.up * .18f;
                    colors[1 + i] = Color.white;
                    colors[7 + i] = new Color(.65f, .65f, .65f);
                    int n = (i + 1) % 6, k = i * 9;
                    indices[k] = 0; indices[k + 1] = 1 + n; indices[k + 2] = 1 + i;
                    indices[k + 3] = 1 + i; indices[k + 4] = 7 + n; indices[k + 5] = 7 + i;
                    indices[k + 6] = 1 + i; indices[k + 7] = 1 + n; indices[k + 8] = 7 + n;
                }
                mesh.vertices = vertices; mesh.colors = colors; mesh.triangles = indices;
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            var go = new GameObject(name);
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                return PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static GameObject FencePrefab(Material material)
        {
            string path = Samples + "/Fence_Preview.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            var root = new GameObject("Fence_Preview");
            try
            {
                foreach (float y in new[] { .18f, .38f })
                {
                    var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rail.name = "Rail"; rail.transform.SetParent(root.transform, false);
                    rail.transform.localPosition = new Vector3(0, y, 0);
                    rail.transform.localScale = new Vector3(1, .06f, .06f);
                    rail.GetComponent<MeshRenderer>().sharedMaterial = material;
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
