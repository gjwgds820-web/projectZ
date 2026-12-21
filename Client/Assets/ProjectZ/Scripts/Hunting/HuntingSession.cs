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

        HuntingSessionTimeline timeline = new HuntingSessionTimeline();
        internal ZooStore DepartureStore => park ? park.OperatingStore : null;
        HuntingDayNightCycle clock;
        HuntingCaptureInput input;
        HuntingDestinationView destination;
        ZooMapView park;
        string sessionId;
        bool catchSaved, restarting, pausedBySession, calendarLoadFailed, starting;
        float previousTimeScale;
        double checkpointIn = 20;

        public HuntingSessionPhase Phase => timeline.Phase;
        internal HuntingInventory Inventory { get; private set; }
        internal FirstHuntRoster Opening { get; private set; }
        public bool IsFirstHunt => Opening != null;
        internal bool FirstRopeEquipped => capture && capture.EquippedItemCount == 1
            && capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha);
        public int SelectedGround { get; private set; }
        public HuntingEndReason EndReason => timeline.EndReason;
        public float DepartureHour => Phase == HuntingSessionPhase.Preparing ? clock != null ? clock.hour : 0 : (float)timeline.DepartureHour;
        // The day/night table and light-lure flag stay tied to the departure time all trip.
        internal int DepartureVariant => SelectedGround + (HuntingDayNightCycle.IsWildlifeSleepHour(DepartureHour) ? 1 : 0);
        public float ClosingHour => (float)HuntingSessionTimeline.ClosingHour;
        public float DeadlineHour => Phase == HuntingSessionPhase.Preparing
            ? (float)HuntingSessionTimeline.DeadlineFor(DepartureHour) : (float)timeline.DeadlineHour;
        public double RemainingMinutes => Phase == HuntingSessionPhase.Preparing
            ? HuntingSessionTimeline.MaximumHuntHours * 60d : timeline.RemainingMinutes;
        public double RemainingSeconds => timeline.RemainingSeconds;
        public bool CanStart => isActiveAndEnabled && !starting && !calendarLoadFailed && Phase == HuntingSessionPhase.Preparing && clock != null
            && capture != null && capture.isActiveAndEnabled && (!IsFirstHunt || FirstRopeEquipped)
            && HuntingSessionTimeline.CanDepart(clock.hour, ClosingHour);
        public string SaveError { get; private set; }
        public string StartError { get; private set; }
#if UNITY_EDITOR
        // Scoped by the explicit scene-reload validator. Never present in a player build.
        internal static string ArchivePathOverrideForValidation;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetValidationArchive() => ArchivePathOverrideForValidation = null;
#endif
        public string ArchivePath => ZooTravel.ArchivePath;
        public event Action<HuntingSessionPhase> PhaseChanged;

        static bool IsArchiveError(Exception error) =>
            error is InvalidDataException || error is IOException || error is UnauthorizedAccessException
            || error is ArgumentException || error is NotSupportedException;

        void Awake()
        {
            clock = GetComponent<HuntingDayNightCycle>();
            if (capture == null) capture = FindFirstObjectByType<HuntingRopeCapture>();
            input = capture != null ? capture.GetComponent<HuntingCaptureInput>() : null;
            if (saveReturnedAnimals)
            {
                try
                {
                    bool firstHunt;
                    park = ZooTravel.ParkForHunt(gameObject.scene);
                    if (park)
                    {
                        var data = park.OperatingStore.Data;
                        firstHunt = data.FirstHunt;
                        Inventory = data.hunting;
                        Inventory.AttachPark(park);
                    }
                    else Inventory = HuntingShop.ReadOwned(ZooTravel.ParkPath, out firstHunt);
                    if (capture != null) capture.Inventory = Inventory;
                    int preferred = ZooTravel.TakeDestination(Inventory.LatestGround);
                    SelectedGround = Inventory.HasGround(preferred) ? preferred : Inventory.LatestGround;
                    var saved = new HuntingCaptureArchive(ArchivePath).Read();
                    // An early return can restart the scene before the zoo has imported the trip.
                    // Preparing, cancelling and retrying a failed departure never consume it.
                    if (firstHunt && saved.hunts.Count == 0)
                    {
                        Opening = FirstHuntRoster.Load();
                        SelectedGround = 0;
                        if (capture) capture.RequireManualLoadout = true;
                    }
#if UNITY_EDITOR
                    // The archive reload fixture must never advance the player's real clock.
                    if (!string.IsNullOrEmpty(ArchivePathOverrideForValidation)) Inventory.parkClock = null;
#endif
                    if (Inventory.parkClock != null) clock.RestoreCalendar(Inventory.DepartureMinutes(saved.totalGameMinutes));
                    else if (saved.totalGameMinutes.HasValue) clock.RestoreCalendar(saved.totalGameMinutes.Value);
                }
                catch (Exception error) when (IsArchiveError(error))
                {
                    calendarLoadFailed = true;
                    SaveError = error.Message;
                    Debug.LogError("[Hunting][Calendar] Existing save could not be read; departure blocked to preserve it: " + SaveError, this);
                    return;
                }
            }
        }

        void Start()
        {
            if (Inventory == null || Inventory.LatestGround == 0) return;
            destination = new HuntingDestinationView(clock, input);
            destination.Apply(SelectedGround);
        }

        void OnDestroy()
        {
            if (capture != null) capture.Captured -= OnCaptured;
            destination?.Dispose();
        }

        public bool TrySelectGround(int mapVariantId)
        {
            if (!isActiveAndEnabled || starting || restarting || Phase != HuntingSessionPhase.Preparing ||
                Inventory == null || !Inventory.HasGround(mapVariantId) || (IsFirstHunt && mapVariantId != 0)) return false;
            if (SelectedGround == mapVariantId) return true;
            SelectedGround = mapVariantId;
            StartError = null;
            destination?.Apply(SelectedGround);
            return true;
        }

        public bool StartHunt() => StartWithAdoptions(Array.Empty<ZooAnimal>());

        internal bool StartWithAdoptions(ZooAnimal[] approved)
        {
            if (!CanStart || Time.timeScale <= 0) return false;
            starting = true;
            StartError = null;
            bool ready = false;
            var participants = new List<HuntingWildlifeSpawner>();
            try
            {
                foreach (var spawner in FindObjectsByType<HuntingWildlifeSpawner>(FindObjectsSortMode.None))
                    if (spawner.IsManagedBy(this)) participants.Add(spawner);
                // This trip has no manual return or timeout. Do not lock its
                // equipment or start its clock without the one guided pair.
                if (IsFirstHunt && participants.Count != 1)
                { StartError = "The first hunt requires one meadow spawner."; return false; }
                long departureMinutes = (long)Math.Floor(clock.PreviewDepartureMinutes + 1e-8);
                foreach (var spawner in participants)
                    if (!spawner.TryPrepareSession(departureMinutes, out string error))
                    { StartError = error; return false; }
                // Activation is also completed while phase/calendar/equipment remain in preparation.
                foreach (var spawner in participants)
                    if (!spawner.TryActivatePrepared(out string error))
                    { StartError = error; return false; }
                var attempt = new HuntingSessionTimeline();
                double previousTime = clock.TotalMinutes;
                if (!clock.StartHunt(attempt))
                { StartError = "The selected departure time is no longer available."; return false; }
                if (park && !park.OperatingStore.AdoptForHunt(approved))
                {
                    clock.RestoreCalendar(previousTime);
                    StartError = "Shelter roster changed or could not be saved.";
                    return false;
                }
                timeline = attempt;
                ready = true;
            }
            catch (Exception error) { StartError = error.Message; return false; }
            finally
            {
                if (!ready) foreach (var spawner in participants) spawner.RollbackPreparedSession();
                starting = false;
            }
            sessionId = Guid.NewGuid().ToString("N");
            catchSaved = false;
            SaveError = null;
            input?.CancelPointer();
            capture.Captured += OnCaptured;
            capture.LockCaptureCapacity();
            capture.LockLoadout();
            if (IsFirstHunt) capture.SelectTool(HuntingCaptureTool.Rope);
            clock.timeRunning = true;
            foreach (var spawner in participants) spawner.CommitPreparedSession();
            PhaseChanged?.Invoke(Phase);
            return true;
        }

        void OnCaptured(HuntingRopeCapture.CaptureRecord record)
        {
            // Paused simulations can stage captures. Only an active hunt can finish
            // here. Advance checks the same limit before consuming the next frame.
            if (isActiveAndEnabled && clock != null && clock.timeRunning && Time.timeScale > 0)
                FinishIfFull();
        }

        bool FinishIfFull()
        {
            if (capture == null || capture.RemainingCaptureCapacity > 0) return false;
            if (timeline.End(HuntingEndReason.CapacityFull)) Finish();
            return true;
        }

        public void Advance(float seconds)
        {
            if (Phase != HuntingSessionPhase.Hunting || clock == null || !clock.timeRunning || Time.timeScale <= 0) return;
            // Keep the simulation and input running while the first two captures
            // are taught. Only the hunt deadline and linked calendars stand still.
            if (FinishIfFull() || IsFirstHunt) return;
            double previousMinutes = timeline.ElapsedMinutes;
            double usedSeconds = timeline.Advance(seconds);
            if (usedSeconds <= 0) return;
            clock.AdvanceGameMinutes(timeline.ElapsedMinutes - previousMinutes, (float)usedSeconds);
            Inventory?.AdvanceParkClock(usedSeconds);
            if (Phase == HuntingSessionPhase.Finished) Finish();
            else if ((checkpointIn -= usedSeconds) <= 0) CheckpointClock();
        }

        void CheckpointClock()
        {
            checkpointIn = 20;
            if (Phase == HuntingSessionPhase.Hunting && Inventory != null && !Inventory.SaveParkClock())
                Debug.LogWarning("Park clock could not be saved. Retrying at the next checkpoint.", this);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) CheckpointClock();
            if (park) park.OfflinePause(paused);
        }
        void OnApplicationFocus(bool focused)
        {
            if (!focused) CheckpointClock();
            if (park) park.OfflineFocus(focused);
        }
        void OnApplicationQuit() => CheckpointClock();

        public bool EndHunt()
        {
            if (IsFirstHunt || !timeline.End(HuntingEndReason.Returned)) return false;
            Finish();
            return true;
        }

        void Finish()
        {
            input?.CancelPointer();
            if (capture != null)
            {
                capture.Captured -= OnCaptured;
                capture.Guns?.CancelPending();
                capture.CancelPlacement();
                capture.ReleaseRope();
                capture.FieldGear?.ClearPlacedItems();
            }
            Pause();
            TrySaveCatch();
            PhaseChanged?.Invoke(Phase);
        }

        // Idempotent per hunt. Save failure leaves the current result available,
        // and Restart refuses to discard the only in-memory copy.
        public bool TrySaveCatch()
        {
            if (Phase != HuntingSessionPhase.Finished) return false;
            if (catchSaved || !saveReturnedAnimals)
            { catchSaved = true; SaveError = null; return true; }
            if (capture == null || clock == null) return false;
            if (string.IsNullOrEmpty(sessionId)) return false;
            try
            {
                if (Inventory != null && !Inventory.SaveParkClock())
                    throw new IOException("Could not save the park clock. Please retry.");
                new HuntingCaptureArchive(ArchivePath).Append(sessionId, gameObject.scene.name, EndReason, capture.Collected, clock.TotalMinutes);
                catchSaved = true; SaveError = null;
                return true;
            }
            catch (Exception error) when (IsArchiveError(error))
            {
                SaveError = error.Message;
                Debug.LogError("[Hunting][Save] Catch retained in the results screen: " + SaveError, this);
                return false;
            }
        }

        public bool ReturnToZoo()
        {
            if (restarting || Phase == HuntingSessionPhase.Hunting ||
                (IsFirstHunt && Phase != HuntingSessionPhase.Finished)) return false;
            if (Phase == HuntingSessionPhase.Finished && (!TrySaveCatch() ||
                (!saveReturnedAnimals && capture != null && capture.Collected.Count > 0))) return false;
            restarting = park ? ZooTravel.LeaveField(gameObject.scene, false) : ZooTravel.Load(ZooTravel.Zoo);
            return restarting;
        }

        public bool Restart()
        {
            if (IsFirstHunt || Phase != HuntingSessionPhase.Finished || EndReason != HuntingEndReason.Returned ||
                restarting || !TrySaveCatch()) return false;
            var current = gameObject.scene;
            if (!current.IsValid() || string.IsNullOrEmpty(current.path)) return false;
            if (park)
            {
                restarting = ZooTravel.LeaveField(current, true);
                if (restarting) ZooTravel.RequestDestination(SelectedGround);
                return restarting;
            }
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
            if (restarting && Inventory != null) ZooTravel.RequestDestination(SelectedGround);
            return restarting;
        }

        internal void ConfirmingReturn(bool visible)
        {
            if (IsFirstHunt || Phase != HuntingSessionPhase.Hunting) return;
            if (visible) Pause();
            else Resume();
        }

        void Pause()
        {
            if (pausedBySession) return;
            previousTimeScale = Time.timeScale;
            pausedBySession = true;
            Time.timeScale = 0f;
        }

        void OnDisable() => Resume();

        void Resume()
        {
            if (!pausedBySession) return;
            if (Time.timeScale == 0f) Time.timeScale = previousTimeScale;
            pausedBySession = false;
        }
    }

    // ProjectZ persistence, not a replica of the NDS save-file format.
    public sealed class HuntingCaptureArchive
    {
        const int CurrentVersion = 1;

        [Serializable] public sealed class Animal
        {
            public string animalId, name;
            public WildlifeHabitat habitat;
            public int capacityCost;
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public ZooRarity rarity;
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
            // Optional field preserves compatibility with version-1 catches saved before calendars.
            public double? totalGameMinutes;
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
            string backup = path + ".backup";
            if (!File.Exists(path))
            {
                if (!File.Exists(backup)) return new Document { version = CurrentVersion, hunts = new List<Hunt>() };
                recoveredFromBackup = true;
                return ReadFile(backup);
            }
            Document primary;
            try { primary = ReadFile(path); }
            catch (InvalidDataException error)
            {
                if (!File.Exists(backup))
                    throw new InvalidDataException("Capture archive is invalid; the existing file was left intact.", error);
                recoveredFromBackup = true;
                return ReadFile(backup);
            }
            // A successful save rotates this file. Reject an incompatible backup
            // before departure, while allowing a healthy primary to replace a broken one.
            if (File.Exists(backup))
            {
                using var reader = File.OpenText(backup);
                try { CheckVersion(reader); }
                catch (JsonException) { /* Damaged backup, primary is valid. */ }
            }
            return primary;
        }

        // Check the top-level version before binding any v1 fields, even if a
        // newer schema changed their types. Normally version is the first field.
        static void CheckVersion(TextReader source)
        {
            using var reader = new JsonTextReader(source);
            while (reader.Read())
            {
                if (reader.Depth != 1 || reader.TokenType != JsonToken.PropertyName) continue;
                if (!string.Equals((string)reader.Value, nameof(Document.version), StringComparison.OrdinalIgnoreCase))
                {
                    reader.Skip();
                    continue;
                }
                if (!reader.Read() || reader.TokenType == JsonToken.Null) break;
                if (!(reader.Value is long version) || version != CurrentVersion)
                    throw new NotSupportedException("Unsupported capture archive version. The file was left intact.");
                return;
            }
            throw new JsonSerializationException("Missing capture archive version.");
        }

        static Document ReadFile(string filename)
        {
            Document data;
            try
            {
                // Keep the version gate in front of v1 binding. Rewind the same
                // file and let a fresh reader handle legacy byte order marks.
                using var file = File.OpenRead(filename);
                using (var version = new StreamReader(file, System.Text.Encoding.UTF8, true, 1024, leaveOpen: true))
                    CheckVersion(version);
                file.Position = 0;
                using var source = new StreamReader(file);
                using var reader = new JsonTextReader(source);
                var serializer = JsonSerializer.CreateDefault();
                serializer.CheckAdditionalContent = true;
                data = serializer.Deserialize<Document>(reader);
            }
            catch (JsonException error) { throw new InvalidDataException("Invalid capture archive data.", error); }
            if (data == null || data.hunts == null)
                throw new InvalidDataException("Missing capture archive hunts.");
            if (data.version != CurrentVersion)
                throw new NotSupportedException("Conflicting capture archive versions.");
            if (data.totalGameMinutes.HasValue)
            {
                try { HuntingCalendar.Validate(data.totalGameMinutes.Value); }
                catch (ArgumentOutOfRangeException error) { throw new InvalidDataException("Invalid saved game calendar.", error); }
            }
            var ids = new HashSet<string>();
            foreach (var hunt in data.hunts)
            {
                if (hunt == null || string.IsNullOrWhiteSpace(hunt.id) || !ids.Add(hunt.id) || hunt.animals == null)
                    throw new InvalidDataException("Invalid or duplicate hunt record.");
                foreach (var animal in hunt.animals)
                    if (animal == null || string.IsNullOrWhiteSpace(animal.animalId) || animal.capacityCost < 0 ||
                        (animal.rarity != ZooRarity.Legacy && !ZooGrades.Valid(animal.rarity)))
                        throw new InvalidDataException("Invalid captured animal record.");
            }
            return data;
        }

        public bool Append(string sessionId, string scene, HuntingEndReason reason, IReadOnlyList<HuntingRopeCapture.CaptureRecord> records,
            double? totalGameMinutes = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) throw new ArgumentException("A hunt identifier is required.", nameof(sessionId));
            if (records == null) throw new ArgumentNullException(nameof(records));
            if (totalGameMinutes.HasValue) HuntingCalendar.Validate(totalGameMinutes.Value);
            var data = Read(out bool recoveredFromBackup);
            if (data.hunts.Exists(hunt => hunt.id == sessionId)) return false;
            var animals = new List<Animal>(records.Count);
            foreach (var record in records)
            {
                if (record == null || string.IsNullOrWhiteSpace(record.animalId) || record.capacityCost < 0 ||
                    (record.rarity != ZooRarity.Legacy && !ZooGrades.Valid(record.rarity)))
                    throw new InvalidDataException("Invalid catch; save aborted without replacing the archive.");
                animals.Add(new Animal { animalId = record.animalId, name = record.name, habitat = record.habitat,
                    capacityCost = record.capacityCost, rarity = record.rarity });
            }
            if (totalGameMinutes.HasValue)
            {
                if (data.totalGameMinutes.HasValue && totalGameMinutes.Value < data.totalGameMinutes.Value)
                    throw new InvalidDataException("Calendar cannot move backward; catch retained for review.");
                data.totalGameMinutes = totalGameMinutes;
            }
            data.hunts.Add(new Hunt { id = sessionId, scene = scene, reason = reason.ToString(), endedUtc = DateTime.UtcNow.ToString("O"), animals = animals });
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            try
            {
                // Stream the existing v1 schema into the staging file. Close it
                // before validation so a partial write cannot rotate a good save.
                using (var output = new StreamWriter(temporary, false, new System.Text.UTF8Encoding(false), 16384))
                using (var writer = new JsonTextWriter(output))
                    JsonSerializer.CreateDefault().Serialize(writer, data);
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
