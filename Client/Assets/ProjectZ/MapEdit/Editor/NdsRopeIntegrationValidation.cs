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
        static readonly PropertyInfo LockProperty = typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.IsLoadoutLocked));

        public HuntingLoadoutValidationScope(HuntingRopeCapture capture, bool clear = false)
        {
            var session = UnityEngine.Object.FindFirstObjectByType<HuntingSession>();
            if (session != null && session.Phase != HuntingSessionPhase.Hunting)
                throw new InvalidOperationException("Start the hunt before validating field input.");
            this.capture = capture;
            items = (List<(HuntingCaptureTool, int)>)typeof(HuntingRopeCapture)
                .GetField("equippedItems", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(capture);
            previous = items.ToArray();
            wasLocked = capture.IsLoadoutLocked;
            Unlock();
            if (clear) items.Clear();
        }

        public void Unlock() => LockProperty.SetValue(capture, false);

        public void Dispose()
        {
            items.Clear();
            items.AddRange(previous);
            LockProperty.SetValue(capture, wasLocked);
        }
    }

    public static class NdsRopeIntegrationValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        [MenuItem("ProjectZ/Wildlife/Validate Equipment Input (Play Mode)")]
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
                GameObject.Find("EquipmentChoice").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Render();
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
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Gun, (int)HuntingGunId.HandBeta)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.PoisonMeat)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.NormalAlpha),
                    "Preparation can equip five distinct variants");
                Check(capture.EquippedItemCount == HuntingRopeCapture.MaxEquippedItems
                    && !capture.TryToggleEquipment(HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.MagnetAlpha),
                    "The field loadout cannot contain a sixth item");
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha)
                    && !capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha)
                    && capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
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
                Choose(HuntingCaptureTool.Rope, 1, 2);
                Check(capture.ropeGrade == NdsRopeGrade.HardGamma, "The rope picker equips the selected grade");
                Choose(HuntingCaptureTool.Gun, 0, 1);
                Check(capture.Guns.Selected == HuntingGunId.HandBeta, "The gun picker equips the selected variant");
                Choose(HuntingCaptureTool.Bait, 0, 1);
                Check(capture.BaitKind == HuntingFieldItemKind.PoisonMeat, "The bait picker equips the selected food");
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land)
                    .First(p => input.area.IsPointSafe(p, WildlifeHabitat.Land));
                camera.orthographicSize = 9;
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                var p = Screen(start);
                int baitBefore = gear.Remaining(capture.BaitKind);
                input.BeginPointer(p);
                input.EndPointer(p);
                Check(gear.Remaining(capture.BaitKind) == baitBefore - 1 && capture.LastPlacement == HuntingFieldPlacementResult.Placed,
                    "Tapping land places one food and spends its own stock");
                input.BeginPointer(p);
                input.EndPointer(p);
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
                Check(!input.EndPointer(wirePoint) && capture.TryGetWirePreview(out var startOnly, out var noEnd)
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
                input.EndPointer(wirePoint);
                input.BeginPointer(wirePoint);
                Check(!input.EndPointer(wirePoint) && capture.IsAimingWire && gear.Remaining(capture.WireKind) == before
                    && capture.LastPlacement == HuntingFieldPlacementResult.WireTooShort,
                    "Tapping the same spot again keeps the start because the wire is too short");
                input.BeginPointer(wireEnd);
                Check(input.EndPointer(wireEnd) && gear.Remaining(capture.WireKind) == before - 1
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

        [MenuItem("ProjectZ/Wildlife/Validate Rope Integration Audit (Play Mode)")]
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
            { input.BeginPointer(path[0]); foreach (var p in path) input.MovePointer(p); input.EndPointer(path[path.Count - 1]); }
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
                Check(originals.Length == 10 && originals.Count(x => x.habitat == WildlifeHabitat.Land) == 7,
                    "Runtime spawns 7 land and 3 sea animals");
                foreach (var original in originals)
                {
                    var profile = original.GetComponent<HuntingCaptureTarget>();
                    var row = table.Animals[original.animalId];
                    Check(profile.maxHp == row.MaxHp && profile.strength == row.Strength
                        && profile.captureResistance == row.CaptureResistance && profile.ropeResistanceType == row.RopeResistanceType
                        && profile.captureStage == row.CaptureStage && profile.captureRank == row.CaptureRank
                        && original.FleeSpeedMultiplier == row.FleeMultiplier, original.animalId + " runtime stats match JSON");
                    input.area.Unregister(original);
                }
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p => input.area.Refuges.Min(r => (r.point-p).sqrMagnitude)).First();
                var a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a);
                input.area.TryGetNearest(start + Vector3.right * 4, WildlifeHabitat.Land, out var second);
                var b = HuntingRopeValidation.Create(spawner, second, WildlifeHabitat.Land, "Fox"); fixtures.Add(b);
                camera.orthographicSize = 11; camera.transform.position = (start + second) * .5f + Vector3.up * .7f - camera.transform.forward * 30;
                var target = a.GetComponent<HuntingCaptureTarget>(); var other = b.GetComponent<HuntingCaptureTarget>();
                input.TryScreenBounds(a, out var firstBody, out _);
                input.TryScreenBounds(b, out var secondBody, out _);
                var min = Vector2.Min(firstBody.min, secondBody.min);
                var max = Vector2.Max(firstBody.max, secondBody.max);
                var path = HuntingRopeGestureValidation.Shape((min + max) * .5f, (max - min) * .75f, 360, 60, false, false);
                Draw(path);
                Check(target.IsBound && other.IsBound && capture.MarkedTargets.Count == 2, "One enclosure marks both animals");
                capture.SelectRopeGrade(NdsRopeGrade.HardGamma);
                input.BeginPointer(Center(a)); Check(capture.BoundTarget == target && capture.IsPulling, "Retouch chooses the first marked animal");
                Check(capture.RopeState.maximum == NdsRopeRules.Maximum(NdsRopeGrade.DigiAlpha),
                    "Changing equipment before the first grip leaves an existing rope at its bound grade");
                capture.SelectRopeGrade(NdsRopeGrade.DigiAlpha);
                input.BeginPointer(Center(a));
                Check(capture.RopeLength < .002f, "Retouching the visible body starts with a slack world reach");
                input.EndPointer(Center(a)); input.BeginPointer(Center(b));
                Check(capture.BoundTarget == other && target.IsBound, "Switching the grip preserves the other marker");
                capture.SelectTool(HuntingCaptureTool.Hand); capture.SelectTool(HuntingCaptureTool.Rope);
                Check(target.IsBound && other.IsBound && !capture.IsPulling, "Tool changes end the grip and preserve both markers");
                input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                capture.TickRope(2f/60);
                Check(target.RopeFleeSpeedMultiplier == .5f && a.FleeSpeedMultiplier == 2, "Taut movement is half of 2x fleeing, i.e. base movement speed");
                var attached = target.AttachedRope; float worn = attached.remaining, hpAfterPull = target.Hp;
                input.EndPointer(capture.PointerPosition);
                capture.SelectTool(HuntingCaptureTool.Hand); capture.SelectTool(HuntingCaptureTool.Rope);
                Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                Check(ReferenceEquals(attached, capture.RopeState) && capture.RopeState.remaining == worn && target.Hp == hpAfterPull, "Regrab, tool switch and redraw preserve rope durability and HP");
                Check(capture.RopeState.damageCarry == 0 && capture.RopeState.capacity == capture.RopeState.maximum,
                    "Retouch clears fractional damage and starts at slack capacity");
                float recoveryStart=capture.RopeState.remaining;
                input.MovePointer(PullPoint(a, Vector2.right, 20));
                capture.TickRope(.5f);
                Check(capture.RopeState.remaining > recoveryStart && capture.RopeState.remaining == capture.RopeState.maximum
                    && target.Hp == hpAfterPull, "Slack restores native durability without damaging HP");
                input.EndPointer(capture.PointerPosition);
                Check(target.RopeFleeSpeedMultiplier == 1, "Releasing restores normal fleeing speed");
                input.BeginPointer(Center(a));
                var anchor = a.SurfacePosition; a.animator.Update(.2f);
                Check(a.SurfacePosition == anchor, "Animation pose does not shift the mechanical rope anchor");
                float initialReach = 0;
                foreach (float size in new[] { 7f, 15f })
                {
                    camera.orthographicSize = size;
                    camera.rect = size == 7f ? originalRect : new Rect(.1f, .1f, .8f, .8f);
                    input.MovePointer(PullPoint(a, Vector2.right, 50));
                    if (size == 7f) initialReach = capture.RopeLength;
                    capture.TickRope(1f / 60);
                    Check(capture.RopeState.phase == NdsRopePhase.Taut && Mathf.Abs(capture.RopeLength - initialReach) < .001f,
                        "Same world endpoints give the same reach and tension at zoom " + size);
                }
                camera.rect = originalRect; camera.orthographicSize = 11;
                // Find a diagonal on level ground so the projected endpoint retains the requested length.
                var limit = Enumerable.Range(0, 12).Select(i => (i + .5f) * Mathf.PI / 6f)
                    .Select(angle => PullPoint(a, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), 160))
                    .First(screen => input.TryRopeWorldPoint(screen - capture.RopePointerProjectionOffset, a.SurfacePosition.y, out var world)
                        && Mathf.Abs(Vector3.Distance(a.SurfacePosition, world) - capture.RopeBreakDistance) < .000003f);
                input.MovePointer(limit);
                Check(target.IsBound && Mathf.Abs(capture.RopeLength - capture.RopeBreakDistance) < .000003f,
                    "Exactly the maximum world reach diagonally does not trigger an early break");
                input.EndPointer(PullPoint(a, Vector2.right, 161));
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched,
                    "Fast stretch-and-release breaks before a simulation tick");
                Check(other.IsBound, "A broken rope only clears its own target marker");

                Draw(HuntingRopeValidation.Loop(input, a));
                input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 159.5f));
                capture.TickRope(1f / 120f);
                // Simulate a projection change after pointer input and before the remaining
                // half of the native tick. Pull motion could otherwise shrink this reach.
                var cameraBeforeStretch = camera.transform.position;
                float shift = capture.WorldDistance(160.4f) - capture.RopeLength;
                camera.transform.position += camera.transform.right * shift;
                var positionBeforePull = a.transform.position;
                Check(input.TryRopeWorldPoint(capture.PointerPosition - capture.RopePointerProjectionOffset, a.SurfacePosition.y, out var worldPointer)
                    && Vector3.Distance(a.SurfacePosition, worldPointer) > capture.RopeBreakDistance,
                    "The rope crosses the maximum world distance between native ticks");
                capture.TickRope(1f / 120f);
                camera.transform.position = cameraBeforeStretch;
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                    && a.transform.position == positionBeforePull, "A fractional pull frame checks reach before moving the animal");

                // Use a fresh rope with the stronger table profile.
                target.Configure(table.Animals["animal_elephant"]);
                Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 50));
                var hpBeforeHold = target.Hp;
                for (int i = 0; i < 292 && capture.IsPulling; i++) capture.TickRope(1f/60);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted,
                    "A held grip depletes Digi Alpha at the original 292 taut ticks");
                Check(target.Hp < hpBeforeHold && target.Hp > 0 && other.IsBound, "Stationary tension damages the stronger profile and preserves other marks");
                updateHud.Invoke(hud, null);
                Check(status.gameObject.activeInHierarchy && (status.text == "ROPE SNAPPED  ·  DURABILITY 0%" || status.text == "줄 끊김  ·  내구도 0%"),
                    "A wear snap stays visible above the animal with its cause");
                var fill = (UnityEngine.UI.Image)typeof(HuntingCaptureHUD).GetField("durability", Private).GetValue(hud);
                Check(fill.rectTransform.anchorMax.x == 0, "A broken rope empties the durability gauge");
                // Keep the second actor out of collision tests, preserving its marker.
                input.area.Unregister(b);
                target.Configure(table.Animals["animal_rabbit"]);
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    Draw(HuntingRopeValidation.Loop(input, a)); input.BeginPointer(Center(a));
                    var direction = SafePullDirection(a, 4f / fps);
                    for (int i = 0; i < 4; i++)
                    {
                        var before = a.SurfacePosition;
                        input.MovePointer(PullPoint(a, direction, 100));
                        capture.TickRope(1f/fps);
                        float moved = Vector3.ProjectOnPlane(a.SurfacePosition - before, Vector3.up).magnitude;
                        Check(Mathf.Abs(moved - capture.RopePullSpeed * target.PullSpeedMultiplier / fps) < .001f,
                            fps + " FPS frame " + i + " moves continuously in world units: " + moved.ToString("F3"));
                    }
                    input.EndPointer(capture.PointerPosition);
                }
                input.BeginPointer(Center(a)); target.Pull(capture,10000);
                var exhaustedPosition = a.transform.position;
                var pullDirection = SafePullDirection(a, 1f / 120);
                input.MovePointer(PullPoint(a, pullDirection, 100)); capture.TickRope(1f/120);
                Check(target.IsExhausted && target.IsBeingDragged && a.transform.position != exhaustedPosition,
                    "HP zero animal remains draggable with fractional frame motion");
                Check(capture.RopeState.remaining < capture.RopeState.maximum, "HP zero does not stop rope wear");
                input.EndPointer(capture.PointerPosition);
                input.BeginPointer(Center(a));
                input.MovePointer(PullPoint(a, Vector2.right, 164));
                Check(!target.IsBound && !capture.IsPulling && target.IsExhausted
                    && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched && target.LastSnapLength > capture.RopeBreakDistance,
                    "Overstretch still snaps an exhausted target and records its reach");
                updateHud.Invoke(hud, null);
                Check(status.gameObject.activeInHierarchy
                    && (status.text.StartsWith("ROPE SNAPPED") || status.text.StartsWith("줄 끊김"))
                    && status.text.Contains($"{target.LastSnapLength / tileSpacing:0.00}/{capture.RopeBreakDistance / tileSpacing:0.00}"),
                    "Distance snap stays visible below READY with the measured reach");
                capture.SelectTool(HuntingCaptureTool.Hand);
                input.BeginPointer(Center(a));
                Check(target.IsCollected && records.Count == 1, "Hand collects on press without waiting for release or a hold timer");
                input.EndPointer(Center(a));
                Check(records.Count == 1, "Hand release does not duplicate the collection");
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
                Check(capture.GunAmmo == 1 && capture.GunCooldownRemaining > .4999f && b.IsShotStopped && other.Hp == hpBeforeShot,
                    "A loaded gun starts the native 30-tick cooldown and applies a stop without loss of HP");
                input.EndPointer(gunTarget);
                input.BeginPointer(gunTarget);
                Check(capture.GunAmmo == 1, "The cooldown blocks a second shot");
                input.EndPointer(gunTarget);
                Check(testGuns.Fire(input, gunTarget, shotTime + .5).Fired && capture.GunAmmo == 0,
                    "The last cartridge fires after the cooldown");
                Check(testGuns.Fire(input, gunTarget, shotTime + 2).State == HuntingGunFireState.Empty
                    && testGuns.CooldownRemaining(shotTime + 2) == 0, "An empty gun cannot fire or restart the cooldown");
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
