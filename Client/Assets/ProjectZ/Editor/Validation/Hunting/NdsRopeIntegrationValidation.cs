using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    sealed class HuntingLoadoutValidationScope : IDisposable
    {
        readonly HuntingRopeCapture capture;
        readonly List<(HuntingCaptureTool tool, int variant)> items;
        readonly (HuntingCaptureTool tool, int variant)[] previous;
        readonly bool wasLocked;
        readonly HuntingFieldGear originalGear;
        readonly bool wasWireLocked;
        readonly HuntingFieldItemKind? originalWireKind;
        readonly object originalGunIntent;
        readonly Queue<Vector2> handPresses;
        readonly Vector2[] originalHandPresses;
        static readonly FieldInfo GunIntentField = typeof(HuntingRopeCapture).GetField("nativeGunIntent", BindingFlags.Instance | BindingFlags.NonPublic);
        bool disposed;
        static readonly PropertyInfo LockProperty = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.IsLoadoutLocked));
        static readonly PropertyInfo InventoryProperty = typeof(HuntingRopeCapture).GetProperty("Inventory", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly PropertyInfo TutorialProperty = typeof(HuntingRopeCapture).GetProperty("Tutorial", BindingFlags.Instance | BindingFlags.NonPublic);
        readonly object previousTutorial;
        readonly GameObject guide;
        readonly CanvasGroup guideControls;
        readonly object previousInventory;

        public HuntingLoadoutValidationScope(HuntingRopeCapture capture, bool clear = false)
        {
            var session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
            if (session != null && session.Phase == HuntingSessionPhase.Preparing && session.IsFirstHunt && capture.EquippedItemCount == 0)
            {
                capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha);
                capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat);
            }
            if (session != null && session.Phase == HuntingSessionPhase.Preparing && !session.StartHunt())
                throw new InvalidOperationException("The validation could not explicitly start the prepared hunt.");
            if (session != null && session.Phase != HuntingSessionPhase.Hunting)
                throw new InvalidOperationException("A finished hunt must be restarted before validating field input.");
            this.capture = capture;
            // These fixtures replace the pair with native equipment targets.
            previousTutorial = TutorialProperty.GetValue(capture);
            TutorialProperty.SetValue(capture, null);
            // The tutorial shade covers the field and consumes every raycast.
            // Suspend it without clicking through or advancing the player's lesson.
            if (previousTutorial != null)
            {
                guide = GameObject.Find("Capture_HUD/Guide");
                if (guide)
                {
                    guideControls = guide.transform.parent.Find("SafeArea")?.GetComponent<CanvasGroup>();
                    if (guideControls) guideControls.interactable = true;
                    guide.SetActive(false);
                }
            }
            originalGunIntent = GunIntentField.GetValue(capture);
            GunIntentField.SetValue(capture, null);
            var input = capture.GetComponent<HuntingCaptureInput>();
            handPresses = input == null ? null : (Queue<Vector2>)typeof(HuntingCaptureInput)
                .GetField("nativeHandPresses", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(input);
            originalHandPresses = handPresses?.ToArray() ?? Array.Empty<Vector2>();
            handPresses?.Clear();
            items = (List<(HuntingCaptureTool, int)>)typeof(HuntingRopeCapture)
                .GetField("equippedItems", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(capture);
            previous = items.ToArray();
            wasLocked = capture.IsLoadoutLocked;
            originalGear = capture.FieldGear;
            wasWireLocked = originalGear != null && originalGear.NativeWireKindLocked;
            originalWireKind = originalGear != null ? originalGear.NativeWireKind : null;
            // Exercise all equipment families without buying them in the live park.
            previousInventory = InventoryProperty.GetValue(capture);
            InventoryProperty.SetValue(capture, null);
            Unlock();
            if (clear) items.Clear();
        }

        public void Unlock()
        {
            LockProperty.SetValue(capture, false);
            capture.FieldGear?.ClearNativeWireKindLock();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            // Disposable fixtures must not leak a queued shot/Hand press into the restored live hunt.
            GunIntentField.SetValue(capture, originalGunIntent);
            if (handPresses != null) { handPresses.Clear(); foreach (var point in originalHandPresses) handPresses.Enqueue(point); }
            items.Clear(); items.AddRange(previous);
            InventoryProperty.SetValue(capture, previousInventory);
            TutorialProperty.SetValue(capture, previousTutorial);
            if (guide)
            {
                if (guideControls) guideControls.interactable = false;
                guide.SetActive(true);
            }
            LockProperty.SetValue(capture, wasLocked);
            if (originalGear != null)
            {
                if (wasWireLocked) originalGear.SetNativeWireKind(originalWireKind);
                else originalGear.ClearNativeWireKindLock();
            }
        }
    }

    public static class NdsRopeIntegrationValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        [MenuItem("Tools/Project Z/Wildlife/Validate Equipment Input (Play Mode)")]
        public static void ValidateEquipmentInput()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var capture = input.GetComponent<HuntingRopeCapture>();
            var camera = input.targetCamera;
            var hud = input.GetComponent<HuntingCaptureHUD>();
            var updateHud = typeof(HuntingCaptureHUD).GetMethod("LateUpdate", Private);
            var gearProperty = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.FieldGear));
            var originalGear = capture.FieldGear;
            var originalTool = capture.tool;
            var originalRopeGrade = capture.ropeGrade;
            var originalGun = capture.Guns.Selected;
            var originalFood = capture.BaitKind;
            var originalWire = capture.WireKind;
            using var loadout = new HuntingLoadoutValidationScope(capture, true);
            var originalAnimals = input.area.Animals.ToArray();
            var position = camera.transform.position;
            float zoom = camera.orthographicSize;
            var fixture = new GameObject("EquipmentInputFixture") { hideFlags = HideFlags.DontSave };
            var gear = fixture.AddComponent<HuntingFieldGear>();
            var checks = new List<string>();
            void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); checks.Add(label); }
            void Render() { updateHud.Invoke(hud, null); Canvas.ForceUpdateCanvases(); }
            Vector2 Screen(Vector3 world) => input.ProjectCapturePoint(world);
            UnityEngine.UI.Button Button(Transform parent, string name) => parent.Find(name).GetComponent<UnityEngine.UI.Button>();
            void Choose(HuntingCaptureTool tool, int option, int expectedOptions)
            {
                Button(GameObject.Find("Tools").transform, tool.ToString()).onClick.Invoke();
                Render();
                // Clicking the currently selected tool already opens its picker.
                // Only the first switch to a different tool needs the choice button.
                if (GameObject.Find("EquipmentMenu") == null)
                {
                    GameObject.Find("EquipmentChoice").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                    Render();
                }
                var menu = GameObject.Find("EquipmentMenu");
                Check(menu != null && menu.GetComponentsInChildren<UnityEngine.UI.Button>().Length == expectedOptions,
                    $"The {tool} picker lists only its {expectedOptions} carried types");
                Button(menu.transform, "Option" + option).onClick.Invoke();
                Render();
                Check(GameObject.Find("EquipmentMenu") == null, "Choosing an item closes its picker");
            }
            try
            {
                foreach (var animal in originalAnimals) input.area.Unregister(animal);
                gear.Initialize(input.area, input.curvedWorld);
                gearProperty.SetValue(capture, gear);
                var families = new[] {
                    (1, HuntingCaptureTool.Rope, Enumerable.Range(0, NdsRopeRules.Grades.Count).ToArray()),
                    (2, HuntingCaptureTool.Gun, Enumerable.Range(0, HuntingGunKit.All.Count).ToArray()),
                    (3, HuntingCaptureTool.Wire, HuntingFieldGear.WireKinds.Select(k => (int)k).ToArray()),
                    (4, HuntingCaptureTool.Bait, HuntingFieldGear.FoodKinds.Select(k => (int)k).ToArray()),
                    (5, HuntingCaptureTool.Bait, new[] { (int)HuntingFieldItemKind.Decoy, (int)HuntingFieldItemKind.DecoyEV }),
                    (6, HuntingCaptureTool.Bait, new[] { (int)HuntingFieldItemKind.LightAlpha, (int)HuntingFieldItemKind.LightBeta }),
                    (7, HuntingCaptureTool.Bait, new[] { (int)HuntingFieldItemKind.BlastTrap, (int)HuntingFieldItemKind.SleepTrap, (int)HuntingFieldItemKind.StunTrap, (int)HuntingFieldItemKind.FlashBomb }),
                    (8, HuntingCaptureTool.Bait, new[] { (int)HuntingFieldItemKind.NormalMine, (int)HuntingFieldItemKind.HugeMine }),
                    (9, HuntingCaptureTool.Bait, new[] { (int)HuntingFieldItemKind.CaptureTrap, (int)HuntingFieldItemKind.DigiPrison })
                };
                foreach (var family in families)
                {
                    int previous = -1;
                    foreach (int variant in family.Item3)
                    {
                        Check(HuntingRopeCapture.NativeEquipmentFamily(family.Item2, variant) == family.Item1,
                            "Runtime variant maps to original family " + family.Item1 + "/" + variant);
                        Check(capture.TryToggleEquipment(family.Item2, variant) && capture.EquippedItemCount == 1
                            && capture.IsEquipped(family.Item2, variant)
                            && (previous < 0 || !capture.IsEquipped(family.Item2, previous)),
                            "Preparation replaces the prior subtype in family " + family.Item1 + " without allocating another slot");
                        previous = variant;
                    }
                    Check(capture.TryToggleEquipment(family.Item2, previous) && capture.EquippedItemCount == 0,
                        "Toggling the selected subtype removes its family slot");
                }
                Check(HuntingRopeCapture.NativeEquipmentFamily(HuntingCaptureTool.Hand, 0) == 0
                    && !capture.TryToggleEquipment(HuntingCaptureTool.Gun, -1), "Hands and invalid variants cannot occupy a native family slot");
                var equipped = (List<(HuntingCaptureTool, int)>)typeof(HuntingRopeCapture).GetField("equippedItems", Private).GetValue(capture);
                equipped.AddRange(new[] { (HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
                    (HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma), (HuntingCaptureTool.Gun, (int)HuntingGunId.HandAlpha),
                    (HuntingCaptureTool.Gun, (int)HuntingGunId.HandBeta), (HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.NormalAlpha),
                    (HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.MagnetAlpha) });
                capture.LockLoadout();
                Check(capture.EquippedItemCount == 3 && capture.ropeGrade == NdsRopeGrade.DigiAlpha
                    && capture.Guns.Selected == HuntingGunId.HandAlpha && capture.WireKind == HuntingFieldItemKind.NormalAlpha,
                    "Legacy duplicate-family entries retain the first original subtype at departure");
                Check(gear.NativeWireKindLocked && gear.NativeWireKind == HuntingFieldItemKind.NormalAlpha,
                    "Departure snapshots the sole wire subtype into its controller");
                int magnetStock = gear.Remaining(HuntingFieldItemKind.MagnetAlpha);
                Check(!gear.BeginWireAttempt(HuntingFieldItemKind.MagnetAlpha, out var refusedWire)
                    && refusedWire == HuntingFieldPlacementResult.Unavailable && gear.Remaining(HuntingFieldItemKind.MagnetAlpha) == magnetStock
                    && gear.PlacedCount == 0, "An uncarried wire cannot start or consume stock through the controller API");
                loadout.Unlock(); equipped.Clear(); capture.LockLoadout();
                Check(gear.NativeWireKindLocked && !gear.NativeWireKind.HasValue
                    && !gear.BeginWireAttempt(HuntingFieldItemKind.NormalAlpha, out refusedWire)
                    && refusedWire == HuntingFieldPlacementResult.Unavailable, "Departure with no wire locks every wire subtype out");
                loadout.Unlock(); equipped.Clear();
                Check(!gear.NativeWireKindLocked, "The isolated preparation scope clears the wire snapshot before rebuilding its fixture");
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Gun, (int)HuntingGunId.HandBeta)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.PoisonMeat)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.NormalAlpha)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Decoy),
                    "Preparation can equip five distinct native families");
                Check(capture.EquippedItemCount == HuntingRopeCapture.MaxEquippedItems
                    && !capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.LightAlpha),
                    "The field loadout cannot contain a sixth family");
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma)
                    && capture.EquippedItemCount == HuntingRopeCapture.MaxEquippedItems
                    && !capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha)
                    && capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma),
                    "A full five-slot loadout can replace its rope subtype without adding a sixth item");
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma)
                    && !capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma),
                    "Removing an item frees its slot and equipping it again does not duplicate it");
                capture.LockLoadout();
                Check(capture.IsLoadoutLocked && capture.Guns.Selected == HuntingGunId.HandBeta
                    && capture.BaitKind == HuntingFieldItemKind.PoisonMeat
                    && capture.WireKind == HuntingFieldItemKind.NormalAlpha
                    && !capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.PoisonMeat),
                    "Departure locks preparation and selects carried variants");
                capture.SelectGun(HuntingGunId.HandAlpha);
                Check(capture.Guns.Selected == HuntingGunId.HandBeta, "An uncarried gun cannot be selected in the field");
                Render();
                capture.SelectTool(HuntingCaptureTool.Hand);
                Render();
                Choose(HuntingCaptureTool.Rope, 0, 1);
                Check(capture.ropeGrade == NdsRopeGrade.HardGamma, "The rope picker equips the selected grade");
                Choose(HuntingCaptureTool.Gun, 0, 1);
                Check(capture.Guns.Selected == HuntingGunId.HandBeta, "The gun picker equips the selected variant");
                Choose(HuntingCaptureTool.Bait, 1, 2);
                Check(capture.BaitKind == HuntingFieldItemKind.Decoy, "The grouped bait toolbar preserves the distinct carried decoy family");
                Choose(HuntingCaptureTool.Bait, 0, 2);
                Check(capture.BaitKind == HuntingFieldItemKind.PoisonMeat, "The bait picker equips the selected food");
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land)
                    .First(p => input.area.IsPointSafe(p, WildlifeHabitat.Land));
                camera.orthographicSize = 9;
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                var p = Screen(start);
                int baitBefore = gear.Remaining(capture.BaitKind);
                input.BeginPointer(p);
                input.EndPointer(p);
                HuntingRopeValidation.StepNativeInput(input);
                Check(gear.Remaining(capture.BaitKind) == baitBefore - 1 && capture.LastPlacement == HuntingFieldPlacementResult.Placed,
                    "Tapping land places one food and spends its own stock");
                input.BeginPointer(p);
                input.EndPointer(p);
                HuntingRopeValidation.StepNativeInput(input);
                Check(gear.Remaining(capture.BaitKind) == baitBefore - 1 && capture.LastPlacement == HuntingFieldPlacementResult.Overlap,
                    "An overlapping food does not spend additional stock");

                Choose(HuntingCaptureTool.Wire, 0, 1);
                Check(capture.WireKind == HuntingFieldItemKind.NormalAlpha, "The wire picker equips the selected variant");
                float length = gear.WireLength(capture.WireKind);
                var direction = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
                var anchor = input.area.GetSpawnPoints(WildlifeHabitat.Land).First(point =>
                    HuntingWildlifeArea.HorizontalDistanceSquared(point, start) > 64 &&
                    input.area.TrySampleSurface(point + direction * length, out var end, out var habitat) &&
                    habitat == WildlifeHabitat.Land && input.area.IsSegmentSafe(point, end) &&
                    input.area.IsPointSafe(point + direction * length * .75f, WildlifeHabitat.Land));
                camera.transform.position = anchor + Vector3.up * .7f - camera.transform.forward * 30;
                var wirePoint = Screen(anchor);
                input.area.TrySampleSurface(anchor + direction * length * .75f, out var aim, out _);
                var wireEnd = Screen(aim);
                int before = gear.Remaining(capture.WireKind);
                input.BeginPointer(wirePoint);
                input.MovePointer(wireEnd);
                Check(!input.EndPointer(wireEnd) && !capture.IsAimingWire && gear.Remaining(capture.WireKind) == before,
                    "One drag cannot set both the start and direction");
                input.BeginPointer(wirePoint);
                input.EndPointer(wirePoint); HuntingRopeValidation.StepNativeInput(input);
                Check(capture.TryGetWirePreview(out var startOnly, out var noEnd)
                    && startOnly == noEnd && gear.Remaining(capture.WireKind) == before,
                    "The first tap marks only the start without spending stock");
                input.MovePointer(wireEnd);
                Check(capture.TryGetWirePreview(out var from, out var to) && Vector2.Distance(from, to) > 1
                    && gear.Remaining(capture.WireKind) == before, "Aiming from the marked start previews the wire length");
                capture.SelectTool(HuntingCaptureTool.Move);
                Check(!capture.TryGetWirePreview(out _, out _) && gear.Remaining(capture.WireKind) == before,
                    "Changing tools cancels an unfinished wire");
                capture.SelectTool(HuntingCaptureTool.Wire);
                input.BeginPointer(wirePoint);
                input.EndPointer(wirePoint); HuntingRopeValidation.StepNativeInput(input);
                input.BeginPointer(wirePoint);
                input.EndPointer(wirePoint); HuntingRopeValidation.StepNativeInput(input);
                Check(capture.IsAimingWire && gear.Remaining(capture.WireKind) == before
                    && capture.LastPlacement == HuntingFieldPlacementResult.WireTooShort,
                    "Tapping the same spot again keeps the start because the wire is too short");
                input.BeginPointer(wireEnd);
                bool wireQueued = input.EndPointer(wireEnd);
                Check(wireQueued && gear.Remaining(capture.WireKind) == before, "Raw wire completion only queues intent without early stock mutation");
                HuntingRopeValidation.StepNativeInput(input);
                Check(gear.Remaining(capture.WireKind) == before - 1
                    && capture.LastPlacement == HuntingFieldPlacementResult.Placed,
                    "The second tap on valid ground places one wire and spends its own stock");
                Check(!capture.TryGetWirePreview(out _, out _), "Placement clears the temporary wire preview");
                Directory.CreateDirectory("../Document/Validation");
                File.WriteAllText("../Document/Validation/HuntingEquipmentInput_Validation.txt",
                    $"PASS: {checks.Count} checks\n" + string.Join("\n", checks));
                Debug.Log($"[Hunting equipment input] PASS: {checks.Count} checks");
            }
            finally
            {
                input.CancelPointer();
                UnityEngine.Object.DestroyImmediate(fixture);
                gearProperty.SetValue(capture, originalGear);
                originalGear.Initialize(input.area, input.curvedWorld);
                foreach (var animal in originalAnimals) if (animal != null) input.area.Register(animal);
                loadout.Unlock();
                capture.SelectRopeGrade(originalRopeGrade);
                capture.SelectFieldItem(originalFood);
                capture.SelectFieldItem(originalWire);
                capture.SelectGun(originalGun);
                capture.SelectTool(originalTool);
                camera.transform.position = position;
                camera.orthographicSize = zoom;
            }
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Rope Integration Audit (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
            Directory.CreateDirectory("../Document/Validation");
            var checks = new List<string>();
            void Check(bool pass, string description) { if (!pass) throw new Exception(description); checks.Add(description); }
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var capture = input.GetComponent<HuntingRopeCapture>(); var camera = input.targetCamera;
            using var loadout = new HuntingLoadoutValidationScope(capture);
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var table = WildlifeTable.Parse(spawner.tableJson.text);
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var nav = camera.GetComponent<HuntingCameraController>();
            var originals = input.area.Animals.ToArray(); var fixtures = new List<HuntingWildlifeAgent>();
            var position = camera.transform.position; float zoom = camera.orthographicSize, hour = clock.hour, scale = Time.timeScale;
            var originalRect = camera.rect;
            bool paused = EditorApplication.isPaused, running = clock.timeRunning, navigation = nav.enabled;
            var tool = capture.tool; var grade = capture.ropeGrade;
            var records = (List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected", Private).GetValue(capture);
            var recordsBefore = records.ToArray();
            var gunProperty = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.Guns));
            var originalGuns = capture.Guns;
            var hud = capture.GetComponent<HuntingCaptureHUD>();
            var status = (UnityEngine.UI.Text)typeof(HuntingCaptureHUD).GetField("ropeStatus", Private).GetValue(hud);
            var updateHud = typeof(HuntingCaptureHUD).GetMethod("LateUpdate", Private);
            Vector2 Center(HuntingWildlifeAgent a) { input.TryScreenBounds(a, out var rect, out _); return rect.center; }
            Vector2 PullPoint(HuntingWildlifeAgent a, Vector2 direction, float distance)
                => HuntingRopeValidation.PullPoint(input, capture, a, direction, distance);
            Vector2 SafePullDirection(HuntingWildlifeAgent a, float seconds)
                => new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down }.First(direction =>
                    input.area.IsSegmentSafe(a.SurfacePosition, a.SurfacePosition
                        + HuntingRopeValidation.WorldDirection(camera, direction)
                        * (capture.RopePullSpeed * a.GetComponent<HuntingCaptureTarget>().PullSpeedMultiplier * seconds)));
            void Draw(IReadOnlyList<Vector2> path)
            {
                // A closed loop is a drawing gesture only when its first touch is clear.
                // The old fixed right-hand start could retouch the marked Fox and drag it.
                int count=path.Count-1,startIndex=-1;
                Check(count>=3 && Vector2.Distance(path[0],path[count])<.01f,"Fixture stroke is a closed loop");
                for(int i=0;i<count;i++)
                    if(camera.pixelRect.Contains(path[i]) && !input.IsOverUI(path[i]) && input.FindTarget(path[i])==null)
                    { startIndex=i;break; }
                Check(startIndex>=0,"Loop starts on clear gameplay space instead of retouching an actor");
                var rotated=new List<Vector2>(path.Count);
                for(int i=0;i<count;i++)rotated.Add(path[(startIndex+i)%count]);
                rotated.Add(rotated[0]);
                HuntingRopeValidation.Draw(input,rotated);
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 22; clock.timeRunning = false; nav.enabled = false;
                records.Clear();
                capture.ReleaseRope(); capture.SelectTool(HuntingCaptureTool.Rope); capture.ropeGrade = NdsRopeGrade.DigiAlpha;
                var map = input.area.map;
                var adjacentOffset = map.CellPosition(Vector2Int.right) - map.CellPosition(Vector2Int.zero);
                float tileSpacing = map.transform.TransformVector(adjacentOffset).magnitude;
                Check(Mathf.Abs(capture.RopeBreakDistance - 3 * tileSpacing) < .0001f,
                    "The distance limit equals three adjacent hex-center intervals");
                bool firstHunt = clock.GetComponent<HuntingSession>()?.IsFirstHunt == true;
                if (firstHunt)
                    Check(spawner.BasePopulation == 2 && spawner.AdditionalPopulation == 0 && spawner.Spawned.Count == 2
                        && spawner.Spawned[0].animalId == spawner.Spawned[1].animalId, "The first meadow contains one matching pair");
                else
                {
                    int expectedBase = HuntingEncounterTable.Load().GetRow(spawner.nativeMapVariant,
                        (long)spawner.SpawnSeasonIndex * 8 * 1440).BasePopulation;
                    Check(spawner.BasePopulation == expectedBase && spawner.AdditionalPopulation >= 0
                        && spawner.AdditionalPopulation <= expectedBase && spawner.Spawned.Count == expectedBase + spawner.AdditionalPopulation,
                        "Runtime population matches the seasonal base with bounded extras");
                }
                Check(originals.Length == spawner.Spawned.Count && spawner.Spawned.All(actor => input.area.Animals.Contains(actor)),
                    "Every initial runtime spawn is registered before the integration fixture starts");
                List<HuntingWildlifeSpawner.SpawnChoice> replay = null;
                HuntingSpeciesTable nativeSpecies = null;
                if (spawner.useNativeSpecies)
                {
                    long enteredMinutes = (long)typeof(HuntingWildlifeSpawner).GetField("preparedMinutes",Private).GetValue(spawner);
                    replay = firstHunt ? spawner.BuildFirstHuntPlan(table,new System.Random(spawner.SessionSeed))
                        : spawner.BuildPlan(table,new System.Random(spawner.SessionSeed),enteredMinutes);
                    nativeSpecies = HuntingSpeciesTable.Load();
                    Check(replay.Count==spawner.Spawned.Count,"Original session seed reproduces the native population count");
                }
                foreach (var original in originals)
                {
                    var profile = original.GetComponent<HuntingCaptureTarget>();
                    WildlifeTable.Animal row;
                    if (profile.NativeSpeciesId>=0)
                    {
                        int slot=spawner.Spawned.IndexOf(original);
                        Check(replay!=null && slot>=0,"Native runtime actor is traceable to a seeded initial spawn slot");
                        row=replay[slot].animal;
                        var native=nativeSpecies.Get(profile.NativeSpeciesId);
                        Check(row.NativeSpeciesId==profile.NativeSpeciesId && row.Id==original.animalId
                            && row.MaxHp==native.HpFromRaw(row.NativeHpRoll) && replay[slot].rarity==profile.Rarity
                            && row.NativeVelocityQ12==native.VelocityQ12(row.NativeTrait)
                            && Mathf.Abs(original.moveSpeed-row.Speed)<.000001f,
                            original.animalId+" initial HP raw roll, trait velocity and runtime speed match original species");
                        Check(profile.CaptureCapacityCost==native.CapacityCost && profile.NativeAttribute==native.NativeAttribute
                            && profile.captureStage==(NdsCaptureStage)native.Stage && profile.captureRank==native.Reactions[0]
                            && profile.ropeResistanceType==native.Reactions[1],original.animalId+" native memory, attribute, stage and rope profile match JSON");
                        var reactions=new[] { profile.gunResistanceClass,profile.bombResistanceClass,profile.nativeResistance74,
                            profile.foodResistanceClass,profile.lightResistanceClass,profile.decoyResistanceClass,profile.mineResistanceClass,
                            profile.sleepResistanceClass,profile.poisonResistanceClass,profile.stunResistanceClass,profile.blindResistanceClass,profile.magnetResistanceClass };
                        Check(reactions.SequenceEqual(native.Reactions.Skip(2)),original.animalId+" all twelve native equipment reaction classes match JSON");
                    }
                    else row=table.Animals[original.animalId];
                    int expectedHp = firstHunt ? 10 : Mathf.RoundToInt(row.MaxHp * ZooGrades.CaptureMultiplier(profile.Rarity));
                    Check(profile.maxHp == expectedHp && profile.strength == row.Strength
                        && profile.captureResistance == row.CaptureResistance && profile.ropeResistanceType == row.RopeResistanceType
                        && profile.captureStage == row.CaptureStage && profile.captureRank == row.CaptureRank
                        && original.FleeSpeedMultiplier == row.FleeMultiplier, original.animalId + " runtime stats match JSON");
                    input.area.Unregister(original);
                }
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p => input.area.Refuges.Min(r => (r.point-p).sqrMagnitude)).First();
                var a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a);
                var second = input.area.GetSpawnPoints(WildlifeHabitat.Land).First(point =>
                    (point - start).sqrMagnitude >= 9 && (point - start).sqrMagnitude < 25
                    && input.ProjectCapturePoint(point).y < input.ProjectCapturePoint(start).y - 5);
                var b = HuntingRopeValidation.Create(spawner, second, WildlifeHabitat.Land, "Fox"); fixtures.Add(b);
                camera.orthographicSize = 11; camera.transform.position = (start + second) * .5f + Vector3.up * .7f - camera.transform.forward * 30;
                var target = a.GetComponent<HuntingCaptureTarget>(); var other = b.GetComponent<HuntingCaptureTarget>();
                input.TryScreenBounds(a, out var firstBody, out _);
                input.TryScreenBounds(b, out var secondBody, out _);
                var min = Vector2.Min(firstBody.min, secondBody.min);
                var max = Vector2.Max(firstBody.max, secondBody.max);
                float nativePixelScale = camera.pixelHeight / 192f;
                var radius = Vector2.Max((max - min) * .75f, Vector2.one * (24 * nativePixelScale));
                var path = HuntingRopeGestureValidation.Shape((min + max) * .5f, radius, 360, 16, false, false);
                Draw(path);
                Check(target.IsBound && other.IsBound && capture.MarkedTargets.Count == 2, "One enclosure marks both geometrically eligible actors with ascending native Y slots");
                void ActorTicks(HuntingWildlifeAgent actor, int count)
                { for (int i = 0; i < count; i++) HuntingRopeValidation.Step(actor, 1f / 60); }
                void Grip(HuntingWildlifeAgent actor)
                {
                    input.BeginPointer(Center(actor));
                    capture.TickRope(1f / 60); // Native waiting1 -> contact2.
                    capture.TickRope(1f / 60); // Native contact2 -> slack3, no arithmetic.
                    ActorTicks(actor, 1); // Receipt35; existing marked8 rejects it.
                    Check(capture.IsPulling && capture.BoundTarget == actor.GetComponent<HuntingCaptureTarget>(), "Native controller accepts the selected marked actor after contact warmup");
                }
                void Release(HuntingWildlifeAgent actor)
                {
                    var markedTarget = actor.GetComponent<HuntingCaptureTarget>();
                    var rope = capture.RopeState; float hp = markedTarget.Hp;
                    Check(rope != null && capture.IsPulling && capture.BoundTarget == markedTarget,
                        "Release helper starts with the intended actor's active grip");
                    int carryBeforeRelease = rope.damageCarry;
                    int expectedMaximum = NdsRopeRules.Maximum(capture.ropeGrade);
                    input.EndPointer(capture.PointerPosition); capture.TickRope(1f / 60);
                    // Waiting1 entry resets +30/+34/+38; +40 is reset only by the next retouch.
                    Check(markedTarget.IsBound && !capture.IsPulling && capture.RopeState == null && markedTarget.Hp == hp
                        && ReferenceEquals(rope, markedTarget.AttachedRope)
                        && rope.maximum == expectedMaximum && rope.remaining == expectedMaximum && rope.capacity == expectedMaximum
                        && rope.damageCarry == carryBeforeRelease,
                        "Release18 clears the active grip, restores waiting durability and preserves target HP/fractional carry");
                    ActorTicks(actor, 1);
                    Check(actor.IsNativeReadyTransitionActive, "Actor8 receives18 and enters native recovery10");
                    ActorTicks(actor, 15);
                    Check(!actor.IsNativeReadyTransitionActive, "Fifteen subsequent actor updates finish recovery10");
                }
                void BreakAfterMeasure(HuntingWildlifeAgent actor)
                {
                    var markedTarget = actor.GetComponent<HuntingCaptureTarget>();
                    var rope = capture.RopeState;
                    Check(markedTarget.IsBound && !rope.IsBroken, "A pointer sample has not run native distance arithmetic");
                    capture.TickRope(1f / 60);
                    Check(markedTarget.IsBound && rope.IsBroken && rope.remaining == 0,
                        "Controller arithmetic selects broken6 while the actor marker persists");
                    capture.TickRope(1f / 60);
                    Check(markedTarget.IsBound && rope.remaining == rope.maximum,
                        "Following broken6 transition emits20 then waiting1 resets durability before receipt");
                    ActorTicks(actor, 1);
                    Check(!markedTarget.IsBound && markedTarget.LastReleaseReason == HuntingRopeReleaseReason.Overstretched,
                        "Actor8 receipt20 clears only the broken rope marker");
                }
                // Keep mechanics stationary except explicit event17 movement/inertia.
                a.moveSpeed = b.moveSpeed = 0;
                capture.SelectRopeGrade(NdsRopeGrade.HardGamma); Grip(a);
                Check(capture.RopeState.maximum == NdsRopeRules.Maximum(NdsRopeGrade.DigiAlpha),
                    "Changing equipment before the first grip preserves the original bound grade");
                Check(capture.RopeLength < .002f, "Visible-body retouch starts at slack world reach");
                Release(a);
                // Selecting equipment cancels the gesture. Change grade after the tested pointer release.
                capture.SelectRopeGrade(NdsRopeGrade.DigiAlpha); Grip(b);
                Check(target.IsBound && other.IsBound, "Changing the selected grip preserves both existing markers");
                Release(b); Grip(a);
                HuntingRopeValidation.SetNativeRopeSeed(a);
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                capture.TickRope(1f / 60); ActorTicks(a, 1);
                Check(target.RopeFleeSpeedMultiplier == .5f && a.FleeSpeedMultiplier == 2,
                    "Actor19 sets half of normal fleeing speed after taut controller receipt");
                var attached = target.AttachedRope; float hpAfterPull = target.Hp;
                Check(attached.remaining < attached.maximum, "Taut native arithmetic wears the attached rope");
                Release(a); Grip(a);
                Check(ReferenceEquals(attached, capture.RopeState) && attached.remaining == attached.maximum
                    && target.Hp == hpAfterPull && attached.damageCarry == 0,
                    "Regrab uses the waiting-reset rope and preserves target HP");
                // Controlled deficit tests original slack +10 independently from release reset.
                attached.remaining = attached.maximum - 25; attached.capacity = attached.maximum;
                input.MovePointer(PullPoint(a, Vector2.right, 20));
                for (int tick = 1; tick <= 3; tick++)
                {
                    capture.TickRope(1f / 60); ActorTicks(a, 1);
                    Check(attached.remaining == Math.Min(attached.maximum - 25 + tick * 10, attached.maximum)
                        && target.Hp == hpAfterPull, "Slack restores ten native units per update without HP damage: " + tick);
                }
                var anchor = a.SurfacePosition; a.animator.Update(.2f);
                Check(a.SurfacePosition == anchor, "Animation pose does not shift the mechanical rope anchor");
                float initialReach = 0;
                foreach (float size in new[] { 7f, 15f })
                {
                    camera.orthographicSize = size; camera.rect = size == 7f ? originalRect : new Rect(.1f, .1f, .8f, .8f);
                    input.MovePointer(PullPoint(a, Vector2.right, 50));
                    if (size == 7f) initialReach = capture.RopeLength;
                    capture.TickRope(1f / 60); ActorTicks(a, 1);
                    Check(capture.RopeState.phase == NdsRopePhase.Taut && Mathf.Abs(capture.RopeLength - initialReach) < .001f,
                        "World reach and tension are independent of zoom/viewport: " + size);
                }
                camera.rect = originalRect; camera.orthographicSize = 11;
                var limit = Enumerable.Range(0, 12).Select(i => (i + .5f) * Mathf.PI / 6f)
                    .Select(angle => PullPoint(a, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), 160))
                    .First(screen => input.TryRopeWorldPoint(screen - capture.RopePointerProjectionOffset, a.SurfacePosition.y, out var world)
                        && Mathf.Abs(Vector3.Distance(a.SurfacePosition, world) - capture.RopeBreakDistance) < .000003f);
                input.MovePointer(limit);
                Check(target.IsBound && Mathf.Abs(capture.RopeLength - capture.RopeBreakDistance) < .000003f,
                    "Exactly maximum diagonal world reach remains a valid input measurement");
                var releaseRope = capture.RopeState; float releaseHp = target.Hp;
                input.EndPointer(PullPoint(a, Vector2.right, 161)); capture.TickRope(1f / 60);
                Check(target.IsBound && target.Hp == releaseHp && releaseRope.remaining == releaseRope.maximum,
                    "Fast stretch-and-release takes native release18 before new break/damage arithmetic");
                ActorTicks(a, 16); Grip(a);
                input.MovePointer(PullPoint(a, Vector2.right, 161)); BreakAfterMeasure(a);
                updateHud.Invoke(hud, null);
                Check(target.RopeSnapped && target.LastSnapLength > capture.RopeBreakDistance
                    && status.gameObject.activeInHierarchy
                    && status.text.Contains($"{target.LastSnapLength / tileSpacing:0.00}/{capture.RopeBreakDistance / tileSpacing:0.00}"),
                    "Actor8 distance-snap HUD retains the measured reach and its limit");
                Check(other.IsBound, "Breaking one rope preserves the other marker");
                ActorTicks(a, 15);

                // Original arithmetic remains 292 taut updates; broken6 notification is next update.
                target.Configure(table.Animals["animal_elephant"]);
                Draw(HuntingRopeValidation.Loop(input, a)); Grip(a);
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                var wearRope = capture.RopeState; float hpBeforeHold = target.Hp;
                for (int i = 0; i < 292; i++) capture.TickRope(1f / 60);
                Check(wearRope.IsBroken && target.IsBound && target.Hp < hpBeforeHold && target.Hp > 0,
                    "Original 292 taut arithmetic updates deplete Digi Alpha and retain its mark until20");
                capture.TickRope(1f / 60); ActorTicks(a, 1);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted && other.IsBound,
                    "Next controller20 receipt reports durability depletion and preserves unrelated marks");
                updateHud.Invoke(hud, null);
                Check(status.gameObject.activeInHierarchy && status.text.Contains("0%"), "The durability-snap cause remains visible above the target");
                var durabilityFill = (UnityEngine.UI.Image)typeof(HuntingCaptureHUD).GetField("durability", Private).GetValue(hud);
                Check(durabilityFill.rectTransform.anchorMax.x == 0, "Actor8 durability snap empties the displayed rope gauge");
                ActorTicks(a, 15); input.area.Unregister(b);

                // Actual Area scheduler accumulates fractional render time into native actor/controller updates.
                // It does not apply an invented fractional event17 displacement on every render frame.
                input.area.Unregister(a);
                var carryField = typeof(HuntingWildlifeArea).GetField("simulationTickCarry", Private);
                double savedCarry = (double)carryField.GetValue(input.area);
                try
                {
                    foreach (int fps in new[] { 30, 60, 120, 144 })
                    {
                        var moving = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(moving);
                        moving.moveSpeed = 0; var movingTarget = moving.GetComponent<HuntingCaptureTarget>();
                        movingTarget.Configure(new WildlifeTable.Animal { MaxHp = 1000, FleeMultiplier = 2 });
                        camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                        Draw(HuntingRopeValidation.Loop(input, moving)); Grip(moving);
                        HuntingRopeValidation.SetNativeRopeSeed(moving);
                        carryField.SetValue(input.area, 0d);
                        var direction = SafePullDirection(moving, .15f); var origin = moving.SurfacePosition;
                        for (int frame = 0; frame < 4; frame++)
                        {
                            input.MovePointer(PullPoint(moving, direction, 100));
                            typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private).Invoke(input.area, new object[] { 1f / fps });
                            int nativeTicks = (int)Math.Floor((frame + 1) * (double)(1f / fps) * 60 + 1e-7);
                            float expected = nativeTicks * capture.RopePullSpeed / 60;
                            Check(Mathf.Abs(Vector3.ProjectOnPlane(moving.SurfacePosition - origin, Vector3.up).magnitude - expected) < .001f,
                                fps + " FPS frame" + frame + ": native60Hz preactor grip17 is consumed in the same update");
                        }
                        int emitted = (int)Math.Floor(4 * (double)(1f / fps) * 60 + 1e-7);
                        Check(Mathf.Abs(Vector3.ProjectOnPlane(moving.SurfacePosition - origin, Vector3.up).magnitude
                            - emitted * capture.RopePullSpeed / 60) < .001f, fps + " FPS all emitted preactor grip17 events are consumed once");
                        input.CancelPointer(); capture.ReleaseRope(); UnityEngine.Object.DestroyImmediate(moving.gameObject);
                    }
                    // R10: preserve source8's HP0/fractional-frame/wear/break coverage, with
                    // original state10 rejection and state11 mode2 acceptance instead of
                    // invented per-render-frame movement or universal event20 mark removal.
                    var areaTick = typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation", Private);
                    var recoilProperty = typeof(HuntingWildlifeAgent).GetProperty("NativeRopeRecoil", Private);
                    var planePosition = typeof(HuntingWildlifeAgent).GetMethod("FromBombPlane", Private);
                    var stateProperty = typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState", Private);
                    int State(HuntingWildlifeAgent actor) => (int)stateProperty.GetValue(actor);
                    foreach (int fps in new[] { 30, 60, 120, 144 })
                    {
                        var exhausted = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(exhausted);
                        exhausted.moveSpeed = 0;
                        var exhaustedTarget = exhausted.GetComponent<HuntingCaptureTarget>();
                        exhaustedTarget.Configure(new WildlifeTable.Animal { MaxHp = 1000, FleeMultiplier = 2 });
                        camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                        capture.SelectRopeGrade(NdsRopeGrade.DigiAlpha);
                        Draw(HuntingRopeValidation.Loop(input, exhausted)); Grip(exhausted);
                        exhaustedTarget.Pull(capture, 10000); ActorTicks(exhausted, 1);
                        Check(exhaustedTarget.Hp == 0 && State(exhausted) == 10 && !exhaustedTarget.IsReadyForCollection,
                            fps + " FPS HP0 enters original recovery10 without an early READY flag");
                        var hp0Rope = capture.RopeState;
                        carryField.SetValue(input.area, 0d);
                        int previousTicks = 0;
                        for (int frame = 0; frame < 4; frame++)
                        {
                            var before = exhausted.SurfacePosition; float travelled = exhausted.DistanceTravelled;
                            int remaining = hp0Rope.remaining, damageCarry = hp0Rope.damageCarry;
                            input.MovePointer(PullPoint(exhausted, Vector2.right, 100));
                            areaTick.Invoke(input.area, new object[] { 1f / fps });
                            int ticks = (int)Math.Floor((frame + 1) * (double)(1f / fps) * 60 + 1e-7);
                            var recoil = (NdsRopeRecoil)recoilProperty.GetValue(exhausted);
                            var recoilPosition = (Vector3)planePosition.Invoke(exhausted, new object[] { recoil.XQ12, recoil.YQ12 });
                            float displacement = Vector3.ProjectOnPlane(exhausted.SurfacePosition - before, Vector3.up).magnitude;
                            Check(State(exhausted) == 10 && !exhaustedTarget.IsBeingDragged
                                && Vector3.ProjectOnPlane(exhausted.SurfacePosition - recoilPosition, Vector3.up).sqrMagnitude < .00000001f
                                && Mathf.Abs(exhausted.DistanceTravelled - travelled - displacement) < .0001f,
                                fps + " FPS recovery frame" + frame + ": event17 is rejected; only decaying original recoil contributes movement");
                            Check(exhaustedTarget.Hp == 0 && hp0Rope.remaining > 0
                                && (ticks == previousTicks ? hp0Rope.remaining == remaining && hp0Rope.damageCarry == damageCarry && displacement < .000001f
                                    : hp0Rope.remaining < remaining),
                                fps + " FPS recovery frame" + frame + ": HP0 retains positive residual durability and wears only on emitted native ticks");
                            previousTicks = ticks;
                        }
                        // Finish the real actor/controller schedule; expiry's event17 is
                        // ignored by state10, so the first accepted move is the next11 tick.
                        for (int tick = 0; tick < 16 && !exhaustedTarget.IsReadyForCollection; tick++)
                        {
                            input.MovePointer(PullPoint(exhausted, Vector2.right, 100));
                            HuntingRopeValidation.StepNativeInput(input);
                        }
                        Check(State(exhausted) == 11 && exhaustedTarget.IsReadyForCollection && exhaustedTarget.IsBound,
                            fps + " FPS recovery expiry enters READY11 with its existing rope mark");
                        var readyOrigin = exhausted.SurfacePosition;
                        var readyDirection = SafePullDirection(exhausted, .2f);
                        carryField.SetValue(input.area, 0d); previousTicks = 0;
                        for (int frame = 0; frame < 4; frame++)
                        {
                            int remaining = hp0Rope.remaining, damageCarry = hp0Rope.damageCarry;
                            var before = exhausted.SurfacePosition;
                            input.MovePointer(PullPoint(exhausted, readyDirection, 100));
                            areaTick.Invoke(input.area, new object[] { 1f / fps });
                            int ticks = (int)Math.Floor((frame + 1) * (double)(1f / fps) * 60 + 1e-7);
                            float expected = ticks * capture.RopePullSpeed / 60;
                            Check(State(exhausted) == 11 && exhaustedTarget.Hp == 0 && exhaustedTarget.IsReadyForCollection
                                && Mathf.Abs(Vector3.ProjectOnPlane(exhausted.SurfacePosition - readyOrigin, Vector3.up).magnitude - expected) < .001f,
                                fps + " FPS READY frame" + frame + ": event17 moves an HP0 animal exactly3 native pixels per accepted update");
                            Check(hp0Rope.remaining > 0 && (ticks == previousTicks
                                ? hp0Rope.remaining == remaining && hp0Rope.damageCarry == damageCarry && exhausted.SurfacePosition == before
                                : hp0Rope.remaining < remaining),
                                fps + " FPS READY frame" + frame + ": residual rope durability is consumed; fractional render frames invent no wear or movement");
                            previousTicks = ticks;
                        }
                        input.EndPointer(capture.PointerPosition); HuntingRopeValidation.StepNativeInput(input);
                        Check(exhaustedTarget.IsReadyForCollection && exhaustedTarget.IsBound && !capture.IsPulling
                            && hp0Rope.remaining == hp0Rope.maximum,
                            fps + " FPS READY release resets controller durability while actor11 ignores18");
                        // E4: HP0 remains in the geometric candidate query (02065818).
                        // The post-drawing35 is rejected by READY11, not filtered before
                        // notification; ending a stroke still clears its drawing samples.
                        var hp0Loop = HuntingRopeValidation.Loop(input, exhausted);
                        int loopCount = hp0Loop.Count - 1;
                        int loopStart = Enumerable.Range(0, loopCount).First(index => camera.pixelRect.Contains(hp0Loop[index])
                            && !input.IsOverUI(hp0Loop[index]) && input.FindTarget(hp0Loop[index]) == null);
                        var strokeState = (NdsEnclosureStroke)typeof(HuntingRopeCapture).GetField("nativeStroke", Private).GetValue(capture);
                        input.BeginPointer(hp0Loop[loopStart]);
                        for (int sample = 1; sample <= loopCount; sample++)
                            HuntingRopeValidation.MoveStroke(input, hp0Loop[(loopStart + sample) % loopCount]);
                        Check(capture.OwnsPointer && !capture.IsPulling
                            && NdsEnclosureRules.Classify(strokeState.Slots, strokeState.SampleCounter, out _),
                            fps + " FPS HP0 actual closed loop is a valid drawing gesture, not a marked retouch");
                        input.EndPointer(hp0Loop[loopStart]);
                        Check(!capture.OwnsPointer && !capture.IsPulling && capture.Stroke.Count == 0 && strokeState.SampleCounter == 0,
                            fps + " FPS HP0 drawing exit clears its visible stroke and native sample counter");
                        typeof(HuntingRopeCapture).GetMethod("TickNativeDrawingForSession", Private).Invoke(capture, null);
                        Check((int)typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private).GetValue(exhausted) == 35
                            && exhaustedTarget.Hp == 0 && exhaustedTarget.IsBound,
                            fps + " FPS HP0 actor remains a geometric enclosure candidate and receives queued35");
                        ActorTicks(exhausted, 1);
                        Check(State(exhausted) == 11 && exhaustedTarget.IsReadyForCollection && exhaustedTarget.IsBound
                            && !exhausted.IsNativeTouchReacting
                            && (int)typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private).GetValue(exhausted) == -1,
                            fps + " FPS HP0 READY11 consumes enclosure35 without restarting shake or removing the existing mark");
                        foreach (bool overreach in new[] { false, true })
                        {
                            Grip(exhausted);
                            var brokenRope = capture.RopeState;
                            if (!overreach) brokenRope.remaining = 1; // Controlled final residual unit, actual controller arithmetic follows.
                            int initialRemaining = brokenRope.remaining;
                            var breakOrigin = exhausted.SurfacePosition;
                            var breakDirection = SafePullDirection(exhausted, 1f / 60);
                            input.MovePointer(PullPoint(exhausted, breakDirection, overreach ? 164 : 100));
                            Check(capture.IsPulling && !brokenRope.IsBroken && brokenRope.remaining == initialRemaining,
                                fps + " FPS HP0 " + (overreach ? "distance" : "last-unit wear") + ": pointer measurement alone cannot break the rope");
                            carryField.SetValue(input.area, 0d);
                            int emitted = 0;
                            for (int frame = 0; frame < 8 && emitted < 2; frame++)
                            {
                                areaTick.Invoke(input.area, new object[] { 1f / fps });
                                emitted = (int)Math.Floor((frame + 1) * (double)(1f / fps) * 60 + 1e-7);
                                Check(exhaustedTarget.Hp == 0 && State(exhausted) == 11 && exhaustedTarget.IsReadyForCollection && exhaustedTarget.IsBound,
                                    fps + " FPS HP0 " + (overreach ? "distance" : "last-unit wear") + " frame" + frame + ": READY11 keeps its mark through controller break20");
                                if (emitted == 0)
                                    Check(!brokenRope.IsBroken && capture.IsPulling && brokenRope.remaining == initialRemaining && exhausted.SurfacePosition == breakOrigin,
                                        fps + " FPS fractional break frame" + frame + ": no native update means no break, damage or movement");
                                else
                                    Check(brokenRope.IsBroken && !capture.IsPulling && capture.RopeState == null
                                        && brokenRope.remaining == (emitted == 1 ? 0 : brokenRope.maximum),
                                        fps + " FPS break frame" + frame + ": arithmetic selects broken6, then the following controller update restores waiting durability");
                            }
                            Check(emitted >= 2 && !exhaustedTarget.RopeSnapped && exhaustedTarget.LastReleaseReason == HuntingRopeReleaseReason.None
                                && Mathf.Abs(Vector3.ProjectOnPlane(exhausted.SurfacePosition - breakOrigin, Vector3.up).magnitude - capture.RopePullSpeed / 60) < .001f,
                                fps + " FPS HP0 break: the final arithmetic17 moves3 pixels; actor11 ignores20 instead of inventing a mark-release record");
                            updateHud.Invoke(hud, null);
                            Check(status.gameObject.activeInHierarchy && status.text.Contains("100%")
                                && Mathf.Abs(durabilityFill.rectTransform.anchorMax.x - 1) < .000001f,
                                fps + " FPS HP0 break HUD retains the native mark and shows waiting-reset durability");
                            input.EndPointer(capture.PointerPosition);
                        }
                        // Actual Hand after both HP0 break causes remains available; isolate
                        // its final phase and remove only this fixture's collected record.
                        int previousRecords = records.Count;
                        capture.SelectTool(HuntingCaptureTool.Hand);
                        input.BeginPointer(Center(exhausted));
                        Check(!exhaustedTarget.IsCollected && records.Count == previousRecords,
                            fps + " FPS HP0 after break: raw Hand press waits for its native phase");
                        typeof(HuntingCaptureInput).GetMethod("TickNativeHandForSession", Private).Invoke(input, null);
                        Check(exhaustedTarget.IsCollected && records.Count == previousRecords + 1,
                            fps + " FPS HP0 after break: actual Hand phase collects READY11 exactly once");
                        input.EndPointer(Center(exhausted));
                        Check(records.Count == previousRecords + 1, fps + " FPS HP0 Hand release does not duplicate collection");
                        records.RemoveAt(previousRecords);
                        input.CancelPointer(); capture.ReleaseRope(); UnityEngine.Object.DestroyImmediate(exhausted.gameObject);
                        capture.SelectRopeGrade(NdsRopeGrade.DigiAlpha);
                    }
                }
                finally { carryField.SetValue(input.area, savedCarry); }
                input.area.Register(a); camera.transform.position = a.SurfacePosition + Vector3.up * .7f - camera.transform.forward * 30;
                target.Configure(table.Animals["animal_rabbit"]);
                Draw(HuntingRopeValidation.Loop(input, a)); Grip(a); target.Pull(capture, 10000);
                ActorTicks(a, 1);
                Check(target.IsExhausted && a.IsNativeReadyTransitionActive && !target.IsReadyForCollection,
                    "HP zero enters recovery10 before the native READY flag");
                input.MovePointer(PullPoint(a, SafePullDirection(a, 1f / 60), 100));
                int beforeReadyWear = capture.RopeState.remaining;
                capture.TickRope(1f / 60); ActorTicks(a, 1);
                Check(capture.RopeState.remaining < beforeReadyWear && !target.IsReadyForCollection,
                    "Controller HP0 wear continues while state10 rejects forced pull17");
                input.EndPointer(capture.PointerPosition); capture.TickRope(1f / 60);
                capture.SelectTool(HuntingCaptureTool.Hand);
                input.BeginPointer(Center(a)); input.EndPointer(Center(a));
                typeof(HuntingCaptureInput).GetMethod("TickNativeHandForSession", Private).Invoke(input, null);
                Check(!target.IsCollected && records.Count == 0, "Actual postactor Hand phase refuses the animal before READY11");
                ActorTicks(a, 14);
                Check(target.IsReadyForCollection, "Recovery timer expiry enters state11 with an explicit READY flag");
                input.BeginPointer(Center(a));
                Check(!target.IsCollected && records.Count == 0, "Ready Hand press waits for its postactor native phase");
                // Isolate Hand+54 phase here so the proven recovery timer boundary is not advanced twice.
                typeof(HuntingCaptureInput).GetMethod("TickNativeHandForSession", Private).Invoke(input, null);
                Check(target.IsCollected && records.Count == 1, "Postactor Hand phase collects the ready animal");
                input.EndPointer(Center(a));
                Check(records.Count == 1, "Hand release does not duplicate collection");
                capture.ReleaseRope();
                input.area.Register(b);
                camera.transform.position = b.SurfacePosition + Vector3.up * .7f - camera.transform.forward * 30;
                var gunTarget = Center(b);
                capture.SelectTool(HuntingCaptureTool.Gun);
                float hpBeforeShot = other.Hp;
                var testGuns = new HuntingGunKit(2);
                gunProperty.SetValue(capture, testGuns);
                double shotTime = Time.timeAsDouble;
                input.BeginPointer(gunTarget);
                Check(capture.GunAmmo == 2 && !b.IsShotStopped && other.Hp == hpBeforeShot,
                    "Raw gun press retains an input intent until the original postactor family2 phase");
                typeof(HuntingRopeCapture).GetMethod("TickNativeControllersForSession", Private).Invoke(capture, null);
                Check(capture.GunAmmo == 1 && capture.GunCooldownRemaining > .5165f && !b.IsShotStopped && other.Hp == hpBeforeShot,
                    "The postactor gun family phase spends one cartridge and starts the native31-update retry interval while its hit waits for the actor tick");
                Check((int)typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private).GetValue(b) == 46,
                    "The real gun input queues native actor event46 without applying its stop early");
                var targetPanel = (RectTransform)typeof(HuntingCaptureHUD).GetField("targetPanel", Private).GetValue(hud);
                updateHud.Invoke(hud, null);
                Check(targetPanel.gameObject.activeSelf, "A visible hit shows the selected animal's health");
                var focusedPosition = camera.transform.position;
                camera.transform.position += camera.transform.right * (camera.orthographicSize * camera.aspect * 4);
                updateHud.Invoke(hud, null);
                Check(!targetPanel.gameObject.activeSelf, "An offscreen animal does not leave a floating health panel");
                camera.transform.position = focusedPosition;
                updateHud.Invoke(hud, null);
                Check(targetPanel.gameObject.activeSelf, "Returning to the same animal restores its health panel");
                HuntingRopeValidation.Step(b, 1f / 60);
                Check(b.IsShotStopped && other.Hp == hpBeforeShot
                    && (int)typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private).GetValue(b) == -1,
                    "The next actual actor tick consumes event46 and applies the gun stop without loss of HP");
                input.EndPointer(gunTarget);
                input.BeginPointer(gunTarget);
                typeof(HuntingRopeCapture).GetMethod("TickNativeControllersForSession", Private).Invoke(capture, null);
                Check(capture.GunAmmo == 1, "The cooldown blocks a second postactor gun intent");
                input.EndPointer(gunTarget);
                double retryAt = shotTime + HuntingGunKit.RetryIntervalTicks(testGuns.Selected) / 60d;
                Check(testGuns.Fire(input, gunTarget, retryAt).Fired && capture.GunAmmo == 0,
                    "The last cartridge fires after the cooldown");
                var gunState = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.LastGunState));
                var language = typeof(HuntingCaptureHUD).GetField("korean", Private);
                var hint = typeof(HuntingCaptureHUD).GetMethod("FormatHint", Private);
                var previousState = gunState.GetValue(capture);
                var previousLanguage = language.GetValue(hud);
                try
                {
                    language.SetValue(hud, true);
                    gunState.SetValue(capture, HuntingGunFireState.Fired);
                    Check(((string)hint.Invoke(hud, new object[] { null })).Contains("발사했습니다"),
                        "The Korean HUD acknowledges the last shot before displaying depleted stock");
                    gunState.SetValue(capture, HuntingGunFireState.Unavailable);
                    Check(((string)hint.Invoke(hud, new object[] { null })).Contains("저장"),
                        "The Korean HUD distinguishes a failed ammunition save from empty stock");
                }
                finally
                {
                    language.SetValue(hud, previousLanguage);
                    gunState.SetValue(capture, previousState);
                }
                Check(testGuns.Fire(input, gunTarget, shotTime + 2).State == HuntingGunFireState.Empty
                    && testGuns.CooldownRemaining(shotTime + 2) > .5165f, "An empty native trigger consumes its retry interval without firing");
                File.WriteAllText("../Document/Validation/HuntingRope_IntegrationAudit_Validation.txt", "PASS: " + checks.Count + " checks\n" + string.Join("\n",checks));
            }
            catch (Exception e) { File.WriteAllText("../Document/Validation/HuntingRope_IntegrationAudit_Validation.txt", "FAIL: " + e + "\n" + string.Join("\n",checks)); throw; }
            finally
            {
                input.CancelPointer(); capture.ReleaseRope(); capture.SelectTool(tool); capture.ropeGrade = grade;
                gunProperty.SetValue(capture, originalGuns);
                records.Clear();
                records.AddRange(recordsBefore);
                foreach (var a in fixtures) if (a != null) UnityEngine.Object.DestroyImmediate(a.gameObject);
                foreach (var a in originals) if (a != null) input.area.Register(a);
                camera.transform.position=position; camera.orthographicSize=zoom; camera.rect=originalRect; clock.hour=hour; clock.timeRunning=running;
                nav.enabled=navigation; Time.timeScale=scale; EditorApplication.isPaused=paused;
            }
        }
    }
}
