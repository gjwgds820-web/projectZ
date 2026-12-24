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

        static void CheckTap(Button button, Transform expected)
        {
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, button.transform.position)
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Check(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(expected),
                "tap on " + button.name + " should reach " + expected.name + ", hit " + hits.FirstOrDefault().gameObject);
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
            var safe = Field<RectTransform>(park, "safe");
            bool withShelter = SessionState.GetBool(WithShelter, false);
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
            yield return Guide;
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
            Only(safe, accept);
            CheckCue(accept);
            Press(accept);
            var saved = Snapshot();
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
            Check(practice.Count == 2 && practice.All(a => a.GetComponent<HuntingCaptureTarget>().Rarity == ZooRarity.Common &&
                a.GetComponent<HuntingCaptureTarget>().Hp == 10 &&
                a.GetComponent<HuntingCaptureTarget>().maxHp == 10), "both tutorial animals spawn at 10/10");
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
            Check(!first.Agent.IsHidden && first.Hp == 10 && first.maxHp == 10,"ten HP after cave");
            for (int i = 0; i < 2; i++)
            {
                if (i == 1)
                {
                    yield return Guide;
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
            }
            Check(session.Phase == HuntingSessionPhase.Finished && clock.TotalMinutes == minutes,"finished at two");
            yield return Next;
            while (!park.isActiveAndEnabled) yield return null;
            Focus();
            while (!Visible("First arrivals", "Animal 1")) yield return null;
            Check(data.animals.Count == 2 && data.animals.All(a => a.pending && a.rarity == ZooRarity.Common) &&
                data.Gold == 0 && data.diamonds == 0, "two common arrivals, no first-hunt gold");
            int chosen = withShelter ? 0 : 1;
            string keeping = data.animals[chosen].id;
            yield return "First arrivals/Animal " + (chosen + 1);
            Check(data.firstCareId == keeping, "the chosen animal stays");
            var nickname = GameObject.Find("First name/Nickname").GetComponent<InputField>();
            nickname.text = "";
            Check(!Visible("First name","Done"), "reject blank first name");
            nickname.text = "Sunny";
            yield return "First name/Done";
            if (!withShelter)
                foreach (var step in ReloadPark()) yield return step;
            Check(data.animals[chosen].name == "Sunny" && data.animals[chosen].affection == 5 &&
                !data.animals[1-chosen].namedByPlayer, "resume at the second free name");
            yield return "First name/Done";
            Check(data.animals.All(a => a.namedByPlayer && a.affection == 5) && data.diamonds == 0, "two free names");
            yield return "First placement/Place";
            Attempt(park, "Primary");
            Check(data.animals.All(a => a.pending), "no placement through the guide");
            yield return Guide;
            var place = Control("primary");
            var feed = Control("firstAction");
            var pet = Control("secondAction");
            Attempt(park, "CancelAnimalPlacement");
            Attempt(park, "OpenMarket");
            Only(safe, feed, place);
            Press(feed); // suggest a valid spot
            Press(place);
            place.onClick.Invoke();
            Check(data.animals.Count(a => a.pending) == 1 && data.animals[chosen].Exhibited, "one animal per confirmation");
            if (!withShelter)
            {
                foreach (var step in ReloadPark()) yield return step;
                feed = Control("firstAction");
                pet = Control("secondAction");
            }
            var payout = herd.Store.Offer(data.animals.Single(a => a.pending)).Rule.Gold;
            yield return "First adoption/Adopt";
            yield return Guide;
            Attempt(park, "CloseJournal");
            Attempt(park, "Primary");
            Attempt(park, "First");
            Only(safe, pet);
            Check(data.animals.Single().id == keeping && data.animals[0].Exhibited && !data.parkOpened &&
                data.departures.Count == 1 && data.Gold == payout, "selected resident and one adoption payout");
            var sexIcon = Field<Text>(park, "title").GetComponentInChildren<ZooGlyph>();
            Check(sexIcon && sexIcon.isActiveAndEnabled && !sexIcon.raycastTarget &&
                sexIcon.icon == (data.animals[0].Female ? ZooIcon.Female : ZooIcon.Male) &&
                sexIcon.rectTransform.anchoredPosition.x + sexIcon.rectTransform.rect.width * .5f <= 0,
                "first care shows the correct sex icon");
            Check(!Field<RectTransform>(park,"penTools").gameObject.activeInHierarchy, "care guide owns habitat controls");
            yield return null;
            CheckCue(pet);
            yield return "Journal body/Second";
            Attempt(park, "First");
            Check(!string.IsNullOrEmpty(data.firstCareId), "feed waits for its explanation");
            if (!withShelter)
            {
                foreach (var step in ReloadPark()) yield return step;
                feed = Control("firstAction");
            }
            yield return Guide;
            Attempt(park, "CloseJournal");
            Only(safe, feed);
            Check(data.animals[0].petted, "pet before feeding");
            yield return null;
            CheckCue(feed);
            yield return "Journal body/First";
            yield return Guide;
            saved = Snapshot();
            Check(saved.animals.Single().affection == 6 && string.IsNullOrEmpty(saved.firstCareId) &&
                !saved.FirstHunt && !saved.parkOpened && !saved.shelterGuideSeen && !saved.IsPurchased(MapFacilityKind.Shelter),
                "care before opening, shelter waits for the next hunt");
            Debug.Log("ZL_TUTORIAL PASS | close, choose meadow, hand, names, one adoption, pet and feed");
            if (!withShelter)
            {
                foreach (var step in ReloadPark()) yield return step;
                Debug.Log("ZL_TUTORIAL_RESUME PASS | shop, paid order, names, adoption, feeding and opening");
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
                data.Gold > payout, "actual ticket receipt above first party");
            yield return "Safe frame/Skip tour";
            Debug.Log("ZL_FIRST_TICKET PASS | admission amount, party size and first visitors");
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

            typeof(ZooMapView).GetMethod("SelectAnimal", Private).Invoke(park, new object[] { data.animals[0] });
            var meal = GameObject.Find("Journal body/Feed animal").GetComponent<Button>();
            Check(meal && !meal.IsInteractable() && Visible("Journal body","First"), "care cooldown independent of bonding");
            yield return "Journal body/First";
            yield return "Time together/Close";
            yield return "Journal body/Close";
            Debug.Log("ZL_FEED_UI PASS | meal and bonding are independent");

            yield return "Zoo life/GoHunting";
            Check(!Field<bool>(park,"switchingScene") && !Visible("Welcome","Later"), "next hunt needs a shelter");
            yield return Guide;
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
                yield return "Zoo life/GoHunting";
                yield return Next;
                var nextHunt = Find<HuntingSession>();
                Check(nextHunt && !nextHunt.IsFirstHunt && nextHunt.Phase == HuntingSessionPhase.Hunting,
                    "ordinary hunt after constructing shelter");
                Debug.Log("ZL_SECOND_HUNT PASS | ordinary hunt with shelter");
                yield break;
            }

            // Run balance assertions after closing time. Undoing the grand opening would
            // correctly reactivate the mandatory opening tutorial and block departures.
            data.visits.playSeconds = (ZooVisits.Closes - ZooVisits.Opens + 1) * ZooVisits.SecondsPerMinute;
            yield return null;
            Check(data.parkOpened && !data.visits.OpenNow, "after-hours wallet checks");
            Check(herd.Store.Save(), "prepare wallet checks");
            saved = Snapshot();

            // The per-second journal refresh used to reset both actions over the design tabs.
            var meadow = herd.Pens.First(p => herd.IsOpen(p));
            typeof(ZooMapView).GetMethod("ShowPen", Private).Invoke(park, new object[] { meadow });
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
        }
    }
}
