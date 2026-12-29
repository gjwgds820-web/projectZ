using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectZ.MapEdit
{
    public enum HuntingCaptureTool { Hand, Rope, Move, Gun, Bait, Wire }
    public enum HuntingCollectionResult { None, Collected, CapacityFull }

    [DefaultExecutionOrder(20), DisallowMultipleComponent, RequireComponent(typeof(HuntingCaptureInput))]
    public sealed class HuntingRopeCapture : MonoBehaviour
    {
        [Serializable] public sealed class CaptureRecord
        {
            public int spawnIndex;
            public string animalId, name;
            public WildlifeHabitat habitat;
            public int capacityCost;
            public ZooRarity rarity;
            public ZooPersonality personality;
        }
        public HuntingCaptureTool tool = HuntingCaptureTool.Rope;
        public NdsRopeGrade ropeGrade = NdsRopeGrade.DigiAlpha;
        public Sprite ropeIcon, handIcon;
        [SerializeField, Min(.01f)] float ropeBreakDistance = 5.1961524f;
        [SerializeField, Min(0)] int startingGunAmmo = 10;
        public const int MaxEquippedItems = 5;
        const string HandMessage = "Tap an animal marked READY to collect it.";
        const string RopeStartMessage = "Circle and release. Then touch the roped animal again and drag.";
        const string RopeRetouchMessage = "Roped. Touch the animal again and drag to pull.";
        const string WireStartMessage = "Tap clear ground to set the wire start.";
        const string WireAimMessage = "Tap beyond 0.6 tiles to set the wire endpoint.";
        public HuntingGunKit Guns { get; private set; }
        public HuntingFieldGear FieldGear { get; private set; }
        public int GunAmmo => Guns?.Ammo ?? 0;
        public float GunCooldownRemaining => Guns?.CooldownRemaining(Time.timeAsDouble) ?? 0;
        public HuntingFieldItemKind BaitKind { get; private set; } = HuntingFieldItemKind.Meat;
        public HuntingFieldItemKind WireKind { get; private set; } = HuntingFieldItemKind.NormalAlpha;
        public bool IsAimingWire => tool == HuntingCaptureTool.Wire && wireStart.HasValue;
        public HuntingFieldPlacementResult? LastPlacement { get; private set; }
        public HuntingGunFireState? LastGunState { get; private set; }
        public HuntingCaptureTarget BoundTarget { get; private set; }
        public HuntingCaptureTarget SelectedTarget { get; private set; }
        public IReadOnlyList<CaptureRecord> Collected => collected;
        public int CaptureCapacity { get; private set; } = ZooState.BaseCaptureLimit;
        public bool CaptureCapacityLocked { get; private set; }
        public bool IsLoadoutLocked { get; private set; }
        internal bool RequireManualLoadout { get; set; }
        internal FirstHuntGuide Tutorial { get; private set; }
        internal void StartTutorial(FirstHuntGuide guide)
        {
            CaptureCapacity = FirstHuntRoster.PairSize;
            Tutorial = guide;
        }
        public int EquippedItemCount => equippedItems.Count;
        internal string[] GearKeys() => equippedItems.ConvertAll(pair =>
            HuntingShop.Item(pair.tool, pair.variant).Key).ToArray();

        internal void ResumeLoadout(HuntingTrip trip)
        {
            equippedItems.Clear();
            foreach (string key in trip.gear)
            {
                var item = HuntingShop.Find(key);
                // A spent consumable stays spent. Do not equip a replacement.
                if (item != null && Inventory.Count(item) > 0) TryToggleEquipment(item.Tool, item.Variant);
            }
            tool = trip.tool;
        }

        internal void ResumeCatch(HuntingTrip trip)
        {
            collected.AddRange(trip.animals);
            if (Tutorial != null && collected.Count > 0) Tutorial.ResumeAfterRabbit();
        }
        internal Func<HuntingWildlifeAgent, CaptureRecord, bool> SaveBeforeCollection;
        // Persistent sessions supply one snapshot before Awake. Standalone fixtures
        // have no player account and exercise the full equipment catalog.
        HuntingInventory inventory;
        internal HuntingInventory Inventory
        {
            get => inventory;
            set
            {
                inventory = value;
                if (!CaptureCapacityLocked) CaptureCapacity = value?.CaptureLimit ?? ZooState.BaseCaptureLimit;
                Guns?.BindInventory(value);
                FieldGear?.BindInventory(value);
            }
        }
        public int UsedCaptureCapacity => collected.Count;
        public int RemainingCaptureCapacity => CaptureCapacity - UsedCaptureCapacity;
        public HuntingCollectionResult LastCollectionResult { get; private set; }
        public IReadOnlyList<HuntingCaptureTarget> MarkedTargets => marked;
        public IReadOnlyList<Vector2> Stroke => points;
        public bool OwnsPointer { get; private set; }
        public bool IsPulling { get; private set; }
        public bool IsApplyingPull => IsPulling && (RopeState?.phase == NdsRopePhase.Taut || RopeState?.phase == NdsRopePhase.Strong);
        public bool IsRecovering => IsPulling && RopeState != null && RopeState.phase == NdsRopePhase.Slack
            && RopeState.remaining < RopeState.maximum;
        public Vector2 PointerPosition { get; private set; }
        public Vector2 RopeAnchor => BoundTarget == null || !BoundTarget.IsAvailableForCapture || input.targetCamera == null ? PointerPosition
            : input.ProjectCapturePoint(BoundTarget.Agent.transform.position) + anchorOffset * input.targetCamera.pixelHeight;
        public Vector2 RopePointerProjectionOffset => IsPulling && input.targetCamera != null
            ? pointerProjectionOffset * input.targetCamera.pixelHeight : Vector2.zero;
        public float RopeLength { get; private set; }
        public float RopeBreakDistance => Mathf.Max(.01f, ropeBreakDistance);
        public float WorldDistance(float nativeDistance) => RopeBreakDistance * (nativeDistance / NdsRopeRules.BreakDistance);
        public float RopePullSpeed => WorldDistance(NdsRopeRules.PullPixelsPerTick) * NdsRopeRules.TicksPerSecond;
        public NdsRopeState RopeState { get; private set; }
        public string Message { get; private set; } = RopeStartMessage;
        public event Action<CaptureRecord> Captured;
        readonly List<Vector2> points = new List<Vector2>();
        readonly List<CaptureRecord> collected = new List<CaptureRecord>();
        readonly List<HuntingCaptureTarget> marked = new List<HuntingCaptureTarget>();
        readonly List<HuntingCaptureTarget> enclosureCandidates = new List<HuntingCaptureTarget>(32);
        readonly List<(HuntingCaptureTool tool, int variant)> equippedItems = new List<(HuntingCaptureTool, int)>(MaxEquippedItems);
        HuntingCaptureInput input;
        double tickSecondsRemaining;
        HuntingWildlifeArea registeredNativeArea;
        HuntingCaptureTarget pendingNativeBreakTarget;
        HuntingRopeReleaseReason pendingNativeBreakReason;
        float pendingNativeBreakLength;
        internal bool HasPendingNativeRopeBreak => pendingNativeBreakTarget != null;
        readonly Queue<Action> nativeInputIntents = new Queue<Action>();
        readonly Queue<Action> nativeDrawingIntents = new Queue<Action>();
        HuntingCaptureTarget pendingRetouchTarget;
        bool nativeGripWarmup;
        Vector2? nativeGunIntent;
        internal bool HasNativeGunIntent => nativeGunIntent.HasValue;
        internal void ClearNativeGunIntent() => nativeGunIntent = null;
        internal bool HasNativeInputIntent => nativeInputIntents.Count > 0 || nativeDrawingIntents.Count > 0;
        internal bool IsNativeGripWarmup => nativeGripWarmup;
        Vector2 anchorOffset;
        Vector2 pointerProjectionOffset;
        Vector3 worldPointer;
        Vector3? wireStart;
        Vector3 wireEnd;
        long squaredReachQ12;
        readonly NdsEnclosureStroke nativeStroke = new NdsEnclosureStroke();
        double nextStrokeTick;
        float NativePixelScale => input.targetCamera.pixelHeight / 192f;
        Vector2 NativePoint(Vector2 screen) => new Vector2((screen.x - input.targetCamera.pixelRect.xMin) / NativePixelScale,
            (input.targetCamera.pixelRect.yMax - screen.y) / NativePixelScale);
        Vector2 ScreenPoint(NdsEnclosurePoint point) => new Vector2(input.targetCamera.pixelRect.xMin + point.X / 4096f * NativePixelScale,
            input.targetCamera.pixelRect.yMax - point.Y / 4096f * NativePixelScale);
        void SampleStroke(Vector2 position)
        {
            var point = NativePoint(position);
            nativeStroke.AdvanceFrame(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.y));
            points.Clear();
            // Draw the still-live samples in chronological order; classification
            // below intentionally reads the original physical slot order instead.
            for (int n = 0; n < NdsEnclosureRules.SlotCount; n++)
            {
                var slot = nativeStroke.Slots[(nativeStroke.NextSlot + n) % NdsEnclosureRules.SlotCount];
                if (slot.Active) points.Add(ScreenPoint(slot.Point));
            }
        }
        bool CanInteract => input != null && input.AcceptsPlayerInput && Time.timeScale > 0;

        void Awake()
        {
            input = GetComponent<HuntingCaptureInput>();
            Guns = new HuntingGunKit(startingGunAmmo);
            FieldGear = GetComponent<HuntingFieldGear>();
            if (FieldGear == null) FieldGear = gameObject.AddComponent<HuntingFieldGear>();
            FieldGear.Initialize(input.area, input.curvedWorld);
            Guns.BindInventory(Inventory);
            FieldGear.BindInventory(Inventory);
            if (!OwnsEquipment(HuntingCaptureTool.Rope, (int)ropeGrade)) ropeGrade = NdsRopeGrade.DigiAlpha;
            if (!RequireManualLoadout)
            {
                TryToggleEquipment(HuntingCaptureTool.Rope, (int)ropeGrade);
                TryToggleEquipment(HuntingCaptureTool.Gun, (int)Guns.Selected);
                TryToggleEquipment(HuntingCaptureTool.Bait, (int)BaitKind);
                TryToggleEquipment(HuntingCaptureTool.Wire, (int)WireKind);
            }
            RegisterNativeController();
        }
        void OnEnable() => RegisterNativeController();
        void RegisterNativeController()
        {
            if (input == null) input = GetComponent<HuntingCaptureInput>();
            var area = input != null ? input.area : null;
            if (registeredNativeArea == area) return;
            if (registeredNativeArea != null) registeredNativeArea.UnregisterRopeCapture(this);
            registeredNativeArea = area;
            if (registeredNativeArea != null) registeredNativeArea.RegisterRopeCapture(this);
        }
        void OnDisable()
        {
            if (registeredNativeArea != null) registeredNativeArea.UnregisterRopeCapture(this);
            registeredNativeArea = null;
            Guns?.CancelPending(); nativeGunIntent = null;
            FieldGear?.ClearNativePlacementIntents();
            CancelPlacement();
            ReleaseRope();
        }

        void Update()
        {
            RegisterNativeController();
            if (Time.timeScale > 0 && Guns.Tick(input, Time.timeAsDouble) is HuntingCaptureTarget hit)
            {
                SelectedTarget = hit;
                if (tool == HuntingCaptureTool.Gun) Message = "Hit.";
            }
            if (BoundTarget != null && (!BoundTarget.IsBound || !BoundTarget.IsAvailableForCapture))
            {
                var target = BoundTarget;
                bool escaped = (target.Agent != null && target.Agent.IsHidden) || target.LastReleaseReason == HuntingRopeReleaseReason.Escaped;
                var reason = escaped ? HuntingRopeReleaseReason.Escaped : HuntingRopeReleaseReason.TargetUnavailable;
                if (target.IsBound) target.Release(reason);
                else ForgetBoundTarget(reason);
            }
            var keys = Keyboard.current;
            if (!CanInteract || keys == null) return;
            if (keys.digit1Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Hand);
            if (keys.digit2Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Rope);
            if (keys.digit3Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Move);
            if (keys.digit4Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Gun);
            if (keys.digit5Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Bait);
            if (keys.digit6Key.wasPressedThisFrame) SelectTool(HuntingCaptureTool.Wire);
            if (keys.escapeKey.wasPressedThisFrame)
            {
                input.CancelPointer();
                if (Tutorial == null) ReleaseRope();
                if (tool == HuntingCaptureTool.Rope) Message = RopeStartMessage;
            }
        }
        void LateUpdate()
        {
            if (registeredNativeArea != null && registeredNativeArea.DrivesNativeTicks) return;
            TickRope(Time.deltaTime);
            TickNativeDrawingForSession();
        }
        internal void TickNativeForSession() => TickRope(1f / NdsRopeRules.TicksPerSecond);
        internal void TickNativeInputControllersForSession()
        {
            if (!CanInteract) return;
            // Native selector4 is the separate grip object +E0 (2118418),
            // updated before actors. Only active grip/input work is advanced.
            foreach (var entry in equippedItems)
                if (NativeEquipmentFamily(entry.tool, entry.variant) == 1)
                { TickNativeForSession(); return; }
        }
        internal void TickNativeDrawingForSession()
        {
            if (CanInteract && nativeDrawingIntents.Count > 0)
                nativeDrawingIntents.Dequeue().Invoke();
        }
        internal void TickNativeControllersForSession()
        {
            if (!CanInteract) return;
            // LockLoadout retains the original first family from the five saved
            // slots. That stable ordered list is the native controller schedule.
            int seen = 0;
            for (int i = 0; i < equippedItems.Count && i < MaxEquippedItems; i++)
            {
                var entry = equippedItems[i];
                int family = NativeEquipmentFamily(entry.tool, entry.variant);
                if (family <= 0 || (seen & (1 << family)) != 0) continue;
                seen |= 1 << family;
                if (family == 1) TickNativeDrawingForSession();
                else if (family == 2) TickNativeGunForSession();
                else if (family >= 3 && FieldGear != null && FieldGear.isActiveAndEnabled)
                    FieldGear.TickNativeFamily(family);
            }
        }
        public void SelectTool(HuntingCaptureTool value)
        {
            if (Tutorial != null && (value != Tutorial.RequiredTool || value == tool)) return;
            if (IsLoadoutLocked)
            {
                if (!IsToolAvailable(value)) return;
                NormalizeToolSelection(value);
            }
            input.CancelPointer();
            tool = value;
            LastPlacement = null;
            LastGunState = null;
            LastCollectionResult = HuntingCollectionResult.None;
            Message = value switch
            {
                HuntingCaptureTool.Rope => RopeStartMessage,
                HuntingCaptureTool.Hand => HandMessage,
                HuntingCaptureTool.Gun => GunAmmo > 0 ? "Tap an animal to briefly stop it. Switch to ROPE to capture." : "No ammo left.",
                HuntingCaptureTool.Bait => "Tap clear ground to place the selected lure.",
                HuntingCaptureTool.Wire => WireStartMessage,
                _ => "Drag to move. Pinch or scroll to zoom."
            };
        }
        public void SelectRopeGrade(NdsRopeGrade grade) => SelectVariant(HuntingCaptureTool.Rope, (int)grade);

        public void SelectGun(HuntingGunId gun) => SelectVariant(HuntingCaptureTool.Gun, (int)gun);

        public void SelectFieldItem(HuntingFieldItemKind item)
        {
            var itemTool = HuntingFieldGear.IsWire(item) ? HuntingCaptureTool.Wire : HuntingCaptureTool.Bait;
            SelectVariant(itemTool, (int)item);
        }

        void SelectVariant(HuntingCaptureTool itemTool, int variant)
        {
            if (!CanUseVariant(itemTool, variant)) return;
            SetSelectedVariant(itemTool, variant);
            SelectTool(itemTool);
        }

        public bool IsEquipped(HuntingCaptureTool itemTool, int variant) => equippedItems.Contains((itemTool, variant));

        internal bool OwnsEquipment(HuntingCaptureTool itemTool, int variant)
            => IsEquipmentVariant(itemTool, variant) && (Inventory == null || Inventory.HasItem(itemTool, variant));

        public bool IsToolAvailable(HuntingCaptureTool itemTool)
        {
            if (itemTool == HuntingCaptureTool.Hand || itemTool == HuntingCaptureTool.Move) return true;
            foreach (var item in equippedItems)
                if (item.tool == itemTool) return true;
            return false;
        }

        public bool TryToggleEquipment(HuntingCaptureTool itemTool, int variant)
        {
            if (IsLoadoutLocked || !OwnsEquipment(itemTool, variant)) return false;
            if (equippedItems.Remove((itemTool, variant))) return true;
            int family = NativeEquipmentFamily(itemTool, variant);
            // Preparation UX: choosing another subtype replaces that family's slot.
            // Native hunt setup0x0211D724 keeps only its first item per family.
            for (int i = 0; i < equippedItems.Count; i++)
                if (NativeEquipmentFamily(equippedItems[i].tool, equippedItems[i].variant) == family)
                { equippedItems[i] = (itemTool, variant); return true; }
            if (equippedItems.Count >= MaxEquippedItems) return false;
            equippedItems.Add((itemTool, variant));
            return true;
        }

        public void LockLoadout()
        {
            if (IsLoadoutLocked) return;
            // Preserve native first-entry semantics if an older saved/inspector
            // loadout contains duplicate families; none can switch subtype in-hunt.
            if (equippedItems.Count > MaxEquippedItems)
                equippedItems.RemoveRange(MaxEquippedItems, equippedItems.Count - MaxEquippedItems);
            var families = new HashSet<int>();
            for (int i = 0; i < equippedItems.Count;)
            {
                var item = equippedItems[i];
                int family = NativeEquipmentFamily(item.tool, item.variant);
                if (family == 0 || !OwnsEquipment(item.tool, item.variant) || !families.Add(family)) equippedItems.RemoveAt(i);
                else i++;
            }
            IsLoadoutLocked = true;
            NormalizeToolSelection(HuntingCaptureTool.Rope);
            NormalizeToolSelection(HuntingCaptureTool.Gun);
            NormalizeToolSelection(HuntingCaptureTool.Bait);
            NormalizeToolSelection(HuntingCaptureTool.Wire);
            FieldGear?.SetNativeWireKind(IsToolAvailable(HuntingCaptureTool.Wire)
                ? WireKind : (HuntingFieldItemKind?)null);
            SelectTool(IsToolAvailable(tool) ? tool : HuntingCaptureTool.Hand);
        }

        // Original family IDs read by hunt setup0x0211D724 and dispatch0x0211F278.
        // ProjectZ's Bait toolbar intentionally groups several distinct native families.
        public static int NativeEquipmentFamily(HuntingCaptureTool itemTool, int variant)
        {
            if (!IsEquipmentVariant(itemTool, variant)) return 0;
            if (itemTool == HuntingCaptureTool.Rope) return 1;
            if (itemTool == HuntingCaptureTool.Gun) return 2;
            if (itemTool == HuntingCaptureTool.Wire) return 3;
            switch ((HuntingFieldItemKind)variant)
            {
                case HuntingFieldItemKind.Meat: case HuntingFieldItemKind.LargeMeat:
                case HuntingFieldItemKind.PoisonMeat: case HuntingFieldItemKind.ParalysisMeat: return 4;
                case HuntingFieldItemKind.Decoy: case HuntingFieldItemKind.DecoyEV: return 5;
                case HuntingFieldItemKind.LightAlpha: case HuntingFieldItemKind.LightBeta: return 6;
                case HuntingFieldItemKind.BlastTrap: case HuntingFieldItemKind.SleepTrap:
                case HuntingFieldItemKind.StunTrap: case HuntingFieldItemKind.FlashBomb: return 7;
                case HuntingFieldItemKind.NormalMine: case HuntingFieldItemKind.HugeMine: return 8;
                case HuntingFieldItemKind.CaptureTrap: case HuntingFieldItemKind.DigiPrison: return 9;
                default: return 0;
            }
        }

        static bool IsEquipmentVariant(HuntingCaptureTool itemTool, int variant)
        {
            switch (itemTool)
            {
                case HuntingCaptureTool.Rope: return (uint)variant < (uint)NdsRopeRules.Grades.Count;
                case HuntingCaptureTool.Gun: return (uint)variant < (uint)HuntingGunKit.All.Count;
                case HuntingCaptureTool.Bait:
                    foreach (var kind in HuntingFieldGear.DeployableKinds)
                        if ((int)kind == variant) return true;
                    return false;
                case HuntingCaptureTool.Wire: return HuntingFieldGear.IsWire((HuntingFieldItemKind)variant);
                default: return false;
            }
        }

        internal bool CanUseVariant(HuntingCaptureTool itemTool, int variant)
            => IsLoadoutLocked ? IsEquipped(itemTool, variant) : OwnsEquipment(itemTool, variant);

        void NormalizeToolSelection(HuntingCaptureTool value)
        {
            int current = value switch
            {
                HuntingCaptureTool.Rope => (int)ropeGrade,
                HuntingCaptureTool.Gun => (int)Guns.Selected,
                HuntingCaptureTool.Bait => (int)BaitKind,
                HuntingCaptureTool.Wire => (int)WireKind,
                _ => -1
            };
            if (IsEquipped(value, current)) return;
            foreach (var item in equippedItems)
            {
                if (item.tool != value) continue;
                SetSelectedVariant(value, item.variant);
                return;
            }
        }

        void SetSelectedVariant(HuntingCaptureTool itemTool, int variant)
        {
            switch (itemTool)
            {
                case HuntingCaptureTool.Rope: ropeGrade = (NdsRopeGrade)variant; break;
                case HuntingCaptureTool.Gun: Guns.Select((HuntingGunId)variant); break;
                case HuntingCaptureTool.Bait: BaitKind = (HuntingFieldItemKind)variant; break;
                case HuntingCaptureTool.Wire: WireKind = (HuntingFieldItemKind)variant; break;
            }
        }

        internal void FireGun(Vector2 position)
        {
            if (!CanInteract || !CanUseVariant(HuntingCaptureTool.Gun, (int)Guns.Selected)) return;
            // Native gun object +5C.Update2125824 consumes input in its
            // post-actor family2 slot. Keep one unconsumed native touch event.
            if (!nativeGunIntent.HasValue) nativeGunIntent = position;
        }
        void TickNativeGunForSession()
        {
            if (!nativeGunIntent.HasValue || !CanInteract) return;
            var position = nativeGunIntent.Value; nativeGunIntent = null;
            var shot = Guns.Fire(input, position, Time.timeAsDouble);
            LastGunState = shot.State;
            if (shot.Fired) SelectedTarget = shot.Target;
            Message = shot.Message;
        }
        internal void PlaceBait(Vector2 position)
        {
            if (!CanInteract || !CanUseVariant(HuntingCaptureTool.Bait, (int)BaitKind)) return;
            if (Tutorial != null)
            {
                ReportPlacement(Tutorial.PlaceBait(position));
                return;
            }
            if (!input.TryGetFieldPoint(position, out var point, out _))
            {
                ReportPlacement(HuntingFieldPlacementResult.InvalidSurface);
                return;
            }
            FieldGear.QueueNativePlacement(BaitKind, point, point, result =>
            {
                if (this != null && isActiveAndEnabled) ReportPlacement(result);
            });
        }
        bool TryGetWireAimPoint(Vector2 position, Vector3 start, out Vector3 point)
        {
            point = default;
            return input.targetCamera != null && input.targetCamera.pixelRect.Contains(position) && !input.IsOverUI(position)
                && input.TryRopeWorldPoint(position, start.y, out point);
        }

        internal bool TapWire(Vector2 position)
        {
            if (!CanInteract || !CanUseVariant(HuntingCaptureTool.Wire, (int)WireKind)) return false;
            if (FieldGear.Remaining(WireKind) == 0)
            {
                CancelPlacement();
                ReportPlacement(HuntingFieldPlacementResult.NoStock);
                return false;
            }
            if (!wireStart.HasValue)
            {
                StartWirePlacement(position);
                return false;
            }

            var start = wireStart.Value;
            if (!TryGetWireAimPoint(position, start, out var end))
            {
                ReportPlacement(HuntingFieldPlacementResult.InvalidSurface);
                return false;
            }
            if (FieldGear.IsWireStartOccupied(start))
            {
                wireStart = null;
                ReportPlacement(HuntingFieldPlacementResult.Overlap);
                return false;
            }
            return FieldGear.QueueNativePlacement(WireKind, start, end, result =>
            {
                if (this == null || !isActiveAndEnabled) return;
                if (result == HuntingFieldPlacementResult.Placed) wireStart = null;
                ReportPlacement(result);
            });
        }

        void StartWirePlacement(Vector2 position)
        {
            if (!input.TryGetFieldPoint(position, out var point, out var habitat) || habitat != WildlifeHabitat.Land)
            {
                ReportPlacement(HuntingFieldPlacementResult.InvalidSurface);
                return;
            }
            if (FieldGear.IsWireStartOccupied(point))
            {
                ReportPlacement(HuntingFieldPlacementResult.Overlap);
                return;
            }
            FieldGear.QueueNativeWireAttempt(WireKind, result =>
            {
                if (this == null || !isActiveAndEnabled) return;
                if (result != HuntingFieldPlacementResult.Placed) { ReportPlacement(result); return; }
                wireStart = wireEnd = point;
                LastPlacement = null;
                Message = WireAimMessage;
            });
        }

        internal void AimWire(Vector2 position)
        {
            if (!IsAimingWire) return;
            var start = wireStart.Value;
            wireEnd = start;
            if (TryGetWireAimPoint(position, start, out var point))
                FieldGear.TryPreviewWire(WireKind, start, point, out wireEnd);
        }
        internal void CancelPlacement()
        {
            if (!wireStart.HasValue) return;
            wireStart = null;
            LastPlacement = null;
            if (tool == HuntingCaptureTool.Wire) Message = WireStartMessage;
        }
        public bool TryGetWirePreview(out Vector2 start, out Vector2 end)
        {
            start = end = default;
            if (!IsAimingWire || input.targetCamera == null) return false;
            start = input.ProjectCapturePoint(wireStart.Value);
            end = input.ProjectCapturePoint(wireEnd);
            return true;
        }
        void ReportPlacement(HuntingFieldPlacementResult result)
        {
            LastPlacement = result;
            Message = result switch
            {
                HuntingFieldPlacementResult.Placed => FieldGear != null && FieldGear.HasDecoyPreview
                    ? "Tap again to choose the decoy direction." : "Placed.",
                HuntingFieldPlacementResult.NoStock => "You are out of this item.",
                HuntingFieldPlacementResult.CapacityFull => "This equipment has reached its placement limit.",
                HuntingFieldPlacementResult.Overlap => tool == HuntingCaptureTool.Wire
                    ? "Choose a path clear of animals and equipment." : "Another item is already placed here.",
                HuntingFieldPlacementResult.InvalidSurface => "Choose a clear spot on land.",
                HuntingFieldPlacementResult.NightOnly => "Lights can be placed only at night.",
                HuntingFieldPlacementResult.WireTooShort => WireAimMessage,
                _ => "This item cannot be placed."
            };
        }
        public void ReleaseRope()
        {
            pendingNativeBreakTarget = null;
            CancelGesture();
            for (int i = marked.Count - 1; i >= 0; i--) if (marked[i] != null) marked[i].Release();
            marked.Clear(); BoundTarget = null;
        }
        internal void RegisterMark(HuntingCaptureTarget target) { if (!marked.Contains(target)) marked.Add(target); }
        // Event35 marks/selects only when the native actor phase receives it.
        internal void AcceptNativeEnclosureMark(HuntingCaptureTarget target)
        {
            if (target != null && target.IsBound) BoundTarget = SelectedTarget = target;
        }
        internal void UnregisterMark(HuntingCaptureTarget target)
        {
            marked.Remove(target);
            if (BoundTarget == target) ForgetBoundTarget(target.LastReleaseReason);
        }

        void ForgetBoundTarget(HuntingRopeReleaseReason reason)
        {
            CancelGesture();
            BoundTarget = null;
            switch (reason)
            {
                case HuntingRopeReleaseReason.Escaped:
                    Message = "The animal reached an escape route. Rope released.";
                    break;
                case HuntingRopeReleaseReason.TargetUnavailable:
                    Message = "The target is unavailable. Rope released.";
                    break;
            }
        }

        public bool BeginGesture(Vector2 position)
        {
            CancelGesture();
            if (pendingNativeBreakTarget != null) return false;
            if (tool != HuntingCaptureTool.Rope || !CanUseVariant(HuntingCaptureTool.Rope, (int)ropeGrade)
                || !CanInteract || input.targetCamera == null || !input.targetCamera.pixelRect.Contains(position)) return false;
            if (Tutorial != null && (Tutorial.RequiredTool != HuntingCaptureTool.Rope ||
                Tutorial.Phase == FirstHuntStep.Pull && (!BoundTarget || !BoundTarget.IsBound ||
                    Tutorial.PickTarget(position) != BoundTarget.Agent))) return false;
            OwnsPointer = true; PointerPosition = position;
            if (Tutorial != null)
            {
                if (Tutorial.Phase == FirstHuntStep.Pull)
                    BeginGrip(BoundTarget.Agent, position);
                else points.Add(position);
                return true;
            }
            // Enclosure (0x23) and retouch (0x69) are separate native input events.
            var touched = input.FindTarget(position);
            var markedTarget = touched != null ? touched.GetComponent<HuntingCaptureTarget>() : null;
            if (markedTarget != null && marked.Contains(markedTarget) && markedTarget.IsBound)
            {
                pendingRetouchTarget = markedTarget;
                var press = position;
                nativeInputIntents.Enqueue(() =>
                {
                    pendingRetouchTarget = null;
                    if (markedTarget == null || !markedTarget.IsBound || !markedTarget.IsAvailableForCapture) return;
                    BoundTarget = SelectedTarget = markedTarget;
                    // Original grip waiting1 emits16/35 before this frame's actor phase.
                    AlertNearby(press, markedTarget);
                    markedTarget.QueueNativeEnclosure(this);
                    BeginGrip(touched, press);
                    nativeGripWarmup = true; // waiting1->2; entry2/update2 contain no arithmetic.
                    Message = "Drag to pull. Move closer to recover rope durability.";
                });
                return true;
            }
            SampleStroke(position);
            nextStrokeTick = Time.timeAsDouble + 1d / NdsRopeRules.TicksPerSecond;
            return true;
        }
        void BeginGrip(HuntingWildlifeAgent touched, Vector2 press)
        {
            IsPulling = true;
            input.TryScreenBounds(touched, out var body, out _);
            anchorOffset = (body.center - input.ProjectCapturePoint(touched.transform.position)) / input.targetCamera.pixelHeight;
            pointerProjectionOffset = (press - input.ProjectCapturePoint(touched.SurfacePosition)) / input.targetCamera.pixelHeight;
            RopeState = BoundTarget.GetOrCreateRope();
            MeasureRope();
        }
        public void MoveGesture(Vector2 position)
        {
            if (!OwnsPointer || !CanInteract) return;
            PointerPosition = position;
            if (IsPulling || pendingRetouchTarget != null) { if (IsPulling) MeasureRope(); return; }
            if (input.targetCamera == null || !input.targetCamera.pixelRect.Contains(position) || input.IsOverUI(position))
            { Message = "Stroke cancelled outside the play area or over a button."; CancelGesture(); return; }
            if (Tutorial != null)
            {
                // Allow an unhurried first loop. Regular rope particles expire after 20 ticks.
                FirstHuntGuide.Sample(points, position, input.targetCamera.pixelHeight);
                return;
            }
            while (Time.timeAsDouble + 1e-9 >= nextStrokeTick)
            {
                SampleStroke(position);
                nextStrokeTick += 1d / NdsRopeRules.TicksPerSecond;
            }
        }
        bool MeasureRope()
        {
            if (BoundTarget == null || !BoundTarget.IsBound || !BoundTarget.IsAvailableForCapture)
            { CancelGesture(); return false; }
            var anchor = BoundTarget.Agent.SurfacePosition;
            if (!input.TryRopeWorldPoint(PointerPosition - RopePointerProjectionOffset, anchor.y, out worldPointer)) return false;
            RopeLength = Vector3.Distance(anchor, worldPointer);
            // The rule only needs distance. Convert the world length to the original Q12 scale.
            float reach = Mathf.Min(2f, RopeLength / RopeBreakDistance);
            int reachQ12 = Mathf.RoundToInt(reach * (NdsRopeRules.BreakDistance * 4096));
            squaredReachQ12 = NdsRopeRules.SquaredLength(reachQ12, 0);
            // Practice uses normal grip geometry without durability loss or a snap.
            if (Tutorial != null)
                RopeState.phase = squaredReachQ12 >= NdsRopeRules.TautDistanceSquaredQ12
                    ? NdsRopePhase.Taut : NdsRopePhase.Slack;
            return true;
        }
        public void TickRope(float seconds)
        {
            if (!CanInteract || seconds <= 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            if (Tutorial != null)
            {
                Tutorial.TickPull(seconds);
                return;
            }
            double left = seconds;
            // The production Area advances the native grip object before actors.
            // Drawing is a separate post-actor object and never runs in this API.
            while (left > 0.0000001)
            {
                if (tickSecondsRemaining <= 0.0000001)
                {
                    if (pendingNativeBreakTarget != null)
                    {
                        // Broken6 emits20 on its following transition, never on the
                        // arithmetic update which first selected broken6.
                        var broken = pendingNativeBreakTarget;
                        pendingNativeBreakTarget = null;
                        broken.QueueNativeRopeBreak(this, pendingNativeBreakReason, pendingNativeBreakLength);
                        broken.ResetNativeRopeWaiting(this);
                        tickSecondsRemaining = 1d / NdsRopeRules.TicksPerSecond;
                    }
                    else if (nativeInputIntents.Count > 0)
                    {
                        nativeInputIntents.Dequeue().Invoke();
                        tickSecondsRemaining = 1d / NdsRopeRules.TicksPerSecond;
                    }
                    else if (nativeGripWarmup)
                    {
                        // Original2->3 restores capacity but has no HP/wear arithmetic.
                        nativeGripWarmup = false;
                        if (RopeState != null) RopeState.capacity = RopeState.maximum;
                        tickSecondsRemaining = 1d / NdsRopeRules.TicksPerSecond;
                    }
                    else
                    {
                        if (!IsPulling || RopeState == null || BoundTarget == null || !MeasureRope()) return;
                        StepRope();
                        tickSecondsRemaining = 1d / NdsRopeRules.TicksPerSecond;
                    }
                }
                float dt = (float)Math.Min(left, tickSecondsRemaining);
                left -= dt; tickSecondsRemaining -= dt;
                if (!IsPulling && pendingNativeBreakTarget == null && nativeInputIntents.Count == 0) break;
            }
        }
        void PullTowardPointer(HuntingWildlifeAgent agent, float dt)
        {
            var start = agent.SurfacePosition;
            var direction = worldPointer - start;
            direction.y = 0;
            float gap = WorldDistance(NdsRopeRules.PullDestinationGap);
            var destination = RopeLength > gap ? start + direction * (1f - gap / RopeLength) : start;
            agent.QueueNativeRopePull(Vector3.MoveTowards(start, destination, RopePullSpeed * BoundTarget.PullSpeedMultiplier * dt), dt);
        }
        bool StepRope()
        {
            if (RopeState == null || BoundTarget == null) return false;
            var target = BoundTarget;
            bool bracing = target.IsBracingAgainstRope;
            int damage = RopeState.StepAtWorldDistance(squaredReachQ12, target.ropeResistanceType, bracing);
            target.Pull(this, damage);
            if (RopeState.IsBroken)
            {
                // Original arithmetic can emit17 before it selects broken6.
                if (!bracing && squaredReachQ12 >= NdsRopeRules.StrongDistanceSquaredQ12)
                    PullTowardPointer(target.Agent, 1f / NdsRopeRules.TicksPerSecond);
                SnapRope(squaredReachQ12 > NdsRopeRules.BreakDistanceSquaredQ12
                    ? HuntingRopeReleaseReason.Overstretched : HuntingRopeReleaseReason.DurabilityDepleted);
                return false;
            }
            bool strong = RopeState.phase == NdsRopePhase.Strong;
            if (strong && !bracing) PullTowardPointer(target.Agent, 1f / NdsRopeRules.TicksPerSecond);
            else target.Agent.QueueNativeRopeReaction(RopeState.phase == NdsRopePhase.Slack ? 37 : 19);
            Message = target.IsReadyForCollection ? "Ready! Release, select HAND, then tap the animal."
                : IsRecovering ? "Rope recovering. Drag outward to pull."
                : !IsApplyingPull ? "Drag outward to pull."
                : RopeState.damageRate == 0 ? "This rope cannot damage the target. Snap it and bind with another grade."
                : strong ? "Strong pull! Move closer before the rope runs out."
                : "Pulling. Move closer to recover rope durability.";
            return true;
        }
        void SnapRope(HuntingRopeReleaseReason reason)
        {
            var target = BoundTarget;
            pendingNativeBreakTarget = target;
            pendingNativeBreakReason = reason;
            pendingNativeBreakLength = RopeLength;
            CancelGesture();
            Message = (reason == HuntingRopeReleaseReason.Overstretched ? "Rope snapped: stretched too far." : "Rope snapped: durability ran out.")
                + (target.IsReadyForCollection ? " Select HAND to collect." : " Draw another loop.");
        }
        public bool EndGesture(Vector2 position)
        {
            if (!OwnsPointer) return false;
            if (!CanInteract || input.targetCamera == null)
            {
                CancelGesture();
                return false;
            }
            if (Tutorial != null && IsPulling)
            {
                PointerPosition = position;
                bool pulled = MeasureRope() && Tutorial.FinishPull();
                ClearGesture(false);
                return pulled;
            }
            if (IsPulling || pendingRetouchTarget != null)
            {
                // Input stores intent. Native grip transitions run before actors.
                // Release wins before additional distance/durability/HP arithmetic.
                var released = pendingRetouchTarget != null ? pendingRetouchTarget : BoundTarget;
                PointerPosition = position;
                nativeInputIntents.Enqueue(() =>
                {
                    if (released != null && released.IsBound)
                    {
                        // State2 release returns1 without target event18; states3/4/5 emit18.
                        if (!nativeGripWarmup) released.QueueNativeRopeRelease(this);
                        released.ResetNativeRopeWaiting(this);
                    }
                    nativeGripWarmup = false;
                    ClearGesture(false);
                    Message = released != null && released.IsReadyForCollection
                        ? "Ready! Select HAND, then tap the animal." : RopeRetouchMessage;
                });
                // Preserve controller grip/state until its native phase consumes intent.
                OwnsPointer = false;
                return true;
            }
            else
            {
                // Release classifies the existing trail; NDS does not append a
                // release point or advance sample animations before this check.
                PointerPosition = position;
                if (!input.targetCamera.pixelRect.Contains(position) || input.IsOverUI(position)) CancelGesture();
            }
            if (!OwnsPointer) return false;
            if (Tutorial != null)
            {
                FirstHuntGuide.Sample(points, position, input.targetCamera.pixelHeight);
                bool hit = Tutorial.TryLoop(points);
                ClearGesture(false);
                return hit;
            }
            var releasedSlots = new NdsEnclosureSlot[nativeStroke.Slots.Count];
            for (int i = 0; i < releasedSlots.Length; i++) releasedSlots[i] = nativeStroke.Slots[i];
            int releasedSamples = nativeStroke.SampleCounter;
            bool classified = NdsEnclosureRules.Classify(releasedSlots, releasedSamples, out _);
            nativeDrawingIntents.Enqueue(() =>
            {
                bool queued = TryBindLoop(releasedSlots, releasedSamples);
                Message = queued ? RopeRetouchMessage : "Draw around the animal. Rough circles and ovals work.";
            });
            ClearGesture(false);
            return classified;
        }
        bool TryBindLoop(IReadOnlyList<NdsEnclosureSlot> slots, int sampleCounter)
        {
            if (input.area == null || !NdsEnclosureRules.Classify(slots, sampleCounter, out var nativeCenter)) return false;
            int centerX = nativeCenter.X >> 12, centerY = nativeCenter.Y >> 12;
            // The native notification stores ASR-12 integer coordinates. Keep
            // its center identical to the geometric query, including fractions.
            var center = ScreenPoint(NdsEnclosurePoint.Pixels(centerX, centerY));
            enclosureCandidates.Clear();
            int greatestY = -4096, slotIndex = 0;
            // 0x02065818: scan 32 actor slots and append each overlapping actor
            // that establishes a new Y maximum. Query all candidates before
            // dispatching: HP/mark eligibility belongs to the event receiver.
            foreach (var animal in input.area.Animals)
            {
                if (slotIndex++ >= 32) break;
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden
                    || !input.TryScreenBounds(animal, out var rect, out _)) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target == null || !target.IsAvailableForCapture) continue;
                var topLeft = NativePoint(new Vector2(rect.xMin, rect.yMax));
                var bottomRight = NativePoint(new Vector2(rect.xMax, rect.yMin));
                if (!NdsEnclosureRules.Overlaps(centerX, centerY, Mathf.FloorToInt(topLeft.x), Mathf.FloorToInt(topLeft.y),
                    Mathf.FloorToInt(bottomRight.x), Mathf.FloorToInt(bottomRight.y))) continue;
                int y = Mathf.FloorToInt(NativePoint(input.ProjectCapturePoint(animal.SurfacePosition)).y * 4096);
                if (y <= greatestY) continue;
                greatestY = y;
                enclosureCandidates.Add(target);
            }
            bool queued = false;
            if (enclosureCandidates.Count == 0) AlertNearby(center, null);
            foreach (var target in enclosureCandidates)
            {
                // 0x02117F24..0x02117F5C: each geometric hit broadcasts first,
                // then queues the enclosure event (0x23). A target that cannot
                // accept35 in its current state still causes the hit-radius notification.
                AlertNearby(center, target);
                if (target.QueueNativeEnclosure(this)) queued = true;
            }
            enclosureCandidates.Clear();
            return queued;
        }
        void AlertNearby(Vector2 screenCenter, HuntingCaptureTarget enclosed)
        {
            float height = enclosed != null ? enclosed.Agent.SurfacePosition.y
                : input.curvedWorld != null ? input.curvedWorld.groundHeight : 0;
            if (!input.TryRopeWorldPoint(screenCenter, height, out var center)) return;
            int strength = enclosed != null ? 2 : 1;
            // Native broadcast16 carries pointer and strength. The actor decides
            // state eligibility, drowsy strength reduction and strict distance at
            // receipt; enclosure35 wins that actor's shared priority slot.
            foreach (var animal in input.area.Animals)
                if (animal != null) animal.QueueNativeDisturbance(center, strength);
        }
        public void CancelGesture() => ClearGesture(true);
        void ClearGesture(bool discardIntents)
        {
            if (discardIntents)
            {
                nativeInputIntents.Clear(); nativeDrawingIntents.Clear(); pendingRetouchTarget = null; nativeGripWarmup = false;
            }
            // UI cancellation is distinct from a proven native pointer-release18.
            if (BoundTarget != null) BoundTarget.EndRopePull();
            OwnsPointer = IsPulling = false;
            nativeStroke.Clear(); nextStrokeTick = 0;
            RopeLength = 0; points.Clear(); RopeState = null; tickSecondsRemaining = 0;
        }
        public void LockCaptureCapacity() => CaptureCapacityLocked = true;

        public bool TryCollect(HuntingWildlifeAgent animal)
        {
            if (tool != HuntingCaptureTool.Hand || !Application.isPlaying || !CanInteract || animal == null)
                return false;
            if (Tutorial != null && (Tutorial.Phase != FirstHuntStep.Collect || Tutorial.Target != animal)) return false;
            LastCollectionResult = HuntingCollectionResult.None;
            Message = HandMessage;
            var target = animal.GetComponent<HuntingCaptureTarget>();
            SelectedTarget = target;
            if (target == null || !target.IsAvailableForCapture || !target.IsReadyForCollection)
                return false;

            if (RemainingCaptureCapacity <= 0)
            {
                LastCollectionResult = HuntingCollectionResult.CapacityFull;
                Message = "All slots are full. Return to the zoo.";
                return false;
            }

            var record = new CaptureRecord
            {
                animalId = animal.animalId,
                name = string.IsNullOrWhiteSpace(target.CaptureDisplayName) ? animal.name : target.CaptureDisplayName,
                habitat = animal.habitat,
                rarity = target.Rarity,
                personality = target.Personality,
                // Keep the legacy archive field readable. Each animal now takes one slot.
                capacityCost = 1
            };
            // The eligibility checks above match Collect. Commit before hiding the
            // actor so a failed disk write leaves it available for the same tap.
            if (SaveBeforeCollection != null && !SaveBeforeCollection(animal, record))
            {
                Message = "Could not save. Tap the animal to retry.";
                return false;
            }
            if (!target.Collect()) return false;
            collected.Add(record); SelectedTarget = null;
            Tutorial?.Collected(animal);
            LastCollectionResult = HuntingCollectionResult.Collected;
            Message = "Collected " + record.animalId + "! Total: " + collected.Count;
            Debug.Log("[Wildlife][Collected] " + record.animalId + " | Session total=" + collected.Count, this);
            Captured?.Invoke(record);
            return true;
        }
    }
}
