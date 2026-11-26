using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(-200), DisallowMultipleComponent, RequireComponent(typeof(HuntingDayNightCycle))]
    public sealed class HuntingSession : MonoBehaviour
    {
        [SerializeField] HuntingRopeCapture capture;
        [SerializeField] bool saveReturnedAnimals = true;

        readonly HuntingSessionTimeline timeline = new HuntingSessionTimeline();
        HuntingDayNightCycle clock;
        HuntingCaptureInput input;
        string sessionId;
        bool catchSaved, restarting, pausedAtResults;
        float previousTimeScale;

        public HuntingSessionPhase Phase => timeline.Phase;
        public HuntingEndReason EndReason => timeline.EndReason;
        public float DepartureHour => Phase == HuntingSessionPhase.Preparing ? clock != null ? clock.hour : 0 : (float)timeline.DepartureHour;
        public float ClosingHour => (float)HuntingSessionTimeline.ClosingHour;
        public float DeadlineHour => Phase == HuntingSessionPhase.Preparing
            ? (float)HuntingSessionTimeline.DeadlineFor(DepartureHour) : (float)timeline.DeadlineHour;
        public double RemainingMinutes => Phase == HuntingSessionPhase.Preparing
            ? HuntingSessionTimeline.CanDepart(DepartureHour, DeadlineHour) ? (DeadlineHour - DepartureHour) * 60d : 0
            : timeline.RemainingMinutes;
        public double RemainingSeconds => clock != null ? RemainingMinutes * Math.Max(30d, clock.dayLengthSeconds) / 1440d : 0;
        public bool CanStart => isActiveAndEnabled && Phase == HuntingSessionPhase.Preparing && clock != null
            && capture != null && capture.isActiveAndEnabled && HuntingSessionTimeline.CanDepart(clock.hour, ClosingHour);
        public string SaveError { get; private set; }
        public string ArchivePath => Path.Combine(Application.persistentDataPath, "ProjectZ", "HuntingCaptures.json");
        public event Action<HuntingSessionPhase> PhaseChanged;

        void Awake()
        {
            clock = GetComponent<HuntingDayNightCycle>();
            if (capture == null) capture = FindFirstObjectByType<HuntingRopeCapture>();
            input = capture != null ? capture.GetComponent<HuntingCaptureInput>() : null;
        }

        public bool StartHunt()
        {
            if (!CanStart || Time.timeScale <= 0 || !timeline.Start(clock.hour, ClosingHour)) return false;
            sessionId = Guid.NewGuid().ToString("N");
            catchSaved = false;
            SaveError = null;
            input?.CancelPointer();
            capture.LockCaptureCapacity();
            capture.LockLoadout();
            clock.timeRunning = true;
            PhaseChanged?.Invoke(Phase);
            return true;
        }

        public void Advance(float seconds)
        {
            if (Phase != HuntingSessionPhase.Hunting || clock == null || Time.timeScale <= 0) return;
            double usedSeconds = timeline.Advance(seconds, clock.dayLengthSeconds);
            if (usedSeconds <= 0) return;
            clock.AdvanceToHour((float)timeline.CurrentHour, (float)usedSeconds);
            if (Phase == HuntingSessionPhase.Finished) Finish();
        }

        public bool EndHunt()
        {
            if (!timeline.End(HuntingEndReason.Returned)) return false;
            Finish();
            return true;
        }

        void Finish()
        {
            input?.CancelPointer();
            if (capture != null)
            {
                capture.Guns?.CancelPending();
                capture.CancelPlacement();
                capture.ReleaseRope();
                capture.FieldGear?.ClearPlacedItems();
            }
            TrySaveCatch();
            previousTimeScale = Time.timeScale;
            pausedAtResults = true;
            Time.timeScale = 0f;
            PhaseChanged?.Invoke(Phase);
        }

        // Idempotent per hunt. Save failure leaves the current result available,
        // and Restart refuses to discard the only in-memory copy.
        public bool TrySaveCatch()
        {
            if (Phase != HuntingSessionPhase.Finished) return false;
            if (catchSaved || !saveReturnedAnimals || capture == null || capture.Collected.Count == 0)
            { catchSaved = true; SaveError = null; return true; }
            if (string.IsNullOrEmpty(sessionId)) return false;
            try
            {
                new HuntingCaptureArchive(ArchivePath).Append(sessionId, gameObject.scene.name, EndReason, capture.Collected);
                catchSaved = true; SaveError = null;
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                || error is ArgumentException || error is NotSupportedException)
            {
                SaveError = error.Message;
                Debug.LogError("[Hunting][Save] Catch retained in the results screen: " + SaveError, this);
                return false;
            }
        }

        public bool Restart()
        {
            if (Phase != HuntingSessionPhase.Finished || restarting || !TrySaveCatch()) return false;
            var current = gameObject.scene;
            if (!current.IsValid() || string.IsNullOrEmpty(current.path)) return false;
            AsyncOperation operation;
            try
            {
#if UNITY_EDITOR
                operation = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    current.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
                if (!Application.CanStreamedLevelBeLoaded(current.path)) return false;
                operation = SceneManager.LoadSceneAsync(current.path, LoadSceneMode.Single);
#endif
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
            {
                Debug.LogError("[Hunting][Restart] " + error.Message, this);
                return false;
            }
            restarting = operation != null;
            return restarting;
        }

        void OnDisable()
        {
            if (!pausedAtResults) return;
            if (Time.timeScale == 0f) Time.timeScale = previousTimeScale;
            pausedAtResults = false;
        }
    }

    // ProjectZ persistence, not a replica of the NDS save-file format.
    public sealed class HuntingCaptureArchive
    {
        [Serializable] public sealed class Animal
        {
            public string animalId, name;
            public WildlifeHabitat habitat;
            public int capacityCost;
        }
        [Serializable] public sealed class Hunt
        {
            public string id, scene, endedUtc, reason;
            public List<Animal> animals;
        }
        [Serializable] public sealed class Document
        {
            public int version;
            public List<Hunt> hunts;
        }

        readonly string path;
        public HuntingCaptureArchive(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("An archive path is required.", nameof(path));
            this.path = Path.GetFullPath(path);
        }

        public Document Read() => Read(out _);

        Document Read(out bool recoveredFromBackup)
        {
            recoveredFromBackup = false;
            if (!File.Exists(path))
            {
                if (!File.Exists(path + ".backup")) return new Document { version = 1, hunts = new List<Hunt>() };
                recoveredFromBackup = true;
                return ReadFile(path + ".backup");
            }
            try { return ReadFile(path); }
            catch (Exception error) when (error is ArgumentException || error is InvalidDataException)
            {
                if (File.Exists(path + ".backup"))
                {
                    recoveredFromBackup = true;
                    return ReadFile(path + ".backup");
                }
                throw new InvalidDataException("Capture archive is invalid; the existing file was left intact.", error);
            }
        }

        static Document ReadFile(string filename)
        {
            Document data;
            try { data = JsonConvert.DeserializeObject<Document>(File.ReadAllText(filename)); }
            catch (JsonException error) { throw new InvalidDataException("Invalid capture archive JSON.", error); }
            if (data == null || data.version != 1 || data.hunts == null)
                throw new InvalidDataException("Unsupported capture archive.");
            var ids = new HashSet<string>();
            foreach (var hunt in data.hunts)
            {
                if (hunt == null || string.IsNullOrWhiteSpace(hunt.id) || !ids.Add(hunt.id) || hunt.animals == null)
                    throw new InvalidDataException("Invalid or duplicate hunt record.");
                foreach (var animal in hunt.animals)
                    if (animal == null || string.IsNullOrWhiteSpace(animal.animalId) || animal.capacityCost < 0)
                        throw new InvalidDataException("Invalid captured animal record.");
            }
            return data;
        }

        public bool Append(string sessionId, string scene, HuntingEndReason reason, IReadOnlyList<HuntingRopeCapture.CaptureRecord> records)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) throw new ArgumentException("A hunt identifier is required.", nameof(sessionId));
            if (records == null) throw new ArgumentNullException(nameof(records));
            var data = Read(out bool recoveredFromBackup);
            if (data.hunts.Exists(hunt => hunt.id == sessionId)) return false;
            var animals = new List<Animal>(records.Count);
            foreach (var record in records)
            {
                if (record == null || string.IsNullOrWhiteSpace(record.animalId) || record.capacityCost < 0)
                    throw new InvalidDataException("Invalid catch; save aborted without replacing the archive.");
                animals.Add(new Animal { animalId = record.animalId, name = record.name, habitat = record.habitat, capacityCost = record.capacityCost });
            }
            data.hunts.Add(new Hunt { id = sessionId, scene = scene, reason = reason.ToString(), endedUtc = DateTime.UtcNow.ToString("O"), animals = animals });
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonConvert.SerializeObject(data, Formatting.Indented));
                ReadFile(temporary);
                // Preserve the last-good backup after recovering a corrupt primary.
                if (File.Exists(path)) File.Replace(temporary, path, recoveredFromBackup ? null : path + ".backup");
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return true;
        }
    }
}

