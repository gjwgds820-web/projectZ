using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    [InitializeOnLoad]
    public static class WildlifeTableEditor
    {
        public const string JsonAssetPath = "Assets/ProjectZ/Data/Tables/Wildlife.json";
        public const string CatalogPath = "Assets/ProjectZ/MapEdit/Wildlife/WildlifeCatalog.asset";
        public static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
        public static string JsonSourcePath => Path.Combine(ProjectRoot, "DataTable/Json/Wildlife.xlsx.json");
        public static string ExcelSourcePath => Path.Combine(ProjectRoot, "DataTable/Excel/Wildlife/Wildlife.xlsx");

        static WildlifeTableEditor() { EditorApplication.playModeStateChanged += BeforePlay; }
        static void BeforePlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            var spawners = UnityEngine.Object.FindObjectsByType<HuntingWildlifeSpawner>(FindObjectsSortMode.None);
            if (spawners.Length == 0) return;
            try
            {
                EnsureConverted();
                var table = SyncJson();
                foreach (var spawner in spawners)
                {
                    if (spawner.catalog == null) throw new InvalidOperationException("Wildlife Catalog is not assigned.");
                    spawner.catalog.Validate(table);
                    if (spawner.tableJson == null || AssetDatabase.GetAssetPath(spawner.tableJson) != JsonAssetPath)
                        throw new InvalidOperationException("Assign the imported Wildlife.json to the spawner.");
                }
            }
            catch (Exception error)
            {
                Debug.LogError("[Wildlife][Table] Play 취소: " + error.Message);
                EditorApplication.isPlaying = false;
            }
        }
        public static void EnsureConverted()
        {
            if (!File.Exists(JsonSourcePath)) throw new FileNotFoundException("JSONConverter로 먼저 변환해 주세요.", JsonSourcePath);
            if (File.Exists(ExcelSourcePath) && File.GetLastWriteTimeUtc(ExcelSourcePath) > File.GetLastWriteTimeUtc(JsonSourcePath))
                throw new InvalidOperationException("Excel이 JSON보다 최신입니다. Excel 저장/닫기 후 JSONConverter의 변환시작을 눌러 주세요.");
        }
        public static WildlifeTable SyncJson()
        {
            if (!File.Exists(JsonSourcePath)) throw new FileNotFoundException("Missing converted JSON", JsonSourcePath);
            string json = File.ReadAllText(JsonSourcePath);
            var table = WildlifeTable.Parse(json);
            string target = Path.Combine(Application.dataPath, "ProjectZ/Data/Tables/Wildlife.json");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (!File.Exists(target) || File.ReadAllText(target) != json)
            {
                File.WriteAllText(target, json, new System.Text.UTF8Encoding(false));
                AssetDatabase.ImportAsset(JsonAssetPath, ImportAssetOptions.ForceUpdate);
            }
            return table;
        }
        [MenuItem("ProjectZ/Tables/Import Wildlife JSON")]
        public static void Import()
        {
            EnsureConverted();
            var table = SyncJson();
            Debug.Log("[Wildlife][Table] JSON 검수/반영 완료: 동물 " + table.Animals.Count +
                ", 생성 그룹 " + table.Groups.Count + ", 확률 항목 " + table.Entries.Count);
        }

        [MenuItem("ProjectZ/Wildlife/Use Random Table Spawning")]
        public static void Install()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            if (SceneManager.GetActiveScene().name != "HuntingGround") throw new InvalidOperationException("Open HuntingGround.");
            EnsureConverted();
            var table = SyncJson();
            AssetDatabase.Refresh();
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<WildlifeCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            foreach (var animal in table.Animals.Values)
            {
                var binding = catalog.Find(animal.PrefabKey);
                if (binding == null)
                {
                    binding = new WildlifeCatalog.Binding { key = animal.PrefabKey };
                    catalog.bindings.Add(binding);
                }
                string path = AssetDatabase.FindAssets(animal.PrefabKey + " t:Prefab")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => p.Contains("Quirky Series/") && p.EndsWith("/Prefabs/" + animal.PrefabKey + ".prefab"));
                if (path == null) throw new InvalidOperationException("Prefab not found: " + animal.PrefabKey);
                binding.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var animator = binding.prefab.GetComponentInChildren<Animator>();
                binding.controller = HuntingWildlifeSetup.CreateController(animal.PrefabKey,
                    animator.runtimeAnimatorController.animationClips, animal.Habitat == WildlifeHabitat.Sea);
            }
            catalog.Validate(table);
            EditorUtility.SetDirty(catalog);
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            if (area == null) throw new InvalidOperationException("Hunting wildlife area is missing.");
            Undo.RecordObject(area.gameObject, "Enable table-driven wildlife");
            area.gameObject.name = "Wildlife_Random";
            var spawner = area.GetComponent<HuntingWildlifeSpawner>();
            if (spawner == null) spawner = Undo.AddComponent<HuntingWildlifeSpawner>(area.gameObject);
            Undo.RecordObject(spawner, "Assign wildlife tables");
            spawner.area = area; spawner.catalog = catalog;
            spawner.tableJson = AssetDatabase.LoadAssetAtPath<TextAsset>(JsonAssetPath);
            spawner.fixedSeed = 0; spawner.logSpawnDetails = true;
            // Remove only the previous hand-placed wildlife. Terrain, trees and camera are untouched.
            foreach (var animal in area.GetComponentsInChildren<HuntingWildlifeAgent>(true))
                Undo.DestroyObjectImmediate(animal.gameObject);
            foreach (string name in new[] { "Land_7", "Sea_3" })
            {
                var oldGroup = area.transform.Find(name);
                if (oldGroup != null && oldGroup.childCount == 0) Undo.DestroyObjectImmediate(oldGroup.gameObject);
            }
            EditorUtility.SetDirty(spawner);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(area.gameObject.scene);
            EditorSceneManager.SaveScene(area.gameObject.scene);
            Selection.activeGameObject = area.gameObject;
            Debug.Log("[Wildlife][Table] 설치 완료. Play마다 새 Seed로 육상/바다 개체를 추첨합니다.");
        }
    }
    public sealed class WildlifeTableBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report)
        {
            // Editor source files need not ship with the player. The checked TextAsset is packaged.
            WildlifeTableEditor.EnsureConverted();
            var table = WildlifeTableEditor.SyncJson();
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>(WildlifeTableEditor.CatalogPath);
            if (catalog == null) throw new BuildFailedException("Wildlife Catalog is missing.");
            catalog.Validate(table);
        }
    }
}
