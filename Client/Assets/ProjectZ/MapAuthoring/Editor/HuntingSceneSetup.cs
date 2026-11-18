using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectZ.MapEdit;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class HuntingSceneSetup
    {
        const string OldMap = "Assets/ProjectZ/MapAuthoring/Samples/ZooMap_KayKit.prefab";
        const string ScenePath = "Assets/ProjectZ/MapEdit/Scene/HuntingGround.unity";
        public static void Build()
        {
            foreach(var directory in new[]{"Maps","Scene","Materials"}) Directory.CreateDirectory("Assets/ProjectZ/MapEdit/"+directory);
            AssetDatabase.Refresh();
            if(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)!=null) throw new Exception("Hunting scene already exists");
            var stage=PrefabStageUtility.GetCurrentPrefabStage();
            if(stage!=null)
            {
                PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot,stage.assetPath);
                StageUtility.GoToMainStage();
            }
            string originalGuid=AssetDatabase.AssetPathToGUID(OldMap);
            string error=AssetDatabase.MoveAsset(OldMap,KayKitHexSetup.StarterPath);
            if(!string.IsNullOrEmpty(error)) throw new Exception(error);
            foreach(var name in new[]{"Cave_Dark","Cave_Floor","Cave_Stone"})
            {
                error=AssetDatabase.MoveAsset("Assets/ProjectZ/MapAuthoring/Samples/"+name+".mat","Assets/ProjectZ/MapEdit/Materials/"+name+".mat");
                if(!string.IsNullOrEmpty(error)) throw new Exception(error);
            }
            var contents=PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                contents.name="HuntingGround_Island";
                contents.GetComponent<ZooMap>().mapId="hunting_island_01";
                PrefabUtility.SaveAsPrefabAsset(contents,KayKitHexSetup.StarterPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            var previous=Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var mapObject=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(KayKitHexSetup.StarterPath),scene);
            mapObject.transform.position=Vector3.zero;
            var cameraObject=new GameObject("Main Camera");
            SceneManager.MoveGameObjectToScene(cameraObject,scene);
            cameraObject.tag="MainCamera";
            var camera=cameraObject.AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.22f,.36f,.43f);
            camera.nearClipPlane=.3f; camera.farClipPlane=180;
            cameraObject.AddComponent<AudioListener>();
            var controller=cameraObject.AddComponent<HuntingCameraController>();
            controller.ApplyView();
            var sun=new GameObject("Sun"); SceneManager.MoveGameObjectToScene(sun,scene);
            sun.transform.rotation=Quaternion.Euler(50,-35,0);
            var light=sun.AddComponent<Light>(); light.type=LightType.Directional; light.intensity=1.1f; light.shadows=LightShadows.Soft;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.55f,.60f,.65f);
            RenderSettings.sun=light;
            EditorSceneManager.SaveScene(scene,ScenePath);
            foreach(var old in previous) if(!old.isDirty) EditorSceneManager.CloseScene(old,true);
            var builds=EditorBuildSettings.scenes.ToList();
            if(!builds.Any(s=>s.path==ScenePath)) builds.Add(new EditorBuildSettingsScene(ScenePath,true));
            EditorBuildSettings.scenes=builds.ToArray();
            var issues=mapObject.GetComponent<ZooMap>().ValidateMap();
            if(issues.Count>0) throw new Exception(string.Join("\n",issues.Select(i=>i.message)));
            if(originalGuid!=AssetDatabase.AssetPathToGUID(KayKitHexSetup.StarterPath)) throw new Exception("Map GUID changed");
            ValidateCamera(controller,camera);
            File.WriteAllText("../Document/Validation/HuntingScene_Result.txt","PASS: map renamed/moved with GUID preserved; prefab linked in HuntingGround scene; map issues=0; camera bounds validated at landscape/portrait aspect ratios.\n" + ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject=cameraObject;
            if(SceneView.lastActiveSceneView!=null) SceneView.lastActiveSceneView.LookAt(new Vector3(0,0,8),Quaternion.Euler(50,0,0),22);
        }
        static void ValidateCamera(HuntingCameraController controller,Camera camera)
        {
            var initial=controller.focus;
            foreach(float aspect in new[]{16f/9,9f/16,4f/3})
            foreach(var position in new[]{new Vector3(-1000,0,-1000),new Vector3(1000,0,1000),Vector3.zero})
            {
                camera.aspect=aspect; controller.focus=position; controller.ApplyView();
                var plane=new Plane(Vector3.up,Vector3.zero);
                for(int i=0;i<4;i++)
                {
                    var ray=camera.ViewportPointToRay(new Vector3(i%2,i/2,0));
                    if(!plane.Raycast(ray,out float distance)) throw new Exception("No ground intersection");
                    var p=ray.GetPoint(distance);
                    if(Mathf.Abs(p.x)>49.01f || Mathf.Abs(p.z)>49.01f) throw new Exception("Camera outside map");
                }
            }
            camera.ResetAspect(); controller.focus=initial; controller.ApplyView();
        }
    }
}
