using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit.Editor
{
    // Run without -quit. Uses the same isolated preview routing as ZooParkPreview.
    [InitializeOnLoad]
    public static class ZooOpeningTourChecks
    {
        const string Key = "ProjectZ.Checks.Welcome";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static int ticks;
        static float started;
        static bool fireworksChecked;
        static bool watched, fed, arrived;
        static string previous = "";

        static ZooOpeningTourChecks()
        {
            if (Application.isBatchMode && SessionState.GetBool(Key, false))
                EditorApplication.update += Observe;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("First tour: " + what);
        }

        public static void Run()
        {
            Check(Application.isBatchMode, "batch mode required");
            var folder = Path.Combine(Application.temporaryCachePath, "ZooPreview", Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "ZooMain.json");
            var sandbox = EditorSceneManager.NewPreviewScene();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectZ/Maps/ZooMap_Main.prefab");
                var map = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, sandbox)).GetComponent<ZooMap>();
                ZooPlacement.PrepareLand(map);
                var catalog = new ZooSpecies(
                    AssetDatabase.LoadAssetAtPath<WildlifeCatalog>("Assets/ProjectZ/Data/WildlifeCatalog.asset"),
                    AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/ProjectZ/Data/Tables/Wildlife.json"));
                var store = new ZooStore(path, catalog, map.GetHabitats());
                store.Load();
                var herd = new ZooHerd(store, catalog, map);
                var layout = new ZooPlacement(map);
                layout.Restore(store);
                var pen = herd.Pens.Single(p => p.Region.initiallyUnlocked);
                var item = layout.Items.Single(i => i.habitat == pen.Region);
                Check(herd.PurchaseLand(pen), "meadow");
                var trip = new HuntingCaptureArchive.Hunt { id = "first", animals = new() };
                Check(store.Import(new HuntingCaptureArchive.Document { version = 1, hunts = new() { trip } }, out _), "return");
                Check(layout.SuggestLand(item, Vector3.zero, out var cell) && layout.InstallFinished(store, item, cell, 0) == ZooPlacement.Problem.None, "automatic road");
                layout.SetExhibits(herd);
                var rabbit = store.Data.animals.Single();
                Check(herd.Place(rabbit, pen, herd.Suggest(rabbit, pen)) == ZooHerd.Reject.None, "rabbit placement");
                store.Load();
                Check(!store.Data.parkOpened && store.Data.zooLevel == 1, "no automatic opening on load");
            }
            finally { EditorSceneManager.ClosePreviewScene(sandbox); }
            SessionState.SetString("ProjectZ.ParkSample.Folder", folder);
            SessionState.SetBool(Key, true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ZooMainChecks.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        static void Observe()
        {
            if (!EditorApplication.isPlaying || ++ticks < 10) return;
            try
            {
                var ui = UnityEngine.Object.FindFirstObjectByType<ZooMapView>();
                Check(ui, "zoo scene");
                T Get<T>(string field) => (T)typeof(ZooMapView).GetField(field, Private).GetValue(ui);
                var visitors = Get<ZooVisitors>("guests");
                var state = Get<ZooHerd>("herd").Data;
                if (ticks == 10)
                {
                    // A batch editor can start unfocused. Model a user bringing the game to the foreground.
                    if (Get<bool>("awayUnfocused"))
                        typeof(ZooMapView).GetMethod("OfflineFocus", Private).Invoke(ui, new object[] { true });
                    var button = Get<Text>("launchPark").transform.parent.GetComponent<Button>();
                    Check(!visitors.Operating && visitors.Active == 0 && button.isActiveAndEnabled, "wait for manual opening");
                    button.onClick.Invoke();
                    Check(visitors.Operating && state.parkOpened && !visitors.OpenPark(), "one opening only");
                    started = Time.realtimeSinceStartup;
                }
                if (!fireworksChecked && Get<float>("welcomeTime") > 1.25f)
                {
                    var sparks = Get<ZooFireworks>("fireworks");
                    var frame = Get<RectTransform>("welcomeFrame");
                    Check(frame.anchorMax.x > frame.anchorMin.x && frame.anchorMax.y > frame.anchorMin.y, "safe frame");
                    Check(sparks && sparks.isActiveAndEnabled && sparks.GetComponent<CanvasRenderer>(), "fireworks renderer");
                    Canvas.ForceUpdateCanvases();
                    if (sparks.rectTransform.rect.width > 0)
                        Check(sparks.canvasRenderer.GetMesh()?.vertexCount > 0, "fireworks mesh");
                    fireworksChecked = true;
                }
                Check(Time.realtimeSinceStartup - started < 140, "tour timeout");
                var layer = Get<RectTransform>("welcomeLayer");
                if (!layer)
                {
                    Check(fireworksChecked && arrived && watched && fed && state.visits.admissions > 0 && state.FeedRevenue == 0, "free opening demonstration");
                    var data = JsonUtility.FromJson<ZooState>(File.ReadAllText(Path.Combine(SessionState.GetString("ProjectZ.ParkSample.Folder",""), "ZooMain.json")));
                    Check(data.parkOpened && data.visits.admissions == state.visits.admissions, "saved visit");
                    Debug.Log("ZL_OPENING PASS | manual gate, fireworks, ferry, observation, free feeding, save");
                    Finish(0);
                    return;
                }
                string step = Get<Text>("welcomeText").text;
                if (step == previous) return;
                previous = step;
                Debug.Log("ZL_OPENING " + step);
                arrived |= step.Contains("따라") || step.Contains("Follow");
                watched |= step.Contains("구경") || step.Contains("watching");
                fed |= step.Contains("먹이") || step.Contains("feeding");
            }
            catch (Exception error) { Debug.LogException(error); Finish(1); }
        }

        static void Finish(int result)
        {
            EditorApplication.update -= Observe;
            SessionState.EraseBool(Key);
            EditorApplication.Exit(result);
        }
    }
}
