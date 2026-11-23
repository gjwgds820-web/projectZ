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
        sealed class NoBrace : System.Random { public override double NextDouble() => 1; }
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
        [MenuItem("ProjectZ/Wildlife/Validate NDS Rope Arithmetic")]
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
            using var loadout = new HuntingLoadoutValidationScope(capture);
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
                input.CancelPointer(); var loop = HuntingRopeValidation.Loop(input, a);
                input.BeginPointer(loop[0]); foreach (var p in loop.Skip(1)) input.MovePointer(p);
                input.EndPointer(loop[loop.Count - 1]);
                input.BeginPointer(Center(a));
            }
            Vector2 PullPoint(HuntingWildlifeAgent a, float nativeDistance)
                => HuntingRopeValidation.PullPoint(input, capture, a, Vector2.right, nativeDistance);
            void Hold(HuntingWildlifeAgent a, float nativeDistance, int ticks)
            {
                input.MovePointer(PullPoint(a, nativeDistance));
                for (int i = 0; i < ticks; i++) capture.TickRope(1f / 60);
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false; clock.hour = 22; navigation.enabled = false;
                records.Clear();
                foreach (var actor in originals) input.area.Unregister(actor);
                var start = input.area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p => input.area.Refuges.Min(r => (r.point - p).sqrMagnitude)).First();
                var a = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Rabbit"); fixtures.Add(a);
                input.area.TryGetNearest(start + Vector3.left * 8, WildlifeHabitat.Land, out var other);
                var b = HuntingRopeValidation.Create(spawner, other, WildlifeHabitat.Land, "Fox"); fixtures.Add(b);
                float sleepingAlertRadius = capture.WorldDistance(80);
                var nearby = input.area.GetSpawnPoints(WildlifeHabitat.Land)
                    .First(p => (p - start).sqrMagnitude >= 1.5f * 1.5f
                        && (p - start).sqrMagnitude < sleepingAlertRadius * sleepingAlertRadius);
                var neighbor = HuntingRopeValidation.Create(spawner, nearby, WildlifeHabitat.Land, "Fox"); fixtures.Add(neighbor);
                camera.orthographicSize = 9; camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                var hud = capture.GetComponent<HuntingCaptureHUD>();
                var render = typeof(HuntingCaptureHUD).GetMethod("LateUpdate", Private);
                render.Invoke(hud, null);
                Canvas.ForceUpdateCanvases();
                var toolbar = (RectTransform)GameObject.Find("Tools").GetComponentInChildren<UnityEngine.UI.Button>().transform;
                var toolbarPoint = RectTransformUtility.WorldToScreenPoint(null, toolbar.TransformPoint(toolbar.rect.center));
                capture.SelectTool(HuntingCaptureTool.Rope); capture.ropeGrade = NdsRopeGrade.DigiAlpha;
                var target = a.GetComponent<HuntingCaptureTarget>();
                Check(a.IsSleeping && b.IsSleeping && neighbor.IsSleeping, "Night fixtures sleep before capture");
                var loop = HuntingRopeValidation.Loop(input, a);
                input.BeginPointer(loop[0]); foreach (var p in loop.Take(20)) input.MovePointer(p); input.EndPointer(loop[19]);
                Check(!target.IsBound && !neighbor.IsCaptureAttemptActive, "Half-circle neither binds nor disturbs nearby animals");
                input.BeginPointer(toolbarPoint);
                Check(input.IsOverUI(toolbarPoint) && !input.IsPointerCaptured, "A new gesture over the toolbar is blocked");

                touch = InputSystem.AddDevice<Touchscreen>();
                void Touch(int id, Vector2 p, UnityEngine.InputSystem.TouchPhase phase)
                {
                    InputSystem.QueueStateEvent(touch, new TouchState { touchId = id, position = p, phase = phase });
                    InputSystem.Update(); typeof(HuntingCaptureInput).GetMethod("Update", Private).Invoke(input, null);
                }
                Touch(1, loop[0], UnityEngine.InputSystem.TouchPhase.Began);
                foreach (var p in loop.Skip(1)) Touch(1, p, UnityEngine.InputSystem.TouchPhase.Moved);
                Check(!target.IsBound && !capture.IsPulling, "Drawing a full circle while held does not start capture or damage");
                Touch(1, loop[loop.Count - 1], UnityEngine.InputSystem.TouchPhase.Ended);
                Check(target.IsBound && !capture.IsPulling && !input.IsPointerCaptured, "Circle release marks the target and ends the first gesture");
                Check(neighbor.IsSeekingRefuge && !neighbor.IsSleeping && !neighbor.GetComponent<HuntingCaptureTarget>().IsBound
                    && b.IsSleeping, "Nearby unbound animal wakes and flees; the distant sleeper stays asleep");
                var neighborStart = neighbor.SurfacePosition;
                for (int i = 0; i < 10; i++) HuntingRopeValidation.Step(neighbor, .05f);
                Check(neighbor.SurfacePosition != neighborStart, "Nearby animal follows its escape route");
                input.area.Unregister(neighbor);
                for (int i = 0; i < 3600; i++) capture.TickRope(1f / 60);
                Check(target.IsBound && target.Hp == target.maxHp && capture.RopeState == null, "Marked target has no separate 60-second waiting deadline or idle damage");
                Touch(1, Center(a), UnityEngine.InputSystem.TouchPhase.Began);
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
                camera.transform.position = cameraBeforeToolbar;
                Check(target.IsBound && !capture.IsPulling && capture.RopeState == null, "Pointer release ends pulling and preserves the enclosure marker");
                render.Invoke(hud, null);
                Check(points.Count == 49 && !label.text.StartsWith("PULL") && !label.text.StartsWith("당기기"),
                    "Releasing the grip restores the waiting marker and clears the pull cue");
                input.BeginPointer(Center(a));
                Check(capture.IsPulling && capture.RopeState == target.AttachedRope, "Regrabbing the same marked animal retains its rope");

                target.Configure(new WildlifeTable.Animal { MaxHp = 100, Strength = 1, CaptureResistance = 1, FleeMultiplier = 2, CaptureStage = NdsCaptureStage.Champion });
                input.EndPointer(Center(a)); input.BeginPointer(Center(a));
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
                var displacement = Vector3.ProjectOnPlane(a.SurfacePosition - root, Vector3.up);
                Check(target.IsBeingDragged && Vector3.Distance(displacement, expectedMovement) < .005f,
                    $"Strong pull moves the actual root by one tick of world distance ({displacement:F4}, expected {expectedMovement:F4})");
                var dragged = a.transform.position;
                HuntingRopeValidation.Step(a, 1f / 60);
                Check(a.transform.position == dragged, "Flee movement does not fight an active strong pull");
                typeof(HuntingCaptureTarget).GetField("braceTicks", Private).SetValue(target, 20);
                capture.TickRope(1f / 60);
                Check(!target.IsBeingDragged && a.transform.position == dragged, "Bracing suppresses the native pull movement command");
                input.EndPointer(capture.PointerPosition); input.BeginPointer(Center(a));
                Hold(a, 20, 1);
                for (int n = 0; n < 10; n++) HuntingRopeValidation.Step(a, .05f);
                Check(a.transform.position != dragged && a.IsSeekingRefuge, "Slack or release resumes a valid escape route after displacement");
                var collisionStart = a.transform.position;
                target.SetRopeDragging(true);
                bool movedOffMap = a.ApplyRopePull(collisionStart + Vector3.right * 10000, 1f / 60);
                Check(!movedOffMap && a.transform.position == collisionStart, "Pull cannot teleport through invalid terrain");
                target.EndRopePull();

                typeof(HuntingCaptureTarget).GetField("resistanceRandom",Private).SetValue(target,new NoBrace());
                var table = WildlifeTable.Parse(spawner.tableJson.text);
                var foxProfile = table.Animals["animal_fox"];
                capture.ReleaseRope(); target.Configure(foxProfile); Circle(a);
                var rate = NdsRopeRules.DamageRate(capture.ropeGrade, foxProfile.CaptureStage, foxProfile.CaptureRank, Mathf.RoundToInt(foxProfile.MaxHp));
                var native = new NdsRopeState(capture.ropeGrade, Mathf.RoundToInt(rate / foxProfile.CaptureResistance));
                float expectedHp = foxProfile.MaxHp;
                for (int i = 0; i < 60; i++) expectedHp -= native.Step(60 * 4096, 0, foxProfile.RopeResistanceType, false);
                Hold(a, 60, 60);
                Check(target.IsBound && target.Hp == expectedHp && capture.RopeState.remaining == native.remaining
                    && capture.IsApplyingPull, "Stationary held tension uses the native damage and durability formula scaled by table resistance");
                float worn = capture.RopeState.remaining; Hold(a, 20, 600);
                Check(capture.RopeState.remaining > worn && capture.RopeState.remaining == 360, "Moving closer restores durability while held");
                capture.ReleaseRope();
                target.Configure(new WildlifeTable.Animal { MaxHp = 100, Strength = 1, CaptureResistance = 1, FleeMultiplier = 2, CaptureStage = NdsCaptureStage.Champion });
                Circle(a); Hold(a, 50, 291);
                Check(target.IsBound && target.Hp == target.maxHp && capture.RopeState.damageRate == 0,
                    "An incompatible wire wears without damaging the target");
                Hold(a, 50, 1);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted, "Sustained normal pull breaks on the native 292nd tick");
                Circle(a);
                capture.RopeState.damageRate = 4096;
                float hpBeforeOverstretch = target.Hp;
                Hold(a, 161, 1);
                Check(!target.IsBound && target.LastReleaseReason == HuntingRopeReleaseReason.Overstretched
                    && target.Hp == hpBeforeOverstretch - 2,
                    "Exceeding the maximum world distance applies the last strong damage tick and snaps immediately");
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    capture.ReleaseRope(); Circle(a); Hold(a, 50, 0);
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
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = p, buttons = (ushort)(down ? 1 : 0) });
                    InputSystem.Update(); typeof(HuntingCaptureInput).GetMethod("Update", Private).Invoke(input, null);
                }
                loop = HuntingRopeValidation.Loop(input, a);
                Mouse(loop[0], false); Mouse(loop[0], true); foreach (var p in loop.Skip(1)) Mouse(p, true);
                Check(!target.IsBound && !capture.IsPulling, "Real mouse keeps circle drawing separate from pulling");
                Mouse(loop[loop.Count - 1], false);
                Check(target.IsBound && !capture.IsPulling, "Real mouse circle release leaves the animal roped");
                Mouse(Center(a), true);
                Check(capture.IsPulling, "Real mouse retouch starts pulling");
                Mouse(PullPoint(a, 60), true);
                for (int i = 0; i < 290 && !target.IsExhausted; i++) capture.TickRope(1f / 60);
                Check(target.IsExhausted && target.IsBound, "An actual mouse-held taut wire reduces rabbit HP to zero");
                HuntingRopeValidation.Step(a, .05f); a.animator.Update(.4f);
                Check(!a.IsMoving && a.animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Sleep"), "Exhausted animal rests");
                for (int i = 0; i < 361; i++) HuntingRopeValidation.Step(a, 1f / 60);
                Check(target.Hp > 0 && target.IsExhausted, "A partly recovered animal remains ready to collect, even while marked");
                Mouse(capture.PointerPosition, false); capture.SelectTool(HuntingCaptureTool.Hand);
                var occupiedSpace = new HuntingRopeCapture.CaptureRecord
                {
                    capacityCost = capture.CaptureCapacity - target.CaptureCapacityCost + 1
                };
                records.Add(occupiedSpace);
                Mouse(Center(a), true); Mouse(Center(a), false);
                Check(!target.IsCollected && target.IsExhausted && input.area.Animals.Contains(a) && records.Count == 1
                    && capture.LastCollectionResult == HuntingCollectionResult.CapacityFull,
                    "Insufficient card space leaves the animal and prior captures intact");
                occupiedSpace.capacityCost--;
                Mouse(Center(a), true); Mouse(Center(a), false);
                Check(target.IsCollected && records.Count == 2 && !input.area.Animals.Contains(a)
                    && capture.RemainingCaptureCapacity == 0 && capture.LastCollectionResult == HuntingCollectionResult.Collected,
                    "A hand click exactly filling the card collects and unregisters the animal");
                records.Remove(occupiedSpace);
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
                Check(seaTarget.Hp == 5 && seaTarget.IsExhausted, "The first native recovery at 361 ticks leaves the animal ready");
                for (int i = 361; i < 3610; i++) HuntingRopeValidation.Step(sea, 1f / 60);
                Check(seaTarget.Hp == 50 && !seaTarget.IsExhausted, "The 50 HP threshold ends readiness at native tick 3610");
                seaTarget.Pull(capture, 50);
                HuntingRopeValidation.Step(sea, .05f);
                capture.SelectTool(HuntingCaptureTool.Hand);
                Check(seaTarget.IsExhausted && sea.IsSwimming && capture.TryCollect(sea), "Sea exhaustion and collection remain functional");
                var elephant = HuntingRopeValidation.Create(spawner, start, WildlifeHabitat.Land, "Elephant"); fixtures.Add(elephant);
                var elephantTarget = elephant.GetComponent<HuntingCaptureTarget>();
                capture.SelectTool(HuntingCaptureTool.Rope);
                camera.transform.position = start + Vector3.up * .7f - camera.transform.forward * 30;
                Circle(elephant);
                Check(elephantTarget.captureStage == NdsCaptureStage.Rookie && elephantTarget.captureRank == 2 && elephantTarget.IsBound && capture.IsPulling,
                    "One loop still marks the elephant with its species balance");
                Hold(elephant, 50, 292);
                Check(elephantTarget.Hp > 0 && elephantTarget.Hp < elephantTarget.maxHp
                    && elephantTarget.LastReleaseReason == HuntingRopeReleaseReason.DurabilityDepleted,
                    "The basic rope wears out before one sustained pull exhausts the elephant");
                float afterBreak = elephantTarget.Hp;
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
