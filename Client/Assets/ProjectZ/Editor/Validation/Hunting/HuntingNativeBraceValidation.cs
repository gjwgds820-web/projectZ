using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingNativeBraceValidation
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [Serializable] public sealed class Draw { public int limit,value; }
        [Serializable] public sealed class Frame { public int distance,counter; public bool before,after,resisting,half; public Draw[] draws; }
        [Serializable] public sealed class Sequence { public int seed; public Frame[] frames; }
        [Serializable] public sealed class Oracle { public string romSha256,scope; public Sequence[] sequences; public Sequence coupled; }
        static int checks;
        static void Check(bool value,string label) { checks++;if(!value)throw new InvalidOperationException("[Native brace] "+label); }
        static object Get(object value,string field)=>value.GetType().GetField(field,Private).GetValue(value);
        static void Set(object value,string field,object contents)=>value.GetType().GetField(field,Private).SetValue(value,contents);
        static void Seed(HuntingWildlifeAgent actor,int seed)=>Set(actor,"nativeRandom",new NdsHuntingRandom(seed));
        static void AssertFrame(HuntingCaptureTarget target,Frame frame,string label)
        {
            Check((int)Get(target,"braceTicks")==frame.counter,label+" native brace counter");
            Check(target.IsBracingAgainstRope==frame.after,label+" native brace flag");
            Check(target.RopeFleeSpeedMultiplier==(frame.half ? .5f : 1f),label+" native event19 speed flag");
        }
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Brace RNG and Wear (Play Mode)")]
        public static void ValidatePlay()
        {
            checks=0;Check(EditorApplication.isPlaying,"Play mode required");
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation"));
            var oracle=JsonUtility.FromJson<Oracle>(File.ReadAllText(Path.Combine(folder,"NdsBrace_NativeOracle_2026-11-26.json")));
            Check(oracle.romSha256=="2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234","Unexpected native oracle");
            var input=UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();var capture=input.GetComponent<HuntingRopeCapture>();
            var spawner=UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();var area=input.area;
            var camera=input.targetCamera;var nav=camera.GetComponent<HuntingCameraController>();var clock=UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            using var loadout=new HuntingLoadoutValidationScope(capture);
            var originalAnimals=area.Animals.ToArray();var oldPosition=camera.transform.position;float oldSize=camera.orthographicSize,timeScale=Time.timeScale,hour=clock.hour;
            bool paused=EditorApplication.isPaused,navigation=nav.enabled,running=clock.timeRunning;
            var oldTool=capture.tool;var oldGrade=capture.ropeGrade;HuntingWildlifeAgent actor=null;
            var report=new List<string>{"UTC "+DateTime.UtcNow.ToString("O"),"Scope: original seeded RNG/brace handler vectors; actual Target/rope input/movement. Coupled component trace explicitly emits controller output then advances its next actor receipt; full global phase is tested separately. No brace timer injection."};
            void DisposeActor()
            {input.CancelPointer();capture.ReleaseRope();if(actor!=null){actor.GetComponent<HuntingCaptureTarget>().Release();UnityEngine.Object.DestroyImmediate(actor.gameObject);actor=null;}}
            HuntingCaptureTarget Create(Vector3 at,int seed)
            {
                actor=HuntingRopeValidation.Create(spawner,at,WildlifeHabitat.Land,"Rabbit");actor.moveSpeed=0;
                var target=actor.GetComponent<HuntingCaptureTarget>();Seed(actor,seed);return target;
            }
            try
            {
                EditorApplication.isPaused=true;Time.timeScale=1;nav.enabled=false;clock.timeRunning=false;clock.hour=12;
                input.CancelPointer();capture.ReleaseRope();capture.SelectTool(HuntingCaptureTool.Rope);capture.ropeGrade=NdsRopeGrade.DigiGamma;
                foreach(var animal in originalAnimals)area.Unregister(animal);
                var start=area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p=>area.Refuges.Min(r=>(r.point-p).sqrMagnitude)).First();
                camera.orthographicSize=9;camera.transform.position=start+Vector3.up*.7f-camera.transform.forward*30;
                foreach(var sequence in oracle.sequences)
                {
                    var target=Create(start,sequence.seed);Check(target.Bind(capture),"Real mark binding for seed "+sequence.seed);Seed(actor,sequence.seed);
                    for(int tick=0;tick<sequence.frames.Length;tick++)
                    {
                        var frame=sequence.frames[tick];Check(target.IsBracingAgainstRope==frame.before,"Pre-update brace seed="+sequence.seed+" tick="+tick);
                        target.TickRopeResistance(frame.resisting);AssertFrame(target,frame,"seed="+sequence.seed+" tick="+(tick+1));
                    }
                    report.Add("PASS seed="+sequence.seed+" original brace frames="+sequence.frames.Length);DisposeActor();
                }
                var coupled=oracle.coupled;var bound=Create(start,coupled.seed);
                HuntingRopeValidation.Draw(input,HuntingRopeValidation.Loop(input,actor));
                Check(bound.IsBound,"Circle should create actual rope mark");
                Check(input.TryScreenBounds(actor,out var bounds,out _),"Visible grip fixture");input.BeginPointer(bounds.center);
                HuntingRopeValidation.SettleQueuedGrip(input);
                Check(capture.IsPulling,"Retouch controller phases must start actual grip");Seed(actor,coupled.seed);
                var directions=new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down};
                var direction=directions.First(d=>area.IsSegmentSafe(actor.SurfacePosition,actor.SurfacePosition+HuntingRopeValidation.WorldDirection(camera,d)*.7f));
                var reference=new NdsRopeState(capture.ropeGrade,capture.RopeState.damageRate);
                int blockedForcedTicks=0,resumedTicks=0,extraWearTicks=0;
                for(int tick=0;tick<coupled.frames.Length;tick++)
                {
                    var frame=coupled.frames[tick];var before=actor.SurfacePosition;
                    input.MovePointer(HuntingRopeValidation.PullPoint(input,capture,actor,direction,frame.distance));
                    Check(bound.IsBracingAgainstRope==frame.before,"Actual-grip pre-update flag tick="+tick);
                    var withoutExtra=new NdsRopeState(capture.ropeGrade,reference.damageRate){maximum=reference.maximum,capacity=reference.capacity,remaining=reference.remaining,damageCarry=reference.damageCarry,phase=reference.phase};
                    reference.Step(frame.distance*4096,0,bound.ropeResistanceType,frame.before);
                    withoutExtra.Step(frame.distance*4096,0,bound.ropeResistanceType,false);
                    capture.TickRope(1f/60f);
                    HuntingRopeValidation.Step(actor,1f/60f);
                    Check(bound.IsBound&&capture.IsPulling,"Real rope ended before brace boundary tick="+tick);
                    AssertFrame(bound,frame,"actual grip tick="+(tick+1));
                    Check(capture.RopeState.remaining==reference.remaining&&capture.RopeState.capacity==reference.capacity,"Actual native wear/capacity tick="+tick);
                    bool expectedDrag=frame.distance>=80&&!frame.before;
                    Check(bound.IsBeingDragged==expectedDrag,"Forced movement flag must use brace state before handler tick="+tick);
                    if(frame.distance>=80&&frame.before)
                    {
                        Check(withoutExtra.remaining-reference.remaining==1,"Brace did not add exactly one durability unit");extraWearTicks++;
                        Check((actor.SurfacePosition-before).sqrMagnitude<1e-8f,"Braced strong pull forcibly moved the animal");blockedForcedTicks++;
                    }
                    else if(expectedDrag)
                    {
                        Check(Mathf.Abs(Vector3.Distance(actor.SurfacePosition,before)-capture.WorldDistance(3))<.001f,"First unbraced strong tick must move3 native pixels");resumedTicks++;
                    }
                }
                Check(blockedForcedTicks>0&&extraWearTicks==blockedForcedTicks&&resumedTicks==1,"Coupled fixture missed brace/wear/release boundaries");
                report.Add("PASS coupled seed="+coupled.seed+" frames="+coupled.frames.Length+" brace blocked="+blockedForcedTicks+" extra wear="+extraWearTicks+" resumed3px="+resumedTicks);
                DisposeActor();
                // Actual Agent displacement with event19 from real native RNG, not a forced brace timer.
                bound=Create(start,5);actor.moveSpeed=2;Check(bound.Bind(capture),"Flee fixture mark");Seed(actor,5);
                for(int i=0;i<16;i++)bound.TickRopeResistance(true);
                Check(bound.IsBracingAgainstRope&&bound.RopeFleeSpeedMultiplier==.5f,"Native seed5 brace setup");
                var route=(List<Vector3>)Get(actor,"route");route.Clear();
                var end=area.GetSpawnPoints(WildlifeHabitat.Land).First(p=>
                    HuntingWildlifeArea.HorizontalDistanceSquared(p,actor.SurfacePosition)>9 &&
                    area.TryCreateRouteTo(actor.SurfacePosition,p,route,actor));
                Check(route.Count>0,"Flee fixture safe route");
                Set(actor,"seekingRefuge",false);Set(actor,"waypoint",0);Set(actor,"wait",0f);Set(actor,"refugeRetry",1000f);Set(actor,"tripSpeed",4f);Set(actor,"currentSpeed",4f);
                var tickMethod=typeof(HuntingWildlifeAgent).GetMethod("Tick",Private);
                typeof(HuntingWildlifeAgent).GetMethod("QueueNativeRopeReaction",Private).Invoke(actor,new object[]{19});
                float travelled=actor.DistanceTravelled;tickMethod.Invoke(actor,new object[]{1f/60f});float halfStep=actor.DistanceTravelled-travelled;
                typeof(HuntingWildlifeAgent).GetMethod("QueueNativeRopeReaction",Private).Invoke(actor,new object[]{37});
                travelled=actor.DistanceTravelled;tickMethod.Invoke(actor,new object[]{1f/60f});float fullStep=actor.DistanceTravelled-travelled;
                Check(halfStep>.001f&&Mathf.Abs(fullStep-halfStep*2)<.0001f,"Event19 did not halve actual flee displacement");
                report.Add("PASS real flee movement half="+halfStep+" full="+fullStep);
                report.Add("PASS assertions="+checks);Debug.Log("[Native Brace][PASS] "+checks+" checks; seeded native trace, actual strong-pull extra wear/stop/resume and half flee.");
            }
            catch(Exception error){report.Add("FAIL after "+checks+": "+error);throw;}
            finally
            {
                Time.timeScale=1;DisposeActor();capture.SelectTool(oldTool);capture.ropeGrade=oldGrade;
                foreach(var animal in originalAnimals)if(animal!=null&&animal.isActiveAndEnabled)area.Register(animal);
                camera.transform.position=oldPosition;camera.orthographicSize=oldSize;nav.enabled=navigation;clock.hour=hour;clock.timeRunning=running;
                Time.timeScale=timeScale;EditorApplication.isPaused=paused;
                File.WriteAllLines(Path.Combine(folder,"HuntingNativeBrace_Runtime_Validation.txt"),report);
            }
        }
    }
}
