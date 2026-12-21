using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectZ.MapEdit.Editor
{
    public static class NdsRopeValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        [Serializable] public sealed class OracleCases { public OracleCase[] cases; public DamageOracleCase[] damageCases; }
        [Serializable] public sealed class DamageOracleCase
        {
            public int grade, stage, rank, hp, expectedRate;
        }
        [Serializable] public sealed class OracleCase
        {
            public int maximum, capacity, remaining, state, dx, dy, resistanceType, bracing, damageRate, damageCarry;
            public int expectedRemaining, expectedCapacity, expectedCarry, expectedDamage, expectedState;
        }
        [MenuItem("Tools/Project Z/Wildlife/Validate NDS Rope Arithmetic")]
        public static void ValidateArithmetic() => ValidateArithmetic("../Document/Research/HuntingRope_NdsOracle.json");

        public static void ValidateArithmetic(string oraclePath)
        {
            var data = JsonUtility.FromJson<OracleCases>(File.ReadAllText(oraclePath));
            Directory.CreateDirectory("../Document/Validation");
            if (data.cases == null || data.cases.Length != 1800 || data.damageCases == null || data.damageCases.Length != 360)
                throw new InvalidOperationException("Native oracle is incomplete; regenerate it with Document/Tools/verify_nds_rope.py.");
            foreach (var c in data.damageCases)
                if (NdsRopeRules.DamageRate((NdsRopeGrade)c.grade, (NdsCaptureStage)c.stage, c.rank, c.hp) != c.expectedRate)
                    throw new InvalidOperationException($"Native damage-rate mismatch: grade={c.grade}, stage={c.stage}, rank={c.rank}, HP={c.hp}");
            for (int i = 0; i < data.cases.Length; i++)
            {
                var c = data.cases[i];
                var s = new NdsRopeState(NdsRopeGrade.DigiAlpha, c.damageRate)
                { maximum = c.maximum, capacity = c.capacity, remaining = c.remaining, phase = (NdsRopePhase)c.state, damageCarry = c.damageCarry };
                int damage = s.Step(c.dx, c.dy, c.resistanceType, c.bracing != 0);
                if (damage != c.expectedDamage || s.remaining != c.expectedRemaining || s.capacity != c.expectedCapacity
                    || s.damageCarry != c.expectedCarry || (int)s.phase != c.expectedState)
                    throw new InvalidOperationException("Native ARM parity failed at case " + i);
            }
            foreach (var pair in new[] { (39, -1), (40, 292), (80, 195), (160, 195), (161, 1) })
            {
                var state = new NdsRopeState(NdsRopeGrade.DigiAlpha, 0); int ticks = 0;
                while (!state.IsBroken && ticks < 1200) { state.Step(pair.Item1 * 4096, 0, 1, false); ticks++; }
                if ((state.IsBroken ? ticks : -1) != pair.Item2) throw new InvalidOperationException("Native lifetime mismatch at " + pair.Item1);
            }
            for (int grade = 0; grade < 12; grade++)
                if (NdsRopeRules.Maximum((NdsRopeGrade)grade) != new[] { 360, 720, 1020 }[grade % 3]) throw new InvalidOperationException("Grade capacity mismatch");
            File.WriteAllText("../Document/Validation/HuntingRope_NdsArithmetic_Validation.txt",
                "PASS: " + data.cases.Length + " C# steps and " + data.damageCases.Length + " damage-rate initializations match native ARM outputs; 12 grade initializations; 5 sustained boundary traces.\n"
                + "Digi Alpha, normal resistance, no bracing: 39px holds indefinitely; 40px breaks at tick 292; 80px and 160px at tick 195; 161px at tick 1.\n");
            Debug.Log("[NDS rope] Native arithmetic parity passed: " + data.cases.Length + " steps + " + data.damageCases.Length + " damage rates");
        }
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
            Directory.CreateDirectory("../Document/Validation");
            var checks = new List<string>();
            void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks.Add(message); }
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var capture = input.GetComponent<HuntingRopeCapture>(); var camera = input.targetCamera;
            using var loadout = new HuntingLoadoutValidationScope(capture, true);
            var navigation = camera.GetComponent<HuntingCameraController>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var originals = input.area.Animals.ToArray(); var fixtures = new List<HuntingWildlifeAgent>();
            var position = camera.transform.position; float zoom = camera.orthographicSize, hour = clock.hour, scale = Time.timeScale;
            bool paused = EditorApplication.isPaused, nav = navigation.enabled, run = clock.timeRunning;
            var tool = capture.tool; var grade = capture.ropeGrade;
            var records = (List<HuntingRopeCapture.CaptureRecord>)typeof(HuntingRopeCapture).GetField("collected", Private).GetValue(capture);
            var recordsBefore = records.ToArray();
            Mouse mouse = null; Touchscreen touch = null;
            Vector2 Center(HuntingWildlifeAgent a) { input.TryScreenBounds(a, out var b, out _); return b.center; }
            void Circle(HuntingWildlifeAgent a)
            {
                input.CancelPointer();
                camera.transform.position = a.SurfacePosition + Vector3.up * .7f - camera.transform.forward * 30;
                Check(input.TryScreenBounds(a, out var circleBounds, out _), "Circle fixture actor has screen bounds");
                var loop = HuntingRopeValidation.Loop(input, a);
                Check(loop.All(p => camera.pixelRect.Contains(p)) && !input.IsOverUI(loop[0]),
                    $"Circle fixture stays inside gameplay: actor={a.SurfacePosition}, bounds={circleBounds}, first={loop[0]}, viewport={camera.pixelRect}");
                HuntingRopeValidation.Draw(input, loop);
                Check(a.GetComponent<HuntingCaptureTarget>().IsBound,
                    $"Circle fixture received its actual enclosure before retouch: state={typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState", Private).GetValue(a)}, pending={typeof(HuntingWildlifeAgent).GetProperty("PendingNativeActorEventCode", Private).GetValue(a)}, message={capture.Message}, bounds={circleBounds}");
                input.BeginPointer(Center(a));
                HuntingRopeValidation.SettleQueuedGrip(input);
            }
            void DeliverController(HuntingWildlifeAgent actor)
            {
                capture.TickRope(1f / 60);
                HuntingRopeValidation.Step(actor, 1f / 60);
            }
            void FinishRecovery(HuntingWildlifeAgent actor)
            {
                for (int tick = 0; tick < 16 && actor.IsNativeReadyTransitionActive; tick++)
                    HuntingRopeValidation.Step(actor, 1f / 60);
                Check(!actor.IsNativeReadyTransitionActive, "Steady-state fixture completed the bounded native15-tick recovery");
            }
            Vector2 PullPoint(HuntingWildlifeAgent a, float nativeDistance)
                => HuntingRopeValidation.PullPoint(input, capture, a, Vector2.right, nativeDistance);
            void Hold(HuntingWildlifeAgent a, float nativeDistance, int ticks)
            {
                // Isolate controller arithmetic at a fixed actor position. Actual
                // producer/receipt and locomotion are tested separately below.
                input.MovePointer(PullPoint(a, nativeDistance));
                for (int i = 0; i < ticks; i++) capture.TickRope(1f / 60);
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false; clock.hour = 22; navigation.enabled = false;
                records.Clear();
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
                    "The actual controller coordinator has an explicit rope family slot");
                foreach (var actor in originals) input.area.Unregister(actor);
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p => input.area.Refuges.Min(r => (r.point - p).sqrMagnitude)).First();
                var a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a);
                input.area.TryGetNearest(start + Vector3.left * 8, WildlifeHabitat.Land, out var other);
                var b = HuntingRopeValidation.Create(spawner, other, WildlifeHabitat.Land, "Fox"); fixtures.Add(b);
                float sleepingAlertRadius = capture.WorldDistance(80);
                var nearby = input.area.GetSpawnPoints(WildlifeHabitat.Land)
                    .First(p => (p - start).sqrMagnitude >= 1.5f * 1.5f
                        && (p - start).sqrMagnitude < sleepingAlertRadius * sleepingAlertRadius
                        && input.ProjectCapturePoint(p).y > input.ProjectCapturePoint(start).y + 5);
                var neighbor = HuntingRopeValidation.Create(spawner, nearby, WildlifeHabitat.Land, "Fox"); fixtures.Add(neighbor);
                camera.orthographicSize = 9; camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                var hud = capture.GetComponent<HuntingCaptureHUD>();
                var render = typeof(HuntingCaptureHUD).GetMethod("LateUpdate", Private);
                render.Invoke(hud, null);
                Canvas.ForceUpdateCanvases();
                var toolbar = (RectTransform)GameObject.Find("Tools").GetComponentInChildren<UnityEngine.UI.Button>().transform;
                var eventCamera = toolbar.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>().eventCamera;
                var toolbarPoint = RectTransformUtility.WorldToScreenPoint(eventCamera, toolbar.TransformPoint(toolbar.rect.center));
                capture.SelectTool(HuntingCaptureTool.Rope); capture.ropeGrade = NdsRopeGrade.DigiAlpha;
                var target = a.GetComponent<HuntingCaptureTarget>();
                HuntingRopeValidation.BeginNaturalRest(a); HuntingRopeValidation.BeginNaturalRest(b); HuntingRopeValidation.BeginNaturalRest(neighbor);
                Check(a.IsSleeping && b.IsSleeping && neighbor.IsSleeping, "Each fixture enters rest through its own fatigue state");
                var loop = HuntingRopeValidation.Loop(input, a);
                input.BeginPointer(loop[0]); foreach (var p in loop.Skip(1).Take(8)) HuntingRopeValidation.MoveStroke(input, p); input.EndPointer(loop[8]);
                Check(!target.IsBound && !neighbor.IsCaptureAttemptActive, "Half-circle neither binds nor disturbs nearby animals");
                input.BeginPointer(toolbarPoint);
                Check(input.IsOverUI(toolbarPoint) && !input.IsPointerCaptured, "A new gesture over the toolbar is blocked");

                touch = InputSystem.AddDevice<Touchscreen>();
                void Touch(int id, Vector2 p, UnityEngine.InputSystem.TouchPhase phase)
                {
                    if (phase == UnityEngine.InputSystem.TouchPhase.Moved) HuntingRopeValidation.PrepareStrokeFrame(input);
                    InputSystem.QueueStateEvent(touch, new TouchState { touchId = id, position = p, phase = phase });
                    InputSystem.Update(); typeof(HuntingCaptureInput).GetMethod("Update", Private).Invoke(input, null);
                }
                Touch(1, loop[0], UnityEngine.InputSystem.TouchPhase.Began);
                foreach (var p in loop.Skip(1)) Touch(1, p, UnityEngine.InputSystem.TouchPhase.Moved);
                Check(!target.IsBound && !capture.IsPulling, "Drawing a full circle while held does not start capture or damage");
                Touch(1, loop[loop.Count - 1], UnityEngine.InputSystem.TouchPhase.Ended);
                Check(!target.IsBound, "Touch release queues its marker until the actual actor tick");
                HuntingRopeValidation.SettleQueuedEnclosure(input);
                Check(target.IsBound && !capture.IsPulling && !input.IsPointerCaptured, "Circle release marks the target and ends the first gesture");
                Check(neighbor.IsFastWalking && !neighbor.IsSeekingRefuge && !neighbor.IsCaptureAttemptActive
                    && !neighbor.IsSleeping && !neighbor.GetComponent<HuntingCaptureTarget>().IsBound
                    && b.IsSleeping, "Native event16 wakes the drowsy neighbor into mode1/state3 repulsion without a rope/refuge attempt; the distant sleeper stays asleep");
                var neighborStart = neighbor.SurfacePosition;
                for (int i = 0; i < 10; i++) HuntingRopeValidation.Step(neighbor, .05f);
                Check(neighbor.SurfacePosition != neighborStart, "Nearby animal moves along its native cursor-repulsion route");
                input.area.Unregister(neighbor);
                for (int i = 0; i < 3600; i++) capture.TickRope(1f / 60);
                Check(target.IsBound && target.Hp == target.maxHp && capture.RopeState == null, "Marked target has no separate 60-second waiting deadline or idle damage");
                Touch(1, Center(a), UnityEngine.InputSystem.TouchPhase.Began);
                Check(!capture.IsPulling, "Touch retouch remains an intent before the controller phase");
                HuntingRopeValidation.SettleQueuedGrip(input);
                Check(capture.IsPulling && capture.RopeState.maximum == 360, "Retouching the marked animal starts a fresh native pull");
                Touch(2, loop[10], UnityEngine.InputSystem.TouchPhase.Began);
                Check(target.IsBound && !capture.IsPulling && !input.IsPointerCaptured, "Second finger releases the grip and preserves the target marker");
                Touch(1, loop[0], UnityEngine.InputSystem.TouchPhase.Ended); Touch(2, loop[10], UnityEngine.InputSystem.TouchPhase.Ended);
                InputSystem.RemoveDevice(touch); touch = null;
                Circle(a);
                Check(target.IsBound && !a.IsSleeping && b.IsSleeping, "Rope mark keeps its target awake while a distant animal sleeps");
                var before = a.transform.position;
                for (int n = 0; n < 20; n++) HuntingRopeValidation.Step(a, .05f);
                Check(a.transform.position != before && target.IsBound && a.IsSeekingRefuge, "Bound animal still flees toward a reachable refuge");
                Hold(a, 20, 600);
                Check(target.IsBound && target.Hp == target.maxHp && capture.RopeState.remaining == 360, "Ten seconds of slack neither damages nor expires the rope");

                var points = (List<Vector2>)typeof(HuntingCaptureHUD).GetField("ropePoints", Private).GetValue(hud);
                var label = (UnityEngine.UI.Text)typeof(HuntingCaptureHUD).GetField("targetLabel", Private).GetValue(hud);
                foreach (var direction in new[] { Vector2.left, Vector2.up, Vector2.right, Vector2.down, new Vector2(-1, 1).normalized })
                {
                    var end = HuntingRopeValidation.PullPoint(input, capture, a, direction, 80);
                    input.MovePointer(end); render.Invoke(hud, null);
                    Check(points.Count == 2 && Vector2.Distance(points[1], end) < .01f
                        && points[0] == capture.RopeAnchor && (label.text.StartsWith("PULL") || label.text.StartsWith("당기기")),
                        "Only the pull line is rendered, with a pull cue and endpoints following drag " + direction);
                }
                var cameraBeforeToolbar = camera.transform.position;
                Check(input.TryRopeWorldPoint(toolbarPoint - capture.RopePointerProjectionOffset, a.SurfacePosition.y, out var toolbarGround), "Toolbar point can be projected to the map");
                camera.transform.position += Vector3.ProjectOnPlane(a.SurfacePosition - toolbarGround, Vector3.up);
                input.MovePointer(toolbarPoint); capture.TickRope(1f / 60);
                Check(input.IsOverUI(toolbarPoint) && capture.IsPulling && target.IsBound,
                    "Held rope can cross a UI button within its distance limit");
                input.EndPointer(capture.PointerPosition);
                DeliverController(a);
                camera.transform.position = cameraBeforeToolbar;
                Check(target.IsBound && !capture.IsPulling && capture.RopeState == null, "Pointer release ends pulling and preserves the enclosure marker");
                render.Invoke(hud, null);
                Check(points.Count == 49 && !label.text.StartsWith("PULL") && !label.text.StartsWith("당기기"),
                    "Releasing the grip restores the waiting marker and clears the pull cue");
                FinishRecovery(a);
                input.BeginPointer(Center(a));
                HuntingRopeValidation.SettleQueuedGrip(input);
                Check(capture.IsPulling && capture.RopeState == target.AttachedRope && capture.RopeState.remaining == 360,
                    "Regrabbing the same marker uses the rope reset by the full waiting entry");

                target.Configure(new WildlifeTable.Animal { MaxHp = 100, Strength = 1, CaptureResistance = 1, FleeMultiplier = 2, CaptureStage = NdsCaptureStage.Champion });
                input.EndPointer(Center(a)); DeliverController(a); FinishRecovery(a);
                input.BeginPointer(Center(a)); HuntingRopeValidation.SettleQueuedGrip(input);
                Vector2 safePull = default;
                Vector3 expectedMovement = default;
                var root = a.SurfacePosition;
                float distancePerTick = capture.RopePullSpeed / NdsRopeRules.TicksPerSecond;
                foreach (var dir in new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down })
                {
                    var pointer = HuntingRopeValidation.PullPoint(input, capture, a, dir, 100);
                    if (!input.TryRopeWorldPoint(pointer - capture.RopePointerProjectionOffset, root.y, out var world)) continue;
                    var delta = Vector3.ProjectOnPlane(world - root, Vector3.up).normalized * distancePerTick;
                    if (!input.area.TrySampleSurface(root + delta, out var step, out _)
                        || Mathf.Abs(step.y - root.y) > input.area.maxStepHeight || !input.area.IsSegmentSafe(root, step)) continue;
                    safePull = pointer;
                    expectedMovement = delta;
                    break;
                }
                Check(expectedMovement != Vector3.zero, "Movement fixture has a safe pull direction");
                input.MovePointer(safePull);
                capture.TickRope(1f / 60);
                Check(a.SurfacePosition == root, "Controller17 waits for the next actor receipt before moving its root");
                HuntingRopeValidation.Step(a, 1f / 60);
                var displacement = Vector3.ProjectOnPlane(a.SurfacePosition - root, Vector3.up);
                Check(target.IsBeingDragged && Vector3.Distance(displacement, expectedMovement) < .005f,
                    $"Strong pull moves the actual root by one tick of world distance ({displacement:F4}, expected {expectedMovement:F4})");
                var dragged = a.transform.position;
                Check(target.IsBeingDragged && a.IsMoving, "The accepted strong command owns that actor update");
                typeof(HuntingCaptureTarget).GetField("braceTicks", Private).SetValue(target, 20);
                capture.TickRope(1f / 60);
                Check(a.transform.position == dragged, "A braced controller update emits resistance without moving the root");
                HuntingRopeValidation.Step(a, 1f / 60);
                Check(!target.IsBeingDragged && target.IsBracingAgainstRope,
                    "Actor receipt applies resistance19 and clears the prior strong-drag flag");
                input.EndPointer(capture.PointerPosition); DeliverController(a); FinishRecovery(a);
                input.BeginPointer(Center(a)); HuntingRopeValidation.SettleQueuedGrip(input);
                Hold(a, 20, 1);
                for (int n = 0; n < 10; n++) HuntingRopeValidation.Step(a, .05f);
                Check(a.transform.position != dragged && a.IsSeekingRefuge, "Slack or release resumes a valid escape route after displacement");
                var collisionStart = a.SurfacePosition;
                target.SetRopeDragging(true);
                bool movedOffMap = a.ApplyRopePull(collisionStart + Vector3.right * 10000, 1f / 60);
                Check(!movedOffMap && a.SurfacePosition == collisionStart,
                    $"Pull cannot teleport its logical surface point through invalid terrain: moved={movedOffMap}, before={collisionStart}, after={a.SurfacePosition}");
                target.EndRopePull();

                var table = WildlifeTable.Parse(spawner.tableJson.text);
                var foxProfile = table.Animals["animal_fox"];
                capture.ReleaseRope(); target.Configure(foxProfile); Circle(a);
                HuntingRopeValidation.SetNativeRopeSeed(a);
                var rate = NdsRopeRules.DamageRate(capture.ropeGrade, foxProfile.CaptureStage, foxProfile.CaptureRank, Mathf.RoundToInt(foxProfile.MaxHp));
                var native = new NdsRopeState(capture.ropeGrade, rate);
                float expectedHp = foxProfile.MaxHp;
                for (int i = 0; i < 60; i++) expectedHp -= native.Step(60 * 4096, 0, foxProfile.RopeResistanceType, false);
                Hold(a, 60, 60);
                Check(!target.IsBracingAgainstRope, "The isolated arithmetic window stays unbraced; coupled RNG and actor countdowns have a separate native-brace fixture");
                Check(target.IsBound && target.Hp == expectedHp && capture.RopeState.remaining == native.remaining
                    && capture.IsApplyingPull, "Stationary held tension uses native damage and durability without the authored resistance multiplier");
                float worn = capture.RopeState.remaining; Hold(a, 20, 600);
                Check(capture.RopeState.remaining > worn && capture.RopeState.remaining == 360, "Moving closer restores durability while held");
                capture.ReleaseRope();
                target.Configure(new WildlifeTable.Animal { MaxHp = 100, Strength = 1, CaptureResistance = 1, FleeMultiplier = 2, CaptureStage = NdsCaptureStage.Champion });
                Circle(a);
                Check(target.IsBound && capture.IsPulling && capture.RopeState.damageRate == 0 && target.Hp == target.maxHp,
                    $"Incompatible-grade fixture starts bound at fullHP with zero damage rate: state={typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState", Private).GetValue(a)}, HP={target.Hp}/{target.maxHp}, bound={target.IsBound}, pulling={capture.IsPulling}, rate={capture.RopeState?.damageRate}, pos={a.SurfacePosition}");
                Hold(a, 50, 291);
                Check(target.IsBound && target.Hp == target.maxHp && capture.RopeState.damageRate == 0,
                    $"An incompatible wire wears without damaging the target: bound={target.IsBound}, HP={target.Hp}/{target.maxHp}, rate={capture.RopeState?.damageRate}, remaining={capture.RopeState?.remaining}, actor={typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState", Private).GetValue(a)}, pulling={capture.IsPulling}");
                Hold(a, 50, 1);
                Check(target.IsBound && !capture.IsPulling && target.AttachedRope.remaining == 0,
                    "Native arithmetic selects broken6 on tick292 before the actor mark is cleared");
                DeliverController(a);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted,
                    "The following broken-controller transition emits20 and the actor clears the mark on receipt");
                FinishRecovery(a); Circle(a);
                capture.RopeState.damageRate = 4096;
                float hpBeforeOverstretch = target.Hp;
                Hold(a, 161, 1);
                Check(target.IsBound && !capture.IsPulling && target.Hp == hpBeforeOverstretch - 2,
                    "Overstretch arithmetic applies its final strong damage before event20 receipt");
                DeliverController(a);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched,
                    "Overstretch clears the actor mark only when the subsequent20 is received");
                FinishRecovery(a);
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    capture.ReleaseRope(); Circle(a); HuntingRopeValidation.SetNativeRopeSeed(a); Hold(a, 50, 0);
                    for (int i = 0; i < fps; i++) capture.TickRope(1f / fps);
                    var expected = new NdsRopeState(NdsRopeGrade.DigiAlpha, 0);
                    for (int i = 0; i < 60; i++) expected.Step(50 * 4096, 0, 1, false);
                    Check(capture.RopeState.remaining == expected.remaining, "Durability is identical at " + fps + " render FPS");
                }
                float pausedWear = capture.RopeState.remaining; Time.timeScale = 0; capture.TickRope(5);
                Check(capture.RopeState.remaining == pausedWear, "Pause does not consume durability"); Time.timeScale = 1;

                input.CancelPointer();
                // A clean HP fixture makes sustained damage and collection assertions precise.
                fixtures.Remove(a); UnityEngine.Object.DestroyImmediate(a.gameObject);
                a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a); target = a.GetComponent<HuntingCaptureTarget>();
                mouse = InputSystem.AddDevice<Mouse>();
                void Mouse(Vector2 p, bool down)
                {
                    if (down) HuntingRopeValidation.PrepareStrokeFrame(input);
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = p, buttons = (ushort)(down ? 1 : 0) });
                    InputSystem.Update(); typeof(HuntingCaptureInput).GetMethod("Update", Private).Invoke(input, null);
                    if (capture.tool == HuntingCaptureTool.Hand) HuntingRopeValidation.StepNativeInput(input);
                }
                loop = HuntingRopeValidation.Loop(input, a);
                Mouse(loop[0], false); Mouse(loop[0], true); foreach (var p in loop.Skip(1)) Mouse(p, true);
                Check(!target.IsBound && !capture.IsPulling, "Real mouse keeps circle drawing separate from pulling");
                Mouse(loop[loop.Count - 1], false);
                Check(!target.IsBound, "Mouse release queues its marker until the actual actor tick");
                HuntingRopeValidation.SettleQueuedEnclosure(input);
                Check(target.IsBound && !capture.IsPulling, "Real mouse circle release leaves the animal roped");
                Mouse(Center(a), true);
                Check(!capture.IsPulling, "Mouse retouch is deferred until the pre-actor grip-controller phase");
                HuntingRopeValidation.SettleQueuedGrip(input);
                Check(capture.IsPulling, "Real mouse retouch starts pulling after the native waiting and warmup transitions");
                Mouse(PullPoint(a, 60), true);
                for (int i = 0; i < 290 && !target.IsExhausted; i++) capture.TickRope(1f / 60);
                Check(target.IsExhausted && target.IsBound, "An actual mouse-held taut wire reduces rabbit HP to zero");
                Mouse(capture.PointerPosition, false);
                capture.TickRope(1f / 60); // Emit18 without more arithmetic. A previously queued19 can win the native input slot.
                // This arithmetic-only window checks HP0/READY, not18 receipt; ReleaseRecovery proves actual per-frame18.
                capture.SelectTool(HuntingCaptureTool.Hand);
                Check(!target.IsReadyForCollection && !capture.TryCollect(a), "HP zero alone does not permit early Hand collection");
                for (int tick = 0; tick < 15; tick++) HuntingRopeValidation.Step(a, 1f / 60);
                Check(a.IsNativeReadyTransitionActive && !target.IsReadyForCollection,
                    "The fifteenth actor tick leaves state10 at timer zero without early READY");
                HuntingRopeValidation.Step(a, 1f / 60); a.animator.Update(.4f);
                Check(target.IsReadyForCollection, "The next actor transition enters native state11 READY");
                Check(!a.IsMoving && a.animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sleep"), "Exhausted animal rests");
                for (int i = 0; i < 361; i++) HuntingRopeValidation.Step(a, 1f / 60);
                Check(target.maxHp == 90 && target.Hp == 0 && target.IsExhausted, "Native integer recovery remains zero for the 90-HP rabbit, even while marked");
                Mouse(capture.PointerPosition, false); capture.SelectTool(HuntingCaptureTool.Hand);
                for (int i = 0; i < capture.CaptureCapacity; ++i)
                    records.Add(new HuntingRopeCapture.CaptureRecord { capacityCost = 12 });
                Mouse(Center(a), true); Mouse(Center(a), false);
                Check(!target.IsCollected && target.IsExhausted && input.area.Animals.Contains(a) && records.Count == capture.CaptureCapacity
                    && capture.LastCollectionResult == HuntingCollectionResult.CapacityFull,
                    "A full trip leaves the animal and prior captures intact");
                records.RemoveAt(records.Count - 1);
                Mouse(Center(a), true); Mouse(Center(a), false);
                Check(target.IsCollected && records.Count == capture.CaptureCapacity && records[records.Count - 1].capacityCost == 1 && !input.area.Animals.Contains(a)
                    && capture.RemainingCaptureCapacity == 0 && capture.LastCollectionResult == HuntingCollectionResult.Collected,
                    "A single free slot accepts one animal regardless of legacy weights");
                records.RemoveRange(0, records.Count - 1);
                Check(!capture.TryCollect(a), "Collection cannot duplicate");

                capture.SelectTool(HuntingCaptureTool.Rope); camera.transform.position = b.transform.position + Vector3.up * .7f - camera.transform.forward * 30;
                Circle(b); var bTarget = b.GetComponent<HuntingCaptureTarget>();
                for (int n = 0; n < 6000 && !b.IsHidden; n++) HuntingRopeValidation.Step(b, .05f);
                Check(b.IsHidden && !bTarget.IsBound && bTarget.LastReleaseReason == HuntingRopeReleaseReason.Escaped, "Bound fleeing animal can escape into refuge");
                input.CancelPointer();
                var seaPoint = input.area.GetSpawnPoints(WildlifeHabitat.Sea).First();
                var sea = HuntingRopeValidation.Create(spawner, seaPoint, WildlifeHabitat.Sea, "Penguin"); fixtures.Add(sea);
                var seaTarget = sea.GetComponent<HuntingCaptureTarget>();
                var recoveryProfile = new WildlifeTable.Animal { MaxHp = 100, Strength = 1, CaptureResistance = 1, FleeMultiplier = 2 };
                seaTarget.Configure(recoveryProfile);
                Check(seaTarget.Bind(capture), "Sea animal supports binding");
                seaTarget.Pull(capture, 30);
                var recover = typeof(HuntingCaptureTarget).GetMethod("Recover", Private);
                recover.Invoke(seaTarget, new object[] { 360f / 60 });
                Check(seaTarget.Hp == 70 && !seaTarget.IsExhausted, "A standing animal keeps its HP through recovery tick 360");
                recover.Invoke(seaTarget, new object[] { 1f / 60 });
                Check(seaTarget.Hp == 75 && !seaTarget.IsExhausted, "A standing animal recovers HP at native tick 361");
                recover.Invoke(seaTarget, new object[] { 361f / 60 });
                Check(seaTarget.Hp == 80 && !seaTarget.IsExhausted, "A standing animal continues recovering toward full HP");
                seaTarget.Configure(recoveryProfile);
                seaTarget.Pull(capture, 100);
                for (int i = 0; i < 360; i++) HuntingRopeValidation.Step(sea, 1f / 60);
                Check(seaTarget.Hp == 0 && seaTarget.IsExhausted, "Recovery leaves HP zero through native tick 360");
                HuntingRopeValidation.Step(sea, 1f / 60);
                Check(seaTarget.Hp == 5 && seaTarget.IsExhausted && seaTarget.IsReadyForCollection,
                    "The first native recovery at361 retains the already-entered state11 READY flag");
                for (int i = 361; i < 3610; i++) HuntingRopeValidation.Step(sea, 1f / 60);
                Check(seaTarget.Hp == 50 && !seaTarget.IsExhausted && seaTarget.IsReadyForCollection,
                    "Common recovery reaches50 at3610 after the transition phase, so state11 READY persists that tick");
                HuntingRopeValidation.Step(sea, 1f / 60);
                Check(!seaTarget.IsReadyForCollection, "The following state11 transition clears READY at the half-HP threshold");
                Check(seaTarget.Bind(capture), "A new marked-target stimulus re-enters native flee state8 after recovery");
                seaTarget.Pull(capture, 50);
                capture.SelectTool(HuntingCaptureTool.Hand);
                Check(!seaTarget.IsReadyForCollection && !capture.TryCollect(sea), "A second sea HP depletion cannot bypass state10");
                for (int tick = 0; tick < 15; tick++) HuntingRopeValidation.Step(sea, 1f / 60);
                Check(sea.IsNativeReadyTransitionActive && !seaTarget.IsReadyForCollection && !capture.TryCollect(sea),
                    "Sea state10 timer zero still refuses Hand until the next transition");
                HuntingRopeValidation.Step(sea, 1f / 60);
                Check(seaTarget.IsExhausted && seaTarget.IsReadyForCollection && sea.IsSwimming && capture.TryCollect(sea),
                    "Sea collection succeeds only after the actual state11 entry");
                var elephant = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Elephant"); fixtures.Add(elephant);
                var elephantTarget = elephant.GetComponent<HuntingCaptureTarget>();
                capture.SelectTool(HuntingCaptureTool.Rope);
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                Circle(elephant);
                Check(elephantTarget.captureStage == NdsCaptureStage.Rookie && elephantTarget.captureRank == 2 && elephantTarget.IsBound && capture.IsPulling,
                    "One loop still marks the elephant with its species balance");
                Hold(elephant, 50, 292);
                DeliverController(elephant);
                Check(elephantTarget.Hp > 0 && elephantTarget.Hp < elephantTarget.maxHp
                    && elephantTarget.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted,
                    "The basic rope wears out before one sustained pull exhausts the elephant");
                float afterBreak = elephantTarget.Hp;
                FinishRecovery(elephant);
                Circle(elephant); Hold(elephant, 50, 10);
                Check(elephantTarget.IsBound && elephantTarget.Hp < afterBreak, "Rebinding continues from the elephant's remaining HP");
                File.WriteAllText("../Document/Validation/HuntingRope_Validation.txt", "PASS: " + checks.Count + " checks\n" + string.Join("\n", checks));
                Debug.Log("[NDS rope play] PASS " + checks.Count);
            }
            catch (Exception e) { File.WriteAllText("../Document/Validation/HuntingRope_Validation.txt", "FAIL: " + e + "\n" + string.Join("\n", checks)); throw; }
            finally
            {
                if (mouse != null) InputSystem.RemoveDevice(mouse); if (touch != null) InputSystem.RemoveDevice(touch);
                input.CancelPointer(); capture.ReleaseRope(); capture.SelectTool(tool); capture.ropeGrade = grade;
                records.Clear();
                records.AddRange(recordsBefore);
                foreach (var f in fixtures) if (f != null) UnityEngine.Object.DestroyImmediate(f.gameObject);
                foreach (var a in originals) if (a != null) input.area.Register(a);
                camera.transform.position = position; camera.orthographicSize = zoom; clock.hour = hour; clock.timeRunning = run;
                navigation.enabled = nav; Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
