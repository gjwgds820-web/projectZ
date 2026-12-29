using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    [Serializable]
    internal sealed class HuntingTrip
    {
        public string id;
        public string targetModel;
        public bool regionalMap;
        public HuntingGroundTable.Herd[] fieldHerds;
        public bool tutorial;
        public int ground, seed, limit;
        public double departureMinutes, elapsedSeconds;
        public HuntingCaptureTool tool;
        public string[] gear;
        public List<HuntingRopeCapture.CaptureRecord> animals = new();

        internal bool Valid(HuntingInventory inventory)
        {
            if (!Guid.TryParseExact(id, "N", out _) || !inventory.HasGround(ground) ||
                limit != (tutorial ? FirstHuntRoster.PairSize : inventory.CaptureLimit) ||
                !(departureMinutes >= 0 && departureMinutes <= 1e12) ||
                !(elapsedSeconds >= 0 && elapsedSeconds <= HuntingSessionTimeline.DurationSeconds) ||
                tutorial && (ground != 0 || elapsedSeconds != 0) ||
                gear == null || gear.Length > HuntingRopeCapture.MaxEquippedItems ||
                animals == null || animals.Count > limit) return false;
            foreach (string key in gear)
                if (HuntingShop.Find(key) is not { Ground: false }) return false;
            int size = 0;
            if (fieldHerds is { Length: > 0 })
            {
                if (tutorial) return false;
                foreach (var herd in fieldHerds)
                {
                    if (herd.count < 1 || herd.count > HuntingGroundTable.MaxPopulation - size ||
                        herd.chance < 1 || herd.chance > 100 ||
                        !HuntingSpeciesTable.Load().Profiles.ContainsKey(herd.profileId)) return false;
                    size += herd.count;
                }
            }
            var indices = new HashSet<int>();
            foreach (var a in animals)
                if (a == null || string.IsNullOrWhiteSpace(a.animalId) || a.spawnIndex < 0 ||
                    size > 0 && a.spawnIndex >= size || !indices.Add(a.spawnIndex) || a.capacityCost != 1 || !ZooGrades.Valid(a.rarity) ||
                    !ZooAnimal.ValidPersonality(a.personality)) return false;
            return true;
        }
    }

    [DefaultExecutionOrder(-200), DisallowMultipleComponent, RequireComponent(typeof(HuntingDayNightCycle))]
    public sealed class HuntingSession : MonoBehaviour
    {
        [SerializeField] HuntingRopeCapture capture;
        [SerializeField] bool saveReturnedAnimals = true;

        HuntingSessionTimeline timeline = new HuntingSessionTimeline();
        HuntingDayNightCycle clock;
        HuntingCaptureInput input;
        HuntingDestinationView destination;
        ZooMapView park;
        HuntingWildlifeSpawner population;
        internal HuntingWildlifeSpawner Population => population;
        internal string SpeciesName(string model) => park ? park.SpeciesName(model) : ZooPortraits.English(model);
        internal string TargetModel { get; private set; }
        internal void SelectTarget(string model)
        {
            if (Phase == HuntingSessionPhase.Preparing && !Resuming && !IsFirstHunt)
                TargetModel = model;
        }
        HuntingTrip resumeTrip;
        internal bool Resuming => resumeTrip != null;
        internal bool CaptureWriteFailed { get; private set; }
        string sessionId;
        internal bool CatchIsFemale(string model, int index) => ZooAnimal.FemaleFor(model, sessionId, index);
        bool catchSaved, restarting, pausedBySession, calendarLoadFailed, starting;
        float previousTimeScale;
        double retryClockIn;

        public HuntingSessionPhase Phase => timeline.Phase;
        internal HuntingInventory Inventory { get; private set; }
        internal FirstHuntRoster Opening { get; private set; }
        public bool IsFirstHunt => Opening != null;
        internal bool FirstRopeEquipped => capture && capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha);
        internal bool FirstGearReady => FirstRopeEquipped && capture.EquippedItemCount == 2
            && capture.IsEquipped(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat);
        public int SelectedGround { get; private set; }
        public HuntingEndReason EndReason => timeline.EndReason;
        public float DepartureHour => Phase == HuntingSessionPhase.Preparing
            ? Resuming ? (float)(resumeTrip.departureMinutes % 1440 / 60) : clock != null ? clock.hour : 0
            : (float)timeline.DepartureHour;
        // The day/night table and light-lure flag stay tied to the departure time all trip.
        internal int DepartureVariant => SelectedGround + (HuntingDayNightCycle.IsWildlifeSleepHour(DepartureHour) ? 1 : 0);
        public float ClosingHour => (float)HuntingSessionTimeline.ClosingHour;
        public float DeadlineHour => Phase == HuntingSessionPhase.Preparing
            ? (float)HuntingSessionTimeline.DeadlineFor(DepartureHour) : (float)timeline.DeadlineHour;
        public double RemainingMinutes => Phase == HuntingSessionPhase.Preparing
            ? HuntingSessionTimeline.MaximumHuntHours * 60d : timeline.RemainingMinutes;
        public double RemainingSeconds => timeline.RemainingSeconds;
        public bool CanStart => isActiveAndEnabled && !starting && !calendarLoadFailed && Phase == HuntingSessionPhase.Preparing && clock != null
            && capture != null && capture.isActiveAndEnabled && (!IsFirstHunt || FirstGearReady)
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
                    resumeTrip = Inventory.Trip;
                    TargetModel = Inventory.requestedModel;
                    Inventory.requestedModel = null;
                    if (Resuming && saved.hunts.Exists(h => h.id == resumeTrip.id))
                    {
                        if (!Inventory.SaveTrip(null)) throw new IOException("Could not clear a completed hunt.");
                        resumeTrip = null;
                    }
                    if (Resuming)
                    {
                        SelectedGround = resumeTrip.ground;
                        TargetModel = resumeTrip.targetModel;
                        if (capture) capture.RequireManualLoadout = true;
                    }
                    // An early return can restart the scene before the zoo has imported the trip.
                    // Preparing, cancelling and retrying a failed departure never consume it.
                    if (Resuming ? resumeTrip.tutorial : firstHunt && saved.hunts.Count == 0)
                    {
                        if (!Inventory.PrepareFirstBait()) throw new IOException("Could not save first hunt supplies.");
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
            // Older pending trips retain the original terrain and seeded point ordering.
            if (Inventory != null && (!Resuming || resumeTrip.regionalMap))
            {
                destination = new HuntingDestinationView(clock, input);
                destination.Apply(SelectedGround);
            }
            if (Resuming && !calendarLoadFailed && capture)
            {
                capture.ResumeLoadout(resumeTrip);
                StartHunt();
            }
        }

        void OnDestroy()
        {
            if (capture != null)
            {
                capture.Captured -= OnCaptured;
                capture.SaveBeforeCollection = null;
            }
            destination?.Dispose();
        }

        public bool TrySelectGround(int mapVariantId)
        {
            if (!isActiveAndEnabled || starting || restarting || Resuming || Phase != HuntingSessionPhase.Preparing ||
                Inventory == null || !Inventory.HasGround(mapVariantId) || (IsFirstHunt && mapVariantId != 0)) return false;
            if (SelectedGround == mapVariantId) return true;
            SelectedGround = mapVariantId;
            TargetModel = null;
            StartError = null;
            destination?.Apply(SelectedGround);
            return true;
        }

        public bool StartHunt()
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
                double departure = resumeTrip?.departureMinutes ?? clock.PreviewDepartureMinutes;
                long departureMinutes = (long)Math.Floor(departure + 1e-8);
                bool durable = Inventory?.persist != null && saveReturnedAnimals;
#if UNITY_EDITOR
                durable &= string.IsNullOrEmpty(ArchivePathOverrideForValidation);
#endif
                if (durable && participants.Count != 1)
                { StartError = "A saved hunt requires one population."; return false; }
                population = participants.Count == 1 ? participants[0] : null;
                foreach (var spawner in participants)
                    if (!spawner.TryPrepareSession(departureMinutes, out string error))
                    { StartError = error; return false; }
                // Activation is also completed while phase/calendar/equipment remain in preparation.
                foreach (var spawner in participants)
                    if (!spawner.TryActivatePrepared(out string error))
                    { StartError = error; return false; }
                var attempt = new HuntingSessionTimeline();
                if (Resuming)
                {
                    if (!population || !attempt.Start(departure % 1440 / 60, ClosingHour))
                    { StartError = "Cannot resume this hunt."; return false; }
                    foreach (var record in resumeTrip.animals)
                        if (record.spawnIndex >= population.Spawned.Count ||
                            population.Spawned[record.spawnIndex].animalId != record.animalId)
                        { StartError = "The saved population does not match this field."; return false; }
                    // The zoo may have advanced offline. Restore only the trip timer,
                    // without feeding the old interval back into park operations.
                    attempt.Advance(resumeTrip.elapsedSeconds);
                    sessionId = resumeTrip.id;
                    clock.ResumeHunt();
                }
                else
                {
                    sessionId = Guid.NewGuid().ToString("N");
                    if (durable && !Inventory.SaveTrip(new HuntingTrip
                    {
                        id = sessionId, tutorial = IsFirstHunt, ground = SelectedGround, regionalMap = true,
                        fieldHerds = IsFirstHunt ? null : population.PreparedHerds(),
                        seed = population.SessionSeed, departureMinutes = departure,
                        limit = IsFirstHunt ? FirstHuntRoster.PairSize : capture.CaptureCapacity,
                        gear = capture.GearKeys(), tool = capture.tool, targetModel = TargetModel
                    }))
                    { StartError = "Could not save departure."; return false; }
                    if (!clock.StartHunt(attempt))
                    { StartError = "The selected departure time is no longer available."; return false; }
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
            catchSaved = false;
            SaveError = null;
            input?.CancelPointer();
            capture.Captured += OnCaptured;
            if (Inventory?.Trip != null) capture.SaveBeforeCollection = SaveCollection;
            capture.LockCaptureCapacity();
            capture.LockLoadout();
            if (IsFirstHunt) capture.SelectTool(HuntingCaptureTool.Rope);
            clock.timeRunning = true;
            foreach (var spawner in participants) spawner.CommitPreparedSession();
            if (Resuming)
            {
                foreach (var record in resumeTrip.animals)
                    population.Spawned[record.spawnIndex].GetComponent<HuntingCaptureTarget>().MarkCollected();
                capture.ResumeCatch(resumeTrip);
                resumeTrip = null;
                if (Phase == HuntingSessionPhase.Finished) { Finish(); return true; }
                if (FinishIfFull()) return true;
            }
            PhaseChanged?.Invoke(Phase);
            return true;
        }

        bool SaveCollection(HuntingWildlifeAgent agent, HuntingRopeCapture.CaptureRecord record)
        {
            var trip = Inventory.Trip;
            record.spawnIndex = population.Spawned.IndexOf(agent);
            if (trip == null || record.spawnIndex < 0 || trip.animals.Count != capture.Collected.Count)
            { CaptureWriteFailed = true; return false; }
            trip.tool = capture.tool;
            trip.animals.Add(record);
            CaptureWriteFailed = !Inventory.SaveTrip(trip);
            if (CaptureWriteFailed) trip.animals.RemoveAt(trip.animals.Count - 1);
            return !CaptureWriteFailed;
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
            if (Inventory?.Trip is { } trip)
            {
                trip.elapsedSeconds = HuntingSessionTimeline.DurationSeconds - timeline.RemainingSeconds;
                trip.tool = capture.tool;
            }
            Inventory?.AdvanceParkClock(usedSeconds);
            if (Phase == HuntingSessionPhase.Finished) Finish();
            else if (retryClockIn > 0) retryClockIn -= usedSeconds;
            else if (Inventory?.ClockSaveDue == true) CheckpointClock();
        }

        void CheckpointClock()
        {
            retryClockIn = 0;
            if (Phase == HuntingSessionPhase.Hunting && Inventory != null && !Inventory.SaveParkClock())
            {
                retryClockIn = 20;
                Debug.LogWarning("Park clock could not be saved. Retrying at the next checkpoint.", this);
            }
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
                capture.SaveBeforeCollection = null;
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
                // Append is idempotent. A crash between these files is reconciled
                // by session id on the next load, before any animal can be imported.
                if (Inventory?.Trip?.id == sessionId && !Inventory.SaveTrip(null))
                    throw new IOException("Could not close the saved hunt. Please retry.");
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
                restarting || (capture != null && capture.Collected.Count > 0) || !TrySaveCatch()) return false;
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
            [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
            public ZooPersonality personality;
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
                        !ZooAnimal.ValidPersonality(animal.personality) ||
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
                    !ZooAnimal.ValidPersonality(record.personality) ||
                    (record.rarity != ZooRarity.Legacy && !ZooGrades.Valid(record.rarity)))
                    throw new InvalidDataException("Invalid catch; save aborted without replacing the archive.");
                animals.Add(new Animal { animalId = record.animalId, name = record.name, habitat = record.habitat,
                    capacityCost = record.capacityCost, rarity = record.rarity, personality = record.personality });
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
