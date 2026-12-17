using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    [CustomEditor(typeof(WildlifeRefugeZone))]
    public sealed class WildlifeRefugeZoneEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var zone = (WildlifeRefugeZone)target;
            EditorGUILayout.HelpBox("입구 → 은신 지점으로 이동한 뒤 숨습니다. 평소에는 이 구역에서도 자유롭게 이동합니다.\n자식 Entrance / HidePoint / ExitPoint를 선택해 이동하세요. Play 종료 후 편집하고 씬을 저장하세요.", MessageType.Info);
            if (GUILayout.Button("이동 경로 / 배치 검증"))
            {
                if (zone.area != null) zone.area.Rebuild();
                zone.TryResolve(out _);
            }
            if (!string.IsNullOrEmpty(zone.ValidationMessage)) EditorGUILayout.HelpBox(zone.ValidationMessage, MessageType.Warning);
            foreach (var point in new[] { zone.entrance, zone.hidePoint, zone.exitPoint })
                if (point != null && GUILayout.Button("선택: " + point.name)) Selection.activeTransform = point;
        }
        void OnSceneGUI()
        {
            var zone = (WildlifeRefugeZone)target;
            foreach (var point in new[] { zone.entrance, zone.hidePoint, zone.exitPoint })
            {
                if (point == null) continue;
                Handles.Label(point.position + Vector3.up * .5f, zone.name + " / " + point.name);
                EditorGUI.BeginChangeCheck();
                var pos = Handles.PositionHandle(point.position, Quaternion.identity);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(point, "Move refuge point"); point.position = pos; }
            }
        }
    }
    [CustomEditor(typeof(HuntingWildlifeAgent))]
    public sealed class HuntingWildlifeAgentEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (!Application.isPlaying) return;
            var a = (HuntingWildlifeAgent)target;
            EditorGUILayout.LabelField("포획 상태", a.CaptureState);
            EditorGUILayout.LabelField("은신처", a.RefugeKind.ToString());
            EditorGUILayout.LabelField("다음 복귀 확인까지", a.HiddenSecondsRemaining.ToString("F1") + " s");
            using (new EditorGUI.DisabledScope(a.IsHidden || a.IsCaptureAttemptActive))
                if (GUILayout.Button("이 동물 포획 시도")) a.BeginCaptureAttempt();
            Repaint();
        }
    }
}
