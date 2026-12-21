using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    [InitializeOnLoad]
    public static class ZooKeeperTableEditor
    {
        public const string JsonAssetPath = "Assets/ProjectZ/Resources/Tables/ZooKeepers.json";
        public static string ExcelSourcePath => Path.Combine(WildlifeTableEditor.ProjectRoot, "DataTable/Excel/ZooKeepers.xlsx");
        public static string JsonSourcePath => Path.Combine(WildlifeTableEditor.ProjectRoot, "DataTable/Json/ZooKeepers.xlsx.json");

        static ZooKeeperTableEditor() => EditorApplication.playModeStateChanged += BeforePlay;

        static void BeforePlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            try { SyncJson(); }
            catch (Exception error)
            {
                Debug.LogError("[ZooKeepers] 사육사 명단을 불러오지 못해 플레이를 중지합니다. " + error.Message);
                EditorApplication.isPlaying = false;
            }
        }

        public static ZooKeeperTable SyncJson()
        {
            bool hasWorkbook = File.Exists(ExcelSourcePath);
            string json;
            if (hasWorkbook)
            {
                var doc = WildlifeWorkbookReader.Read(ExcelSourcePath, book => new ZooKeeperTable.Document
                {
                    Keeper = book.Rows<ZooKeeperTable.Row>("Keeper", requireAllColumns: true)
                });
                json = JsonUtility.ToJson(doc, true) + "\n";
            }
            else
            {
                // A standalone Unity checkout may contain only the packaged table.
                string source = File.Exists(JsonSourcePath) ? JsonSourcePath :
                    Path.Combine(Application.dataPath, JsonAssetPath.Substring("Assets/".Length));
                if (!File.Exists(source))
                    throw new FileNotFoundException("ZooKeepers.xlsx와 변환한 사육사 JSON을 찾을 수 없습니다.", ExcelSourcePath);
                json = File.ReadAllText(source);
            }

            // A broken spreadsheet must never overwrite either copy of the last valid roster.
            var table = ZooKeeperTable.Parse(json);
            WorkbookJson<ZooKeeperTable.Document>.Publish(json, JsonAssetPath, hasWorkbook ? JsonSourcePath : null);
            ZooKeeperTable.InvalidateCache();
            return table;
        }

        [MenuItem("Tools/Project Z/Tables/Import Zoo Keepers XLSX")]
        public static void Import()
        {
            var table = SyncJson();
            Debug.Log($"[ZooKeepers] 사육사 {table.Count}명의 명단을 반영했습니다.");
        }
    }

    public sealed class ZooKeeperTableBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            ZooKeeperTableEditor.SyncJson();
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(ZooKeeperTableEditor.JsonAssetPath);
            if (!asset) throw new BuildFailedException("빌드에 포함할 ZooKeepers.json이 없습니다.");
            ZooKeeperTable.Parse(asset.text);
        }
    }
}
