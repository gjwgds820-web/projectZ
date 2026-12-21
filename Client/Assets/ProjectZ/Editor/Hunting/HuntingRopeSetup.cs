using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingRopeSetup
    {
        const string Output = "Assets/ProjectZ/Art/Capture";
        const string Props = "Assets/ThirdParty/Low-Poly_Mega_Pack/Sports_equipment-Low_Poly_Big_Pack/Prefabs/URP/";
        [MenuItem("Tools/Project Z/Wildlife/Configure Rope Capture")]
        public static void Install()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before installing.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            if (input == null || input.gameObject.scene.path != "Assets/ProjectZ/Scenes/HuntingGround.unity")
                throw new InvalidOperationException("Open HuntingGround first.");
            Directory.CreateDirectory(Output); AssetDatabase.Refresh();
            var ropeIcon = RenderIcon("skipping_rope", new Vector3(0, 1, -.2f));
            var handIcon = RenderIcon("baseball_glove", new Vector3(1, .7f, -1));
            var capture = input.GetComponent<HuntingRopeCapture>();
            if (capture == null) capture = Undo.AddComponent<HuntingRopeCapture>(input.gameObject);
            Undo.RecordObject(capture, "Configure rope capture");
            capture.ropeIcon = ropeIcon; capture.handIcon = handIcon;
            if (input.GetComponent<HuntingCaptureHUD>() == null) Undo.AddComponent<HuntingCaptureHUD>(input.gameObject);
            EditorUtility.SetDirty(capture); EditorSceneManager.MarkSceneDirty(input.gameObject.scene);
            EditorSceneManager.SaveScene(input.gameObject.scene);
            Debug.Log("[RopeCapture] Installed. Existing animal models/poses + Low-Poly rope/glove icons. 1 Hand / 2 Rope / 3 Move.");
        }
        static Sprite RenderIcon(string assetName, Vector3 view)
        {
            string path = Output + "/" + assetName + ".png";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Props + assetName + ".prefab");
            if (prefab == null) throw new FileNotFoundException(Props + assetName);
            var preview = new PreviewRenderUtility();
            try
            {
                var model = UnityEngine.Object.Instantiate(prefab); preview.AddSingleGO(model);
                foreach (var body in model.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
                var renderers = model.GetComponentsInChildren<Renderer>();
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var camera = preview.camera;
                camera.orthographic = true; camera.orthographicSize = bounds.extents.magnitude * .95f;
                camera.transform.position = bounds.center + view.normalized * bounds.size.magnitude * 3;
                camera.transform.LookAt(bounds.center); camera.nearClipPlane = .001f; camera.farClipPlane = 1000;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                preview.lights[0].intensity = 1.3f; preview.lights[0].transform.rotation = Quaternion.Euler(40, 30, 0);
                preview.lights[1].intensity = .7f; preview.ambientColor = Color.gray;
                preview.BeginPreview(new Rect(0, 0, 192, 192), GUIStyle.none); preview.Render(true);
                var rendered = preview.EndPreview();
                var prior = RenderTexture.active; var rt = RenderTexture.GetTemporary(192, 192, 0, RenderTextureFormat.ARGB32);
                var pixels = new Texture2D(192, 192, TextureFormat.RGBA32, false);
                try
                {
                    Graphics.Blit(rendered, rt); RenderTexture.active = rt;
                    pixels.ReadPixels(new Rect(0, 0, 192, 192), 0, 0); pixels.Apply();
                    File.WriteAllBytes(path, pixels.EncodeToPNG());
                }
                finally { RenderTexture.active = prior; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(pixels); }
            }
            finally { preview.Cleanup(); }
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
