using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    [CustomEditor(typeof(HuntingOceanSurface))]
    public sealed class HuntingOceanSurfaceEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var ocean = (HuntingOceanSurface)target;
            EditorGUILayout.LabelField("물 버전 비교", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("1. 육각 수면", GUILayout.Height(30))) Choose(ocean, WaterPresentation.Hexagonal);
            if (GUILayout.Button("2. 현재 상태 유지", GUILayout.Height(30))) Choose(ocean, WaterPresentation.Continuous);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.HelpBox("육각 버전은 기존 타일 좌표에 맞춘 물 경계를 표시합니다. 두 버전 모두 같은 물색·잔물결·반사·해안 포말을 사용합니다. 플레이 중 변경은 종료하면 원래 설정으로 돌아갑니다.", MessageType.Info);
            if (DrawDefaultInspector()) ocean.RefreshAppearance();
            if (GUILayout.Button("수면 다시 만들기 (맵/재질 변경 후)")) ocean.Rebuild();
        }

        [MenuItem("Tools/Project Z/Rendering/Water/1. Hexagonal")]
        static void Hexagonal() { ChooseInScene(WaterPresentation.Hexagonal); }
        [MenuItem("Tools/Project Z/Rendering/Water/2. Continuous (Current)")]
        static void Continuous() { ChooseInScene(WaterPresentation.Continuous); }

        static void ChooseInScene(WaterPresentation value)
        {
            var ocean = Object.FindFirstObjectByType<HuntingOceanSurface>();
            if (ocean == null) { Debug.LogWarning("[Ocean] Open HuntingGround first."); return; }
            Choose(ocean, value);
            Selection.activeGameObject = ocean.gameObject;
        }

        static void Choose(HuntingOceanSurface ocean, WaterPresentation value)
        {
            Undo.RecordObject(ocean, "Change Water Version");
            ocean.SetPresentation(value);
            if (!Application.isPlaying)
            {
                EditorUtility.SetDirty(ocean);
                EditorSceneManager.MarkSceneDirty(ocean.gameObject.scene);
            }
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            Debug.Log("[Ocean] Water version: " + value, ocean);
        }
    }
}