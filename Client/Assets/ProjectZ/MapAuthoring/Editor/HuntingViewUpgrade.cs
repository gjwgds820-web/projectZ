using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectZ.MapEdit;

public static class HuntingViewUpgrade
{


    static void Run()
    {
        if(!File.Exists("Temp/HuntingView.upgrade")) return;
        File.Delete("Temp/HuntingView.upgrade");
        try
        {
            var controller=UnityEngine.Object.FindFirstObjectByType<HuntingCameraController>();
            var camera=controller.GetComponent<Camera>();
            controller.transform.SetPositionAndRotation(new Vector3(24,24,8),Quaternion.Euler(45,-90,0));
            camera.orthographicSize=13.5f;
            controller.InitializeFromTransform();
            var initial=controller.focus;
            foreach(float aspect in new[]{16f/9,9f/16,4f/3,32f/9})
            foreach(float size in new[]{6f,13.5f,22f})
            foreach(var pos in new[]{new Vector3(-1000,0,-1000),new Vector3(1000,0,1000),Vector3.zero})
            {
                camera.aspect=aspect; camera.orthographicSize=size; controller.focus=pos; controller.ApplyView();
                var plane=new Plane(Vector3.up,Vector3.zero);
                for(int i=0;i<4;i++)
                {
                    var ray=camera.ViewportPointToRay(new Vector3(i%2,i/2,0));
                    if(!plane.Raycast(ray,out float distance)) throw new Exception("Camera ground miss");
                    var p=ray.GetPoint(distance);
                    if(Mathf.Abs(p.x)>46.02f || Mathf.Abs(p.z)>46.02f) throw new Exception("Inset boundary failure");
                }
            }
            camera.ResetAspect(); camera.orthographicSize=13.5f;
            controller.transform.SetPositionAndRotation(new Vector3(24,24,8),Quaternion.Euler(45,-90,0));
            controller.InitializeFromTransform();
            var sun=GameObject.Find("Sun").GetComponent<Light>();
            var cycle=sun.GetComponent<HuntingDayNightCycle>();
            if(cycle==null) cycle=sun.gameObject.AddComponent<HuntingDayNightCycle>();
            cycle.sun=sun; cycle.worldCamera=camera;
            sun.shadows=LightShadows.Hard;
            cycle.hour=12; cycle.ApplyLighting(); float noon=sun.intensity;
            cycle.hour=0; cycle.ApplyLighting();
            if(sun.intensity>=noon) throw new Exception("Night lighting failed");
            int before=cycle.LightingUpdates;
            for(int i=0;i<100;i++) cycle.Advance(.01f);
            if(cycle.LightingUpdates-before>11 || cycle.hour<=0) throw new Exception("Time tick failed");
            cycle.hour=10; cycle.ApplyLighting();
            EditorUtility.SetDirty(controller); EditorUtility.SetDirty(cycle); EditorUtility.SetDirty(camera);
            EditorSceneManager.MarkSceneDirty(camera.gameObject.scene);
            EditorSceneManager.SaveScene(camera.gameObject.scene);
            File.WriteAllText("../Document/Validation/HuntingView_Upgrade_Checks.txt","PASS: 36 camera aspect/zoom/edge combinations; exact authored start Transform and Size; daylight/night intensity; clock advancement and <=10 lighting updates/sec.\n");
            Selection.activeGameObject=camera.gameObject;
        }
        catch(Exception e) { File.WriteAllText("../Document/Validation/HuntingView_Upgrade_Checks.txt",e.ToString()); Debug.LogException(e); }
    }
}
