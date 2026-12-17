using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal;
using UnityEngine.Rendering;

namespace ProjectZ.EditorTools
{
    public static class AssetRenderingAudit
    {
        public static readonly string[] Roots = { "Assets/ThirdParty/KayKit", "Assets/ThirdParty/Low-Poly_Mega_Pack", "Assets/ThirdParty/Monsters Ultimate Pack 09 Cute Series", "Assets/ThirdParty/Quirky Series", "Assets/ThirdParty/Suriyun" };
        [MenuItem("Tools/Project Z/Assets/Audit Rendering")]
        public static void Audit()
        {
            var lines = new List<string> { "kind\tasset\tobject\tdetail" };
            var paths = AssetDatabase.GetAllAssetPaths().Where(p => Roots.Any(r => p.StartsWith(r + "/", StringComparison.Ordinal))).ToArray();
            var shaders = new HashSet<Shader>();
            int materials = 0, prefabs = 0, models = 0;
            foreach (string p in paths)
            {
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".mat")
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                    if (m == null) { lines.Add("ERROR\t" + p + "\t\tMaterial load failed"); continue; }
                    materials++;
                    if (m.shader != null) shaders.Add(m.shader);
                    lines.Add("MATERIAL\t" + p + "\t" + m.name + "\t" + (m.shader == null ? "MISSING" : m.shader.name + " | supported=" + m.shader.isSupported + " | pipeline=" + m.GetTag("RenderPipeline", false, "") + " | passes=" + m.passCount));
                    var so = new SerializedObject(m);
                    var prop = so.GetIterator();
                    while (prop.Next(true))
                        if (prop.propertyType == SerializedPropertyType.ObjectReference && prop.objectReferenceValue == null && prop.objectReferenceInstanceIDValue != 0)
                            lines.Add("ERROR\t" + p + "\t" + m.name + "\tMissing reference: " + prop.propertyPath);
                }
                if (ext != ".prefab" && ext != ".fbx") continue;
                if (ext == ".prefab") prefabs++; else models++;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) { lines.Add("ERROR\t" + p + "\t\tGameObject load failed"); continue; }
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0)
                        lines.Add("ERROR\t" + p + "\t" + t.name + "\tMissing script");
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var materialsToCheck = r.sharedMaterials;
                    if (r is ParticleSystemRenderer && r.GetComponent<ParticleSystem>() != null && !r.GetComponent<ParticleSystem>().trails.enabled)
                        materialsToCheck = materialsToCheck.Take(1).ToArray();
                    foreach (var m in materialsToCheck)
                    {
                        if (m == null) lines.Add("ERROR\t" + p + "\t" + r.name + "\tMissing material");
                        else if (m.shader == null || m.shader.name == "Hidden/InternalErrorShader" || !m.shader.isSupported)
                            lines.Add("ERROR\t" + p + "\t" + r.name + "\tInvalid shader: " + m.name);
                        else if (!AssetDatabase.GetAssetPath(m).EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                            lines.Add("EMBEDDED\t" + p + "\t" + r.name + "\t" + AssetDatabase.GetAssetPath(m) + " | " + m.name + " | " + m.shader.name);
                    }
                    if (r is SkinnedMeshRenderer skin && skin.sharedMesh == null)
                        lines.Add("ERROR\t" + p + "\t" + r.name + "\tMissing skinned mesh");
                    if (r is MeshRenderer && (r.GetComponent<MeshFilter>() == null || r.GetComponent<MeshFilter>().sharedMesh == null))
                        lines.Add("ERROR\t" + p + "\t" + r.name + "\tMissing mesh");
                }
            }
            foreach (var s in shaders)
                foreach (var msg in ShaderUtil.GetShaderMessages(s))
                    lines.Add("SHADER_" + msg.severity + "\t" + AssetDatabase.GetAssetPath(s) + "\t" + s.name + "\t" + msg.message.Replace('\n', ' '));
            lines.Add("TOTAL\t\t\tmaterials=" + materials + "; prefabs=" + prefabs + "; models=" + models);
            File.WriteAllLines("../Document/Validation/AssetRenderingAudit.tsv", lines);
            Debug.Log("Project Z rendering audit complete: " + lines.Last());
        }

        [MenuItem("Tools/Project Z/Assets/Render Verification Previews")]
        public static void RenderPreviews()
        {
            string[] wanted = { "hex_grass", "trampoline", "field_hockey_stick", "Dragon Water", "Fox", "DragonSD_00" };
            var prefabPaths = AssetDatabase.FindAssets("t:Prefab", Roots).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            Directory.CreateDirectory("../Document/Media/AssetRenderingPreviews");
            var result = new List<string>();
            foreach (string name in wanted)
            {
                string p = prefabPaths.First(x => Path.GetFileNameWithoutExtension(x) == name && (!x.Contains("Low-Poly_Mega_Pack") || x.Contains("/URP/")));
                var preview = new PreviewRenderUtility();
                try
                {
                    var go = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(p));
                    preview.AddSingleGO(go);
                    foreach (var lod in go.GetComponentsInChildren<LODGroup>()) lod.ForceLOD(0);
                    var renderers = go.GetComponentsInChildren<Renderer>();
                    var bounds = new Bounds(go.transform.position, Vector3.zero);
                    bool first = true;
                    foreach (var r in renderers)
                    {
                        var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                        if (mesh == null) continue;
                        var b = mesh.bounds;
                        for (int i = 0; i < 8; i++)
                        {
                            var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                            var point = r.transform.TransformPoint(corner);
                            if (first) { bounds = new Bounds(point, Vector3.zero); first = false; } else bounds.Encapsulate(point);
                        }
                    }
                    preview.camera.fieldOfView = 30;
                    preview.camera.transform.position = bounds.center + new Vector3(1, .7f, -1).normalized * Mathf.Max(bounds.size.magnitude, .1f) * 2.5f;
                    preview.camera.transform.LookAt(bounds.center);
                    preview.camera.nearClipPlane = .01f; preview.camera.farClipPlane = 10000;
                    preview.camera.clearFlags = CameraClearFlags.Color; preview.camera.backgroundColor = new Color(.18f, .21f, .25f);
                    preview.lights[0].intensity = 1.2f; preview.lights[0].transform.rotation = Quaternion.Euler(45, 35, 0);
                    preview.lights[1].intensity = .6f;
                    preview.ambientColor = new Color(.5f, .5f, .5f);
                    preview.BeginPreview(new Rect(0, 0, 512, 512), GUIStyle.none);
                    preview.Render(true);
                    var rendered = preview.EndPreview();
                    var previous = RenderTexture.active;
                    var rt = RenderTexture.GetTemporary(512, 512, 0);
                    try
                    {
                        Graphics.Blit(rendered, rt); RenderTexture.active = rt;
                        var pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
                        pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); pixels.Apply();
                        File.WriteAllBytes("../Document/Media/AssetRenderingPreviews/" + name.Replace(' ', '_') + ".png", pixels.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(pixels);
                    }
                    finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
                    result.Add(p);
                }
                finally { preview.Cleanup(); }
            }
            File.WriteAllLines("../Document/Media/AssetRenderingPreviews/verified-assets.txt", result);
        }

        [MenuItem("Tools/Project Z/Assets/Validate Demo Scenes")]
        public static void CheckScenes()
        {
            var report = new List<string>();
            int count = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", Roots))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(p);
                try
                {
                    count++;
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        foreach (var t in root.GetComponentsInChildren<Transform>(true))
                            if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0) report.Add(p + "\t" + t.name + "\tMissing script");
                        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        {
                            var slots = r.sharedMaterials;
                            if (r is ParticleSystemRenderer && !r.GetComponent<ParticleSystem>().trails.enabled) slots = slots.Take(1).ToArray();
                            foreach (var m in slots)
                            {
                                if (m == null) report.Add(p + "\t" + r.name + "\tMissing material");
                                else if (m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader") report.Add(p + "\t" + r.name + "\tInvalid shader");
                                else if (m.shader.name == "Standard" || m.shader.name == "Toon/SoftSurface") report.Add(p + "\t" + r.name + "\tBuilt-in shader: " + m.name);
                            }
                            if (r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh == null) report.Add(p + "\t" + r.name + "\tMissing mesh");
                        }
                        foreach (var v in root.GetComponentsInChildren<Volume>(true))
                            if (v.sharedProfile == null) report.Add(p + "\t" + v.name + "\tMissing Volume profile");
                    }
                }
                finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
            }
            report.Insert(0, "Scenes checked: " + count + "; issues: " + report.Count);
            File.WriteAllLines("../Document/Validation/AssetSceneValidation.tsv", report);
        }
    }
}
