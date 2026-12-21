using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Explicit, asynchronous live-Update observation; never runs on import/startup.
    public static class HuntingLiveSmokeValidation
    {
        public static string Status { get; private set; } = "Idle";
        static HuntingSession session;
        static HuntingDayNightCycle clock;
        static HuntingWildlifeAgent[] actors;
        static Dictionary<int, float> distances;
        static Dictionary<int, float> animationTimes;
        static HashSet<int> animated;
        static List<string> errors;
        static double started, nextSample, initialMinutes;
        static bool firstHunt;
        static double initialSeconds;
        static int initialFrame, samples;
        static float maximumDelta;
        static string runtimeId, editorId;
        static readonly string PathName = Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../Document/Validation/HuntingLiveSmoke_Unity_Validation.json"));

        public static void Begin()
        {
            if (Status == "Running") throw new InvalidOperationException("Live observation is already running.");
            session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
            clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (!EditorApplication.isPlaying || session == null || session.Phase != HuntingSessionPhase.Hunting
                || clock == null || !clock.timeRunning || Time.timeScale != 1)
                throw new InvalidOperationException("Start a normal, unmodified hunt at timeScale 1 first.");
            actors = UnityEngine.Object.FindObjectsByType<HuntingWildlifeAgent>(FindObjectsSortMode.None);
            if (actors.Length == 0) throw new InvalidOperationException("No live animals to observe.");
            distances = actors.ToDictionary(a => a.GetInstanceID(), a => a.DistanceTravelled);
            animationTimes = new Dictionary<int, float>(); animated = new HashSet<int>(); errors = new List<string>();
            started = nextSample = EditorApplication.timeSinceStartup; initialMinutes = clock.TotalMinutes;
            firstHunt = session.IsFirstHunt;
            initialSeconds = session.RemainingSeconds;
            initialFrame = Time.frameCount; samples = 0; maximumDelta = 0;
            runtimeId = typeof(HuntingSession).Assembly.ManifestModule.ModuleVersionId.ToString();
            editorId = typeof(HuntingLiveSmokeValidation).Assembly.ManifestModule.ModuleVersionId.ToString();
            Status = "Running";
            Application.logMessageReceived += OnLog; EditorApplication.update += Update;
            EditorApplication.isPaused = false;
        }
        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                if (errors.Count < 30) errors.Add(message);
        }
        static void Update()
        {
            try
            {
                if (!EditorApplication.isPlaying || session == null || clock == null)
                { errors.Add("Play mode or the observed scene ended during the live run."); Finish(); return; }
                double now = EditorApplication.timeSinceStartup;
                maximumDelta = Mathf.Max(maximumDelta, Time.unscaledDeltaTime);
                if (now >= nextSample)
                {
                    nextSample = now + .2; samples++;
                    foreach (var actor in actors)
                    {
                        if (actor == null) continue;
                        var p = actor.transform.position;
                        if (float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y)
                            || float.IsNaN(p.z) || float.IsInfinity(p.z))
                            throw new InvalidOperationException("Non-finite live animal position: " + actor.name);
                        if (actor.IsHidden && (actor.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled && !r.forceRenderingOff)
                            || actor.GetComponentsInChildren<Collider>(true).Any(c => c.enabled)))
                            throw new InvalidOperationException("Hidden animal retains visible rendering or collision: " + actor.name);
                        if (actor.IsMoving && actor.animator != null && actor.animator.isActiveAndEnabled
                            && actor.animator.runtimeAnimatorController != null)
                        {
                            int id = actor.GetInstanceID(); float time = actor.animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                            if (animationTimes.TryGetValue(id, out float old) && Mathf.Abs(time - old) > .0001f) animated.Add(id);
                            animationTimes[id] = time;
                        }
                    }
                }
                if (now - started >= 60) Finish();
            }
            catch (Exception e) { errors.Add(e.ToString()); Finish(); }
        }
        static void Finish()
        {
            EditorApplication.update -= Update; Application.logMessageReceived -= OnLog;
            var live = actors.Where(a => a != null).ToArray();
            int moved = live.Count(a => a.DistanceTravelled - distances[a.GetInstanceID()] > .05f);
            double elapsed = EditorApplication.timeSinceStartup - started;
            double gameMinutes = clock != null ? clock.TotalMinutes - initialMinutes : 0;
            if (elapsed < 59.5) errors.Add("Observation stopped before 60 seconds.");
            if (Time.frameCount - initialFrame < 60) errors.Add("Too few actual rendered updates.");
            if (firstHunt)
            {
                // The pair waits for the player. No movement is expected until
                // a loop succeeds, and the lesson must never time out while idle.
                if (gameMinutes != 0 || !session || session.RemainingSeconds != initialSeconds)
                    errors.Add("The first hunt consumed game time or deadline seconds.");
                if (actors.Length != 2 || !session || session.Phase != HuntingSessionPhase.Hunting)
                    errors.Add("Expected an uninterrupted first hunt with one pair.");
            }
            else
            {
                if (moved == 0) errors.Add("No animal made measurable live movement.");
                if (gameMinutes <= 0) errors.Add("The production game clock did not advance.");
            }
            bool passed = errors.Count == 0; Status = passed ? "PASS" : "FAIL";
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            File.WriteAllText(PathName, Newtonsoft.Json.JsonConvert.SerializeObject(new {
                passed, executedUtc = DateTime.UtcNow.ToString("O"), runtimeId, editorId,
                firstHunt, realSeconds = elapsed, gameMinutes, renderedFrames = Time.frameCount - initialFrame,
                samples, actorCount = actors.Length, survivingActors = live.Length, movingActors = moved,
                observedAnimatorProgress = animated.Count, maximumFrameDelta = maximumDelta, errors,
                scope = "60 seconds of actual Update/LateUpdate/render at timeScale 1. Checks runtime errors, finite positions, hidden visibility/collision, clock and movement. Animation progress is telemetry, not a claim of visual fidelity or human input feel."
            }, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("[Hunting][LiveSmoke] " + Status + " / report: " + PathName);
        }
    }
}
