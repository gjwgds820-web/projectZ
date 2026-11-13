using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingWildlifeSetup
    {
        const string ScenePath = "Assets/ProjectZ/MapEdit/Scene/HuntingGround.unity";
        const string ControllerFolder = "Assets/ProjectZ/MapEdit/Wildlife/Animations";

        [MenuItem("ProjectZ/Wildlife/Create 7 Land + 3 Sea")]
        public static void Create()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before placing wildlife.");
            if (SceneManager.GetActiveScene().path != ScenePath) throw new InvalidOperationException("Open HuntingGround first.");
            if (UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>() != null)
                throw new InvalidOperationException("Wildlife already exists. Edit the Wildlife_10 hierarchy to adjust it.");
            var map = UnityEngine.Object.FindFirstObjectByType<ZooMap>();
            if (map == null) throw new InvalidOperationException("No ZooMap found.");
            EnsureFolder(ControllerFolder);
            var root = new GameObject("Wildlife_10");
            Undo.RegisterCreatedObjectUndo(root, "Place hunting wildlife");
            var area = root.AddComponent<HuntingWildlifeArea>();
            area.map = map;
            area.Rebuild();
            var land = new GameObject("Land_7").transform; land.SetParent(root.transform);
            var sea = new GameObject("Sea_3").transform; sea.SetParent(root.transform);
            Spawn(area, land, "Fox",       new Vector3(-8, 1, 0), 1.5f, 1.15f, .60f, 0, 101);
            Spawn(area, land, "Hog",       new Vector3( 0, 1, 0), 1.6f, .95f,  .65f, 0, 202);
            Spawn(area, land, "Raccoon",   new Vector3( 8, 1, 1), 1.55f,1.05f, .60f, 0, 303);
            Spawn(area, land, "Rabbit",    new Vector3(-6, 1, 8), 1.8f, 1.25f, .55f, 0, 404);
            Spawn(area, land, "Gazelle",   new Vector3( 4, 1,10), 1.5f, 1.2f,  .65f, 0, 505);
            Spawn(area, land, "Zebra",     new Vector3(-4, 1,16), 1.5f, 1.05f, .70f, 0, 606);
            Spawn(area, land, "Elephant",  new Vector3( 6, 1,18), 1.5f, .8f,   .98f, 0, 707);
            Spawn(area, sea,  "Penguin",   new Vector3(39, 1,-8), 1.9f, 1.3f,  .70f,-.18f,808);
            Spawn(area, sea,  "SeaLion",   new Vector3(41, 1, 4), 1.5f, 1.05f,1.05f,-.20f,909);
            Spawn(area, sea,  "Walrus",    new Vector3(40, 1,16), 1.5f, .85f, 1.10f,-.24f,1010);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root;
            Debug.Log("Placed 7 land animals + 3 marine animals. Navigation: " +
                area.LandNodeCount + " land / " + area.SeaNodeCount + " sea nodes.");
        }

        static void Spawn(HuntingWildlifeArea area, Transform parent, string species,
            Vector3 requested, float scale, float speed, float radius, float offset, int seed)
        {
            bool marine = parent.name == "Sea_3";
            var habitat = marine ? WildlifeHabitat.Sea : WildlifeHabitat.Land;
            var path = AssetDatabase.FindAssets(species + " t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath)
                .First(p => p.Contains("Quirky Series/") && p.EndsWith("/Prefabs/" + species + ".prefab"));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            go.name = species;
            go.transform.localScale = Vector3.one * scale;
            if (!area.TryGetNearest(requested, habitat, out var position))
                throw new InvalidOperationException("No safe spawn for " + species);
            go.transform.position = position + Vector3.up * offset;
            go.transform.rotation = Quaternion.Euler(0, seed % 360, 0);
            var animator = go.GetComponentInChildren<Animator>();
            var clips = animator.runtimeAnimatorController.animationClips;
            animator.runtimeAnimatorController = CreateController(species, clips, marine);
            animator.applyRootMotion = false;
            foreach (var lod in go.GetComponentsInChildren<LODGroup>()) lod.RecalculateBounds();
            var agent = go.AddComponent<HuntingWildlifeAgent>();
            agent.area = area; agent.habitat = habitat; agent.animator = animator;
            agent.moveSpeed = speed; agent.bodyRadius = radius; agent.surfaceOffset = offset;
            agent.randomSeed = seed;
            agent.restSeconds = marine ? new Vector2(1, 3) : new Vector2(2, 5);
            area.Register(agent);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        }

        internal static RuntimeAnimatorController CreateController(string species, AnimationClip[] clips, bool marine)
        {
            string path = ControllerFolder + "/" + species + "_Wander.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller != null) return controller;
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var stateMachine = controller.layers[0].stateMachine;
            var idle = stateMachine.AddState("Idle");
            idle.motion = clips.First(c => c.name == (marine ? "Swim" : "Idle_A"));
            var move = stateMachine.AddState("Move");
            move.motion = clips.First(c => c.name == (marine ? "Swim" : "Walk"));
            stateMachine.defaultState = marine ? move : idle;
            controller.AddLayer("Eyes");
            var layers = controller.layers;
            layers[1].defaultWeight = 1;
            var blink = layers[1].stateMachine.AddState("Blink");
            blink.motion = clips.First(c => c.name == "Eyes_Blink");
            layers[1].stateMachine.defaultState = blink;
            controller.layers = layers;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
        }

        [MenuItem("ProjectZ/Wildlife/Rebuild Navigation Cache")]
        public static void Rebuild()
        {
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            if (area != null)
            {
                area.Rebuild();
                Debug.Log("Wildlife navigation rebuilt: " + area.LandNodeCount + " land / " + area.SeaNodeCount + " sea.");
            }
        }
    }
}
