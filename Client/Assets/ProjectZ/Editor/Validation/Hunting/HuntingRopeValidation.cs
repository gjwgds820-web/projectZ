using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingRopeValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        internal static HuntingWildlifeAgent Create(HuntingWildlifeSpawner spawner, Vector3 point, WildlifeHabitat habitat, string key)
        {
            var binding = spawner.catalog.Find(key);
            var go = UnityEngine.Object.Instantiate(binding.prefab); go.SetActive(false);
            go.name = "RopeValidation_" + key; go.hideFlags = HideFlags.DontSave;
            go.transform.position = point; go.transform.localScale = Vector3.one * 1.8f;
            var agent = go.GetComponent<HuntingWildlifeAgent>() ?? go.AddComponent<HuntingWildlifeAgent>(); agent.animalId = key; agent.area = spawner.area; agent.habitat = habitat;
            agent.dayNightCycle = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            agent.animator = go.GetComponentInChildren<Animator>(); agent.animator.runtimeAnimatorController = binding.controller;
            var profile = WildlifeTable.Parse(spawner.tableJson.text).Animals.Values.First(row => row.PrefabKey == key);
            (go.GetComponent<HuntingCaptureTarget>() ?? go.AddComponent<HuntingCaptureTarget>()).Configure(profile);
            go.SetActive(true);
            typeof(HuntingWildlifeAgent).GetMethod("Start", Private).Invoke(agent, null);
            agent.animator.Update(0);
            return agent;
        }
        // Use the real 217-stream native generator for an isolated disposable fixture.
        // Seed 7 has no zero roll(80) for the next 60 draws, verified before injection.
        // This is a bounded no-brace window, not a replacement RNG or an endless guarantee.
        internal static void SetNativeRopeSeed(HuntingWildlifeAgent agent)
        {
            var check = new NdsHuntingRandom(7);
            for (int i=0;i<60;i++)
                if (check.NextScaled(80)==0) throw new System.InvalidOperationException("Native rope seed no-brace window changed at tick "+i);
            if (agent.GetComponent<HuntingCaptureTarget>().IsBracingAgainstRope)
                throw new System.InvalidOperationException("A fresh grip must reset bracing before the seeded fixture starts.");
            typeof(HuntingWildlifeAgent).GetMethod("SetNativeRandom",Private).Invoke(agent,new object[] { new NdsHuntingRandom(7) });
        }
        internal static void Step(HuntingWildlifeAgent agent, float dt) => typeof(HuntingWildlifeAgent).GetMethod("Tick", Private).Invoke(agent, new object[] { dt });
        // Exercise the real 60 Hz sampling path while the Editor is paused.
        // MovePointer itself still performs viewport/UI checks and invokes SampleStroke.
        internal static void PrepareStrokeFrame(HuntingCaptureInput input)
        {
            var capture = input.GetComponent<HuntingRopeCapture>();
            if (capture != null && capture.OwnsPointer && !capture.IsPulling)
                typeof(HuntingRopeCapture).GetField("nextStrokeTick", Private).SetValue(capture, Time.timeAsDouble);
        }
        internal static void MoveStroke(HuntingCaptureInput input, Vector2 position)
        {
            PrepareStrokeFrame(input);
            input.MovePointer(position);
        }
        internal static void Draw(HuntingCaptureInput input, IReadOnlyList<Vector2> path)
        {
            input.BeginPointer(path[0]);
            for (int i = 1; i < path.Count; i++) MoveStroke(input, path[i]);
            input.EndPointer(path[path.Count - 1]);
            SettleQueuedEnclosure(input);
        }
        internal static void SettleQueuedEnclosure(HuntingCaptureInput input)
        {
            // Drawing queues native16/35; the real area actor phase receives them.
            // These are steady-state rope fixtures. Touch-reaction validators use raw
            // pointer methods so they can inspect all seven intermediate state6 ticks.
            var pendingCode = typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private);
            var areaTick = typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private);
            areaTick.Invoke(input.area, new object[] { 1f / 60 }); // post-actor controller intent ->35/16
            var queuedMarks = input.area.Animals.Where(actor => actor != null
                && (int)pendingCode.GetValue(actor) == 35).ToArray();
            areaTick.Invoke(input.area, new object[] { 1f / 60 }); // next actor receipt
            bool markReacting = queuedMarks.Any(actor => actor != null && actor.IsNativeTouchReacting
                && actor.GetComponent<HuntingCaptureTarget>().IsBound);
            if (markReacting)
            {
                for (int tick = 0; tick < 7; tick++) areaTick.Invoke(input.area, new object[] { 1f / 60 });
                if (queuedMarks.Any(actor => actor != null && actor.IsNativeTouchReacting))
                    throw new System.InvalidOperationException("Native mark reaction did not complete after its seven actor ticks.");
            }
        }
        internal static void StepNativeInput(HuntingCaptureInput input, int ticks = 1)
        {
            var tick = typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private);
            for (int i = 0; i < ticks; i++) tick.Invoke(input.area, new object[] {1f / 60});
        }
        internal static void SettleQueuedGrip(HuntingCaptureInput input)
        {
            var areaTick = typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private);
            areaTick.Invoke(input.area, new object[] { 1f / 60 }); // pre-grip1->2 and same-frame actor35 receipt
            var marked = input.area.Animals.Where(actor => actor != null && actor.IsNativeTouchReacting).ToArray();
            areaTick.Invoke(input.area, new object[] { 1f / 60 }); // pre-grip2->3, second actor update
            if (marked.Length > 0)
                for (int tick = 0; tick < 6; tick++) areaTick.Invoke(input.area, new object[] { 1f / 60 });
        }
        internal static void BeginNaturalRest(HuntingWildlifeAgent agent)
        {
            var state = (NdsWildlifeFatigue)typeof(HuntingWildlifeAgent).GetField("fatigue", Private).GetValue(agent);
            for (int i = 0; i <= state.Maximum && !state.IsResting; i++)
                state.Step(NdsFatigueActivity.Idle, false, () => 0);
            if (!state.IsResting) throw new System.InvalidOperationException("Natural-rest fixture did not reach maximum fatigue.");
            Step(agent, 1f / 60);
        }
        internal static Vector3 WorldDirection(Camera camera, Vector2 direction)
            => (camera.transform.right * direction.x + Vector3.ProjectOnPlane(camera.transform.up, Vector3.up).normalized * direction.y).normalized;

        internal static Vector2 PullPoint(HuntingCaptureInput input, HuntingRopeCapture capture, HuntingWildlifeAgent animal,
            Vector2 direction, float nativeDistance)
            => input.ProjectCapturePoint(animal.SurfacePosition
                + WorldDirection(input.targetCamera, direction) * capture.WorldDistance(nativeDistance)) + capture.RopePointerProjectionOffset;

        internal static List<Vector2> Loop(HuntingCaptureInput input, HuntingWildlifeAgent animal)
        {
            input.TryScreenBounds(animal, out var rect, out _);
            float scale = input.targetCamera.pixelHeight / 192f;
            float rx = Mathf.Max(24 * scale, rect.width * .8f), ry = Mathf.Max(24 * scale, rect.height * .8f);
            var points = new List<Vector2>();
            for (int i = 0; i <= 16; i++)
            {
                float angle = Mathf.PI * 2 * i / 16;
                points.Add(rect.center + new Vector2(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry));
            }
            return points;
        }
        [MenuItem("Tools/Project Z/Wildlife/Validate Rope Capture (Play Mode)")]
        public static void ValidatePlay() => NdsRopeValidation.ValidatePlay();

        [MenuItem("Tools/Project Z/Wildlife/Validate Field Effects (Play Mode)")]
        static void ValidateFieldEffectsMenu() => ValidateFieldEffects();

        public static int ValidateFieldEffects()
        {
            if (!EditorApplication.isPlaying) throw new System.InvalidOperationException("Enter Play first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var area = spawner.area;
            var originals = area.Animals.ToArray();
            var points = area.GetSpawnPoints(WildlifeHabitat.Land);
            var fixture = points.OrderByDescending(point => area.Refuges.Min(refuge => (refuge.point - point).sqrMagnitude)).First();
            var food = points.First(point => (point - fixture).sqrMagnitude > 5 && (point - fixture).sqrMagnitude < 20
                && area.IsSegmentSafe(fixture, point));
            float hour = clock.hour, scale = Time.timeScale;
            bool running = clock.timeRunning, paused = EditorApplication.isPaused;
            HuntingWildlifeAgent actor = null;
            int checks = 0;
            void Check(bool succeeded, string description)
            {
                if (!succeeded) throw new System.InvalidOperationException(description);
                checks++;
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 12; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                actor = Create(spawner, fixture, WildlifeHabitat.Land, "Rabbit");
                var target = actor.GetComponent<HuntingCaptureTarget>();
                var start = actor.SurfacePosition;
                Check(actor.ApplyFieldLure(food, 1), "An awake animal can be lured");
                for (int i = 0; i < 15; i++)
                {
                    if (i == 7) actor.ApplyFieldLure(food, 1);
                    Step(actor, .05f);
                }
                Check(actor.IsFieldLured && !actor.IsCaptureAttemptActive && (actor.SurfacePosition - food).sqrMagnitude < (start - food).sqrMagnitude,
                    "Refreshing the lure leaves the animal approaching without triggering escape");

                Step(actor, 1.1f);
                Check(!actor.IsFieldLured, "The lure expires without refreshes");
                clock.hour = 22;
                BeginNaturalRest(actor);
                Check(actor.IsSleeping && !actor.ApplyFieldLure(food, .6f), "Food does not wake naturally sleeping animals");

                start = actor.SurfacePosition;
                Check(actor.ApplyFieldSleep(2) && actor.ApplyFieldSleep(.1f) && actor.IsFieldSleeping && !actor.IsSleeping,
                    "Forced sleep interrupts natural rest and keeps the longer duration");
                Step(actor, 1.1f);
                actor.animator.Update(.3f);
                Check(actor.SurfacePosition == start && actor.IsFieldSleeping && actor.animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sleep"),
                    "Forced sleep immobilizes the animal in the existing lying pose");
                Check(actor.ApplyFieldStun(2) && actor.ApplyFieldHold(.5f), "Stun and magnetic hold can overlap");
                Step(actor, 1);
                actor.animator.Update(.3f);
                Check(!actor.IsFieldSleeping && !actor.IsFieldHeld && actor.IsFieldStunned && actor.SurfacePosition == start
                    && actor.animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), "Stun stays active after other effects expire and uses the upright pose");
                Check(!actor.ApplyFieldLure(food, 1), "A field lure cannot interrupt a capture attempt");

                float hp = target.Hp;
                Check(actor.EatPoisonMeat(), "A susceptible animal can eat poison without a rope");
                Step(actor, 3.9f);
                Check(!actor.IsFieldPoisoned && target.Hp == hp, "Poison waits four seconds after eating");
                Step(actor, 1f);
                Check(actor.IsFieldPoisoned && target.Hp == hp, "Active poison waits for its first damage interval");
                Step(actor, 2.2f);
                Check(target.Hp == hp && target.maxHp == 90, "Native integer poison damage is zero for the 90-HP rabbit");
                target.Configure(new WildlifeTable.Animal { MaxHp = 240, FleeMultiplier = 2 });
                Step(actor, 3f);
                Check(actor.IsFieldPoisoned && target.Hp == 234,
                    "A 240-HP profile loses 3 * floor(240 / 100) HP in one native poison interval");
                Check(target.ApplyFieldDamage(10000) > 0 && target.IsExhausted && target.Hp == 0
                    && !target.IsReadyForCollection && target.ApplyFieldDamage(1) == 0,
                    "Field damage clamps HP without fabricating the native READY flag");
                for (int tick = 0; tick < 16; tick++) Step(actor, 1f / 60);
                Check(target.IsReadyForCollection && !actor.ApplyFieldStun(1),
                    "Actual state8 ->10(timer15) ->11 completes before the protected READY gate applies");
                Debug.Log($"[Wildlife][FieldEffects] PASS {checks} checks");
                return checks;
            }
            finally
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                foreach (var original in originals) if (original != null) area.Register(original);
                clock.hour = hour; clock.timeRunning = running; clock.ApplyLighting();
                Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
