using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class KayKitCaveSetup
    {
        public static void Build()
        {
            var stage=PrefabStageUtility.GetCurrentPrefabStage();
            bool open=stage!=null && stage.assetPath==KayKitHexSetup.StarterPath;
            var root=open?stage.prefabContentsRoot:PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                if(root.transform.Find("Cave_Natural")!=null) throw new Exception("Cave already exists");
                var map=root.GetComponent<ZooMap>();
                var cave=new GameObject("Cave_Natural");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cave,root.scene);
                cave.transform.SetParent(root.transform,false);
                Undo.RegisterCreatedObjectUndo(cave,"Add natural cave");
                int carved=0;
                foreach(var tile in map.GetTiles())
                {
                    var p=map.CellPosition(tile.coordinate);
                    if(Mathf.Abs(p.x)<4.4f && p.z>13 && p.z<27 && tile.level>=2 && tile.level<=5)
                    { Undo.DestroyObjectImmediate(tile.gameObject); carved++; }
                }
                const string folder="Assets/ProjectZ/MapAuthoring/Samples";
                var shader=Shader.Find("Universal Render Pipeline/Lit");
                if(shader==null) shader=Shader.Find("Standard");
                var stone=Material(folder+"/Cave_Stone.mat",shader,new Color(.23f,.25f,.23f));
                var dark=Material(folder+"/Cave_Dark.mat",shader,new Color(.035f,.045f,.04f));
                var floor=Material(folder+"/Cave_Floor.mat",shader,new Color(.20f,.18f,.14f));
                // A real recessed corridor with solid side walls, roof and rear wall.
                Box(cave.transform,"Tunnel_Floor",new Vector3(0,.9f,21),new Vector3(6.4f,.15f,12),floor);
                Box(cave.transform,"Tunnel_Left",new Vector3(-3.4f,2.7f,22),new Vector3(1,3.7f,10),stone);
                Box(cave.transform,"Tunnel_Right",new Vector3(3.4f,2.7f,22),new Vector3(1,3.7f,10),stone);
                Box(cave.transform,"Tunnel_Ceiling",new Vector3(0,4.5f,22),new Vector3(7.8f,.8f,10),stone);
                Box(cave.transform,"Tunnel_Dark_Back",new Vector3(0,2.7f,26.5f),new Vector3(6.4f,3.8f,.6f),dark);
                Rock(cave.transform,"A",new Vector3(-3.3f,2.3f,17.2f),new Vector3(2.7f,3.6f,3),-15);
                Rock(cave.transform,"C",new Vector3(3.3f,2.2f,17.4f),new Vector3(2.8f,3.5f,3),20);
                Rock(cave.transform,"B",new Vector3(-2.0f,4.2f,17.6f),new Vector3(3.3f,1.8f,3.3f),-20);
                Rock(cave.transform,"D",new Vector3(.6f,4.5f,17.5f),new Vector3(3.6f,2,3.4f),8);
                Rock(cave.transform,"E",new Vector3(2.8f,3.9f,17.6f),new Vector3(2.6f,2,3.2f),25);
                Rock(cave.transform,"C",new Vector3(-4.4f,1.4f,15.3f),new Vector3(2,1.4f,1.9f),35);
                Rock(cave.transform,"A",new Vector3(4.5f,1.3f,15.9f),new Vector3(1.8f,1.1f,1.5f),-30);
                Rock(cave.transform,"E",new Vector3(-3.7f,1.1f,13.8f),new Vector3(.8f,.5f,.8f),15);
                var issues=map.ValidateMap();
                if(issues.Count>0) throw new Exception(string.Join("\n",issues.Select(i=>i.message)));
                PrefabUtility.SaveAsPrefabAsset(root,KayKitHexSetup.StarterPath);
                AssetDatabase.SaveAssets();
                File.WriteAllText("../Document/Validation/KayKit_Cave_Result.txt",$"PASS: cave added inside ZooMap_KayKit; carved blocks={carved}; rock instances=8; tunnel floor/walls/roof/back colliders present; map issues=0.\nCave at local x=0, entrance z=17, rear z=26.5. Decoration only; no traversal/navmesh gameplay added.\n");
                Selection.activeGameObject=cave;
                if(SceneView.lastActiveSceneView!=null) SceneView.lastActiveSceneView.LookAt(root.transform.TransformPoint(new Vector3(0,2.5f,18)),Quaternion.Euler(18,0,0),13);
            }
            finally { if(!open) PrefabUtility.UnloadPrefabContents(root); }
        }
        static Material Material(string path,Shader shader,Color color)
        {
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(mat!=null) return mat;
            mat=new Material(shader){color=color}; mat.SetFloat("_Smoothness",0);
            AssetDatabase.CreateAsset(mat,path); return mat;
        }
        static void Box(Transform parent,string name,Vector3 position,Vector3 size,Material mat)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name=name;
            go.transform.SetParent(parent,false); go.transform.localPosition=position; go.transform.localScale=size;
            go.GetComponent<MeshRenderer>().sharedMaterial=mat;
        }
        static void Rock(Transform parent,string variant,Vector3 center,Vector3 size,float yaw)
        {
            string path="Assets/ThirdParty/KayKit/Packs/KayKit - Medieval Hexagon Pack (for Unity)/Prefabs/decoration/nature/rock_single_"+variant+".prefab";
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var bounds=KayKitHexSetup.LocalMeshBounds(prefab);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent.gameObject.scene);
            go.transform.SetParent(parent,false);
            var scale=new Vector3(size.x/bounds.size.x,size.y/bounds.size.y,size.z/bounds.size.z);
            var rotation=Quaternion.Euler(0,yaw,0);
            go.transform.localScale=scale; go.transform.localRotation=rotation;
            go.transform.localPosition=center-rotation*Vector3.Scale(bounds.center,scale);
            foreach(var f in go.GetComponentsInChildren<MeshFilter>())
                if(f.sharedMesh!=null && f.GetComponent<Collider>()==null) f.gameObject.AddComponent<MeshCollider>().sharedMesh=f.sharedMesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }
    }
}
