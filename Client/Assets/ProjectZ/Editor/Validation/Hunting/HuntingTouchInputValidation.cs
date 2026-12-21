using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace ProjectZ.MapEdit.Editor
{
    // Raw pointer fixture: never call HuntingRopeValidation.Draw, which deliberately
    // settles the seven-frame mark reaction for unrelated steady-state rope tests.
    public static class HuntingTouchInputValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const float Tick = 1f / 60;
        [Serializable] public sealed class Shake { public int tick, amplitude, counter, height, transition; }
        [Serializable] public sealed class Oracle { public string romSha256; public Shake[] shake; public int directControllerHpAfter; }
        static int checks;
        static void Check(bool value, string label) { checks++; if (!value) throw new InvalidOperationException("[Native touch] " + label); }
        static object Field(object obj,string name) => obj.GetType().GetField(name,Private).GetValue(obj);
        static void Set(object obj,string name,object value) => obj.GetType().GetField(name,Private).SetValue(obj,value);
        static T Property<T>(object obj,string name) => (T)obj.GetType().GetProperty(name,Private).GetValue(obj);
        static int State(HuntingWildlifeAgent actor) => Property<int>(actor,"NativeInteractionState");
        static int Pending(HuntingWildlifeAgent actor) => Property<int>(actor,"PendingNativeActorEventCode");
        static void ActorTick(HuntingWildlifeAgent actor) => HuntingRopeValidation.Step(actor,Tick);
        static void AreaTick(HuntingWildlifeArea area) => typeof(HuntingWildlifeArea).GetMethod("TickNativeSimulation",Private).Invoke(area,new object[]{Tick});
        static void QueueDisturbance(HuntingWildlifeAgent actor,Vector3 point,int strength)
            => Check((bool)typeof(HuntingWildlifeAgent).GetMethod("QueueNativeDisturbance",Private).Invoke(actor,new object[]{point,strength}),"event16 queued");
        static void RawDraw(HuntingCaptureInput input,IReadOnlyList<Vector2> path,List<string> report=null,string label="raw")
        {
            input.BeginPointer(path[0]);
            for(int i=1;i<path.Count;i++) HuntingRopeValidation.MoveStroke(input,path[i]);
            var capture=input.GetComponent<HuntingRopeCapture>();
            var stroke=(NdsEnclosureStroke)Field(capture,"nativeStroke");
            bool classified=NdsEnclosureRules.Classify(stroke.Slots,stroke.SampleCounter,out var center);
            report?.Add("TRACE "+label+" before release owned="+capture.OwnsPointer+" samples="+stroke.SampleCounter+" cursor="+stroke.NextSlot
                +" classified="+classified+" center="+(center.X>>12)+","+(center.Y>>12)+" path="+path[0]+".."+path[path.Count-1]);
            bool result=input.EndPointer(path[path.Count-1]);
            Check(input.area.Animals.All(a=>Pending(a)<0),"raw release stays in the controller input queue before its native phase");
            typeof(HuntingRopeCapture).GetMethod("TickNativeDrawingForSession",Private).Invoke(capture,null); // Drawing+74 follows actors; grip+E0 is separate.

            report?.Add("TRACE "+label+" release="+result+" message="+capture.Message+" actors="+string.Join(";",input.area.Animals.Select(a=>
                a.name+":pending"+Pending(a)+",state"+State(a)+",mark"+a.GetComponent<HuntingCaptureTarget>().IsBound)));
        }
        static List<Vector2> EmptyPath(HuntingCaptureInput input,HuntingRopeCapture capture,HuntingWildlifeAgent subject,List<string> report)
        {
            // HitHalfSize48 is larger than the visible 24-pixel drawing. Select a
            // genuine empty native query, still inside strength1's80-world-pixel range.
            var loop=HuntingRopeValidation.Loop(input,subject);var camera=input.targetCamera;float scale=camera.pixelHeight/192f;
            input.TryScreenBounds(subject,out var body,out _);var view=camera.pixelRect;
            Vector2 Native(Vector2 screen)=>new Vector2((screen.x-view.xMin)/scale,(view.yMax-screen.y)/scale);
            var lt=Native(new Vector2(body.xMin,body.yMax));var rb=Native(new Vector2(body.xMax,body.yMin));
            int initialCursor=((NdsEnclosureStroke)Field(capture,"nativeStroke")).NextSlot;
            foreach(int sign in new[]{1,-1}) for(int shift=60;shift<=96;shift++)
            {
                var path=loop.Select(p=>p+Vector2.right*(sign*shift*scale)).ToList();
                if(path.Any(p=>!view.Contains(p)||input.IsOverUI(p)))continue;
                var model=new NdsEnclosureStroke();Set(model,"cursor",initialCursor);
                foreach(var point in path){var p=Native(point);model.AdvanceFrame(Mathf.FloorToInt(p.x),Mathf.FloorToInt(p.y));}
                if(!NdsEnclosureRules.Classify(model.Slots,model.SampleCounter,out var center))continue;
                int x=center.X>>12,y=center.Y>>12;
                if(NdsEnclosureRules.Overlaps(x,y,Mathf.FloorToInt(lt.x),Mathf.FloorToInt(lt.y),Mathf.FloorToInt(rb.x),Mathf.FloorToInt(rb.y)))continue;
                var screen=new Vector2(view.xMin+x*scale,view.yMax-y*scale);
                float height=input.curvedWorld!=null?input.curvedWorld.groundHeight:0;
                if(!input.TryRopeWorldPoint(screen,height,out var world))continue;
                float unit=capture.WorldDistance(1);
                int next=NdsTouchReaction.GetDisturbanceDestinationQ12(Mathf.RoundToInt(subject.SurfacePosition.x/unit*4096),
                    Mathf.RoundToInt(subject.SurfacePosition.z/unit*4096),Mathf.FloorToInt(world.x/unit),Mathf.FloorToInt(world.z/unit),1,false,out _,out _);
                if(next!=3)continue;
                report.Add("TRACE empty preflight shift="+(sign*shift)+" cursor="+initialCursor+" center="+x+","+y+" actorNativeBounds="+lt+".."+rb
                    +" overlap=false expectedState3 worldDistance="+Vector3.ProjectOnPlane(world-subject.SurfacePosition,Vector3.up).magnitude/unit);
                return path;
            }
            throw new InvalidOperationException("No valid empty circle in viewport with original48px hit extent and80px world disturbance radius.");
        }
        static string RandomCursor(HuntingWildlifeAgent actor)
        {
            var generator=Field(actor,"nativeRandom");
            return string.Join(",",(int[])Field(generator,"cursor"));
        }
        static void ShakeEquals(HuntingWildlifeAgent actor,Shake expected,bool logicalState6)
        {
            var reaction=Property<NdsTouchReaction>(actor,"NativeTouchReaction");
            Check(reaction.Amplitude==expected.amplitude && reaction.Counter==expected.counter
                && reaction.HeightQ12==expected.height,"original shake tuple at tick="+expected.tick);
            Check(actor.IsNativeTouchReacting==logicalState6,"reaction expiry at tick="+expected.tick);
        }
        static void Fire(HuntingCaptureInput input,HuntingWildlifeAgent actor)
        {
            Check(input.TryScreenBounds(actor,out var bounds,out _),"gun actor visible");
            Vector2 aim=bounds.center;
            if(input.IsOverUI(aim))
            {
                bool found=false;var view=input.targetCamera.pixelRect;
                for(int y=2;y<18&&!found;y++) for(int x=2;x<18&&!found;x++)
                {
                    var candidate=new Vector2(view.x+view.width*x/20f,view.y+view.height*y/20f);
                    if(!input.IsOverUI(candidate)){aim=candidate;found=true;}
                }
                Check(found,"unblocked gun aim");
            }
            var gun=new HuntingGunKit(100);gun.Select(HuntingGunId.HandAlpha);
            var hit=gun.Fire(input,aim,Time.timeAsDouble+10);
            Check(hit.Fired && hit.Target==actor.GetComponent<HuntingCaptureTarget>() && Pending(actor)==46,"actual gun queues46");
        }
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Touch Input Boundaries (Play Mode)")]
        public static void ValidatePlay()
        {
            checks=0;Check(EditorApplication.isPlaying,"Play mode required");
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation"));
            var oracle=JsonUtility.FromJson<Oracle>(File.ReadAllText(Path.Combine(folder,"NdsTouchReaction_2026-11-26.json")));
            Check(oracle.romSha256=="2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234" && oracle.shake.Length==8
                && oracle.directControllerHpAfter==997,"native oracle identity and actor-independent controller damage");
            var input=UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();var capture=input.GetComponent<HuntingRopeCapture>();
            var spawner=UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();var area=input.area;
            var camera=input.targetCamera;var nav=camera.GetComponent<HuntingCameraController>();var clock=UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            using var loadout=new HuntingLoadoutValidationScope(capture);
            var originals=area.Animals.ToArray();var cameraPosition=camera.transform.position;
            float size=camera.orthographicSize,scale=Time.timeScale,hour=clock.hour,padding=input.pickPaddingPixels;
            bool paused=EditorApplication.isPaused,navigation=nav.enabled,running=clock.timeRunning;
            var tool=capture.tool;var grade=capture.ropeGrade;var created=new List<HuntingWildlifeAgent>();
            var report=new List<string>{"UTC "+DateTime.UtcNow.ToString("O"),
                "Runtime MVID "+typeof(HuntingWildlifeAgent).Assembly.ManifestModule.ModuleVersionId,
                "Editor MVID "+typeof(HuntingTouchInputValidation).Assembly.ManifestModule.ModuleVersionId,
                "Original state6 shake/priority and state7 Q12 rules; real raw input, actor ticks, gun, rope HP/wear. 3D obstacle adapter is reported separately."};
            HuntingWildlifeAgent Create(Vector3 point,float speed=0)
            {
                Check(area.TrySampleSurface(point,out _,out var habitat),"fixture point has actual habitat");
                var actor=HuntingRopeValidation.Create(spawner,point,habitat,"Rabbit");created.Add(actor);actor.moveSpeed=speed;
                report.Add("TRACE fixture requested="+point+" sampledHabitat="+habitat+" actual="+actor.SurfacePosition+" currentHabitat="+actor.CurrentHabitat);
                actor.GetComponent<HuntingCaptureTarget>().Configure(new WildlifeTable.Animal{MaxHp=1000,FleeMultiplier=2});
                return actor;
            }
            void Clean()
            {
                input.CancelPointer();capture.ReleaseRope();
                foreach(var actor in created)if(actor!=null)UnityEngine.Object.DestroyImmediate(actor.gameObject);created.Clear();
            }
            void Focus(Vector3 point){camera.orthographicSize=9;camera.transform.position=point+Vector3.up*.7f-camera.transform.forward*30;}
            try
            {
                EditorApplication.isPaused=true;Time.timeScale=1;nav.enabled=false;clock.timeRunning=false;clock.hour=12;
                input.CancelPointer();capture.ReleaseRope();capture.SelectTool(HuntingCaptureTool.Rope);capture.ropeGrade=NdsRopeGrade.DigiGamma;
                foreach(var actor in originals)area.Unregister(actor);
                var start=area.GetSpawnPoints(WildlifeHabitat.Land).OrderByDescending(p=>area.Refuges.Min(r=>(r.point-p).sqrMagnitude)).First();
                Focus(start);var subject=Create(start);var target=subject.GetComponent<HuntingCaptureTarget>();
                RawDraw(input,HuntingRopeValidation.Loop(input,subject));
                Check(Pending(subject)==35 && !target.IsBound && !subject.IsNativeTouchReacting,"controller phase queues35 without immediate actor mark");
                AreaTick(area);
                Check(target.IsBound && capture.BoundTarget==target && State(subject)==6 && !subject.IsCaptureAttemptActive,"actor receives35: mark now, flee deferred");
                ShakeEquals(subject,oracle.shake[1],true);
                Check(input.TryScreenBounds(subject,out var body,out _),"reaction grip visible");input.BeginPointer(body.center);
                Check(!capture.IsPulling,"raw retouch waits for controller phase");
                capture.TickRope(Tick); // waiting1 -> contact2: no arithmetic.
                Check(capture.IsPulling && target.IsBound,"controller accepts retouch while actor state6");
                capture.TickRope(Tick); // contact2 -> slack3: no arithmetic.

                var direction=new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down}.First(d=>
                    area.IsSegmentSafe(subject.SurfacePosition,subject.SurfacePosition+HuntingRopeValidation.WorldDirection(camera,d)*.7f));
                input.MovePointer(HuntingRopeValidation.PullPoint(input,capture,subject,direction,100));
                float hp=target.Hp;int durability=capture.RopeState.remaining;var pointBefore=subject.SurfacePosition;
                string rngBefore=RandomCursor(subject);capture.TickRope(Tick);
                Check(target.Hp<hp && capture.RopeState.remaining<durability,"state6 controller still consumes HP and durability");
                Check((subject.SurfacePosition-pointBefore).sqrMagnitude<1e-8f,"state6 ignores forced actor movement17");
                Check(RandomCursor(subject)==rngBefore,"state6 ignores new actor resistance19 RNG");
                input.pickPaddingPixels=100000;
                for(int tick=1;tick<=7;tick++)
                {
                    Fire(input,subject);ActorTick(subject);ShakeEquals(subject,oracle.shake[Math.Min(tick+1,7)],tick<7);
                    Check(!subject.IsShotStopped,"state6 ignores46 including expiry priority tick="+tick);
                }
                Check(State(subject)==8 && subject.IsCaptureAttemptActive,"seven native ticks resume saved state8");
                Fire(input,subject);ActorTick(subject);Check(subject.IsShotStopped,"next state8 tick accepts46");
                report.Add("PASS raw release/receipt, seven exact shake tuples, actual grip HP/wear, no forced movement/RNG, gun rejection through expiry and next-state acceptance");
                input.pickPaddingPixels=padding;Clean();

                // Existing brace is produced by the native RNG, never by injecting its timer.
                subject=Create(start);target=subject.GetComponent<HuntingCaptureTarget>();
                Check(target.Bind(capture),"repeat-mark fixture initially bound");
                Check(input.TryScreenBounds(subject,out body,out _),"repeat-mark visible");input.BeginPointer(body.center);
                capture.TickRope(Tick);
                Check(capture.IsPulling,"repeat-mark actual controller grip");
                capture.TickRope(Tick);

                Check(Pending(subject)==35,"actual marked retouch queues35 after16");ActorTick(subject);
                Check(State(subject)==8 && !subject.IsNativeTouchReacting,"already-marked state8 ignores35");
                Set(subject,"nativeRandom",new NdsHuntingRandom(5));
                for(int i=0;i<16;i++)target.TickRopeResistance(true);
                Check(target.IsBracingAgainstRope,"native seed5 creates real brace");
                int brace=(int)Field(target,"braceTicks");rngBefore=RandomCursor(subject);
                input.pickPaddingPixels=100000;Fire(input,subject);ActorTick(subject);input.pickPaddingPixels=padding;
                Check(subject.IsShotStopped && State(subject)==9,"actual gun enters state9 before repeat mark");
                brace=(int)Field(target,"braceTicks");rngBefore=RandomCursor(subject);
                Check(target.QueueNativeEnclosure(capture),"marked state9 repeat35 queued");ActorTick(subject);
                Check(State(subject)==6 && (int)Field(target,"braceTicks")==brace && RandomCursor(subject)==rngBefore,"repeat mark preserves original brace/RNG");
                input.MovePointer(HuntingRopeValidation.PullPoint(input,capture,subject,direction,100));
                var expected=new NdsRopeState(capture.ropeGrade,capture.RopeState.damageRate){maximum=capture.RopeState.maximum,capacity=capture.RopeState.capacity,
                    remaining=capture.RopeState.remaining,damageCarry=capture.RopeState.damageCarry,phase=capture.RopeState.phase};
                for(int tick=0;tick<6;tick++)
                {
                    long squared=(long)Field(capture,"squaredReachQ12");typeof(NdsRopeState).GetMethod("StepAtWorldDistance",Private).Invoke(expected,new object[]{squared,target.ropeResistanceType,true});
                    capture.TickRope(Tick);
                    Check(capture.RopeState.remaining==expected.remaining && capture.RopeState.capacity==expected.capacity,"preserved brace still affects controller wear tick="+tick);
                    Check((int)Field(target,"braceTicks")==brace && target.IsBracingAgainstRope && RandomCursor(subject)==rngBefore,"brace countdown/RNG frozen in6 tick="+tick);
                    ActorTick(subject);
                }
                Check(subject.IsNativeTouchReacting,"six active reaction ticks before expiry");ActorTick(subject);
                Check(!subject.IsNativeTouchReacting && (int)Field(target,"braceTicks")==0 && !target.IsBracingAgainstRope,"state8 entry resets preserved brace after reaction expiry");
                report.Add("PASS marked8 ignores35; native-RNG brace preserved across actual gun9 then repeated mark6; extra durability wear continues while new brace RNG/countdown is frozen");Clean();

                // An empty enclosure emits strength1 through the actual input broadcaster.
                subject=Create(start);target=subject.GetComponent<HuntingCaptureTarget>();Focus(start);
                camera.orthographicSize=capture.WorldDistance(1)*96;
                var empty=EmptyPath(input,capture,subject,report);
                RawDraw(input,empty,report,"empty");Check(Pending(subject)==16 && !target.IsBound,"empty loop broadcasts16 without mark (pending="+Pending(subject)+",mark="+target.IsBound+")");
                AreaTick(area);Check(State(subject)==3 && subject.IsFastWalking && !subject.IsCaptureAttemptActive,"empty loop strength1 selects native fast-walk3");
                report.Add("PASS actual empty loop broadcasts strength1 and selects state3");Clean();

                // Select a clear, level ocean segment for exact mode1 displacement; route obstacles
                // are deliberately not weakened or bypassed. Both callbacks and adapter stay live.
                float unit=capture.WorldDistance(1);Vector3 retreatStart=default,retreatDirection=default;bool found=false;
                foreach(var p in area.GetSpawnPoints(WildlifeHabitat.Sea))
                {
                    foreach(var d in new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back})
                    {
                        if(area.TrySampleSurface(p+d*unit*270,out var end,out _) && Mathf.Abs(end.y-p.y)<.01f && area.IsSegmentSafe(p,end))
                        {retreatStart=p;retreatDirection=d;found=true;break;}
                    }
                    if(found)break;
                }
                Check(found,"clear actual map segment for retreat fixture");Focus(retreatStart);camera.orthographicSize=unit*96;
                var marked=Create(retreatStart);
                subject=Create(retreatStart+retreatDirection*unit*144);
                Check(marked.CurrentHabitat==WildlifeHabitat.Sea && subject.CurrentHabitat==WildlifeHabitat.Sea,"sea fixture keeps its requested habitat");
                var successPath=HuntingRopeValidation.Loop(input,marked);
                Check(successPath.All(p=>camera.pixelRect.Contains(p)&&!input.IsOverUI(p)),"success loop fully inside actual viewport");
                RawDraw(input,successPath,report,"success-neighbor");
                Check(Pending(marked)==35 && Pending(subject)==16,"successful loop gives enclosed35 and nearby16");
                AreaTick(area);
                Check(marked.IsNativeTouchReacting && marked.GetComponent<HuntingCaptureTarget>().IsBound
                    && subject.IsNativeRetreating && !subject.GetComponent<HuntingCaptureTarget>().IsBound,"success broadcast strength2 selects nearby state7");
                report.Add("PASS actual successful enclosure marks its target and broadcasts strength2 retreat to nearby actor");Clean();Focus(retreatStart);
                subject=Create(retreatStart,unit*60);target=subject.GetComponent<HuntingCaptureTarget>();
                Check(subject.CurrentHabitat==WildlifeHabitat.Sea && Vector3.Distance(subject.SurfacePosition,retreatStart)<.001f,"retreat fixture actual start matches clear sea segment");
                var origin=subject.SurfacePosition-retreatDirection*unit*16;
                int cx=Mathf.RoundToInt(subject.SurfacePosition.x/unit*4096),cy=Mathf.RoundToInt(subject.SurfacePosition.z/unit*4096);
                int next=NdsTouchReaction.GetDisturbanceDestinationQ12(cx,cy,Mathf.FloorToInt(origin.x/unit),Mathf.FloorToInt(origin.z/unit),2,false,out int tx,out int ty);
                Check(next==7,"native oracle helper expects state7");QueueDisturbance(subject,origin,2);AreaTick(area);
                Check(State(subject)==7 && !subject.IsCaptureAttemptActive,"strong16 enters retreat7 and does not mark");
                var destination=Property<Vector3>(subject,"NativeRetreatDestination");
                Check(Mathf.Abs(destination.x-tx/4096f*unit)<.0001f && Mathf.Abs(destination.z-ty/4096f*unit)<.0001f,"retreat uses original integer pointer destination");
                Check(Mathf.Abs(Vector3.ProjectOnPlane(subject.SurfacePosition-retreatStart,Vector3.up).magnitude-unit*2)<.001f,"state7 entry update moves base*2 in same tick");
                input.pickPaddingPixels=100000;int retreatTicks=1;
                while(subject.IsNativeRetreating && retreatTicks<300)
                {
                    Focus(subject.SurfacePosition);Fire(input,subject);ActorTick(subject);retreatTicks++;
                    Check(!subject.IsShotStopped,"state7 ignores actual46 tick="+retreatTicks);
                }
                Check(!subject.IsNativeRetreating && retreatTicks<300,"state7 reaches its own goal rather than a fixed short timer");
                cx=Mathf.RoundToInt(subject.SurfacePosition.x/unit*4096);cy=Mathf.RoundToInt(subject.SurfacePosition.z/unit*4096);
                Check(NdsTouchReaction.ReachedDestinationQ12(cx,cy,tx,ty),"retreat exit satisfies original per-coordinate truncation and squared distance<25");
                Check(subject.FatigueTicks==1,"goal transition runs new idle update1 in the same tick");
                Fire(input,subject);ActorTick(subject);Check(subject.IsShotStopped,"idle after retreat accepts46");
                report.Add("PASS strong16 integer destination, same-tick base*2 movement, "+retreatTicks+" retreat ticks rejecting gun46, native <5-pixel arrival and next-state gun acceptance");
                report.Add("PASS assertions="+checks);Debug.Log("[Native Touch][PASS] "+checks+" actual input/controller/actor boundary checks");
            }
            catch(Exception error){report.Add("FAIL after "+checks+": "+error);throw;}
            finally
            {
                Time.timeScale=1;Clean();capture.SelectTool(tool);capture.ropeGrade=grade;input.pickPaddingPixels=padding;
                foreach(var actor in originals)if(actor!=null&&actor.isActiveAndEnabled)area.Register(actor);
                camera.transform.position=cameraPosition;camera.orthographicSize=size;nav.enabled=navigation;clock.hour=hour;clock.timeRunning=running;
                Time.timeScale=scale;EditorApplication.isPaused=paused;File.WriteAllLines(Path.Combine(folder,"HuntingTouchInput_Runtime_Validation.txt"),report);
            }
        }
    }
}
