using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HuntingWildlifeArea))]
    public sealed class HuntingWildlifeSpawner : MonoBehaviour
    {
        public TextAsset tableJson;
        public WildlifeCatalog catalog;
        public HuntingWildlifeArea area;
        [Tooltip("Zero randomizes regular hunts and repeats the tutorial seed. Nonzero is for reproducing a test.")]
        public int fixedSeed;
        public bool logSpawnDetails = true;
        [Range(0, 31), Tooltip("Ground ID plus one for night. Regular hunts read HuntingGrounds.xlsx.")]
        public int nativeMapVariant;
        [Tooltip("Off retains authored animal profiles for legacy fixtures. Normal hunts use native species rules.")]
        public bool useNativeSpecies = true;
        NdsHuntingRandom sessionRandom;
        public int SpawnSeasonIndex { get; private set; }
        public int BasePopulation { get; private set; }
        public int AdditionalPopulation { get; private set; }
        [Tooltip("Optional explicit hunt owner. Disabled sessions use free-play spawning.")]
        public HuntingSession huntingSession;
        HuntingSession session;
        bool prepared;
        FirstHuntGuide preparedGuide;
        List<SpawnChoice> preparedPlan;
        long preparedMinutes;
        int preparedMapVariant;
        // Fault-injection seam for isolated editor validation; null uses Unity Instantiate.
        internal Func<GameObject, Transform, GameObject> SpawnFactory;
        public string PreparationError { get; private set; }
        HuntingDayNightCycle clock;
        bool started;
        public int SessionSeed { get; private set; }
        public string LastSpawnSummary { get; private set; }
        internal HuntingGroundTable.Herd[] PreparedHerds()
        {
            if (preparedPlan == null || !useNativeSpecies) return null;
            return preparedPlan.GroupBy(c => c.baseSlot).Select(group => new HuntingGroundTable.Herd
            {
                profileId = group.First().animal.NativeSpeciesId,
                count = group.Count(),
                chance = group.First().draw.Weight
            }).ToArray();
        }
        public readonly List<HuntingWildlifeAgent> Spawned = new List<HuntingWildlifeAgent>();
        Transform runtimeRoot;

        public sealed class SpawnChoice
        {
            public WildlifeTable.Animal animal;
            public ZooRarity rarity;
            public float BodyRadius => animal.Radius * ZooGrades.SizeMultiplier(rarity);
            internal NdsHuntingRandom nativeRandom;
            public WildlifeTable.Group group;
            public Vector3 position;
            public float yaw;
            public int seed;
            public int slot;
            public WildlifeTable.DrawResult draw;
            public double habitatProbability;
            public bool isAdditional;
            public uint duplicateRoll;
            public int baseSlot, populationTarget, nativeTicket = -1, nativeRaw, nativeAttempt;
        }
        void Start() { started = true; ConnectSession(); }
        void OnEnable() { if (started) ConnectSession(); }
        void OnDisable() { if (session != null) session.PhaseChanged -= OnPhaseChanged; }
        HuntingSession ResolveSession()
        {
            if (huntingSession != null) clock = huntingSession.GetComponent<HuntingDayNightCycle>();
            else if (clock == null) clock = FindFirstObjectByType<HuntingDayNightCycle>();
            var candidate = huntingSession != null ? huntingSession : clock != null ? clock.GetComponent<HuntingSession>() : null;
            return candidate != null && candidate.isActiveAndEnabled ? candidate : null;
        }
        internal bool IsManagedBy(HuntingSession owner) => isActiveAndEnabled && ResolveSession() == owner;
        void ConnectSession()
        {
            if (session != null) session.PhaseChanged -= OnPhaseChanged;
            session = ResolveSession();
            if (session != null) session.PhaseChanged += OnPhaseChanged;
            if (session == null || session.Phase == HuntingSessionPhase.Hunting) TrySpawnSession();
        }
        void OnPhaseChanged(HuntingSessionPhase phase)
        {
            if (phase == HuntingSessionPhase.Hunting) TrySpawnSession();
        }
        void TrySpawnSession()
        {
            try { SpawnSession(); }
            catch (Exception e) { Debug.LogError("Wildlife spawn failed; retry remains available: " + e.Message, this); }
        }

        sealed class Selection
        {
            public WildlifeTable.Group group;
            public WildlifeTable.DrawResult draw;
            public double habitatProbability;
        }

        public List<SpawnChoice> BuildPlan(WildlifeTable table, System.Random random)
        {
            if (clock == null) clock = FindFirstObjectByType<HuntingDayNightCycle>();
            long minutes = clock != null ? (long)Math.Floor(clock.TotalMinutes + 1e-8) : 0;
            return BuildPlan(table, random, minutes);
        }

        // Explicit calendar input supports repeatable plan verification without changing live time.
        public List<SpawnChoice> BuildPlan(WildlifeTable table, System.Random random, long totalGameMinutes)
            => BuildPlan(table, random, totalGameMinutes, nativeMapVariant);

        public List<SpawnChoice> BuildFirstHuntPlan(WildlifeTable table, System.Random random)
            => BuildPlan(table, random, 0, 0, FirstHuntRoster.Load());

        List<SpawnChoice> BuildPlan(WildlifeTable table, System.Random random, long totalGameMinutes, int variant,
            FirstHuntRoster opening = null, HuntingTrip saved = null)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            if (area == null) area = GetComponent<HuntingWildlifeArea>();
            if (area == null || catalog == null) throw new InvalidOperationException("Missing wildlife area/catalog.");
            catalog.Validate(table);
            if (useNativeSpecies || opening != null) return BuildNativePlan(table, random, totalGameMinutes, variant, opening, saved);
            var row = HuntingEncounterTable.Load().GetRow(variant, totalGameMinutes);
            int basePopulation = row.BasePopulation;
            var groups = table.Groups.Values.Where(g => g.Enabled && g.Scene == gameObject.scene.name).OrderBy(g => g.Id, StringComparer.Ordinal).ToArray();
            if (groups.Length == 0) throw new InvalidOperationException("No enabled spawn groups for " + gameObject.scene.name);
            long totalHabitatWeight = groups.Sum(g => (long)g.HabitatWeight);
            if (totalHabitatWeight <= 0) throw new InvalidOperationException("No positive habitat selection weights.");
            var pools = groups.ToDictionary(g => g.Id, g => table.Pool(g));
            Selection Draw()
            {
                double roll = random.NextDouble() * totalHabitatWeight;
                long accumulated = 0;
                foreach (var group in groups)
                {
                    accumulated += group.HabitatWeight;
                    if (roll >= accumulated) continue;
                    // Native population uses replacement; the legacy fixed-count Duplicates flag
                    // does not suppress the explicit same-species extra branch.
                    return new Selection { group = group, draw = WildlifeTable.Draw(pools[group.Id], random, true),
                        habitatProbability = (double)group.HabitatWeight / totalHabitatWeight };
                }
                throw new InvalidOperationException("Invalid habitat probability total.");
            }
            var selected = NdsEncounterRules.BuildAdaptedPopulation(basePopulation, Draw,
                () => (uint)random.Next());
            var pointsByGroup = new Dictionary<string, List<Vector3>>();
            foreach (var group in groups)
            {
                var points = area.GetSpawnPoints(group.Habitat);
                var center = new Vector3(group.CenterX, 0, group.CenterZ);
                points.RemoveAll(point => HuntingWildlifeArea.HorizontalDistanceSquared(point, center) > group.SpawnRadius * group.SpawnRadius);
                for (int i = points.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    var temporary = points[i]; points[i] = points[j]; points[j] = temporary;
                }
                pointsByGroup.Add(group.Id, points);
            }
            var plan = new List<SpawnChoice>(selected.Count);
            foreach (var selection in selected)
            {
                var group = selection.Value.group;
                var animal = selection.Value.draw.Animal;
                var rarity = ZooGrades.At(random.Next(100));
                float radius = animal.Radius * ZooGrades.SizeMultiplier(rarity);
                if (animal.Habitat == WildlifeHabitat.Land && radius + .3f > area.obstacleClearance)
                    throw new InvalidOperationException(animal.Id + ": body radius exceeds area obstacle clearance.");
                var points = pointsByGroup[group.Id];
                int chosen = -1;
                for (int i = 0; i < points.Count; i++)
                {
                    bool separated = true;
                    foreach (var prior in plan)
                    {
                        float gap = Mathf.Max(group.MinSpacing, prior.group.MinSpacing, radius + prior.BodyRadius + .2f);
                        if (HuntingWildlifeArea.HorizontalDistanceSquared(points[i], prior.position) < gap * gap)
                        { separated = false; break; }
                    }
                    if (separated) { chosen = i; break; }
                }
                if (chosen < 0) throw new InvalidOperationException(group.Id + ": not enough safe spawn space; adjust SpawnRadius/MinSpacing.");
                plan.Add(new SpawnChoice { animal = animal, rarity = rarity, group = group, position = points[chosen], draw = selection.Value.draw,
                    habitatProbability = selection.Value.habitatProbability, isAdditional = selection.IsAdditional,
                    duplicateRoll = selection.DuplicateRoll, baseSlot = selection.BaseSlot,
                    populationTarget = selected.Count, slot = plan.Count + 1,
                    yaw = (float)random.NextDouble() * 360, seed = random.Next(1, int.MaxValue) });
                points.RemoveAt(chosen);
            }
            return plan;
        }

        List<SpawnChoice> BuildNativePlan(WildlifeTable table, System.Random positions, long totalMinutes, int variant,
            FirstHuntRoster opening, HuntingTrip saved)
        {
            var groups = table.Groups.Values.Where(g => g.Enabled && g.Scene == gameObject.scene.name).OrderBy(g => g.Id, StringComparer.Ordinal).ToArray();
            if (groups.Length == 0) throw new InvalidOperationException("No enabled native presentation spawn groups.");
            var rope = FindFirstObjectByType<HuntingRopeCapture>();
            float units = rope != null ? rope.WorldDistance(1) : 5.1961524f / NdsRopeRules.BreakDistance;
            var nativeRandom = new NdsHuntingRandom(positions.Next(1,int.MaxValue));
            NdsEncounterRow row = null;
            HuntingGroundTable.Herd[] herds = null;
            List<NdsNativePopulation.Choice<WildlifeTable.Animal>> selected;
            if (opening != null)
            {
                // Preserve the real species profiles and per-animal stat rolls. Only the
                // first trip replaces seasonal tickets and duplicate rolls with a scripted pair.
                selected = new();
                foreach (var profile in opening.Profiles)
                    selected.Add(new NdsNativePopulation.Choice<WildlifeTable.Animal> {
                        Value = profile.CreateAnimal(table, nativeRandom, units),
                        BaseSlot = selected.Count + 1, SpeciesId = profile.SpeciesId, Ticket = -1 });
            }
            else if (saved != null && !(saved.fieldHerds is { Length: > 0 }))
            {
                // Older trips have only a seed. Reproduce their exact draw order
                // to keep the saved collection indices valid until the return.
                row = HuntingEncounterTable.Load().GetRow(variant, totalMinutes);
                var species = HuntingSpeciesTable.Load();
                // A newly entered hunt starts with zero regional ecology pressure until persistent ecology exists.
                selected = NdsNativePopulation.Build(row, nativeRandom, id => species.Encounter(row,id).CreateAnimal(table,nativeRandom,units), id => (byte)0);
            }
            else
            {
                // Draws and placements have independent streams. Always take the
                // same seed even when the per-trip groups have already been saved.
                int drawSeed = positions.Next(1, int.MaxValue);
                herds = saved?.fieldHerds ?? HuntingGroundTable.Load().For(variant, totalMinutes).Draw(new System.Random(drawSeed));
                var species = HuntingSpeciesTable.Load();
                selected = new();
                for (int i = 0; i < herds.Length; i++)
                {
                    var herd = herds[i];
                    var profile = species.Get(herd.profileId);
                    for (int j = 0; j < herd.count; j++)
                        selected.Add(new NdsNativePopulation.Choice<WildlifeTable.Animal>
                        {
                            Value = profile.CreateAnimal(table, nativeRandom, units),
                            SpeciesId = profile.SpeciesId, BaseSlot = i + 1, IsAdditional = j > 0
                        });
                }
            }
            var points = groups.ToDictionary(g => g.Id, g => area.GetSpawnPoints(g.Habitat));
            foreach (var group in groups)
            {
                var center = new Vector3(group.CenterX,0,group.CenterZ);
                points[group.Id].RemoveAll(point => area.Landscape != null
                    ? !area.Landscape.InSpawnArea(point, group.Habitat, center, group.SpawnRadius)
                    : HuntingWildlifeArea.HorizontalDistanceSquared(point,center) > group.SpawnRadius * group.SpawnRadius);
                var list = points[group.Id];
                for (int i=list.Count-1;i>0;i--) { int j=positions.Next(i+1); var p=list[i];list[i]=list[j];list[j]=p; }
            }
            var plan = new List<SpawnChoice>(selected.Count);
            var pool = row?.BuildPool(id => 0);
            Vector3 herdCenter = default;
            foreach (var selection in selected)
            {
                var animal = selection.Value;
                var group = groups.FirstOrDefault(g => g.Habitat == animal.Habitat)
                    ?? throw new InvalidOperationException("No safe presentation area for " + animal.PrefabKey);
                // Grade is fixed before sizing, visual effects and the capture record are built.
                var rarity = opening != null ? ZooRarity.Common : ZooGrades.At(positions.Next(100));
                float radius = animal.Radius * ZooGrades.SizeMultiplier(rarity);
                if (animal.Habitat == WildlifeHabitat.Land && radius + .3f > area.obstacleClearance)
                    throw new InvalidOperationException(animal.Id + ": visual body radius exceeds obstacle clearance.");
                var candidates = points[group.Id]; int chosen = -1;
                // Keep a pair near the entry view without bypassing spacing or terrain checks.
                bool nearStart = opening != null;
                bool nearHerd = herds != null && selection.IsAdditional;
                float nearest = float.PositiveInfinity;
                var start = new Vector3(group.CenterX + (plan.Count == 0 ? -.5f : .5f) * group.MinSpacing, 0, group.CenterZ);
                for (int i=0;i<candidates.Count;i++)
                {
                    float distance = nearStart || nearHerd
                        ? HuntingWildlifeArea.HorizontalDistanceSquared(candidates[i], nearHerd ? herdCenter : start) : 0;
                    if (distance >= nearest) continue;
                    bool clear = true;
                    foreach (var prior in plan)
                    {
                        float gap = Mathf.Max(group.MinSpacing, prior.group.MinSpacing, radius + prior.BodyRadius + .2f);
                        if (HuntingWildlifeArea.HorizontalDistanceSquared(candidates[i],prior.position)<gap*gap) { clear=false;break; }
                    }
                    if (clear)
                    {
                        chosen = i;
                        if (!nearStart && !nearHerd) break;
                        nearest = distance;
                    }
                }
                if(chosen<0) throw new InvalidOperationException(group.Id + ": not enough safe native spawn space.");
                if (!nearHerd) herdCenter = candidates[chosen];
                var draw = new WildlifeTable.DrawResult { Animal = animal };
                if (herds != null)
                {
                    draw.EntryId = "ground_" + (variant & ~1) + "_" + animal.PrefabKey;
                    draw.Weight = herds[selection.BaseSlot - 1].chance;
                    draw.TotalWeight = 100;
                }
                else if (row != null)
                {
                    draw.EntryId = "native_" + row.TableIndex + "_" + animal.NativeSpeciesId;
                    draw.Weight = row.Entries.First(e => e.SpeciesId == selection.SpeciesId).BaseWeight;
                    draw.TotalWeight = pool.TicketCount;
                    draw.Roll = selection.RawRoll;
                }
                else
                {
                    draw.EntryId = "first_hunt_" + animal.NativeSpeciesId;
                    draw.TotalWeight = draw.Weight = 1;
                }
                plan.Add(new SpawnChoice { animal=animal,rarity=rarity,nativeRandom=nativeRandom,group=group,position=candidates[chosen],
                    yaw=(float)positions.NextDouble()*360, seed=positions.Next(1,int.MaxValue), slot=plan.Count+1,
                    isAdditional=selection.IsAdditional,duplicateRoll=selection.DuplicateRoll,baseSlot=selection.BaseSlot,populationTarget=selected.Count,
                    nativeTicket=selection.Ticket,nativeRaw=selection.RawRoll,nativeAttempt=selection.Attempt,
                    draw=draw,habitatProbability=1 });
                candidates.RemoveAt(chosen);
            }
            return plan;
        }

        public static string FormatDrawLog(SpawnChoice choice, int seed)
        {
            bool first = choice.animal.NativeSpeciesId >= 0 && choice.nativeTicket < 0;
            float hp = first ? FirstHuntGuide.PracticeHp : HuntingCaptureTarget.InitialHp(choice.animal.MaxHp, choice.rarity);
            string stats = $"grade={choice.rarity} | profileHP={choice.animal.MaxHp} | HP={hp}";
            if (first)
                return $"[Wildlife][FirstHunt] Seed={seed} | {choice.slot}/{choice.populationTarget} | {choice.animal.PrefabKey} | {choice.animal.Id} | {stats}";
            if (choice.draw.EntryId?.StartsWith("ground_", StringComparison.Ordinal) == true)
                return $"[Wildlife][Ground] Seed={seed} | {choice.slot}/{choice.populationTarget} | {choice.animal.PrefabKey} | {choice.animal.Id} | herd={choice.baseSlot} | perTrip={choice.draw.Weight}% | {stats}";
            if (choice.animal.NativeSpeciesId >= 0)
                return "[Wildlife][NativeDraw] Seed=" + seed + " | " + choice.slot + "/" + choice.populationTarget
                    + " | " + choice.animal.Name + " | visual only=" + choice.animal.PrefabKey
                    + " | selectedSpeciesId=" + choice.animal.NativeSpeciesId
                    + " | ticketShare=" + choice.draw.Weight + "/" + choice.draw.TotalWeight + " (ticket counts; selection uses raw modulo, retries and species19 gate)"
                    + (choice.isAdditional ? " | branch=same-species extra; extraRaw178=" + choice.duplicateRoll + " | sourceRaw180=" : " | branch=base draw; drawRaw180=")
                    + choice.nativeRaw + " sourceTicket=" + choice.nativeTicket + " attempt=" + choice.nativeAttempt
                    + " | " + stats + " trait=" + choice.animal.NativeTrait + " speedQ12=" + choice.animal.NativeVelocityQ12
                    + " memory=" + choice.animal.CapacityCost;
            var d = choice.draw;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            string selection = choice.isAdditional
                ? "same-species extra (no species reroll); RNG=" + choice.duplicateRoll + " % 3=0"
                : "weighted base draw; habitat=" + (choice.habitatProbability * 100).ToString("F2", culture)
                    + "% x species=" + (d.Probability * 100).ToString("F2", culture)
                    + "% => " + (choice.habitatProbability * d.Probability * 100).ToString("F2", culture)
                    + "% | ticket=" + d.Roll.ToString("R", culture) + " [" + d.RangeStart + ", " + d.RangeEnd + ")";
            return "[Wildlife][Draw] Seed=" + seed + " | " + choice.slot + "/" + choice.populationTarget
                + " | base slot=" + choice.baseSlot + " | " + choice.group.Id + " | " + choice.animal.Name
                + " (" + choice.animal.Id + ") | " + stats + " | " + selection + " | ProjectZ authored probabilities | position="
                + choice.position.ToString("F2");
        }

        public void SpawnSession()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Wildlife spawns in Play mode.");
            if (runtimeRoot != null && !prepared) return;
            var owner = ResolveSession();
            if (owner != null && owner.Phase != HuntingSessionPhase.Hunting)
                throw new InvalidOperationException("Start the hunt before spawning its wildlife.");
            long minutes = clock != null ? (long)Math.Floor(clock.TotalMinutes + 1e-8) : 0;
            if (!TryPrepareSession(minutes, out string error)) throw new InvalidOperationException(error);
            if (!TryActivatePrepared(out error)) { RollbackPreparedSession(); throw new InvalidOperationException(error); }
            CommitPreparedSession();
        }

        // Nothing is registered with the live area until the complete inactive population exists.
        internal bool TryPrepareSession(long totalMinutes, out string error)
        {
            error = null;
            if (runtimeRoot != null && !prepared) return true;
            RollbackPreparedSession();
            Transform candidateRoot = null;
            try
            {
                if (!Application.isPlaying) throw new InvalidOperationException("Wildlife spawns in Play mode.");
                if (tableJson == null) throw new InvalidOperationException("Wildlife.json is not assigned.");
                var table = WildlifeTable.Parse(tableJson.text);
                if (area == null) area = GetComponent<HuntingWildlifeArea>();
                area.Rebuild();
                // Keep the authored field for free play and isolated simulations. A failed
                // departure must not change the committed area or its day/night flag.
                var owner = ResolveSession();
                SessionSeed = owner?.Inventory?.Trip?.seed ?? (fixedSeed != 0 ? fixedSeed :
                    owner?.Opening != null ? FirstHuntRoster.PracticeSeed : Guid.NewGuid().GetHashCode());
                int planMapVariant = owner != null && owner.Inventory != null ? owner.DepartureVariant : nativeMapVariant;
                var plan = BuildPlan(table, new System.Random(SessionSeed), totalMinutes, planMapVariant, owner?.Opening, owner?.Inventory?.Trip);
                if (plan.Count == 0) throw new InvalidOperationException("The population plan is empty.");
                candidateRoot = new GameObject("Spawned_Wildlife").transform;
                candidateRoot.gameObject.SetActive(false);
                candidateRoot.SetParent(transform, false);
                var candidates = new List<HuntingWildlifeAgent>(plan.Count);
                var parents = new Dictionary<string, Transform>();
                foreach (var choice in plan)
                {
                    if (!parents.TryGetValue(choice.group.Id, out var parent))
                    {
                        parent = new GameObject(choice.group.Id).transform;
                        parent.SetParent(candidateRoot, false);
                        parents.Add(choice.group.Id, parent);
                    }
                    var data = choice.animal;
                    var binding = catalog.Find(data.PrefabKey);
                    var go = binding.CreateModel(parent, SpawnFactory);
                    go.name = data.Id + "_" + (candidates.Count + 1).ToString("00");
                    float offset = data.SurfaceOffset * ZooGrades.SizeMultiplier(choice.rarity);
                    go.transform.SetPositionAndRotation(choice.position + Vector3.up * offset, Quaternion.Euler(0, choice.yaw, 0));
                    go.transform.localScale = Vector3.one * data.Scale;
                    var agent = go.GetComponent<HuntingWildlifeAgent>();
                    if (agent == null) agent = go.AddComponent<HuntingWildlifeAgent>();
                    agent.animalId = data.Id; agent.area = area; agent.habitat = data.Habitat;
                    agent.animator = go.GetComponentInChildren<Animator>(true);
                    if (agent.animator == null) throw new InvalidOperationException("Animal animator is missing: " + data.Id);
                    agent.animator.runtimeAnimatorController = binding.controller;
                    agent.animator.applyRootMotion = false;
                    agent.moveSpeed = data.Speed; agent.turnSpeed = data.TurnSpeed; agent.bodyRadius = choice.BodyRadius;
                    agent.restSeconds = new Vector2(data.RestMin, data.RestMax);
                    agent.surfaceOffset = offset; agent.randomSeed = choice.seed;
                    var target = go.GetComponent<HuntingCaptureTarget>();
                    if (target == null) target = go.AddComponent<HuntingCaptureTarget>();
                    target.Configure(data, choice.rarity);
                    ZooGradeVisual.Apply(go, target.Rarity);
                    if (useNativeSpecies) agent.SetNativeRandom(choice.nativeRandom);
                    candidates.Add(agent);
                }
                CurvedWorldController.ApplyTo(candidateRoot.gameObject);
                runtimeRoot = candidateRoot;
                sessionRandom = plan[0].nativeRandom;
                prepared = true;
                preparedPlan = plan;
                preparedMinutes = totalMinutes;
                preparedMapVariant = planMapVariant;
                Spawned.AddRange(candidates);
                PreparationError = null;
                return true;
            }
            catch (Exception exception)
            {
                DiscardRoot(candidateRoot);
                if (prepared) RollbackPreparedSession();
                error = PreparationError = exception.Message;
                return false;
            }
        }

        internal bool TryActivatePrepared(out string error)
        {
            error = null;
            if (!prepared) return true;
            try
            {
                runtimeRoot.gameObject.SetActive(true);
                foreach (var agent in Spawned)
                    if (agent == null || !agent.isActiveAndEnabled)
                        throw new InvalidOperationException("Prepared animal failed to activate.");
                if (ResolveSession()?.Opening != null)
                {
                    var input = FindObjectsByType<HuntingCaptureInput>(FindObjectsSortMode.None)
                        .FirstOrDefault(candidate => candidate.area == area);
                    preparedGuide = new FirstHuntGuide(input, Spawned, preparedPlan);
                }
                return true;
            }
            catch (Exception exception) { error = PreparationError = exception.Message; return false; }
        }

        internal void CommitPreparedSession()
        {
            if (!prepared) return;
            prepared = false;
            var plan = preparedPlan;
            preparedPlan = null;
            preparedGuide?.Start();
            preparedGuide = null;
            nativeMapVariant = preparedMapVariant;
            SpawnSeasonIndex = NdsEncounterRules.SeasonIndex(preparedMinutes);
            BasePopulation = plan.Count(choice => !choice.isAdditional);
            AdditionalPopulation = plan.Count - BasePopulation;
            LastSpawnSummary = string.Join(", ", plan.Select(choice => choice.animal.Name));
            if (useNativeSpecies && sessionRandom != null)
            {
                // Commit alone connects live equipment. Plan inspection and failed preparation
                // cannot replace the current gear's stream; assigning it consumes no draws.
                var captureInput = FindObjectsByType<HuntingCaptureInput>(FindObjectsSortMode.None)
                    .FirstOrDefault(candidate => candidate.area == area);
                var gear=captureInput?.GetComponent<HuntingRopeCapture>()?.FieldGear;
                gear?.SetNativeRandom(sessionRandom);
                gear?.SetNativeMapVariant(preparedMapVariant);
            }
            if (!logSpawnDetails) return;
            Debug.Log("[Wildlife][Session] JSON=" + tableJson.name + " | Seed=" + SessionSeed
                + " | Native map=" + preparedMapVariant + " | Season=" + SpawnSeasonIndex + " | Base=" + BasePopulation
                + " | Same-species extras=" + AdditionalPopulation + " | Species: " + (!useNativeSpecies ? "legacy Wildlife.xlsx" :
                    plan[0].nativeTicket < 0 ? "FirstHunt" : plan[0].draw.EntryId.StartsWith("ground_", StringComparison.Ordinal)
                        ? "HuntingGrounds" : "NOAH_HuntingEncounter (resumed)"), this);
            for (int i = 0; i < plan.Count; i++) Debug.Log(FormatDrawLog(plan[i], SessionSeed), Spawned[i]);
            Debug.Log("[Wildlife][Complete] Land=" + Spawned.Count(agent => agent.habitat == WildlifeHabitat.Land)
                + " | Sea=" + Spawned.Count(agent => agent.habitat == WildlifeHabitat.Sea) + " | " + LastSpawnSummary, this);
        }

        internal void RollbackPreparedSession()
        {
            if (!prepared) return;
            var discarded = runtimeRoot;
            runtimeRoot = null;
            prepared = false;
            preparedPlan = null;
            preparedGuide = null;
            sessionRandom = null;
            DiscardRoot(discarded);
            Spawned.Clear();
        }

        static void DiscardRoot(Transform root)
        {
            if (root == null) return;
            root.gameObject.SetActive(false); // Unregister immediately, even when Destroy is deferred.
            root.SetParent(null, false);
            if (Application.isPlaying) Destroy(root.gameObject);
            else DestroyImmediate(root.gameObject);
        }
    }
}
