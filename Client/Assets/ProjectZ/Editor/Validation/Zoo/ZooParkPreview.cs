using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    [InitializeOnLoad]
    public static class ZooParkPreview
    {
        const string FolderKey="ProjectZ.ParkSample.Folder";
        const string SceneKey="ProjectZ.ParkSample.Previous";
        const string Menu="Tools/Project Z/동물원/완성형 동물원 미리보기";
        static ZooParkPreview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state==PlayModeStateChange.EnteredEditMode) Restore();
            };
            EditorApplication.delayCall+=()=>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Restore();
            };
        }

        [MenuItem(Menu,true)]
        static bool CanStart() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating;

        [MenuItem(Menu)]
        public static void Start()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Restore();
            var folder=Path.GetFullPath(Path.Combine(Application.temporaryCachePath,"ZooPreview",Guid.NewGuid().ToString("N")));
            ZooParkSample.Create(Path.Combine(folder,"ZooMain.json"));
            var main=AssetDatabase.LoadAssetAtPath<SceneAsset>(ZooMainChecks.ScenePath);
            if(!main) throw new FileNotFoundException(ZooMainChecks.ScenePath);
            var previous=EditorSceneManager.playModeStartScene;
            SessionState.SetString(SceneKey,previous?AssetDatabase.GetAssetPath(previous):"");
            SessionState.SetString(FolderKey,folder);
            try
            {
                EditorSceneManager.playModeStartScene=main;
                EditorApplication.EnterPlaymode();
            }
            catch { Restore(); throw; }
        }

        static void Restore()
        {
            var folder=SessionState.GetString(FolderKey,"");
            if (folder.Length==0) return;
            string scene=SessionState.GetString(SceneKey,"");
            SessionState.EraseString(FolderKey);
            SessionState.EraseString(SceneKey);
            EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(scene)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(scene);
            // Only the unique throwaway sandbox created by this launcher.
            if (Path.GetDirectoryName(folder)!=Path.GetFullPath(Path.Combine(Application.temporaryCachePath,"ZooPreview")) ||
                !Guid.TryParseExact(Path.GetFileName(folder),"N",out _)) return;
            try { if(Directory.Exists(folder)) Directory.Delete(folder,true); }
            catch (IOException ex) { Debug.LogWarning(ex.Message); }
            catch (UnauthorizedAccessException ex) { Debug.LogWarning(ex.Message); }
        }
    }
}
