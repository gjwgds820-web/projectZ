using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Actual placement -> shared native actor/field runner. GunKit.Fire executes its
    // real aim/ammo/event payload API at explicitly injected input phases. Raw-pointer
    // post-loadout gun-controller scheduling is verified by the coordinator fixture.
    // A temporary wire hold fixes only the pre-impact coordinate; impact releases it.
    public static class HuntingBombReactionValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static object Call(object o, string name, params object[] a) => o.GetType().GetMethods(Private)
            .Single(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(o, a);
        static T Get<T>(object o, string name) => (T)o.GetType().GetField(name, Private).GetValue(o);
        static void Set(object o, string name, object v) => o.GetType().GetField(name, Private).SetValue(o,v);
        static NdsBombReaction Reaction(HuntingWildlifeAgent actor) => Get<NdsBombReaction>(actor,"bombReaction");
        static Vector2 Aim(HuntingCaptureInput input)
        {
            var r=input.targetCamera.pixelRect;
            for(int y=2;y<19;y++) for(int x=2;x<19;x++)
            { var p=new Vector2(r.xMin+r.width*x/20f,r.yMin+r.height*y/20f); if(!input.IsOverUI(p)) return p; }
            throw new InvalidOperationException("No unobstructed aim point.");
        }
        [MenuItem("Tools/Project Z/Hunting/Validate Bomb Reaction Dispatch (Play Mode)")]
        public static void ValidatePlay()
        {
            if(!EditorApplication.isPlaying) throw new InvalidOperationException("Play mode required.");
            var input=UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var spawner=UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var clock=UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if(input==null || spawner==null || clock==null) throw new InvalidOperationException("Hunting scene required.");
            var capture=input.GetComponent<HuntingRopeCapture>();
            using var scope=new HuntingLoadoutValidationScope(capture,true);
            var area=input.area; var originals=area.Animals.ToArray(); var oldGear=capture.FieldGear;
            var gearProperty=typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.FieldGear));
            bool paused=EditorApplication.isPaused,running=clock.timeRunning;
            float scale=Time.timeScale,hour=clock.hour,padding=input.pickPaddingPixels;
            double carry=Get<double>(area,"simulationTickCarry");
            var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation"));
            var report=Path.Combine(folder,"HuntingBombReaction_Unity_Validation.json");
            var oracle=JObject.Parse(File.ReadAllText(Path.Combine(folder,"NdsBombReaction_2026-11-26.json")));
            int checks=0; string context="setup"; var summaries=new List<object>();
            HuntingWildlifeAgent actor=null; HuntingFieldGear gear=null; GameObject fixture=null;
            void Check(bool ok,string label) { if(!ok) throw new InvalidOperationException(context+": "+label); checks++; }
            void Tick(float dt) => Call(area,"TickNativeSimulation",dt);
            void DisposeCase()
            {
                if(gear!=null) gear.ClearPlacedItems();
                if(actor!=null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                if(fixture!=null) UnityEngine.Object.DestroyImmediate(fixture);
                actor=null; gear=null; fixture=null;
            }
            try
            {
                EditorApplication.isPaused=true; Time.timeScale=1; clock.timeRunning=false; clock.hour=12;
                input.CancelPointer(); capture.ReleaseRope();
                foreach(var original in originals) area.Unregister(original);
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Bait,(int)HuntingFieldItemKind.BlastTrap),
                    "Explicit native family7 loadout drives the post-actor bomb controller.");
                input.pickPaddingPixels=100000; Canvas.ForceUpdateCanvases(); var aim=Aim(input);
                var point=area.GetSpawnPoints(WildlifeHabitat.Land).First(p=>area.IsPointSafe(p,WildlifeHabitat.Land));
                foreach(int cls in new[]{1,2,3}) foreach(int fps in new[]{30,60,120,144})
                {
                    context="class="+cls+" fps="+fps; Set(area,"simulationTickCarry",0d);
                    fixture=new GameObject("BombReactionFixture") { hideFlags=HideFlags.HideAndDontSave };
                    gear=fixture.AddComponent<HuntingFieldGear>(); gear.Initialize(area,input.curvedWorld,clock); gearProperty.SetValue(capture,gear);
                    actor=HuntingRopeValidation.Create(spawner,point,WildlifeHabitat.Land,"Rabbit");
                    var target=actor.GetComponent<HuntingCaptureTarget>();
                    target.Configure(new WildlifeTable.Animal { Id="BombReactionFixture",Name="Bomb reaction",MaxHp=1000,
                        Strength=1,CaptureResistance=1,FleeMultiplier=2,CaptureStage=NdsCaptureStage.InTraining,CaptureRank=1,
                        BombResistanceClass=cls,GunResistanceClass=1,SleepResistanceClass=1,StunResistanceClass=1 });
                    Check(actor.ApplyFieldHold(1000),"Pre-impact coordinate hold applies.");
                    gear.SetStock(HuntingFieldItemKind.BlastTrap,10);
                    Check(gear.TryPlace(HuntingFieldItemKind.BlastTrap,point,point,out var placement)
                        && placement==HuntingFieldPlacementResult.Placed,"Actual bomb placement succeeds.");
                    var sourceItem=((IList)Get<object>(gear,"items"))[0];
                    var expected=oracle["scenarios"].First(s=>(int)s["x"]==0 && (int)s["y"]==0
                        && (int)s["resistanceClass"]==cls && !(bool)s["mapBlocked"]);
                    // Drive all controller warmup/impact ticks through the real area runner.
                    // The one-native-update prelude makes actor receipt255 an exact
                    // render boundary at30FPS as well as60/120/144. Controller
                    // emission254 remains pending until the following actor phase.
                    Tick(1f/60);
                    int frames=(int)Math.Ceiling(254d*fps/60);
                    for(int f=0;f<frames;f++) Tick(1f/fps);
                    int native=1+(int)Math.Floor(frames*60d/fps+1e-7);
                    Check(native==255,"Warmup ends on actor receipt255, after controller emission254.");
                    Check(actor.IsNativeBombReacting && !actor.IsFieldHeld && !actor.IsFieldSleeping,
                        "Actual event53 enters free state15 and cancels the sole fixture hold.");
                    Check(Reaction(actor).Phase==0 && Reaction(actor).HeightQ12==0,"Entry update does not also step phase0.");
                    // Align following renders to a native boundary, independently of input update rate.
                    Set(area,"simulationTickCarry",0d);
                    var kit=new HuntingGunKit(100); kit.Select(HuntingGunId.StunAlpha);
                    double now=Time.timeAsDouble+10; var visited=new HashSet<int>();
                    int release=(int)expected["releaseTick"];
                    for(int tick=0;tick<release;tick++)
                    {
                        context="class="+cls+" fps="+fps+" reactionTick="+tick;
                        var actual=Reaction(actor); var row=expected["trace"][tick];
                        Check(actual.Active && actual.Phase==(int)row["phase"] && actual.Counter==(int)row["counter"]
                            && actual.HeightQ12==(int)row["height"] && actual.VelocityZ==(int)row["vz"],
                            "Actual actor phase/counter/vertical Q12 matches independent original ARM trace.");
                        bool attempt=visited.Add(actual.Phase);
                        if(attempt)
                        {
                            Call(actor,"SetNativeRandom",new NdsHuntingRandom(31));
                            var shot=kit.Fire(input,aim,now); now+=2;
                            Check(shot.Fired && shot.Target==target,"Real Fire spends a cartridge and targets the reacting actor.");
                            Check(Get<int>(actor,"pendingNativeActorEventCode")==46,"Real Fire queues46 before actor dispatch.");
                        }
                        Tick(1f/60);
                        if(attempt)
                        {
                            Check(!actor.IsShotStopped && !actor.IsFieldStunned && !Get<bool>(actor,"pendingNativeStunRoll"),
                                "State15 rejects46 without replacing native state or pending outcome.");
                            var rng=new NdsHuntingRandom(31);
                            Check((int)Call(actor,"RollNativeRaw",178)==rng.NextRaw(178)
                                && (int)Call(actor,"RollNativeRaw",179)==rng.NextRaw(179),"Rejected46 consumes no native RNG.");
                        }
                    }
                    Check(visited.Contains(0)&&visited.Contains(1)&&visited.Contains(4)
                        && visited.Contains(cls==1?2:cls==2?3:4),"Every reachable phase was hit through real Fire.");
                    Check(!actor.IsNativeBombReacting && !actor.IsShotStopped,"Phase4 completion consumes and rejects its46.");
                    Check(kit.Fire(input,aim,now).Fired,"Next-tick real trigger fires."); Tick(1f/60);
                    Check(actor.IsShotStopped,"Next native tick accepts46 after reaction ends.");
                    // Reuse the actual placed-item payload in the same real FieldGear emitter;
                    // only event timing is injected in this priority/re-entry subfixture.
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition); Tick(1f/60);
                    Check(actor.IsNativeBombReacting && !actor.IsShotStopped,"Field53 cancels gun stop and re-enters reaction.");
                    Tick(1f/60);
                    int height=Reaction(actor).HeightQ12,revision=Get<int>(actor,"bombReactionRevision");
                    Check(height>0,"The actor is airborne before repeated53.");
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition); Tick(1f/60);
                    Check(Reaction(actor).Phase==0 && Reaction(actor).HeightQ12==height
                        && Reaction(actor).VelocityZ==4096 && Get<int>(actor,"bombReactionRevision")==revision+1,
                        "Accepted53 preserves airborne height and replaces entry velocity without double stepping.");
                    float hp=target.Hp; revision=Get<int>(actor,"bombReactionRevision");
                    Check(kit.Fire(input,aim,now+2).Fired,"Priority collision includes actual Fire46.");
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition);
                    Call(gear,"ApplyBombEvent",sourceItem,58,actor.SurfacePosition+Vector3.right*10000);
                    Check(Get<int>(actor,"pendingNativeActorEventCode")==58,"Highest58 replaces53/46 before range/state checks.");
                    Tick(1f/60);
                    Check(Get<int>(actor,"bombReactionRevision")==revision && target.Hp==hp && !actor.IsShotStopped,
                        "Out-of-range58 still masks53/46 and state15 ignores it without damage/restart.");
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition+Vector3.right*10000);
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition); Tick(1f/60);
                    Check(Get<int>(actor,"bombReactionRevision")==revision && target.Hp==hp,
                        "Equal53 retains first out-of-range payload; later in-range cannot replace it.");
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition);
                    Call(gear,"ApplyBombEvent",sourceItem,53,actor.SurfacePosition+Vector3.right*10000); Tick(1f/60);
                    Check(Get<int>(actor,"bombReactionRevision")==revision+1 && Reaction(actor).Phase==0,
                        "Equal53 retains first in-range payload and enters exactly once.");
                    summaries.Add(new { cls,fps,damageEmissionTick=254,damageReceiptTick=255,release,visited=visited.OrderBy(p=>p).ToArray() });
                    DisposeCase();
                }
                File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new { passed=true,checks,summaries,
                    scope="Actual single bomb placement/controller53 emission254, actor receipt255 and Area60Hz actor-before-controller runner with temporary pre-impact hold removed on impact; no forced sleep. Original Q12 phase trace and real GunKit.Fire payload API at explicitly injected input phases (global raw-pointer scheduling is separate) in every reachable phase, including phase4 expiry vs next tick. Four render rates with an explicit one-native-tick prelude drive actor entry255. Original96-scenario pure helper audit separately covers planar/collision kinematics. Repeated53 airborne reentry and priority58/53/46 use the actual FieldGear emitter with injected event timing and the real actor runner. HP0 readiness and deferred bomb status are covered by separate fixtures." },Newtonsoft.Json.Formatting.Indented));
                Debug.Log("[Hunting][BombReaction] PASS "+checks+" actual actor/input checks.");
            }
            catch(Exception error)
            {
                File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new { passed=false,checks,context,summaries,error=error.ToString() },Newtonsoft.Json.Formatting.Indented)); throw;
            }
            finally
            {
                DisposeCase(); gearProperty.SetValue(capture,oldGear); area.RegisterFieldGear(oldGear);
                Set(area,"simulationTickCarry",carry); foreach(var original in originals) if(original!=null) area.Register(original);
                input.pickPaddingPixels=padding; clock.hour=hour; clock.timeRunning=running; Time.timeScale=scale; EditorApplication.isPaused=paused;
            }
        }
    }
}
