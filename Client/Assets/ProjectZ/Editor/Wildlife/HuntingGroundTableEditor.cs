using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    [InitializeOnLoad]
    public static class HuntingGroundTableEditor
    {
        public const string JsonAssetPath = "Assets/ProjectZ/Resources/Tables/HuntingGrounds.json";
        public static string ExcelSourcePath => Path.Combine(WildlifeTableEditor.ProjectRoot, "DataTable/Excel/HuntingGrounds.xlsx");
        public static string JsonSourcePath => Path.Combine(WildlifeTableEditor.ProjectRoot, "DataTable/Json/HuntingGrounds.xlsx.json");

        static HuntingGroundTableEditor() => EditorApplication.playModeStateChanged += BeforePlay;

        static void BeforePlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            try { SyncJson(); }
            catch (Exception e)
            {
                Debug.LogError("[HuntingGrounds] 사냥터 설정을 확인해 주세요. " + e.Message);
                EditorApplication.isPlaying = false;
            }
        }

        public static HuntingGroundTable SyncJson()
        {
            bool excel = File.Exists(ExcelSourcePath);
            string json;
            if (excel)
            {
                var document = WildlifeWorkbookReader.Read(ExcelSourcePath, book => new HuntingGroundTable.Document
                {
                    Ground = book.Rows<HuntingGroundTable.GroundRow>("Ground", true, true),
                    Encounter = book.Rows<HuntingGroundTable.EncounterRow>("Encounter", true, true)
                });
                json = JsonUtility.ToJson(document, true) + "\n";
            }
            else
            {
                string packaged = Path.Combine(Application.dataPath, JsonAssetPath.Substring("Assets/".Length));
                json = File.ReadAllText(File.Exists(JsonSourcePath) ? JsonSourcePath : packaged);
            }
            // Validate all seasons, including future areas, before publishing either file.
            var table = HuntingGroundTable.Parse(json);
            WorkbookJson<HuntingGroundTable.Document>.Publish(json, JsonAssetPath, excel ? JsonSourcePath : null);
            HuntingGroundTable.InvalidateCache();
            return table;
        }

        [MenuItem("Tools/Project Z/Tables/Import Hunting Grounds XLSX")]
        public static void Import()
        {
            SyncJson();
            Debug.Log("[HuntingGrounds] 사냥터별 출현 설정을 반영했습니다.");
        }
    }

    public sealed class HuntingGroundTableBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 1;
        public void OnPreprocessBuild(BuildReport report)
        {
            HuntingGroundTableEditor.SyncJson();
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(HuntingGroundTableEditor.JsonAssetPath);
            if (!asset) throw new BuildFailedException("빌드에 포함할 HuntingGrounds.json이 없습니다.");
            HuntingGroundTable.Parse(asset.text);
        }
    }
}
