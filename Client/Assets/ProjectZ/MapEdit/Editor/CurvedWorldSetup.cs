using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class CurvedWorldSetup
    {
        const string Root = "Assets/ProjectZ/MapEdit/CurvedWorld";
        [MenuItem("ProjectZ/Rendering/Apply Curved World")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play before applying Curved World.");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.name != "HuntingGround") throw new InvalidOperationException("Open HuntingGround first.");
            var camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("Main Camera is missing.");
            var shader = Shader.Find("ProjectZ/Curved World/Lit");
            if (shader == null || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Curved World shader is missing or has compile errors.");
            Directory.CreateDirectory(Root + "/Materials");
            AssetDatabase.Refresh();
            string backup = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Archive/HuntingGround_BeforeCurvedWorld.unity.txt"));
            if (!File.Exists(backup)) File.Copy(scene.path, backup);
            var controller = camera.GetComponent<CurvedWorldController>();
            if (controller != null) controller.enabled = false;
            else controller = Undo.AddComponent<CurvedWorldController>(camera.gameObject);
            controller.enabled = false;
            var sceneMaterials = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
                .SelectMany(r => r.sharedMaterials).Where(m => m != null);
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>("Assets/ProjectZ/MapEdit/Wildlife/WildlifeCatalog.asset");
            var animalMaterials = catalog.bindings.SelectMany(b => b.prefab.GetComponentsInChildren<Renderer>(true))
                .SelectMany(r => r.sharedMaterials).Where(m => m != null);
            var sources = sceneMaterials.Concat(animalMaterials).Distinct().ToArray();
            var pairs = new List<CurvedWorldController.MaterialPair>();
            foreach (var source in sources)
            {
                if (source.shader.name == shader.name || source.shader.name == "ProjectZ/Curved World/Water") continue;
                bool lit = source.shader.name == "Universal Render Pipeline/Lit";
                bool soft = source.shader.name == "Shader Graphs/SoftSurfaceGraph";
                if (!lit && !soft) throw new InvalidOperationException("Unsupported scene material: " + source.name + " / " + source.shader.name);
                string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
                string safeName = string.Concat(source.name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));
                string path = Root + "/Materials/" + safeName + "_" + guid.Substring(0, 8) + ".mat";
                var result = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (result == null) { result = new Material(shader); AssetDatabase.CreateAsset(result, path); }
                if (lit) { result.CopyPropertiesFromMaterial(source); result.shader = shader; }
                else
                {
                    result.shader = shader;
                    var texture = source.GetTexture("_MainTex");
                    var color = source.GetColor("_Color");
                    float emission = source.GetFloat("_Emission");
                    result.SetTexture("_BaseMap", texture);
                    result.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
                    result.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
                    result.SetColor("_BaseColor", color);
                    result.SetTexture("_EmissionMap", texture);
                    result.SetColor("_EmissionColor", new Color(color.r * emission, color.g * emission, color.b * emission, 1));
                    result.SetFloat("_Smoothness", 0);
                    result.SetFloat("_Metallic", 0);
                    result.EnableKeyword("_EMISSION");
                }
                result.name = source.name + "_Curved";
                result.enableInstancing = source.enableInstancing;
                EditorUtility.SetDirty(result);
                pairs.Add(new CurvedWorldController.MaterialPair { original = source, curved = result });
            }
            controller.targetCamera = camera;
            controller.materials = pairs;
            controller.curvature = .004f;
            controller.followCameraFocus = true;
            controller.previewInSceneView = false;
            controller.enabled = true;
            controller.Refresh();
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[CurvedWorld] Applied: " + pairs.Count + " material mappings, " +
                controller.RendererCount + " scene renderers. Curvature=" + controller.curvature +
                ". Game view curved; Scene view flat. Disable CurvedWorldController to restore.", controller);
        }
    }
}
