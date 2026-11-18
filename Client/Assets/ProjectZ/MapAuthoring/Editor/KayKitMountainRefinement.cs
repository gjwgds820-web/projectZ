using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapAuthoring.Editor
{
    public static class KayKitMountainRefinement
    {
        public static void Apply()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            bool inStage = stage != null && stage.assetPath == KayKitHexSetup.StarterPath;
            var root = inStage ? stage.prefabContentsRoot : PrefabUtility.LoadPrefabContents(KayKitHexSetup.StarterPath);
            try
            {
                var map = root.GetComponent<ZooMap>();
                var surface = map.GetSurfaceTiles().ToDictionary(t => t.coordinate);
                var brushes = map.tilePalette.tiles.Where(b => b.label == "hex_grass" || b.label.StartsWith("hex_grass_sloped")).ToArray();
                var samples = Enumerable.Range(0,6).Select(e => (HexGrid.Corner(e,1,map.orientation)+HexGrid.Corner(e+1,1,map.orientation))*.48f).Concat(new[]{Vector3.zero}).ToArray();
                var options = new System.Collections.Generic.List<(HexTileBrush brush,int rotation,float[] heights)>();
                foreach(var brush in brushes)
                for(int r=0;r<(brush.label=="hex_grass"?1:6);r++)
                    options.Add((brush,r,samples.Select(p=>KayKitCoastRefinement.Height(brush,r,p)).ToArray()));
                int low=0,high=0;
                foreach(var tile in surface.Values)
                {
                    if(tile.sourcePrefab == null || tile.sourcePrefab.name != "hex_grass") continue;
                    // Protect the coast and keep local summits flat.
                    var neighbors = HexGrid.Directions.Select(d=>surface.TryGetValue(tile.coordinate+d,out var n)?n:null).ToArray();
                    if(neighbors.Any(n=>n==null || n.sourcePrefab==null || n.sourcePrefab.name.StartsWith("hex_coast") || n.sourcePrefab.name=="hex_water")) continue;
                    if(!neighbors.Any(n=>n.level>tile.level)) continue;
                    var center = map.CellPosition(tile.coordinate);
                    float[] target = samples.Select(p => (SmoothHeight(center+p*map.hexRadius)-tile.level)*map.layerHeight).ToArray();
                    var best = options.OrderBy(o=>o.heights.Select((h,i)=>Mathf.Pow(h*map.hexRadius-target[i],2)).Sum()).First();
                    if(best.brush.label=="hex_grass") continue;
                    foreach(var child in tile.transform.Cast<Transform>().ToArray())
                        if(PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject)==tile.sourcePrefab) Undo.DestroyObjectImmediate(child.gameObject);
                    Undo.RecordObject(tile,"Smooth mountain slope");
                    tile.sourcePrefab=best.brush.prefab; tile.rotationSteps=best.rotation;
                    var visual=(GameObject)PrefabUtility.InstantiatePrefab(best.brush.prefab,root.scene);
                    visual.transform.SetParent(tile.transform,false);
                    var rotation=Quaternion.Euler(0,best.rotation*60,0);
                    visual.transform.localPosition=rotation*best.brush.offset*map.hexRadius;
                    visual.transform.localRotation=rotation*Quaternion.Euler(best.brush.euler);
                    visual.transform.localScale=best.brush.scale*map.hexRadius;
                    foreach(var filter in visual.GetComponentsInChildren<MeshFilter>(true))
                        if(filter.sharedMesh!=null && filter.GetComponent<Collider>()==null) filter.gameObject.AddComponent<MeshCollider>().sharedMesh=filter.sharedMesh;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
                    Undo.RegisterCreatedObjectUndo(visual,"Smooth mountain slope");
                    if(tile.GetComponentsInChildren<MeshFilter>().Length!=1) throw new InvalidOperationException("Overlapping slope visual");
                    if(best.brush.label.EndsWith("low")) low++; else high++;
                }
                var issues=map.ValidateMap();
                if(issues.Count>0) throw new InvalidOperationException(string.Join("\n",issues.Select(i=>i.message)));
                PrefabUtility.SaveAsPrefabAsset(root,KayKitHexSetup.StarterPath);
                AssetDatabase.SaveAssets();
                File.WriteAllText("../Document/Validation/KayKit_Mountain_Result.txt",$"PASS: low slopes={low}; high slopes={high}; blocks={map.GetTiles().Length}; map issues=0.\nCoast, water and summits preserved. Slope direction selected by mesh height samples against the mountain profile.\n");
                Selection.activeGameObject=root;
                if(SceneView.lastActiveSceneView!=null) SceneView.lastActiveSceneView.LookAt(root.transform.TransformPoint(new Vector3(0,3,21)),Quaternion.Euler(38,0,0),32);
            }
            finally { if(!inStage) PrefabUtility.UnloadPrefabContents(root); }
        }
        static float SmoothHeight(Vector3 p) => 1+Mathf.Max(Peak(p,-15,20,11,8),Peak(p,0,26,12,11),Peak(p,17,21,10,7));
        static float Peak(Vector3 p,float x,float z,float radius,float height) => Mathf.Max(0,1-Vector2.Distance(new Vector2(p.x,p.z),new Vector2(x,z))/radius)*height;
    }
}
