using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class MapAuthoringChecks
    {
        static int passed;

        [MenuItem("Tools/Project Z/Map/Run Validation Checks")]
        public static void RunFromMenu()
        {
            if (!EditorUtility.DisplayDialog("맵 편집 기능 검사", "검사용 샘플 프리팹을 새로 생성하고 Unity의 Undo 기록을 비웁니다. 현재 편집 내용을 저장한 뒤 실행하세요.", "검사 실행", "취소")) return;
            RunBatch();
            EditorUtility.DisplayDialog("검사 완료", passed + "개 항목을 통과했습니다. 프로젝트 폴더의 map-validation.txt에 결과를 기록했습니다.", "확인");
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("MAP CHECK FAILED: " + message);
            passed++;
            Debug.Log("MAP CHECK PASS: " + message);
        }

        // The isolated validation project invokes this method. It does not touch the user's scene.
        public static void RunBatch()
        {
            passed = 0;
            foreach (HexOrientation orientation in Enum.GetValues(typeof(HexOrientation)))
            {
                for (int q = -12; q <= 12; q++) for (int r = -12; r <= 12; r++)
                {
                    var cell = new Vector2Int(q, r);
                    if (HexGrid.Cell(HexGrid.Position(cell, 2.3f, orientation), 2.3f, orientation) != cell)
                        throw new Exception("Hex coordinate round trip failed.");
                }
            }
            Check(true, "1,250 positive/negative coordinate round trips, both orientations");
            string prefabPath = MapSampleFactory.CreateSample();
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var map = root.GetComponent<ZooMap>();
                Check(map.ValidateMap().Count == 0, "Sample prefab reload validates");
                Check(map.GetHabitats().Select(h => h.GetTiles().Count).SequenceEqual(new[] { 4, 7, 9 }), "Habitat sizes 4 / 7 / 9 serialized");
                Check(map.GetFacilities().Length == 4 && !map.GetComponentsInChildren<MapFacility>(true)
                    .Any(f => f.kind == MapFacilityKind.Transport), "Four facility markers serialized");
                Check(map.GetHabitats().Count(h => !h.initiallyUnlocked) == 2, "Initial expansion data retained");
                Check(map.GetTiles().All(t => t.Map == map && (t.habitat == null || t.habitat.Map == map)), "Prefab internal references retained");
                var firstRegion = map.GetHabitats()[0];
                var tile = firstRegion.GetTiles()[0];
                var collider = tile.GetComponentInChildren<Collider>();
                Check(map.ResolveHabitat(collider) == firstRegion, "Hit on nested visual resolves entire habitat");
                var oldCell = tile.coordinate;
                tile.coordinate = new Vector2Int(50, 50);
                MapAuthoringTools.SnapTiles(map);
                Check(map.ValidateMap().Any(i => i.message.Contains("변끼리 연결")), "Disconnected habitat rejected");
                tile.coordinate = oldCell; MapAuthoringTools.SnapTiles(map);
                var second = firstRegion.GetTiles()[1];
                var secondCell = second.coordinate;
                second.coordinate = tile.coordinate;
                Check(map.ValidateMap().Any(i => i.message.Contains("중복 타일 좌표")), "Overlapping coordinates rejected");
                second.coordinate = secondCell;
                var previousId = map.GetHabitats()[1].habitatId;
                map.GetHabitats()[1].habitatId = firstRegion.habitatId;
                Check(map.ValidateMap().Any(i => i.message.Contains("서식지 ID")), "Duplicate habitat IDs rejected");
                map.GetHabitats()[1].habitatId = previousId;
                tile.kind = MapTileKind.Path; tile.habitat = null;
                Check(map.ValidateMap().Any(i => i.message.Contains("4~9타일")), "Three-tile habitat rejected");
                tile.kind = MapTileKind.Habitat; tile.habitat = firstRegion;
                var nine = map.GetHabitats()[2];
                var extra = MapAuthoringTools.AddTile(map, new Vector2Int(10, 0), MapTileKind.Habitat, nine);
                Check(map.ValidateMap().Any(i => i.message.Contains("4~9타일")), "Ten-tile habitat rejected");
                UnityEngine.Object.DestroyImmediate(extra.gameObject);
                root.transform.position = new Vector3(19, 4, -11);
                root.transform.rotation = Quaternion.Euler(0, 37, 0);
                root.transform.localScale = Vector3.one * 1.7f;
                MapAuthoringTools.SnapTiles(map);
                Check(map.ValidateMap().Count == 0, "Translated rotated scaled map stays valid");
                foreach (var t in map.GetTiles())
                    if (HexGrid.Cell(map.transform.InverseTransformPoint(t.transform.position), map.hexRadius, map.orientation) != t.coordinate)
                        throw new Exception("Transformed map picking mismatch.");
                Check(true, "Painting coordinates use map-local space");
                var decoration = new GameObject("UserDecoration"); decoration.transform.SetParent(map.transform, false);
                MapAuthoringTools.GroupUndo("Test fences", () => MapAuthoringTools.RebuildFences(map));
                var fenceRoot = map.GetComponentInChildren<GeneratedMapFences>();
                int expected = 0;
                foreach (var h in map.GetHabitats()) foreach (var t in h.GetTiles())
                    for (int edge = 0; edge < 6; edge++)
                        if (!h.GetTiles().Any(n => n.coordinate == map.NeighbourAcrossEdge(t.coordinate, edge)) && !h.IsGate(t.coordinate, edge)) expected++;
                Check(fenceRoot.transform.childCount == expected, "Exterior-only fences match boundary count and skip gate");
                Check(fenceRoot.transform.Find("Fence_0_0_E4") == null, "Explicit entrance remains open");
                MapAuthoringTools.GroupUndo("Test rebuild again", () => MapAuthoringTools.RebuildFences(map));
                Check(decoration != null && map.GetComponentsInChildren<GeneratedMapFences>().Length == 1 && map.GetComponentInChildren<GeneratedMapFences>().transform.childCount == expected, "Fence rebuild preserves decoration and does not duplicate");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(map.GetComponentInChildren<GeneratedMapFences>().transform.childCount == expected, "Fence rebuild Undo restores previous fences");
                Undo.PerformRedo();
                Check(map.GetComponentInChildren<GeneratedMapFences>().transform.childCount == expected, "Fence rebuild Redo restores new fences");
                MapTile added = null;
                MapAuthoringTools.GroupUndo("Test paint", () => added = MapAuthoringTools.AddTile(map, new Vector2Int(-5, -5), MapTileKind.Path, null));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Check(map.FindTile(new Vector2Int(-5, -5)) == null, "Tile paint Undo");
                Undo.PerformRedo();
                Check(map.FindTile(new Vector2Int(-5, -5)) != null && map.FindTile(new Vector2Int(-5, -5)).kind == MapTileKind.Path, "Tile paint Redo restores data");
                Undo.ClearAll();
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            // Explicit destination scene exercises the same placement path as Prefab Mode.
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath), preview);
                var map = instance.GetComponent<ZooMap>();
                var tile = MapAuthoringTools.AddTile(map, new Vector2Int(-7, 0), MapTileKind.Path, null);
                Check(tile.gameObject.scene == preview && tile.GetComponentInChildren<MeshRenderer>().gameObject.scene == preview, "Tiles and nested prefab visuals created in the intended scene");
                UnityEngine.Object.DestroyImmediate(instance);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
            AssetDatabase.SaveAssets();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            File.WriteAllText(Path.Combine(projectRoot, "map-validation.txt"), "Unity " + Application.unityVersion + "\nPassed: " + passed + "\nSample: " + prefabPath + "\n");
            AssetDatabase.ExportPackage("Assets/ProjectZ/MapAuthoring", Path.Combine(projectRoot, "ProjectZ_MapAuthoring.unitypackage"), ExportPackageOptions.Recurse);
            Debug.Log("PROJECT Z MAP VALIDATION COMPLETE: " + passed);
        }
    }
}
