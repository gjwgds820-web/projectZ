using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Natural rest is driven by each actor's native fatigue counter, not the world hour.
    // Test disposable catalog clones so the player's live animals retain their state.
    public static class WildlifeSleepValidation
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly MethodInfo Tick = typeof(HuntingWildlifeAgent).GetMethod("Tick", PrivateInstance);
        static readonly MethodInfo Start = typeof(HuntingWildlifeAgent).GetMethod("Start", PrivateInstance);
        static readonly FieldInfo Fatigue = typeof(HuntingWildlifeAgent).GetField("fatigue", PrivateInstance);
        static readonly MethodInfo TickEffects = typeof(HuntingWildlifeAgent).GetMethod("TickFieldEffects", PrivateInstance);
        static readonly MethodInfo ClearEffects = typeof(HuntingWildlifeAgent).GetMethod("ClearFieldEffects", PrivateInstance);
        static readonly MethodInfo NativeSleep = typeof(HuntingWildlifeAgent).GetMethod("ApplyNativeGunSleep", PrivateInstance);
        static readonly MethodInfo NativeStun = typeof(HuntingWildlifeAgent).GetMethod("ApplyNativeGunStun", PrivateInstance, null, new[] { typeof(float) }, null);

        [MenuItem("Tools/Project Z/Wildlife/Validate Natural Rest (Play Mode)")]
        public static void Validate()
        {
            Require(EditorApplication.isPlaying, "Enter Play mode first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            Require(spawner != null && clock != null && spawner.catalog != null, "Expected hunting spawner, clock and catalog.");
            var table = WildlifeTable.Parse(spawner.tableJson.text);
            float originalHour = clock.hour, originalScale = Time.timeScale;
            bool running = clock.timeRunning, paused = EditorApplication.isPaused;
            int speciesChecked = 0, statusChecked = 0;
            try
            {
                clock.timeRunning = false;
                EditorApplication.isPaused = true;
                Time.timeScale = 1;
                foreach (var binding in spawner.catalog.bindings)
                {
                    var data = table.Animals.Values.First(a => a.PrefabKey == binding.key);
                    GameObject go = null;
                    try
                    {
                        go = UnityEngine.Object.Instantiate(binding.prefab);
                        go.name = "RestValidation_" + binding.key;
                        go.hideFlags = HideFlags.DontSave;
                        go.SetActive(false);
                        go.transform.position = spawner.area.GetSpawnPoints(data.Habitat).First();
                        // Target requires Agent: add Agent first to avoid an implicit duplicate.
                        var agent = go.GetComponent<HuntingWildlifeAgent>() ?? go.AddComponent<HuntingWildlifeAgent>();
                        var target = go.GetComponent<HuntingCaptureTarget>() ?? go.AddComponent<HuntingCaptureTarget>();
                        target.Configure(data);
                        target.captureStage = NdsCaptureStage.Baby; // Short deterministic fatigue cycle for the fixture.
                        agent.area = spawner.area; agent.habitat = data.Habitat; agent.dayNightCycle = clock;
                        agent.animator = go.GetComponentInChildren<Animator>();
                        Require(agent.animator != null, binding.key + " animator is missing.");
                        agent.animator.runtimeAnimatorController = binding.controller;
                        agent.surfaceOffset = data.SurfaceOffset;
                        clock.hour = 22;
                        go.SetActive(true);
                        Start.Invoke(agent, null);
                        agent.animator.Update(.4f);
                        Require(!agent.IsSleeping, binding.key + " incorrectly sleeps solely because it is night.");
                        foreach (float hour in new[] { 0f, 7f, 12f, 21f, 24f })
                        {
                            clock.hour = hour;
                            Tick.Invoke(agent, new object[] { 0f });
                            Require(!agent.IsSleeping, "Clock scrubbing changed natural rest state at " + hour);
                        }
                        var fatigue = (NdsWildlifeFatigue)Fatigue.GetValue(agent);
                        fatigue.Advance((fatigue.Maximum + 1) / 60d, NdsFatigueActivity.Idle, false, () => 0);
                        Tick.Invoke(agent, new object[] { 0f });
                        agent.animator.Update(.4f);
                        Require(agent.IsSleeping && agent.RestTicksRemaining == 600, binding.key + " did not enter natural rest.");
                        CheckPose(agent, true);
                        Vector3 position = go.transform.position;
                        Quaternion rotation = go.transform.rotation;
                        float travelled = agent.DistanceTravelled;
                        for (int i = 0; i < 8; i++) Tick.Invoke(agent, new object[] { .25f });
                        Require(agent.IsSleeping && !agent.IsMoving && agent.RestTicksRemaining == 480, "Rest timer did not advance exactly two seconds.");
                        Require(Vector3.Distance(go.transform.position, position) < .00001f, "Resting animal drifted.");
                        Require(Quaternion.Angle(go.transform.rotation, rotation) < .001f, "Resting animal turned.");
                        Require(agent.DistanceTravelled == travelled, "Resting animal navigated.");
                        fatigue.Advance(8, NdsFatigueActivity.Idle, false, () => 0);
                        Tick.Invoke(agent, new object[] { 0f });
                        agent.animator.Update(.4f);
                        Require(!agent.IsSleeping && agent.FatigueTicks == 0, "Natural rest did not reset fatigue.");
                        CheckPose(agent, false);
                        fatigue.Advance((fatigue.Maximum + 1) / 60d, NdsFatigueActivity.Idle, false, () => 0);
                        Tick.Invoke(agent, new object[] { 0f });
                        Require(agent.IsSleeping, "Fixture did not enter its second rest.");
                        go.SetActive(false);
                        Require(!agent.IsSleeping && agent.RestTicksRemaining == 0, "Disable retained natural rest state.");
                        go.SetActive(true);
                        Tick.Invoke(agent, new object[] { 0f });
                        agent.animator.Update(.4f);
                        CheckPose(agent, false);
                        if (statusChecked == 0) statusChecked = CheckStatusEffects(agent, target);
                        Require(binding.controller.animationClips.Any(c => c.name == (binding.key == "Elephant" ? "Sit" : "Lay")),
                            binding.key + " has the wrong rest pose clip.");
                        speciesChecked++;
                    }
                    finally { if (go != null) UnityEngine.Object.DestroyImmediate(go); }
                }
                Debug.Log("[Wildlife][Rest][PASS] " + speciesChecked + " catalog species: clock independence, fatigue-triggered rest, exact position/facing, wake and disable cleanup; "
                    + statusChecked + " native status integration checks. Live wildlife was not modified.");
            }
            finally
            {
                clock.hour = originalHour;
                clock.timeRunning = running;
                clock.ApplyLighting();
                Time.timeScale = originalScale;
                EditorApplication.isPaused = paused;
            }
        }

        static int CheckStatusEffects(HuntingWildlifeAgent agent, HuntingCaptureTarget target)
        {
            Require((bool)NativeSleep.Invoke(agent, null), "Native sleep without a prior gun stop was rejected.");
            Require(agent.FatigueTicks == 8 * (agent.FatigueMaximumTicks / 10), "Sleep did not set native fatigue.");
            Require(!agent.IsFieldSleeping && !agent.IsCaptureAttemptActive, "Sleep incorrectly added a fixed sleep timer or fled.");
            Require((bool)NativeStun.Invoke(agent, new object[] { 20f }) && agent.IsFieldStunned, "Native stun was not immediate without a gun stop.");
            TickEffects.Invoke(agent, new object[] { 20f });
            Require(!agent.IsFieldStunned, "Native stun did not expire.");
            ClearEffects.Invoke(agent, null);
            target.stunResistanceClass = 3;
            Require(!agent.EatParalysisMeat(), "Immune target accepted paralysis food.");
            target.stunResistanceClass = 1;
            Require(agent.EatParalysisMeat() && !agent.IsFieldStunned, "Paralysis meat should start with a delay.");
            for (int i = 0; i < 3; i++) TickEffects.Invoke(agent, new object[] { .5f });
            Require(!agent.IsFieldStunned, "Paralysis activated before two seconds.");
            TickEffects.Invoke(agent, new object[] { .5f });
            Require(agent.IsFieldStunned, "Paralysis did not activate at two seconds.");
            TickEffects.Invoke(agent, new object[] { 29f });
            Require(!agent.IsFieldStunned, "Paralysis exceeded its native maximum duration.");
            Require(agent.EatParalysisMeat(), "Second paralysis fixture was rejected.");
            agent.gameObject.SetActive(false);
            agent.gameObject.SetActive(true);
            TickEffects.Invoke(agent, new object[] { 3f });
            Require(!agent.IsFieldStunned, "Disable retained a pending paralysis effect.");
            return 12;
        }

        static void CheckPose(HuntingWildlifeAgent agent, bool asleep)
        {
            var animator = agent.animator;
            Require(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sleep") == asleep, agent.name + " body state mismatch.");
            Require(animator.layerCount > 1 && animator.GetCurrentAnimatorStateInfo(1).IsName("Eyes.Sleep") == asleep, agent.name + " eye state mismatch.");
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
            if (!condition) throw new InvalidOperationException("[Rest validation] " + message);
        }
    }
}
