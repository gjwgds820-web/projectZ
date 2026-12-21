using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using ProjectZ.MapAuthoring;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Actual scene/Agent integration; pure selection is independently checked against
    // 360 native ARM executions by Document/Tools/validate_nds_refuge.py.
    public static class NdsRefugeRuntimeValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const float NativeTick = 1f / 60f;
        const double CommonInterval = 361d / 60d;
        static readonly int[] Thresholds = { 0, 200, 400, 800, 1600, 2400, 3200 };
        static readonly MethodInfo StartMethod = typeof(HuntingWildlifeAgent).GetMethod("Start", Private);
        static readonly MethodInfo TickMethod = typeof(HuntingWildlifeAgent).GetMethod("Tick", Private);
        static readonly MethodInfo HideMethod = typeof(HuntingWildlifeAgent).GetMethod("EnterHidden", Private);
        static readonly StringBuilder Report = new StringBuilder();
        static int checks;
        static void Require(bool ok, string message)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("[NDS refuge runtime] " + message);
        }
        static T Read<T>(object owner, string name)
        {
            var field = owner.GetType().GetField(name, Private);
            if (field == null) throw new MissingFieldException(owner.GetType().Name, name);
            return (T)field.GetValue(owner);
        }
        static void Set(object owner, string name, object value)
        {
            var field = owner.GetType().GetField(name, Private);
            if (field == null) throw new MissingFieldException(owner.GetType().Name, name);
            field.SetValue(owner, value);
        }
        static void Step(HuntingWildlifeAgent a, float seconds) => TickMethod.Invoke(a, new object[] { seconds });
        static bool Near(double a, double b, double tolerance = .00001) => Math.Abs(a - b) <= tolerance;

        sealed class Probe : IDisposable
        {
            public GameObject root;
            public HuntingWildlifeAgent agent;
            public HuntingCaptureTarget target;
            public Renderer[] renderers;
            public bool[] rendererFlags;
            public Collider[] colliders;
            public bool[] colliderFlags;
            public void Dispose()
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                root = null;
            }
        }
        static Probe Create(HuntingWildlifeSpawner spawner, HuntingDayNightCycle clock, WildlifeRefuge refuge, int stage, string label)
        {
            var p = new Probe();
            try
            {
                var binding = spawner.catalog.Find("Rabbit");
                Require(binding != null && binding.prefab != null, "Rabbit catalog binding is missing.");
                p.root = new GameObject("NdsRefugeRuntime_" + label) { hideFlags = HideFlags.DontSave };
                p.root.SetActive(false);
                var model = UnityEngine.Object.Instantiate(binding.prefab, p.root.transform);
                model.name = "NdsRefugeProbe_" + label;
                model.transform.position = refuge.point;
                p.agent = model.GetComponent<HuntingWildlifeAgent>() ?? model.AddComponent<HuntingWildlifeAgent>();
                p.agent.area = spawner.area; p.agent.dayNightCycle = clock;
                p.agent.habitat = refuge.kind == WildlifeRefugeKind.DeepSea ? WildlifeHabitat.Sea : WildlifeHabitat.Land;
                p.agent.randomSeed = 237 + stage;
                p.target = model.GetComponent<HuntingCaptureTarget>() ?? model.AddComponent<HuntingCaptureTarget>();
                p.target.captureStage = (NdsCaptureStage)stage; p.target.maxHp = 1000;
                p.agent.animator = model.GetComponentInChildren<Animator>(true);
                Require(p.agent.animator != null && binding.controller != null, "Rabbit animation controller is missing.");
                p.agent.animator.runtimeAnimatorController = binding.controller;
                var invisible = new GameObject("AlreadyInvisibleVisual");
                invisible.transform.SetParent(model.transform, false);
                invisible.AddComponent<MeshRenderer>().forceRenderingOff = true;
                model.AddComponent<BoxCollider>().isTrigger = true;
                var disabled = model.AddComponent<SphereCollider>(); disabled.isTrigger = true; disabled.enabled = false;
                p.root.SetActive(true);
                Set(p.target, "<Hp>k__BackingField", 1000f);
                StartMethod.Invoke(p.agent, null);
                Require(p.agent.isActiveAndEnabled && p.target.Agent == p.agent, "Probe failed scene navigation initialization.");
                Set(p.agent, "currentRefuge", refuge); Set(p.agent, "wait", 100f);
                p.renderers = model.GetComponentsInChildren<Renderer>(true);
                p.rendererFlags = p.renderers.Select(r => r.forceRenderingOff).ToArray();
                p.colliders = model.GetComponentsInChildren<Collider>(true);
                p.colliderFlags = p.colliders.Select(c => c.enabled).ToArray();
                Require(p.rendererFlags.Any(v => v) && p.rendererFlags.Any(v => !v), "Renderer fixture lacks both original states.");
                Require(p.colliderFlags.Any(v => v) && p.colliderFlags.Any(v => !v), "Collider fixture lacks both original states.");
                return p;
            }
            catch { p.Dispose(); throw; }
        }
        static void HiddenVisuals(Probe p, string label)
        {
            Require(p.agent.IsHidden, label + ": failed to hide.");
            Require(p.renderers.All(r => r.forceRenderingOff), label + ": relocated renderer is visible.");
            Require(p.colliders.All(c => !c.enabled), label + ": relocated collider is enabled.");
        }
        static void RestoredVisuals(Probe p, string label)
        {
            Require(p.renderers.Select(r => r.forceRenderingOff).SequenceEqual(p.rendererFlags), label + ": renderer flags not restored.");
            Require(p.colliders.Select(c => c.enabled).SequenceEqual(p.colliderFlags), label + ": collider flags not restored.");
        }
        sealed class Snapshot
        {
            public float hp;
            public double hungerElapsed, recoveryElapsed, fatigueCarry, poisonCarry, commonCarry;
            public int fullness, fatigue, rest, poisonDelay, poisonCounter, poisonDuration;
            public bool exhausted, poisonActive;
            public static Snapshot Capture(Probe p)
            {
                var a = p.agent;
                var poison = Read<NdsWildlifePoison>(a, "poison");
                return new Snapshot {
                    hp = p.target.Hp, exhausted = p.target.IsExhausted,
                    poisonDelay = poison.DelayTicks, poisonCounter = poison.ActiveTicks, poisonDuration = poison.DurationTicks,
                    poisonActive = poison.IsActive, poisonCarry = poison.TickCarry, commonCarry = Read<double>(a,"commonTickCarry"),
                    hungerElapsed = Read<double>(a, "hungerElapsed"), recoveryElapsed = Read<double>(p.target, "recoveryElapsed"),
                    fullness = Read<int>(a, "fullness"), fatigue = a.FatigueTicks, rest = a.RestTicksRemaining,
                    fatigueCarry = Read<double>(Read<NdsWildlifeFatigue>(a, "fatigue"), "tickCarry") };
            }
            public void Unchanged(Probe p, string label)
            {
                var s = Capture(p);
                Require(hp == s.hp && exhausted == s.exhausted, label + ": hidden HP/readiness advanced.");
                Require(poisonDelay == s.poisonDelay && poisonCounter == s.poisonCounter && poisonDuration == s.poisonDuration
                    && poisonActive == s.poisonActive && poisonCarry == s.poisonCarry, label + ": hidden poison cleared or advanced.");
                Require(fullness == s.fullness && hungerElapsed == s.hungerElapsed, label + ": hidden hunger advanced.");
                Require(recoveryElapsed == s.recoveryElapsed && commonCarry == s.commonCarry, label + ": hidden recovery clock advanced.");
                Require(fatigue == s.fatigue && rest == s.rest && fatigueCarry == s.fatigueCarry, label + ": hidden fatigue advanced.");
            }
        }
        static void StageBoundaries(HuntingWildlifeSpawner spawner, HuntingDayNightCycle clock)
        {
            var kinds = new[] { WildlifeRefugeKind.Cave, WildlifeRefugeKind.Forest, WildlifeRefugeKind.DeepSea };
            for (int stage = 0; stage < Thresholds.Length; stage++)
            {
                var kind = kinds[stage % kinds.Length];
                Require(spawner.area.TryGetNearestRefuge(Vector3.zero, kind, out var refuge), "Missing " + kind + " refuge.");
                using (var p = Create(spawner, clock, refuge, stage, "Stage" + stage))
                {
                    Read<NdsWildlifeFatigue>(p.agent, "fatigue").Advance(.5, NdsFatigueActivity.Idle, false, () => 0);
                    var before = Snapshot.Capture(p); var entry = p.agent.SurfacePosition;
                    HideMethod.Invoke(p.agent, null); HiddenVisuals(p, "stage " + stage); before.Unchanged(p, "stage entry");
                    Require(Vector3.Distance(entry, p.agent.LastHideEntryPoint) < .0001f, "Entry position was overwritten with remote relocation.");
                    double delay = Read<double>(p.agent, "hiddenReturnTimeLeft");
                    Require(Near(delay, (Thresholds[stage] + 1d) / 60), "Wrong native return delay for stage " + stage);
                    for (int pause = 0; pause < 3; pause++) Step(p.agent, 0);
                    Require(Read<double>(p.agent, "hiddenReturnTimeLeft") == delay && p.agent.HiddenCheckCount == 0,
                        "Paused ticks advanced stage " + stage);
                    for (int tick = 0; tick < Thresholds[stage]; tick++)
                    {
                        clock.hour = (tick & 1) == 0 ? 23 : 6;
                        Step(p.agent, NativeTick);
                        Require(p.agent.IsHidden && p.agent.HiddenCheckCount == 0, "Stage " + stage + " returned early at tick " + (tick + 1));
                    }
                    before.Unchanged(p, "last hidden tick");
                    var destination = p.agent.SurfacePosition;
                    clock.hour = (stage & 1) == 0 ? 23 : 6; Step(p.agent, NativeTick);
                    Require(!p.agent.IsHidden && p.agent.HiddenCheckCount == 1, "Stage " + stage + " missed native return tick " + (Thresholds[stage] + 1));
                    Require(Vector3.Distance(destination, p.agent.SurfacePosition) < .001f, "Unoccupied selected destination changed on return.");
                    before.Unchanged(p, "return frame"); RestoredVisuals(p, "stage " + stage);
                    Require(Read<float>(p.agent,"wait")==0,"Return introduced a non-native fixed roam delay.");
                    Require(!p.agent.IsSleeping, "World hour imposed sleep on an awake returned animal.");
                    Step(p.agent, NativeTick);
                    Require(Read<double>(p.agent, "hungerElapsed") > before.hungerElapsed, "Hunger clock did not resume after return.");
                    Require(p.agent.FatigueTicks > before.fatigue, "Fatigue did not resume after return.");
                    Report.AppendLine("PASS stage=" + stage + " hiddenThroughTick=" + Thresholds[stage]
                        + " returnTick=" + (Thresholds[stage] + 1) + " kind=" + kind);
                }
            }
        }
        static void CommonFreeze(HuntingWildlifeSpawner spawner, HuntingDayNightCycle clock)
        {
            Require(spawner.area.TryGetNearestRefuge(Vector3.zero, WildlifeRefugeKind.Cave, out var refuge), "Missing cave.");
            foreach (string mode in new[] { "HP0", "ActivePoison", "DelayedPoison" })
            using (var p = Create(spawner, clock, refuge, 3, mode))
            {
                var a = p.agent;
                Read<NdsWildlifeFatigue>(a, "fatigue").Advance(1, NdsFatigueActivity.Idle, false, () => 0);
                Set(a, "fullness", 5); Set(a, "hungerElapsed", CommonInterval - .01d);
                Set(p.target, "recoveryElapsed", CommonInterval - .01d);
                // Fixture setup must also work when gameplay Time.timeScale is zero.
                // Damage input is tested elsewhere; here only hidden common-update gating is exercised.
                Set(p.target, "<Hp>k__BackingField", mode == "HP0" ? 0f : 720f);
                Set(p.target, "<IsExhausted>k__BackingField", mode == "HP0");
                if (mode != "HP0")
                {
                    Set(a, "poison", mode == "DelayedPoison"
                        ? new NdsWildlifePoison(75, 179, 600, false)
                        : new NdsWildlifePoison(0, 179, 600, true));
                }
                Require(!p.target.IsCollected, "Probe was unexpectedly collected.");
                var before = Snapshot.Capture(p);
                HideMethod.Invoke(a, null); HiddenVisuals(p, mode); before.Unchanged(p, mode + " entry");
                for (int tick = 0; tick < 800; tick++) { Step(a, NativeTick); Require(a.IsHidden, mode + " returned before tick 801."); }
                before.Unchanged(p, mode + " hidden interval"); Step(a, 0); before.Unchanged(p, mode + " pause");
                Step(a, NativeTick);
                Require(!a.IsHidden && a.HiddenCheckCount == 1, mode + " failed to return.");
                before.Unchanged(p, mode + " return frame"); RestoredVisuals(p, mode);
                Step(a, .02f);
                Require(Read<int>(a, "fullness") == 4 && Near(Read<double>(a, "hungerElapsed"), 1d/60-.01), mode + ": hunger did not resume exactly once.");
                Require(Near(Read<double>(p.target, "recoveryElapsed"), 1d/60-.01), mode + ": recovery clock did not resume once.");
                if (mode == "HP0")
                {
                    Require(Near(p.target.Hp, 50) && p.target.IsExhausted, "HP0 did not resume native 5% recovery with depletion metadata retained.");
                    Require(a.FatigueTicks == before.fatigue + 1 && !p.target.IsReadyForCollection, "HP0 idle must resume update1 fatigue without manufacturing READY.");
                }
                else if (mode == "ActivePoison")
                {
                    Require(Near(p.target.Hp, 690), "Active poison failed one 3% damage tick or HP recovery incorrectly ran.");
                    var poison = Read<NdsWildlifePoison>(a, "poison");
                    Require(poison.IsActive && poison.DelayTicks == 0 && poison.ActiveTicks == 180 && poison.DurationTicks == 600
                        && Near(poison.TickCarry, 0) && Near(Read<double>(a,"commonTickCarry"), 0) && Near(Read<double>(a,"nativeUpdateCarry"), .02 * 60 - 1), "Active poison native counters/carry resumed incorrectly.");
                    Require(a.FatigueTicks != before.fatigue, "Active-poison animal fatigue did not resume after damage/threat response.");
                }
                else
                {
                    Require(Near(p.target.Hp, 770), "Delayed poison blocked recovery or dealt early damage.");
                    var poison = Read<NdsWildlifePoison>(a, "poison");
                    Require(!poison.IsActive && poison.DelayTicks == 74 && poison.ActiveTicks == 179 && poison.DurationTicks == 600
                        && Near(poison.TickCarry, 0) && Near(Read<double>(a,"commonTickCarry"), 0) && Near(Read<double>(a,"nativeUpdateCarry"), .02 * 60 - 1), "Delayed poison native counters/carry resumed incorrectly.");
                    Require(a.FatigueTicks > before.fatigue, "Delayed-poison awake animal fatigue did not resume.");
                }
                Report.AppendLine("PASS common-update freeze=" + mode + " entry/800 hidden ticks/pause/return frame; correct next-frame resumption.");
            }
        }
        static void CommonOrdering(HuntingWildlifeSpawner spawner, HuntingDayNightCycle clock)
        {
            Require(spawner.area.TryGetNearestRefuge(Vector3.zero, WildlifeRefugeKind.Cave, out var refuge), "Common-order fixture cave missing.");
            foreach (int fps in new[] {30,60,120,144})
            foreach (bool expires in new[] {false,true})
            foreach (int recoveryTick in new[] {1,2})
            foreach (int poisonTick in new[] {1,2})
            using (var p = Create(spawner,clock,refuge,3,"CommonOrder_"+fps+"_"+expires+"_"+recoveryTick+"_"+poisonTick))
            {
                Set(p.target,"<Hp>k__BackingField",720f);
                Set(p.target,"recoveryElapsed",(361d-recoveryTick)/60d); Set(p.agent,"hungerElapsed",(361d-recoveryTick)/60d);Set(p.agent,"fullness",5);
                Set(p.agent,"poison", expires ? new NdsWildlifePoison(0,601-poisonTick,600,true) : new NdsWildlifePoison(poisonTick,0,0,false));
                double remaining=2d/60d;
                while(remaining>1e-9)
                {double part=Math.Min(remaining,1d/fps);Step(p.agent,(float)part);remaining-=part;}
                bool recovers=expires ? recoveryTick>=poisonTick : recoveryTick<poisonTick;
                Require(Near(p.target.Hp,recovers?770:720),"Common ordering FPS="+fps+" expires="+expires+" recoverTick="+recoveryTick+" poisonTick="+poisonTick+" HP="+p.target.Hp);
                Require(Read<int>(p.agent,"fullness")==4&&Near(Read<double>(p.agent,"hungerElapsed"),(2d-recoveryTick)/60d),"Hunger phase changed with frame partition");
                Require(Near(Read<double>(p.target,"recoveryElapsed"),(2d-recoveryTick)/60d),"Recovery counter phase differs by frame partition");
                var poison=Read<NdsWildlifePoison>(p.agent,"poison");
                Require(poison.IsActive!=expires && poison.ActiveTicks==(expires?0:3-poisonTick),"Poison boundary mismatch");
                Require(!p.agent.IsCaptureAttemptActive,"Poison common update invented a capture threat");
                Report.AppendLine("PASS poison/HP361 ordering FPS="+fps+" expires="+expires+" recoveryTick="+recoveryTick+" poisonTick="+poisonTick+" HP="+p.target.Hp);
            }
        }
        static void RevealFrameRemainder(HuntingWildlifeSpawner spawner,HuntingDayNightCycle clock)
        {
            Require(spawner.area.TryGetNearestRefuge(Vector3.zero,WildlifeRefugeKind.Cave,out var refuge),"Remainder fixture cave missing");
            foreach(int fps in new[]{30,60,120,144})
            foreach(double carry in new[]{0d,1d/300d})
            foreach(string mode in new[]{"HP0","Readiness","ActivePoison","DelayedPoison"})
            using(var p=Create(spawner,clock,refuge,0,"RevealRemainder_"+fps+"_"+mode))
            {
                Set(p.target,"<Hp>k__BackingField",mode=="HP0"?0f:mode=="Readiness"?450f:720f);
                Set(p.target,"<IsExhausted>k__BackingField",mode=="HP0"||mode=="Readiness");
                Set(p.target,"recoveryElapsed",360d/60d);Set(p.agent,"hungerElapsed",360d/60d);Set(p.agent,"fullness",5);
                Set(p.agent,"commonTickCarry",carry);
                Set(Read<NdsWildlifeFatigue>(p.agent,"fatigue"),"tickCarry",.2d);
                if(mode=="ActivePoison")Set(p.agent,"poison",new NdsWildlifePoison(0,179,600,true));
                if(mode=="DelayedPoison")Set(p.agent,"poison",new NdsWildlifePoison(1,0,0,false));
                HideMethod.Invoke(p.agent,null);var before=Snapshot.Capture(p);
                for(int i=0;i<3;i++)Step(p.agent,0);
                before.Unchanged(p,"paused reveal remainder");
                double remaining=2d/60d;
                while(remaining>1e-9){double part=Math.Min(remaining,1d/fps);Step(p.agent,(float)part);remaining-=part;}
                Require(!p.agent.IsHidden&&p.agent.HiddenCheckCount==1,"First native tick did not reveal at FPS="+fps);
                float expectedHp=mode=="HP0"?50:mode=="Readiness"?500:mode=="ActivePoison"?690:720;
                Require(Near(p.target.Hp,expectedHp),"Reveal remainder lost/doubled common update mode="+mode+" FPS="+fps+" HP="+p.target.Hp);
                Require(p.target.IsExhausted==(mode=="HP0") && !p.target.IsReadyForCollection,"HP depletion metadata changed or hidden return fabricated READY");
                Require(Read<int>(p.agent,"fullness")==4&&Near(Read<double>(p.agent,"hungerElapsed"),0),"Reveal remainder hunger count");
                Require(Near(Read<double>(p.agent,"commonTickCarry"),carry),"Reveal remainder discarded/doubled pre-hidden fractional carry");
                Require(Near(Read<double>(p.target,"recoveryElapsed"),0),"Reveal remainder recovery counter");
                var poison=Read<NdsWildlifePoison>(p.agent,"poison");
                if(mode=="ActivePoison")Require(poison.ActiveTicks==180,"Reveal remainder poison damage skipped/doubled");
                if(mode=="DelayedPoison")Require(poison.IsActive&&poison.DelayTicks==0&&poison.ActiveTicks==1,"Reveal remainder activation skipped/doubled");
                var after=Snapshot.Capture(p);Step(p.agent,0);after.Unchanged(p,"paused after reveal");
                Report.AppendLine("PASS reveal-first/next-common-tick FPS="+fps+" carry="+carry+" mode="+mode+" HP="+p.target.Hp);
            }
        }
        static Vector2Int Cell(HuntingWildlifeArea area, Vector3 point)
            => HexGrid.Cell(area.map.transform.InverseTransformPoint(point), area.map.hexRadius, area.map.orientation);
        static void Mapping(HuntingWildlifeArea area)
        {
            var flags = Read<bool[]>(area, "refugeCells"); var origin = Read<Vector2Int>(area, "refugeGridOrigin");
            int width = Read<int>(area, "refugeGridWidth"), height = Read<int>(area, "refugeGridHeight");
            var authored = new HashSet<Vector2Int>(area.Refuges.Select(r => Cell(area, r.point)));
            Require(flags.Count(v => v) == authored.Count && authored.Count >= 2, "Authored refuge cells missing or not deduplicated.");
            Require(area.TryGetNearest(area.OriginalMapBounds.max + Vector3.right * 15, WildlifeHabitat.Sea, out var outside)
                && area.IsBeyondOriginalMap(outside), "No exterior sea source for relocation test.");
            var sources = new[] { area.Refuges[0].entrance, outside, area.OriginalMapBounds.max + new Vector3(1000, 0, 1000) };
            var selected = new HashSet<Vector2Int>(); var kinds = new HashSet<WildlifeRefugeKind>(); int vectors = 0;
            foreach (var source in sources)
            foreach (var refuge in area.Refuges)
            foreach (int wrap in new[] { 0, 3 })
            {
                var sourceCell = Cell(area, source) - origin; var start = Cell(area, refuge.point) - origin;
                int rawX = start.x + width * wrap, rawY = start.y + height * wrap;
                bool expected = NdsRefugeSelection.TrySelect(flags, width, height, sourceCell.x, sourceCell.y, rawX, rawY, out int ex, out int ey);
                bool actual = area.TryChooseHiddenRelocation(source, rawX, rawY, out var point, out var habitat);
                Require(actual == expected, "Scene adapter changed selector success/fallback.");
                bool repeated = area.TryChooseHiddenRelocation(source, rawX, rawY, out var repeatPoint, out var repeatHabitat);
                Require(repeated == actual && point == repeatPoint && habitat == repeatHabitat, "Identical raw draws produced unstable relocation.");
                if (actual)
                {
                    var cell = Cell(area, point);
                    Require(cell == new Vector2Int(ex, ey) + origin && authored.Contains(cell), "Selected grid cell mapped to unrelated world position.");
                    Require(area.TrySampleSurface(point, out var sampled, out var sampledHabitat) && sampledHabitat == habitat
                        && Vector3.Distance(sampled, point) < .001f && area.IsPointSafe(point, habitat), "Destination is not a matching safe surface.");
                    selected.Add(cell);
                    foreach (var r in area.Refuges.Where(r => Cell(area, r.point) == cell)) kinds.Add(r.kind);
                }
                else Require(point == source, "Failed selection did not retain source position.");
                vectors++;
            }
            Require(selected.Count >= 2 && kinds.Count >= 2, "Relocation did not reach two distinct refuge regions.");
            Require(selected.SetEquals(authored), "Outside-grid start-on-flag vectors did not cover every authored destination.");
            Report.AppendLine("PASS scene mapping vectors=" + vectors + " distinct cells=" + selected.Count + " kinds=" + string.Join(",", kinds)
                + " sources=inside/exterior sea/outside grid; deterministic and wrapped raw draws.");
        }
        static void ZoneRebuild(HuntingWildlifeArea area)
        {
            Require(area.refugeRoot != null, "Missing refuge root.");
            var original = area.refugeRoot.GetComponentsInChildren<WildlifeRefugeZone>()
                .FirstOrDefault(z => z.isActiveAndEnabled && z.area == area && z.TryResolve(out _));
            Require(original != null, "No valid authored zone for rebuild fixture.");
            var baseline = (bool[])Read<bool[]>(area, "refugeCells").Clone(); int count = area.Refuges.Count;
            var objects = new List<GameObject>();
            try
            {
                WildlifeRefugeZone Add(string label, bool active, bool valid)
                {
                    var go = new GameObject("NdsRefugeRuntime_" + label) { hideFlags = HideFlags.DontSave };
                    objects.Add(go); go.SetActive(false); go.transform.SetParent(area.refugeRoot, false);
                    var z = go.AddComponent<WildlifeRefugeZone>(); z.area = area; z.kind = original.kind; z.interiorRadius = original.interiorRadius;
                    if (valid) { z.entrance = original.entrance; z.hidePoint = original.hidePoint; z.exitPoint = original.exitPoint; }
                    go.SetActive(active); return z;
                }
                var duplicate = Add("Duplicate", true, true); var inactive = Add("Inactive", false, true); var invalid = Add("Invalid", true, false);
                area.Rebuild();
                Require(area.Refuges.Count == count + 1 && area.Refuges.Any(r => r.id == duplicate.name)
                    && !area.Refuges.Any(r => r.id == inactive.name || r.id == invalid.name), "Rebuild included inactive/invalid zone or omitted duplicate.");
                Require(baseline.SequenceEqual(Read<bool[]>(area, "refugeCells")), "Duplicate zone changed boolean selection grid.");
                duplicate.enabled = false; inactive.gameObject.SetActive(true); area.Rebuild();
                Require(area.Refuges.Count == count + 1 && !area.Refuges.Any(r => r.id == duplicate.name)
                    && area.Refuges.Any(r => r.id == inactive.name), "Rebuild retained disabled zone or missed activated zone.");
                Require(baseline.SequenceEqual(Read<bool[]>(area, "refugeCells")), "Activation changed duplicate cell weighting.");
                Report.AppendLine("PASS zone rebuild: duplicates collapse; inactive/disabled/invalid excluded; activated valid included.");
            }
            finally
            {
                foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
                area.Rebuild();
            }
            Require(area.Refuges.Count == count && baseline.SequenceEqual(Read<bool[]>(area, "refugeCells")), "Zone cleanup failed to restore authored mapping.");
        }

        [MenuItem("Tools/Project Z/Wildlife/Validate Native Refuge Runtime (Play Mode)")]
        public static void ValidatePlay()
        {
            checks = 0; Report.Clear();
            Require(EditorApplication.isPlaying, "Enter Play mode with HuntingGround loaded first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            Require(spawner != null && spawner.area != null && clock != null, "Scene spawner/area/clock missing.");
            Require(StartMethod != null && TickMethod != null && HideMethod != null, "Agent test hooks renamed.");
            var area = spawner.area; var liveAgents = area.Animals.ToArray();
            bool paused = EditorApplication.isPaused, running = clock.timeRunning; float hour = clock.hour, timeScale = Time.timeScale;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation/NdsRefuge_Runtime_Validation.txt"));
            Report.AppendLine("UTC " + DateTime.UtcNow.ToString("O"));
            Report.AppendLine("Unity " + Application.unityVersion + " scene=" + area.gameObject.scene.path);
            Report.AppendLine("Scope: production Agent.Tick/EnterHidden and real scene Area mapping; disposable Rabbit fixtures; no live animal state changes.");
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.timeRunning = false; clock.hour = 12;
                foreach (var a in liveAgents) area.Unregister(a);
                StageBoundaries(spawner, clock); CommonFreeze(spawner, clock); CommonOrdering(spawner,clock); RevealFrameRemainder(spawner,clock); Mapping(area); ZoneRebuild(area);
                Report.AppendLine("PASS assertions=" + checks);
                Debug.Log("[NDS Refuge Runtime][PASS] " + checks + " assertions: seven native return boundaries, hidden common-update freeze, real map relocation/rebuild. " + path);
            }
            catch (Exception error) { Report.AppendLine("FAIL after assertions=" + checks + ": " + error); throw; }
            finally
            {
                foreach (var a in liveAgents) if (a != null && a.isActiveAndEnabled) area.Register(a);
                clock.hour = hour; clock.timeRunning = running; Time.timeScale = timeScale; EditorApplication.isPaused = paused;
                Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, Report.ToString(), new UTF8Encoding(false));
            }
        }
    }
}
