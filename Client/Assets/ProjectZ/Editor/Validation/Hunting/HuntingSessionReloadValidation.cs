using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    // Explicit asynchronous fixture: real production scene reloads, isolated archive.
    public static class HuntingSessionReloadValidation
    {
        [Serializable] public sealed class Report
        {
            public string status, startedUtc, finishedUtc, scene, runtimeAssemblyId, error, archive;
            public bool originalArchiveUnchanged, restoredOriginalScene;
            public List<string> checks = new List<string>();
        }
        static readonly FieldInfo Override = typeof(HuntingSession).GetField("ArchivePathOverrideForValidation", BindingFlags.Static | BindingFlags.NonPublic);
        static Report report;
        static AsyncOperation load;
        static string originalArchive, originalFingerprint, originalBackupFingerprint, scenePath, fixtureArchive;
        static int stage, priorInstance;
        static double deadline, savedMinutes;
        static bool previousPause, previousBackground;
        const double InitialMinutes = 3 * 11520 - 15; // Autumn day 8, 23:45.
        public static string Status => report?.status ?? "IDLE";
        static string ReportPath => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation/HuntingSession_Reload_Unity_Validation.json"));

        [MenuItem("Tools/Project Z/Hunting/Validate Actual Scene Reload and Calendar (Play Mode)")]
        public static void Begin()
        {
            if (Status == "RUNNING") throw new InvalidOperationException("Scene reload validation already runs.");
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling)
                throw new InvalidOperationException("Enter Play before the scene reload validation.");
            var session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
            if (session == null || session.gameObject.scene.isDirty)
                throw new InvalidOperationException("A clean saved HuntingGround scene is required.");
            if (session.Phase == HuntingSessionPhase.Hunting)
                throw new InvalidOperationException("Return from the active hunt before this explicit reload test; its catch is not discarded.");
            if (session.Phase == HuntingSessionPhase.Finished && !session.TrySaveCatch())
                throw new InvalidOperationException("The player's catch must save successfully before testing a reload.");
            if (Override.GetValue(null) != null) throw new InvalidOperationException("An archive override already exists.");
            scenePath = session.gameObject.scene.path;
            originalArchive = session.ArchivePath;
            originalFingerprint = Fingerprint(originalArchive);
            originalBackupFingerprint = Fingerprint(originalArchive + ".backup");
            previousPause = EditorApplication.isPaused;
            previousBackground = Application.runInBackground;
            fixtureArchive = Path.Combine(Path.GetTempPath(), "ProjectZ_Reload_" + Guid.NewGuid().ToString("N") + ".json");
            new HuntingCaptureArchive(fixtureArchive).Append("fixture-initial", "HuntingGround", HuntingEndReason.Returned,
                new[] { new HuntingRopeCapture.CaptureRecord { animalId = "Validation_Preserved_Catch", name = "Preserved fixture animal", habitat = WildlifeHabitat.Sea, capacityCost = 24 } }, InitialMinutes);
            report = new Report { status = "RUNNING", startedUtc = DateTime.UtcNow.ToString("O"), scene = scenePath,
                runtimeAssemblyId = typeof(HuntingSession).Assembly.ManifestModule.ModuleVersionId.ToString(), archive = fixtureArchive };
            priorInstance = session.GetInstanceID();
            stage = 1; deadline = EditorApplication.timeSinceStartup + 90;
            Override.SetValue(null, fixtureArchive);
            EditorApplication.isPaused = false; Time.timeScale = 1; Application.runInBackground = true;
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged += PlayStateChanged;
            try { Reload(); Write(); }
            catch (Exception error) { Fail(error); }
        }
        static void Reload() => load = EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            report.checks.Add("PASS " + message);
        }
        static void Poll()
        {
            if (Status != "RUNNING") return;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Scene reload validation timed out in stage " + stage);
                if (load != null && !load.isDone) return;
                var session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
                if (session == null || session.GetInstanceID() == priorInstance) return;
                var clock = session.GetComponent<HuntingDayNightCycle>();
                var capture = UnityEngine.Object.FindFirstObjectByType<HuntingRopeCapture>();
                var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
                if (capture == null || spawner == null || spawner.area == null || spawner.catalog == null) return;
                if (stage == 1)
                {
                    Check(session.Phase == HuntingSessionPhase.Preparing && session.ArchivePath == fixtureArchive,
                        "Real scene reload creates a fresh preparing session using the isolated archive");
                    Check(Math.Abs(clock.TotalMinutes - InitialMinutes) < .00001 && clock.SeasonIndex == 2,
                        "Awake restores the saved autumn calendar before departure");
                    float departure = session.DepartureHour;
                    var clockUI = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightUI>();
                    Check(clockUI && clockUI.slider && !clockUI.slider.interactable,
                        "The preparation clock is read-only");
                    clockUI.SetTime(1f);
                    Check(!session.IsFirstHunt && session.DepartureHour == departure && departure == 23.75f
                        && session.DeadlineHour == 26.75f && clock.IsWildlifeSleepTime,
                        "Departure uses the restored night hour and rejects manual changes");
                    double preview = clock.PreviewDepartureMinutes;
                    Check(preview == InitialMinutes && clock.TotalMinutes == InitialMinutes,
                        "The departure preview keeps the date and time of the save");
                    int variant = session.SelectedGround + (HuntingDayNightCycle.IsWildlifeSleepHour(departure) ? 1 : 0);
                    int expected = HuntingEncounterTable.Load().GetRow(variant, (long)preview).BasePopulation;
                    Check(session.StartHunt() && clock.SeasonIndex == 2 && Math.Abs(clock.TotalMinutes - preview) < .00001,
                        "Actual departure preserves the autumn calendar");
                    Check(spawner.nativeMapVariant == variant && spawner.BasePopulation == expected &&
                        spawner.Spawned.Count >= expected && spawner.SpawnSeasonIndex == 2,
                        "New scene spawns the autumn night encounter profile");
                    session.Advance(152.5f);
                    clock.timeRunning = false;
                    savedMinutes = clock.TotalMinutes;
                    Check(Math.Abs(savedMinutes - preview - 30.5) < .00001 && clock.SeasonIndex == 3 &&
                        spawner.SpawnSeasonIndex == 2, "Midnight changes the season while preserving the original encounter");
                    Check(capture.Collected.Count == 0 && session.EndHunt() && session.SaveError == null,
                        "An empty hunt saves its clock on production return");
                    var saved = new HuntingCaptureArchive(fixtureArchive).Read();
                    Check(saved.hunts.Count == 2 && saved.totalGameMinutes.HasValue
                        && Math.Abs(saved.totalGameMinutes.Value - savedMinutes) < .00001,
                        "Disk archive contains the returned empty hunt and exact calendar");
                    Check(saved.hunts[0].animals.Count == 1 && saved.hunts[0].animals[0].animalId == "Validation_Preserved_Catch"
                        && saved.hunts[0].animals[0].capacityCost == 24 && saved.hunts[0].animals[0].habitat == WildlifeHabitat.Sea
                        && saved.hunts[0].animals[0].name == "Preserved fixture animal" && saved.hunts[1].animals.Count == 0,
                        "Saving an empty hunt preserves the prior capture identity, habitat, display name and memory cost");
                    Check(session.TrySaveCatch() && new HuntingCaptureArchive(fixtureArchive).Read().hunts.Count == 2,
                        "Repeated save does not duplicate the hunt");
                    priorInstance = session.GetInstanceID();
                    Check(session.Restart(), "The production Restart method accepts the completed hunt");
                    load = null; stage = 2; Write();
                }
                else if (stage == 2)
                {
                    Check(session.Phase == HuntingSessionPhase.Preparing && Math.Abs(clock.TotalMinutes - savedMinutes) < .00001,
                        "Restart reloads the actual scene and Awake restores the newly saved minute");
                    Check(clock.SeasonIndex == 3 && session.CanStart && capture.Collected.Count == 0 &&
                        clock.PreviewDepartureMinutes == savedMinutes && Mathf.Approximately(session.DepartureHour, 15.5f / 60),
                        "The next departure keeps the returned date and fractional minute");
                    Check(!capture.IsLoadoutLocked && !capture.CaptureCapacityLocked,
                        "Restart unlocks preparation equipment and capture capacity");
                    var persisted = new HuntingCaptureArchive(fixtureArchive).Read();
                    Check(persisted.hunts.Count == 2 && persisted.hunts[0].animals[0].animalId == "Validation_Preserved_Catch"
                        && persisted.hunts[0].animals[0].capacityCost == 24 && persisted.hunts[1].animals.Count == 0,
                        "Actual scene restart retains prior capture history and the empty returned hunt");
                    var preview = clock.PreviewDepartureMinutes;
                    int variant = session.SelectedGround + (clock.IsWildlifeSleepTime ? 1 : 0);
                    int expected = HuntingEncounterTable.Load().GetRow(variant, (long)preview).BasePopulation;
                    Check(session.StartHunt() && session.Phase == HuntingSessionPhase.Hunting
                        && clock.TotalMinutes == preview && spawner.nativeMapVariant == variant
                        && spawner.Spawned.Count >= expected && spawner.SpawnSeasonIndex == 3
                        && capture.IsLoadoutLocked && capture.CaptureCapacityLocked,
                        "The newly loaded session actually departs, creates actors and locks equipment again");
                    clock.timeRunning = false;
                    Check(session.EndHunt() && session.SaveError == null, "The restarted hunt also completes and saves normally");
                    Check(Fingerprint(originalArchive) == originalFingerprint && Fingerprint(originalArchive + ".backup") == originalBackupFingerprint,
                        "The player's original archive and backup are byte-for-byte unchanged");
                    Restore();
                }
                else if (stage == 3)
                {
                    Check(session.ArchivePath == originalArchive && session.Phase == HuntingSessionPhase.Preparing,
                        "The original archive is restored in a fresh playable preparation scene");
                    report.originalArchiveUnchanged = Fingerprint(originalArchive) == originalFingerprint
                        && Fingerprint(originalArchive + ".backup") == originalBackupFingerprint;
                    Check(report.originalArchiveUnchanged, "Restoring the original scene does not write to the player's archive");
                    report.restoredOriginalScene = true;
                    Complete(report.error == null ? "PASS" : "FAIL");
                }
            }
            catch (Exception error) { Fail(error); }
        }
        static void Restore()
        {
            Override.SetValue(null, null);
            var session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
            priorInstance = session != null ? session.GetInstanceID() : 0;
            Time.timeScale = 1; stage = 3; deadline = EditorApplication.timeSinceStartup + 45;
            Reload(); Write();
        }
        static void Fail(Exception error)
        {
            report.error = report.error == null ? error.ToString() : report.error + "\n" + error;
            if (stage == 3 || !EditorApplication.isPlaying) { Override.SetValue(null, null); Complete("FAIL"); }
            else { try { Restore(); } catch (Exception cleanup) { report.error += "\nRestore failed: " + cleanup; Complete("FAIL"); } }
        }
        static void Complete(string status)
        {
            Override.SetValue(null, null);
            EditorApplication.update -= Poll;
            EditorApplication.playModeStateChanged -= PlayStateChanged;
            EditorApplication.isPaused = previousPause; Application.runInBackground = previousBackground;
            // Finished hunts used scale 0 for their results. A reloaded Preparing scene must be playable.
            Time.timeScale = 1;
            report.status = status; report.finishedUtc = DateTime.UtcNow.ToString("O"); Write();
            Debug.Log("[Hunting][SceneReload] " + status + " " + report.checks.Count + " checks. " + ReportPath);
        }
        static void PlayStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode && Status == "RUNNING")
            { Override.SetValue(null, null); report.error = "Play mode ended during validation."; Complete("FAIL"); }
        }
        static string Fingerprint(string path)
        {
            if (!File.Exists(path)) return "MISSING";
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path)));
        }
        static void Write()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, JsonConvert.SerializeObject(report, Formatting.Indented));
        }
    }
}
