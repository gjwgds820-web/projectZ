using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    /// <summary>Original event46 state branches and bounded native timer/status contract regression.
    /// NdsGunStates_2026-11-26.json records the independent ROM instruction oracle and its limits.
    /// Direct Hit isolates the handler. GunKit.Fire cases execute its real aim/ammo/payload
    /// path and actor dispatch, with input phase injected explicitly; global raw-pointer ->
    /// post-loadout controller scheduling is covered by the coordinator fixture.</summary>
    public static class HuntingNativeGunStateValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static object Call(object target, string name, params object[] args)
            => target.GetType().GetMethods(Private).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);
        static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);
        static void Put(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        static bool Hit(HuntingGunKit kit, HuntingCaptureTarget target, HuntingGunId gun)
            => (bool)Call(kit, "ApplyHit", target, gun);
        // Use the complete native actor wrapper: FSM, common, then parent timer.
        // Direct ApplyHit is deliberately before any parent phase; real Fire is queued.
        static void TickStop(HuntingWildlifeAgent actor, float dt) => HuntingRopeValidation.Step(actor, dt);
        // Explicit narrow helper oracle: excludes unrelated roam/poison/common RNG.
        // Whole-frame event expiry is separately checked through real Fire and Step.
        static void TickStatusBoundary(HuntingWildlifeAgent actor, int ticks)
        {
            for(int i=0;i<ticks;i++)
            { Call(actor,"TickGunFollowup",1f/60); Call(actor,"TickNativeParentCounters"); }
        }
        static bool Queue(HuntingWildlifeAgent actor, int code, Action apply) => (bool)Call(actor, "QueueNativeActorEvent", code, apply);
        static Vector2 FindAim(HuntingCaptureInput input)
        {
            var rect = input.targetCamera.pixelRect;
            for (int y = 2; y < 19; y++) for (int x = 2; x < 19; x++)
            {
                var point = new Vector2(rect.xMin + rect.width*x/20f, rect.yMin + rect.height*y/20f);
                if (!input.IsOverUI(point)) return point;
            }
            throw new InvalidOperationException("No unobstructed gun aim point.");
        }
        static int Remaining(HuntingWildlifeAgent actor) => Field<int>(actor, "nativeShotTicksRemaining");
        // Render-sized calls exercise the production native carry. A 30fps render
        // contains two native updates; the other rates reach one update here.
        static int BoundaryRender(HuntingWildlifeAgent actor, int fps)
        {
            int frames=(int)Math.Ceiling(fps/60d);
            for(int i=0;i<frames;i++) TickStop(actor,1f/fps);
            return (int)Math.Floor(frames*60d/fps+1e-7);
        }
        static object FieldItem(HuntingFieldItemKind kind)
        {
            var type=typeof(HuntingFieldGear).GetNestedType("PlacedItem",BindingFlags.NonPublic);
            var item=Activator.CreateInstance(type,true);
            type.GetField("kind").SetValue(item,kind); return item;
        }


        [MenuItem("Tools/Project Z/Wildlife/Validate Native Gun State Dispatch (Play Mode)")]
        public static void ValidateMenu() => ValidatePlay();
        public static int ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play and start a hunt first.");
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var input = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            var clock = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (spawner == null || input == null || clock == null) throw new InvalidOperationException("Hunting scene required.");
            var capture = input.GetComponent<HuntingRopeCapture>();
            using var scope = new HuntingLoadoutValidationScope(capture);
            var area = spawner.area;
            var originals = area.Animals.ToArray();
            var point = area.GetSpawnPoints(WildlifeHabitat.Land).First(p => area.IsSegmentSafe(p, p));
            bool paused = EditorApplication.isPaused, running = clock.timeRunning;
            float scale = Time.timeScale, hour = clock.hour, padding = input.pickPaddingPixels;
            HuntingWildlifeAgent actor = null;
            int checks = 0;
            void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); checks++; }
            HuntingCaptureTarget Fresh()
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                actor = HuntingRopeValidation.Create(spawner, point, WildlifeHabitat.Land, "Rabbit");
                var t = actor.GetComponent<HuntingCaptureTarget>();
                t.gunResistanceClass = t.sleepResistanceClass = t.stunResistanceClass = 1;
                return t;
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1; clock.hour = 12; clock.timeRunning = false;
                foreach (var original in originals) area.Unregister(original);
                var kit = new HuntingGunKit(100);
                // States 1/2/3/4/5/8/9/13/17/18/19 dispatch event46 to the same native helper.
                // Hidden and collected are adapter visibility/availability guards outside that state table.
                foreach (string state in new[] { "normal", "natural_rest", "field_stun", "magnet", "rope_marked", "rope_dragged", "light", "spark", "trap_approach", "trap_held", "hp0", "hidden", "collected" })
                {
                    var target = Fresh();
                    bool accepted = state != "spark" && state != "trap_approach" && state != "trap_held" && state != "hp0" && state != "hidden" && state != "collected";
                    switch (state)
                    {
                        case "natural_rest": HuntingRopeValidation.BeginNaturalRest(actor); Check(actor.IsSleeping, state + ": prepared"); break;
                        case "field_stun": Check(actor.ApplyFieldStun(4), state + ": prepared"); break;
                        case "magnet": Check((bool)Call(actor, "RefreshNativeWireHold", 4f), state + ": prepared"); break;
                        case "rope_marked": case "rope_dragged":
                            Check(target.Bind(capture), state + ": bound");
                            if (state == "rope_dragged") target.SetRopeDragging(true);
                            break;
                        case "light": Check((bool)Call(actor, "ApplySupportLure", point + Vector3.right * 2, 4f, true), state + ": prepared"); break;
                        case "spark": Check((bool)Call(actor, "ApplyNativeSparkShock"), state + ": prepared"); break;
                        case "trap_approach": Check((bool)Call(target, "TryApproachCaptureTrap", point + Vector3.right * 3), state + ": prepared"); break;
                        case "trap_held": Check((bool)Call(target, "TryHoldInCaptureTrap"), state + ": prepared"); break;
                        case "hp0":
                            target.ApplyFieldDamage(target.maxHp * 2);
                            for(int i=0;i<120 && !target.IsReadyForCollection;i++) TickStop(actor,1f/60);
                            Check(target.IsReadyForCollection,state+": native READY transition prepared"); break;
                        case "hidden": Put(actor, "currentRefuge", area.Refuges.First()); Call(actor, "EnterHidden"); Check(actor.IsHidden, state + ": prepared"); break;
                        case "collected":
                            target.ApplyFieldDamage(target.maxHp * 2);
                            for(int i=0;i<120 && !target.IsReadyForCollection;i++) TickStop(actor,1f/60);
                            Check(target.Collect(), state + ": prepared"); break;
                    }
                    float hp = target.Hp;
                    bool previousPending = Field<bool>(actor, "pendingNativeStunRoll");
                    Call(actor, "SetNativeRandom", new NdsHuntingRandom(31));
                    Check(Hit(kit, target, HuntingGunId.StunAlpha) == accepted, state + ": native event46 acceptance");
                    Check(target.Hp == hp, state + ": gun preserves HP");
                    if (accepted)
                    {
                        Check(actor.IsShotStopped && !actor.IsFieldStunned && !actor.IsFieldHeld && !actor.IsSleeping,
                            state + ": enters shot stop, replacing previous movement constraint");
                        if (state.StartsWith("rope_")) Check(target.IsBound, state + ": persistent rope mark retained");
                        TickStop(actor, 61f/60);
                        Check(!actor.IsShotStopped && actor.IsFieldStunned, state + ": deferred stun begins, also while rope marked");
                    }
                    else
                    {
                        Check(!actor.IsShotStopped && Field<bool>(actor, "pendingNativeStunRoll") == previousPending,
                            state + ": rejection preserves prior pending outcome");
                        var expected = new NdsHuntingRandom(31);
                        Check((int)Call(actor, "RollNativeRaw", 178) == expected.NextRaw(178)
                            && (int)Call(actor, "RollNativeRaw", 179) == expected.NextRaw(179)
                            && (int)Call(actor, "RollNativeScaled", 32767) == expected.NextScaled(32767), state + ": rejection consumes no native RNG");
                    }
                }
                {
                    var target = Fresh();
                    Canvas.ForceUpdateCanvases();
                    var aim = FindAim(input); input.pickPaddingPixels = 100000;
                    var fireKit = new HuntingGunKit(10); fireKit.Select(HuntingGunId.HandAlpha);
                    double now = Time.timeAsDouble;
                    var result = fireKit.Fire(input, aim, now);
                    Check(result.Fired && result.Target == target && !actor.IsShotStopped
                        && Field<int>(actor, "pendingNativeActorEventCode") == 46,
                        "Actual Fire queues event46 without applying a fake immediate stop");
                    TickStop(actor, 1f/120);
                    Check(!actor.IsShotStopped, "Half-native-tick input remains queued");
                    TickStop(actor, 1f/120);
                    Check(Remaining(actor) == 59, "Queued Fire enters60 then the same update parent phase decrements to59");
                    TickStop(actor, 59f/60);
                    Check(Remaining(actor) == 0 && actor.IsShotStopped, "The parent timer reaches0 while logical state9 remains until next FSM phase");
                    Check(fireKit.Fire(input, aim, now+2).Fired, "Second real trigger on expiry boundary spends cartridge");
                    TickStop(actor, 1f/60);
                    Check(!actor.IsShotStopped && actor.IsFastWalking
                        && Field<int>(actor, "pendingNativeActorEventCode") == -1,
                        "State9 expiry beats simultaneous event46 and consumes it without restarting");
                    Check(fireKit.Fire(input, aim, now+4).Fired, "Later real trigger accepted for next native tick");
                    TickStop(actor, 1f/60);
                    Check(Remaining(actor) == 59, "Next-tick46 enters fresh60 then the parent phase decrements it");
                    input.pickPaddingPixels = padding;
                }
                {
                    var target = Fresh();
                    Check(Queue(actor, 46, () => Hit(kit,target,HuntingGunId.SleepAlpha)), "First event46 queued");
                    Check(!Queue(actor, 46, () => Hit(kit,target,HuntingGunId.StunAlpha)), "Equal event46 keeps first payload");
                    Check(!actor.IsShotStopped, "Enqueue itself does not mutate actor status");
                    TickStop(actor, 1f/60);
                    Check(actor.IsShotStopped && !Field<bool>(actor,"pendingNativeStunRoll")
                        && actor.FatigueTicks == 8*(actor.FatigueMaximumTicks/10), "First sleep payload survives later equal-code stun");
                    TickStop(actor, 61f/60);
                    Check(!actor.IsFieldStunned, "Rejected equal payload cannot leave a deferred stun");
                    int source = 0;
                    Check(Queue(actor,46,()=>Hit(kit,target,HuntingGunId.StunAlpha))
                        && Queue(actor,53,()=>source=53) && Queue(actor,58,()=>source=58)
                        && !Queue(actor,55,()=>source=55) && !Queue(actor,58,()=>source=59),
                        "Actor slot preserves highest code and first equal-code source");
                    TickStop(actor,1f/60);
                    Check(source==58 && !actor.IsShotStopped, "Higher field slot suppresses pending gun before callback-specific range tests");
                }
                // Iteration8: original NdsActorEventMatrix records precedence, rather
                // than treating every timer-expiry frame as an unconditional input drop.
                foreach(int boundaryFps in new[]{30,60,120,144})
                {
                    var target=Fresh(); Canvas.ForceUpdateCanvases();
                    var aim=FindAim(input); input.pickPaddingPixels=100000;
                    var fireKit=new HuntingGunKit(10); fireKit.Select(HuntingGunId.StunAlpha);
                    Check(fireKit.Fire(input,aim,Time.timeAsDouble).Fired,"State9 mark boundary starts through real Fire");
                    TickStop(actor,1f/60); TickStop(actor,59f/60);
                    Check(actor.IsShotStopped && Remaining(actor)==0 && Field<bool>(actor,"pendingNativeStunRoll"),
                        "State9 logical stop survives parent countdown0 with pending stun");
                    Check(target.QueueNativeEnclosure(capture),"Real enclosure API queues35 on state9 expiry boundary");
                    BoundaryRender(actor,boundaryFps);
                    Check(target.IsBound && actor.IsNativeTouchReacting && !actor.IsShotStopped
                        && !actor.IsFieldStunned && !Field<bool>(actor,"pendingNativeStunRoll"),
                        "State9 handles35 before expiry, enters6 and replaces the previous gun outcome");
                    input.pickPaddingPixels=padding;
                }
                foreach(int boundaryFps in new[]{30,60,120,144})
                foreach(bool lastSleepTick in new[]{false,true})
                foreach(HuntingGunId gun in new[]{HuntingGunId.HandAlpha,HuntingGunId.SleepAlpha,HuntingGunId.StunAlpha})
                {
                    var target=Fresh(); HuntingRopeValidation.BeginNaturalRest(actor);
                    Check(actor.IsSleeping && actor.FatigueTicks>7*(actor.FatigueMaximumTicks/10),"Natural state4 begins above70% fatigue");
                    if(lastSleepTick)
                        typeof(NdsWildlifeFatigue).GetProperty(nameof(NdsWildlifeFatigue.RestTicksRemaining))
                            .SetValue(Field<NdsWildlifeFatigue>(actor,"fatigue"),1);
                    Canvas.ForceUpdateCanvases(); var aim=FindAim(input); input.pickPaddingPixels=100000;
                    var fireKit=new HuntingGunKit(10); fireKit.Select(gun);
                    Check(fireKit.Fire(input,aim,Time.timeAsDouble).Fired,"Natural-rest real Fire queues46: "+gun);
                    BoundaryRender(actor,boundaryFps);
                    Check(actor.IsShotStopped && !actor.IsSleeping && actor.FatigueTicks==7*(actor.FatigueMaximumTicks/10),
                        "State4 handles46 before sleep-counter expiry and caps fatigue70% after the gun helper: "+gun+" last="+lastSleepTick);
                    input.pickPaddingPixels=padding;
                }
                foreach(int boundaryFps in new[]{30,60,120,144})
                {
                    var target=Fresh(); HuntingRopeValidation.BeginNaturalRest(actor); int before=actor.FatigueTicks;
                    Check(target.QueueNativeEnclosure(capture),"Natural-rest mark queues35"); BoundaryRender(actor,boundaryFps);
                    Check(target.IsBound && actor.IsNativeTouchReacting && !actor.IsSleeping && actor.FatigueTicks==before,
                        "State4 event35 enters6 without the70% clamp reserved for disturbance/gear reactions");
                }
                foreach(int boundaryFps in new[]{30,60,120,144})
                foreach(bool hpZero in new[]{false,true}) foreach(int pendingCode in new[]{35,46})
                {
                    var target=Fresh(); Check((bool)Call(actor,"ApplyNativeSparkShock"),"Actual Spark API enters state14");
                    // Direct effect entry is before any parent phase. Thirty complete
                    // updates reduce its parent counter to0, leaving logical state14.
                    TickStop(actor,30f/60);
                    Check(actor.IsFieldShocked && Field<int>(actor,"sparkShockTicks")==0,"Spark countdown0 retains logical state14 until its transition");
                    if(hpZero) Call(target,"ApplyNativeBombDamage",target.maxHp*2);
                    Call(actor,"SetNativeRandom",new NdsHuntingRandom(31));
                    var expected=new NdsHuntingRandom(31); float seconds=expected.NextRaw(178)%10+20;
                    if(pendingCode==35) Check(target.QueueNativeEnclosure(capture),"Spark expiry accepts queued enclosure input for dispatch");
                    else
                    {
                        Canvas.ForceUpdateCanvases(); input.pickPaddingPixels=100000;
                        var fireKit=new HuntingGunKit(10); fireKit.Select(HuntingGunId.StunAlpha);
                        Check(fireKit.Fire(input,FindAim(input),Time.timeAsDouble).Fired,"Spark expiry receives actual Fire46");
                    }
                    int advanced=BoundaryRender(actor,boundaryFps);
                    Check(!actor.IsFieldShocked && actor.IsFieldStunned && !actor.IsShotStopped && !target.IsBound
                        && !actor.IsNativeReadyTransitionActive && !target.IsReadyForCollection,
                        "State14 timer0 chooses17 before HP0 or pending35/46: hp0="+hpZero+" event="+pendingCode);
                    Check(Math.Abs(Field<float>(actor,"fieldStun")-(seconds-(advanced-1)/60f))<.001f
                        && (int)Call(actor,"RollNativeRaw",178)==expected.NextRaw(178)
                        && (int)Call(actor,"RollNativeRaw",179)==expected.NextRaw(179),
                        "Spark expiry consumes only original state17 duration RNG, not rejected input outcome RNG");
                    input.pickPaddingPixels=padding;
                }
                foreach(int boundaryFps in new[]{30,60,120,144})
                foreach(int pendingCode in new[]{35,46,53,55,58})
                {
                    var target=Fresh(); Check((bool)Call(actor,"ApplyNativeSparkShock"),"HP0 boundary enters active Spark14");
                    Call(target,"ApplyNativeBombDamage",target.maxHp*2); int callbacks=0;
                    if(pendingCode==35) Check(target.QueueNativeEnclosure(capture),"HP0 Spark queues real35");
                    else if(pendingCode==46)
                    {
                        Canvas.ForceUpdateCanvases(); input.pickPaddingPixels=100000;
                        var fireKit=new HuntingGunKit(10); fireKit.Select(HuntingGunId.StunAlpha);
                        Check(fireKit.Fire(input,FindAim(input),Time.timeAsDouble).Fired,"HP0 Spark receives real Fire46");
                    }
                    else Check(Queue(actor,pendingCode,()=>callbacks++),"HP0 Spark queues field-dispatch probe"+pendingCode);
                    BoundaryRender(actor,boundaryFps);
                    Check(!actor.IsFieldShocked && actor.IsNativeReadyTransitionActive && !actor.IsFieldStunned
                        && !actor.IsShotStopped && !target.IsBound && !target.IsReadyForCollection && callbacks==0,
                        "State14 positive-timer HP0 enters10 before pending input"+pendingCode);
                    input.pickPaddingPixels=padding;
                }
                // Source9: final-counter receipt is observed before executing the
                // real production payload. This detects pre-expiry bugs even when
                // an input would happen to produce the same state from idle.
                foreach(int boundaryFps in new[]{30,60,120,144})
                foreach(int state in new[]{17,19})
                {
                    int NativeState() => (int)typeof(HuntingWildlifeAgent)
                        .GetProperty("NativeInteractionState",Private).GetValue(actor);
                    HuntingCaptureTarget PrepareCounter()
                    {
                        var t=Fresh();
                        if(state==17)
                        {
                            Check((bool)Call(actor,"ApplyNativeBombStun"),"Native state17 entry prepares");
                            Put(actor,"fieldStun",1f/60); // Isolate only the native final counter.
                        }
                        else
                        {
                            Check((bool)Call(actor,"ApplySupportLure",point,10f,true),"Light counter1 prepares source");
                            Put(actor,"lightRestTicks",1); Put(actor,"lightDestinationPending",true);
                            Call(actor,"SetNativeLightSourceActive",true);
                        }
                        Check(NativeState()==state,"Native counter1 state prepared "+state);
                        Call(actor,"SetNativeRandom",new NdsHuntingRandom(31));
                        return t;
                    }
                    int[] Snapshot()
                    {
                        return new[]{NativeState(),actor.FatigueTicks,actor.IsFieldLured?1:0,actor.IsLightLured?1:0,
                            actor.IsNativeRetreating?1:0,Field<int>(actor,"lightRestTicks"),Field<int>(actor,"pendingNativeActorEventCode"),
                            (int)Call(actor,"RollNativeRaw",178),(int)Call(actor,"RollNativeRaw",179),(int)Call(actor,"RollNativeScaled",32767)};
                    }
                    PrepareCounter(); int baselineFatigue=actor.FatigueTicks;
                    BoundaryRender(actor,boundaryFps); var baseline=Snapshot();
                    if(boundaryFps!=30)
                        Check(baseline[0]==1 && actor.FatigueTicks==baselineFatigue+1,
                            "Counter expiry enters idle/update+1 fatigue before any next idle transition: state"+state+" fps"+boundaryFps);
                    foreach(int code in new[]{16,17,19,35,37,46,53,54,55,56,58})
                    {
                        var target=PrepareCounter(); int observed=-1;
                        var gearObject=new GameObject("NativeCounterDispatchFixture") { hideFlags=HideFlags.HideAndDontSave };
                        try
                        {
                            var gear=gearObject.AddComponent<HuntingFieldGear>(); Put(gear,"area",area);
                            if(code==16) Check((bool)Call(actor,"QueueNativeDisturbance",point,2),"Queue real disturbance16");
                            else if(code==17 || code==19 || code==37) Check((bool)Call(actor,"QueueNativeRopeReaction",code),"Queue real rope reaction"+code);
                            else if(code==35) Check(target.QueueNativeEnclosure(capture),"Queue real enclosure35");
                            else if(code==46)
                            {
                                Canvas.ForceUpdateCanvases(); input.pickPaddingPixels=100000;
                                var fireKit=new HuntingGunKit(10); fireKit.Select(HuntingGunId.StunAlpha);
                                Check(fireKit.Fire(input,FindAim(input),Time.timeAsDouble).Fired,"Counter1 actual Fire46");
                            }
                            else if(code==54 || code==56)
                            {
                                bool light=code==56;
                                Call(gear,"EmitSupport",FieldItem(light?HuntingFieldItemKind.LightAlpha:HuntingFieldItemKind.DecoyEV),light,point);
                            }
                            else Call(gear,"ApplyBombEvent",FieldItem(code==53?HuntingFieldItemKind.BlastTrap:
                                code==55?HuntingFieldItemKind.FlashBomb:HuntingFieldItemKind.StunTrap),code,point);
                            Check(Field<int>(actor,"pendingNativeActorEventCode")==code,"Production producer queued code"+code);
                            var payload=Field<Action>(actor,"pendingNativeActorEvent");
                            Put(actor,"pendingNativeActorEvent",(Action)(()=>{observed=NativeState();payload();}));
                            BoundaryRender(actor,boundaryFps);
                            Check(Field<int>(actor,"pendingNativeActorEventCode")==-1,"Counter1 consumes event slot");
                            if(state==17 && (code==54 || code==56)) Check(observed==-1,"State17 ignores unsupported support before callback");
                            else Check(observed==state,"Receipt sees original state"+state+" before counter expiry; event"+code+" fps"+boundaryFps);
                            if(code==16 || code==54 || code==56)
                                Check(Snapshot().SequenceEqual(baseline),"Ignored input preserves baseline state/fatigue/lure/RNG: state"+state+" code"+code+" fps"+boundaryFps);
                            else if(code==17 || code==19 || code==35 || code==37)
                                Check(actor.IsNativeTouchReacting && !actor.IsFieldStunned,"Accepted rope/mark input enters6 before timer expiry");
                            else if(code==46) Check(actor.IsShotStopped && !actor.IsFieldStunned,"Accepted46 enters9 before counter expiry");
                            else if(code==53) Check(actor.IsNativeBombReacting && !actor.IsFieldStunned,"Accepted53 enters15 before counter expiry");
                            else if(code==58) Check(actor.IsFieldStunned && Field<float>(actor,"fieldStun")>19,"Accepted58 replaces old1tick stun with full new duration");
                            else Check(!actor.IsFieldStunned,"Accepted55 cancels the old stun outcome");
                        }
                        finally { UnityEngine.Object.DestroyImmediate(gearObject); input.pickPaddingPixels=padding; }
                    }
                }
                foreach (int fps in new[] { 30, 60, 120, 144 })
                {
                    var target = Fresh();
                    Check(Hit(kit, target, HuntingGunId.HandAlpha), fps + "fps initial shot");
                    for (int frame = 0; frame < fps - 1; frame++) HuntingRopeValidation.Step(actor, 1f / fps);
                    Check(actor.IsShotStopped, fps + "fps does not expire one frame early");
                    HuntingRopeValidation.Step(actor, 1f / fps);
                    Check(actor.IsShotStopped && Remaining(actor)==0, fps+"fps reaches parent timer0 after60 updates, before FSM expiry");
                    HuntingRopeValidation.Step(actor,1f/60);
                    Check(!actor.IsShotStopped && !actor.IsCaptureAttemptActive && actor.IsFastWalking,
                        fps + "fps next FSM tick expires direct pre-parent hit into ordinary fast walk");
                }
                {
                    var target = Fresh();
                    Check(Hit(kit, target, HuntingGunId.HandAlpha), "repeat starts at60");
                    TickStop(actor, .5f);
                    Check(Remaining(actor) == 30, "remaining timer falls to30 while accumulated setting stays60");
                    Check(Hit(kit, target, HuntingGunId.HandAlpha) && Remaining(actor) == 120,
                        "repeat resets to cumulative120, not remaining30+60=90");
                    for (int i = 0; i < 20; i++) Hit(kit, target, HuntingGunId.HandAlpha);
                    Check(Remaining(actor) == 900, "repeated stop caps at900 ticks");
                    TickStop(actor, 899f / 60);
                    Check(Remaining(actor) == 1, "one tick before native expiry");
                    TickStop(actor, 1f / 60);
                    Check(actor.IsShotStopped && Remaining(actor)==0,"Last parent decrement does not pre-run the following FSM expiry");
                    TickStop(actor, 1f / 60);
                    Check(!actor.IsShotStopped && actor.IsFastWalking, "expiry clears accumulator and selects normal fast walk");
                    Check(Hit(kit, target, HuntingGunId.HandAlpha) && Remaining(actor) == 60,
                        "a subsequently dispatched hit starts a new accumulation after expiry");
                }
                foreach (int cls in new[] { 0, 1, 2, 3 })
                    foreach (int seed in new[] { 1, 2, 7, 31 })
                        foreach (bool sleep in new[] { false, true })
                        {
                            var target = Fresh(); target.sleepResistanceClass = target.stunResistanceClass = cls;
                            int fatigueBefore = actor.FatigueTicks;
                            Call(actor, "SetNativeRandom", new NdsHuntingRandom(seed));
                            var expected = new NdsHuntingRandom(seed);
                            bool applies = cls < 2 || cls == 2 && expected.NextRaw(sleep ? 178 : 179) % 2 == 0;
                            Check(Hit(kit, target, sleep ? HuntingGunId.SleepAlpha : HuntingGunId.StunAlpha),
                                $"class{cls} seed{seed} sleep{sleep}: shot always accepted");
                            Check(actor.FatigueTicks == (sleep && applies ? 8 * (actor.FatigueMaximumTicks / 10) : fatigueBefore),
                                $"class{cls} seed{seed} sleep{sleep}: native fatigue outcome");
                            float seconds = !sleep && applies ? expected.NextRaw(178) % 10 + 20 : 0;
                            TickStatusBoundary(actor,61);
                            Check(actor.IsFieldStunned == (!sleep && applies) && Math.Abs(Field<float>(actor, "fieldStun") - seconds) < .001f,
                                $"class{cls} seed{seed} sleep{sleep}: original outcome and delayed20..29second roll");
                            Check((int)Call(actor, "RollNativeRaw", 178) == expected.NextRaw(178)
                                && (int)Call(actor, "RollNativeRaw", 179) == expected.NextRaw(179),
                                $"class{cls} seed{seed} sleep{sleep}: exact status RNG stream consumption");
                        }
                foreach (HuntingGunId final in new[] { HuntingGunId.SleepAlpha, HuntingGunId.HandAlpha, HuntingGunId.StunAlpha })
                {
                    var target = Fresh();
                    Check(Hit(kit, target, HuntingGunId.StunAlpha), "overwrite initial stun queued");
                    Check(Hit(kit, target, HuntingGunId.SleepAlpha), "stun to sleep accepted");
                    target.sleepResistanceClass = 3; // A resisted later sleep still replaces the previous pending outcome.
                    Check(Hit(kit, target, final), "latest accepted gun replaces pending effect");
                    TickStop(actor, 181f/60);
                    Check(actor.IsFieldStunned == (final == HuntingGunId.StunAlpha)
                        && actor.IsFastWalking == (final == HuntingGunId.HandAlpha), "latest outcome wins without union/max");
                }
                // Source12: all12 vectors from NdsReadyRopeEvents_2026-11-26.json.
                // The independent oracle executes the complete original parent FSM,
                // actual mode2 movement and HP helper0x0210F888 (not a visual stub).
                // Initial state/HP/timer/zero inertia are controlled; receipt runs
                // the real queued payload through one complete Agent native tick.
                foreach(var vector in new (int state,int timer,int hp,int code,int next,int afterHp,bool moves)[]{
                    (10,1,0,17,10,0,false),
                    (10,1,0,20,10,0,false), (10,0,0,17,11,0,false), (10,0,0,20,11,0,false),
                    (11,0,0,17,11,0,true), (11,0,0,20,11,0,false),
                    (11,0,499,17,11,498,true), (11,0,499,20,11,499,false),
                    (11,0,500,17,11,499,true), (11,0,500,20,1,500,false),
                    (11,0,501,17,1,500,false), (11,0,501,20,1,501,false)})
                {
                    var target=Fresh(); string label=$"READY vector state{vector.state} timer{vector.timer} HP{vector.hp} event{vector.code}";
                    Check(target.Bind(capture),label+": mark prepared");
                    target.maxHp=1000;
                    Call(actor,"EnterNativeReadyTransition");
                    if(vector.state==11)
                    {
                        Put(actor,"nativeReadyTicks",0);
                        TickStop(actor,1f/60); // Actual state10 exit and state11 entry.
                    }
                    else
                    {
                        Put(actor,"nativeReadyTicks",vector.timer);
                        var recoil=Field<NdsRopeRecoil>(actor,"ropeRecoil");
                        int x=(int)Call(actor,"ToBombQ12",actor.SurfacePosition.x);
                        int z=(int)Call(actor,"ToBombQ12",actor.SurfacePosition.z);
                        recoil.Begin(x,z,x,z); // Original vector fixture starts with zero inertia.
                    }
                    Put(target,"<Hp>k__BackingField",(float)vector.hp);
                    Put(target,"recoveryElapsed",0d);
                    Vector3 before=actor.SurfacePosition, requested=before;
                    float stride=3*Field<float>(actor,"nativeWorldUnit");
                    foreach(var direction in new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back})
                    {
                        var candidate=before+direction*stride;
                        if(area.TrySampleSurface(candidate,out var sampled,out _)
                            && Mathf.Abs(sampled.y-before.y)<=area.maxStepHeight
                            && area.IsSegmentSafe(before,sampled) && !(bool)Call(actor,"BlockedByMovement",sampled))
                        { requested=sampled; break; }
                    }
                    Check((requested-before).sqrMagnitude>0,label+": clear3px movement candidate");
                    if(vector.code==17)
                        Check((bool)Call(actor,"QueueNativeRopePull",requested,1f/60),label+": real17 queued");
                    else
                        Check(target.QueueNativeRopeBreak(capture,HuntingRopeReleaseReason.DurabilityDepleted,0),label+": real20 queued");
                    TickStop(actor,1f/60);
                    int actualState=(int)typeof(HuntingWildlifeAgent).GetProperty("NativeInteractionState",Private).GetValue(actor);
                    Check(actualState==vector.next,label+": next state");
                    Check(target.Hp==vector.afterHp,label+": HP1 subtraction precedes recovery threshold");
                    Check(target.NativeReadyFlag==(vector.next==11),label+": READY state flag");
                    Check(target.IsBound,label+": state10/11 do not clear the persistent mark on20");
                    float moved=Vector2.Distance(new Vector2(before.x,before.z),new Vector2(actor.SurfacePosition.x,actor.SurfacePosition.z));
                    Check(Mathf.Abs(moved-(vector.moves?stride:0))<.0001f,label+": mode2 movement only in surviving11");
                    Check(Field<int>(actor,"pendingNativeActorEventCode")==-1,label+": event slot consumed");
                    if(vector.state==11 && vector.code==20 && vector.hp<500)
                    {
                        TickStop(actor,1f/60);
                        Check(target.NativeReadyFlag && target.IsBound,label+": ignored20 preserves READY and mark next tick");
                    }
                }
                Debug.Log($"[Wildlife][NativeGunStates] PASS {checks} checks. ROM handler/timer oracle matched; real GunKit.Fire payload/actor receipt and same-tick expiry checked. Raw-pointer manager scheduling is a separate fixture.");
                return checks;
            }
            finally
            {
                if (actor != null) UnityEngine.Object.DestroyImmediate(actor.gameObject);
                foreach (var original in originals) if (original != null) area.Register(original);
                clock.hour = hour; clock.timeRunning = running; clock.ApplyLighting();
                input.pickPaddingPixels = padding;
                Time.timeScale = scale; EditorApplication.isPaused = paused;
            }
        }
    }
}
