using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit.Editor
{
    // Run in a dedicated batch editor without -quit. The preview folder redirects
    // both the park and the field archive, including the additive scene transition.
    [InitializeOnLoad]
    public static partial class ZooTutorialChecks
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

        static void Start(bool withShelter, bool withResume = false)
        {
            Check(Application.isBatchMode, "Requires an isolated batch editor");
            SessionState.SetBool(WithShelter, withShelter);
            SessionState.SetBool(WithResume, withResume);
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

        static void Only(Transform root, params Button[] allowed)
        {
            var active = root.GetComponentsInChildren<Button>().Where(b => b.isActiveAndEnabled && b.IsInteractable()).ToArray();
            Check(active.Length == allowed.Length && allowed.All(b => b && active.Contains(b)),
                root.name + " controls: " + string.Join(", ", active.Select(b => b.transform.parent.name + "/" + b.name)));
        }

        static void CheckCue(Button button)
        {
            Check(button && Object.FindObjectsByType<ZooSpotlight>(FindObjectsSortMode.None)
                .Any(cue => cue.Target == button.transform), "missing highlight on " + button);
            CheckTap(button, button.transform);
        }

        static void CheckDialogue()
        {
            var button = Visible("Welcome", "Continue");
            CheckCue(button);
            var target = (RectTransform)button.transform;
            var root = target.parent.parent;
            var cue = root.GetComponentInChildren<ZooSpotlight>();
            Check(cue && cue.raycastTarget && cue.transform.GetSiblingIndex() > target.parent.GetSiblingIndex() &&
                cue.rectTransform.anchorMin == Vector2.zero && cue.rectTransform.anchorMax == Vector2.one &&
                cue.IsRaycastLocationValid(new Vector2(1, 1), null) &&
                cue.IsRaycastLocationValid(RectTransformUtility.WorldToScreenPoint(null, root.Find("Welcome/Message").position), null) &&
                !cue.IsRaycastLocationValid(RectTransformUtility.WorldToScreenPoint(null, target.position), null),
                "one full-screen veil above the message, leaving the progress button clear");

            // A centered button can land a fraction of a pixel on alternating sides
            // during the card animation. Rebuild the mesh at both positions.
            Vector2 home = target.anchoredPosition;
            float? previous = null;
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    target.anchoredPosition = home + Vector2.right * (i % 2 == 0 ? .15f : -.15f);
                    cue.SetVerticesDirty();
                    Canvas.ForceUpdateCanvases();
                    var mesh = cue.canvasRenderer.GetMesh();
                    var colors = mesh.colors32;
                    var points = mesh.vertices;
                    float x = cue.rectTransform.InverseTransformPoint(target.position).x;
                    int tip = System.Array.FindIndex(colors, c => c.r == 255 && c.g == 254 && c.b == 240);
                    Check(tip >= 0 && colors.Any(c => c.a > 0 && c.a < 255), "visible hand and translucent veil");
                    float offset = points[tip].x - x;
                    Check(!previous.HasValue || Mathf.Abs(previous.Value - offset) < 1, "steady pointer across the center line");
                    previous = offset;
                }
            }
            finally
            {
                target.anchoredPosition = home;
                cue.SetVerticesDirty();
            }
        }

        static void CheckTap(Button button, Transform expected)
        {
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, button.transform.position)
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(expected),
                "tap on " + button.name + " at " + pointer.position + " should reach " + expected.name + ", hit " + hits.FirstOrDefault().gameObject);
        }

        static void CaptureOperations(string view)
        {
            if (!Environment.GetCommandLineArgs().Contains("-projectZOperationsShots")) return;
            string dir = Path.GetFullPath("Builds/References/ZooOperations");
            Directory.CreateDirectory(dir);
            // Batch editors have no Game view backbuffer. Draw the same HUD over the
            // park into a private target, then restore the live overlay before input.
            var park = Find<ZooMapView>();
            var camera = view == "HuntTracks" ? Find<HuntingCaptureInput>().targetCamera : Field<Camera>(park, "view");
            var ui = view switch
            {
                "HuntTracks" => Field<Canvas>(Find<HuntingCaptureHUD>(), "canvas"),
                "Care" => GameObject.Find("Shop canvas").GetComponent<Canvas>(),
                "Console" => Field<RectTransform>(park,"consoleRoot").GetComponent<Canvas>(),
                _ => Field<Canvas>(park, "canvas")
            };
            var previous = (camera.targetTexture, RenderTexture.active, ui.worldCamera, ui.planeDistance, ui.renderMode);
            var target = RenderTexture.GetTemporary(UnityEngine.Screen.width, UnityEngine.Screen.height, 24);
            var pixels = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = target;
                ui.renderMode = RenderMode.ScreenSpaceCamera;
                ui.worldCamera = camera;
                ui.planeDistance = Mathf.Max(1, camera.nearClipPlane + 1);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(dir,view + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                (camera.targetTexture, RenderTexture.active, ui.worldCamera, ui.planeDistance, ui.renderMode) = previous;
                Canvas.ForceUpdateCanvases();
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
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
                    if (path[0] == "Resume hunt")
                    {
                        CheckTap(button, button.transform);
                        CaptureOperations(Snapshot().FirstHunt ? "ResumeFirst" : "ResumeHunt");
                    }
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
            SessionState.EraseBool(WithResume);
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

        // The batch editor runs with its own temporary park. Simulate the guest
        // counter independently from player files and exercise the real detail UI.
        static IEnumerator SleepAndAlbum(ZooMapView park, ZooHerd herd)
        {
            var data = herd.Data;
            var animal = data.animals.First(a=>a.Exhibited);
            var guests = Field<ZooVisitors>(park,"guests");
            var counts = Field<System.Collections.Generic.Dictionary<string,int>>(guests,"photos");
            counts[animal.id] = 35;
            var select = typeof(ZooMapView).GetMethod("SelectAnimal",Private);
            var refresh = typeof(ZooMapView).GetMethod("UpdateLifeUI",Private);
            Check(data.AnimalsAsleep, "night fixture");
            select.Invoke(park,new object[]{ animal });
            var actor = Field<ZooResident>(park,"resident");
            float ready = Time.unscaledTime + .65f;
            while (Time.unscaledTime < ready) yield return null;
            Vector3 pos = actor.transform.position;
            float yaw = animal.yaw;
            for (int i=0; i<3; ++i)
            {
                select.Invoke(park,new object[]{animal});
                actor.GreetOwner(Vector3.forward,true);
                actor.React(true);
                yield return null;
                Check(actor.Current==ZooResident.Activity.Sleep && actor.transform.position==pos && yaw==animal.yaw &&
                    !Field<RectTransform>(park,"reaction").gameObject.activeSelf,"selection leaves sleeping animal at rest");
            }
            Check(!Visible("Journal body","Feed animal") && !Visible("Journal body","Pet animal") &&
                Visible("Care journal","Keeper feed") && Field<Text>(park,"hint").text.Contains("35"),
                "no direct care, guest counter remains visible");
            CaptureOperations("Sleeping");
            yield return "Journal body/First";
            yield return null;
            Check(!Visible("Time together","Snack") && !Visible("Time together","Ball") &&
                Visible("Time together","Snapshot") && Visible("Time together","Album") &&
                Field<Text>(park,"albumButton").text.Contains("0"),"sleep still allows photos and browsing");
            CaptureOperations("SleepingActions");
            yield return "Time together/Album";
            yield return null;
            Check(Visible("Photo album","Take first photo") && guests.Photos(animal)==35,
                "guest count does not create a player photograph");
            CaptureOperations("EmptyAlbum");
            yield return "Photo album/Close album";
            yield return null;
            // Check the same panel across the wake-up boundary in a single
            // frame, without advancing ferry traffic or starting a new day.
            double night = data.visits.playSeconds;
            data.visits.playSeconds = 23*60*ZooVisits.SecondsPerMinute;
            actor.Advance(.01f);
            refresh.Invoke(park,null);
            Check(!data.AnimalsAsleep && actor.Current!=ZooResident.Activity.Sleep &&
                Visible("Time together","Snack") && Visible("Time together","Ball"),"08:00 restores interactions");
            data.visits.playSeconds = night;
            actor.Advance(.01f);
            refresh.Invoke(park,null);
            Check(actor.Current==ZooResident.Activity.Sleep && !Visible("Time together","Snack") &&
                !Visible("Time together","Ball"),"sleep locks an open panel again");
            yield return "Time together/Close";
            yield return "Journal body/Close";
            Debug.Log("ZL_SLEEP_ALBUM PASS | sleeping selection, position, reaction, care, 08:00 wake-up, 35 guest photos and empty player album");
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
            var safe = Field<RectTransform>(park, "safe");
            bool withShelter = SessionState.GetBool(WithShelter, false);
            bool withResume = SessionState.GetBool(WithResume, false);
            // Exercise the uninterrupted route in one run and saved checkpoints in the other.
            IEnumerable ReloadPark()
            {
                var load = SceneManager.LoadSceneAsync(ZooMainChecks.ScenePath);
                while (!load.isDone) yield return null;
                yield return null;
                park = Find<ZooMapView>();
                Focus();
                herd = Field<ZooHerd>(park,"herd");
                data = herd.Data;
                safe = Field<RectTransform>(park,"safe");
                Check(!herd.Store.Recovered, "resumed from the latest save");
            }
            Button Control(string field) => Field<Text>(park, field).transform.parent.GetComponent<Button>();
            void Attempt(object owner, string method) => owner.GetType().GetMethod(method, Private).Invoke(owner, null);
            Check(data.NeedsFirstPurchase && data.Gold == ZooState.StartingGold,"fresh account");
            CheckTap(Control("stepAction"), Field<RectTransform>(park, "parkGuide"));
            Attempt(park, "Depart");
            Check(!Field<bool>(park,"switchingScene") && Field<RectTransform>(park,"parkGuide"), "no departure during welcome");
            CheckDialogue();
            yield return Guide;
            CheckDialogue();
            Check(Visible("Welcome","Continue").GetComponent<ZooPlate>().flat,"guide has no grey edge shadow");
            CaptureOperations("Guide");
            Debug.Log("ZL_GUIDE PASS | full screen veil, clear CTA and stable hand on two consecutive cards");
            yield return Guide;
            yield return Guide;
            while (!Visible("Welcome", "Continue")) yield return null;
            if (!withShelter)
            {
                foreach (var step in ReloadPark()) yield return step;
                while (!Visible("Welcome", "Continue")) yield return null;
                Check(data.welcomed && data.NeedsFirstPurchase && data.Gold == ZooState.StartingGold, "resume at shop");
            }
            var market = Field<object>(park, "market");
            Attempt(market, "Back");
            Check(Visible("Welcome","Continue"), "back cannot skip habitat introduction");
            yield return Guide;
            while (!Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Any(b => b.name == "LandGrassland" && b.IsInteractable())) yield return null;
            var meadowTile = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(b => b.name == "LandGrassland");
            Only(Field<RectTransform>(market,"root"), meadowTile);
            CheckCue(meadowTile);
            Press(meadowTile);
            Attempt(market, "Back");
            Check(Visible("Welcome","Continue"), "back cannot skip grassland explanation");
            yield return Guide;
            var buy = Visible("Product details","Confirm");
            var dialog = Field<RectTransform>(market, "dialog");
            Attempt(market, "Back");
            Check(!dialog.GetComponent<Button>() && dialog.GetComponent<Image>().raycastTarget, "first order blocks background taps");
            Only(dialog, buy);
            CheckTap(buy, buy.transform);
            yield return "Product details/Confirm";
            while (data.Gold != 0) yield return null;
            Check(data.landOrders.Count == 1 && data.FirstHunt,"paid meadow");
            Attempt(market, "Back");
            Only(dialog, buy);
            if (withShelter)
            {
                var ready = Time.unscaledTime + .35f;
                while (Time.unscaledTime < ready) yield return null;
                yield return "Product details/Confirm";
            }
            else
            {
                foreach (var step in ReloadPark()) yield return step;
                Check(data.Gold == 0 && data.landOrders.Count == 1, "paid order resumes without a second purchase");
            }
            while (Field<object>(park, "market") != null) yield return null;
            Check(!Field<bool>(park, "editing") && !data.meadowOpen, "close leaves order in storage");
            yield return "First steps/Start journey";
            yield return "First habitat/Choose meadow";
            while (!Field<RectTransform>(park,"parkGuide")) yield return null;
            var accept = Control("accept");
            Attempt(park, "ApplyMove");
            Check(!data.meadowOpen && data.landOrders.Count == 1, "cannot place through guide");
            yield return Guide;
            Attempt(park, "CancelMove");
            var turnPlot = Control("rotate");
            Only(safe, accept, turnPlot);
            CheckTap(turnPlot, turnPlot.transform);
            for (int i = 0; i < 6; ++i)
            {
                Press(turnPlot);
                Check(Field<ZooPlacement.Plan>(park, "proposal").turns == (i + 1) % 6, "plot turns in 60 degree steps");
            }
            CheckCue(accept);
            Press(accept);
            var job = Snapshot();
            Check(job.work.kind == ZooWorkKind.Habitat && job.work.tutorial && job.RushPrice(job.work.start) == 0,
                "first habitat is a free guided build");
            float framed = Time.unscaledTime + .6f;
            while (Time.unscaledTime < framed) yield return null;
            CaptureOperations("Construction");
            yield return "Work order/Finish construction";
            var saved = Snapshot();
            Check(!saved.HasWork && saved.diamonds == job.diamonds,"meadow became available without premium currency");
            Check(saved.FirstHunt && !saved.NeedsFirstPurchase && saved.meadowOpen && saved.edits.Count == 1 &&
                saved.landOrders.Count == 0 && saved.Gold == 0 && !saved.parkOpened,"meadow before hunt");
            yield return Guide;
            var explanation = Visible("Welcome","Continue").transform.parent.Find("Message").GetComponent<Text>();
            Check(explanation.supportRichText && explanation.text.Contains("<b>") && explanation.text.Contains("\n"),
                "separate, emphasized ways to find an animal");
            yield return Guide;
            yield return Guide;
            while (!Find<HuntLoadingScene>()) yield return null;
            var loading = Find<HuntLoadingScene>();
            Check(loading.Progress >= 0 && loading.Progress <= 1 &&
                loading.GetComponentInChildren<RawImage>().texture == Resources.Load<Texture2D>("ZooHuntLoading"),
                "selected loading illustration and progress");
            while (SceneManager.GetSceneByPath(HuntLoadingScene.Path).isLoaded) yield return null;
            yield return Guide;
            var session = Find<HuntingSession>();
            var capture = Find<HuntingRopeCapture>();
            var input = Find<HuntingCaptureInput>();
            Check(session.IsFirstHunt && !session.CanStart && !session.ReturnToZoo(),"no return or automatic equipment");
            Check(!GameObject.Find("Departure/BackToZoo"), "first departure hides the zoo button");
            yield return "Departure/Loadout";
            yield return Guide;
            var rope = Visible("LoadoutSetup","Item0");
            Only(rope.transform.parent, rope);
            CheckCue(rope);
            Press(rope);
            Check(!session.CanStart && !GameObject.Find("LoadoutSetup/Item2") &&
                Snapshot().hunting.Count(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat) == 5,
                "only two owned starter items, five bait portions and mandatory bait slot");
            while (!Visible("LoadoutSetup","Item1")) yield return null;
            var baitButton = Visible("LoadoutSetup","Item1");
            Only(baitButton.transform.parent, baitButton);
            CheckCue(baitButton);
            Press(baitButton);
            Check(session.CanStart && capture.EquippedItemCount == 2, "manually equipped rope and bait");
            while (!Visible("SessionPanel","Continue")) yield return null;
            var done = Visible("SessionPanel","Continue");
            Only(done.transform.parent, done);
            CheckCue(done);
            Press(done);
            done.onClick.Invoke();
            Check(session.Phase == HuntingSessionPhase.Preparing, "double click cannot skip start");
            yield return null;
            Check(!Visible("Departure","Loadout"), "cannot reopen gear after confirmation");
            yield return Next;
            yield return Guide;
            var clock = Find<HuntingDayNightCycle>();
            var minutes = clock.TotalMinutes;
            var remaining = session.RemainingSeconds;
            session.Advance(300f);
            Check(session.Phase == HuntingSessionPhase.Hunting && !session.EndHunt() && !session.ReturnToZoo() &&
                clock.TotalMinutes == minutes && session.RemainingSeconds == remaining && !GameObject.Find("SafeArea/Return"),
                "clock locked and no early return button");
            var practice = Find<HuntingWildlifeSpawner>().Spawned;
            Check(practice.Select(a => a.GetComponent<HuntingCaptureTarget>().NativeSpeciesId).SequenceEqual(new[] { 8, 13 }),
                "first hunt starts with the rabbit and the zebra only");
            Check(practice.Count == 2 && practice.All(a => a.GetComponent<HuntingCaptureTarget>().Rarity == ZooRarity.Common &&
                a.GetComponent<HuntingCaptureTarget>().Hp == 10 &&
                a.GetComponent<HuntingCaptureTarget>().maxHp == 10), "both tutorial animals spawn at 10/10");
            var first = Target(capture).GetComponent<HuntingCaptureTarget>();
            Check(first.NativeSpeciesId == 8, "the rabbit returns without bait");
            while (!first.Agent.IsHidden) yield return null;
            Check(capture.UsedCaptureCapacity == 0 && first.Agent.IsHidden &&
                first.Agent.RefugeKind == WildlifeRefugeKind.Cave &&
                first.Agent.HiddenSecondsRemaining > 0 && first.Agent.HiddenSecondsRemaining <= 3f,
                "automatic escape into cave");
            float expectedWait = first.Agent.HiddenSecondsRemaining;
            float waitingAt = Time.time;
            while (first.Agent.IsHidden) yield return null;
            float elapsed = Time.time - waitingAt;
            Debug.Log($"ZL_TUTORIAL emerged at {elapsed:F3} s");
            Check(elapsed >= expectedWait - .05f && elapsed <= expectedWait + .05f + Time.deltaTime,
                "first animal returns on its own after three seconds");
            yield return Guide;
            Check(!first.Agent.IsHidden && first.Hp == 10 && first.maxHp == 10,"ten HP after cave");
            for (int i = 0; i < 2; i++)
            {
                if (i == 1)
                {
                    yield return Guide; // Second escape.
                    var second = Target(capture);
                    Check(second.GetComponent<HuntingCaptureTarget>().NativeSpeciesId == 13, "lure the zebra with bait");
                    while (!second.IsHidden) yield return null;
                    yield return Guide; // Place bait.
                    var wait = Time.time + 3.2f;
                    while (Time.time < wait) yield return null;
                    Check(second.IsHidden && second.RefugeKind == WildlifeRefugeKind.Cave,
                        "second animal stays hidden without food");
                    CheckCue(Visible("Tools","Bait"));
                    yield return "Tools/Bait";
                    var lesson = typeof(HuntingRopeCapture).GetProperty("Tutorial", Private).GetValue(capture);
                    var point = (Vector2)lesson.GetType().GetProperty("BaitScreen", Private).GetValue(lesson);
                    input.BeginPointer(point);
                    input.EndPointer(point);
                    Check(capture.LastPlacement == HuntingFieldPlacementResult.Placed &&
                        Snapshot().hunting.Count(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat) == 4,
                        "one paid bait placed on the marked path");
                    HuntingLoadoutValidation.CheckOpeningBait(Snapshot().hunting);
                    yield return Guide; // Animal has emerged and reached the food.
                    Check(!second.IsHidden && (bool)typeof(HuntingWildlifeAgent)
                        .GetProperty("IsNativeEating", Private).GetValue(second), "second animal eating before capture");
                    var settle = Time.unscaledTime + .65f;
                    while (Time.unscaledTime < settle) yield return null;
                }
                var target = Loop(input,capture);
                Check(target.IsBound && target.Hp == 10 && !target.IsReadyForCollection,
                    "loop only marks the animal at ten HP");
                if (i == 0) yield return Guide; // The second animal repeats the gesture without a modal.
                var watch = Time.unscaledTime + .8f;
                while (Time.unscaledTime < watch) yield return null;
                capture.SelectTool(HuntingCaptureTool.Hand);
                Check(capture.tool == HuntingCaptureTool.Rope && !Visible("Tools", "Hand"), "hand blocked before pull");
                var center = Screen(input,target.Agent).center;
                float height = input.targetCamera.pixelHeight;
                input.BeginPointer(center);
                Check(capture.IsPulling && !input.EndPointer(center) && target.IsBound && target.Hp == 10, "tap keeps rope on");
                input.BeginPointer(center);
                input.MovePointer(center + Vector2.right * (height * .01f));
                Check(!input.EndPointer(center + Vector2.right * (height * .01f)) && !target.IsReadyForCollection, "short drag");
                var end = center + Vector2.right * (height * .2f);
                input.BeginPointer(center);
                input.MovePointer(end);
                input.CancelPointer();
                Check(target.IsBound && target.Hp == 10 && !capture.IsPulling, "cancel keeps rope and HP");
                input.BeginPointer(center);
                input.MovePointer(end);
                capture.TickRope(.33f);
                capture.SelectTool(HuntingCaptureTool.Rope);
                Check(capture.IsApplyingPull && target.Hp == 6 && !input.EndPointer(end) && target.IsBound,
                    "partial pull keeps rope and remaining HP");
                input.BeginPointer(center);
                input.MovePointer(end);
                var timeout = Time.unscaledTime + 4;
                while (target.Hp > 0 && Time.unscaledTime < timeout) yield return null;
                Check(target.Hp == 0 && !target.IsReadyForCollection, "full pull, waiting for release");
                Check(input.EndPointer(end) && target.IsReadyForCollection && !target.IsBound && target.Hp == 0 &&
                    capture.UsedCaptureCapacity == i, "taut release unlocks hand without auto-collection");
                while (!Visible("Tools","Hand")) yield return null;
                var hand = Visible("Tools","Hand");
                Check(capture.tool == HuntingCaptureTool.Rope, "hand not yet selected");
                CheckCue(hand);
                yield return "Tools/Hand";
                Check(capture.tool == HuntingCaptureTool.Hand, "manual hand selection");
                var p = Screen(input,target.Agent).center;
                input.BeginPointer(p);
                input.EndPointer(p);
                while (capture.UsedCaptureCapacity < i+1) yield return null;
                Debug.Log("ZL_TUTORIAL collected " + (i+1));
                if (withResume && i == 0)
                {
                    foreach (var step in ResumeSavedHunt(session, ReloadPark())) yield return step;
                    session = Find<HuntingSession>();
                    capture = Find<HuntingRopeCapture>();
                    input = Find<HuntingCaptureInput>();
                    clock = Find<HuntingDayNightCycle>();
                    Check(session.IsFirstHunt && !session.EndHunt() && !session.ReturnToZoo() &&
                        Target(capture).GetComponent<HuntingCaptureTarget>().NativeSpeciesId == 13 &&
                        clock.TotalMinutes == minutes && session.RemainingSeconds == remaining,
                        "resumed guide requires the zebra and still freezes time");
                    Debug.Log("ZL_FIRST_CATCH_RESUME PASS | saved rabbit, reloaded park, resumed zebra lesson");
                }
            }
            Check(session.Phase == HuntingSessionPhase.Finished && clock.TotalMinutes == minutes,"finished at two");
            yield return Next;
            while (!park.isActiveAndEnabled) yield return null;
            Focus();
            while (!Visible("First name", "Done")) yield return null;
            Check(data.animals.Count == 2 && data.animals.All(a => a.pending && a.rarity == ZooRarity.Common) &&
                data.Gold == 0 && data.diamonds == 0, "two common arrivals, no first-hunt gold");
            int chosen = data.animals.FindIndex(a => a.prefabKey == "Rabbit");
            Check(chosen >= 0 && data.animals[1 - chosen].prefabKey == "Zebra" &&
                data.firstCareId == data.animals[chosen].id, "only the rabbit can become the first resident");
            string rabbitId = data.animals[chosen].id, zebraId = data.animals[1 - chosen].id;
            int price = herd.Store.AdoptionGold(data.animals[1 - chosen]);
            Check(price > 0 && data.animals.All(a => herd.Store.Adopt(herd.Store.Offer(a), true) == ZooAdoptionResult.Locked),
                "both animals stay until rabbit placement");
            var nickname = GameObject.Find("First name/Nickname").GetComponent<InputField>();
            nickname.text = "";
            Check(!Visible("First name","Done"), "reject blank first name");
            nickname.text = "Sunny";
            yield return "First name/Done";
            if (!withShelter)
                foreach (var step in ReloadPark()) yield return step;
            Check(data.animals[chosen].name == "Sunny" && data.animals[chosen].affection == 5 &&
                !data.animals[1 - chosen].namedByPlayer && data.diamonds == 0, "only the rabbit is named, free of charge");
            yield return "First placement/Place";
            Attempt(park, "Primary");
            Check(data.animals.All(a => a.pending), "no placement through the guide");
            yield return Guide;
            var place = Control("primary");
            var suggest = Control("firstAction");
            Attempt(park, "CancelAnimalPlacement");
            Attempt(park, "OpenMarket");
            Only(safe, suggest, place);
            Press(suggest);
            Press(place);
            place.onClick.Invoke();
            Check(data.animals.Count(a => a.pending) == 1 && data.animals[chosen].Exhibited, "one animal per confirmation");
            if (!withShelter)
                foreach (var step in ReloadPark()) yield return step;
            Attempt(park, "StartOpeningShow");
            Check(!data.parkOpened && data.animals[1 - chosen].pending && data.departures.Count == 0 && data.Gold == 0,
                "the zebra waits for explicit confirmation even after a reload");
            // Unity registers the new canvas controls at the next frame boundary.
            yield return null;
            var adopt = Visible("First adoption", "Adopt");
            Check(adopt && adopt.GetComponentInChildren<Text>().text.Contains(price.ToString("N0")), "show zebra adoption price");
            CheckCue(adopt);
            Press(adopt);
            adopt.onClick.Invoke();
            Check(data.animals.Count == 1 && data.animals[0].id == rabbitId && data.animals[0].Exhibited &&
                data.departures.Single().animalId == zebraId && data.departures.Single().reason == ZooExitReason.Adopted &&
                data.Gold == price && !data.parkOpened, "one paid zebra transfer, only the rabbit stays");
            if (!withShelter)
                foreach (var step in ReloadPark()) yield return step;
            Check(data.firstCareId == data.animals.Single().id && !data.parkOpened,
                "resume the correct resident, no early opening");
            yield return Guide;
            Attempt(park, "CloseJournal");
            Attempt(park, "Primary");
            Attempt(park, "Second");
            var feed = Control("firstAction");
            Only(safe, feed);
            var sexIcon = Field<Text>(park, "title").GetComponentInChildren<ZooGlyph>();
            Check(sexIcon && sexIcon.isActiveAndEnabled && !sexIcon.raycastTarget &&
                sexIcon.icon == (data.animals.Single().Female ? ZooIcon.Female : ZooIcon.Male) &&
                sexIcon.rectTransform.anchoredPosition.x + sexIcon.rectTransform.rect.width * .5f <= 0,
                "first care shows the correct sex icon");
            Check(!Field<RectTransform>(park,"penTools").gameObject.activeInHierarchy, "care guide owns habitat controls");
            yield return null;
            CheckCue(feed);
            yield return "Journal body/First";
            Attempt(park, "Second");
            Check(data.animals.Single().fed && !data.animals.Single().petted &&
                data.firstCareId == data.animals.Single().id, "pet waits for its explanation");
            if (!withShelter)
                foreach (var step in ReloadPark()) yield return step;
            yield return Guide;
            Attempt(park, "CloseJournal");
            var pet = Control("secondAction");
            Only(safe, pet);
            yield return null;
            CheckCue(pet);
            yield return "Journal body/Second";
            Check(data.animals.Single().affection == 6 && data.animals.Single().CareRemaining(herd.Store.Now) > 0,
                "feed and pet the rabbit exactly once");
            yield return Guide;
            saved = Snapshot();
            Check(saved.animals.Count == 1 && saved.animals[0].id == rabbitId && saved.animals[0].Exhibited &&
                saved.animals[0].affection == 6 && saved.departures.Single().animalId == zebraId &&
                saved.Gold == price && string.IsNullOrEmpty(saved.firstCareId) && string.IsNullOrEmpty(saved.firstPairHuntId) &&
                !saved.FirstHunt && !saved.parkOpened && !saved.shelterGuideSeen && !saved.IsPurchased(MapFacilityKind.Shelter),
                "rabbit care and one adoption payout before opening");
            Debug.Log("ZL_TUTORIAL PASS | rabbit and zebra, rabbit placed, zebra adopted, rabbit fed and petted");
            if (!withShelter)
            {
                foreach (var step in ReloadPark()) yield return step;
                Check(data.animals.Single().id == rabbitId && data.departures.Single().animalId == zebraId &&
                    data.Gold == price, "archive replay cannot grant another zebra or payout");
                Debug.Log("ZL_TUTORIAL_RESUME PASS | shop, order, rabbit name, placement, zebra transfer, care and opening");
            }
            yield return null;
            var launch = Control("launchPark");
            CheckCue(launch);
            var layer = Find<ZooSpotlight>();
            CheckTap(Control("transport"),layer.transform);
            Attempt(park,"Depart");
            Check(!Field<bool>(park,"switchingScene"), "hunt blocked until zoo opens");
            Press(launch);
            Check(data.parkOpened && !data.shelterGuideSeen, "manual opening before shelter");
            Debug.Log("ZL_TUTORIAL_GUARDS PASS | modal taps, back, only required steps, highlights and opening");
            while (!Field<RectTransform>(park,"ticketBubble")) yield return null;
            var bill = Field<RectTransform>(park,"ticketBubble");
            Check(bill.GetComponentsInChildren<Text>().Any(t => t.text.Contains("2")) &&
                bill.GetComponentsInChildren<Text>().Any(t => t.text.Contains(" G")) &&
                data.Gold > price, "first ticket receipt is additional to the adoption payout");
            yield return "Safe frame/Skip tour";
            Debug.Log("ZL_FIRST_TICKET PASS | admission amount, party size and first visitors");
            yield return null;
            Check(data.visits.ops.sailings == 1 && data.visits.ops.transport == 0 &&
                data.visits.ops.fees.tickets == data.visits.ticketRevenue * ZooOperatingRules.Current.ticketFeePercent / 100,
                "free first voyage and ticket commission");
            var feedback = Visible("Zoo life", "Guest satisfaction");
            CheckTap(feedback, feedback.transform);
            Press(feedback);
            yield return null;
            CaptureOperations("GuestFeedback");
            yield return null;
            Check(Visible("Guest feedback","Buy litter bin") &&
                Field<Text>(park,"accountsText").text.Contains("매점 관리비"), "live operations panel");
            Press(Visible("Guest feedback","Close feedback"));
            yield return null;
            Attempt(park,"OpenRecords");
            yield return null;
            var rabbit = Visible("Species rows","Species 1");
            Check(rabbit && rabbit.transform.parent.childCount == 45 && Visible("Species rows","Species 2"),"species list");
            CheckTap(rabbit,rabbit.transform);
            CaptureOperations("Species");
            Press(rabbit);
            yield return null;
            Press(Visible("Species detail","Close details"));
            yield return null;
            Press(Visible("Species catalogue","Grade filter 5"));
            yield return null;
            CaptureOperations("Legendary");
            Press(Visible("Species catalogue","Close guide"));
            yield return null;
            Debug.Log("ZL_FIELD_GUIDE PASS | 45 species, card tap, details and exit");
            if (withShelter)
            {
                var harbor = Field<ZooVisitors>(park,"guests").Harbor;
                park.ShowHarbor();
                yield return null;
                for (int i=1; i<=3; i++)
                {
                    harbor.SetLevel(i);
                    Check(harbor.transform.Find("Breakwater " + i).gameObject.activeInHierarchy &&
                        (i==3 || !harbor.transform.Find("Breakwater " + (i+1)).gameObject.activeInHierarchy), "port tier " + i);
                    var ramp = harbor.transform.Find("Gangway");
                    Check(ramp && Mathf.Abs(ramp.localPosition.z + 51.65f) < .01f, "gangway fixed end");
                    if(harbor.Docked) Check(Vector3.Distance(ramp.TransformPoint(Vector3.back),harbor.Landing) < .01f, "ship gangway joint");
                    if(i != 2) CaptureOperations("Harbor"+i);
                }
                harbor.SetLevel(data.visits.port);
                Debug.Log("ZL_MARINA PASS | three breakwater stages and passenger gangway");
                double start = data.visits.playSeconds;
                var beforeBoat = (data.settledAt, data.onlineThrough, data.savedWallTime);
                int priorChance = ZooOperatingRules.Current.traderChance;
                try
                {
                    ZooOperatingRules.Current.traderChance = 100;
                    data.visits.playSeconds = 23 * 60 * ZooVisits.SecondsPerMinute;
                    Check(herd.Store.RollTradingBoat(), "day two transport");
                }
                finally
                {
                    data.visits.playSeconds = start;
                    // The forced offer publishes a save. Undo the simulated clock
                    // jump together with the temporary change to the calendar.
                    (data.settledAt, data.onlineThrough, data.savedWallTime) = beforeBoat;
                    ZooOperatingRules.Current.traderChance = priorChance;
                }
                yield return null;
                yield return null;
                Check(Field<Transform>(park,"merchantBoat") && herd.Store.TraderAnimal != null &&
                    herd.Store.TraderAnimal.rarity > ZooRarity.Common, "animal transport on water");
                float moored = Time.unscaledTime + 2.5f;
                while (Time.unscaledTime < moored) yield return null;
                if (herd.TraderDestination(herd.Store.TraderAnimal) == null)
                    Check(Field<bool>(park,"needsShelter") && !herd.Store.OfferHeld, "build before payment");
                CaptureOperations("Transport");
                yield return null;
                var decline = Visible("Animal transport offer", "Decline animal");
                CheckTap(decline, decline.transform);
                Press(decline);
                yield return null;
                Check(herd.Store.TraderAnimal == null && data.animals.Count == 1, "decline leaves park intact");
            }
            else
            {
                Attempt(park,"CreateConsole");
                var inputField = Field<InputField>(park,"consoleCommand");
                inputField.text = "status";
                Attempt(park,"ExecuteConsole");
                Check(Field<Text>(park,"consoleResponse").text.Contains("일차"),"development console status");
                Field<RectTransform>(park,"consoleBox").localScale = Vector3.one*Mathf.Min(1,
                    (Field<RectTransform>(park,"consoleRoot").rect.width-36)/908,
                    (Field<RectTransform>(park,"consoleRoot").rect.height-36)/478);
                CaptureOperations("Console");
                inputField.text = "boat";
                Attempt(park,"ExecuteConsole");
                Check(herd.Store.TraderAnimal != null && herd.Store.TraderAnimal.rarity > ZooRarity.Common &&
                    !Field<RectTransform>(park,"consoleRoot").gameObject.activeSelf,"command forces a premium animal boat");
                yield return null;
                yield return null;
                var untilDock = Time.unscaledTime + 2.5f;
                while (Time.unscaledTime < untilDock) yield return null;
                var arrival = Field<ZooAnimalCarrier>(park, "carrier");
                Check(arrival != null && arrival.Docked && arrival.Hero && arrival.Animal &&
                    arrival.Root.localPosition.x > 0, "hero docks with the offered animal to the right");
                CaptureOperations("Transport");
                CheckTap(Visible("Animal transport offer", "Decline animal"), Visible("Animal transport offer", "Decline animal").transform);
                Press(Visible("Animal transport offer", "Decline animal"));
                yield return null;
                Check(herd.Store.TraderAnimal == null,"test boat dismiss");
                Debug.Log("ZL_CONSOLE_BOAT PASS | console input, status, animal carrier and decline");
            }
            Debug.Log("ZL_OPERATIONS_UI PASS | first sailing, ticket charges, ratings and expenses");
            var hours = Field<RectTransform>(park, "clockPanel");
            var refreshTrade = typeof(ZooMapView).GetMethod("RefreshTradeUI", Private);
            var liveTime = data.visits.playSeconds;
            void CheckClock(int elapsedMinutes, string expected, string countdown, bool open)
            {
                data.visits.playSeconds = elapsedMinutes * ZooVisits.SecondsPerMinute;
                refreshTrade.Invoke(park, new object[] { true });
                Check(hours.gameObject.activeInHierarchy && data.visits.OpenNow == open &&
                    Field<Text>(park, "parkClock").text == expected &&
                    Field<Text>(park, "timeToChange").text.EndsWith("\n" + countdown),
                    "park time and countdown at " + expected);
            }
            try
            {
                CheckClock(0, "09:00", "11:00", true);
                CheckClock(659, "19:59", "00:01", true);
                CheckClock(660, "20:00", "13:00", false);
                CheckClock(900, "00:00", "09:00", false);
                CheckClock(1439, "08:59", "00:01", false);
            }
            finally
            {
                data.visits.playSeconds = liveTime;
                refreshTrade.Invoke(park, new object[] { true });
            }
            Debug.Log("ZL_PARK_HOURS PASS | 09:00–20:00 and countdown across midnight");
            double beforeFocusLoss = data.visits.playSeconds;
            typeof(ZooMapView).GetMethod("OfflineFocus", Private).Invoke(park,new object[]{false});
            typeof(ZooMapView).GetMethod("OfflinePause", Private).Invoke(park,new object[]{true});
            yield return null;
            yield return null;
            Check(data.visits.playSeconds > beforeFocusLoss && !herd.Store.AwayPending,
                "visitor clock must keep advancing while the running app is unfocused");
            typeof(ZooMapView).GetMethod("OfflinePause", Private).Invoke(park,new object[]{false});
            Focus();
            yield return null;
            Check(!herd.Store.AwayPending && !Field<RectTransform>(park,"awayShade"), "no away report on focus");
            Debug.Log("ZL_LIVE_SESSION PASS | no offline boundary on focus loss, pause or resume");

            // Exercise the real overlay without advancing the tutorial's clock or wallet.
            var sample = new ZooAwayReceipt { seconds = 3600, visitors = 12, tickets = 12120, feed = 100,
                shops = 280, shelterBilled = 300, shelterPaid = 300, shelterPayment = 100, portions = 6,
                cared = 2, wages = 400, stressed = 1, transport = 200, commission = 1217, kioskRent = 50,
                balance = 11125 };
            var receiptField = typeof(ZooMapView).GetField("awayReceipt", Private);
            receiptField.SetValue(park, sample);
            yield return null;
            yield return null;
            var report = Field<RectTransform>(park, "awayBox");
            foreach (string section in new[] { "Sales", "Animals", "Staff", "Fees" })
                Check(report.Find(section).GetComponentsInChildren<Text>().Count(t => !string.IsNullOrEmpty(t.text)) == 10,
                    "all offline ledger rows and totals shown for " + section);
            Check(report.GetComponentsInChildren<Text>().Any(t => t.text.Contains(sample.Total.ToString("N0"))),
                "net change includes all four settlement categories");
            CaptureOperations("OfflineLedger");
            yield return "Offline earnings/Close offline";
            Check(!Field<RectTransform>(park, "awayShade") && Field<ZooAwayReceipt>(park, "awayReceipt").seconds == 0,
                "acknowledged receipt does not return");
            Debug.Log("ZL_LEDGER_UI PASS | four sections, sixteen rows, net change and acknowledgement");

            typeof(ZooMapView).GetMethod("SelectAnimal", Private).Invoke(park, new object[] { data.animals[0] });
            var meal = GameObject.Find("Journal body/Feed animal").GetComponent<Button>();
            var resident = data.animals[0];
            long gameNow = herd.Store.Now;
            bool readyForFood = resident.CareRemaining(gameNow) == 0 && resident.CanEat(gameNow);
            Check(meal && meal.IsInteractable() == readyForFood && Visible("Journal body","First"),
                "meal follows game-time cooldown and hunger independently of bonding");
            float settled = Time.unscaledTime + .6f;
            while (Time.unscaledTime < settled) yield return null;
            var feedButton = Visible("Care journal", "Keeper feed");
            CaptureOperations("Resident");
            CheckTap(feedButton,feedButton.transform);
            // Keep this time jump local to the test account. The regular visitor tick
            // records the position, and the same world-space picker performs the cleanup.
            var animalAtPen = data.animals[0];
            animalAtPen.needs.nextPile = data.visits.playSeconds;
            for (int frameTick=0; frameTick<6; ++frameTick) Field<ZooVisitors>(park,"guests").Tick(.2f);
            Attempt(park,"TickAnimalNeeds");
            var pile = GameObject.Find("Habitat droppings/Dropping");
            Check(animalAtPen.HasDung && pile && pile.GetComponent<MeshFilter>().sharedMesh.vertexCount > 100, "physical dropping model");
            var pilePos = pile.transform.position;
            yield return null;
            Check(pile && Vector3.Distance(pile.transform.position,pilePos)<.001f,"dropping holds its ground");
            long cleanup = data.Gold;
            Vector2 tapPoint = Field<Camera>(park,"view").WorldToScreenPoint(pilePos + Vector3.up*.18f);
            var hit = typeof(ZooMapView).GetMethod("TryCleanDropping",Private);
            Check((bool)hit.Invoke(park,new object[]{tapPoint}) && !animalAtPen.HasDung &&
                !pile.activeSelf && data.Gold == cleanup + 10 && !(bool)hit.Invoke(park,new object[]{tapPoint}),"one tap and one reward");
            Debug.Log("ZL_DROPPING_UI PASS | mesh at recorded position, tap cleanup, single reward");
            var grassFeed = ZooKeeperFeed.For(HabitatEnvironment.Grassland, 1);
            int supplyBefore = data.FeedCount(grassFeed);
            long supplyBalance = data.Gold;
            Press(feedButton);
            Check(data.Gold == supplyBalance && data.FeedCount(grassFeed) == supplyBefore,
                "a shortcut never purchases food");
            while (!Visible("Goods", grassFeed.Sku)) yield return null;
            Check(!Visible("Product details","Confirm") && !Visible("Goods","LandGrassland") &&
                ZooKeeperFeed.All.All(f => Visible("Goods",f.Sku)), "all nine feed cards on the feed shelf");
            yield return null;
            CaptureOperations("Care");
            yield return null;
            yield return "Goods/" + grassFeed.Sku;
            yield return "Quantity/More";
            var supplyConfirm = Visible("Product details","Confirm");
            CheckTap(supplyConfirm,supplyConfirm.transform);
            supplyBalance = data.Gold;
            Press(supplyConfirm);
            Check(data.FeedCount(grassFeed) == supplyBefore + 2 && data.Gold == supplyBalance - 2 * grassFeed.Price,
                "two keeper meals charged once at the quoted price");
            yield return "Product details/Close details";
            yield return "Departments/Back to zoo";
            while (Field<bool>(park,"Shopping") || !Visible("Care journal","Keeper feed")) yield return null;
            Check(Field<ZooResident>(park,"resident")?.Animal == data.animals[0], "feed shop restores the selected animal");
            yield return "Journal body/First";
            yield return "Time together/Close";
            yield return "Journal body/Close";
            Debug.Log("ZL_FEED_UI PASS | meal and bonding are independent");

            yield return "Zoo life/GoHunting";
            Check(!Field<bool>(park,"switchingScene") && !Visible("Welcome","Later"), "next hunt needs a shelter");
            yield return Guide;
            while (!Visible("Goods","Shelter")) yield return null;
            Check(!Visible("Product details","Confirm"), "shortcut should open the buildings shelf");
            CheckCue(Visible("Goods","Shelter"));
            yield return "Goods/Shelter";
            while (!Visible("Product details","Confirm")) yield return null;
            Check(!Visible("Product details","Close details") && !Visible("Product details","Keep or cancel") &&
                !Visible("Departments","Back to zoo"), "shelter lesson owns the shop");
            yield return "Product details/Confirm";
            while (!data.IsPurchased(MapFacilityKind.Shelter)) yield return null;
            Check(data.shelterGuideSeen && !data.IsInstalled(MapFacilityKind.Shelter), "paid shelter awaiting installation");
            if (withShelter)
            {
                var readyToPlace = Time.unscaledTime + .35f;
                while (Time.unscaledTime < readyToPlace) yield return null;
                yield return "Product details/Confirm";
            }
            else foreach (var step in ReloadPark()) yield return step;
            accept = Control("accept");
            while (!accept.isActiveAndEnabled || !accept.IsInteractable()) yield return null;
            Check(!Control("cancel").isActiveAndEnabled, "required shelter cannot be deferred");
            CheckCue(accept);
            Press(accept);
            saved = Snapshot();
            Check(!saved.IsInstalled(MapFacilityKind.Shelter) && saved.work.kind == ZooWorkKind.Shelter &&
                saved.work.tutorial && saved.RushPrice(saved.work.start) == 0, "shelter tutorial offers a free finish");
            yield return "Work order/Finish construction";
            saved = Snapshot();
            Check(saved.IsInstalled(MapFacilityKind.Shelter) && !saved.IsPurchased(MapFacilityKind.Transport) &&
                saved.parkOpened && saved.shelterGuideSeen, "build shelter without depot");
            Check(!saved.shelterIntroSeen && GameObject.Find("Welcome/Continue"), "shelter lesson after placing");
            yield return Guide;
            Check(!Snapshot().shelterIntroSeen && GameObject.Find("Welcome/Continue"), "read recurring fee before completion");
            yield return Guide;
            saved = Snapshot();
            Check(saved.shelterIntroSeen && saved.parkOpened && saved.animals.All(a => a.Exhibited), "finish shelter lesson");
            Attempt(park, "OfferShelterGuide");
            Check(!GameObject.Find("Welcome/Continue"), "do not repeat shelter lesson");
            Debug.Log("ZL_SHELTER_BUILD PASS | mandatory construction on next hunt, no duplicates");
            if (!withShelter)
            {
                // No changes to the player's save. Drive the same first-day party to the exit,
                // exhaust the test wallet, then fund one crossing and check the actual dock.
                var visitors = Field<ZooVisitors>(park,"guests");
                var ops = data.visits.ops;
                for (int i=0; i<1200 && ops.Reviews == 0; ++i) visitors.Tick(.15f);
                Check(ops.Reviews > 0 && ops.Reviews + ops.pendingReviews == data.visits.admissions,
                    "reviews and paid guests match");
                data.goldUnits = 0;
                for (int i=0; i<2200 && !ops.stopped; ++i) visitors.Tick(.15f);
                Check(ops.stopped && !visitors.Harbor.enabled && data.Gold == 0, "service paused");
                long paidTrips = ops.sailings, transport = ops.transport;
                int cost = ops.Fare(data.visits.ship);
                data.goldUnits = 20000 * 36000L;
                for (int i=0; i<1500 && ops.sailings == paidTrips; ++i) visitors.Tick(.15f);
                Check(!ops.stopped && visitors.Harbor.enabled && ops.sailings == paidTrips + 1 &&
                    ops.transport == transport + cost && data.Gold == 20000 - cost, "one fare at the resumed dock");
                Debug.Log("ZL_LIVE_OPERATIONS PASS | real party exits, insufficient balance, resume and single docking fee");
                string Cheat(string command) => (string)typeof(ZooMapView).GetMethod("RunCheat",Private).Invoke(park,new object[]{command});
                string added = Cheat("gold 2000");
                Check(data.Gold >= 2000,"test gold " + added);
                long gems = data.diamonds;
                Cheat("dia 10");
                Check(data.diamonds == gems + 10,"test diamonds");
                var startClock = data.visits.playSeconds;
                Cheat("skip -20");
                Check(startClock == data.visits.playSeconds, "invalid time ignored");
                Cheat("skip 60s");
                Check(data.visits.playSeconds == startClock + ZooVisits.SecondsPerMinute,
                    "console seconds follow the park clock");
                startClock = data.visits.playSeconds;
                var skipped = Cheat("skip 5m");
                Check(data.visits.playSeconds >= startClock + 5 * ZooVisits.SecondsPerMinute, "test time " + skipped);
                var passengers = Cheat("guests");
                Check(passengers=="여객선 입항" && visitors.Harbor.Docked,"test ferry " + passengers);
                Check(Cheat("guests")!="여객선 입항","do not discard a party awaiting tickets");
                Debug.Log("ZL_CONSOLE PASS | wallet, time, ferry and double dispatch");
                CheckFieldData();
                yield return "Zoo life/GoHunting";
                yield return null;
                Check(Visible("Survey", "Confirm") && Visible("Roster","Species0"), "seasonal roster before travel");
                var firstSpecies = Visible("Roster","Species0");
                CheckTap(firstSpecies, firstSpecies.transform);
                yield return "Survey/Close";
                Check(!Visible("Survey","Confirm") && !Find<HuntingSession>(), "closing survey leaves the park running");
                yield return "Zoo life/GoHunting";
                yield return "Roster/Species0";
                yield return null;
                CaptureOperations("HuntSurvey");
                yield return "Survey/Confirm";
                yield return "Departure/Ground0";
                Check(Visible("Survey", "Confirm") && Visible("Roster", "Species0"), "inspect again at departure");
                yield return "Survey/Confirm";
                yield return Next;
                var nextHunt = Find<HuntingSession>();
                Check(nextHunt && !nextHunt.IsFirstHunt && nextHunt.Phase == HuntingSessionPhase.Hunting,
                    "ordinary hunt after constructing shelter");
                Debug.Log("ZL_SECOND_HUNT PASS | ordinary hunt with shelter");
                if (withResume)
                {
                    while (SceneManager.GetSceneByPath(HuntLoadingScene.Path).isLoaded) yield return null;
                    yield return null;
                    Check(!string.IsNullOrEmpty(Field<string>(nextHunt,"<TargetModel>k__BackingField")),
                        "selected animal is carried to the field");
                    CaptureOperations("HuntTracks");
                    var signSearch = Visible("Trails", "Search");
                    Check(signSearch, "inspection available");
                    CheckTap(signSearch, signSearch.transform);
                    yield return "Trails/Search";
                    yield return null;
                    CaptureForResume(nextHunt);
                    var savedBag = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        Path.Combine(SessionState.GetString(Preview,""),"ZooMain.json")))["hunting"];
                    Check(savedBag["signs"] is Newtonsoft.Json.Linq.JArray signs && signs.Count == 1 &&
                          (int)signs[0]["ground"] == nextHunt.SelectedGround &&
                          ZooPortraits.Number((string)signs[0]["model"]) > 0 &&
                          !string.IsNullOrEmpty((string)savedBag["activeHunt"]["targetModel"]),
                        "observed sign and selected species stored with catch");
                    Debug.Log("ZL_HUNT_SURVEY PASS | preview, cancel, focus, field inspection, sign & selected species saved");
                    foreach (var step in ResumeSavedHunt(nextHunt, ReloadPark())) yield return step;
                    var resumed = Find<HuntingSession>();
                    Check(Field<string>(resumed,"<TargetModel>k__BackingField") == (string)savedBag["activeHunt"]["targetModel"],
                        "resuming keeps the selected species");
                    string tripId = Field<string>(resumed, "sessionId");
                    Check(!resumed.IsFirstHunt && resumed.EndHunt() && resumed.TrySaveCatch(),
                        "resumed hunt can return with one occupied slot");
                    var archive = new HuntingCaptureArchive(resumed.ArchivePath).Read();
                    Check(archive.hunts.Count == 2 && archive.hunts.Single(h => h.id == tripId).animals.Count == 1,
                        "repeated save publishes the resumed trip once");
                    var personality = archive.hunts.Single(h => h.id == tripId).animals.Single().personality;
                    Check(personality == Find<HuntingRopeCapture>().Collected.Single().personality,
                        "archive retains the captured animal's personality");
                    yield return Next;
                    while (!park.isActiveAndEnabled) yield return null;
                    Focus();
                    Check(data.animals.Count(a => a.huntId == tripId && a.pending) == 1,
                        "single resumed animal pending on return");
                    while (!Visible("Hunt return", "Review captures")) yield return null;
                    Check(!Visible("Care journal", "Adoption"), "return summary precedes individual decisions");
                    CaptureOperations("HuntReturn");
                    yield return "Hunt return/Review captures";
                    var returned = data.animals.Single(a => a.huntId == tripId);
                    CheckArrivalReview(park, returned, personality);
                    var waitForReview = Time.unscaledTime + .4f;
                    while (Time.unscaledTime < waitForReview) yield return null;
                    CaptureOperations("HuntChoices");
                    foreach (var step in ReloadPark()) yield return step;
                    if (Visible("Offline earnings", "Close offline")) yield return "Offline earnings/Close offline";
                    Check(!Visible("Resume hunt", "Continue hunt") && data.animals.Count(a => a.huntId == tripId) == 1,
                        "completed hunt cannot resume or duplicate its animal after reopening");
                    CheckArrivalReview(park, data.animals.Single(a => a.id == returned.id), personality);
                    yield return "Journal body/Second";
                    yield return "Review/Confirm";
                    var admitted = Snapshot().animals.Single(a => a.id == returned.id);
                    Check(admitted.Sheltered && !admitted.pending && admitted.Personality == personality,
                        "admission resolves the reviewed arrival and retains its personality");
                    Debug.Log("ZL_RETURN_REVIEW PASS | park-only summary, identity, choices, reload and shelter");
                    Debug.Log("ZL_HUNT_RESUME PASS | ordinary catch, timer, population, reload, return and replay");
                    yield return "Zoo life/GoHunting";
                    yield return null;
                    int kind = (int)savedBag["signs"][0]["kind"];
                    var mark = Visible("Survey", "Confirm").transform.parent.Find("Trail" + kind);
                    Check(mark.GetComponentsInChildren<Text>().Any(t => t.text.Contains(":")), "last sighting after return");
                    CaptureOperations("HuntHistory");
                    yield return "Survey/Close";
                    if (Environment.GetCommandLineArgs().Contains("-projectZCheckHarbor"))
                        ZooHarborChecks.Verify();
                }
                yield break;
            }

            // Run balance assertions after closing time. Undoing the grand opening would
            // correctly reactivate the mandatory opening tutorial and block departures.
            data.visits.playSeconds = (ZooVisits.Closes - ZooVisits.Opens + 1) * ZooVisits.SecondsPerMinute;
            yield return null;
            Check(data.parkOpened && !data.visits.OpenNow, "after-hours wallet checks");
            var sleepAndAlbum = SleepAndAlbum(park, herd);
            while (sleepAndAlbum.MoveNext()) yield return sleepAndAlbum.Current;
            Check(herd.Store.Save(), "prepare wallet checks");
            saved = Snapshot();

            // The per-second journal refresh used to reset both actions over the design tabs.
            var meadow = herd.Pens.First(p => herd.IsOpen(p));
            typeof(ZooMapView).GetMethod("ShowPen", Private).Invoke(park, new object[] { meadow });
            float penReady=Time.unscaledTime+.65f;
            while(Time.unscaledTime<penReady) yield return null;
            CaptureOperations("Enclosure");
            yield return "Care journal/Upgrade habitat";
            var refreshed = Time.unscaledTime + 1.15f;
            while (Time.unscaledTime < refreshed) yield return null;
            var stages = Field<RectTransform>(park, "stages");
            Check(stages.gameObject.activeInHierarchy, "upgrade stage choices");
            foreach (string name in new[] { "First", "Second", "Primary" })
            {
                var action = GameObject.Find("Journal body/" + name);
                Check(action, "upgrade action " + name);
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(stages, action.transform);
                Check(bounds.max.y < stages.rect.yMin, "upgrade controls overlap after refresh: " + name);
            }
            yield return "Journal body/Second";
            yield return "Journal body/Close";
            Check(!stages.gameObject.activeInHierarchy && !data.HasRenovation && data.goldUnits == saved.goldUnits,
                "closing preview leaves the habitat and wallet unchanged");
            Debug.Log("ZL_UPGRADE_LAYOUT PASS | three clear controls, timed refresh, back and cancel");
            var shelterRoute = HuntingShelterChecks.AfterFirstDay(park);
            while (shelterRoute.MoveNext()) yield return shelterRoute.Current;
            var business = Field<ZooVisitors>(park,"guests");
            foreach (var last in data.animals.Where(a=>a.Exhibited).ToArray())
            {
                Check(herd.Store.Adopt(herd.Store.Offer(last),true)==ZooAdoptionResult.Completed,"last exhibit adopted");
                typeof(ZooMapView).GetMethod("RetireActor",Private).Invoke(park,new object[]{last});
            }
            refreshTrade.Invoke(park, new object[]{true});
            Check(!business.Operating && !business.Harbor.enabled && Field<Text>(park,"timeToChange").text.Contains("임시 폐장"),
                "empty zoo stops all arrivals");
            Debug.Log("ZL_EMPTY_ZOO PASS | last exhibit closes the park");
        }
    }
}
