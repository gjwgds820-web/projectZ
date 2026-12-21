using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class WildlifeCaptureSetup
    {
        [MenuItem("Tools/Project Z/Wildlife/Create Editable Refuge Points")]
        public static void Configure()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before editing refuge points.");
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            if (area == null) throw new InvalidOperationException("Open HuntingGround.");
            area.Rebuild();
            if (area.refugeRoot == null)
            {
                var forest = area.Refuges.Where(r => r.kind == WildlifeRefugeKind.Forest).ToArray();
                var folder = new GameObject("Wildlife_Refuges");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(folder, area.gameObject.scene);
                Undo.RegisterCreatedObjectUndo(folder, "Create editable refuges");
                Undo.RecordObject(area, "Assign refuge root");
                area.refugeRoot = folder.transform;
                Vector3 entry = area.map.transform.TransformPoint(new Vector3(0, .87f, 13.8564f));
                Vector3 inner = area.map.transform.TransformPoint(new Vector3(0, .87f, 18f));
                RequirePoint(area, ref entry, WildlifeHabitat.Land);
                RequirePoint(area, ref inner, WildlifeHabitat.Land);
                Create(area, "Cave_01", WildlifeRefugeKind.Cave, entry, inner, entry, 2);
                foreach (var f in forest)
                {
                    var approach = Approach(area, f.point, WildlifeHabitat.Land);
                    Create(area, f.id.Replace("/", "_"), WildlifeRefugeKind.Forest, approach, f.point, approach, 2);
                }
                int index = 0;
                foreach (var direction in new[] {new Vector3(1,0,0),new Vector3(-1,0,0),new Vector3(0,0,1),new Vector3(0,0,-1),
                    new Vector3(1,0,1),new Vector3(-1,0,1),new Vector3(1,0,-1),new Vector3(-1,0,-1)})
                {
                    var request = area.OriginalMapBounds.center + direction.normalized * 49;
                    if (!area.TryNearestDeepSeaPoint(request, out var point)) throw new InvalidOperationException("No deep sea.");
                    var approach = Approach(area, point, WildlifeHabitat.Sea);
                    Create(area, "DeepSea_" + (++index).ToString("00"), WildlifeRefugeKind.DeepSea, approach, point, approach, 2);
                }
            }
            var camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("No Main Camera.");
            var input = camera.GetComponent<HuntingCaptureInput>();
            if (input == null) input = Undo.AddComponent<HuntingCaptureInput>(camera.gameObject);
            Undo.RecordObject(input, "Configure capture input");
            input.area = area; input.targetCamera = camera;
            input.curvedWorld = camera.GetComponent<CurvedWorldController>();
            if (camera.GetComponent<HuntingCaptureIndicator>() == null) Undo.AddComponent<HuntingCaptureIndicator>(camera.gameObject);
            var navigation = camera.GetComponent<HuntingCameraController>();
            if (navigation != null) navigation.InitializeFromTransform();
            area.Rebuild();
            foreach (var zone in area.refugeRoot.GetComponentsInChildren<WildlifeRefugeZone>())
                if (!zone.TryResolve(out _)) throw new InvalidOperationException(zone.name + ": " + zone.ValidationMessage);
            EditorUtility.SetDirty(area); EditorUtility.SetDirty(input);
            EditorSceneManager.MarkSceneDirty(area.gameObject.scene);
            Selection.activeGameObject = area.refugeRoot.gameObject;
            Debug.Log("[Wildlife][Capture] Editable refuge setup ready: " + area.Refuges.Count + " zones. Tap an animal in Game view to begin capture.");
        }
        static void RequirePoint(HuntingWildlifeArea area, ref Vector3 point, WildlifeHabitat habitat)
        {
            if (!area.TryResolveRefugePoint(point, habitat, out point)) throw new InvalidOperationException("Unsafe initial marker: " + point);
        }
        static Vector3 Approach(HuntingWildlifeArea area, Vector3 hidden, WildlifeHabitat habitat)
        {
            Vector3 toward = area.OriginalMapBounds.center - hidden; toward.y = 0; toward.Normalize();
            var route = new List<Vector3>();
            for (int radius = 3; radius <= 6; radius++)
                for (int angle = 0; angle < 8; angle++)
                {
                    var requested = hidden + Quaternion.Euler(0, angle * 45, 0) * toward * radius;
                    if (!area.TryGetNearest(requested, habitat, out var point) ||
                        HuntingWildlifeArea.HorizontalDistanceSquared(point, hidden) < 4 ||
                        HuntingWildlifeArea.HorizontalDistanceSquared(point, hidden) > 49 ||
                        !area.TryResolveRefugePoint(point, habitat, out point) ||
                        !area.TryCreateRouteTo(point, hidden, route)) continue;
                    return point;
                }
            throw new InvalidOperationException("No safe approach near " + hidden);
        }
        static void Create(HuntingWildlifeArea area, string name, WildlifeRefugeKind kind, Vector3 entry, Vector3 hidden, Vector3 exit, float radius)
        {
            var root = new GameObject(name); root.transform.SetParent(area.refugeRoot, false); root.transform.position = hidden;
            Undo.RegisterCreatedObjectUndo(root, "Create refuge");
            var zone = root.AddComponent<WildlifeRefugeZone>(); zone.area = area; zone.kind = kind; zone.interiorRadius = radius;
            zone.entrance = Point(root.transform, "Entrance", entry);
            zone.hidePoint = Point(root.transform, "HidePoint", hidden);
            zone.exitPoint = Point(root.transform, "ExitPoint", exit);
        }
        static Transform Point(Transform parent, string name, Vector3 position)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.position = position; return t;
        }
    }
}
