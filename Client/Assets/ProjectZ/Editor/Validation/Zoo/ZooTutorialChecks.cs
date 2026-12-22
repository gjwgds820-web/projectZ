using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit.Editor
{
    // Run in a dedicated batch editor without -quit. The preview folder redirects
    // both the park and the field archive, including the additive scene transition.
    [InitializeOnLoad]
    public static class ZooTutorialChecks
    {
        const string Key = "ProjectZ.Checks.FirstDay";
        const string Preview = "ProjectZ.ParkSample.Folder";
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static IEnumerator route;
        static float deadline;
        static int frame;
        static string waiting;

        static ZooTutorialChecks()
        {
            if (Application.isBatchMode && SessionState.GetBool(Key,false))
                EditorApplication.update += Tick;
        }

        const string WithShelter = Key + ".Shelter";
        public static void Run() => Start(false);
        public static void RunWithShelter() => Start(true);

        static void Start(bool withShelter)
        {
            Check(Application.isBatchMode, "Requires an isolated batch editor");
            SessionState.SetBool(WithShelter, withShelter);
            SessionState.SetString(Preview, Path.Combine(Application.temporaryCachePath,"ZooPreview",Guid.NewGuid().ToString("N")));
            SessionState.SetBool(Key,true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ZooMainChecks.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("First day: " + message);
        }

        static T Find<T>() where T : Object => Object.FindFirstObjectByType<T>();
        static T Field<T>(object owner, string key) => (T)owner.GetType().GetField(key, Private).GetValue(owner);
        static Button Visible(string parent, string label) =>
            Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(b => b.isActiveAndEnabled && b.name == label && b.transform.parent.name == parent && b.IsInteractable());
        static void Press(Button button)
        {
            Check(button && button.isActiveAndEnabled && button.IsInteractable(), "inactive control " + button);
            Debug.Log("ZL_TUTORIAL click " + button.transform.parent.name + "/" + button.name);
            button.onClick.Invoke();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || Time.frameCount < 8 || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                if (route == null)
                {
                    route = FirstDay();
                    deadline = Time.realtimeSinceStartup + 120;
                }
                if (Time.realtimeSinceStartup > deadline)
                {
                    var buttons = Object.FindObjectsByType<Button>(FindObjectsSortMode.None);
                    throw new TimeoutException("Waiting for " + waiting + " / " +
                        string.Join(", ",buttons.Take(25).Select(b => b.transform.parent.name + "/" + b.name)));
                }
                if (waiting != null)
                {
                    var path = waiting.Split('/');
                    var button = Visible(path[0],path[1]);
                    if (!button) return;
                    if (path[0] == "Welcome")
                        Debug.Log("ZL_TUTORIAL guide " + button.transform.parent.Find("Title").GetComponent<Text>().text);
                    Press(button);
                    waiting = null;
                    deadline = Time.realtimeSinceStartup + 75;
                    return;
                }
                if (route.MoveNext())
                {
                    waiting = route.Current as string;
                    if (waiting != null) deadline = Time.realtimeSinceStartup + 75;
                }
                else Finish(0);
            }
            catch (Exception ex) { Debug.LogException(ex); Finish(1); }
        }

        static void Finish(int result)
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(Key);
            SessionState.EraseBool(WithShelter);
            EditorApplication.Exit(result);
        }

        static ZooState Snapshot() => JsonUtility.FromJson<ZooState>(File.ReadAllText(
            Path.Combine(SessionState.GetString(Preview,""),"ZooMain.json")));

        static HuntingWildlifeAgent Target(HuntingRopeCapture capture)
        {
            var lesson = typeof(HuntingRopeCapture).GetProperty("Tutorial", Private).GetValue(capture);
            return (HuntingWildlifeAgent)lesson.GetType().GetProperty("Target",Private).GetValue(lesson);
        }

        static Rect Screen(HuntingCaptureInput input,HuntingWildlifeAgent target)
        {
            Check(input.TryScreenBounds(target,out var rect,out _), "animal in sight");
            return rect;
        }

        static HuntingCaptureTarget Loop(HuntingCaptureInput input, HuntingRopeCapture capture)
        {
            var animal = Target(capture);
            var center = Screen(input,animal).center;
            float r = input.targetCamera.pixelHeight * .136f;
            Vector2 Point(int index)
            {
                float a = index * Mathf.PI / 12;
                return center + r * new Vector2(Mathf.Sin(a),Mathf.Cos(a));
            }
            Check(capture.tool == HuntingCaptureTool.Rope && capture.BeginGesture(Point(0)), "start rope loop");
            for (int i = 1; i < 24; i++) capture.MoveGesture(Point(i));
            Check(capture.EndGesture(Point(24)), "close rope around target");
            return animal.GetComponent<HuntingCaptureTarget>();
        }

        static IEnumerator FirstDay()
        {
            const string Guide = "Welcome/Continue", Next = "SessionPanel/Continue";
            var park = Find<ZooMapView>();
            Check(park, "park loaded");
            // Standalone batch editors have no focused game view.
            void Focus() => typeof(ZooMapView).GetMethod("OfflineFocus",Private).Invoke(park,new object[] { true });
            Focus();
            var herd = Field<ZooHerd>(park,"herd");
            var data = herd.Data;
            Check(data.NeedsFirstPurchase && data.Gold == ZooState.StartingGold,"fresh account");
            yield return Guide;
            yield return Guide;
            yield return Guide;
            yield return Guide;
            while (!Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Any(b => b.name == "LandGrassland" && b.IsInteractable())) yield return null;
            Press(Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(b => b.name == "LandGrassland"));
            yield return Guide;
            yield return "Product details/Confirm";
            while (data.Gold != 0) yield return null;
            Check(data.landOrders.Count == 1 && data.FirstHunt,"paid meadow");
            var readyToPlace = Time.unscaledTime + .35f;
            while (Time.unscaledTime < readyToPlace) yield return null;
            yield return "Product details/Confirm";
            yield return Guide;
            var accept = Field<Text>(park,"accept").transform.parent.GetComponent<Button>();
            Press(accept);
            var saved = Snapshot();
            Check(saved.FirstHunt && !saved.NeedsFirstPurchase && saved.meadowOpen && saved.edits.Count == 1 &&
                saved.landOrders.Count == 0 && saved.Gold == 0 && !saved.parkOpened,"meadow before hunt");
            yield return Guide;
            yield return Guide;
            yield return Guide;
            yield return Guide;
            var session = Find<HuntingSession>();
            var capture = Find<HuntingRopeCapture>();
            var input = Find<HuntingCaptureInput>();
            Check(session.IsFirstHunt && !session.CanStart && !session.ReturnToZoo(),"no return or automatic equipment");
            yield return "Departure/Loadout";
            yield return Guide;
            yield return "LoadoutSetup/Item0";
            yield return Next;
            yield return Next;
            yield return Guide;
            var clock = Find<HuntingDayNightCycle>();
            var minutes = clock.TotalMinutes;
            var remaining = session.RemainingSeconds;
            session.Advance(300f);
            Check(session.Phase == HuntingSessionPhase.Hunting && !session.EndHunt() && !session.ReturnToZoo() &&
                clock.TotalMinutes == minutes && session.RemainingSeconds == remaining,"clock and return locked");
            var first = Loop(input,capture);
            while (!Visible("Welcome","Continue")) yield return null;
            Check(capture.UsedCaptureCapacity == 0 && first.Agent.IsHidden &&
                first.Agent.RefugeKind == WildlifeRefugeKind.Cave &&
                Mathf.Approximately(first.Agent.HiddenSecondsRemaining,3f),"escape into cave");
            Debug.Log("ZL_TUTORIAL guide " + Visible("Welcome","Continue").transform.parent.Find("Title").GetComponent<Text>().text);
            // Start at confirmation. A slow first frame must count toward the three seconds.
            float waitingAt = Time.time;
            Press(Visible("Welcome","Continue"));
            while (first.Agent.IsHidden) yield return null;
            float elapsed = Time.time - waitingAt;
            Debug.Log($"ZL_TUTORIAL emerged at {elapsed:F3} s");
            Check(elapsed >= 2.97f && elapsed <= 3.04f + Time.deltaTime, "three seconds hidden");
            yield return Guide;
            Check(!first.Agent.IsHidden && first.Hp == 1,"one HP after cave");
            for (int i = 0; i < 2; i++)
            {
                if (i == 1)
                {
                    yield return Guide;
                    var settle = Time.unscaledTime + .65f;
                    while (Time.unscaledTime < settle) yield return null;
                }
                var target = Loop(input,capture);
                Check(target.IsReadyForCollection,"guaranteed catch");
                yield return "Tools/Hand";
                var p = Screen(input,target.Agent).center;
                input.BeginPointer(p);
                input.EndPointer(p);
                while (capture.UsedCaptureCapacity < i+1) yield return null;
                Debug.Log("ZL_TUTORIAL collected " + (i+1));
            }
            Check(session.Phase == HuntingSessionPhase.Finished && clock.TotalMinutes == minutes,"finished at two");
            yield return Next;
            while (!park.isActiveAndEnabled) yield return null;
            Focus();
            yield return Guide;
            Check(data.animals.Count == 2 && data.animals.All(a => a.pending) && data.Gold == ZooState.FirstHuntGold, "two arrivals");
            yield return "Journal body/Primary";
            yield return "Journal body/Primary";
            yield return Guide;
            Check(data.animals.All(a => a.Exhibited) && !data.parkOpened, "pair housed");
            Check(!Field<RectTransform>(park,"penTools").gameObject.activeInHierarchy, "care guide owns habitat controls");
            yield return "Journal body/Second";
            yield return Guide;
            Check(data.animals[0].petted && !data.animals[1].petted,"pet first only");
            yield return "Journal body/First";
            yield return Guide;
            saved = Snapshot();
            Check(saved.animals[0].affection == 1 && saved.animals[1].affection == 0 &&
                string.IsNullOrEmpty(saved.firstCareId) && !saved.FirstHunt && !saved.parkOpened &&
                Field<Text>(park,"launchPark").isActiveAndEnabled,"guide complete and manual opening ready");
            Debug.Log("ZL_TUTORIAL PASS | welcome, shop, plot, travel, rope, cave, two captures, housing, pet and feed");
            Check(!saved.shelterGuideSeen && !saved.IsPurchased(MapFacilityKind.Shelter), "shelter not granted");
            if (!SessionState.GetBool(WithShelter, false))
            {
                yield return "Welcome/Later";
                Check(Snapshot().shelterGuideSeen && !data.IsPurchased(MapFacilityKind.Shelter) &&
                    Field<Text>(park,"launchPark").isActiveAndEnabled, "defer shelter and proceed to opening");
                Check(!data.IsPurchased(MapFacilityKind.Transport), "no transport required after tutorial");
                Press(Field<Text>(park, "transport").transform.parent.GetComponent<Button>());
                yield return Next;
                var nextHunt = Find<HuntingSession>();
                Check(nextHunt && !nextHunt.IsFirstHunt && nextHunt.Phase == HuntingSessionPhase.Hunting,
                    "ordinary hunt without a shelter or transport");
                Debug.Log("ZL_SHELTER_LATER PASS | optional construction, guide dismissed, second hunt without buildings");
                yield break;
            }
            yield return Guide;
            yield return "Product details/Confirm";
            while (!data.IsPurchased(MapFacilityKind.Shelter)) yield return null;
            Check(data.shelterGuideSeen && !data.IsInstalled(MapFacilityKind.Shelter) &&
                data.Gold == ZooState.FirstHuntGold - ZooStore.BuildingPrice(MapFacilityKind.Shelter), "shelter order");
            readyToPlace = Time.unscaledTime + .35f;
            while (Time.unscaledTime < readyToPlace) yield return null;
            yield return "Product details/Confirm";
            while (!accept.isActiveAndEnabled || !accept.IsInteractable()) yield return null;
            Press(accept);
            saved = Snapshot();
            Check(saved.IsInstalled(MapFacilityKind.Shelter) && !saved.IsPurchased(MapFacilityKind.Transport) &&
                !saved.parkOpened && saved.shelterGuideSeen, "build shelter without depot");
            Debug.Log("ZL_SHELTER_BUILD PASS | first-day guide, purchase, construction and save");
            var shelterRoute = HuntingShelterChecks.AfterFirstDay(park);
            while (shelterRoute.MoveNext()) yield return shelterRoute.Current;
        }
    }
}
