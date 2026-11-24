using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectZ.MapEdit
{
    public enum HuntingFieldItemKind
    {
        Meat, LargeMeat, PoisonMeat, ParalysisMeat,
        NormalAlpha, NormalBeta, MagnetAlpha, MagnetBeta, SparkAlpha, SparkBeta,
        Decoy, DecoyEv, YellowLight, BlueLight
    }

    public enum HuntingFieldPlacementResult { Placed, NoStock, InvalidSurface, Overlap, Unavailable, WireTooShort, NightOnly }

    [DefaultExecutionOrder(60), DisallowMultipleComponent]
    public sealed class HuntingFieldGear : MonoBehaviour
    {
        enum Effect { Attract, Poison, Paralyze, Block, Hold, Spark, Decoy, DecoyEv, YellowLight, BlueLight }

        readonly struct Item
        {
            public readonly string korean, english;
            public readonly int stock;
            public readonly float lifetime, range, duration;
            public readonly Effect effect;
            public readonly Color tint;
            public bool IsWire => effect is Effect.Block or Effect.Hold or Effect.Spark;
            public bool IsDecoy => effect is Effect.Decoy or Effect.DecoyEv;
            public bool IsLight => effect is Effect.YellowLight or Effect.BlueLight;
            public bool IsSupport => IsDecoy || IsLight;

            public Item(string korean, string english, int stock, float lifetime, float range,
                Effect effect, Color tint, float duration = 0)
            {
                this.korean = korean; this.english = english; this.stock = stock;
                this.lifetime = lifetime; this.range = range; this.effect = effect;
                this.tint = tint; this.duration = duration;
            }
        }

        sealed class Placement
        {
            public Item item;
            public float timeLeft;
            public Vector3[] ground;
            public Bounds bounds;
            public LineRenderer marker;
            public Vector3[] markerPoints, curvedMarkerPoints;
            public HashSet<HuntingWildlifeAgent> triggered;
            public HashSet<HuntingWildlifeAgent> followers;
            public Light lamp;
            public Vector3 heading;
            public float turnIn;
            public bool IsWire => item.IsWire;
            public bool IsDecoy => item.IsDecoy;
            public bool IsLight => item.IsLight;
        }

        // Food range is in world units. Wire and support lure ranges are native pixels.
        static readonly Item[] Items =
        {
            new Item("일반 고기", "Meat", 5, 28, 6, Effect.Attract, new Color32(255, 160, 112, 255)),
            new Item("큰 고기", "Large Meat", 3, 38, 11, Effect.Attract, new Color32(255, 205, 127, 255)),
            new Item("독 고기", "Poison Meat", 3, 28, 6, Effect.Poison, new Color32(212, 158, 255, 255)),
            new Item("마비 고기", "Paralysis Meat", 3, 28, 6, Effect.Paralyze, new Color32(255, 232, 118, 255), 2),
            new Item("노멀 와이어 α", "Normal Wire α", 3, WireLifetime, 64, Effect.Block, new Color32(226, 226, 211, 255)),
            new Item("노멀 와이어 β", "Normal Wire β", 2, WireLifetime, 128, Effect.Block, new Color32(226, 226, 211, 255)),
            new Item("마그넷 와이어 α", "Magnet Wire α", 3, WireLifetime, 64, Effect.Hold, new Color32(128, 213, 255, 255)),
            new Item("마그넷 와이어 β", "Magnet Wire β", 2, WireLifetime, 128, Effect.Hold, new Color32(128, 213, 255, 255)),
            new Item("스파크 와이어 α", "Spark Wire α", 3, WireLifetime, 64, Effect.Spark, new Color32(255, 212, 89, 255)),
            new Item("스파크 와이어 β", "Spark Wire β", 2, WireLifetime, 128, Effect.Spark, new Color32(255, 212, 89, 255)),
            new Item("이동 미끼", "Moving Decoy", 2, DecoyLifetime, 96, Effect.Decoy, new Color32(242, 156, 88, 255)),
            new Item("이동 미끼 EV", "Moving Decoy EV", 2, DecoyLifetime, 96, Effect.DecoyEv, new Color32(136, 226, 175, 255)),
            new Item("옐로우 라이트", "Yellow Light", 2, LightLifetime, 128, Effect.YellowLight, new Color32(255, 222, 133, 255)),
            new Item("블루 라이트", "Blue Light", 2, LightLifetime, 128, Effect.BlueLight, new Color32(135, 204, 255, 255))
        };

        public static IReadOnlyList<HuntingFieldItemKind> FoodKinds { get; } = System.Array.AsReadOnly(new[]
        {
            HuntingFieldItemKind.Meat, HuntingFieldItemKind.LargeMeat,
            HuntingFieldItemKind.PoisonMeat, HuntingFieldItemKind.ParalysisMeat
        });
        public static IReadOnlyList<HuntingFieldItemKind> BaitKinds { get; } = System.Array.AsReadOnly(new[]
        {
            HuntingFieldItemKind.Meat, HuntingFieldItemKind.LargeMeat,
            HuntingFieldItemKind.PoisonMeat, HuntingFieldItemKind.ParalysisMeat,
            HuntingFieldItemKind.Decoy, HuntingFieldItemKind.DecoyEv, HuntingFieldItemKind.YellowLight, HuntingFieldItemKind.BlueLight
        });
        public static IReadOnlyList<HuntingFieldItemKind> TrapKinds { get; } = System.Array.Empty<HuntingFieldItemKind>();
        public static IReadOnlyList<HuntingFieldItemKind> DeployableKinds => BaitKinds;
        public static IReadOnlyList<HuntingFieldItemKind> WireKinds { get; } = System.Array.AsReadOnly(new[]
        {
            HuntingFieldItemKind.NormalAlpha, HuntingFieldItemKind.NormalBeta, HuntingFieldItemKind.MagnetAlpha,
            HuntingFieldItemKind.MagnetBeta, HuntingFieldItemKind.SparkAlpha, HuntingFieldItemKind.SparkBeta
        });

        const float WireRadius = .08f;
        const int WireSlots = 2;
        const float WireLifetime = 601f / NdsRopeRules.TicksPerSecond;
        // The ROM night-light counter starts at 4860 ticks.
        const float LightLifetime = 4860f / NdsRopeRules.TicksPerSecond;
        const float DecoyLifetime = 34f;
        const float DecoySpeed = .85f;
        const float DecoyTurnInterval = 3f;
        const float WireMinimumPixels = 32;
        const float PlacementClearance = .3f;
        const float ContactHeight = .4f;
        const float SurfaceSampleSpacing = .25f;
        const float FoodRefreshInterval = 61f / NdsRopeRules.TicksPerSecond;
        const float SupportRefreshInterval = .5f;
        readonly int[] stock = new int[Items.Length];
        readonly List<Placement> placements = new List<Placement>();
        readonly List<Vector3> wireSamples = new List<Vector3>();
        Dictionary<HuntingWildlifeAgent, Vector3> previousPositions = new Dictionary<HuntingWildlifeAgent, Vector3>();
        Dictionary<HuntingWildlifeAgent, Vector3> currentPositions = new Dictionary<HuntingWildlifeAgent, Vector3>();
        HuntingWildlifeArea area;
        CurvedWorldController curve;
        HuntingDayNightCycle clock;
        Material markerMaterial;
        float foodRefresh, supportRefresh;
        int blockingWireCount;
        bool markersWereCurved;

        public int PlacedCount => placements.Count;

        public static bool IsWire(HuntingFieldItemKind kind)
            => IsValid(kind) && Items[(int)kind].IsWire;

        public static string DisplayName(HuntingFieldItemKind kind, bool korean)
        {
            if (!IsValid(kind)) return "";
            var item = Items[(int)kind];
            return korean ? item.korean : item.english;
        }

        public int Remaining(HuntingFieldItemKind kind) => IsValid(kind) ? stock[(int)kind] : 0;

        public float WireLength(HuntingFieldItemKind kind)
            => IsWire(kind) ? WorldDistance(Items[(int)kind].range) : 0;

        float WorldDistance(float nativePixels)
        {
            float spacing = Mathf.Sqrt(3);
            if (area != null && area.map != null)
            {
                var map = area.map;
                spacing = map.transform.TransformVector(map.CellPosition(Vector2Int.right) -
                    map.CellPosition(Vector2Int.zero)).magnitude;
            }
            return spacing * 3f * nativePixels / NdsRopeRules.BreakDistance;
        }

        void Awake()
        {
            for (int index = 0; index < Items.Length; index++) stock[index] = Items[index].stock;
        }

        public void Initialize(HuntingWildlifeArea area, CurvedWorldController curvedWorld = null, HuntingDayNightCycle dayNight = null)
        {
            if (this.area != area && this.area != null)
            {
                this.area.UnregisterFieldGear(this);
                ClearPlacements();
            }
            this.area = area;
            curve = curvedWorld != null ? curvedWorld : GetComponent<CurvedWorldController>();
            clock = dayNight != null ? dayNight : FindFirstObjectByType<HuntingDayNightCycle>();
            if (isActiveAndEnabled && area != null) area.RegisterFieldGear(this);
        }

        void OnEnable()
        {
            if (area != null) area.RegisterFieldGear(this);
        }

        void OnDisable()
        {
            if (area != null) area.UnregisterFieldGear(this);
            ClearPlacements();
        }

        void OnDestroy()
        {
            if (markerMaterial != null) Destroy(markerMaterial);
        }

        public bool TryPlace(HuntingFieldItemKind kind, Vector3 start, Vector3 end,
            out HuntingFieldPlacementResult result)
        {
            result = HuntingFieldPlacementResult.Unavailable;
            if (!IsValid(kind) || area == null || !isActiveAndEnabled || Time.timeScale <= 0) return false;
            if (Remaining(kind) == 0)
            {
                result = HuntingFieldPlacementResult.NoStock;
                return false;
            }

            var item = Items[(int)kind];
            if (item.IsLight && (clock == null || !clock.IsWildlifeSleepTime))
            {
                result = HuntingFieldPlacementResult.NightOnly;
                return false;
            }
            int replace = -1;
            Vector3[] ground;
            if (item.IsWire)
            {
                replace = FindWireToReplace();
                if (!TrySampleWire(kind, start, end, replace, out result)) return false;
                ground = wireSamples.ToArray();
            }
            else
            {
                result = HuntingFieldPlacementResult.InvalidSurface;
                if (!IsFinite(start) || !TrySampleLand(start, out var origin)) return false;
                if (item.IsSupport)
                    replace = placements.FindIndex(existing => item.IsDecoy ? existing.IsDecoy : existing.IsLight);
                result = HuntingFieldPlacementResult.Overlap;
                if (OverlapsPlacement(origin, origin, replace)) return false;
                ground = new[] { origin, origin };
            }

            var placed = new Placement { item = item, timeLeft = item.lifetime, ground = ground,
                bounds = CalculateBounds(ground) };
            if (item.effect == Effect.Hold || item.effect == Effect.Spark)
                placed.triggered = new HashSet<HuntingWildlifeAgent>();
            if (item.IsSupport) placed.followers = new HashSet<HuntingWildlifeAgent>();
            if (item.IsDecoy)
            {
                placed.heading = Vector3.right;
                placed.turnIn = DecoyTurnInterval;
            }
            if (placements.Count == 0) ResetContactTracking();
            if (replace >= 0) RemoveAt(replace);
            if (item.effect == Effect.Block) blockingWireCount++;
            placements.Add(placed);
            CreateMarker(placed);
            stock[(int)kind]--;
            result = HuntingFieldPlacementResult.Placed;
            return true;
        }

        bool TrySampleLand(Vector3 point, out Vector3 ground)
            => area.TrySampleSurface(point, out ground, out var habitat) && habitat == WildlifeHabitat.Land;

        internal bool IsWireStartOccupied(Vector3 point)
            => area == null || OverlapsPlacement(point, point, FindWireToReplace()) || OverlapsAnimal(point, point);

        internal bool TryPreviewWire(HuntingFieldItemKind kind, Vector3 start, Vector3 end, out Vector3 endpoint)
        {
            endpoint = start;
            if (area == null || !IsWire(kind) ||
                !TrySampleWire(kind, start, end, FindWireToReplace(), out _)) return false;
            endpoint = wireSamples[wireSamples.Count - 1];
            return true;
        }

        int FindWireToReplace()
        {
            int first = -1, count = 0;
            for (int i = 0; i < placements.Count; i++)
            {
                if (!placements[i].IsWire) continue;
                if (first < 0) first = i;
                if (++count == WireSlots) return first;
            }
            return -1;
        }

        bool TrySampleWire(HuntingFieldItemKind kind, Vector3 start, Vector3 end, int replace,
            out HuntingFieldPlacementResult result)
        {
            wireSamples.Clear();
            result = HuntingFieldPlacementResult.InvalidSurface;
            if (!IsFinite(start) || !IsFinite(end) || !TrySampleLand(start, out var origin)) return false;
            result = HuntingFieldPlacementResult.Overlap;
            if (OverlapsAnimal(origin, origin) || OverlapsPlacement(origin, origin, replace)) return false;

            var direction = Vector3.ProjectOnPlane(end - start, Vector3.up);
            float length = Mathf.Min(direction.magnitude, WireLength(kind));
            float minimum = WorldDistance(WireMinimumPixels) + .0001f;
            result = HuntingFieldPlacementResult.WireTooShort;
            if (length <= minimum) return false;
            direction.Normalize();

            int segments = Mathf.CeilToInt(length / SurfaceSampleSpacing);
            float clearLength = 0;
            var previous = origin;
            wireSamples.Add(origin);
            for (int index = 1; index <= segments; index++)
            {
                float distance = length * index / segments;
                var next = origin + direction * distance;
                result = HuntingFieldPlacementResult.InvalidSurface;
                if (!TrySampleLand(next, out next) || !area.IsSegmentSafe(previous, next)
                    || !TrySampleLand((previous + next) * .5f, out _)) break;
                result = HuntingFieldPlacementResult.Overlap;
                if (OverlapsAnimal(previous, next) || OverlapsPlacement(previous, next, replace)) break;
                wireSamples.Add(next);
                clearLength = distance;
                previous = next;
            }
            return clearLength > minimum;
        }

        bool OverlapsPlacement(Vector3 from, Vector3 to, int skipIndex)
        {
            var bounds = PathBounds(from, to);
            for (int i = 0; i < placements.Count; i++)
            {
                if (i == skipIndex) continue;
                var placement = placements[i];
                if (BoundsOverlap(bounds, placement.bounds, PlacementClearance) &&
                    TouchesPath(from, to, placement.ground, PlacementClearance, false)) return true;
            }
            return false;
        }

        bool OverlapsAnimal(Vector3 from, Vector3 to)
        {
            foreach (var animal in area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden) continue;
                var body = animal.SurfacePosition;
                float reach = animal.SeparationRadius + WireRadius;
                if (ClosestDistanceXZ(from, to, body, body, out float along, out _) <= reach * reach &&
                    Mathf.Abs(Mathf.Lerp(from.y, to.y, along) - body.y) <= ContactHeight) return true;
            }
            return false;
        }

        public bool BlocksMovement(Vector3 from, Vector3 to, float bodyRadius)
        {
            if (blockingWireCount == 0 || !isActiveAndEnabled || HuntingWildlifeArea.HorizontalDistanceSquared(from, to) < .000001f)
                return false;
            var movement = PathBounds(from, to);
            float reach = Mathf.Max(0, bodyRadius) + WireRadius;
            foreach (var placement in placements)
                if (placement.item.effect == Effect.Block && BoundsOverlap(movement, placement.bounds, reach)
                    && TouchesPath(from, to, placement.ground, reach, true))
                    return true;
            return false;
        }

        void LateUpdate()
        {
            Tick(Time.deltaTime);
            bool isCurved = curve != null && curve.isActiveAndEnabled;
            foreach (var placement in placements)
                if (isCurved || markersWereCurved || placement.IsLight) UpdateMarker(placement);
            markersWereCurved = isCurved;
        }

        internal void Tick(float seconds)
        {
            if (placements.Count == 0 || area == null || seconds <= 0) return;
            for (int i = placements.Count - 1; i >= 0; i--)
            {
                var placement = placements[i];
                placement.timeLeft -= seconds;
                if (placement.timeLeft <= 0) RemoveAt(i);
                else if (placement.IsDecoy) MoveDecoy(placement, seconds);
            }
            if (placements.Count == 0)
            {
                ResetContactTracking();
                return;
            }

            bool refreshFood = RefreshDue(ref foodRefresh, FoodRefreshInterval, seconds);
            bool refreshSupport = RefreshDue(ref supportRefresh, SupportRefreshInterval, seconds);
            currentPositions.Clear();
            foreach (var animal in area.Animals)
            {
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden ||
                    animal.CurrentHabitat != WildlifeHabitat.Land) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target == null || !target.CanReceiveFieldEffects) continue;
                var to = animal.SurfacePosition;
                currentPositions[animal] = to;
                // Ignore stale segments after a respawn or a teleport across the map.
                var from = previousPositions.TryGetValue(animal, out var previous) &&
                    HuntingWildlifeArea.HorizontalDistanceSquared(previous, to) <= 16f ? previous : to;
                ProcessContacts(animal, target, from, to, refreshFood, refreshSupport);
            }
            (previousPositions, currentPositions) = (currentPositions, previousPositions);
        }

        static bool RefreshDue(ref float remaining, float interval, float elapsed)
        {
            remaining -= elapsed;
            if (remaining > 0) return false;
            remaining = interval;
            return true;
        }

        void ProcessContacts(HuntingWildlifeAgent animal, HuntingCaptureTarget target, Vector3 from, Vector3 to,
            bool refreshFood, bool refreshSupport)
        {
            var movement = PathBounds(from, to);
            TriggerWires(animal, target, from, to, movement);
            if (!target.CanReceiveFieldEffects || target.IsBound || animal.IsImmobilized || animal.IsCaptureAttemptActive)
                return;

            bool canEat = !animal.IsSleeping && animal.CanEatHuntingFood;
            bool night = clock != null && clock.IsWildlifeSleepTime;
            bool followingSupport = false;
            float mealReach = Mathf.Max(.55f, animal.bodyRadius);
            Placement nearestFood = null, nearestSupport = null;
            float bestDistance = float.PositiveInfinity;
            float bestSupportDistance = float.PositiveInfinity;
            for (int i = placements.Count - 1; i >= 0; i--)
            {
                var placement = placements[i];
                if (placement.IsWire) continue;
                var item = placement.item;
                var source = placement.ground[0];
                if (placement.followers != null)
                {
                    bool recruited = placement.followers.Contains(animal);
                    if ((!refreshSupport && !(recruited && animal.IsFieldLured))
                        || (placement.IsLight ? !night : animal.IsSleeping)
                        || SupportChance(item.effect, target.GearResistanceClass) == 0) continue;
                    float range = WorldDistance(item.range);
                    float distanceToSupport = HuntingWildlifeArea.HorizontalDistanceSquared(to, source);
                    if (!(placement.IsDecoy && recruited) && distanceToSupport >= range * range) continue;
                    followingSupport |= recruited && animal.IsFieldLured;
                    if (refreshSupport && distanceToSupport < bestSupportDistance)
                    {
                        nearestSupport = placement;
                        bestSupportDistance = distanceToSupport;
                    }
                    continue;
                }
                if (!canEat) continue;
                if (BoundsOverlap(movement, placement.bounds, mealReach)
                    && TouchesPath(from, to, placement.ground, mealReach, false))
                {
                    animal.EatHuntingFood();
                    if (item.effect == Effect.Poison) animal.EatPoisonMeat();
                    if (item.effect == Effect.Paralyze && target.GearResistanceClass < 3)
                        animal.ApplyFieldStun(item.duration);
                    RemoveAt(i);
                    return;
                }
                if (!refreshFood) continue;
                float distance = (to - source).sqrMagnitude;
                if (distance < bestDistance && distance <= item.range * item.range)
                {
                    nearestFood = placement;
                    bestDistance = distance;
                }
            }
            if (nearestSupport != null)
            {
                float duration = SupportRefreshInterval * 2f;
                int chance = SupportChance(nearestSupport.item.effect, target.GearResistanceClass);
                if ((nearestSupport.followers.Contains(animal) || animal.RollGearEffect(100) < chance)
                    && animal.ApplySupportLure(nearestSupport.ground[0], duration, nearestSupport.IsLight))
                {
                    nearestSupport.followers.Add(animal);
                    return;
                }
            }
            if (!followingSupport && nearestFood != null)
                animal.FollowHuntingFood(nearestFood.ground[0], FoodRefreshInterval * 1.25f);
        }

        // Native decoy and light tables use separate species attributes. ProjectZ maps both
        // to the same authored wildlife class until the roster defines them independently.
        static int SupportChance(Effect effect, int resistance) => (effect, resistance) switch
        {
            (Effect.Decoy, 0) => 60,
            (Effect.Decoy, 1) => 10,
            (Effect.DecoyEv, 0) => 100,
            (Effect.DecoyEv, 1) => 40,
            (Effect.YellowLight, 0) or (Effect.BlueLight, 1) => 60,
            _ => 0
        };

        void MoveDecoy(Placement placement, float seconds)
        {
            var start = placement.ground[0];
            var point = start;
            // Check the terrain along the motion even when a frame spans a large interval.
            while (seconds > .0001f)
            {
                float step = Mathf.Min(.1f, seconds);
                seconds -= step;
                placement.turnIn -= step;
                if (placement.turnIn <= 0)
                {
                    placement.turnIn += DecoyTurnInterval;
                    placement.heading = Quaternion.Euler(0, 55, 0) * placement.heading;
                }
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    var ahead = point + placement.heading * .24f;
                    var next = point + placement.heading * (DecoySpeed * step);
                    if (TrySampleLand(ahead, out ahead) && TrySampleLand(next, out next)
                        && area.IsSegmentSafe(point, ahead) && !BlocksMovement(point, ahead, .16f))
                    {
                        point = next;
                        break;
                    }
                    placement.heading = Quaternion.Euler(0, 60, 0) * placement.heading;
                }
            }
            placement.ground[0] = placement.ground[1] = point;
            placement.bounds = new Bounds(point, Vector3.zero);
            if (placement.marker == null) return;
            SetDecoyMarkerPoints(placement);
            if (curve == null || !curve.isActiveAndEnabled) UpdateMarker(placement);
        }

        void TriggerWires(HuntingWildlifeAgent animal, HuntingCaptureTarget target, Vector3 from, Vector3 to,
            Bounds movement)
        {
            float reach = WireRadius + animal.SeparationRadius;
            foreach (var placement in placements)
            {
                if (placement.triggered == null || placement.triggered.Contains(animal)
                    || !BoundsOverlap(movement, placement.bounds, reach)
                    || !TouchesPath(from, to, placement.ground, reach, false)) continue;
                var item = placement.item;
                int resistance = target.GearResistanceClass;
                float hpHundreds = target.maxHp < 100 ? target.maxHp / 100f : Mathf.Floor(target.maxHp / 100f);
                bool triggered = item.effect == Effect.Hold
                    ? resistance == 0 && animal.ApplyFieldHold(27)
                    : resistance < 2 && target.ApplyFieldDamage((20 - 10 * resistance) * hpHundreds) > 0;
                if (triggered) placement.triggered.Add(animal);
                if (target.IsExhausted) return;
            }
        }

        void RemoveAt(int index)
        {
            var placement = placements[index];
            if (placement.item.effect == Effect.Block) blockingWireCount--;
            if (placement.marker != null)
            {
                placement.marker.gameObject.SetActive(false);
                Destroy(placement.marker.gameObject);
            }
            placements.RemoveAt(index);
        }

        void ClearPlacements()
        {
            for (int i = placements.Count - 1; i >= 0; i--) RemoveAt(i);
            ResetContactTracking();
        }

        void ResetContactTracking()
        {
            foodRefresh = supportRefresh = 0;
            previousPositions.Clear();
            currentPositions.Clear();
        }

        static bool IsValid(HuntingFieldItemKind kind) => (uint)kind < (uint)Items.Length;
        static bool IsFinite(Vector3 point)
            => !float.IsNaN(point.x) && !float.IsInfinity(point.x)
                && !float.IsNaN(point.y) && !float.IsInfinity(point.y)
                && !float.IsNaN(point.z) && !float.IsInfinity(point.z);

        static Bounds PathBounds(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            return new Bounds((from + to) * .5f, Vector3.Max(delta, -delta));
        }

        static Bounds CalculateBounds(Vector3[] ground)
        {
            var bounds = new Bounds(ground[0], Vector3.zero);
            foreach (var point in ground) bounds.Encapsulate(point);
            return bounds;
        }

        static bool BoundsOverlap(Bounds path, Bounds gear, float reach)
        {
            gear.Expand(new Vector3(2 * reach, 2 * ContactHeight, 2 * reach));
            return path.Intersects(gear);
        }

        static bool TouchesPath(Vector3 from, Vector3 to, Vector3[] ground, float reach, bool allowLeaving)
        {
            float reachSquared = reach * reach;
            for (int i = 1; i < ground.Length; i++)
            {
                var start = ground[i - 1];
                var end = ground[i];
                float distance = ClosestDistanceXZ(from, to, start, end, out var travel, out var wire);
                if (distance > reachSquared ||
                    Mathf.Abs(Mathf.Lerp(from.y, to.y, travel) - Mathf.Lerp(start.y, end.y, wire)) > ContactHeight) continue;
                // An animal already touching a wire may back away from it.
                if (allowLeaving && travel <= .0001f &&
                    ClosestDistanceXZ(to, to, start, end, out _, out _) > distance) continue;
                return true;
            }
            return false;
        }

        static float ClosestDistanceXZ(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out float onFirst, out float onSecond)
        {
            var first = new Vector2(b.x - a.x, b.z - a.z);
            var second = new Vector2(d.x - c.x, d.z - c.z);
            var offset = new Vector2(a.x - c.x, a.z - c.z);
            float firstLength = first.sqrMagnitude, secondLength = second.sqrMagnitude;
            float firstDot = Vector2.Dot(first, offset), secondDot = Vector2.Dot(second, offset);
            const float epsilon = .000001f;
            if (firstLength <= epsilon)
            {
                onFirst = 0;
                onSecond = secondLength <= epsilon ? 0 : Mathf.Clamp01(secondDot / secondLength);
            }
            else if (secondLength <= epsilon)
            {
                onSecond = 0;
                onFirst = Mathf.Clamp01(-firstDot / firstLength);
            }
            else
            {
                float cross = Vector2.Dot(first, second);
                float determinant = firstLength * secondLength - cross * cross;
                onFirst = determinant > epsilon * firstLength * secondLength
                    ? Mathf.Clamp01((cross * secondDot - firstDot * secondLength) / determinant) : 0;
                onSecond = (cross * onFirst + secondDot) / secondLength;
                if (onSecond < 0)
                {
                    onSecond = 0;
                    onFirst = Mathf.Clamp01(-firstDot / firstLength);
                }
                else if (onSecond > 1)
                {
                    onSecond = 1;
                    onFirst = Mathf.Clamp01((cross - firstDot) / firstLength);
                }
            }
            return (offset + first * onFirst - second * onSecond).sqrMagnitude;
        }

        void CreateMarker(Placement placed)
        {
            if (markerMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if (shader == null) return;
                markerMaterial = new Material(shader) { name = "Hunting Field Gear Markers", hideFlags = HideFlags.DontSave };
            }

            var marker = new GameObject(placed.item.english) { hideFlags = HideFlags.DontSave };
            marker.transform.SetParent(transform, false);
            var line = marker.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = markerMaterial;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.widthMultiplier = placed.IsWire ? .105f : .075f;
            line.numCapVertices = 3;
            line.startColor = line.endColor = placed.item.tint;

            if (placed.IsWire)
            {
                var ground = placed.ground;
                var points = new Vector3[ground.Length + 2];
                points[0] = ground[0] + Vector3.up * .04f;
                for (int i = 0; i < ground.Length; i++) points[i + 1] = ground[i] + Vector3.up * .24f;
                points[points.Length - 1] = ground[ground.Length - 1] + Vector3.up * .04f;
                placed.markerPoints = points;
            }
            else if (placed.IsDecoy)
            {
                placed.markerPoints = new Vector3[4];
                SetDecoyMarkerPoints(placed);
                line.loop = true;
            }
            else
            {
                // A compact ring marks the food rather than drawing its full scent radius.
                const int pointCount = 20;
                var points = new Vector3[pointCount];
                var center = placed.ground[0] + Vector3.up * .13f;
                float radius = placed.IsLight ? .42f : placed.item.range > 6 ? .51f : .36f;
                for (int i = 0; i < pointCount; i++)
                {
                    float angle = (float)i / pointCount * (2 * Mathf.PI);
                    points[i] = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                }
                placed.markerPoints = points;
                line.loop = true;
                if (placed.IsLight)
                {
                    var lamp = new GameObject("Light") { hideFlags = HideFlags.DontSave };
                    lamp.transform.SetParent(marker.transform, false);
                    placed.lamp = lamp.AddComponent<Light>();
                    placed.lamp.type = LightType.Point;
                    placed.lamp.color = placed.item.tint;
                    placed.lamp.range = 3f;
                    placed.lamp.intensity = 2f;
                    placed.lamp.shadows = LightShadows.None;
                }
            }
            placed.marker = line;
            placed.curvedMarkerPoints = new Vector3[placed.markerPoints.Length];
            line.positionCount = placed.markerPoints.Length;
            UpdateMarker(placed);
        }

        static void SetDecoyMarkerPoints(Placement placement)
        {
            var point = placement.ground[0] + Vector3.up * .17f;
            var side = Vector3.Cross(Vector3.up, placement.heading);
            var points = placement.markerPoints;
            points[0] = point + placement.heading * .46f;
            points[1] = point + side * .29f - placement.heading * .08f;
            points[2] = point - placement.heading * .34f;
            points[3] = point - side * .29f - placement.heading * .08f;
        }

        void UpdateMarker(Placement placement)
        {
            if (placement.marker == null) return;
            var points = placement.markerPoints;
            if (curve != null && curve.isActiveAndEnabled)
            {
                var bent = placement.curvedMarkerPoints;
                for (int i = 0; i < points.Length; i++) bent[i] = curve.BendPoint(points[i]);
                points = bent;
            }
            placement.marker.SetPositions(points);
            if (placement.lamp != null)
            {
                var position = placement.ground[0] + Vector3.up * .4f;
                placement.lamp.transform.position = curve != null && curve.isActiveAndEnabled ? curve.BendPoint(position) : position;
                placement.lamp.enabled = clock != null && clock.IsWildlifeSleepTime;
            }
        }
    }
}
