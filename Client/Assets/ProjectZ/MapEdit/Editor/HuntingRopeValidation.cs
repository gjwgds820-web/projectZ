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
            var agent = go.AddComponent<HuntingWildlifeAgent>(); agent.animalId = key; agent.area = spawner.area; agent.habitat = habitat;
            agent.dayNightCycle = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            agent.animator = go.GetComponentInChildren<Animator>(); agent.animator.runtimeAnimatorController = binding.controller;
            var profile = WildlifeTable.Parse(spawner.tableJson.text).Animals.Values.First(row => row.PrefabKey == key);
            go.AddComponent<HuntingCaptureTarget>().Configure(profile);
            go.SetActive(true);
            typeof(HuntingWildlifeAgent).GetMethod("Start", Private).Invoke(agent, null);
            agent.animator.Update(0);
            return agent;
        }
        internal static void Step(HuntingWildlifeAgent agent, float dt) => typeof(HuntingWildlifeAgent).GetMethod("Tick", Private).Invoke(agent, new object[] { dt });
        internal static Vector3 WorldDirection(Camera camera, Vector2 direction)
            => (camera.transform.right * direction.x + Vector3.ProjectOnPlane(camera.transform.up, Vector3.up).normalized * direction.y).normalized;

        internal static Vector2 PullPoint(HuntingCaptureInput input, HuntingRopeCapture capture, HuntingWildlifeAgent animal,
            Vector2 direction, float nativeDistance)
            => input.ProjectCapturePoint(animal.SurfacePosition
                + WorldDirection(input.targetCamera, direction) * capture.WorldDistance(nativeDistance)) + capture.RopePointerProjectionOffset;

        internal static List<Vector2> Loop(HuntingCaptureInput input, HuntingWildlifeAgent animal)
        {
            input.TryScreenBounds(animal, out var rect, out _);
            float rx = Mathf.Max(65, rect.width * .8f), ry = Mathf.Max(55, rect.height * .8f);
            var points = new List<Vector2>();
            for (int i = 0; i <= 40; i++)
            {
                float angle = Mathf.PI * 2 * i / 40;
                points.Add(rect.center + new Vector2(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry));
            }
            return points;
        }
        [MenuItem("ProjectZ/Wildlife/Validate Rope Capture (Play Mode)")]
        public static void ValidatePlay() => NdsRopeValidation.ValidatePlay();

        [MenuItem("ProjectZ/Wildlife/Validate Field Effects (Play Mode)")]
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
                Step(actor, 0);
                Check(actor.IsSleeping && !actor.ApplyFieldLure(food, .6f), "Food does not wake naturally sleeping animals");

                start = actor.SurfacePosition;
                Check(actor.ApplyFieldSleep(2) && actor.ApplyFieldSleep(.1f) && actor.IsFieldSleeping && !actor.IsSleeping,
                    "Forced sleep is independent of the nighttime schedule and keeps the longer duration");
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
                Check(Mathf.Abs(target.Hp - (hp - 2.7f)) < .001f, "Poison damage uses the animal's maximum HP");
                Check(target.ApplyFieldDamage(10000) > 0 && target.IsExhausted && target.Hp == 0
                    && target.ApplyFieldDamage(1) == 0 && !actor.ApplyFieldStun(1), "Field damage enters the same protected capture-ready state as rope damage");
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
