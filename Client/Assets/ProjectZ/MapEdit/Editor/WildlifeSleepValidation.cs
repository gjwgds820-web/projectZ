using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class WildlifeSleepValidation
    {
        static readonly MethodInfo Tick = typeof(HuntingWildlifeAgent).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo Start = typeof(HuntingWildlifeAgent).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);

        [MenuItem("ProjectZ/Wildlife/Validate Night Sleep (Play Mode)")]
        public static void Validate()
        {
            Require(EditorApplication.isPlaying, "Enter Play mode first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            Require(spawner != null && clock != null && spawner.Spawned.Count == 10, "Expected the hunting clock and ten spawned animals.");
            var agents = spawner.Spawned.ToArray();
            float originalHour = clock.hour;
            bool running = clock.timeRunning, paused = EditorApplication.isPaused;
            int speciesChecked = 0;
            try
            {
                clock.timeRunning = false;
                EditorApplication.isPaused = true;
                var ui = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightUI>();
                Require(ui != null, "Time slider is missing.");
                foreach (float hour in new[] { 0f, 7f, 12f, 21f, 24f })
                {
                    ui.SetTime(hour / 24);
                    Require(Mathf.Abs(clock.hour - hour) < .00001f, "Slider cannot select hour " + hour);
                    Require(ui.timeLabel != null && ui.timeLabel.text == hour.ToString("00") + ":00",
                        "Slider time label disagrees at hour " + hour);
                }
                clock.hour = 20 + 59 / 60f;
                Step(agents, .6f);
                Require(agents.All(a => !a.IsSleeping), "Animals slept before 21:00.");
                var positions = agents.Select(a => a.transform.position).ToArray();
                var rotations = agents.Select(a => a.transform.rotation).ToArray();
                var distances = agents.Select(a => a.DistanceTravelled).ToArray();
                foreach (float hour in new[] { 21f, 23.99f, 0f, 24f, 6 + 59 / 60f })
                {
                    clock.hour = hour;
                    Step(agents, 1);
                    for (int i = 0; i < agents.Length; i++)
                    {
                        var a = agents[i];
                        Require(a.IsSleeping && !a.IsMoving, a.name + " is not sleeping at " + hour);
                        Require(Vector3.Distance(a.transform.position, positions[i]) < .00001f, a.name + " drifted while asleep.");
                        Require(Quaternion.Angle(a.transform.rotation, rotations[i]) < .001f, a.name + " turned while asleep.");
                        Require(a.DistanceTravelled == distances[i], a.name + " navigated while asleep.");
                        CheckPose(a, true);
                    }
                }
                clock.hour = 7;
                Step(agents, .8f);
                foreach (var a in agents) { Require(!a.IsSleeping, a.name + " did not wake at 07:00."); CheckPose(a, false); }
                Step(agents, 20);
                for (int i = 0; i < agents.Length; i++)
                    Require(agents[i].DistanceTravelled > distances[i] + .01f, agents[i].name + " did not resume navigation.");

                // Time scrubbing must work even when scaled time is paused.
                foreach (float hour in new[] { 21f, 12f, 22f, 7f })
                {
                    clock.hour = hour;
                    foreach (var a in agents) Tick.Invoke(a, new object[] { 0f });
                    Require(agents.All(a => a.IsSleeping == (hour >= 21)), "Zero-delta time scrubbing failed.");
                }

                // Every catalog species must spawn already asleep at night, including the elephant fallback.
                clock.hour = 22;
                var table = WildlifeTable.Parse(spawner.tableJson.text);
                foreach (var binding in spawner.catalog.bindings)
                {
                    var data = table.Animals.Values.First(a => a.PrefabKey == binding.key);
                    GameObject go = null;
                    try
                    {
                        go = UnityEngine.Object.Instantiate(binding.prefab);
                        go.name = "SleepValidation_" + binding.key;
                        go.hideFlags = HideFlags.DontSave;
                        go.SetActive(false);
                        go.transform.position = spawner.area.GetSpawnPoints(data.Habitat).First();
                        var a = go.AddComponent<HuntingWildlifeAgent>();
                        a.area = spawner.area; a.habitat = data.Habitat; a.dayNightCycle = clock;
                        a.animator = go.GetComponentInChildren<Animator>();
                        a.animator.runtimeAnimatorController = binding.controller;
                        a.surfaceOffset = data.SurfaceOffset;
                        go.SetActive(true);
                        Start.Invoke(a, null);
                        a.animator.Update(.1f);
                        Require(a.IsSleeping && !a.IsMoving, binding.key + " spawned awake at night.");
                        CheckPose(a, true);
                        Require(binding.controller.animationClips.Any(c => c.name == (binding.key == "Elephant" ? "Sit" : "Lay")),
                            binding.key + " has the wrong sleep pose.");
                        speciesChecked++;
                    }
                    finally { if (go != null) UnityEngine.Object.DestroyImmediate(go); }
                }
                Debug.Log("[Wildlife][Sleep][PASS] 10 agents held exact position/facing through 21:00, midnight and 06:59; "
                    + "all woke at 07:00 and resumed movement; body/eyes and zero-delta time scrubbing passed; "
                    + speciesChecked + " species passed night-spawn animation checks.");
            }
            finally
            {
                clock.hour = originalHour;
                foreach (var a in agents) if (a != null) Tick.Invoke(a, new object[] { 0f });
                clock.timeRunning = running;
                clock.ApplyLighting();
                EditorApplication.isPaused = paused;
            }
        }

        static void Step(HuntingWildlifeAgent[] agents, float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / .05f);
            for (int i = 0; i < steps; i++)
                foreach (var a in agents)
                {
                    Tick.Invoke(a, new object[] { .05f });
                    a.animator.Update(.05f);
                }
        }

        static void CheckPose(HuntingWildlifeAgent agent, bool asleep)
        {
            var animator = agent.animator;
            Require(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sleep") == asleep, agent.name + " body state mismatch.");
            Require(animator.GetCurrentAnimatorStateInfo(1).IsName("Eyes.Sleep") == asleep, agent.name + " eye state mismatch.");
            bool foundEyes = false;
            foreach (var mesh in agent.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                int index = mesh.sharedMesh.GetBlendShapeIndex("eyes.sleep");
                if (index < 0) continue;
                foundEyes = true;
                float weight = mesh.GetBlendShapeWeight(index);
                Require(asleep ? weight > 80 : weight < .01f, agent.name + " sleeping eye weight was " + weight);
            }
            Require(foundEyes, agent.name + " has no sleeping eye blendshape.");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[Sleep validation] " + message);
        }
    }
}
