using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Explicit menu only: never auto-runs on import, editor startup or entering Play.
    public static class HuntingParityValidation
    {
        [Serializable] public sealed class Check { public string name, status, detail; }
        [Serializable] public sealed class Report
        {
            public string executedUtc, unityVersion, scene, loadedAssemblyId, loadedEditorAssemblyId, scope;
            public int passed, failed;
            public List<Check> checks = new List<Check>();
        }
        [MenuItem("Tools/Project Z/Hunting/Run Integration Checks (Play Mode)")]
        public static void Run()
        {
            var session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating
                || session == null || session.Phase != HuntingSessionPhase.Hunting)
                throw new InvalidOperationException("Open HuntingGround, enter Play and press START HUNT before running integration checks.");
            var report = new Report { executedUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion,
                scene = session.gameObject.scene.path, loadedAssemblyId = typeof(HuntingSession).Assembly.ManifestModule.ModuleVersionId.ToString(),
                loadedEditorAssemblyId = typeof(HuntingParityValidation).Assembly.ManifestModule.ModuleVersionId.ToString(),
                scope = "Actual Unity production integration fixtures. Does not establish complete NDS parity, human input feel, rendering quality or a 95/100 score." };
            var errors = new List<string>();
            void CaptureLog(string message, string stack, LogType type)
            { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); }
            void Check(string name, Action action)
            {
                errors.Clear();
                Application.logMessageReceived += CaptureLog;
                string error = null;
                try { action(); }
                catch (Exception failure) { error = failure.ToString(); }
                finally { Application.logMessageReceived -= CaptureLog; }
                if (error == null && errors.Count != 0) error = string.Join("\n", errors);
                bool passed = error == null;
                report.checks.Add(new Check { name = name, status = passed ? "PASS" : "FAIL", detail = error ?? "Fixture completed without exceptions or error logs." });
                if (passed) report.passed++; else report.failed++;
                Write(report);
            }
            Check("Native species profiles and encounter tickets", HuntingNativeSpeciesValidation.Validate);
            Check("Seasonal spawn plans", HuntingSeasonalSpawnValidation.Validate);
            Check("Departure failure and retry", HuntingSeasonalSpawnValidation.ValidateDepartureFailures);
            Check("Session clock and persistent archive", HuntingSessionValidation.Validate);
            Check("Session scene transitions", HuntingSessionValidation.ValidatePlay);
            Check("Natural rest and animation poses", WildlifeSleepValidation.Validate);
            Check("Native free roaming and fatigue", HuntingRoamingValidation.ValidatePlay);
            Check("Native actor and common update order", () => HuntingNativeReactionOrderValidation.ValidatePlay());
            Check("Native field status effects", () => HuntingFieldEffectsValidation.Validate());
            Check("Native food and rest event boundaries", () => HuntingFieldEventBoundaryValidation.Validate());
            Check("Native bomb event timeline and pool return", HuntingBombTimelineValidation.ValidatePlay);
            Check("Native bomb reaction and gun rejection", HuntingBombReactionValidation.ValidatePlay);
            Check("Native food animation and portion consumption", () => HuntingFoodAnimationValidation.Validate());
            Check("Native food, light and decoy ownership", () => HuntingLureOwnershipValidation.Validate());
            Check("Gun inventory, cadence and effects", HuntingGunKitValidation.ValidatePlay);
            Check("Native gun state dispatch and repeated stops", () => HuntingNativeGunStateValidation.ValidatePlay());
            Check("Bait and wire placement", () => HuntingFieldGearValidation.Validate());
            Check("Wire replacement gesture and inventory", HuntingWireGestureValidation.ValidatePlay);
            Check("Decoy second-touch gesture and inventory", HuntingDecoyGestureValidation.ValidatePlay);
            Check("Animal avoidance", () => HuntingWildlifeNavigationValidation.Validate());
            Check("Refuge navigation and exterior", WildlifeRefugeValidation.ValidateNavigation);
            Check("Hiding and return", WildlifeRefugeValidation.ValidatePlay);
            Check("Native hidden-state counters and relocation", NdsRefugeRuntimeValidation.ValidatePlay);
            Check("Touch capture", WildlifeCaptureValidation.ValidatePlay);
            Check("Native enclosure reaction and pointer retreat", HuntingTouchInputValidation.ValidatePlay);
            Check("Rope play integration", NdsRopeValidation.ValidatePlay);
            Check("Native rope release, break and regrab recovery", HuntingRopeReleaseRecoveryValidation.ValidatePlay);
            Check("Stationary rope hold", HuntingRopeHoldValidation.ValidatePlay);
            Check("Native random brace and extra rope wear", HuntingNativeBraceValidation.ValidatePlay);
            Check("Rope integration audit", NdsRopeIntegrationValidation.ValidatePlay);
            Check("Native loadout families, departure and HUD", HuntingLoadoutValidation.ValidatePlay);
            Check("Equipment input and HUD", NdsRopeIntegrationValidation.ValidateEquipmentInput);
            string summary = $"[Hunting][Integration] {report.passed} passed / {report.failed} failed. Report: {ReportPath}";
            // Finish every fixture and publish the complete report before signalling failure.
            if (report.failed == 0) Debug.Log(summary);
            else if (Application.isBatchMode) throw new InvalidOperationException(summary);
            else Debug.LogError(summary);
        }
        static string ReportPath => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation/Hunting_Unity_Integration.json"));
        static void Write(Report report)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, JsonConvert.SerializeObject(report, Formatting.Indented));
        }
    }
}
