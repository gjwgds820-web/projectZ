using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingSessionValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("ProjectZ/Hunting/Validate Session Clock and Saves")]
        public static void Validate()
        {
            var checks = new List<string>();
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(message);
                checks.Add("PASS " + message);
            }
            bool Near(double a, double b, double tolerance = 1e-7) => Math.Abs(a - b) <= tolerance;

            foreach (var row in new[] { (0d, 8d), (6d, 14d), (8d, 16d), (12d, 20d), (14d, 22d), (15d, 22d), (21.5d, 22d) })
                Check(Near(HuntingSessionTimeline.DeadlineFor(row.Item1), row.Item2), "Native departure/deadline boundary " + row.Item1);
            Check(Near(HuntingSessionTimeline.DeadlineFor(8.008d), 16d), "Native deadline uses whole departure minutes.");

            var clock = new HuntingSessionTimeline();
            Check(clock.Phase == HuntingSessionPhase.Preparing && clock.Advance(100, 600) == 0,
                "Preparation does not consume hunt time.");
            Check(!clock.End(HuntingEndReason.Returned), "Return cannot finish an unstarted hunt.");
            foreach (double hour in new[] { -1d, 22d, 23.9d, double.NaN, double.PositiveInfinity })
                Check(!clock.Start(hour, 22), "Invalid/closed departure rejected: " + hour);
            Check(!HuntingSessionTimeline.CanDepart(1, 25) && !HuntingSessionTimeline.CanDepart(0, double.NaN),
                "Invalid closing configurations rejected.");
            Check(clock.Start(12, 22) && Near(clock.RemainingMinutes, 480), "Noon departure ends at 20:00 after eight game-hours.");
            Check(!clock.Start(13, 22), "Repeated Start cannot reset a running deadline.");
            Check(Near(clock.Advance(25, 600), 25) && Near(clock.CurrentHour, 13) && Near(clock.RemainingMinutes, 420),
                "Documented 600-second day advances one game-hour in 25 seconds.");
            foreach (double invalid in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
                Check(clock.Advance(invalid, 600) == 0 && Near(clock.CurrentHour, 13), "Invalid/zero delta is ignored: " + invalid);
            Check(clock.Advance(1, 0) == 0 && clock.Advance(1, double.NaN) == 0, "Invalid day durations cannot corrupt the session clock.");
            Check(Near(clock.Advance(1000, 600), 175) && Near(clock.CurrentHour, 20),
                "Long frame is clamped exactly to closing; overshoot is not applied.");
            Check(clock.Phase == HuntingSessionPhase.Finished && clock.EndReason == HuntingEndReason.Deadline
                && clock.RemainingMinutes == 0, "Deadline transitions to finished exactly once.");
            Check(!clock.End(HuntingEndReason.Returned) && clock.Advance(1, 600) == 0
                && clock.EndReason == HuntingEndReason.Deadline, "Finished hunt cannot advance or replace its end reason.");

            var manual = new HuntingSessionTimeline();
            Check(manual.Start(8, 22), "Morning departure opens.");
            manual.Advance(12.5, 600);
            Check(manual.End(HuntingEndReason.Returned) && Near(manual.CurrentHour, 8.5)
                && Near(manual.RemainingMinutes, 450), "Manual return keeps actual elapsed time instead of jumping to closing.");

            foreach (int fps in new[] { 30, 60, 120, 144 })
            {
                var trace = new HuntingSessionTimeline(); trace.Start(12, 22);
                int frames = 0;
                while (trace.Phase == HuntingSessionPhase.Hunting && frames <= 210 * fps)
                { trace.Advance(1d / fps, 600); frames++; }
                Check(trace.EndReason == HuntingEndReason.Deadline && Near(trace.CurrentHour, 20)
                    && Math.Abs(frames / (double)fps - 200) <= 1d / fps + 1e-6,
                    fps + " FPS closes at the same 200-second deadline.");
            }
            var midnight = new HuntingSessionTimeline(); midnight.Start(23.5, 24);
            midnight.Advance(100, 600);
            Check(midnight.CurrentHour == 24 && midnight.RemainingMinutes == 0, "Configurable midnight deadline has no negative remaining time.");

            ValidateArchive(Check);
            Write("HuntingSession_Validation.txt", checks,
                "Scope: ProjectZ session contracts, time conversion, transitions and persistent catch storage.\n"
                + "Native deadline statically verified at YDIK 0x0211A238: min(departure minute + 480, 1320).\n");
        }

        static void ValidateArchive(Action<bool, string> check)
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            string directory = Path.GetFullPath(Path.Combine(tempRoot, "ProjectZ_HuntArchive_" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "captures.json");
                var archive = new HuntingCaptureArchive(path);
                var records = new List<HuntingRopeCapture.CaptureRecord>
                {
                    new HuntingRopeCapture.CaptureRecord { animalId = "animal_rabbit", name = "Rabbit", habitat = WildlifeHabitat.Land, capacityCost = 12 },
                    new HuntingRopeCapture.CaptureRecord { animalId = "animal_penguin", name = "Penguin", habitat = WildlifeHabitat.Sea, capacityCost = 12 }
                };
                check(archive.Read().hunts.Count == 0, "A new archive starts empty without writing a file.");
                check(archive.Append("hunt-A", "HuntingGround", HuntingEndReason.Returned, records), "Returned catch is persisted.");
                records[0].name = "changed after saving";
                var reload = new HuntingCaptureArchive(path).Read();
                check(reload.hunts.Count == 1 && reload.hunts[0].animals.Count == 2
                    && reload.hunts[0].animals[0].name == "Rabbit", "Reload preserves independent animal records.");
                check(!archive.Append("hunt-A", "HuntingGround", HuntingEndReason.Returned, records)
                    && archive.Read().hunts.Count == 1, "Retrying a saved hunt does not duplicate animals.");
                check(archive.Append("hunt-B", "HuntingGround", HuntingEndReason.Deadline, records.Take(1).ToArray())
                    && archive.Read().hunts.Sum(h => h.animals.Count) == 3, "A later hunt appends to earlier catches.");
                check(File.Exists(path + ".backup") && !File.Exists(path + ".tmp"), "Atomic replacement keeps a last-good backup and no staging file.");
                string before = File.ReadAllText(path);
                bool invalidRejected = false;
                try { archive.Append("invalid", "HuntingGround", HuntingEndReason.Returned,
                    new[] { new HuntingRopeCapture.CaptureRecord { animalId = "animal_rabbit", capacityCost = -1 } }); }
                catch (InvalidDataException) { invalidRejected = true; }
                check(invalidRejected && File.ReadAllText(path) == before, "Invalid catch cannot replace valid saved data.");
                File.WriteAllText(path, "{broken");
                check(archive.Read().hunts.Count == 1 && archive.Read().hunts[0].id == "hunt-A",
                    "A corrupt primary falls back to the last complete backup.");
                check(archive.Append("hunt-C", "HuntingGround", HuntingEndReason.Returned, records)
                    && archive.Read().hunts.Count == 2, "New catches can be saved after backup recovery.");
                File.WriteAllText(path, "{broken again");
                check(archive.Read().hunts.Count == 1 && archive.Read().hunts[0].id == "hunt-A",
                    "Recovery preserves the last-good backup instead of rotating a corrupt primary.");
                File.Delete(path);
                check(archive.Read().hunts.Count == 1, "A missing primary recovers the last-good backup.");
                check(archive.Append("hunt-D", "HuntingGround", HuntingEndReason.Returned, records)
                    && archive.Read().hunts.Count == 2, "Saving after missing-primary recovery retains earlier catches.");
                string brokenPath = Path.Combine(directory, "without-backup.json");
                File.WriteAllText(brokenPath, "{broken");
                bool failed = false;
                try { new HuntingCaptureArchive(brokenPath).Append("retry", "HuntingGround", HuntingEndReason.Returned, records); }
                catch (InvalidDataException) { failed = true; }
                check(failed && File.ReadAllText(brokenPath) == "{broken", "Unrecoverable corruption fails safely and leaves the source intact.");
            }
            finally
            {
                string allowedPrefix = tempRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!directory.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Refusing to clean a validation directory outside Temp.");
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [MenuItem("ProjectZ/Hunting/Validate Session Integration (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter HuntingGround Play mode before this check.");
            var source = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            if (source == null || source.area == null) throw new InvalidOperationException("HuntingGround input/area is required.");
            var checks = new List<string>();
            void Check(bool ok, string text) { if (!ok) throw new InvalidOperationException(text); checks.Add("PASS " + text); }
            var area = source.area;
            var originalRopeRegistration = typeof(HuntingWildlifeArea).GetField("ropeCapture", Private).GetValue(area);
            var originalInputRegistration = typeof(HuntingWildlifeArea).GetField("captureInput", Private).GetValue(area);
            var originalGearRegistration = typeof(HuntingWildlifeArea).GetField("fieldGear", Private).GetValue(area);
            float previousScale = Time.timeScale;
            var previousAmbientMode = RenderSettings.ambientMode;
            Color previousAmbientLight = RenderSettings.ambientLight;
            var fixture = new GameObject("SessionValidationFixture") { hideFlags = HideFlags.DontSave };
            fixture.SetActive(false);
            try
            {
                var cycle = fixture.AddComponent<HuntingDayNightCycle>(); cycle.hour = 12; cycle.dayLengthSeconds = 600;
                var session = fixture.AddComponent<HuntingSession>();
                var input = fixture.AddComponent<HuntingCaptureInput>();
                input.area = source.area; input.targetCamera = source.targetCamera; input.curvedWorld = source.curvedWorld;
                var capture = fixture.AddComponent<HuntingRopeCapture>();
                typeof(HuntingSession).GetField("capture", Private).SetValue(session, capture);
                typeof(HuntingSession).GetField("saveReturnedAnimals", Private).SetValue(session, false);
                typeof(HuntingCaptureInput).GetField("session", Private).SetValue(input, session);
                fixture.SetActive(true);
                Time.timeScale = 1;
                int events = 0; session.PhaseChanged += _ => events++;
                Check(cycle.Session == session && session.Phase == HuntingSessionPhase.Preparing,
                    "Scene clock resolves the attached session before gameplay.");
                Check(session.CanStart && !session.Restart(), "Preparing allows departure and rejects restart.");
                Check(!AcceptsInput(input) && !input.EndPointer(Vector2.zero),
                    "Preparation rejects direct pointer input as well as Update input.");
                session.Advance(100);
                Check(Mathf.Approximately(cycle.hour, 12), "Preparation freezes the actual scene clock.");
                Check(capture.TrySelectCaptureCapacity(64) && session.StartHunt(), "Chosen capacity is accepted before departure.");
                Check(AcceptsInput(input), "Departure enables capture input.");
                Check(capture.CaptureCapacity == 64 && capture.CaptureCapacityLocked && capture.IsLoadoutLocked,
                    "Departure locks both capacity and equipment.");
                Check(!capture.TrySelectCaptureCapacity(96), "Capacity cannot change after departure.");
                Time.timeScale = 0; session.Advance(100); Time.timeScale = 1;
                Check(Mathf.Approximately(cycle.hour, 12), "Paused session does not consume hunt time.");
                session.Advance(25);
                Check(Mathf.Approximately(cycle.hour, 13) && Math.Abs(session.RemainingMinutes - 420) < .001,
                    "Actual scene clock and HUD remaining time advance together.");
                session.Advance(1000);
                Check(session.Phase == HuntingSessionPhase.Finished && session.EndReason == HuntingEndReason.Deadline
                    && Mathf.Approximately(cycle.hour, 20), "Deadline ends actual session without advancing beyond closing.");
                Check(events == 2 && !session.EndHunt(), "Start and finish each emit one transition; repeated return is ignored.");
                Check(!input.IsPointerCaptured && !capture.IsPulling, "Ending clears input and rope ownership.");
                Check(!AcceptsInput(input) && !input.EndPointer(Vector2.zero),
                    "Results reject direct pointer input and late release events.");
                Check(session.TrySaveCatch() && session.SaveError == null, "Empty validation catch finishes without a player save write.");
            }
            finally
            {
                Time.timeScale = previousScale;
                UnityEngine.Object.DestroyImmediate(fixture);
                // This isolated session borrows the production map. Restore its
                // controller owners immediately, including while Editor is paused.
                typeof(HuntingWildlifeArea).GetField("ropeCapture", Private).SetValue(area, originalRopeRegistration);
                typeof(HuntingWildlifeArea).GetField("captureInput", Private).SetValue(area, originalInputRegistration);
                typeof(HuntingWildlifeArea).GetField("fieldGear", Private).SetValue(area, originalGearRegistration);
                Check(ReferenceEquals(typeof(HuntingWildlifeArea).GetField("ropeCapture", Private).GetValue(area), originalRopeRegistration)
                    && ReferenceEquals(typeof(HuntingWildlifeArea).GetField("captureInput", Private).GetValue(area), originalInputRegistration)
                    && ReferenceEquals(typeof(HuntingWildlifeArea).GetField("fieldGear", Private).GetValue(area), originalGearRegistration),
                    "The temporary session restores all original map controller registrations before returning.");
                RenderSettings.ambientMode = previousAmbientMode;
                RenderSettings.ambientLight = previousAmbientLight;
            }
            Write("HuntingSession_Play_Validation.txt", checks, "Isolated scene-component integration; the player's active hunt was not ended.\n");
        }

        static bool AcceptsInput(HuntingCaptureInput input)
            => (bool)typeof(HuntingCaptureInput).GetProperty("AcceptsPlayerInput", Private).GetValue(input);

        static void Write(string filename, List<string> checks, string scope)
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, filename), "PASS: " + checks.Count + " checks\n" + scope + string.Join("\n", checks) + "\n");
            Debug.Log("[Hunting][Session] PASS: " + checks.Count + " checks. " + filename);
        }
    }
}

