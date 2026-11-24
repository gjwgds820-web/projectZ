using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingGunKitValidation
    {
        [MenuItem("ProjectZ/Wildlife/Validate Hunting Guns (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            if (input == null || spawner == null || input.targetCamera == null || input.area == null)
                throw new InvalidOperationException("Open the hunting map first.");

            var camera = input.targetCamera;
            var cameraPosition = camera.transform.position;
            var cameraZoom = camera.orthographicSize;
            var originalAnimals = input.area.Animals.ToArray();
            var curvature = input.curvedWorld;
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var originalHour = clock != null ? clock.hour : 0f;
            bool originallyPaused = EditorApplication.isPaused;
            float originalScale = Time.timeScale;
            HuntingWildlifeAgent subject = null, neighbor = null;
            int checks = 0;

            void Check(bool passed, string message)
            {
                if (!passed) throw new InvalidOperationException(message);
                checks++;
            }

            try
            {
                EditorApplication.isPaused = true;
                Time.timeScale = 1;
                if (clock != null) clock.hour = 12;
                foreach (var animal in originalAnimals) input.area.Unregister(animal);
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).First();
                camera.orthographicSize = 10;
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 25;
                // Use ordinary projection in this fixture so the second animal
                // can be positioned exactly in one pellet ray.
                input.curvedWorld = null;

                Check(HuntingGunKit.All.Count == 12, "Expected twelve gun variants.");
                foreach (var id in HuntingGunKit.All)
                {
                    subject = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                    Check(input.TryScreenBounds(subject, out var bounds, out _), "Subject needs a visible body.");
                    var target = subject.GetComponent<HuntingCaptureTarget>();
                    var kit = new HuntingGunKit(2);
                    kit.Select(id);
                    var ammo = kit.Ammo;
                    var hp = target.Hp;
                    var shot = kit.Fire(input, bounds.center, 0);
                    var settings = kit.Settings;
                    var effect = settings.Effect switch
                    {
                        HuntingGunEffect.Sleep => subject.IsFieldSleeping && !subject.IsShotStopped && !subject.IsFieldStunned,
                        HuntingGunEffect.Stun => subject.IsFieldStunned && !subject.IsFieldSleeping && !subject.IsShotStopped,
                        _ => subject.IsShotStopped && !subject.IsFieldSleeping && !subject.IsFieldStunned
                    };
                    Check(shot.Fired && shot.Target == target && effect && target.Hp == hp, $"{id} needs its configured effect.");
                    Check(shot.Rounds == settings.BurstRounds && kit.Ammo == ammo - 1, $"{id} must spend the fired round immediately.");
                    var another = id == HuntingGunId.HandAlpha ? HuntingGunId.HandBeta : HuntingGunId.HandAlpha;
                    int otherAmmo = kit.AmmoFor(another);
                    kit.Select(another);
                    Check(kit.Fire(input, bounds.center, .99).State == HuntingGunFireState.Cooling
                        && kit.Ammo == otherAmmo, "Changing variant cannot bypass cooldown.");
                    UnityEngine.Object.DestroyImmediate(subject.gameObject);
                    subject = null;
                }

                subject = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                input.TryScreenBounds(subject, out var subjectBounds, out var subjectDepth);
                const int scatterSeed = 601;
                var testKit = new HuntingGunKit(0, new System.Random(scatterSeed));
                Check(testKit.Fire(input, subjectBounds.center, 0).State == HuntingGunFireState.Empty
                    && testKit.CooldownRemaining(0) == 0 && !subject.IsShotStopped, "Empty gun fired.");
                testKit.Select(HuntingGunId.RapidAlpha);
                testKit.SetAmmo(HuntingGunId.RapidAlpha, 2);
                input.area.Unregister(subject);
                var burst = testKit.Fire(input, subjectBounds.center, 0);
                input.area.Register(subject);
                Check(burst.Fired && burst.Target == null && burst.Rounds == 2 && testKit.Ammo == 1,
                    "Partial burst must spend the second round only when it fires.");
                Check(testKit.Tick(input, .13) == null && !subject.IsShotStopped, "Burst follow-up was early.");
                Check(testKit.Tick(input, .15) == subject.GetComponent<HuntingCaptureTarget>() && subject.IsShotStopped
                    && testKit.Ammo == 0 && testKit.Tick(input, .3) == null, "Burst follow-up did not resolve exactly once.");

                testKit.Select(HuntingGunId.StunScatterBeta);
                neighbor = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit");
                input.TryScreenBounds(neighbor, out var neighborBounds, out var neighborDepth);
                var aim = camera.ScreenToWorldPoint(new Vector3(subjectBounds.center.x, subjectBounds.center.y, subjectDepth));
                var spread = new System.Random(scatterSeed);
                float angle = (float)spread.NextDouble() * Mathf.PI * 2;
                float radius = Mathf.Sqrt((float)spread.NextDouble()) * testKit.Settings.SpreadWorldUnits;
                var offset = camera.transform.right * Mathf.Cos(angle) + camera.transform.up * Mathf.Sin(angle);
                var pellet = camera.WorldToScreenPoint(aim + offset * radius);
                neighbor.transform.position += camera.ScreenToWorldPoint(new Vector3(pellet.x, pellet.y, neighborDepth))
                    - camera.ScreenToWorldPoint(new Vector3(neighborBounds.center.x, neighborBounds.center.y, neighborDepth));
                int beforeScatter = testKit.Ammo;
                Check(testKit.Fire(input, subjectBounds.center, 1).Fired
                    && subject.IsFieldStunned && neighbor.IsFieldStunned && testKit.Ammo == beforeScatter - 1,
                    "Scatter must reach multiple targets while spending one cartridge.");
                Debug.Log($"[ProjectZ Hunting Guns] Passed {checks} checks, including 12 live effects, partial bursts and world-scaled scatter.");
            }
            finally
            {
                if (subject != null) UnityEngine.Object.DestroyImmediate(subject.gameObject);
                if (neighbor != null) UnityEngine.Object.DestroyImmediate(neighbor.gameObject);
                foreach (var animal in originalAnimals) if (animal != null) input.area.Register(animal);
                input.curvedWorld = curvature;
                camera.transform.position = cameraPosition;
                camera.orthographicSize = cameraZoom;
                if (clock != null) clock.hour = originalHour;
                Time.timeScale = originalScale;
                EditorApplication.isPaused = originallyPaused;
            }
        }
    }
}
