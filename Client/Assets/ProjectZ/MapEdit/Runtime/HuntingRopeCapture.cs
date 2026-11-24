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
            public string animalId, name;
            public WildlifeHabitat habitat;
            public int capacityCost;
        }
        public HuntingCaptureTool tool = HuntingCaptureTool.Rope;
        public NdsRopeGrade ropeGrade = NdsRopeGrade.DigiAlpha;
        public Sprite ropeIcon, handIcon;
        [SerializeField, Min(.01f)] float ropeBreakDistance = 5.1961524f;
        [SerializeField, Min(0)] int startingGunAmmo = 10;
        public const int MaxEquippedItems = 5;
        public static IReadOnlyList<int> CaptureCapacities { get; } = Array.AsReadOnly(new[] { 32, 64, 96 });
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
        public int CaptureCapacity { get; private set; } = CaptureCapacities[0];
        public bool CaptureCapacityLocked { get; private set; }
        public bool IsLoadoutLocked { get; private set; }
        public int EquippedItemCount => equippedItems.Count;
        public int UsedCaptureCapacity
        {
            get
            {
                int used = 0;
                foreach (var record in collected) used += record.capacityCost;
                return used;
            }
        }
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
        readonly List<(HuntingCaptureTool tool, int variant)> equippedItems = new List<(HuntingCaptureTool, int)>(MaxEquippedItems);
        HuntingCaptureInput input;
        double tickSecondsRemaining;
        Vector2 anchorOffset;
        Vector2 pointerProjectionOffset;
        Vector3 worldPointer;
        Vector3? wireStart;
        Vector3 wireEnd;
        long squaredReachQ12;
        bool tooLong;
        bool CanInteract => input != null && input.AcceptsPlayerInput && Time.timeScale > 0;
        float PixelScale => Mathf.Max(.5f, Screen.height / 720f);

        void Awake()
        {
            input = GetComponent<HuntingCaptureInput>();
            Guns = new HuntingGunKit(startingGunAmmo);
            FieldGear = GetComponent<HuntingFieldGear>();
            if (FieldGear == null) FieldGear = gameObject.AddComponent<HuntingFieldGear>();
            FieldGear.Initialize(input.area, input.curvedWorld);
            if (!IsEquipmentVariant(HuntingCaptureTool.Rope, (int)ropeGrade)) ropeGrade = NdsRopeGrade.DigiAlpha;
            equippedItems.Add((HuntingCaptureTool.Rope, (int)ropeGrade));
            equippedItems.Add((HuntingCaptureTool.Gun, (int)Guns.Selected));
            equippedItems.Add((HuntingCaptureTool.Bait, (int)BaitKind));
            equippedItems.Add((HuntingCaptureTool.Wire, (int)WireKind));
        }
        void OnDisable()
        {
            Guns?.CancelPending();
            CancelPlacement();
            ReleaseRope();
        }

        void Update()
        {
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
                ReleaseRope();
                if (tool == HuntingCaptureTool.Rope) Message = RopeStartMessage;
            }
        }
        void LateUpdate() => TickRope(Time.deltaTime);
        public void SelectTool(HuntingCaptureTool value)
        {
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

        public bool IsToolAvailable(HuntingCaptureTool itemTool)
        {
            if (itemTool == HuntingCaptureTool.Hand || itemTool == HuntingCaptureTool.Move) return true;
            foreach (var item in equippedItems)
                if (item.tool == itemTool) return true;
            return false;
        }

        public bool TryToggleEquipment(HuntingCaptureTool itemTool, int variant)
        {
            if (IsLoadoutLocked || !IsEquipmentVariant(itemTool, variant)) return false;
            if (equippedItems.Remove((itemTool, variant))) return true;
            if (equippedItems.Count >= MaxEquippedItems) return false;
            equippedItems.Add((itemTool, variant));
            return true;
        }

        public void LockLoadout()
        {
            if (IsLoadoutLocked) return;
            IsLoadoutLocked = true;
            NormalizeToolSelection(HuntingCaptureTool.Rope);
            NormalizeToolSelection(HuntingCaptureTool.Gun);
            NormalizeToolSelection(HuntingCaptureTool.Bait);
            NormalizeToolSelection(HuntingCaptureTool.Wire);
            SelectTool(IsToolAvailable(tool) ? tool : HuntingCaptureTool.Hand);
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

        bool CanUseVariant(HuntingCaptureTool itemTool, int variant)
            => IsEquipmentVariant(itemTool, variant) && (!IsLoadoutLocked || IsEquipped(itemTool, variant));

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
            var shot = Guns.Fire(input, position, Time.timeAsDouble);
            LastGunState = shot.State;
            if (shot.Fired) SelectedTarget = shot.Target;
            Message = shot.Message;
        }
        internal void PlaceBait(Vector2 position)
        {
            if (!CanInteract || !CanUseVariant(HuntingCaptureTool.Bait, (int)BaitKind)) return;
            if (!input.TryGetFieldPoint(position, out var point, out _))
            {
                ReportPlacement(HuntingFieldPlacementResult.InvalidSurface);
                return;
            }
            FieldGear.TryPlace(BaitKind, point, point, out var result);
            ReportPlacement(result);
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
            bool placed = FieldGear.TryPlace(WireKind, start, end, out var result);
            if (placed) wireStart = null;
            ReportPlacement(result);
            return placed;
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
            wireStart = wireEnd = point;
            LastPlacement = null;
            Message = WireAimMessage;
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
                HuntingFieldPlacementResult.Placed => "Placed.",
                HuntingFieldPlacementResult.NoStock => "You are out of this item.",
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
            CancelGesture();
            for (int i = marked.Count - 1; i >= 0; i--) if (marked[i] != null) marked[i].Release();
            marked.Clear(); BoundTarget = null;
        }
        internal void RegisterMark(HuntingCaptureTarget target) { if (!marked.Contains(target)) marked.Add(target); }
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
            if (tool != HuntingCaptureTool.Rope || !CanUseVariant(HuntingCaptureTool.Rope, (int)ropeGrade)
                || !CanInteract || input.targetCamera == null || !input.targetCamera.pixelRect.Contains(position)) return false;
            OwnsPointer = true; PointerPosition = position;
            // Enclosure (0x23) and retouch (0x69) are separate native input events.
            var touched = input.FindTarget(position);
            var markedTarget = touched != null ? touched.GetComponent<HuntingCaptureTarget>() : null;
            if (markedTarget != null && marked.Contains(markedTarget) && markedTarget.IsBound)
            {
                BoundTarget = SelectedTarget = markedTarget;
                touched.ClearShotStop();
                IsPulling = true;
                input.TryScreenBounds(touched, out var body, out _);
                anchorOffset = (body.center - input.ProjectCapturePoint(touched.transform.position)) / input.targetCamera.pixelHeight;
                // A tap on the visible body must start slack even on a tall animal.
                pointerProjectionOffset = (position - input.ProjectCapturePoint(touched.SurfacePosition)) / input.targetCamera.pixelHeight;
                RopeState = BoundTarget.GetOrCreateRope();
                MeasureRope();
                Message = "Drag to pull. Move closer to recover rope durability.";
                return true;
            }
            points.Add(position);
            return true;
        }
        public void MoveGesture(Vector2 position)
        {
            if (!OwnsPointer || !CanInteract) return;
            PointerPosition = position;
            if (IsPulling) { CheckRopeReach(); return; }
            if (input.targetCamera == null || !input.targetCamera.pixelRect.Contains(position) || input.IsOverUI(position))
            { Message = "Stroke cancelled outside the play area or over a button."; CancelGesture(); return; }
            if (points.Count > 0 && Vector2.Distance(points[points.Count - 1], position) < 2 * PixelScale) return;
            if (points.Count >= 512) { tooLong = true; return; }
            points.Add(position);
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
            return true;
        }
        bool CheckRopeReach()
        {
            if (!MeasureRope()) return false;
            if (squaredReachQ12 <= NdsRopeRules.BreakDistanceSquaredQ12)
                return true;

            // Resolve the final damage tick before snapping, without applying pull movement.
            StepRope();
            return false;
        }
        public void TickRope(float seconds)
        {
            if (!IsPulling || !CanInteract || seconds <= 0 || RopeState == null) return;
            double left = seconds;
            // Rope balance runs at 60 Hz. Locomotion spends fractional slices
            // of each tick at the render rate, including 120/144 Hz and slow motion.
            while (left > 0.0000001 && IsPulling && BoundTarget != null)
            {
                if (!CheckRopeReach()) break;
                if (tickSecondsRemaining <= 0.0000001)
                {
                    if (!StepRope()) break;
                    tickSecondsRemaining = 1.0 / NdsRopeRules.TicksPerSecond;
                }
                float dt = (float)Math.Min(left, tickSecondsRemaining);
                if (BoundTarget.IsBeingDragged)
                    PullTowardPointer(BoundTarget.Agent, dt);
                left -= dt; tickSecondsRemaining -= dt;
            }
            if (IsPulling) CheckRopeReach();
        }
        void PullTowardPointer(HuntingWildlifeAgent agent, float dt)
        {
            var start = agent.SurfacePosition;
            var direction = worldPointer - start;
            direction.y = 0;
            float gap = WorldDistance(NdsRopeRules.PullDestinationGap);
            var destination = RopeLength > gap ? start + direction * (1f - gap / RopeLength) : start;
            agent.ApplyRopePull(Vector3.MoveTowards(start, destination, RopePullSpeed * BoundTarget.PullSpeedMultiplier * dt), dt);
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
                SnapRope(squaredReachQ12 > NdsRopeRules.BreakDistanceSquaredQ12
                    ? HuntingRopeReleaseReason.Overstretched : HuntingRopeReleaseReason.DurabilityDepleted);
                return false;
            }
            bool strong = RopeState.phase == NdsRopePhase.Strong;
            target.SetRopeDragging(strong && !bracing);
            target.TickRopeResistance(RopeState.phase == NdsRopePhase.Taut || (strong && bracing));
            Message = target.IsExhausted ? "Ready! Release, select HAND, then tap the animal."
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
            target.Release(reason, RopeLength);
            Message = (reason == HuntingRopeReleaseReason.Overstretched ? "Rope snapped: stretched too far." : "Rope snapped: durability ran out.")
                + (target.IsExhausted ? " Select HAND to collect." : " Draw another loop.");
        }
        public bool EndGesture(Vector2 position)
        {
            if (!OwnsPointer) return false;
            if (!CanInteract)
            {
                CancelGesture();
                return false;
            }
            MoveGesture(position);
            if (!OwnsPointer) return false;
            bool success = IsPulling || TryBindLoop();
            bool ready = BoundTarget != null && BoundTarget.IsReadyForCollection;
            CancelGesture();
            Message = success ? (ready ? "Ready! Select HAND, then tap the animal." : RopeRetouchMessage)
                : "Draw around the animal. Rough circles and ovals work.";
            return success;
        }
        bool TryBindLoop()
        {
            if (tooLong || input.area == null || !IsClosedLoop(points, 18 * PixelScale, 48 * PixelScale, out var center)) return false;
            HuntingCaptureTarget best = null; float nearest = float.PositiveInfinity;
            foreach (var animal in input.area.Animals)
            {
                var target = animal != null ? animal.GetComponent<HuntingCaptureTarget>() : null;
                if (target == null || !target.CanReceiveFieldEffects
                    || !input.TryScreenBounds(animal, out var rect, out float depth)) continue;
                // Judge enclosure, not how closely the stroke resembles a perfect circle.
                // 270 degrees accepts a modest gap, but a swipe or half-circle cannot catch.
                if (!EnclosesBody(points, rect)) continue;
                if (!target.Bind(this)) continue;
                if (depth < nearest) { best = target; nearest = depth; }
            }
            AlertNearby(center, best);
            if (best == null) return false;
            BoundTarget = SelectedTarget = best;
            return true;
        }
        void AlertNearby(Vector2 screenCenter, HuntingCaptureTarget enclosed)
        {
            float height = enclosed != null ? enclosed.Agent.SurfacePosition.y
                : input.curvedWorld != null ? input.curvedWorld.groundHeight : 0;
            if (!input.TryRopeWorldPoint(screenCenter, height, out var center)) return;
            bool hit = enclosed != null;
            float awakeRadius = WorldDistance(hit ? NdsRopeRules.BindAlertDistance : NdsRopeRules.MissAlertDistance);
            float sleepingRadius = WorldDistance(hit ? NdsRopeRules.MissAlertDistance : NdsRopeRules.QuietAlertDistance);
            // The enclosure broadcasts once on release. The receiver tests the
            // distance from the stroke center and reacts without getting roped.
            foreach (var animal in input.area.Animals)
            {
                if (animal == null || animal.IsCaptureAttemptActive || animal.IsHidden || animal.IsShotStopped) continue;
                float radius = animal.IsSleeping ? sleepingRadius : awakeRadius;
                if (HuntingWildlifeArea.HorizontalDistanceSquared(center, animal.SurfacePosition) < radius * radius)
                    animal.BeginCaptureAttempt();
            }
        }
        public void CancelGesture()
        {
            // End the grip; the target retains its marker and remaining rope durability.
            if (BoundTarget != null) BoundTarget.EndRopePull();
            OwnsPointer = IsPulling = tooLong = false;
            RopeLength = 0; points.Clear(); RopeState = null; tickSecondsRemaining = 0;
        }
        public bool TrySelectCaptureCapacity(int capacity)
        {
            if (CaptureCapacityLocked || capacity < UsedCaptureCapacity) return false;
            foreach (int choice in CaptureCapacities)
            {
                if (choice != capacity) continue;
                CaptureCapacity = choice;
                return true;
            }
            return false;
        }

        public void LockCaptureCapacity() => CaptureCapacityLocked = true;

        public bool TryCollect(HuntingWildlifeAgent animal)
        {
            if (tool != HuntingCaptureTool.Hand || !Application.isPlaying || !CanInteract || animal == null)
                return false;
            LastCollectionResult = HuntingCollectionResult.None;
            Message = HandMessage;
            var target = animal.GetComponent<HuntingCaptureTarget>();
            SelectedTarget = target;
            if (target == null || !target.IsAvailableForCapture || !target.IsReadyForCollection)
                return false;

            int cost = target.CaptureCapacityCost;
            int available = RemainingCaptureCapacity;
            if (cost > available)
            {
                LastCollectionResult = HuntingCollectionResult.CapacityFull;
                Message = $"Not enough capture storage. Need {cost}G, {available}G available.";
                return false;
            }

            var record = new CaptureRecord
            {
                animalId = animal.animalId,
                name = string.IsNullOrWhiteSpace(target.CaptureDisplayName) ? animal.name : target.CaptureDisplayName,
                habitat = animal.habitat,
                capacityCost = cost
            };
            if (!target.Collect()) return false;
            collected.Add(record); SelectedTarget = null;
            LastCollectionResult = HuntingCollectionResult.Collected;
            Message = "Collected " + record.animalId + "! Total: " + collected.Count;
            Debug.Log("[Wildlife][Collected] " + record.animalId + " | Session total=" + collected.Count, this);
            Captured?.Invoke(record);
            return true;
        }
        public static bool IsClosedLoop(IReadOnlyList<Vector2> polygon, float closeDistance, float minimumLength)
            => IsClosedLoop(polygon, closeDistance, minimumLength, out _);

        static bool IsClosedLoop(IReadOnlyList<Vector2> polygon, float closeDistance, float minimumLength, out Vector2 center)
        {
            center = default;
            if (polygon.Count < 5) return false;
            float length = 0, twiceArea = 0;
            Vector2 min = polygon[0], max = polygon[0];
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i]; var b = polygon[(i + 1) % polygon.Count];
                if (i + 1 < polygon.Count) length += Vector2.Distance(a, b);
                twiceArea += a.x * b.y - b.x * a.y;
                min = Vector2.Min(min, a); max = Vector2.Max(max, a);
            }
            center = (min + max) * .5f;
            float gap = Vector2.Distance(polygon[0], polygon[polygon.Count - 1]);
            float allowedGap = Mathf.Max(closeDistance, Mathf.Max(max.x - min.x, max.y - min.y) * .75f);
            return length >= minimumLength && gap <= Mathf.Min(allowedGap, length * .32f)
                && Mathf.Abs(twiceArea) >= minimumLength * minimumLength * .035f;
        }
        public static bool EnclosesBody(IReadOnlyList<Vector2> polygon, Rect body)
        {
            if (!Contains(polygon, body.center)) return false;
            float sweep = 0;
            for (int i = 1; i < polygon.Count; i++)
                sweep += Vector2.SignedAngle(polygon[i - 1] - body.center, polygon[i] - body.center);
            if (Mathf.Abs(sweep) < 270) return false;
            int contained = 0;
            if (Contains(polygon, body.center + Vector2.right * body.width * .2f)) contained++;
            if (Contains(polygon, body.center - Vector2.right * body.width * .2f)) contained++;
            if (Contains(polygon, body.center + Vector2.up * body.height * .2f)) contained++;
            if (Contains(polygon, body.center - Vector2.up * body.height * .2f)) contained++;
            return contained >= 3;
        }
        public static bool Contains(IReadOnlyList<Vector2> polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                var a = polygon[i]; var b = polygon[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }
    }
}
