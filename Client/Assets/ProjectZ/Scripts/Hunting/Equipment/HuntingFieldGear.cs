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
    { Placed, NoStock, Overlap, InvalidSurface, NightOnly, WireTooShort, Unavailable, CapacityFull }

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
        public const int NativeWireLifetimeTicks = 601;
        public const float NativeWireLifetimeSeconds = NativeWireLifetimeTicks / 60f;
        public const float NativeWireMinimumSpan = 32;
        public const int NativeFoodCapacity = 10;
        public const int NativeMineTriggerTicks = 2;
        [SerializeField] Shader fieldShader;
        [Header("Provisional tuning - native field table unverified")]
        [SerializeField, Min(0)] int initialStockPerItem = 5;
        [SerializeField, Min(.25f)] float itemLifetimeSeconds = 60;
        const float PulseInterval = .25f, Clearance = .3f, WireThickness = .12f;
        sealed class FoodMeal
        {
            public NdsFoodAnimationClock animation;
            public bool marked, biteLatched;
            public Vector3 approach;
        }
        sealed class PlacedItem
        {
            public HuntingFieldItemKind kind;
            public Vector3 start, end;
            public float remaining, age;
            public int foodPortions;
            public int mineSlot = -1;
            public int wireSlot = -1, wireTicks = NativeWireLifetimeTicks;
            public readonly Dictionary<HuntingWildlifeAgent, FoodMeal> meals = new Dictionary<HuntingWildlifeAgent, FoodMeal>();
            public int bombSlot = -1;
            public Vector3 origin;
            public GameObject visual;
            public LineRenderer line;
            public readonly Vector3[] points = new Vector3[17];
            public HuntingCaptureTarget heldTarget;
            public readonly HashSet<HuntingWildlifeAgent> triggered = new HashSet<HuntingWildlifeAgent>();
        }
        readonly Dictionary<int, Action> placementIntents = new Dictionary<int, Action>();
        internal int PendingNativePlacementCount => placementIntents.Count;
        bool pendingNativeWireAttempt;
        readonly Dictionary<HuntingFieldItemKind, int> stock = new Dictionary<HuntingFieldItemKind, int>();
        HuntingInventory inventory;
        internal void BindInventory(HuntingInventory value) => inventory = value;
        readonly Dictionary<HuntingFieldItemKind, Material> materials = new Dictionary<HuntingFieldItemKind, Material>();
        readonly List<PlacedItem> items = new List<PlacedItem>();
        readonly NdsBombController bombController = new NdsBombController();
        readonly NdsMineController mineController = new NdsMineController();
        // Cancelling an unpaid decoy preview must leave a running light intact.
        readonly NdsSupportLureController lightController = new NdsSupportLureController();
        readonly NdsSupportLureController decoyController = new NdsSupportLureController();
        readonly HashSet<HuntingWildlifeAgent> lightFollowers = new HashSet<HuntingWildlifeAgent>();
        readonly HashSet<HuntingWildlifeAgent> decoyFollowers = new HashSet<HuntingWildlifeAgent>();
        bool nativeLightEnabled;
        int nativeMapVariant;
        readonly Dictionary<HuntingWildlifeAgent, PlacedItem> foodApproaches = new Dictionary<HuntingWildlifeAgent, PlacedItem>();
        readonly Dictionary<HuntingWildlifeAgent, PlacedItem> mineContacts = new Dictionary<HuntingWildlifeAgent, PlacedItem>();
        bool checkingNativeContacts;
        HuntingWildlifeAgent foodActorFilter;
        bool deferFoodAnimation;
        readonly List<HuntingWildlifeAgent> mealScratch = new List<HuntingWildlifeAgent>();
        double nativeTickCarry;
        readonly HashSet<HuntingWildlifeAgent> magnetBoundAnimals = new HashSet<HuntingWildlifeAgent>();
        NdsHuntingRandom nativeRandom = new NdsHuntingRandom(Environment.TickCount);
        public void SetNativeRandom(NdsHuntingRandom value)
            => nativeRandom = value ?? throw new ArgumentNullException(nameof(value));
        HuntingWildlifeArea area;
        CurvedWorldController curvedWorld;
        HuntingDayNightCycle clock;
        HuntingRopeCapture capture;
        float pulseElapsed;
        bool inventoryInitialized;
        int lastWirePlaced;
        public bool NativeWireKindLocked { get; private set; }
        public HuntingFieldItemKind? NativeWireKind { get; private set; }
        public void SetNativeWireKind(HuntingFieldItemKind? kind)
        {
            if (kind.HasValue && !IsWire(kind.Value)) throw new ArgumentOutOfRangeException(nameof(kind));
            NativeWireKind = kind; NativeWireKindLocked = true;
        }
        public void ClearNativeWireKindLock() { NativeWireKindLocked = false; NativeWireKind = null; }
        bool NativeWireAllowed(HuntingFieldItemKind kind)
            => !NativeWireKindLocked || (NativeWireKind.HasValue && NativeWireKind.Value == kind);
        public int PlacedCount
        {
            get
            {
                int count = 0;
                foreach (var item in items) if (!IsFood(item.kind) || item.foodPortions > 0) count++;
                return count;
            }
        }
        public int BombBrightnessHundredths => bombController.BrightnessHundredths;
        public bool HasDecoyPreview => decoyController.DecoyState == 1;
        public Vector3 DecoyPreviewPosition => FindSupport(false)?.start ?? Vector3.zero;
        public int NativeMapVariant => nativeMapVariant;
        public bool NativeLightPulseEnabled => nativeLightEnabled;
        public void SetNativeMapVariant(int variant)
        {
            if (variant < 0 || variant > 31) throw new ArgumentOutOfRangeException(nameof(variant));
            nativeMapVariant = variant; nativeLightEnabled = (variant & 1) != 0;
        }
        public bool TryCommitDecoyDirection(Vector3 aim)
        {
            if (!CanOperate || !isActiveAndEnabled || Time.timeScale <= 0 || !Finite(aim) || !HasDecoyPreview) return false;
            return decoyController.TryCommitDecoyDirection(ToNativeQ12(aim.x), ToNativeQ12(aim.z));
        }
        int ToNativeQ12(float value) => Mathf.RoundToInt(value / WorldDistance(1) * 4096);
        Vector3 FromNativeQ12(int x, int y, float height)
            => new Vector3(x / 4096f * WorldDistance(1), height, y / 4096f * WorldDistance(1));
        PlacedItem FindSupport(bool light)
        {
            foreach (var item in items) if (light ? IsLight(item.kind) : IsDecoy(item.kind)) return item;
            return null;
        }
        public static int BombSubtype(HuntingFieldItemKind kind) => kind switch
        { HuntingFieldItemKind.SleepTrap => 1, HuntingFieldItemKind.StunTrap => 2, HuntingFieldItemKind.FlashBomb => 3, _ => 0 };
        public float ItemLifetimeSeconds => itemLifetimeSeconds;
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
        static HuntingCaptureTool StockTool(HuntingFieldItemKind kind)
            => IsWire(kind) ? HuntingCaptureTool.Wire : HuntingCaptureTool.Bait;
        public int Remaining(HuntingFieldItemKind kind)
        {
            if (inventory != null) return inventory.Count(StockTool(kind), (int)kind);
            EnsureInventory();
            return stock.TryGetValue(kind, out int count) ? count : 0;
        }
        bool TrySpend(HuntingFieldItemKind kind)
        {
            if (inventory != null) return inventory.TrySpend(StockTool(kind), (int)kind);
            if (Remaining(kind) <= 0) return false;
            stock[kind]--;
            return true;
        }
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
        static bool IsMine(HuntingFieldItemKind kind) => kind == HuntingFieldItemKind.NormalMine || kind == HuntingFieldItemKind.HugeMine;
        static bool IsCaptureTrap(HuntingFieldItemKind kind) => kind == HuntingFieldItemKind.CaptureTrap || kind == HuntingFieldItemKind.DigiPrison;
        static int CapacityFamily(HuntingFieldItemKind kind) => IsFood(kind) ? 0 : IsMine(kind) ? 1 : IsBomb(kind) ? 2 : IsCaptureTrap(kind) ? 3 : IsLight(kind) ? 4 : IsDecoy(kind) ? 5 : -1;
        // Native NANR animation0/cell0 NCER bounds; getters use sprite extents,
        // not the animal body radius or the catalog's unrelated32/64 bytes.
        public static Vector2 ContactHalfExtentsUnits(HuntingFieldItemKind kind) => kind switch
        {
            HuntingFieldItemKind.NormalMine => new Vector2(16, 8),
            HuntingFieldItemKind.HugeMine or HuntingFieldItemKind.CaptureTrap => new Vector2(16, 12),
            HuntingFieldItemKind.DigiPrison => new Vector2(28, 16),
            _ => Vector2.zero
        };
        public static bool InsideNativeContact(HuntingFieldItemKind kind, float dx, float dy, float worldUnit)
        {
            if (!Finite(dx) || !Finite(dy) || !Finite(worldUnit) || worldUnit <= 0) return false;
            var half = ContactHalfExtentsUnits(kind);
            return Mathf.Abs(dx) < half.x * worldUnit && Mathf.Abs(dy) < half.y * worldUnit;
        }
        public static int PlacementCapacity(HuntingFieldItemKind kind) => IsCaptureTrap(kind) || IsLight(kind) || IsDecoy(kind) ? 1 : IsFood(kind) || IsMine(kind) || IsBomb(kind) ? 10 : 0;
        public static bool PersistsUntilConsumed(HuntingFieldItemKind kind) => IsFood(kind) || IsMine(kind) || IsCaptureTrap(kind);
        int CapacityCount(HuntingFieldItemKind kind)
        {
            int count = 0, family = CapacityFamily(kind);
            foreach (var item in items)
                if (CapacityFamily(item.kind) == family && (!IsFood(item.kind) || item.foodPortions > 0)) count++;
            return count;
        }
        static bool IsSpark(HuntingFieldItemKind k) => k == HuntingFieldItemKind.SparkAlpha || k == HuntingFieldItemKind.SparkBeta;
        static int ResistanceIndex(int nativeClass) => Mathf.Clamp(nativeClass - 1, 0, 2);
        public static int FoodRadiusUnits(HuntingFieldItemKind kind)
            => kind == HuntingFieldItemKind.LargeMeat ? 256 : IsFood(kind) ? 128 : 0;
        public static int FoodPortions(HuntingFieldItemKind kind)
            => kind == HuntingFieldItemKind.LargeMeat ? 32 : IsFood(kind) ? 16 : 0;
        // Food expires through consumption, not a fixed60-second timer.
        public static float FoodLifetimeSeconds(HuntingFieldItemKind kind)
            => IsFood(kind) ? float.PositiveInfinity : 0;
        // All 16 native flash handlers (event55) use256; explosion event53 uses96.
        // 0x021121A0 rejects distanceSquared >= radiusSquared, including the edge.
        public static int BombRadiusUnits(HuntingFieldItemKind kind)
            => kind == HuntingFieldItemKind.FlashBomb ? 256 : IsBomb(kind) ? 96 : 0;
        public static bool InsideBombRadius(HuntingFieldItemKind kind, float distanceSquared, float unitsToWorld)
        {
            if (!Finite(distanceSquared) || distanceSquared < 0 || !Finite(unitsToWorld) || unitsToWorld <= 0) return false;
            float radius = BombRadiusUnits(kind) * unitsToWorld;
            return distanceSquared < radius * radius;
        }
        // 0x02112310..2368 uses family11 and the flash row 70/0/0.
        public static int FlashChancePercent(int nativeClass)
            => nativeClass >= 0 && nativeClass <= 1 ? 70 : 0;
        public static bool FlashApplies(int nativeClass, int roll)
            => roll >= 0 && roll < FlashChancePercent(nativeClass);
        // 0x02115F3C..0x0211600C and 0x02112120..0x0211216C.
        // Flash event55 bypasses the damage state15, despite its table retaining
        // unused40/20/10 columns. Deliberately preserves zero damage for HP<100.
        public static float NativeDamage(HuntingFieldItemKind kind, float maxHp, int nativeResistance)
        {
            if (!Finite(maxHp) || maxHp <= 0) return 0;
            int index = ResistanceIndex(nativeResistance);
            int percent = IsBomb(kind) && kind != HuntingFieldItemKind.FlashBomb ? (index == 0 ? 40 : index == 1 ? 20 : 10)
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
        int FindWireToReplace()
        {
            int count = 0, candidate = -1;
            for (int i = 0; i < items.Count; i++)
                if (IsWire(items[i].kind))
                {
                    count++;
                    if (items[i].wireSlot != lastWirePlaced) candidate = i;
                }
            return count >= 2 ? candidate : -1;
        }
        int FreeWireSlot(int replace)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                bool used = false;
                for (int i = 0; i < items.Count; i++)
                    if (i != replace && IsWire(items[i].kind) && items[i].wireSlot == slot) used = true;
                if (!used) return slot;
            }
            return -1;
        }
        // Native0x02126E70..EA0 discards the opposite occupied wire slot at
        // gesture start, even when that replacement gesture is later cancelled.
        public bool BeginWireAttempt(HuntingFieldItemKind kind, out HuntingFieldPlacementResult result)
        {
            result = HuntingFieldPlacementResult.Unavailable;
            if (!Application.isPlaying || !isActiveAndEnabled || Time.timeScale <= 0 || !CanOperate || !IsWire(kind) || !NativeWireAllowed(kind)) return false;
            if (Remaining(kind) <= 0) { result = HuntingFieldPlacementResult.NoStock; return false; }
            int replace = FindWireToReplace();
            if (replace >= 0) RemoveAt(replace);
            result = HuntingFieldPlacementResult.Placed; return true;
        }
        static int NativeFieldFamily(HuntingFieldItemKind kind)
            => IsWire(kind) ? 3 : IsFood(kind) ? 4 : IsDecoy(kind) ? 5 : IsLight(kind) ? 6
                : IsBomb(kind) ? 7 : IsMine(kind) ? 8 : IsCaptureTrap(kind) ? 9 : -1;
        bool CanQueuePlacement(HuntingFieldItemKind kind)
            => Application.isPlaying && isActiveAndEnabled && Time.timeScale > 0 && CanOperate && area != null
                && Enum.IsDefined(typeof(HuntingFieldItemKind), kind)
                && (!IsWire(kind) || NativeWireAllowed(kind));
        public bool QueueNativePlacement(HuntingFieldItemKind kind, Vector3 start, Vector3 end,
            Action<HuntingFieldPlacementResult> completion)
        {
            int family = NativeFieldFamily(kind);
            if (!CanQueuePlacement(kind) || family < 0 || placementIntents.ContainsKey(family)) return false;
            placementIntents.Add(family, () =>
            {
                TryPlace(kind, start, end, out var result); completion?.Invoke(result);
            });
            return true;
        }
        public bool QueueNativeWireAttempt(HuntingFieldItemKind kind, Action<HuntingFieldPlacementResult> completion)
        {
            if (!CanQueuePlacement(kind) || !IsWire(kind) || placementIntents.ContainsKey(3)) return false;
            pendingNativeWireAttempt = true;
            placementIntents.Add(3, () =>
            {
                BeginWireAttempt(kind, out var result); completion?.Invoke(result);
            });
            return true;
        }
        public void ClearNativePlacementIntents() { placementIntents.Clear(); pendingNativeWireAttempt = false; }
        void CommitNativePlacement(int family)
        {
            if (!placementIntents.TryGetValue(family, out var apply)) return;
            placementIntents.Remove(family); if (family == 3) pendingNativeWireAttempt = false; apply();
        }
        public bool TryPlace(HuntingFieldItemKind kind, Vector3 start, Vector3 end, out HuntingFieldPlacementResult result)
        {
            result = HuntingFieldPlacementResult.Unavailable;
            if (!Application.isPlaying || !isActiveAndEnabled || Time.timeScale <= 0 || !CanOperate || area == null
                || !Enum.IsDefined(typeof(HuntingFieldItemKind), kind) || (IsWire(kind) && !NativeWireAllowed(kind))) return false;
            if (Remaining(kind) <= 0) { result = HuntingFieldPlacementResult.NoStock; return false; }
            if (PlacementCapacity(kind) > 0 && CapacityCount(kind) >= PlacementCapacity(kind))
            { result = HuntingFieldPlacementResult.CapacityFull; return false; }
            result = HuntingFieldPlacementResult.InvalidSurface;
            if (!Finite(start) || !Finite(end) || !TryLand(start, out start)) return false;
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
            // Check the controllers' own capacity before committing payment.
            // The following synchronous placement owns these slots until it returns.
            if ((IsMine(kind) && mineController.ActiveCount >= NdsMineController.Capacity)
                || (IsBomb(kind) && bombController.ActiveCount >= NdsBombController.Capacity)
                || (IsLight(kind) && lightController.LightState != 0))
            { result = HuntingFieldPlacementResult.CapacityFull; return false; }
            if (!IsDecoy(kind) && !TrySpend(kind))
            { result = HuntingFieldPlacementResult.Unavailable; return false; }
            var item = new PlacedItem { kind = kind, start = start, end = end, origin = start,
                remaining = IsWire(kind) ? NativeWireLifetimeSeconds : PersistsUntilConsumed(kind) || IsBomb(kind) || IsLight(kind) || IsDecoy(kind) ? float.PositiveInfinity : Mathf.Max(.25f, itemLifetimeSeconds),
                foodPortions = FoodPortions(kind) };
            if (IsWire(kind)) { item.wireSlot = FreeWireSlot(replace); lastWirePlaced = item.wireSlot; }
            if (IsMine(kind))
            {
                item.mineSlot = mineController.TryPlace(kind == HuntingFieldItemKind.HugeMine ? 1 : 0);
                if (item.mineSlot < 0) { result = HuntingFieldPlacementResult.CapacityFull; return false; }
            }
            if (IsBomb(kind))
            {
                item.bombSlot = bombController.TryPlace(BombSubtype(kind));
                if (item.bombSlot < 0) { result = HuntingFieldPlacementResult.CapacityFull; return false; }
            }
            if (IsLight(kind) && !lightController.TryPlaceLight(kind == HuntingFieldItemKind.LightBeta ? 1 : 0,
                ToNativeQ12(start.x), ToNativeQ12(start.z), () => nativeRandom.NextRaw(178)))
            { result = HuntingFieldPlacementResult.CapacityFull; return false; }
            if (IsLight(kind))
                foreach (var animal in lightFollowers) if (animal != null) animal.SetNativeLightSourceActive(true);
            if (IsDecoy(kind) && !decoyController.TryPlaceDecoy(kind == HuntingFieldItemKind.DecoyEV ? 1 : 0,
                ToNativeQ12(start.x), ToNativeQ12(start.z)))
            { result = HuntingFieldPlacementResult.CapacityFull; return false; }
            CreateVisual(item);
            // Interactive placement removes the older wire in BeginWireAttempt.
            // Direct API placement also enforces the two-slot controller capacity.
            if (replace >= 0) RemoveAt(replace);
            items.Add(item);
            result = HuntingFieldPlacementResult.Placed; return true;
        }
        internal void BeginGuidedMeal(HuntingWildlifeAgent animal)
        {
            foreach (var food in items)
            {
                if (food.kind != HuntingFieldItemKind.Meat || food.foodPortions <= 0) continue;
                food.foodPortions -= animal.EatHuntingFood(food.foodPortions);
                animal.SetNativeEating(true);
                return;
            }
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
                if (IsFood(item.kind) && item.foodPortions <= 0) continue;
                if (SegmentDistanceSquared(start, end, item.start, item.end) <= 4 * Clearance * Clearance) return true;
            }
            if (!includeAnimals || area == null) return false;
            foreach (var animal in area.Animals)
                if (animal != null && animal.isActiveAndEnabled && !animal.IsHidden &&
                    PointSegmentDistanceSquared(animal.SurfacePosition, start, end) <= Mathf.Pow(animal.SeparationRadius + Clearance, 2)) return true;
            return false;
        }
        // Native wires react to the actor's proposed movement point. They are
        // not static capsules that prevent navigation from reaching that contact.
        public bool BlocksMovement(Vector3 from, Vector3 to, float radius) => false;
        void OnEnable() { if (area != null) area.RegisterFieldGear(this); }
        void OnDisable() { ClearPlacedItems(); if (area != null) area.UnregisterFieldGear(this); }
        void Update() => AdvanceFromUnity(Time.deltaTime);
        internal void AdvanceFromUnity(float seconds)
        {
            if (area != null && area.DrivesNativeTicks) return;
            Tick(seconds);
        }
        // Substeps preserve trigger/lifetime ordering when a frame spans many pulses.
        public void Tick(float seconds)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || Time.timeScale <= 0 || !CanOperate || area == null || !Finite(seconds) || seconds <= 0) return;
            PruneInactiveFoodActors();
            RefreshWireHolds();
            mealScratch.Clear(); mealScratch.AddRange(lightFollowers);
            foreach (var animal in mealScratch)
                if (animal == null || !animal.IsSupportLure(true)) lightFollowers.Remove(animal);
            mealScratch.Clear(); mealScratch.AddRange(decoyFollowers);
            foreach (var animal in mealScratch)
                if (animal == null || !animal.IsSupportLure(false)) decoyFollowers.Remove(animal);
            if (items.Count == 0 && placementIntents.Count == 0)
            {
                foreach (var animal in area.Animals) if (animal != null) animal.TickHuntingFoodDecision(seconds, false);
                return;
            }
            while (seconds > 0 && (items.Count > 0 || placementIntents.Count > 0))
            {
                float step = Mathf.Min(seconds, PulseInterval - pulseElapsed);
                step = Mathf.Min(step, (float)Math.Max(0, 1d / 60 - nativeTickCarry));
                seconds -= step; pulseElapsed += step; nativeTickCarry += step;
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var item = items[i]; if (!IsWire(item.kind)) item.remaining -= step; item.age += step;
                    if (item.remaining <= 0) { RemoveAt(i); continue; }
                }
                if (nativeTickCarry + 1e-8 >= 1d / 60)
                {
                    nativeTickCarry = Math.Max(0, nativeTickCarry - 1d / 60);
                    TickNativeControllers();
                }
                if (pulseElapsed + .00001f < PulseInterval) continue;
                pulseElapsed = 0;
            }
            if (items.Count == 0) { pulseElapsed = 0; nativeTickCarry = 0; }
        }
        // Standalone/manual harness: one actor food/SDK pass then each field
        // family. The live Area runner uses the split APIs around each actor and
        // dispatches post-actor families in its committed loadout order.
        void TickNativeControllers()
        {
            foreach (var animal in area.Animals)
            {
                if (animal == null) continue;
                TickNativeFoodActor(animal); TickNativeFoodIdle(animal); TickNativeFoodAnimation(animal);
            }
            foreach (int family in new[] { 3, 4, 5, 6, 7, 8, 9 }) TickNativeFamily(family);
        }
        internal void TickNativeFoodActor(HuntingWildlifeAgent animal)
        {
            if (animal == null || area == null || !isActiveAndEnabled) return;
            if (foodApproaches.TryGetValue(animal, out var selectedFood))
            {
                if (!animal.HasNativeFoodApproach) foodApproaches.Remove(animal);
                else animal.SetNativeFoodSourceActive(selectedFood.foodPortions > 0);
            }
            foodActorFilter = animal; deferFoodAnimation = true;
            try
            {
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var item = items[i];
                    if (IsFood(item.kind) && AdvanceFoodMeals(item)) { RemoveAt(i); continue; }
                    if (IsFood(item.kind) && animal.NativeInteractionState != 1 && ApplyItem(item)) RemoveAt(i);
                }
                mineContacts[animal] = FirstMineContact(animal.SurfacePosition); checkingNativeContacts = true;
                // Native contact predicates are actor-side. Controllers only
                // advance their placement/explosion/cleanup states afterwards.
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var item = items[i];
                    if (IsMine(item.kind) || item.kind == HuntingFieldItemKind.CaptureTrap || item.kind == HuntingFieldItemKind.DigiPrison)
                        if (ApplyItem(item)) RemoveAt(i);
                }
            }
            finally { foodActorFilter = null; deferFoodAnimation = false; checkingNativeContacts = false; mineContacts.Remove(animal); }
        }
        internal void TickNativeFoodIdle(HuntingWildlifeAgent animal)
        {
            // Idle1 queries input events before its61-update food decision.
            // The actor calls this only after that event phase, before roaming.
            if (animal == null || area == null || !isActiveAndEnabled || animal.NativeInteractionState != 1
                || animal.DidNativeFoodExitBeforeEvents) return;
            animal.TickHuntingFoodDecision(1f / 60, FoodCount() > 0);
            foodActorFilter = animal;
            try
            {
                for (int i = items.Count - 1; i >= 0; i--)
                    if (IsFood(items[i].kind)) ApplyItem(items[i]);
            }
            finally { foodActorFilter = null; }
        }
        internal void TickNativeFoodAnimation(HuntingWildlifeAgent animal)
        {
            if (animal == null) return;
            foreach (var item in items)
                if (item.meals.TryGetValue(animal, out var meal) && animal.IsNativeEating)
                    meal.animation.Advance(1d / 60);
        }
        internal void TickNativeFamily(int family)
        {
            if (area == null || !isActiveAndEnabled) return;
            // Bomb/Mine generic FSM allocates state2 before the same update's
            // slot pass (212485C/2127E40). Light/Decoy entry is already complete
            // and its next transition runs on the following family update.
            if (family == 7 || family == 8 || (family == 3 && pendingNativeWireAttempt)) CommitNativePlacement(family);
            if (family == 3)
            {
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var wire = items[i]; if (!IsWire(wire.kind)) continue;
                    wire.remaining = --wire.wireTicks / 60f;
                    if (wire.wireTicks <= 0) RemoveAt(i);
                }
                RefreshWireHolds();
            }
            else if (family == 4) PruneInactiveFoodActors();
            else if (family == 5) TickSupportControllers(false);
            else if (family == 6) TickSupportControllers(true);
            else if (family == 7) bombController.Tick(ReceiveBombEvent);
            else if (family == 8) mineController.Tick(ReceiveMineEvent);
            else if (family == 9)
            {
                for (int i = items.Count - 1; i >= 0; i--)
                    if (items[i].heldTarget != null && items[i].heldTarget.IsCollected) RemoveAt(i);
            }
            if (family != 7 && family != 8) CommitNativePlacement(family);
        }
        void TickSupportControllers(bool lightFamily)
        {
            var light = lightFamily ? FindSupport(true) : null;
            if (light != null)
            {
                lightController.TickLight(nativeLightEnabled, () => nativeRandom.NextRaw(178), eventId => QueueFieldEvent(light, eventId));
                if (lightController.LightState == 0)
                {
                    foreach (var animal in lightFollowers) if (animal != null) animal.SetNativeLightSourceActive(false);
                    RemoveAt(items.IndexOf(light));
                }
                else RefreshSupport(light, true);
            }
            if (lightFamily) return;
            var decoy = FindSupport(false);
            if (decoy == null) return;
            // 3D adapter: center the native256x192 viewport on the camera ground
            // point. The native controller owns timeout selection and Q12 motion.
            Vector3 center = decoy.origin;
            var input = capture != null ? capture.GetComponent<HuntingCaptureInput>() : null;
            if (input != null && input.targetCamera != null
                && input.TryRopeWorldPoint(input.targetCamera.pixelRect.center, center.y, out var viewCenter)) center = viewCenter;
            int viewportX = (ToNativeQ12(center.x) >> 12) - 128;
            int viewportY = (ToNativeQ12(center.z) >> 12) - 96;
            // A preview is free. Both manual and automatic confirmation invoke
            // the same callback once, before any effects can be dispatched.
            bool committed = true;
            decoyController.TickDecoy(viewportX, viewportY, () => nativeRandom.NextRaw(178),
                (x, y) => DecoyBlocked(decoy, x, y), eventId => QueueFieldEvent(decoy, eventId),
                () => committed = TrySpend(decoy.kind),
                () => { NotifyDecoySourceEnded(decoy.start); int index = items.IndexOf(decoy); if (index >= 0) RemoveAt(index); });
            if (!committed)
            {
                decoyController.Clear();
                RemoveAt(items.IndexOf(decoy));
                return;
            }
            if (decoyController.DecoyState == 0) return;
            Vector3 next = FromNativeQ12(decoyController.DecoyXQ12, decoyController.DecoyYQ12, decoy.start.y);
            if (area.TrySampleSurface(next, out var surface, out _)) next.y = surface.y;
            decoy.start = decoy.end = next;
            if (decoyController.DecoyState == 2) RefreshSupport(decoy, false);
            else if (decoyController.DecoyState == 3) NotifyDecoySourceEnded(decoy.start);
        }
        bool DecoyBlocked(PlacedItem decoy, int x, int y)
        {
            Vector3 point = FromNativeQ12(x, y, decoy.start.y);
            // Original decoy checks the first armed mine before terrain.
            var mine = FirstMineContact(point);
            if (mine != null) { mineController.TryTrigger(mine.mineSlot); return true; }
            return !TryLand(point, out var surface) || !area.IsSegmentSafe(decoy.start, surface);
        }
        PlacedItem FirstMineContact(Vector3 point)
        {
            for (int slot = 0; slot < NdsMineController.Capacity; slot++)
            {
                if (!mineController.IsArmed(slot)) continue;
                foreach (var item in items)
                    if (item.mineSlot == slot && InsideNativeContact(item.kind, point.x - item.start.x,
                        point.z - item.start.z, WorldDistance(1))) return item;
            }
            return null;
        }
        void ClearSupportFollowers(bool light)
        {
            var followers = light ? lightFollowers : decoyFollowers;
            foreach (var animal in followers) if (animal != null) animal.ClearSupportLure(light);
            followers.Clear();
        }
        void EmitSupport(PlacedItem item, bool light, Vector3 position)
        {
            var followers = light ? lightFollowers : decoyFollowers;
            foreach (var animal in area.Animals)
            {
                if (animal == null) continue;
                // Broadcast queues before state, probability and distance tests.
                animal.QueueNativeActorEvent(light ? NdsSupportLureController.LightEvent : NdsSupportLureController.DecoyEvent, () =>
                {
                    var target = animal != null ? animal.GetComponent<HuntingCaptureTarget>() : null;
                    if (target == null || !animal.isActiveAndEnabled || animal.IsHidden || animal.IsSleeping
                        || animal.IsImmobilized || animal.IsCaptureAttemptActive || animal.IsNativeEating || animal.LightRestTicks > 0
                        || !target.CanReceiveFieldEffects || followers.Contains(animal)) return;
                    int index = ResistanceIndex(target.GetGearResistanceClass(light ? 5 : 6));
                    int chance = light ? (item.kind == HuntingFieldItemKind.LightAlpha ? (index == 0 ? 60 : 0) : (index == 1 ? 60 : 0))
                        : item.kind == HuntingFieldItemKind.Decoy ? (index == 0 ? 60 : index == 1 ? 10 : 0)
                        : (index == 0 ? 100 : index == 1 ? 40 : 0);
                    if (animal.RollNativeScaled(32767) % 100 >= chance) return;
                    if (HorizontalSquared(animal.SurfacePosition, position) >= Mathf.Pow(WorldDistance(light ? 128 : 96), 2)) return;
                    if (animal.ApplySupportLure(position, 2f / 60, light))
                    {
                        followers.Add(animal);
                        if (light) animal.SetNativeLightSourceActive(lightController.LightState != 0);
                        else animal.SetNativeDecoySource(position, decoyController.DecoyState == 2);
                    }
                });
            }
        }
        void NotifyDecoySourceEnded(Vector3 position)
        {
            foreach (var animal in decoyFollowers)
                if (animal != null) animal.SetNativeDecoySource(position, false);
        }
        void RefreshSupport(PlacedItem item, bool light)
        {
            var followers = light ? lightFollowers : decoyFollowers;
            mealScratch.Clear(); mealScratch.AddRange(followers);
            foreach (var animal in mealScratch)
            {
                var target = animal != null ? animal.GetComponent<HuntingCaptureTarget>() : null;
                if (target == null || !animal.isActiveAndEnabled || animal.IsHidden || target.IsCollected
                    || !animal.IsSupportLure(light))
                { followers.Remove(animal); continue; }
                // Native flags survive food, sleep, capture and other owners.
                // Only the actor's movement/idle branch clears an ended source.
                if (light) animal.SetNativeLightSourceActive(lightController.LightState != 0);
                else animal.SetNativeDecoySource(item.start, decoyController.DecoyState == 2);
            }
        }
        void QueueFieldEvent(PlacedItem item, int eventId)
        {
            // Each native actor retains only its highest event, first on ties.
            // Broadcast immediately in original controller order; do not resolve
            // spatial checks until the following actor update consumes the slot.
            if (IsMine(item.kind)) DetonateMine(item, item.start);
            else if (IsLight(item.kind) || IsDecoy(item.kind))
            {
                Vector3 source = IsDecoy(item.kind)
                    ? FromNativeQ12(decoyController.DecoyXQ12, decoyController.DecoyYQ12, item.start.y) : item.start;
                EmitSupport(item, IsLight(item.kind), source);
            }
            else ApplyBombEvent(item, eventId, item.start);
        }
        void ReceiveMineEvent(int slot, int eventId, int subtype)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i]; if (item.mineSlot != slot) continue;
                if (eventId == NdsMineController.ReleasedEvent) { RemoveAt(i); return; }
                QueueFieldEvent(item, eventId); return;
            }
        }
        void ReceiveBombEvent(int slot, int eventId, int subtype)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i]; if (item.bombSlot != slot) continue;
                if (eventId == NdsBombController.ReleasedEvent) { RemoveAt(i); return; }
                QueueFieldEvent(item, eventId);
                return;
            }
        }
        void ApplyBombEvent(PlacedItem item, int eventId, Vector3 position)
        {
            foreach (var animal in area.Animals)
            {
                if (animal == null) continue;
                animal.QueueNativeActorEvent(eventId, () =>
                {
                    if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden) return;
                    var target = animal.GetComponent<HuntingCaptureTarget>();
                    bool reacting = animal.IsNativeBombReacting;
                    if (reacting && eventId != NdsBombController.DamageEvent) return;
                    if (target == null || !target.CanReceiveNativeBombEffects) return;
                    float distance = PointSegmentDistanceSquared(animal.SurfacePosition, position, position);
                    if (!InsideBombRadius(item.kind, distance, WorldDistance(1))) return;
                    bool wasNaturallyResting = animal.NativeInteractionState == 4;
                    if (eventId == NdsBombController.DamageEvent)
                    {
                        int resistance = target.GetGearResistanceClass(2);
                        if (animal.BeginNativeBombReaction(position, () => CompleteBombOutcome(animal, item.kind)))
                            target.ApplyNativeBombDamage(NativeDamage(item.kind, target.DamageBasis, resistance));
                    }
                    else if (eventId == NdsBombController.StatusEvent)
                    {
                        animal.ClearShotStop(); animal.CancelNativeGunOutcome(); animal.ScheduleNativeGunReturnToIdle();
                        CompleteBombOutcome(animal, item.kind);
                    }
                    else if (eventId == NdsBombController.FlashEvent)
                    {
                        animal.ClearShotStop(); animal.CancelNativeGunOutcome(); animal.ScheduleNativeGunReturnToIdle();
                        if (FlashApplies(target.GetGearResistanceClass(11), animal.RollNativeScaled(32767) % 100))
                            animal.ApplyNativeBombBlind(10 + animal.RollNativeScaled(20));
                    }
                    if (wasNaturallyResting) animal.ClampNativeRestReactionFatigue();
                });
            }
        }
        void CompleteBombOutcome(HuntingWildlifeAgent animal, HuntingFieldItemKind kind)
        {
            if (animal == null || !animal.isActiveAndEnabled) return;
            var target = animal.GetComponent<HuntingCaptureTarget>();
            if (target == null || target.IsCollected) return;
            // Native0x021121F0 chooses the outcome without an HP/READY check.
            // The actor already enters idle at reaction completion; mine/normal stay there.
            target.CompleteNativeBombReaction();
            if (kind == HuntingFieldItemKind.SleepTrap
                && HuntingGunKit.NativeStatusApplies(animal, target.GetGearResistanceClass(8), 178)) animal.ApplyNativeBombSleep();
            else if (kind == HuntingFieldItemKind.StunTrap
                && HuntingGunKit.NativeStatusApplies(animal, target.GetGearResistanceClass(10), 179)) animal.ApplyNativeBombStun();
        }
        static FoodMeal NewMeal(HuntingCaptureTarget target, Vector3 approach)
        {
            bool marked = target.IsBound;
            var meal = new FoodMeal { marked = marked, approach = approach, animation = new NdsFoodAnimationClock(
                marked ? target.MarkedFoodFirstFrameTicks : target.FoodFirstFrameTicks,
                marked ? target.MarkedFoodSecondFrameTicks : target.FoodSecondFrameTicks,
                marked ? target.MarkedFoodHasBiteFrame : target.FoodHasBiteFrame) };
            return meal;
        }
        void PruneInactiveFoodActors()
        {
            // Disabled/destroyed actors leave Area.Animals and therefore cannot
            // run another actor food phase. Drop only their references; never
            // advance the meal clock or consume a portion during lifecycle cleanup.
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i]; if (!IsFood(item.kind)) continue;
                mealScratch.Clear(); mealScratch.AddRange(item.meals.Keys);
                foreach (var animal in mealScratch)
                    if (animal == null || !animal.isActiveAndEnabled) EndMeal(item, animal);
                if (item.foodPortions <= 0 && item.meals.Count == 0) RemoveAt(i);
            }
            mealScratch.Clear(); mealScratch.AddRange(foodApproaches.Keys);
            foreach (var animal in mealScratch)
            {
                if (animal != null && animal.isActiveAndEnabled) continue;
                foodApproaches.Remove(animal);
                if (animal != null) animal.SetNativeEating(false);
            }
        }
        void EndMeal(PlacedItem item, HuntingWildlifeAgent animal, bool beforeEvents = false)
        {
            item.meals.Remove(animal); foodApproaches.Remove(animal);
            if (animal == null) return;
            if (beforeEvents) animal.FinishNativeFoodBeforeEvents();
            else animal.SetNativeEating(false);
        }
        bool AdvanceFoodMeals(PlacedItem item)
        {
            mealScratch.Clear(); mealScratch.AddRange(item.meals.Keys);
            foreach (var animal in mealScratch)
            {
                if (foodActorFilter != null && animal != foodActorFilter) continue;
                var target = animal != null ? animal.GetComponent<HuntingCaptureTarget>() : null;
                if (target == null || !animal.isActiveAndEnabled || animal.IsHidden || animal.IsSleeping
                    || animal.IsCaptureAttemptActive || animal.IsImmobilized || !animal.IsNativeEating || !target.CanReceiveFieldEffects)
                { EndMeal(item, animal); continue; }
                var meal = item.meals[animal];
                bool markedChanged = meal.marked != target.IsBound;
                animal.ContinueEatingHuntingFood(meal.approach, PulseInterval * 2);
                animal.SetNativeEating(true);
                // Original actor reads the previous SDK frame; mainSprite advances later.
                int frame = meal.animation.CurrentFrameIndex;
                if (frame == 0) meal.biteLatched = false;
                int bites = frame == 1 && !meal.biteLatched ? 1 : 0;
                if (bites != 0) meal.biteLatched = true;
                for (int bite = 0; bite < bites; bite++)
                {
                    // State5 tests food/fullness only on a fresh frame1. Another
                    // animal can empty this source while this meal still waits.
                    if (item.foodPortions <= 0)
                    { EndMeal(item, animal, true); break; }
                    if (item.kind == HuntingFieldItemKind.PoisonMeat) animal.EatPoisonMeat();
                    if (item.kind == HuntingFieldItemKind.ParalysisMeat) animal.EatParalysisMeat();
                    item.foodPortions -= animal.EatHuntingFood(item.foodPortions);
                    if (item.foodPortions <= 0 || !animal.CanContinueEatingHuntingFood)
                    { EndMeal(item, animal, true); break; }
                }
                if (markedChanged && item.meals.ContainsKey(animal)) EndMeal(item, animal);
                if (!deferFoodAnimation && item.meals.ContainsKey(animal)) meal.animation.Advance(1d / 60);
            }
            if (item.foodPortions > 0) return false;
            if (item.visual != null) item.visual.SetActive(false);
            // Keep only inactive meal references until each eater's next frame1;
            // this source no longer occupies a food capacity slot or blocks placement.
            return item.meals.Count == 0;
        }
        PlacedItem NativeWireContact(HuntingWildlifeAgent animal, Vector3 candidate)
        {
            PlacedItem first = null, second = null;
            foreach (var wire in items)
            {
                if (!IsWire(wire.kind) || wire.remaining <= 0) continue;
                if (wire.wireSlot == 0) first = wire;
                else if (wire.wireSlot == 1) second = wire;
            }
            NdsWireContact.Slot Slot(PlacedItem wire) => wire == null ? default : new NdsWireContact.Slot(
                ToNativeQ12(wire.start.x), ToNativeQ12(wire.start.z), ToNativeQ12(wire.end.x), ToNativeQ12(wire.end.z), true,
                wire.kind == HuntingFieldItemKind.MagnetAlpha || wire.kind == HuntingFieldItemKind.MagnetBeta);
            // Explicit 3D footprint adapter: native NCER current-frame W/H has no
            // equivalent in the model animation. Use its authored separation diameter,
            // with surface Z as the native baseline; the contact math remains literal.
            int diameter = ToNativeQ12(animal.SeparationRadius * 2);
            int slot = NdsWireContact.FindFirstContact(ToNativeQ12(candidate.x), ToNativeQ12(candidate.z),
                diameter, diameter, Slot(first), Slot(second));
            return slot == 0 ? first : slot == 1 ? second : null;
        }
        internal bool TryNativeWireContact(HuntingWildlifeAgent animal, Vector3 candidate)
        {
            if (!isActiveAndEnabled || animal == null || animal.IsHidden || animal.IsSleeping || animal.IsImmobilized || !Finite(candidate)) return false;
            var target = animal.GetComponent<HuntingCaptureTarget>();
            if (target == null || target.IsCollected || target.IsTrapApproaching || target.IsTrapHeld) return false;
            var item = NativeWireContact(animal, candidate);
            if (item == null) return false;
            if (item.kind == HuntingFieldItemKind.NormalAlpha || item.kind == HuntingFieldItemKind.NormalBeta)
            {
                NdsWireResponse.GetRepelDirectionQ12(ToNativeQ12(item.start.x), ToNativeQ12(item.start.z),
                    ToNativeQ12(item.end.x), ToNativeQ12(item.end.z), ToNativeQ12(candidate.x), ToNativeQ12(candidate.z), out int dx, out int dy);
                NdsWireResponse.GetRetreatDestinationQ12(ToNativeQ12(animal.SurfacePosition.x), ToNativeQ12(animal.SurfacePosition.z),
                    dx, dy, out int x, out int y);
                animal.ApplyNativeWireResponse(FromNativeQ12(x, y, animal.SurfacePosition.y));
            }
            else if (item.kind == HuntingFieldItemKind.MagnetAlpha || item.kind == HuntingFieldItemKind.MagnetBeta)
            {
                if (target.GetGearResistanceClass(12) < 3 && target.Hp > 0)
                {
                    if (animal.RefreshNativeWireHold(PulseInterval * 2)) magnetBoundAnimals.Add(animal);
                }
                else if (target.Hp > 0) animal.ApplyNativeWireIdle();
            }
            else if (IsSpark(item.kind))
            {
                int resistance = target.GetGearResistanceClass(10);
                target.ApplyFieldDamage(NativeDamage(item.kind, target.DamageBasis, resistance));
                if (target.Hp > 0)
                {
                    if (resistance < 3) animal.ApplyNativeSparkShock();
                    else animal.ApplyNativeWireIdle();
                }
            }
            return true; // Even an immune contact does not commit the candidate.
        }
        bool ApplyItem(PlacedItem item)
        {
            if (item.heldTarget != null) return item.heldTarget.IsCollected;
            if (IsBomb(item.kind)) return false; // Owned by the shared native bomb controller.
            if (IsFood(item.kind) && item.foodPortions <= 0) return false;
            foreach (var animal in area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden
                    || (foodActorFilter != null && foodActorFilter != animal)) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target == null || !target.CanReceiveFieldEffects) continue;
                float distanceSquared = PointSegmentDistanceSquared(animal.SurfacePosition, item.start, item.end);
                if (IsFood(item.kind))
                {
                    // During the lesson the guide owns the cave exit, approach
                    // and meal. A random idle decision must not redirect it.
                    if (animal.Guide != null) continue;
                    if (!ReferenceEquals(NearestFood(animal), item)) continue;
                    bool eating = item.meals.ContainsKey(animal);
                    if (animal.DidNativeFoodExitBeforeEvents || (animal.IsNativeEating && !eating)) continue;
                    if (animal.IsSleeping || animal.IsCaptureAttemptActive || animal.IsImmobilized
                        || !(eating ? animal.CanContinueEatingHuntingFood : animal.CanEatHuntingFood)) continue;
                    Vector3 approach = animal.HasNativeFoodApproach ? animal.NativeFoodApproach
                        : FoodApproachPoint(animal.SurfacePosition, item.start);
                    if (animal.HasNativeFoodApproach && animal.AtNativeFoodApproach)
                    {
                        if (!eating) item.meals.Add(animal, NewMeal(target, approach));
                        foodApproaches[animal] = item;
                        animal.ContinueEatingHuntingFood(approach, PulseInterval * 2);
                        animal.SetNativeEating(true);
                        continue;
                    }
                    if (eating) animal.ContinueEatingHuntingFood(approach, PulseInterval * 2);
                    else
                    {
                        animal.FollowHuntingFood(approach, PulseInterval * 2);
                        if (animal.HasNativeFoodApproach) foodApproaches[animal] = item;
                    }
                }
                else if (IsWire(item.kind))
                {
                    if (ReferenceEquals(NativeWireContact(animal, animal.SurfacePosition), item))
                        TryNativeWireContact(animal, animal.SurfacePosition);
                }
                else if (InsideNativeContact(item.kind, animal.SurfacePosition.x - item.start.x,
                    animal.SurfacePosition.z - item.start.z, WorldDistance(1)))
                {
                    if (item.kind == HuntingFieldItemKind.CaptureTrap || item.kind == HuntingFieldItemKind.DigiPrison)
                    {
                        if (target.TryApproachCaptureTrap(item.start)) { item.heldTarget = target; return false; }
                    }
                    else if (IsMine(item.kind))
                    {
                        // Contact changes armed3->4; controller updates4->6 and
                        // then6 broadcasts event53/type2. No damage on contact.
                        var first = checkingNativeContacts
                            ? (mineContacts.TryGetValue(animal, out var contact) ? contact : null)
                            : FirstMineContact(animal.SurfacePosition);
                        if (ReferenceEquals(first, item)) mineController.TryTrigger(item.mineSlot);
                        return false;
                    }
                }
            }
            return false;
        }
        void DetonateMine(PlacedItem item, Vector3 position)
        {
            float range = WorldDistance(96), radiusSquared = range * range;
            foreach (var animal in area.Animals)
            {
                if (animal == null) continue;
                animal.QueueNativeActorEvent(NdsMineController.DamageEvent, () =>
                {
                    if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden
                        || PointSegmentDistanceSquared(animal.SurfacePosition, position, position) >= radiusSquared) return;
                    var target = animal.GetComponent<HuntingCaptureTarget>();
                    if (target != null && target.CanReceiveNativeBombEffects)
                    {
                        int resistance = target.GetGearResistanceClass(7);
                        bool wasNaturallyResting = animal.NativeInteractionState == 4;
                        if (animal.BeginNativeBombReaction(position, () => CompleteBombOutcome(animal, item.kind)))
                        {
                            target.ApplyNativeBombDamage(NativeDamage(item.kind, target.DamageBasis, resistance));
                            if (wasNaturallyResting) animal.ClampNativeRestReactionFatigue();
                        }
                    }
                });
            }
        }
        internal void ReleaseNativeMagnetHold(HuntingWildlifeAgent animal)
        {
            magnetBoundAnimals.Remove(animal);
            if (animal != null) animal.ReleaseNativeWireHold();
        }
        void RefreshWireHolds()
        {
            bool anyWire = false;
            foreach (var item in items) if (IsWire(item.kind) && item.remaining > 0) { anyWire = true; break; }
            foreach (var animal in magnetBoundAnimals)
            {
                if (animal == null) continue;
                if (anyWire) animal.RefreshNativeWireHold(PulseInterval * 2);
                else animal.ReleaseNativeWireHold();
            }
            if (!anyWire) magnetBoundAnimals.Clear();
        }
        int FoodCount()
        {
            int count = 0;
            foreach (var item in items) if (IsFood(item.kind) && item.foodPortions > 0) count++;
            return count;
        }
        Vector3 FoodApproachPoint(Vector3 animal, Vector3 food)
        {
            food.x += (animal.x < food.x ? -1 : 1) * WorldDistance(16);
            return food;
        }
        PlacedItem NearestFood(HuntingWildlifeAgent animal)
        {
            if (animal.HasNativeFoodApproach && foodApproaches.TryGetValue(animal, out var selected)) return selected;
            PlacedItem nearest = null; float bestDistance = float.PositiveInfinity;
            foreach (var candidate in items)
            {
                if (!IsFood(candidate.kind) || candidate.foodPortions <= 0) continue;
                if (candidate.meals.ContainsKey(animal) && animal.CanContinueEatingHuntingFood) return candidate;
                if (!animal.WantsHuntingFood) continue;
                float distance = PointSegmentDistanceSquared(animal.SurfacePosition, candidate.start, candidate.start);
                float range = WorldDistance(FoodRadiusUnits(candidate.kind));
                if (distance >= range * range || distance >= bestDistance) continue;
                nearest = candidate; bestDistance = distance;
            }
            return nearest;
        }
        bool OccupiedByOther(PlacedItem owner, Vector3 point)
        {
            foreach (var item in items)
                if (item != owner && PointSegmentDistanceSquared(point, item.start, item.end) < Clearance * Clearance * 4) return true;
            return false;
        }
        public void ClearPlacedItems()
        {
            ClearNativePlacementIntents();
            foreach (var animal in foodApproaches.Keys)
                if (animal != null) animal.SetNativeEating(false);
            foodApproaches.Clear();
            for (int i = items.Count - 1; i >= 0; i--) RemoveAt(i);
            pulseElapsed = 0; nativeTickCarry = 0; lastWirePlaced = 0; bombController.Clear(); mineController.Clear();
            lightController.Clear(); decoyController.Clear();
            ClearSupportFollowers(true); ClearSupportFollowers(false); // No refund of consumed inventory.
        }
        void RemoveAt(int index)
        {
            var item = items[index];
            foreach (var animal in item.meals.Keys) if (animal != null) animal.SetNativeEating(false);
            item.meals.Clear();
            if (item.heldTarget != null) item.heldTarget.ReleaseCaptureTrap();
            if (item.visual != null) DestroyOwnedObject(item.visual);
            items.RemoveAt(index);
            RefreshWireHolds();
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
            if (IsDecoy(item.kind)) item.visual.SetActive(decoyController.DecoyVisible);
            if (IsMine(item.kind) && item.mineSlot >= 0) item.visual.SetActive(mineController.GetState(item.mineSlot) < 6);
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
            => HuntingItemText.Field(kind, korean).name;
    }
}
