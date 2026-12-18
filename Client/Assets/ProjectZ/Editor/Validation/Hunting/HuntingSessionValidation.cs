using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using ProjectZ.MapAuthoring;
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

            var hours = new System.Random(12345);
            var seen = new HashSet<int>();
            for (int trial = 0; trial < 512; ++trial)
            {
                if (HuntingSessionTimeline.DrawDepartureHour(true, hours) != 12)
                    throw new InvalidOperationException("First hunt must always start at noon.");
                seen.Add(HuntingSessionTimeline.DrawDepartureHour(false, hours));
            }
            Check(seen.SetEquals(Enumerable.Range(0, 20)) &&
                seen.All(h => HuntingSessionTimeline.DeadlineFor(h) == h + 3),
                "First hunt starts at noon; regular hunts draw from all 20 complete three-hour windows.");

            foreach (var row in new[] { (0d, 3d), (6d, 9d), (8d, 11d), (12d, 15d), (19d, 22d), (20d, 22d), (21.5d, 22d) })
                Check(Near(HuntingSessionTimeline.DeadlineFor(row.Item1), row.Item2), "Game departure/deadline boundary " + row.Item1);
            Check(Near(HuntingSessionTimeline.DeadlineFor(8.008d), 11d), "Game deadline uses whole departure minutes.");

            var clock = new HuntingSessionTimeline();
            Check(clock.Phase == HuntingSessionPhase.Preparing && clock.Advance(100) == 0,
                "Preparation does not consume hunt time.");
            Check(!clock.End(HuntingEndReason.Returned), "Return cannot finish an unstarted hunt.");
            foreach (double hour in new[] { -1d, 22d, 23.9d, double.NaN, double.PositiveInfinity })
                Check(!clock.Start(hour, 22), "Invalid/closed departure rejected: " + hour);
            Check(!HuntingSessionTimeline.CanDepart(1, 25) && !HuntingSessionTimeline.CanDepart(0, double.NaN),
                "Invalid closing configurations rejected.");
            Check(clock.Start(12, 22) && Near(clock.RemainingMinutes, 180), "Noon departure ends at 15:00 after three game hours.");
            Check(!clock.Start(13, 22), "Repeated Start cannot reset a running deadline.");
            Check(Near(clock.Advance(60), 60) && Near(clock.CurrentHour, 13) && Near(clock.RemainingMinutes, 120),
                "The game calendar advances one game hour each real minute.");
            foreach (double invalid in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
                Check(clock.Advance(invalid) == 0 && Near(clock.CurrentHour, 13), "Invalid/zero delta is ignored: " + invalid);

            Check(Near(clock.Advance(1000), 120) && Near(clock.CurrentHour, 15),
                "Long frame is clamped exactly to closing; overshoot is not applied.");
            Check(clock.Phase == HuntingSessionPhase.Finished && clock.EndReason == HuntingEndReason.Deadline
                && clock.RemainingMinutes == 0, "Deadline transitions to finished exactly once.");
            Check(!clock.End(HuntingEndReason.Returned) && clock.Advance(1) == 0
                && clock.EndReason == HuntingEndReason.Deadline, "Finished hunt cannot advance or replace its end reason.");

            var manual = new HuntingSessionTimeline();
            Check(manual.Start(8, 22), "Morning departure opens.");
            manual.Advance(30);
            Check(manual.End(HuntingEndReason.Returned) && Near(manual.CurrentHour, 8.5)
                && Near(manual.RemainingMinutes, 150), "Manual return keeps actual elapsed time instead of jumping to closing.");

            foreach (int fps in new[] { 30, 60, 120, 144 })
            {
                var trace = new HuntingSessionTimeline(); trace.Start(12, 22);
                int frames = 0;
                while (trace.Phase == HuntingSessionPhase.Hunting && frames <= 210 * fps)
                { trace.Advance(1d / fps); frames++; }
                Check(trace.EndReason == HuntingEndReason.Deadline && Near(trace.CurrentHour, 15)
                    && Math.Abs(frames / (double)fps - 180) <= 1d / fps + 1e-6,
                    fps + " FPS closes at the same 180-second deadline.");
            }
            var midnight = new HuntingSessionTimeline(); midnight.Start(23.5, 24);
            midnight.Advance(179);
            Check(midnight.Phase == HuntingSessionPhase.Hunting && Near(midnight.RemainingSeconds, 1), "Late starts still get all three minutes.");
            midnight.Advance(1);
            Check(midnight.CurrentHour == 24 && midnight.RemainingMinutes == 0, "Configurable midnight deadline has no negative remaining time.");

            ValidateArchive(Check);
            Write("HuntingSession_Validation.txt", checks,
                "Scope: ProjectZ session contracts, time conversion, transitions and persistent catch storage.\n"
                + "Project Z uses 180 active seconds up to 180 game minutes.\n");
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

        public static void ValidateCaptureUpgrades(ZooMap map, ZooSpecies species, string path)
        {
            void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Capture limit: " + message);
            }

            const long unit = 36000L;
            var store = new ZooStore(path, species, map.GetHabitats());
            store.Load();
            Check(store.Data.CaptureLimit == 2, "new park starts with two slots");
            var old = JObject.Parse(File.ReadAllText(path));
            old.Remove("customPark");
            ((JArray)old["animals"]).Add(JObject.Parse(JsonUtility.ToJson(species.Starter())));
            ((JObject)old["hunting"]).Remove("captureUpgrades");
            File.WriteAllText(path, old.ToString());
            store.Load();
            Check(!store.Recovered && !store.Data.customPark && store.Data.CaptureLimit == 2 && HuntingShop.ReadOwned(path).CaptureLimit == 2,
                "a save without an upgrade count retains the two starting slots");

            store.Data.diamonds = 37;
            long balance = 200 * unit + 123;
            foreach (var (level, price) in new[] { (2, 30), (3, 60), (4, 100) })
            {
                var data = store.Data;
                data.goldUnits = balance;
                Check(data.CaptureUpgradeLevel == level && data.CaptureUpgradePrice == price &&
                    !data.CaptureUpgradeUnlocked && !store.UpgradeCaptureLimit() && data.goldUnits == balance,
                    "gold alone cannot bypass zoo level " + level);
                data.zooLevel = level;
                data.goldUnits = price * unit - 1;
                Check(data.CaptureUpgradeUnlocked && !store.UpgradeCaptureLimit() && data.CaptureLimit == level &&
                    data.goldUnits == price * unit - 1, "an unlocked upgrade still requires full payment");
                data.goldUnits = balance;
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.UpgradeCaptureLimit() && data.CaptureLimit == level && data.goldUnits == balance,
                        "a failed save restores both slots and gold");
                Check(store.UpgradeCaptureLimit(), "purchase at zoo level " + level);
                balance -= price * unit;
                var inventory = HuntingShop.ReadOwned(path);
                Check(inventory.CaptureLimit == level + 1 && inventory.LatestGround == 0, "departure reads purchased slots");
                store.Load();
                Check(!store.Recovered && store.Data.CaptureLimit == level + 1 && store.Data.goldUnits == balance && store.Data.diamonds == 37,
                    "the park retains the purchased limit and exact balance");
            }
            store.Data.zooLevel = 10;
            store.Data.goldUnits = 1000 * unit;
            Check(!store.Data.CaptureUpgradeUnlocked && store.Data.CaptureUpgradeLevel == 0 &&
                store.Data.CaptureUpgradePrice == 0 && !store.UpgradeCaptureLimit() && store.Data.Gold == 1000,
                "even a rich high-level park cannot buy a sixth slot");
            var bait = HuntingShop.Item(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat);
            store.Data.goldUnits = balance;
            Check(store.Data.hunting.Count(bait) == 0 && store.PurchaseHunting(bait.Key),
                "no free bait after upgrading, buy one for the field save");
            balance -= bait.Price * unit;
            var field = HuntingShop.ReadOwned(path);
            var fixture = new GameObject("CaptureLimitChecks") { hideFlags = HideFlags.HideAndDontSave };
            fixture.SetActive(false);
            try
            {
                var capture = fixture.AddComponent<HuntingRopeCapture>();
                var inventory = typeof(HuntingRopeCapture).GetProperty("Inventory", Private);
                inventory.SetValue(capture, field);
                Check(capture.RemainingCaptureCapacity == 5, "the field controller receives purchased slots");
                capture.LockCaptureCapacity();
                inventory.SetValue(capture, new HuntingInventory());
                Check(capture.CaptureCapacity == 5, "departure freezes this trip's limit");
                var records = (List<HuntingRopeCapture.CaptureRecord>)capture.Collected;
                for (int i = 1; i <= 5; ++i)
                {
                    records.Add(new HuntingRopeCapture.CaptureRecord { capacityCost = 12 + i });
                    Check(capture.RemainingCaptureCapacity == 5 - i, "each animal counts once regardless of old weight");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
            Check(field.Count(bait) == 1 && field.TrySpend(bait.Tool, bait.Variant), "field inventory save");
            store.Load();
            Check(!store.Recovered && store.Data.hunting.Count(bait) == 0 && store.Data.CaptureLimit == 5 &&
                store.Data.goldUnits == balance && store.Data.diamonds == 37,
                "field saves preserve all upgrades");
            var trip = new HuntingCaptureArchive.Hunt { id = "five", animals = new() };
            for (int i = 0; i < 5; ++i)
                trip.animals.Add(new HuntingCaptureArchive.Animal { animalId = "nds_013", capacityCost = 1 });
            var archive = new HuntingCaptureArchive.Document { version = 1, hunts = new() { trip } };
            Check(store.Import(archive, out int skipped) && skipped == 0, "five animals arrive together");
            store.Load();
            Check(!store.Recovered && store.Data.CaptureLimit == 5 && store.Import(archive, out _) &&
                store.Data.animals.Count(a => a.huntId == trip.id && a.captureIndex >= 0 && a.captureIndex < 5 && a.pending) == 5, "return receipts survive reload without duplication");
            Debug.Log("ZL_CAPTURE_LIMIT PASS | two starting slots, levels 2–4, gold, rollback, persistence, five returns");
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
                Time.timeScale = 1;
                var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
                foreach (int limit in new[] { 2, 5 })
                {
                    using var trip = new HuntingSeasonalSpawnValidation.DepartureFixture(spawner);
                    var owned = new HuntingInventory();
                    typeof(HuntingInventory).GetField("captureUpgrades", Private).SetValue(owned, limit - 2);
                    typeof(HuntingRopeCapture).GetProperty("Inventory", Private).SetValue(trip.capture, owned);
                    Check(trip.session.StartHunt() && trip.capture.CaptureCapacity == limit, "Trip uses " + limit + " slots");
                    var records = (List<HuntingRopeCapture.CaptureRecord>)trip.capture.Collected;
                    var captured = (Action<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture)
                        .GetField("Captured", Private).GetValue(trip.capture);
                    for (int i = 0; i < limit; ++i)
                    {
                        Check(trip.session.Phase == HuntingSessionPhase.Hunting, "Hunting stays open with a free slot");
                        records.Add(new HuntingRopeCapture.CaptureRecord { animalId = "animal_rabbit", capacityCost = 1 });
                        captured.Invoke(records[i]);
                    }
                    Check(trip.session.Phase == HuntingSessionPhase.Finished && Time.timeScale == 0 &&
                        trip.session.EndReason == HuntingEndReason.CapacityFull && !trip.session.Restart() &&
                        !trip.session.EndHunt(), "Final capture immediately requires a zoo return");
                }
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
                float assignedHour = session.DepartureHour;
                Check(assignedHour >= 0 && assignedHour <= 19 && assignedHour == Mathf.Floor(assignedHour)
                    && session.DeadlineHour == assignedHour + 3, "Preparing has a complete assigned three-hour window.");
                session.Advance(100);
                Check(Mathf.Approximately(cycle.hour, assignedHour), "Preparation freezes the actual scene clock.");
                Check(capture.CaptureCapacity == 2 && capture.RemainingCaptureCapacity == 2 && session.StartHunt(),
                    "A trip without upgrades starts with two free slots.");
                Check(AcceptsInput(input), "Departure enables capture input.");
                Check(capture.CaptureCapacity == 2 && capture.CaptureCapacityLocked && capture.IsLoadoutLocked,
                    "Departure locks both capacity and equipment.");
                Time.timeScale = 0; session.Advance(100); Time.timeScale = 1;
                cycle.timeRunning = false;
                session.Advance(100);
                cycle.timeRunning = true;
                Check(Mathf.Approximately(cycle.hour, assignedHour) && session.RemainingSeconds == 180, "Paused sessions consume no hunt time.");
                session.Advance(60);
                Check(Mathf.Approximately(cycle.hour, assignedHour + 1) && Math.Abs(session.RemainingSeconds - 120) < .001,
                    "One real minute advances the scene clock one hour.");
                session.Advance(119.5f);
                Check(session.Phase == HuntingSessionPhase.Hunting && session.RemainingSeconds == .5, "Last partial second is playable.");
                session.Advance(1000);
                Check(session.Phase == HuntingSessionPhase.Finished && session.EndReason == HuntingEndReason.Deadline
                    && Mathf.Approximately(cycle.hour, assignedHour + 3) && session.RemainingSeconds == 0 && !session.Restart(), "Deadline ends actual session without advancing beyond closing.");
                Check(events == 2 && !session.EndHunt(), "Start and finish each emit one transition; repeated return is ignored.");
                Check(!input.IsPointerCaptured && !capture.IsPulling, "Ending clears input and rope ownership.");
                Check(!AcceptsInput(input) && !input.EndPointer(Vector2.zero),
                    "Results reject direct pointer input and late release events.");
                Check(session.TrySaveCatch() && session.SaveError == null, "Empty validation catch finishes without a player save write.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
                Time.timeScale = previousScale;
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

