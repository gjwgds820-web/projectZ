using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingRoamingValidation
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static int checks;
        static void Check(bool value, string label) { if (!value) throw new InvalidOperationException("[Roaming validation] " + label); checks++; }
        static object Get(object instance, string name) => instance.GetType().GetField(name, Private).GetValue(instance);
        static void Set(object instance, string name, object value) => instance.GetType().GetField(name, Private).SetValue(instance, value);
        static object Call(object instance, string name, params object[] arguments) => instance.GetType().GetMethod(name, Private).Invoke(instance, arguments);
        static void Property(object instance, string name, object value) => instance.GetType().GetProperty(name).SetValue(instance, value);
        static void Step(HuntingWildlifeAgent actor, float seconds) => Call(actor, "Tick", seconds);
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Roaming (Play Mode)")]
        public static void ValidatePlay()
        {
            Check(EditorApplication.isPlaying, "Play mode required"); checks = 0;
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            Check(area != null, "Hunting area missing");
            var live = area.Animals.ToArray(); bool paused = EditorApplication.isPaused; float timeScale = Time.timeScale;
            var probes = new List<GameObject>();
            HuntingWildlifeAgent Create(Vector3 point, int seed = 1)
            {
                var go = new GameObject("RoamingValidation_" + probes.Count) { hideFlags = HideFlags.DontSave };
                go.SetActive(false); probes.Add(go); go.transform.position = point;
                var actor = go.AddComponent<HuntingWildlifeAgent>(); actor.area = area; actor.randomSeed = seed; actor.moveSpeed = 4;
                var target = go.AddComponent<HuntingCaptureTarget>(); target.captureStage = NdsCaptureStage.Champion;
                go.SetActive(true); Call(actor, "Start"); return actor;
            }
            void Clear() { foreach (var go in probes) if (go != null) UnityEngine.Object.DestroyImmediate(go); probes.Clear(); }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; foreach (var a in live) area.Unregister(a);
                var points = area.GetSpawnPoints(WildlifeHabitat.Land);
                var path = new List<Vector3>(); Vector3 start = default, end = default; bool found = false;
                foreach (var a in points)
                {
                    foreach (var b in points)
                    {
                        float d = HuntingWildlifeArea.HorizontalDistanceSquared(a,b);
                        if (d < 36 || d > 100 || !area.TryCreateRouteTo(a,b,path)) continue;
                        start = a; end = b; found = true; break;
                    }
                    if (found) break;
                }
                Check(found,"No real connected fixture path");
                // These eight first choices were obtained by executing native seed/raw/wrapper
                // routines with seed 1..8 (YDIK hash in NdsRoaming_NativeOracle_2026-11-26.json).
                int[] ticks = {49,7,26,82,16,19,74,49};
                int[] kinds = {2,0,2,2,2,0,1,1};
                int[] degrees = {326,266,44,338,16,138,-1,-1};
                for (int seed=1; seed<=8; seed++)
                {
                    var actor = Create(start,seed);
                    for (int i=1; i<ticks[seed-1]; i++)
                        Check(!(bool)Call(actor,"ChooseRoamingState",1f/60f),"Native idle trigger was early seed="+seed);
                    bool selected = (bool)Call(actor,"ChooseRoamingState",1f/60f);
                    Check(selected == (kinds[seed-1]!=1),"Native destination branch seed="+seed);
                    Check(actor.IsFastWalking == (seed==3),"Native fast/slow branch seed="+seed);
                    if (selected)
                    {
                        NdsRoamingRules.DestinationOffset(degrees[seed-1],kinds[seed-1]==0?64:32,out float x,out float y);
                        float unit=(float)Get(actor,"nativeWorldUnit");
                        var expected=actor.SurfacePosition+new Vector3(x,0,y)*unit;
                        Check(((Vector3)Get(actor,"roamingDestination")-expected).sqrMagnitude<1e-8f,"Native goal wired to 3D adapter seed="+seed);
                    }
                    Clear();
                }
                // Native generic FSM selects idle's next state before executing its
                // update. Seed3 first selects fast3 at tick26; seed1 chooses walk2 at49.
                foreach(int seed in new[]{1,3})
                {
                    var actor=Create(start,seed);var fatigue=(NdsWildlifeFatigue)Get(actor,"fatigue");
                    Property(fatigue,"Value",100);int decision=seed==3?26:49;
                    for(int i=0;i<decision-1;i++)Step(actor,1f/60f);
                    Check(actor.FatigueTicks==100+decision-1,"Idle updates before native destination choice");
                    Step(actor,1f/60f);
                    Check(actor.FatigueTicks==100+decision-1+(seed==3?-1:1),"Selection tick must execute selected state's fatigue update seed="+seed);
                    Clear();
                }
                {
                    var actor=Create(start,1);var fatigue=(NdsWildlifeFatigue)Get(actor,"fatigue");
                    fatigue.Advance((fatigue.Maximum+1)/60d,NdsFatigueActivity.Idle,false,()=>0);
                    var rng=(NdsHuntingRandom)Get(actor,"nativeRandom");
                    var cursor=((int[])Get(rng,"cursor")).ToArray();
                    var position=actor.SurfacePosition;float travelled=actor.DistanceTravelled;
                    double commonCarry=(double)Get(actor,"commonTickCarry"), updateCarry=(double)Get(actor,"nativeUpdateCarry");
                    Step(actor,0);Check(actor.IsSleeping&&actor.RestTicksRemaining==600,"Zero delta synchronizes rest presentation only");
                    Check(cursor.SequenceEqual((int[])Get(rng,"cursor"))&&actor.SurfacePosition==position&&actor.DistanceTravelled==travelled
                        &&(double)Get(actor,"commonTickCarry")==commonCarry&&(double)Get(actor,"nativeUpdateCarry")==updateCarry,
                        "Zero delta must not advance RNG, position, FSM timers or fractional clocks");
                    Property(fatigue,"RestTicksRemaining",1);Step(actor,1f/60f);
                    Check(!actor.IsSleeping&&actor.FatigueTicks==1&&!actor.IsMoving,"Natural-rest expiry executes new idle update without another transition");
                    Check(Math.Abs((double)Get(actor,"idleDecisionCarry"))<1e-8,"Natural-rest expiry rerolled an idle destination");
                    Clear();
                }
                // Actual Agent.Tick displacement, including drowsy/poison bypass and fatigue.
                foreach (bool fast in new[]{false,true}) foreach (bool poison in new[]{false,true}) foreach (bool drowsy in new[]{false,true})
                {
                    var actor=Create(start); var target=actor.GetComponent<HuntingCaptureTarget>();
                    var route=(List<Vector3>)Get(actor,"route"); Check(area.TryCreateRouteTo(actor.SurfacePosition,end,route,actor),"Movement fixture path");
                    Call(actor,"SetRoamingMode",fast?NdsRoamingMode.FastWalk:NdsRoamingMode.Walk);
                    var fatigue=(NdsWildlifeFatigue)Get(actor,"fatigue");
                    Property(fatigue,"Value",drowsy?8*(fatigue.Maximum/10):600);
                    Property(fatigue,"IsDrowsy",drowsy);
                    if(poison) Set(actor,"poison",new NdsWildlifePoison(0,0,600,true));
                    Property(actor,"IsMoving",true); Set(actor,"tripSpeed",fast?8f:4f);Set(actor,"currentSpeed",fast?8f:4f);Set(actor,"wait",0f);
                    int beforeFatigue=actor.FatigueTicks;
                    Step(actor,1f/60f);
                    float expected=(fast?8f:poison||drowsy?4f/3f:4f)/60f;
                    Check(Mathf.Abs(actor.DistanceTravelled-expected)<.0001f,"Actual displacement fast="+fast+" poison="+poison+" drowsy="+drowsy+" actual="+actor.DistanceTravelled+" expected="+expected);
                    Check(actor.FatigueTicks==beforeFatigue+(fast?-1:1),"Actual mode fatigue coupling");
                    Clear();
                }
                // High fatigue transitions out of fast mode at >=90%, not at an arbitrary timeout.
                {
                    var actor=Create(start); var route=(List<Vector3>)Get(actor,"route");area.TryCreateRouteTo(start,end,route,actor);
                    var fatigue=(NdsWildlifeFatigue)Get(actor,"fatigue");Call(actor,"SetRoamingMode",NdsRoamingMode.FastWalk);
                    Property(fatigue,"Value",9*(fatigue.Maximum/10));Property(actor,"IsMoving",true);
                    Step(actor,1f/60f);Check(!actor.IsFastWalking&&actor.IsDrowsy,"High fatigue failed to leave fast mode");Clear();
                }
                // Food near starvation uses fast state even when previously drowsy.
                foreach(int food in new[]{2,3})
                {
                    var actor=Create(start);Set(actor,"fullness",food);Set(actor,"wantsHuntingFood",true);
                    Call(actor,"FollowHuntingFood",end,10f);Step(actor,1f/60f);
                    Check(actor.IsFastWalking==(food<=2),"Food quarter-full threshold not applied to active route");Clear();
                }
                // Eating is its own native state: elapsed idle time adds no fatigue;
                // partial portions add1, the final <=bite portion does not.
                {
                    var actor=Create(start);Set(actor,"fullness",0);
                    Call(actor,"SetNativeEating",true);int before=actor.FatigueTicks;
                    Step(actor,1f);Check(actor.FatigueTicks==before&&!actor.IsMoving,"Eating accumulated idle fatigue/motion");
                    Call(actor,"EatHuntingFood",16);Check(actor.FatigueTicks==before+1,"Partial bite omitted native fatigue+1");
                    Step(actor,.5f);Check(actor.FatigueTicks==before+1,"Eating state accrued time-based fatigue");
                    Call(actor,"EatHuntingFood",1);Check(actor.FatigueTicks==before+1,"Final food portion incorrectly added fatigue");
                    Call(actor,"SetNativeEating",false);Step(actor,1f/60f);
                    Check(actor.FatigueTicks>before+1,"Eating exit did not resume ordinary fatigue");Clear();
                }
                // The real player loop has a single area-owned60Hz driver. Child
                // Update fallbacks must not advance an already-driven actor again.
                {
                    var savedGear=Get(area,"fieldGear");bool areaEnabled=area.enabled;
                    double savedCarry=(double)Get(area,"simulationTickCarry");
                    try
                    {
                        Set(area,"fieldGear",null);area.enabled=true;
                        foreach(int fps in new[]{30,60,120,144})
                        {
                            Set(area,"simulationTickCarry",0d);var actor=Create(start);actor.dayNightCycle=null;Set(actor,"wait",100f);
                            double remaining=1;
                            while(remaining>1e-9)
                            {double part=Math.Min(remaining,1d/fps);Call(area,"TickNativeSimulation",(float)part);Call(actor,"AdvanceFromUnity",(float)part);remaining-=part;}
                            Check(actor.FatigueTicks==60,"Area60Hz count/double child Update FPS="+fps+" fatigue="+actor.FatigueTicks);
                            Check(Math.Abs((double)Get(actor,"hungerElapsed")-1)<.00001,"Area common-tick count FPS="+fps);
                            Clear();
                        }
                        Set(area,"simulationTickCarry",0d);var pausedActor=Create(start);pausedActor.dayNightCycle=null;Set(pausedActor,"wait",100f);
                        Call(area,"TickNativeSimulation",1f/120f);Check(pausedActor.FatigueTicks==0,"Area fractional tick fired early");
                        double halfCarry=(double)Get(area,"simulationTickCarry");Time.timeScale=0;
                        Call(area,"TickNativeSimulation",1f);Call(pausedActor,"AdvanceFromUnity",1f);
                        Check(pausedActor.FatigueTicks==0&&(double)Get(area,"simulationTickCarry")==halfCarry,"Paused area consumed fractional phase");
                        Time.timeScale=1;Call(area,"TickNativeSimulation",1f/120f);
                        Check(pausedActor.FatigueTicks==1,"Area fractional tick failed to resume once");
                        area.enabled=false;Call(area,"TickNativeSimulation",1f/60f);
                        Check(pausedActor.FatigueTicks==1,"Disabled area continued to drive");
                        Call(pausedActor,"AdvanceFromUnity",1f/60f);
                        Check(pausedActor.FatigueTicks==2,"Disabled area child fallback failed");Clear();
                    }
                    finally
                    {Time.timeScale=1;area.enabled=areaEnabled;Set(area,"fieldGear",savedGear);Set(area,"simulationTickCarry",savedCarry);}
                }
                // Production normal-wire response sets a32-native-pixel retreat goal;
                // it must be walked toward and must preserve state8/HP0 semantics.
                {
                    var savedWireGear=Get(area,"fieldGear");
                    try
                    {
                        Set(area,"fieldGear",null);
                        foreach(string mode in new[]{"Walk","State8","HP0"})
                        {
                            var actor=Create(start,1);var target=actor.GetComponent<HuntingCaptureTarget>();
                            float unit=(float)Get(actor,"nativeWorldUnit");Vector3 goal=default;bool valid=false;
                            for(int degree=0;degree<360;degree+=15)
                            {
                                var proposed=actor.SurfacePosition+new Vector3(Mathf.Cos(degree*Mathf.Deg2Rad),0,Mathf.Sin(degree*Mathf.Deg2Rad))*32*unit;
                                if(area.TrySampleSurface(proposed,out var surface,out _)&&area.IsSegmentSafe(actor.SurfacePosition,surface)
                                    &&area.TryCreateRouteTo(actor.SurfacePosition,surface,path,actor))
                                {goal=surface;valid=true;break;}
                            }
                            Check(valid,"No physical32px retreat fixture route");
                            if(mode=="State8")Check(actor.BeginCaptureAttempt(),"Normal-wire state8 precondition");
                            if(mode=="HP0"){Set(target,"<Hp>k__BackingField",0f);Set(target,"<IsExhausted>k__BackingField",true);}
                            var before=actor.SurfacePosition;bool modeBefore=actor.IsFastWalking;
                            Call(actor,"ApplyNativeWireResponse",goal);
                            Check(actor.SurfacePosition==before&&(Vector3)Get(actor,"wireResponseDestination")==goal,"Wire response teleported or replaced native retreat goal");
                            Check(actor.IsCaptureAttemptActive==(mode=="State8"),"Wire response changed state8 marker");
                            Check(actor.IsFastWalking==(mode=="Walk"?true:modeBefore),"Wire fast-state/HP0 preservation mismatch");
                            for(int tick=0;tick<30&&(mode=="HP0"||actor.DistanceTravelled<=.05f);tick++)Step(actor,1f/60f);
                            if(mode=="HP0")Check(actor.SurfacePosition==before&&target.IsExhausted,"HP0 moved after wire contact");
                            else Check(actor.DistanceTravelled>.05f,"Wire retreat goal was assigned but actual agent never moved");
                            if(mode=="State8")Check(actor.IsCaptureAttemptActive,"Retreat movement lost state8 capture attempt");
                            Call(actor,"ApplyNativeWireIdle");
                            Check(mode=="HP0"?target.IsExhausted:!actor.IsCaptureAttemptActive&&!actor.IsFastWalking&&!actor.IsMoving,"Resistance3 immediate-idle/HP0 branch mismatch");
                            Clear();
                        }
                        var zero=Create(start,1);int retries=zero.NavigationRecoveryCount;
                        Call(zero,"ApplyNativeWireResponse",zero.SurfacePosition);Step(zero,1f/60f);
                        Check(!(bool)Get(zero,"wireResponseActive")&&zero.NavigationRecoveryCount==retries,"Zero native normal created a navigation recovery loop");Clear();
                    }
                    finally{Set(area,"fieldGear",savedWireGear);}
                }
                // Original light: success chooses a random source-relative goal once;
                // walk arrival enters state19, fast arrival goes directly to idle1.
                foreach(bool fastArrival in new[]{false,true})
                {
                    var actor=Create(start,73);var expectedRandom=new NdsHuntingRandom(73);
                    float unit=(float)Get(actor,"nativeWorldUnit");
                    var expectedGoal=start+new Vector3(expectedRandom.NextScaled(200)-100,0,expectedRandom.NextScaled(200)-100)*unit;
                    if(area.TrySampleSurface(expectedGoal,out var sampled,out _))expectedGoal=sampled;
                    Check((bool)Call(actor,"ApplySupportLure",start,100f,true),"Light attachment rejected");
                    var goal=(Vector3)Get(actor,"lurePoint");
                    Check((goal-expectedGoal).sqrMagnitude<1e-7f,"Light goal did not use independent native offsets");
                    for(int refresh=0;refresh<8;refresh++)Call(actor,"ApplySupportLure",start,100f,true);
                    Check((Vector3)Get(actor,"lurePoint")==goal,"Light refresh rerolled its destination");
                    Call(actor,"ClearSupportLure",false);Check(actor.IsLightLured,"Decoy cleanup removed light ownership");
                    Set(actor,"lightFastDestination",fastArrival);
                    Call(actor,"SetRoamingMode",fastArrival?NdsRoamingMode.FastWalk:NdsRoamingMode.Walk);
                    // A newly entered movement state runs Update2/3 first. Its
                    // arrival transition is evaluated on the following native tick.
                    Step(actor,1f/60f);
                    Check((int)Get(actor,"lightRestTicks")==0&&!(bool)Get(actor,"nativeMovementEnteredThisTick"),"Movement entry chained a light arrival transition");
                    Check(((int[])Get(Get(actor,"nativeRandom"),"cursor")).SequenceEqual((int[])Get(expectedRandom,"cursor")),"Light entry update consumed arrival/idle RNG");
                    Set(actor,"surfacePoint",goal);
                    int arrivalFatigue=actor.FatigueTicks;
                    int expectedRest=fastArrival?0:(expectedRandom.NextRaw(178)%8+3)*60;
                    int expectedAction=fastArrival?0:new[]{13,14,28}[expectedRandom.NextRaw(178)%3];
                    Step(actor,1f/60f);
                    Check((int)Get(actor,"lightRestTicks")==expectedRest,"Light walk/fast arrival state differs");
                    Check(actor.FatigueTicks==arrivalFatigue+(fastArrival?1:0),"Light arrival did not execute the selected idle/rest fatigue update");
                    if(!fastArrival)
                    {
                        Check((int)Get(actor,"lightRestAnimation")==expectedAction,"Light action13/14/28 draw differs");
                        int beforeFatigue=actor.FatigueTicks;
                        for(int tick=1;tick<expectedRest;tick++)Step(actor,1f/60f);
                        Check((int)Get(actor,"lightRestTicks")==1,"Light rest expired early");
                        Step(actor,1f/60f);
                        Check((int)Get(actor,"lightRestTicks")==0&&actor.FatigueTicks==beforeFatigue+1,"Light rest expiry must execute the new idle update once");
                    }
                    int nextDecision=0;
                    while(++nextDecision<2000&&expectedRandom.NextScaled(32767)%50!=0){}
                    Check(nextDecision<2000,"No reference light idle gate");
                    int modeRoll=expectedRandom.NextScaled(32767);
                    var secondGoal=start+new Vector3(expectedRandom.NextScaled(200)-100,0,expectedRandom.NextScaled(200)-100)*unit;
                    if(area.TrySampleSurface(secondGoal,out sampled,out _))secondGoal=sampled;
                    for(int tick=1;tick<nextDecision;tick++)
                    {Check(!(bool)Call(actor,"ChooseRoamingState",1f/60f),"Light post-rest idle gate early");}
                    Check((bool)Call(actor,"ChooseRoamingState",1f/60f),"Light post-rest idle gate missed");
                    Check(((Vector3)Get(actor,"lurePoint")-secondGoal).sqrMagnitude<1e-7f,"Light post-rest goal/RNG order changed");
                    Check(actor.IsFastWalking==(modeRoll%5==0&&!actor.IsDrowsy),"Light post-rest native mode roll ignored");
                    Call(actor,"ClearSupportLure",true);Check(!actor.IsFieldLured,"Matching light cleanup failed");Clear();
                }
                {
                    var actor=Create(start);var fatigue=(NdsWildlifeFatigue)Get(actor,"fatigue");
                    Property(fatigue,"RestTicksRemaining",600);Call(actor,"UpdateSleepState",false);
                    Check(actor.IsSleeping,"Sleeping light-rejection precondition");
                    Check(!(bool)Call(actor,"ApplySupportLure",start,10f,true)&&actor.IsSleeping,"Light event56 woke native state4");Clear();
                }
                // Last light pulse may attach after source expiration. That does not
                // cancel the current walk/rest; only the next idle destination checks TTL.
                foreach(bool restarted in new[]{false,true})
                {
                    var actor=Create(start,73);
                    Check((bool)Call(actor,"ApplySupportLure",start,2f/60f,true),"Final-pulse light attachment rejected");
                    var source=(Vector3)Get(actor,"supportLightSource");var goal=(Vector3)Get(actor,"lurePoint");
                    Call(actor,"SetNativeLightSourceActive",false);
                    Call(actor,"TickFieldEffects",1f);
                    Check(actor.IsLightLured&&(Vector3)Get(actor,"lurePoint")==goal,"Light source expiry canceled current walk");
                    Step(actor,1f/60f); // Finish the already-selected movement entry update before testing arrival.
                    Check((int)Get(actor,"lightRestTicks")==0,"Expired-source movement entry chained a rest transition");
                    Set(actor,"surfacePoint",goal);Step(actor,1f/60f);
                    int rest=(int)Get(actor,"lightRestTicks");Check(rest>=180,"Expired source skipped existing light arrival rest");
                    for(int tick=0;tick<rest;tick++)Step(actor,1f/60f);
                    Check(actor.IsLightLured&&(int)Get(actor,"lightRestTicks")==0,"Expired source cleared during state19");
                    if(restarted)
                    {
                        Call(actor,"SetNativeLightSourceActive",true);
                        Call(actor,"ApplySupportLure",end,2f/60f,true);
                        Check((Vector3)Get(actor,"supportLightSource")==source&&(Vector3)Get(actor,"lurePoint")==goal,"Reinstalled light overwrote sticky attraction source/goal");
                        Call(actor,"TickFieldEffects",1f);Check(actor.IsLightLured,"Active sticky source expired on generic lure timer");
                    }
                    bool expectedAttachment=restarted&&(bool)Call(actor,"InsideLightSourceRange");
                    bool reachedDecision=false;
                    for(int tick=0;tick<2000;tick++)
                    {
                        Call(actor,"ChooseRoamingState",1f/60f);
                        if(expectedAttachment ? !(bool)Get(actor,"lightDestinationPending") : !actor.IsLightLured)
                        {reachedDecision=true;break;}
                        Check(actor.IsLightLured,"Source was cleared before the native idle gate");
                    }
                    Check(reachedDecision&&actor.IsLightLured==expectedAttachment,"Idle TTL/range boundary did not clear/retain native light flag");
                    Clear();
                }
                foreach(int distance in new[]{128,129})
                {
                    var actor=Create(start,73);Call(actor,"ApplySupportLure",start,1f,true);
                    float unit=(float)Get(actor,"nativeWorldUnit");var source=(Vector3)Get(actor,"supportLightSource");
                    Set(actor,"surfacePoint",new Vector3((Mathf.FloorToInt(source.x/unit)+distance+.25f)*unit,source.y,
                        (Mathf.FloorToInt(source.z/unit)+.25f)*unit));
                    Set(actor,"lightFastDestination",true);Call(actor,"CompleteLightDestination");
                    Call(actor,"TickFieldEffects",1f);Check(actor.IsLightLured,"Range cleared light before idle decision");
                    for(int tick=0;tick<2000&&(bool)Get(actor,"lightDestinationPending")&&actor.IsLightLured;tick++)
                        Call(actor,"ChooseRoamingState",1f/60f);
                    Check(actor.IsLightLured==(distance==128),"Native light retained boundary128 / cleared129 rule differs");Clear();
                }
                // Native seed7's first social decision follows its sole eligible peer for52 ticks.
                {
                    var actor=Create(start,7);var peer=Create(end,9);
                    // Ensure the peer is inside96 native pixels while retaining a real safe surface.
                    float unit=(float)Get(actor,"nativeWorldUnit");
                    if((peer.SurfacePosition-actor.SurfacePosition).sqrMagnitude>=96*96*unit*unit)
                    {UnityEngine.Object.DestroyImmediate(peer.gameObject);peer=Create(start+Vector3.right*2,9);}
                    for(int i=0;i<74;i++)Call(actor,"ChooseRoamingState",1f/60f);
                    Check(ReferenceEquals(Get(actor,"roamingCompanion"),peer)&&actor.IsFastWalking,"Same-attribute social follow branch missing");
                    Check(Math.Abs((double)Get(actor,"companionTicks")-52)<1e-7,"Native social lifetime52 ticks");
                    for(int i=0;i<12;i++)Step(actor,1f/60f);
                    Check(actor.DistanceTravelled>.005f,"Social follow selected a peer but could not approach its occupied root");
                    float safeRadius=actor.bodyRadius+peer.bodyRadius+.12f;
                    Check(HuntingWildlifeArea.HorizontalDistanceSquared(actor.SurfacePosition,peer.SurfacePosition)>=safeRadius*safeRadius-.001f,"Social approach entered peer body");
                    Call(actor,"UpdateRoamingCompanion",39f/60f);Check(Get(actor,"roamingCompanion")!=null,"Social follow ended early");
                    Call(actor,"UpdateRoamingCompanion",2f/60f);Check(Get(actor,"roamingCompanion")==null,"Social follow failed to end");Clear();
                }
                {
                    var actor=Create(start,7);var peer=Create(start+Vector3.right*2,9);
                    for(int i=0;i<74;i++)Call(actor,"ChooseRoamingState",1f/60f);
                    Check(Get(actor,"roamingCompanion")!=null,"Capture cleanup precondition: social peer");
                    Check(actor.BeginCaptureAttempt(),"Capture transition rejected");
                    Check(Get(actor,"roamingCompanion")==null,"Capture retained stale social peer");Clear();
                }
                Debug.Log("[Wildlife][Roaming][PASS] "+checks+" actual Agent assertions: native seeded idle decisions/goals, slow/fast/status displacement, fatigue, food speed and social follow. Navigation steering remains the documented 3D adaptation.");
            }
            finally
            {
                Clear(); foreach(var a in live) if(a!=null&&a.isActiveAndEnabled)area.Register(a);Time.timeScale=timeScale;EditorApplication.isPaused=paused;
            }
        }
    }
}
