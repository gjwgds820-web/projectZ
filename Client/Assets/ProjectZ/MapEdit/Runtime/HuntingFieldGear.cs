using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum HuntingFieldItemKind
    {
        Meat, PoisonMeat, LightAlpha, LightBeta,
        CaptureTrap, SleepTrap, StunTrap, BlastTrap,
        NormalAlpha, NormalBeta, MagnetAlpha, MagnetBeta,
        SparkAlpha, SparkBeta, LargeMeat, ParalysisMeat, Decoy, DecoyEV,
        FlashBomb, NormalMine, HugeMine, DigiPrison
    }
    public enum HuntingFieldPlacementResult
    { Placed, NoStock, Overlap, InvalidSurface, NightOnly, WireTooShort, Unavailable }

    // Native catalog and the documented arithmetic below were read from the supplied
    // YDIK ROM (SHA256 2092998e...2234), ARM9 tables 0x020C91B8..0x020C9528.
    // Static ARM/LLVM inspection is not a full native execution test. Animal-specific
    // resistance profiles, several trigger shapes and durations remain provisional.
    [DisallowMultipleComponent]
    public sealed class HuntingFieldGear : MonoBehaviour
    {
        public const bool NativeFieldTableVerified = false;
        public static readonly IReadOnlyList<HuntingFieldItemKind> FoodKinds = Array.AsReadOnly(new[]
        { HuntingFieldItemKind.Meat, HuntingFieldItemKind.LargeMeat, HuntingFieldItemKind.PoisonMeat, HuntingFieldItemKind.ParalysisMeat });
        public static readonly IReadOnlyList<HuntingFieldItemKind> BaitKinds = Array.AsReadOnly(new[]
        { HuntingFieldItemKind.Meat, HuntingFieldItemKind.LargeMeat, HuntingFieldItemKind.PoisonMeat, HuntingFieldItemKind.ParalysisMeat,
          HuntingFieldItemKind.Decoy, HuntingFieldItemKind.DecoyEV, HuntingFieldItemKind.LightAlpha, HuntingFieldItemKind.LightBeta });
        public static readonly IReadOnlyList<HuntingFieldItemKind> TrapKinds = Array.AsReadOnly(new[]
        { HuntingFieldItemKind.BlastTrap, HuntingFieldItemKind.SleepTrap, HuntingFieldItemKind.StunTrap, HuntingFieldItemKind.FlashBomb,
          HuntingFieldItemKind.NormalMine, HuntingFieldItemKind.HugeMine, HuntingFieldItemKind.CaptureTrap, HuntingFieldItemKind.DigiPrison });
        public static readonly IReadOnlyList<HuntingFieldItemKind> DeployableKinds = Array.AsReadOnly(new[]
        { HuntingFieldItemKind.Meat, HuntingFieldItemKind.LargeMeat, HuntingFieldItemKind.PoisonMeat, HuntingFieldItemKind.ParalysisMeat,
          HuntingFieldItemKind.Decoy, HuntingFieldItemKind.DecoyEV, HuntingFieldItemKind.LightAlpha, HuntingFieldItemKind.LightBeta,
          HuntingFieldItemKind.BlastTrap, HuntingFieldItemKind.SleepTrap, HuntingFieldItemKind.StunTrap, HuntingFieldItemKind.FlashBomb,
          HuntingFieldItemKind.NormalMine, HuntingFieldItemKind.HugeMine, HuntingFieldItemKind.CaptureTrap, HuntingFieldItemKind.DigiPrison });
        public static readonly IReadOnlyList<HuntingFieldItemKind> WireKinds = Array.AsReadOnly(new[]
        { HuntingFieldItemKind.NormalAlpha, HuntingFieldItemKind.NormalBeta, HuntingFieldItemKind.MagnetAlpha, HuntingFieldItemKind.MagnetBeta,
          HuntingFieldItemKind.SparkAlpha, HuntingFieldItemKind.SparkBeta });
        public const float NativeWireLifetimeSeconds = 601f / 60f;
        public const float NativeWireMinimumSpan = 32;
        [SerializeField] Shader fieldShader;
        [Header("Provisional tuning - native field table unverified")]
        [SerializeField, Min(0)] int initialStockPerItem = 5;
        [SerializeField, Min(.25f)] float itemLifetimeSeconds = 60;
        [SerializeField, Min(.1f)] float lureRadius = 6;
        [SerializeField, Min(.1f)] float provisionalBombFuseSeconds = 4.15f;
        [SerializeField, Min(.1f)] float provisionalBlastRadius = 2;
        [SerializeField, Min(.01f)] float provisionalDecoySpeed = .5f;
        [SerializeField, Min(.1f)] float trapEffectSeconds = 5;
        const float PulseInterval = .25f, Clearance = .3f, WireThickness = .12f;
        sealed class PlacedItem
        {
            public HuntingFieldItemKind kind;
            public Vector3 start, end;
            public float remaining, age;
            public Vector3 origin;
            public GameObject visual;
            public LineRenderer line;
            public readonly Vector3[] points = new Vector3[17];
            public HuntingCaptureTarget heldTarget;
            public readonly HashSet<HuntingWildlifeAgent> triggered = new HashSet<HuntingWildlifeAgent>();
        }
        readonly Dictionary<HuntingFieldItemKind, int> stock = new Dictionary<HuntingFieldItemKind, int>();
        readonly Dictionary<HuntingFieldItemKind, Material> materials = new Dictionary<HuntingFieldItemKind, Material>();
        readonly List<PlacedItem> items = new List<PlacedItem>();
        HuntingWildlifeArea area;
        CurvedWorldController curvedWorld;
        HuntingDayNightCycle clock;
        HuntingRopeCapture capture;
        float pulseElapsed;
        bool inventoryInitialized;
        public int PlacedCount => items.Count;
        public float ItemLifetimeSeconds => itemLifetimeSeconds;
        public float TrapEffectSeconds => trapEffectSeconds;
        bool CanOperate => clock == null || clock.Session == null || !clock.Session.isActiveAndEnabled
            || clock.Session.Phase == HuntingSessionPhase.Hunting;
        float TileSpacing => area != null && area.map != null ? Mathf.Sqrt(3) * area.map.hexRadius
            * Mathf.Max(Mathf.Abs(area.map.transform.lossyScale.x), Mathf.Abs(area.map.transform.lossyScale.z)) : Mathf.Sqrt(3);
        float WorldDistance(float units) => capture != null ? capture.WorldDistance(units) : TileSpacing * 3 * units / NdsRopeRules.BreakDistance;

        public void Initialize(HuntingWildlifeArea wildlifeArea, CurvedWorldController curvature = null, HuntingDayNightCycle dayNight = null)
        {
            if (area != null && area != wildlifeArea) { ClearPlacedItems(); area.UnregisterFieldGear(this); }
            area = wildlifeArea; curvedWorld = curvature;
            capture = GetComponent<HuntingRopeCapture>();
            if (capture == null && area != null) capture = area.GetComponent<HuntingRopeCapture>();
            clock = dayNight != null ? dayNight : GetComponent<HuntingDayNightCycle>();
            if (clock == null && area != null) clock = area.GetComponent<HuntingDayNightCycle>();
            if (clock == null && gameObject.scene.IsValid())
                foreach (var root in gameObject.scene.GetRootGameObjects())
                {
                    clock = root.GetComponentInChildren<HuntingDayNightCycle>(true);
                    if (clock != null) break;
                }
            EnsureInventory();
            if (area != null && isActiveAndEnabled) area.RegisterFieldGear(this);
        }
        void EnsureInventory()
        {
            if (inventoryInitialized) return;
            inventoryInitialized = true;
            foreach (HuntingFieldItemKind kind in Enum.GetValues(typeof(HuntingFieldItemKind))) stock[kind] = Mathf.Max(0, initialStockPerItem);
        }
        public int Remaining(HuntingFieldItemKind kind)
        { EnsureInventory(); return stock.TryGetValue(kind, out int count) ? count : 0; }
        public void SetStock(HuntingFieldItemKind kind, int count)
        {
            if (!Enum.IsDefined(typeof(HuntingFieldItemKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            EnsureInventory(); stock[kind] = count;
        }
        public static bool IsWire(HuntingFieldItemKind kind) => kind >= HuntingFieldItemKind.NormalAlpha && kind <= HuntingFieldItemKind.SparkBeta;
        static bool IsLight(HuntingFieldItemKind kind) => kind == HuntingFieldItemKind.LightAlpha || kind == HuntingFieldItemKind.LightBeta;
        static bool IsFood(HuntingFieldItemKind k) => k == HuntingFieldItemKind.Meat || k == HuntingFieldItemKind.LargeMeat
            || k == HuntingFieldItemKind.PoisonMeat || k == HuntingFieldItemKind.ParalysisMeat;
        static bool IsDecoy(HuntingFieldItemKind k) => k == HuntingFieldItemKind.Decoy || k == HuntingFieldItemKind.DecoyEV;
        static bool IsBomb(HuntingFieldItemKind k) => k == HuntingFieldItemKind.BlastTrap || k == HuntingFieldItemKind.SleepTrap
            || k == HuntingFieldItemKind.StunTrap || k == HuntingFieldItemKind.FlashBomb;
        static bool IsSpark(HuntingFieldItemKind k) => k == HuntingFieldItemKind.SparkAlpha || k == HuntingFieldItemKind.SparkBeta;
        static int ResistanceIndex(int nativeClass) => Mathf.Clamp(nativeClass - 1, 0, 2);
        // 0x02115F3C..0x0211600C and 0x02112120..0x0211216C.
        // Deliberately preserves the original zero result for maxHP below 100.
        public static float NativeDamage(HuntingFieldItemKind kind, float maxHp, int nativeResistance)
        {
            if (!Finite(maxHp) || maxHp <= 0) return 0;
            int index = ResistanceIndex(nativeResistance);
            int percent = IsBomb(kind) ? (index == 0 ? 40 : index == 1 ? 20 : 10)
                : kind == HuntingFieldItemKind.NormalMine ? (index == 0 ? 50 : index == 1 ? 30 : 10)
                : kind == HuntingFieldItemKind.HugeMine ? (index == 0 ? 70 : index == 1 ? 40 : 10)
                : IsSpark(kind) ? (index == 0 ? 20 : index == 1 ? 10 : 0) : 0;
            return Mathf.Floor(maxHp / 100) * percent;
        }
        // Catalog maps retain serialized ProjectZ enum IDs 0..11 unchanged.
        public static int NativeNameTextId(HuntingFieldItemKind kind)
        {
            int[] ids = { 368,370,374,375,382,377,378,376,362,363,364,365,366,367,369,371,372,373,379,380,381,383 };
            return (int)kind >= 0 && (int)kind < ids.Length ? ids[(int)kind] : -1;
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 p) => Finite(p.x) && Finite(p.y) && Finite(p.z);
        // Runtime table values are 64/128, although help text says 24/48.
        // 0x021270D4..0x02127190 clamps the endpoint using these runtime values.
        public float WireLength(HuntingFieldItemKind kind) => !IsWire(kind) ? 0 : WorldDistance(
            kind == HuntingFieldItemKind.NormalBeta || kind == HuntingFieldItemKind.MagnetBeta || kind == HuntingFieldItemKind.SparkBeta ? 128 : 64);
        public bool TryPreviewWire(HuntingFieldItemKind kind, Vector3 start, Vector3 aim, out Vector3 end)
        {
            end = start;
            if (!IsWire(kind) || !Finite(start) || !Finite(aim)) return false;
            Vector3 direction = aim - start; direction.y = 0;
            end = start + Vector3.ClampMagnitude(direction, WireLength(kind));
            if (area != null && area.TrySampleSurface(end, out var surface, out _)) end.y = surface.y;
            return true;
        }
        public bool IsWireStartOccupied(Vector3 point) => Occupied(point, point, true, FindWireToReplace());
        // A replacement is validated without treating its outgoing slot as an obstacle.
        // Removal still happens only after the new placement has passed every check.
        int FindWireToReplace()
        {
            int count = 0, first = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (!IsWire(items[i].kind)) continue;
                if (first < 0) first = i;
                if (++count >= 2) return first;
            }
            return -1;
        }
        public bool TryPlace(HuntingFieldItemKind kind, Vector3 start, Vector3 end, out HuntingFieldPlacementResult result)
        {
            result = HuntingFieldPlacementResult.Unavailable;
            if (!Application.isPlaying || !isActiveAndEnabled || Time.timeScale <= 0 || !CanOperate || area == null
                || !Enum.IsDefined(typeof(HuntingFieldItemKind), kind)) return false;
            if (Remaining(kind) <= 0) { result = HuntingFieldPlacementResult.NoStock; return false; }
            result = HuntingFieldPlacementResult.InvalidSurface;
            if (!Finite(start) || !Finite(end) || !TryLand(start, out start)) return false;
            if (IsLight(kind) && (clock == null || !clock.IsWildlifeSleepTime))
            { result = HuntingFieldPlacementResult.NightOnly; return false; }
            if (IsWire(kind))
            {
                TryPreviewWire(kind, start, end, out end);
                if (HorizontalSquared(start, end) <= Mathf.Pow(WorldDistance(NativeWireMinimumSpan), 2))
                { result = HuntingFieldPlacementResult.WireTooShort; return false; }
                if (!TryLand(end, out end) || !LandSegment(start, end)) return false;
            }
            else end = start;
            int replace = IsWire(kind) ? FindWireToReplace() : -1;
            if (Occupied(start, end, IsWire(kind), replace)) { result = HuntingFieldPlacementResult.Overlap; return false; }
            var item = new PlacedItem { kind = kind, start = start, end = end, origin = start,
                remaining = IsWire(kind) ? NativeWireLifetimeSeconds : Mathf.Max(.25f, itemLifetimeSeconds) };
            CreateVisual(item);
            // Native tool has two slots and clears the one opposite last placed
            // (0x02126E70..0x02126EA0). Here replacement occurs on valid placement;
            // native preview-start removal still needs input integration.
            if (replace >= 0) RemoveAt(replace);
            items.Add(item); stock[kind]--;
            result = HuntingFieldPlacementResult.Placed; return true;
        }
        bool TryLand(Vector3 point, out Vector3 surface)
        {
            surface = point;
            return area != null && area.TrySampleSurface(point, out surface, out var habitat)
                && habitat == WildlifeHabitat.Land && area.IsPointSafe(surface, habitat) && area.IsSegmentSafe(surface, surface);
        }
        bool LandSegment(Vector3 start, Vector3 end)
        {
            if (!area.IsSegmentSafe(start, end)) return false;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end) / .2f));
            for (int i = 0; i <= steps; i++) if (!TryLand(Vector3.Lerp(start, end, (float)i / steps), out _)) return false;
            return true;
        }
        bool Occupied(Vector3 start, Vector3 end, bool includeAnimals, int skipIndex = -1)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (i == skipIndex) continue;
                var item = items[i];
                if (SegmentDistanceSquared(start, end, item.start, item.end) <= 4 * Clearance * Clearance) return true;
            }
            if (!includeAnimals || area == null) return false;
            foreach (var animal in area.Animals)
                if (animal != null && animal.isActiveAndEnabled && !animal.IsHidden &&
                    PointSegmentDistanceSquared(animal.SurfacePosition, start, end) <= Mathf.Pow(animal.SeparationRadius + Clearance, 2)) return true;
            return false;
        }
        public bool BlocksMovement(Vector3 from, Vector3 to, float radius)
        {
            if (!isActiveAndEnabled) return false;
            float clearanceSquared = Mathf.Pow(Mathf.Max(0, radius) + WireThickness, 2);
            foreach (var item in items)
            {
                if (!IsWire(item.kind) || item.remaining <= 0) continue;
                float before = PointSegmentDistanceSquared(from, item.start, item.end);
                float after = PointSegmentDistanceSquared(to, item.start, item.end);
                // Existing overlaps can separate, but cannot cross the wire.
                if (before < clearanceSquared && after > before && !SegmentsCross(from, to, item.start, item.end)) continue;
                if (SegmentDistanceSquared(from, to, item.start, item.end) < clearanceSquared) return true;
            }
            return false;
        }
        void OnEnable() { if (area != null) area.RegisterFieldGear(this); }
        void OnDisable() { ClearPlacedItems(); if (area != null) area.UnregisterFieldGear(this); }
        void Update() => Tick(Time.deltaTime);
        // Substeps preserve trigger/lifetime ordering when a frame spans many pulses.
        public void Tick(float seconds)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || Time.timeScale <= 0 || !CanOperate || area == null || !Finite(seconds) || seconds <= 0) return;
            while (seconds > 0 && items.Count > 0)
            {
                float step = Mathf.Min(seconds, PulseInterval - pulseElapsed);
                seconds -= step; pulseElapsed += step;
                for (int i = items.Count - 1; i >= 0; i--)
                { items[i].remaining -= step; items[i].age += step; if (items[i].remaining <= 0) RemoveAt(i); }
                if (pulseElapsed + .00001f < PulseInterval) continue;
                pulseElapsed = 0;
                for (int i = items.Count - 1; i >= 0; i--) if (ApplyItem(items[i])) RemoveAt(i);
            }
            if (items.Count == 0) pulseElapsed = 0;
        }
        bool ApplyItem(PlacedItem item)
        {
            if (item.heldTarget != null) return item.heldTarget.IsCollected;
            if (IsBomb(item.kind) && item.age < provisionalBombFuseSeconds) return false;
            // Moving toy path/speed still needs its native motion function traced.
            if (IsDecoy(item.kind))
            {
                float angle = item.age * provisionalDecoySpeed / Mathf.Max(.1f, WorldDistance(32));
                Vector3 aim = item.origin + new Vector3(Mathf.Sin(angle), 0, 1 - Mathf.Cos(angle)) * WorldDistance(32);
                if (TryLand(aim, out var next) && area.IsSegmentSafe(item.start, next) && !OccupiedByOther(item, next))
                    item.start = item.end = next;
            }
            foreach (var animal in area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target == null || !target.CanReceiveFieldEffects) continue;
                float distanceSquared = PointSegmentDistanceSquared(animal.SurfacePosition, item.start, item.end);
                if (IsFood(item.kind))
                {
                    float foodRange = item.kind == HuntingFieldItemKind.LargeMeat ? lureRadius * 2 : lureRadius;
                    if (animal.IsSleeping || animal.IsCaptureAttemptActive || !animal.CanEatHuntingFood || distanceSquared > foodRange * foodRange) continue;
                    if (distanceSquared <= Mathf.Pow(animal.SeparationRadius + .45f, 2))
                    {
                        if (item.kind == HuntingFieldItemKind.PoisonMeat) animal.EatPoisonMeat();
                        if (item.kind == HuntingFieldItemKind.ParalysisMeat) animal.ApplyFieldStun(trapEffectSeconds);
                        animal.EatHuntingFood(); return true;
                    }
                    animal.FollowHuntingFood(item.start, PulseInterval * 2);
                }
                else if (IsLight(item.kind) || IsDecoy(item.kind))
                {
                    bool light = IsLight(item.kind);
                    if (light && (clock == null || !clock.IsWildlifeSleepTime)) continue;
                    // Native 0x0211252C (light) / 0x021123B0 (decoy). Species
                    // resistance must ultimately come from the family-specific row.
                    if (distanceSquared >= Mathf.Pow(WorldDistance(light ? 128 : 96), 2)) continue;
                    int index = ResistanceIndex(target.GetGearResistanceClass(light ? 5 : 6));
                    int chance = light ? (item.kind == HuntingFieldItemKind.LightAlpha ? (index == 0 ? 60 : 0) : (index == 1 ? 60 : 0))
                        : item.kind == HuntingFieldItemKind.Decoy ? (index == 0 ? 60 : index == 1 ? 10 : 0)
                        : (index == 0 ? 100 : index == 1 ? 40 : 0);
                    if (animal.IsFieldLured || animal.RollGearEffect(100) < chance)
                        animal.ApplySupportLure(item.start, PulseInterval * 2, light);
                }
                else if (IsWire(item.kind))
                {
                    if (distanceSquared > Mathf.Pow(animal.SeparationRadius + Clearance, 2) || item.triggered.Contains(animal)) continue;
                    bool applied = false;
                    if (item.kind == HuntingFieldItemKind.MagnetAlpha || item.kind == HuntingFieldItemKind.MagnetBeta)
                    {
                        // Native table +7 and 0x021120E8..0x02112118: 27/0/0 seconds.
                        float hold = ResistanceIndex(target.GetGearResistanceClass(12)) == 0 ? 27 : 0;
                        applied = hold > 0 && animal.ApplyFieldHold(hold);
                    }
                    else if (IsSpark(item.kind)) applied = target.ApplyFieldDamage(NativeDamage(item.kind, target.maxHp, target.GetGearResistanceClass(10))) > 0;
                    if (applied) item.triggered.Add(animal);
                }
                else if (IsBomb(item.kind))
                {
                    // Native auto bomb waits >240 ticks, then >5 ticks. Exact
                    // animation/contact footprint and status durations remain tuning.
                    if (distanceSquared > provisionalBlastRadius * provisionalBlastRadius) continue;
                    target.ApplyFieldDamage(NativeDamage(item.kind, target.maxHp, target.GetGearResistanceClass(IsBomb(item.kind) ? 2 : 7)));
                    if (item.kind == HuntingFieldItemKind.SleepTrap) animal.ApplyFieldSleep(trapEffectSeconds);
                    if (item.kind == HuntingFieldItemKind.StunTrap) animal.ApplyFieldStun(trapEffectSeconds);
                    if (item.kind == HuntingFieldItemKind.FlashBomb) animal.ApplyFieldBlind(trapEffectSeconds);
                }
                else if (distanceSquared <= Mathf.Pow(animal.SeparationRadius + Clearance, 2))
                {
                    if (item.kind == HuntingFieldItemKind.CaptureTrap || item.kind == HuntingFieldItemKind.DigiPrison)
                    {
                        if (target.TryHoldInCaptureTrap()) { item.heldTarget = target; return false; }
                    }
                    else if (item.kind == HuntingFieldItemKind.NormalMine || item.kind == HuntingFieldItemKind.HugeMine)
                    {
                        target.ApplyFieldDamage(NativeDamage(item.kind, target.maxHp, target.GetGearResistanceClass(IsBomb(item.kind) ? 2 : 7)));
                        return true;
                    }
                }
            }
            return IsBomb(item.kind);
        }
        bool OccupiedByOther(PlacedItem owner, Vector3 point)
        {
            foreach (var item in items)
                if (item != owner && PointSegmentDistanceSquared(point, item.start, item.end) < Clearance * Clearance * 4) return true;
            return false;
        }
        public void ClearPlacedItems()
        {
            for (int i = items.Count - 1; i >= 0; i--) RemoveAt(i);
            pulseElapsed = 0; // No refund of consumed inventory.
        }
        void RemoveAt(int index)
        {
            var item = items[index];
            if (item.heldTarget != null) item.heldTarget.ReleaseCaptureTrap();
            if (item.visual != null) DestroyOwnedObject(item.visual);
            items.RemoveAt(index);
        }
        void CreateVisual(PlacedItem item)
        {
            if (IsWire(item.kind))
            {
                item.visual = new GameObject("Field " + item.kind); item.visual.transform.SetParent(transform, false);
                item.line = item.visual.AddComponent<LineRenderer>();
                item.line.useWorldSpace = true; item.line.positionCount = item.points.Length;
                item.line.widthMultiplier = .055f; item.line.sharedMaterial = MaterialFor(item.kind);
                item.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; item.line.receiveShadows = false;
            }
            else
            {
                item.visual = GameObject.CreatePrimitive(IsLight(item.kind) ? PrimitiveType.Sphere : PrimitiveType.Cylinder);
                item.visual.name = "Field " + item.kind; item.visual.transform.SetParent(transform, false);
                var collider = item.visual.GetComponent<Collider>(); collider.enabled = false; DestroyOwnedObject(collider);
                item.visual.transform.localScale = IsLight(item.kind) ? Vector3.one * .35f : new Vector3(.55f, .075f, .55f);
                var renderer = item.visual.GetComponent<Renderer>(); renderer.sharedMaterial = MaterialFor(item.kind);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            UpdateVisual(item);
        }
        Material MaterialFor(HuntingFieldItemKind kind)
        {
            if (materials.TryGetValue(kind, out var material)) return material;
            var shader = fieldShader != null ? fieldShader : Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader == null) return null; // Missing build shader must not break placement or spend stock twice.
            material = new Material(shader) { name = "Hunting field " + kind };
            Color color = IsWire(kind) ? new Color(.9f, .75f, .2f) : IsLight(kind) ? new Color(1, 1, .3f)
                : kind == HuntingFieldItemKind.PoisonMeat ? new Color(.65f, .2f, .75f)
                : kind == HuntingFieldItemKind.Meat ? new Color(.9f, .35f, .25f) : new Color(.25f, .65f, .9f);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            materials.Add(kind, material); return material;
        }
        void LateUpdate() { foreach (var item in items) UpdateVisual(item); }
        Vector3 VisiblePoint(Vector3 p) => curvedWorld != null && curvedWorld.isActiveAndEnabled ? curvedWorld.BendPoint(p) : p;
        void UpdateVisual(PlacedItem item)
        {
            if (item.visual == null) return;
            if (item.line == null) item.visual.transform.position = VisiblePoint(item.start + Vector3.up * .15f);
            else
            {
                for (int i = 0; i < item.points.Length; i++) item.points[i] =
                    VisiblePoint(Vector3.Lerp(item.start, item.end, (float)i / (item.points.Length - 1)) + Vector3.up * .25f);
                item.line.SetPositions(item.points);
            }
        }
        void OnDestroy()
        {
            ClearPlacedItems(); if (area != null) area.UnregisterFieldGear(this);
            foreach (var material in materials.Values) if (material != null) DestroyOwnedObject(material);
            materials.Clear();
        }
        static void DestroyOwnedObject(UnityEngine.Object obj)
        { if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj); }
        static float HorizontalSquared(Vector3 a, Vector3 b) { a.y = b.y = 0; return (a - b).sqrMagnitude; }
        internal static float PointSegmentDistanceSquared(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0; Vector3 ab = b - a; float length = ab.sqrMagnitude;
            return (p - (a + ab * (length > .000001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / length) : 0))).sqrMagnitude;
        }
        static float Cross(Vector3 a, Vector3 b) => a.x * b.z - a.z * b.x;
        static bool SegmentsCross(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 r = b - a, s = d - c; float denominator = Cross(r, s);
            if (Mathf.Abs(denominator) <= .000001f) return false;
            float t = Cross(c - a, s) / denominator, u = Cross(c - a, r) / denominator;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }
        internal static float SegmentDistanceSquared(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            => SegmentsCross(a, b, c, d) ? 0 : Mathf.Min(PointSegmentDistanceSquared(a, c, d), PointSegmentDistanceSquared(b, c, d),
                PointSegmentDistanceSquared(c, a, b), PointSegmentDistanceSquared(d, a, b));
        public static string DisplayName(HuntingFieldItemKind kind, bool korean)
        {
            string[] en = { "Meat", "Poison meat", "Yellow light", "Blue light", "Digi catch", "Sleep bomb", "Stun bomb", "Normal bomb", "Normal wire A", "Normal wire B", "Magnet wire A", "Magnet wire B", "Spark wire A", "Spark wire B", "Large meat", "Paralysis meat", "Decoy", "Decoy EV", "Flash bomb", "Normal mine", "Huge mine", "Digi prison" };
            string[] ko = { "일반 고기", "독 고기", "옐로우 라이트", "블루 라이트", "디지 캐치", "슬립 폭탄", "스턴 폭탄", "일반 폭탄", "노멀 와이어α", "노멀 와이어β", "마그넷 와이어α", "마그넷 와이어β", "스파크 와이어α", "스파크 와이어β", "큰 고기", "마비 고기", "미끼", "미끼EV", "플래시 폭탄", "일반 마인", "휴즈 마인", "디지 프리즌" };
            int index = (int)kind; return index >= 0 && index < en.Length ? (korean ? ko[index] : en[index]) : kind.ToString();
        }
    }
}
