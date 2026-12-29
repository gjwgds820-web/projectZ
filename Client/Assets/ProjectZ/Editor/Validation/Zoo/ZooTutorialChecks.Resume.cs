using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace ProjectZ.MapEdit.Editor
{
    public static partial class ZooTutorialChecks
    {
        const string WithResume = Key + ".Resume";
        public static void RunWithResume() => Start(false, true);

        static void CheckFieldData()
        {
            var survey = typeof(HuntingSession).Assembly.GetType("ProjectZ.MapEdit.HuntingSurvey");
            var roster = (Func<int,long,string[]>)Delegate.CreateDelegate(typeof(Func<int,long,string[]>),
                survey.GetMethod("Roster", BindingFlags.Static | BindingFlags.NonPublic));
            var encounters = HuntingGroundTable.Load();
            for (int season = 0; season < 4; season++)
            for (int variant = 0; variant < 6; variant++)
            {
                long minute = (long)season * NdsEncounterRules.DaysPerSeason * 1440 + ((variant & 1) == 0 ? 720 : 1320);
                var row = encounters.For(variant, minute);
                var actual = roster(variant, minute);
                var expected = row.Entries.Select(e => e.Model).ToArray();
                Check(actual.Length == expected.Length && actual.Length > 0 &&
                    actual.All(s => ZooPortraits.Number(s) > 0 && expected.Contains(s)), "roster for " + variant + "/" + season);
            }
            var bag = new HuntingInventory();
            int writes = 0;
            var type = bag.GetType();
            type.GetField("parkClock", Private).SetValue(bag, new ZooVisits());
            type.GetField("persist", Private).SetValue(bag, (Func<bool>)(() => { writes++; return true; }));
            void Advance(double seconds) => type.GetMethod("AdvanceParkClock",Private).Invoke(bag, new object[] { seconds });
            bool Due() => (bool)type.GetProperty("ClockSaveDue",Private).GetValue(bag);
            Advance(19);
            type.GetMethod("SaveParkClock",Private).Invoke(bag,null);
            Advance(1);
            Check(!Due() && writes == 1,"no duplicate periodic flush immediately after a durable write");
            Advance(19);
            Check(Due(),"checkpoint still due after 20 more seconds");
            Debug.Log("ZL_FIELD_DATA PASS | 24 location/season/time rosters and checkpoint coalescing");
        }

        static void CaptureForResume(HuntingSession session)
        {
            // Keep the elapsed time below the periodic checkpoint. Only bypass the
            // animal's combat state. Selection, collection and persistence are real.
            session.Advance(8.5f);
            var capture = Find<HuntingRopeCapture>();
            var target = Find<HuntingWildlifeSpawner>().Spawned
                .First(a => a.isActiveAndEnabled && !a.IsHidden).GetComponent<HuntingCaptureTarget>();
            typeof(HuntingCaptureTarget).GetMethod("EnterNativeReadyState", Private).Invoke(target, null);
            capture.SelectTool(HuntingCaptureTool.Hand);
            string stage = Path.Combine(SessionState.GetString(Preview, ""), "ZooMain.json.tmp");
            using (File.Open(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                Check(!capture.TryCollect(target.Agent) && target.IsReadyForCollection &&
                    !target.IsCollected && capture.Collected.Count == 0, "failed write preserves the catchable actor");
            Check(target.IsReadyForCollection, "animal remains ready for the retry");
            long started = Stopwatch.GetTimestamp();
            bool success = capture.TryCollect(target.Agent);
            double elapsed = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
            Check(success &&
                session.Phase == HuntingSessionPhase.Hunting && capture.RemainingCaptureCapacity == 1,
                "ordinary trip collected one animal through the hand tool");
            Debug.Log(FormattableString.Invariant($"ZL_HUNT_PERF TryCollect success_ms={elapsed:F3} n=1 after_write_retry=true"));
            Check(capture.Collected.Single().personality == target.Personality && target.Personality != ZooPersonality.Unset &&
                !Visible("Hunt return", "Review captures") && !Visible("Care journal", "Adoption"),
                "capture keeps the animal's trait without presenting an in-field placement decision");
            Debug.Log("ZL_HUNT_WRITE_RETRY PASS | storage unavailable, animal retained, same tap retried once");
        }

        static IEnumerable ResumeSavedHunt(HuntingSession session, IEnumerable reloadPark)
        {
            // Inspect the file synchronously in the capture frame, before requesting
            // scene teardown or invoking any pause, exit or checkpoint callbacks.
            var capture = Find<HuntingRopeCapture>();
            string id = Field<string>(session, "sessionId");
            var record = capture.Collected.Single();
            int ground = session.SelectedGround;
            int seed = Find<HuntingWildlifeSpawner>().SessionSeed;
            var order = Find<HuntingWildlifeSpawner>().Spawned.Select(a => a.animalId).ToArray();
            int equipped = capture.EquippedItemCount;
            double remaining = session.RemainingSeconds;
            string save = Path.Combine(SessionState.GetString(Preview, ""), "ZooMain.json");
            var trip = JObject.Parse(File.ReadAllText(save))["hunting"]?["activeHunt"];
            Check(trip != null && (string)trip["id"] == id && trip["animals"] is JArray catches &&
                catches.Count == 1 && (string)catches[0]["animalId"] == record.animalId &&
                (int)catches[0]["spawnIndex"] == record.spawnIndex &&
                (int)catches[0]["personality"] == (int)record.personality &&
                Math.Abs((double)trip["elapsedSeconds"] + remaining - HuntingSessionTimeline.DurationSeconds) < .001,
                "catch and current clock are on disk before a checkpoint or scene change");
            Check(!new HuntingCaptureArchive(session.ArchivePath).Read().hunts.Any(h => h.id == id),
                "unfinished hunt is not a park arrival");
            Debug.Log($"ZL_RESUME immediate write | first={session.IsFirstHunt} remaining={remaining:F3}");
            if (!session.IsFirstHunt)
            {
                Check(trip["fieldHerds"] is JArray groups && groups.Count > 0 &&
                    groups.Sum(g => (int)g["count"]) == order.Length, "persisted field group composition");
                MeasureHuntSave(save);
            }

            // Loading the park as a single scene drops all field objects. Clear
            // the retained park bridge as a cold application launch would.
            typeof(HuntingSession).Assembly.GetType("ProjectZ.MapEdit.ZooTravel", true)
                .GetMethod("ResetDestination", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            foreach (var step in reloadPark) yield return step;
            Check(!session && !capture && !Snapshot().animals.Any(a => a.huntId == id),
                "fresh park did not import a partial catch");
            while (!Visible("Resume hunt", "Continue hunt"))
            {
                // A paying ferry can arrive while the park scene is being reloaded.
                // Acknowledge any real offline receipt before resuming the hunt.
                var receipt = Visible("Offline earnings", "Close offline");
                if (receipt) Press(receipt);
                yield return null;
            }
            yield return "Resume hunt/Continue hunt";
            while (SceneManager.GetSceneByPath(HuntLoadingScene.Path).isLoaded || !Find<HuntingSession>())
                yield return null;
            yield return null;
            var resumed = Find<HuntingSession>();
            var restored = Find<HuntingRopeCapture>();
            var population = Find<HuntingWildlifeSpawner>();
            Check(order.SequenceEqual(population.Spawned.Select(a => a.animalId)), "same complete roster after reload");
            Check(resumed.Phase == HuntingSessionPhase.Hunting && Field<string>(resumed, "sessionId") == id &&
                resumed.SelectedGround == ground && restored.IsLoadoutLocked && restored.EquippedItemCount == equipped,
                "auto-started the original trip with its locked equipment");
            Check(resumed.RemainingSeconds <= remaining + .001 &&
                remaining - resumed.RemainingSeconds <= 1 + Time.unscaledDeltaTime,
                $"hunt clock restored from {remaining:F3} to {resumed.RemainingSeconds:F3}");
            var actual = restored.Collected.Single();
            var caught = population.Spawned[record.spawnIndex];
            Check(restored.RemainingCaptureCapacity == 1 && actual.spawnIndex == record.spawnIndex &&
                actual.personality == record.personality &&
                actual.animalId == record.animalId && actual.rarity == record.rarity && population.SessionSeed == seed &&
                caught.GetComponent<HuntingCaptureTarget>().IsCollected && !caught.gameObject.activeSelf,
                "same seeded animal occupies one slot and cannot be caught again");
        }

        // Isolate serialization + durable replacement from visitor ticks, UI, and capture
        // effects. Compare the same detached park with only the active trip toggled.
        static void MeasureHuntSave(string save)
        {
            const int warmups = 4, samples = 31;
            var json = File.ReadAllText(save);
            var park = JsonUtility.FromJson<ZooState>(json);
            var field = typeof(HuntingInventory).GetField("activeHunt", Private);
            var active = field.GetValue(park.hunting);
            Check(active != null, "performance sample includes an active hunt");
            var publish = (Action<string, string, bool>)Delegate.CreateDelegate(typeof(Action<string, string, bool>),
                typeof(ZooStore).GetMethod("Publish", BindingFlags.Static | BindingFlags.NonPublic));
            string target = Path.Combine(Path.GetDirectoryName(save), "HuntTiming-" + Guid.NewGuid().ToString("N") + ".json");
            int bytes = Encoding.UTF8.GetByteCount(JsonUtility.ToJson(active));
            Debug.Log($"ZL_HUNT_PERF editor snapshot_bytes={new FileInfo(save).Length} active_bytes={bytes} warmups={warmups} samples_per_case={samples}");

            void Compare(string label)
            {
                var sizes = new int[2];
                var totals = new[] { new double[samples], new double[samples] };
                var encoding = new[] { new double[samples], new double[samples] };
                var writing = new[] { new double[samples], new double[samples] };
                // Reverse the pair order on alternate iterations to reduce order bias.
                for (int i = -warmups; i < samples; i++)
                for (int step = 0; step < 2; step++)
                {
                    int mode = (i + step) & 1;
                    field.SetValue(park.hunting, mode == 0 ? null : active);
                    long first = Stopwatch.GetTimestamp();
                    string snapshot = JsonUtility.ToJson(park);
                    long second = Stopwatch.GetTimestamp();
                    publish(target, snapshot, false);
                    long last = Stopwatch.GetTimestamp();
                    if (i < 0) continue;
                    totals[mode][i] = (last - first) * 1000d / Stopwatch.Frequency;
                    encoding[mode][i] = (second - first) * 1000d / Stopwatch.Frequency;
                    writing[mode][i] = (last - second) * 1000d / Stopwatch.Frequency;
                    if (i == 0) sizes[mode] = Encoding.UTF8.GetByteCount(snapshot);
                }
                for (int mode = 0; mode < 2; mode++)
                {
                    Array.Sort(totals[mode]);
                    Array.Sort(encoding[mode]);
                    Array.Sort(writing[mode]);
                    const int p50 = samples / 2;
                    int p95 = (int)Math.Ceiling(.95 * samples) - 1;
                    Debug.Log(FormattableString.Invariant($"ZL_HUNT_PERF {label} active={mode} animals={park.animals.Count} departures={park.departures.Count} bytes={sizes[mode]} total_p50_ms={totals[mode][p50]:F3} total_p95_ms={totals[mode][p95]:F3} json_p50_ms={encoding[mode][p50]:F3} json_p95_ms={encoding[mode][p95]:F3} publish_p50_ms={writing[mode][p50]:F3} publish_p95_ms={writing[mode][p95]:F3}"));
                }
                Debug.Log(FormattableString.Invariant($"ZL_HUNT_PERF {label} active_bytes={bytes} active_share_pct={100d * bytes / sizes[1]:F3} extra_bytes={sizes[1] - sizes[0]} extra_share_pct={100d * (sizes[1] - sizes[0]) / sizes[1]:F3}"));
            }

            try
            {
                Compare("ordinary");
                // Size-only stress fixture. These records never enter the actual park.
                var resident = JsonUtility.ToJson(park.animals.First(a => a.Exhibited));
                var departed = JsonUtility.ToJson(park.departures.First());
                while (park.animals.Count < 65)
                {
                    var animal = JsonUtility.FromJson<ZooAnimal>(resident);
                    animal.id = Guid.NewGuid().ToString("N");
                    animal.huntId = Guid.NewGuid().ToString("N");
                    park.animals.Add(animal);
                }
                while (park.departures.Count < 500)
                {
                    var receipt = JsonUtility.FromJson<ZooDeparture>(departed);
                    receipt.animalId = Guid.NewGuid().ToString("N");
                    receipt.huntId = Guid.NewGuid().ToString("N");
                    park.departures.Add(receipt);
                }
                Compare("synthetic_size_only");
            }
            finally
            {
                File.Delete(target + ".tmp");
                File.Delete(target + ".bak");
                File.Delete(target);
            }
        }

        static void CheckArrivalReview(ZooMapView park, ZooAnimal animal, ZooPersonality personality)
        {
            string subtitle = Field<Text>(park, "subtitle").text;
            string heading = Field<Text>(park, "subheading").text;
            Check(animal.pending && animal.Personality == personality && personality != ZooPersonality.Unset &&
                (subtitle.Contains("성격") || subtitle.Contains("Trait")) &&
                (heading.Contains(ZooGrades.Label(animal.rarity, true)) || heading.Contains(ZooGrades.Label(animal.rarity, false))) &&
                (heading.Contains(animal.Female ? "암컷" : "수컷") || heading.Contains(animal.Female ? "Female" : "Male")),
                "arrival review shows the saved individual, grade, sex and personality");
            Check(Visible("Journal body", "Primary") && Visible("Journal body", "Second") &&
                Visible("Care journal", "Adoption") && !Visible("Hunt return", "Review captures"),
                "placement, shelter and adoption accessible after acknowledging a return");
        }
    }
}
