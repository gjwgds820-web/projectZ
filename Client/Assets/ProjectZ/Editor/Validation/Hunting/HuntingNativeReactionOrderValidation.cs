using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace ProjectZ.MapEdit.Editor
{
    // Bounded parent/child update scenarios from the original-ROM wrapper oracle.
    // Setup selects documented boundary state; production Tick executes every phase.
    public static class HuntingNativeReactionOrderValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static object Call(object o,string name,params object[] args) => o.GetType().GetMethods(Private).Single(m=>m.Name==name&&m.GetParameters().Length==args.Length).Invoke(o,args);
        static T Get<T>(object o,string name) => (T)o.GetType().GetField(name,Private).GetValue(o);
        static void Put(object o,string name,object value) => o.GetType().GetField(name,Private).SetValue(o,value);
        static int State(HuntingWildlifeAgent a) => (int)typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState",Private).GetValue(a);
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Reaction Common Order (Play Mode)")]
        public static int ValidatePlay()
        {
            if(!EditorApplication.isPlaying)throw new InvalidOperationException("Play mode required");
            var area=UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            var clock=UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if(area==null||clock==null)throw new InvalidOperationException("Hunting scene required");
            var originals=area.Animals.ToArray();bool paused=EditorApplication.isPaused,running=clock.timeRunning;float scale=Time.timeScale;
            GameObject probe=null,blockerObject=null;int checks=0;var lines=new List<string>();
            void Check(bool ok,string label){checks++;if(!ok)throw new InvalidOperationException("Native reaction order: "+label);}
            try
            {
                var oracle=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/NdsCommonOrder_2026-11-26.json"))));
                Check((bool)oracle["passed"],"Independent original parent/child wrapper execution failed");
                string[] nativeCases={"hp_zero_transition_precedes_same_tick_recovery","poison_damage_observed_by_next_transition","poison_expiry_then_recovery","mark_finish_hp_zero_recovery_360","ready_recovery_exit_on_next_fsm"};
                foreach(string name in nativeCases)Check(((Newtonsoft.Json.Linq.JArray)oracle["cases"]).Any(c=>(string)c["name"]==name),"Missing original boundary "+name);
                EditorApplication.isPaused=true;Time.timeScale=1;clock.timeRunning=false;
                foreach(var a in originals)area.Unregister(a);
                var point=area.GetSpawnPoints(WildlifeHabitat.Land).Where(p=>area.IsSegmentSafe(p,p)).OrderByDescending(p=>area.Refuges.Count==0?0:area.Refuges.Min(r=>(r.point-p).sqrMagnitude)).First();
                foreach(int fps in new[]{30,60,120,144})foreach(string mode in new[]{"HpZero8","Poison180","PoisonExpiry","ShakeRecovery","ReadyRecovery","BombIdle"})
                {
                    probe=new GameObject("NativeOrder_"+mode+"_"+fps){hideFlags=HideFlags.DontSave};probe.SetActive(false);probe.transform.position=point;
                    var actor=probe.AddComponent<HuntingWildlifeAgent>();actor.area=area;actor.randomSeed=1;
                    var target=probe.AddComponent<HuntingCaptureTarget>();target.captureStage=NdsCaptureStage.Champion;target.maxHp=1000;
                    probe.SetActive(true);Call(actor,"Start");
                    Put(target,"<Hp>k__BackingField",mode=="ReadyRecovery"?499f:mode=="Poison180"||mode=="PoisonExpiry"?1f:0f);
                    Put(target,"recoveryElapsed",mode=="Poison180"?0d:6d);
                    Put(actor,"fullness",5);Put(actor,"hungerElapsed",6d);
                    var fatigue=Get<NdsWildlifeFatigue>(actor,"fatigue");typeof(NdsWildlifeFatigue).GetProperty("Value").SetValue(fatigue,100);
                    if(mode=="HpZero8"||mode=="Poison180"||mode=="PoisonExpiry")Check(actor.BeginCaptureAttempt(),mode+" enter8");
                    if(mode=="Poison180")Put(actor,"poison",new NdsWildlifePoison(0,179,600,true));
                    if(mode=="PoisonExpiry")Put(actor,"poison",new NdsWildlifePoison(0,600,600,true));
                    if(mode=="ShakeRecovery")
                    {
                        var shake=Get<NdsTouchReaction>(actor,"touchReaction");shake.Begin();for(int i=0;i<7;i++)shake.AdvanceCommonTick();
                        Put(actor,"nativeTouchReacting",true);
                    }
                    if(mode=="ReadyRecovery")Call(target,"EnterNativeReadyState");
                    if(mode=="BombIdle")
                    {
                        Check((bool)Call(actor,"BeginNativeBombReaction",actor.SurfacePosition,(Action)null),"bomb fixture entry");
                        var bomb=Get<NdsBombReaction>(actor,"bombReaction");
                        while(bomb.Phase!=4)bomb.Step((x,y)=>false);
                    }
                    int observed=0;double carry=0;int lastTick=mode=="HpZero8"?17:mode=="Poison180"?3:2;
                    for(int frame=0;observed<lastTick;frame++)
                    {
                        float dt=(float)Math.Min(1d/fps,(lastTick-observed-carry)/60d);
                        if(dt<=0)dt=1f/6000;
                        Call(actor,"Tick",dt);carry+=dt*60d;int ticks=(int)Math.Floor(carry+1e-6);carry=Math.Max(0,carry-ticks);observed+=ticks;
                        if(ticks==0)continue;
                        int state=State(actor);
                        if(mode=="HpZero8")
                        {
                            Check(state==(observed<16?10:11),mode+" FSM fps="+fps+" tick="+observed+" state="+state);
                            Check(target.Hp==50&&target.NativeReadyFlag==(observed>=16),mode+" HP50 and deferred Ready tick="+observed);
                            if(observed<16)Check(Get<int>(actor,"nativeReadyTicks")==15-observed,"state10 parent countdown");
                        }
                        else if(mode=="Poison180")
                        {
                            Check(target.Hp==0&&state==(observed==1?8:10),"poison damage follows first8 transition fps="+fps+" tick="+observed);
                            Check(!target.NativeReadyFlag,"poison damage manufactured Ready");
                        }
                        else if(mode=="PoisonExpiry")Check(!actor.IsFieldPoisoned&&target.Hp==51&&state==8,"poison expires then common heals after FSM");
                        else if(mode=="ShakeRecovery")Check(state==8&&target.Hp==50&&!target.NativeReadyFlag&&actor.FatigueTicks==100-observed,"6expiry cannot chain8 HP0 transition; new8 fatigue runs");
                        else if(mode=="ReadyRecovery")Check(target.Hp==549&&target.NativeReadyFlag==(observed==1)&&state==(observed==1?11:1),"Ready persists recoverytick then exits next transition");
                        else Check(state==1&&target.Hp==50&&!target.NativeReadyFlag&&actor.FatigueTicks==100+observed,"bomb4 completion runs idleupdate before HP recovery, without Ready");
                    }
                    Check(Get<int>(actor,"fullness")==4,"Hunger common continues in reaction/ready states");
                    lines.Add("PASS "+mode+" FPS="+fps+" ticks="+observed+" finalState="+State(actor)+" HP="+target.Hp);
                    UnityEngine.Object.DestroyImmediate(probe);probe=null;
                }
                foreach(int fps in new[]{30,60,120,144})foreach(int state in new[]{10,11})
                foreach(int eventCode in new[]{53,55,58})foreach(bool inRange in new[]{false,true})foreach(bool expired in new[]{false,true})
                {
                    if(state==11&&expired)continue;
                    probe=new GameObject("ReadyField_"+state+"_"+eventCode){hideFlags=HideFlags.DontSave};probe.SetActive(false);probe.transform.position=point;
                    var actor=probe.AddComponent<HuntingWildlifeAgent>();actor.area=area;actor.randomSeed=1;
                    var target=probe.AddComponent<HuntingCaptureTarget>();target.captureStage=NdsCaptureStage.Champion;target.maxHp=1000;
                    probe.SetActive(true);Call(actor,"Start");Put(target,"<Hp>k__BackingField",500f);
                    if(state==10){Call(actor,"EnterNativeReadyTransition");Put(actor,"nativeReadyTicks",expired?0:1);}
                    else Call(target,"EnterNativeReadyState");
                    bool callbackRan=false,accepted=false;
                    Action apply=()=>
                    {
                        callbackRan=true;if(!inRange)return;
                        if(eventCode==53)accepted=(bool)Call(actor,"BeginNativeBombReaction",actor.SurfacePosition,(Action)null);
                        else
                        {
                            Call(actor,"CancelNativeGunOutcome");
                            if(eventCode==55){Call(actor,"ScheduleNativeGunReturnToIdle");accepted=(bool)Call(actor,"ApplyNativeBombBlind",10f);}
                            else accepted=(bool)Call(actor,"ApplyNativeBombStun");
                        }
                    };
                    Check((bool)Call(actor,"QueueNativeActorEvent",eventCode,apply),"Ready field queued");
                    double remaining=2d/60;while(remaining>1e-9){double part=Math.Min(remaining,1d/fps);Call(actor,"Tick",(float)part);remaining-=part;}
                    bool receives=state==11||!expired;
                    Check(callbackRan==receives,"state10 expiry must precede field event code="+eventCode+" FPS="+fps);
                    Check(accepted==(receives&&inRange),"Range no-op must not accept a transition");
                    int expected=receives&&inRange?(eventCode==53?15:eventCode==58?17:1):state==10&&!expired?11:1;
                    Check(State(actor)==expected,"Ready field priority state="+state+" event="+eventCode+" inRange="+inRange+" expired="+expired+" fps="+fps+" actual="+State(actor)+" expected="+expected);
                    Check(target.NativeReadyFlag==(expected==11),"Accepted field transition must run ready exit; rejected range must preserve countdown");
                    lines.Add("PASS ready-field state="+state+" code="+eventCode+" range="+inRange+" expired="+expired+" FPS="+fps);
                    UnityEngine.Object.DestroyImmediate(probe);probe=null;
                }
                // The pure Q12 helper is independently compared with original ARM.
                // This fixture verifies its actual surface/collision/state10 adapter;
                // nonzero stored coordinates are explicit fixture inputs, not an
                // assertion that gameplay rewrites original actor+6C/+70.
                var recoilPoint=area.GetSpawnPoints(WildlifeHabitat.Land).First(p=>
                    new Vector2(p.x,p.z).sqrMagnitude>4 && area.IsSegmentSafe(p,p+Vector3.right)
                    && area.IsSegmentSafe(p,p-Vector3.right) && area.IsSegmentSafe(p,p+Vector3.forward)
                    && area.IsSegmentSafe(p,p-Vector3.forward));
                foreach(int fps in new[]{30,60,120,144})foreach(bool blockedEntry in new[]{false,true})foreach(bool initializedZero in new[]{false,true})
                {
                    probe=new GameObject("RecoilAdapter_"+fps+"_"+blockedEntry+"_"+initializedZero){hideFlags=HideFlags.DontSave};
                    probe.SetActive(false);probe.transform.position=recoilPoint;
                    var actor=probe.AddComponent<HuntingWildlifeAgent>();actor.area=area;actor.randomSeed=1;actor.bodyRadius=.01f;
                    var target=probe.AddComponent<HuntingCaptureTarget>();target.maxHp=1000;
                    probe.SetActive(true);Call(actor,"Start");
                    float unit=Get<float>(actor,"nativeWorldUnit");var start=actor.SurfacePosition;
                    int x=Mathf.RoundToInt(start.x/unit*4096),y=Mathf.RoundToInt(start.z/unit*4096);
                    int storedX=initializedZero?0:x-3*4096,storedY=initializedZero?0:y;
                    Check(Get<int>(actor,"nativeStoredRecoveryXQ12")==0&&Get<int>(actor,"nativeStoredRecoveryYQ12")==0,"Native stored origin initializes zero");
                    if(!initializedZero){Put(actor,"nativeStoredRecoveryXQ12",storedX);Put(actor,"nativeStoredRecoveryYQ12",storedY);}
                    var expected=new NdsRopeRecoil();expected.Begin(x,y,storedX,storedY);
                    if(blockedEntry)
                    {
                        blockerObject=new GameObject("RecoilEntryBlocker"){hideFlags=HideFlags.DontSave};blockerObject.SetActive(false);
                        blockerObject.transform.position=new Vector3((x+expected.VelocityX)/4096f*unit,start.y,(y+expected.VelocityY)/4096f*unit);
                        var blocker=blockerObject.AddComponent<HuntingWildlifeAgent>();blocker.area=area;blocker.bodyRadius=.01f;blockerObject.SetActive(true);
                    }
                    Call(actor,"EnterNativeReadyTransition");expected.Step((qx,qy)=>blockedEntry);Call(actor,"Tick",1f/60f);
                    var actual=Get<NdsRopeRecoil>(actor,"ropeRecoil");
                    Check(actual.XQ12==expected.XQ12&&actual.YQ12==expected.YQ12&&actual.VelocityX==expected.VelocityX&&actual.VelocityY==expected.VelocityY,
                        "Entry recoil/blocked halve fps="+fps+" blocked="+blockedEntry+" initializedZero="+initializedZero);
                    if(blockedEntry){Check((actor.SurfacePosition-start).sqrMagnitude<1e-8f,"Blocked recoil committed movement");UnityEngine.Object.DestroyImmediate(blockerObject);blockerObject=null;}
                    int observed=1;double carry=0;
                    while(observed<15)
                    {
                        float dt=(float)Math.Min(1d/fps,(15-observed-carry)/60d);if(dt<=0)dt=1f/6000;
                        Call(actor,"Tick",dt);carry+=dt*60d;int ticks=(int)Math.Floor(carry+1e-6);carry=Math.Max(0,carry-ticks);
                        for(int i=0;i<ticks;i++)expected.Step();observed+=ticks;
                        Check(actual.XQ12==expected.XQ12&&actual.YQ12==expected.YQ12&&actual.VelocityX==expected.VelocityX&&actual.VelocityY==expected.VelocityY,
                            "Actual recoil follows verified Q12 trace fps="+fps+" tick="+observed);
                        Check(State(actor)==10&&Get<int>(actor,"nativeReadyTicks")==15-observed&&!target.NativeReadyFlag,"Recoil retains native parent timer");
                        Check(Get<int>(actor,"nativeStoredRecoveryXQ12")==storedX&&Get<int>(actor,"nativeStoredRecoveryYQ12")==storedY,"Recovery update rewrote stored native origin");
                    }
                    Check(Mathf.Abs(actor.SurfacePosition.x-expected.XQ12/4096f*unit)<unit/1024f&&Mathf.Abs(actor.SurfacePosition.z-expected.YQ12/4096f*unit)<unit/1024f,
                        "Actual3D recoil position differs from native plane adapter");
                    Call(actor,"Tick",1f/60f);Check(State(actor)==11&&target.NativeReadyFlag,"Sixteenth recovery tick did not enter saved11");
                    lines.Add("PASS recoil adapter FPS="+fps+" blockedEntry="+blockedEntry+" initializedZero="+initializedZero);
                    UnityEngine.Object.DestroyImmediate(probe);probe=null;
                }
                lines.Add("PASS assertions="+checks);Debug.Log("[Native Reaction Order][PASS] "+checks+" assertions: FSM/new-state update -> poison/HP/hunger -> parent timers/shake, six boundaries at four FPS.");
                return checks;
            }
            catch(Exception e){lines.Add("FAIL "+e);throw;}
            finally
            {
                if(blockerObject!=null)UnityEngine.Object.DestroyImmediate(blockerObject);
                if(probe!=null)UnityEngine.Object.DestroyImmediate(probe);
                foreach(var a in originals)if(a!=null&&a.isActiveAndEnabled)area.Register(a);
                clock.timeRunning=running;Time.timeScale=scale;EditorApplication.isPaused=paused;
                File.WriteAllLines(Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/HuntingNativeReactionOrder_Runtime_Validation.txt")),lines);
            }
        }
    }
}
