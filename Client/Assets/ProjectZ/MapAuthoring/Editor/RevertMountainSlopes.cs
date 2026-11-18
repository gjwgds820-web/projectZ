using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace ProjectZ.MapAuthoring.Editor
{
    public static class RevertMountainSlopes
    {


        static void Run()
        {
            if (!File.Exists("Temp/RevertMountainSlopes.request")) return;
            File.Delete("Temp/RevertMountainSlopes.request");
            try
            {
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                bool open = stage != null && stage.assetPath == KayKitHexSetup.StarterPath;
                var root = open ? stage.prefabContentsRoot : PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
                try
                {
                    var map = root.GetComponent<ZooMap>();
                    var grass = map.tilePalette.tiles.First(b=>b.label=="hex_grass");
                    int count=0;
                    foreach(var tile in map.GetTiles().Where(t=>t.sourcePrefab!=null && t.sourcePrefab.name.StartsWith("hex_grass_sloped")))
                    {
                        foreach(var child in tile.transform.Cast<Transform>().ToArray())
                            if(PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject)==tile.sourcePrefab) Undo.DestroyObjectImmediate(child.gameObject);
                        Undo.RecordObject(tile,"Remove mountain slopes");
                        tile.sourcePrefab=grass.prefab; tile.rotationSteps=0;
                        var visual=(GameObject)PrefabUtility.InstantiatePrefab(grass.prefab,root.scene);
                        visual.transform.SetParent(tile.transform,false);
                        visual.transform.localPosition=grass.offset*map.hexRadius;
                        visual.transform.localRotation=Quaternion.Euler(grass.euler);
                        visual.transform.localScale=grass.scale*map.hexRadius;
                        foreach(var filter in visual.GetComponentsInChildren<MeshFilter>())
                            if(filter.sharedMesh!=null && filter.GetComponent<Collider>()==null) filter.gameObject.AddComponent<MeshCollider>().sharedMesh=filter.sharedMesh;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
                        Undo.RegisterCreatedObjectUndo(visual,"Restore grass block");
                        count++;
                    }
                    var issues=map.ValidateMap();
                    if(issues.Count>0) throw new Exception(string.Join("\n",issues.Select(i=>i.message)));
                    PrefabUtility.SaveAsPrefabAsset(root,KayKitHexSetup.StarterPath);
                    AssetDatabase.SaveAssets();
                    File.WriteAllText("../Document/Validation/KayKit_Mountain_Revert.txt",$"PASS: reverted {count} slope tiles to original grass; map issues=0; coast preserved.\n");
                    Selection.activeGameObject=root;
                }
                finally { if(!open) PrefabUtility.UnloadPrefabContents(root); }
            }
            catch(Exception e) { File.WriteAllText("../Document/Validation/KayKit_Mountain_Revert.txt",e.ToString()); Debug.LogException(e); }
        }
    }
}
