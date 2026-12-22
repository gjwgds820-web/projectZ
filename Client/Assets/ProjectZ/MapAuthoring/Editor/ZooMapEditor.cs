using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    [CustomEditor(typeof(ZooMap))]
    public sealed class ZooMapEditor : UnityEditor.Editor
    {
        bool painting, settings, legacy, usePalette = true;
        MapTileKind brushKind = MapTileKind.Decoration;
        HabitatRegion brushHabitat;
        static readonly MapFacilityKind[] facilityKinds = Enum.GetValues(typeof(MapFacilityKind)).Cast<MapFacilityKind>()
            .Where(kind => kind != MapFacilityKind.Transport).ToArray();
        static readonly string[] facilityNames = facilityKinds.Select(kind => kind.ToString()).ToArray();
        MapFacilityKind facilityKind = MapFacilityKind.RestRoom;
        Vector2Int manualCoordinate;
        Vector2 paletteScroll;
        string notice, search = "";
        int selectedBrush, category, rotationSteps;
        double nextRepaint;
        MapTile hoveredTile;
        static readonly string[] Categories = { "전체", "base", "coast", "rivers", "roads" };

        ZooMap Map => (ZooMap)target;
        HexTilePalette Palette => Map.tilePalette != null ? Map.tilePalette :
            AssetDatabase.LoadAssetAtPath<HexTilePalette>(KayKitHexSetup.PalettePath);
        HexTileBrush Brush => usePalette && Palette != null && Palette.tiles.Count > 0 ?
            Palette.tiles[Mathf.Clamp(selectedBrush, 0, Palette.tiles.Count - 1)] : null;

        void OnEnable()
        {
            if (Palette != null) selectedBrush = Mathf.Max(0, Palette.tiles.FindIndex(t => t.label == "hex_grass"));
        }
        void OnDisable() { painting = false; SceneView.RepaintAll(); }

        public override void OnInspectorGUI()
        {
            bool editable = !Application.isPlaying && !EditorUtility.IsPersistent(Map);
            EditorGUILayout.HelpBox("타일 선택 → 브러시 켜기 → 클릭으로 배치합니다. 같은 칸을 다시 누르면 한 층씩 쌓이고, Shift+클릭은 맨 위 한 층만 지웁니다.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!editable))
            {
                DrawPalette();
                rotationSteps = EditorGUILayout.IntSlider("타일 회전 (60도 단위)", rotationSteps, 0, 5);
                brushKind = (MapTileKind)EditorGUILayout.EnumPopup("빈 칸 배치 종류", brushKind);
                if (brushKind == MapTileKind.Habitat)
                    brushHabitat = (HabitatRegion)EditorGUILayout.ObjectField("배치할 서식지", brushHabitat, typeof(HabitatRegion), true);
                painting = GUILayout.Toggle(painting, painting ? "브러시 사용 중 · 클릭 쌓기 / Shift+클릭 한 층 삭제" : "씬 타일 브러시 켜기", "Button");
                EditorGUILayout.LabelField("기존 칸을 쌓을 때는 해당 칸의 서식지/종류를 유지합니다.", EditorStyles.miniLabel);
                manualCoordinate = EditorGUILayout.Vector2IntField("직접 입력 Q, R", manualCoordinate);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("이 좌표에 배치 / 한 층 쌓기")) Run(() => PlaceTile(manualCoordinate));
                    if (GUILayout.Button("맨 위 한 층 삭제")) Run(() => MapAuthoringTools.RemoveTopTile(Map, manualCoordinate));
                }
                if (GUILayout.Button("서식지 추가")) Run(() => { brushHabitat = MapAuthoringTools.AddHabitat(Map); brushKind = MapTileKind.Habitat; });
            }

            settings = EditorGUILayout.Foldout(settings, "맵 크기 · 높이 · 울타리 · 표시 설정", true);
            if (settings)
            {
                serializedObject.Update();
                DrawPropertiesExcluding(serializedObject, "m_Script", "tilePrefab", "tileVisualOffset", "tileVisualEuler", "tileVisualScale");
                if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
                using (new EditorGUI.DisabledScope(!editable))
                {
                    if (GUILayout.Button("좌표와 층에 맞춰 타일 정렬")) Run(() => MapAuthoringTools.SnapTiles(Map));
                    if (GUILayout.Button("외곽 울타리 다시 만들기")) Run(() => MapAuthoringTools.RebuildFences(Map));
                    facilityKind = facilityKinds[EditorGUILayout.Popup("추가할 시설 종류", Array.IndexOf(facilityKinds, facilityKind), facilityNames)];
                    if (GUILayout.Button("시설 위치 오브젝트 추가")) Run(() => {
                        Selection.activeGameObject = MapAuthoringTools.AddFacility(Map, facilityKind).gameObject;
                    });
                }
            }
            legacy = EditorGUILayout.Foldout(legacy, "직접 지정 프리팹 / 기존 브러시", true);
            if (legacy)
            {
                usePalette = !EditorGUILayout.Toggle("직접 지정 프리팹 사용", !usePalette);
                serializedObject.Update();
                foreach (string p in new[] { "tilePrefab", "tileVisualOffset", "tileVisualEuler", "tileVisualScale" })
                    EditorGUILayout.PropertyField(serializedObject.FindProperty(p));
                if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
            }
            if (!editable) EditorGUILayout.HelpBox("Play 모드를 종료하고 프리팹을 더블클릭해서 여세요. Hierarchy의 맵 루트를 선택하면 배치할 수 있습니다.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!editable))
            {
                if (GUILayout.Button("가려진 내부 블록 제거")) Run(() => {
                    int count = BuriedTileOptimizer.Optimize(Map);
                    notice = "내부 블록 " + count + "개를 정리했습니다. 지형을 깎으면 필요한 블록이 자동 복구됩니다.";
                });
                var buried = Map.GetComponent<BuriedMapTiles>();
                if (buried != null && buried.tiles.Count > 0)
                {
                    EditorGUILayout.LabelField("압축된 내부 블록", buried.tiles.Count + "개 (렌더러/충돌체 없음)");
                    if (GUILayout.Button("내부 블록 전부 복구")) Run(() => BuriedTileOptimizer.RestoreAll(Map));
                }
            }
            if (GUILayout.Button("맵 검사"))
            {
                var issues = Map.ValidateMap();
                notice = issues.Count == 0 ? "검사 완료: 좌표·층·서식지 연결·바닥 칸 수·ID가 정상입니다." : "검사 오류 " + issues.Count + "개. Console에서 확인하세요.";
                foreach (var issue in issues) Debug.LogWarning(issue.message, issue.context);
            }
            if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
            EditorGUILayout.LabelField("현재 구성", Map.GetSurfaceTiles().Length + "칸 / " + Map.GetTiles().Length + "블록 / " + Map.GetHabitats().Length + "서식지");
        }

        void DrawPalette()
        {
            var palette = Palette;
            EditorGUILayout.LabelField("KayKit 육각 타일", EditorStyles.boldLabel);
            if (palette == null || palette.tiles.Count == 0)
            {
                if (GUILayout.Button("KayKit 타일 목록 불러오기")) Run(() => MapAuthoringTools.GroupUndo("팔레트 적용", () =>
                    KayKitHexSetup.ApplyPalette(Map, KayKitHexSetup.CreatePalette())));
                return;
            }
            if (Map.tilePalette == null)
                if (GUILayout.Button("이 맵에 KayKit 팔레트 / 층 높이 적용")) Run(() => KayKitHexSetup.ApplyPalette(Map, palette));
            category = EditorGUILayout.Popup("분류", category, Categories);
            search = EditorGUILayout.TextField("타일 이름 검색", search);
            int[] visible = Enumerable.Range(0, palette.tiles.Count).Where(i =>
                (category == 0 || palette.tiles[i].category == Categories[category]) &&
                (string.IsNullOrEmpty(search) || palette.tiles[i].label.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            paletteScroll = EditorGUILayout.BeginScrollView(paletteScroll, GUILayout.Height(225));
            int columns = Mathf.Max(2, Mathf.FloorToInt((EditorGUIUtility.currentViewWidth - 45) / 105));
            for (int row = 0; row < visible.Length; row += columns)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int c = row; c < Mathf.Min(row + columns, visible.Length); c++)
                    {
                        int index = visible[c];
                        var entry = palette.tiles[index];
                        var preview = AssetPreview.GetAssetPreview(entry.prefab) ?? AssetPreview.GetMiniThumbnail(entry.prefab);
                        var oldColor = GUI.backgroundColor;
                        if (index == selectedBrush && usePalette) GUI.backgroundColor = new Color(.4f, .85f, 1);
                        var label = entry.label.Replace("hex_", "").Replace("_", "\n");
                        if (GUILayout.Button(new GUIContent(label, preview, entry.label), new GUIStyle(GUI.skin.button) {
                            imagePosition = ImagePosition.ImageAbove, wordWrap = true, fontSize = 10
                        }, GUILayout.Width(100), GUILayout.Height(100)))
                        { selectedBrush = index; usePalette = true; SceneView.RepaintAll(); }
                        GUI.backgroundColor = oldColor;
                    }
                }
            }
            EditorGUILayout.EndScrollView();
            if (Brush != null) EditorGUILayout.LabelField("선택", Brush.label + " · " + palette.tiles.Count + "종");
            if (AssetPreview.IsLoadingAssetPreviews()) Repaint();
        }

        void PlaceTile(Vector2Int cell)
        {
            var brush = Brush;
            if (brush != null && Map.tilePalette == null) KayKitHexSetup.ApplyPalette(Map, Palette);
            MapAuthoringTools.AddTile(Map, cell, brushKind, brushHabitat, brush, rotationSteps);
        }

        void Run(Action action)
        {
            try { notice = null; MapAuthoringTools.GroupUndo("Project Z 맵 편집", action); }
            catch (Exception ex) { notice = ex.Message; }
            SceneView.RepaintAll();
        }

        void OnSceneGUI()
        {
            if (!painting || Application.isPlaying || EditorUtility.IsPersistent(Map) || Map.hexRadius < .01f) return;
            var e = Event.current;
            if (e.alt || Tools.viewToolActive || (e.button != 0 && e.type == EventType.MouseDown)) return;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(control);
            if (e.type == EventType.MouseUp && GUIUtility.hotControl == control)
            { GUIUtility.hotControl = 0; e.Use(); return; }
            if (e.type == EventType.MouseDrag && GUIUtility.hotControl == control)
            { e.Use(); return; }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.R)
            { rotationSteps = (rotationSteps + 1) % 6; e.Use(); Repaint(); }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            { painting = false; e.Use(); Repaint(); return; }
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (!MapAuthoringTools.PickCell(Map, ray, out var cell)) return;
            // Mesh picking refines slopes/sides while the mathematical fallback covers empty ground.
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDown)
            {
                var picked = HandleUtility.PickGameObject(e.mousePosition, false);
                hoveredTile = picked != null ? picked.GetComponentInParent<MapTile>() : null;
            }
            if (hoveredTile != null && hoveredTile.Map == Map) cell = hoveredTile.coordinate;
            var existing = Map.FindTile(cell);
            int level = existing != null ? existing.level + (e.shift ? 0 : 1) : 0;
            var centre = Map.CellPosition(cell) + Vector3.up * (level * Map.layerHeight);
            var outline = new Vector3[7];
            for (int i = 0; i < 7; i++) outline[i] = Map.transform.TransformPoint(centre + HexGrid.Corner(i, Map.hexRadius, Map.orientation) + Vector3.up * .04f);
            Handles.color = e.shift ? Color.red : Color.yellow;
            if (Map.showBrushOutline) Handles.DrawAAPolyLine(4, outline);
            Handles.Label(Map.transform.TransformPoint(centre), cell + " · 층 " + level + (e.shift ? " 삭제" : " 배치"));
            if (e.type == EventType.MouseDown && e.button == 0 && HandleUtility.nearestControl == control)
            {
                GUIUtility.hotControl = control;
                Run(() => {
                    if (e.shift) MapAuthoringTools.RemoveTopTile(Map, cell);
                    else PlaceTile(cell);
                });
                e.Use();
                Repaint();
            }
            if (EditorApplication.timeSinceStartup > nextRepaint)
            { nextRepaint = EditorApplication.timeSinceStartup + .05; SceneView.RepaintAll(); }
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        static void DrawMap(ZooMap map, GizmoType type)
        {
            if (map.hexRadius < .01f) return;
            // Skip the hierarchy scan, dictionary and per-tile arrays when all tile overlays are hidden.
            if (map.showTileOutlines || map.showCoordinates || map.showGateEdges)
            foreach (var tile in map.GetSurfaceTiles())
            {
                Handles.color = tile.habitat != null ? tile.habitat.editorColor : new Color(.6f, .7f, .8f, .7f);
                var centre = map.TilePosition(tile);
                var points = new Vector3[7];
                for (int i = 0; i < 7; i++) points[i] = map.transform.TransformPoint(centre + HexGrid.Corner(i, map.hexRadius, map.orientation) + Vector3.up * .03f);
                if (map.showTileOutlines) Handles.DrawAAPolyLine(2, points);
                if (map.showCoordinates) Handles.Label(map.transform.TransformPoint(centre + Vector3.up * .06f),
                    tile.coordinate + " L" + tile.level + (tile.habitat != null ? "\n" + tile.habitat.displayName : "\n" + tile.kind));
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
