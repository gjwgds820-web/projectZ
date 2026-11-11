using System;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    [CustomEditor(typeof(ZooMap))]
    public sealed class ZooMapEditor : UnityEditor.Editor
    {
        bool painting;
        MapTileKind brushKind;
        HabitatRegion brushHabitat;
        MapFacilityKind facilityKind = MapFacilityKind.RestRoom;
        Vector2Int manualCoordinate;
        string notice;
        double nextRepaint;

        ZooMap Map => (ZooMap)target;

        void OnDisable() { painting = false; SceneView.RepaintAll(); }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("프리팹을 더블클릭한 뒤 루트 Zoo Map을 선택하세요. 서식지 추가 → Tile Prefab 지정 → 브러시로 4~9타일 배치 → 맵 검사 → 울타리 갱신 순서입니다.", MessageType.Info);
            bool editable = !Application.isPlaying && !EditorUtility.IsPersistent(Map);
            using (new EditorGUI.DisabledScope(!editable))
            {
                if (GUILayout.Button("서식지 추가")) Run(() => brushHabitat = MapAuthoringTools.AddHabitat(Map));
                brushKind = (MapTileKind)EditorGUILayout.EnumPopup("배치 종류", brushKind);
                if (brushKind == MapTileKind.Habitat)
                    brushHabitat = (HabitatRegion)EditorGUILayout.ObjectField("배치할 서식지", brushHabitat, typeof(HabitatRegion), true);
                painting = GUILayout.Toggle(painting, painting ? "브러시 켜짐 · 클릭 배치 / Shift+클릭 삭제" : "씬 타일 브러시 켜기", "Button");
                manualCoordinate = EditorGUILayout.Vector2IntField("직접 입력 Q, R", manualCoordinate);
                if (GUILayout.Button("이 좌표에 타일 추가")) Run(() => MapAuthoringTools.AddTile(Map, manualCoordinate, brushKind, brushHabitat));
                if (GUILayout.Button("좌표에 맞춰 타일 정렬")) Run(() => MapAuthoringTools.SnapTiles(Map));
                if (GUILayout.Button("외곽 울타리 다시 만들기")) Run(() => MapAuthoringTools.RebuildFences(Map));
                EditorGUILayout.Space();
                facilityKind = (MapFacilityKind)EditorGUILayout.EnumPopup("추가할 시설 종류", facilityKind);
                if (GUILayout.Button("시설 위치 오브젝트 추가")) Run(() => {
                    var facility = MapAuthoringTools.AddFacility(Map, facilityKind);
                    Selection.activeGameObject = facility.gameObject;
                });
            }
            if (!editable) EditorGUILayout.HelpBox("Play 모드를 종료하고 프리팹을 더블클릭해서 여세요. Project 창에서 에셋만 선택한 상태에서는 배치할 수 없습니다.", MessageType.Info);
            if (GUILayout.Button("맵 검사"))
            {
                var issues = Map.ValidateMap();
                notice = issues.Count == 0 ? "검사 통과: 서식지 연결·타일 개수·좌표·ID가 정상입니다." : "검사 오류 " + issues.Count + "개. Console 항목을 클릭하면 해당 오브젝트를 찾을 수 있습니다.";
                foreach (var issue in issues) Debug.LogWarning(issue.message, issue.context);
            }
            if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
            EditorGUILayout.LabelField("현재 구성", Map.GetTiles().Length + "타일 / " + Map.GetHabitats().Length + "서식지 / " + Map.GetFacilities().Length + "시설");
        }

        void Run(Action action)
        {
            try { MapAuthoringTools.GroupUndo("Project Z 맵 편집", action); notice = null; }
            catch (Exception ex) { notice = ex.Message; }
            SceneView.RepaintAll();
        }

        void OnSceneGUI()
        {
            if (!painting || Application.isPlaying || EditorUtility.IsPersistent(Map) || Map.hexRadius < .01f) return;
            var e = Event.current;
            if (e.alt || (e.button != 0 && e.type == EventType.MouseDown)) return;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(control);
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            var plane = new Plane(Map.transform.up, Map.transform.position);
            if (!plane.Raycast(ray, out float distance)) return;
            var local = Map.transform.InverseTransformPoint(ray.GetPoint(distance));
            var cell = HexGrid.Cell(local, Map.hexRadius, Map.orientation);
            var centre = Map.CellPosition(cell);
            var outline = new Vector3[7];
            for (int i = 0; i < 7; i++) outline[i] = Map.transform.TransformPoint(centre + HexGrid.Corner(i, Map.hexRadius, Map.orientation) + Vector3.up * .04f);
            Handles.color = e.shift ? Color.red : Color.yellow;
            Handles.DrawAAPolyLine(4, outline);
            Handles.Label(Map.transform.TransformPoint(centre), cell + (e.shift ? " 삭제" : " 배치"));
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                Run(() => {
                    var existing = Map.FindTile(cell);
                    if (e.shift) { if (existing != null) { Undo.DestroyObjectImmediate(existing.gameObject); MapAuthoringTools.Dirty(Map); } }
                    else MapAuthoringTools.AddTile(Map, cell, brushKind, brushHabitat);
                });
                e.Use();
            }
            if (EditorApplication.timeSinceStartup > nextRepaint)
            {
                nextRepaint = EditorApplication.timeSinceStartup + .05;
                SceneView.RepaintAll();
            }
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        static void DrawMap(ZooMap map, GizmoType type)
        {
            if (map.hexRadius < .01f) return;
            foreach (var tile in map.GetTiles())
            {
                Handles.color = tile.habitat != null ? tile.habitat.editorColor : new Color(.6f, .7f, .8f, .7f);
                var centre = map.CellPosition(tile.coordinate);
                var points = new Vector3[7];
                for (int i = 0; i < 7; i++) points[i] = map.transform.TransformPoint(centre + HexGrid.Corner(i, map.hexRadius, map.orientation) + Vector3.up * .03f);
                Handles.DrawAAPolyLine(2, points);
                if (map.showCoordinates) Handles.Label(map.transform.TransformPoint(centre + Vector3.up * .06f), tile.coordinate + (tile.habitat != null ? "\n" + tile.habitat.displayName : "\n" + tile.kind));
                if (map.showGateEdges)
                    for (int edge = 0; edge < 6; edge++) Handles.Label((points[edge] + points[edge + 1]) * .5f, "E" + edge);
            }
            foreach (var facility in map.GetFacilities())
            {
                Handles.color = Color.cyan;
                Handles.DrawWireDisc(facility.transform.position, map.transform.up, map.hexRadius * .3f);
                Handles.Label(facility.transform.position, facility.kind + "\n" + facility.facilityId);
            }
        }
    }

    [CustomEditor(typeof(MapTile))]
    public sealed class MapTileEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var tile = (MapTile)target;
            if (tile.habitat != null && GUILayout.Button("이 타일의 서식지 설정 열기")) Selection.activeGameObject = tile.habitat.gameObject;
            if (tile.Map != null && GUILayout.Button("맵 루트 / 브러시로 돌아가기")) Selection.activeGameObject = tile.Map.gameObject;
        }
    }

    [CustomEditor(typeof(HabitatRegion))]
    public sealed class HabitatRegionEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var region = (HabitatRegion)target;
            EditorGUILayout.LabelField("연결된 타일 수", region.GetTiles().Count + " / 4~9");
            EditorGUILayout.HelpBox("환경 목록과 수용량은 편집 가능한 초기 데이터입니다. 동물 배치·수익·사육사 운영 기능은 별도로 연결해야 합니다.", MessageType.Info);
            if (region.Map != null && GUILayout.Button("맵 루트 / 브러시로 돌아가기")) Selection.activeGameObject = region.Map.gameObject;
        }
    }
}
