using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingRopeValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly List<string> checks = new List<string>();
        static void Require(bool pass, string description)
        {
            if (!pass) throw new InvalidOperationException("[Rope validation] " + description);
            checks.Add(description);
        }
        internal static HuntingWildlifeAgent Create(HuntingWildlifeSpawner spawner, Vector3 point, WildlifeHabitat habitat, string key)
        {
            var binding = spawner.catalog.Find(key);
            var go = UnityEngine.Object.Instantiate(binding.prefab); go.SetActive(false);
            go.name = "RopeValidation_" + key; go.hideFlags = HideFlags.DontSave;
            go.transform.position = point; go.transform.localScale = Vector3.one * 1.8f;
            var agent = go.AddComponent<HuntingWildlifeAgent>(); agent.animalId = key; agent.area = spawner.area; agent.habitat = habitat;
            agent.dayNightCycle = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            agent.animator = go.GetComponentInChildren<Animator>(); agent.animator.runtimeAnimatorController = binding.controller;
            go.AddComponent<HuntingCaptureTarget>().captureStage = binding.captureStage;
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
                + WorldDirection(input.targetCamera, direction) * capture.WorldDistance(nativeDistance));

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
        static bool Draw(HuntingCaptureInput input, List<Vector2> points)
        {
            input.BeginPointer(points[0]);
            foreach (var p in points) input.MovePointer(p);
            return input.EndPointer(points[points.Count - 1]);
        }
        [MenuItem("ProjectZ/Wildlife/Validate Rope Capture (Play Mode)")]
        public static void ValidatePlay() => NdsRopeValidation.ValidatePlay();
    }
}
