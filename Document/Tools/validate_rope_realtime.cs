// Historical NDS-balance test. Current balance validation: ProjectZ > Wildlife > Validate Rope Capture / Validate Rope Integration Audit (Play Mode).
// Run from the repository root while HuntingGround is in Play mode:
// unity command 'script eval' --file ../Document/Tools/validate_rope_realtime.cs --json
// Queues a virtual mouse through the normal player loop; never calls InputSystem.Update.
var input=UnityEngine.Object.FindFirstObjectByType<ProjectZ.MapEdit.HuntingCaptureInput>();
var capture=input.GetComponent<ProjectZ.MapEdit.HuntingRopeCapture>(); var camera=input.targetCamera;
var navigation=camera.GetComponent<ProjectZ.MapEdit.HuntingCameraController>();
var clock=UnityEngine.Object.FindFirstObjectByType<ProjectZ.MapEdit.HuntingDayNightCycle>();
var spawner=UnityEngine.Object.FindFirstObjectByType<ProjectZ.MapEdit.HuntingWildlifeSpawner>();
var originals=input.area.Animals.ToArray(); var position=camera.transform.position; var zoom=camera.orthographicSize;
var hour=clock.hour; var running=clock.timeRunning; var nav=navigation.enabled; var tool=capture.tool; var scale=UnityEngine.Time.timeScale;
var grade=capture.ropeGrade; int recordsBefore=capture.Collected.Count;
System.IO.Directory.CreateDirectory("../Document/Media");
System.IO.Directory.CreateDirectory("../Document/Validation");
foreach(var a in originals) input.area.Unregister(a);
clock.hour=22; clock.timeRunning=false; navigation.enabled=false; UnityEngine.Time.timeScale=1;
var spawn=input.area.GetSpawnPoints(ProjectZ.MapEdit.WildlifeHabitat.Land).OrderByDescending(p=>input.area.Refuges.Min(r=>(r.point-p).sqrMagnitude)).First();
var flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
var animal=(ProjectZ.MapEdit.HuntingWildlifeAgent)typeof(ProjectZ.MapEdit.Editor.HuntingRopeValidation).GetMethod("Create",flags).Invoke(null,new object[]{spawner,spawn,ProjectZ.MapEdit.WildlifeHabitat.Land,"Rabbit"});
animal.moveSpeed=.08f; var target=animal.GetComponent<ProjectZ.MapEdit.HuntingCaptureTarget>();
camera.orthographicSize=9; camera.transform.position=spawn+UnityEngine.Vector3.up*.7f-camera.transform.forward*30;
capture.SelectTool(ProjectZ.MapEdit.HuntingCaptureTool.Rope);capture.ropeGrade=ProjectZ.MapEdit.NdsRopeGrade.DigiAlpha;
input.TryScreenBounds(animal,out var initialBounds,out _);
var path=ProjectZ.MapEdit.Editor.HuntingRopeGestureValidation.Shape(initialBounds.center,new UnityEngine.Vector2(120,90),325,35,true,true);
var mouse=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
int step=-1,phase=0; float began=UnityEngine.Time.time,wornHp=0;
var dragStart=UnityEngine.Vector3.zero;
var checks=new System.Collections.Generic.List<string>();
double next=UnityEditor.EditorApplication.timeSinceStartup+.5;
UnityEditor.EditorApplication.CallbackFunction callback=null;
System.Func<float,UnityEngine.Vector2> pullPoint=distance=>input.ProjectCapturePoint(
    animal.SurfacePosition+camera.transform.right*capture.WorldDistance(distance));
System.Action<UnityEngine.Vector2,bool> queue=(p,down)=>{
    mouse.MakeCurrent(); UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,new UnityEngine.InputSystem.LowLevel.MouseState{position=p,buttons=(ushort)(down?1:0)});
};
System.Action cleanup=()=>{
    UnityEditor.EditorApplication.update-=callback;
    UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse); input.CancelPointer(); capture.ReleaseRope(); capture.SelectTool(tool); capture.ropeGrade=grade;
    var records=(System.Collections.Generic.List<ProjectZ.MapEdit.HuntingRopeCapture.CaptureRecord>)typeof(ProjectZ.MapEdit.HuntingRopeCapture).GetField("collected",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(capture);
    records.RemoveRange(recordsBefore,records.Count-recordsBefore);
    if(animal!=null)UnityEngine.Object.DestroyImmediate(animal.gameObject);
    foreach(var a in originals)if(a!=null)input.area.Register(a);
    camera.transform.position=position;camera.orthographicSize=zoom;clock.hour=hour;clock.timeRunning=running;navigation.enabled=nav;UnityEngine.Time.timeScale=scale;
};
callback=()=>{
    if(!UnityEditor.EditorApplication.isPlaying){cleanup();return;}
    if(UnityEditor.EditorApplication.timeSinceStartup<next)return;
    next=UnityEditor.EditorApplication.timeSinceStartup+.025;
    try{
        input.TryScreenBounds(animal,out var rect,out _); var center=rect.center;
        if(phase==0){
            if(step<path.Count){queue(path[System.Math.Max(0,step)],step>=0);step++;return;}
            if(target.IsBound||capture.IsPulling)throw new System.Exception("Circle bound before release");
            checks.Add("PASS: held freehand circle does not enter pulling.");
            queue(path[path.Count-1],false);began=UnityEngine.Time.time;phase=1;return;
        }
        if(phase==1){
            if(UnityEngine.Time.time-began<.7f)return;
            if(!target.IsBound||capture.IsPulling||target.Hp!=100)throw new System.Exception("Circle release failed to preserve marked waiting state");
            checks.Add("PASS: circle release marks the animal; waiting neither pulls nor damages it.");
            UnityEngine.ScreenCapture.CaptureScreenshot("../Document/Media/HuntingRope_NdsMarked.png");
            began=UnityEngine.Time.time;phase=11;return;
        }
        if(phase==11){
            if(UnityEngine.Time.time-began<.1f)return;
            queue(center,true);began=UnityEngine.Time.time;phase=2;return;
        }
        if(phase==2){
            if(UnityEngine.Time.time-began<.1f)return;
            if(!capture.IsPulling)throw new System.Exception("Retouch failed to enter pulling");
            checks.Add("PASS: a separate mouse press on the marked animal starts pulling.");
            dragStart=animal.SurfacePosition;began=UnityEngine.Time.time;phase=3;
        }
        if(phase==3){
            queue(pullPoint(-100),true);
            if(UnityEngine.Time.time-began<.25f)return;
            var displacement=UnityEngine.Vector3.Dot(animal.SurfacePosition-dragStart,-camera.transform.right);
            if(!capture.IsPulling||displacement<=.6f||!target.IsBeingDragged)throw new System.Exception("Strong pull did not move the actual animal toward the pointer: "+displacement);
            checks.Add("PASS: strong pull moves the actual animal left "+displacement.ToString("F2")+" world units in the player loop.");
            UnityEngine.ScreenCapture.CaptureScreenshot("../Document/Media/HuntingRope_NdsDragging.png");
            wornHp=target.Hp;began=UnityEngine.Time.time;phase=4;return;
        }
        if(phase==4){
            queue(pullPoint(-20),true);
            if(UnityEngine.Time.time-began<.7f)return;
            if(!target.IsBound||capture.RopeState.remaining!=360||target.Hp<wornHp-3||target.IsBeingDragged)throw new System.Exception("Slack did not stop dragging and restore durability");
            checks.Add("PASS: slack stops forced movement and restores durability to 360; HP="+target.Hp+".");
            UnityEngine.ScreenCapture.CaptureScreenshot("../Document/Media/HuntingRope_NdsRecovered.png");
            queue(center,false);began=UnityEngine.Time.time;phase=5;return;
        }
        if(phase==5){
            if(UnityEngine.Time.time-began<.2f)return;
            if(!target.IsBound||capture.IsPulling)throw new System.Exception("Grip release removed the enclosure marker");
            queue(center,true);began=UnityEngine.Time.time;phase=6;return;
        }
        if(phase==6){
            if(UnityEngine.Time.time-began<.1f)return;
            if(!capture.IsPulling)throw new System.Exception("Regrab required another circle");
            checks.Add("PASS: releasing and retouching regrabs the animal without another circle.");
            queue(pullPoint(161),false);
            began=UnityEngine.Time.time;phase=12;return;
        }
        if(phase==12){
            if(UnityEngine.Time.time-began<.1f)return;
            if(target.IsBound||capture.IsPulling||target.LastReleaseReason!=ProjectZ.MapEdit.HuntingRopeReleaseReason.Overstretched)
                throw new System.Exception("Real mouse release beyond the distance limit failed to snap");
            checks.Add("PASS: fast outward mouse release beyond the maximum world distance snaps and clears the target marker.");
            UnityEngine.ScreenCapture.CaptureScreenshot("../Document/Media/HuntingRope_NdsBroken.png");
            camera.transform.position=animal.SurfacePosition+UnityEngine.Vector3.up*.7f-camera.transform.forward*30;
            input.TryScreenBounds(animal,out var afterSnapBounds,out _);
            path=ProjectZ.MapEdit.Editor.HuntingRopeGestureValidation.Shape(afterSnapBounds.center,new UnityEngine.Vector2(120,90),325,35,true,true);
            step=-1;phase=13;return;
        }
        if(phase==13){
            if(step<path.Count){queue(path[System.Math.Max(0,step)],step>=0);step++;return;}
            queue(path[path.Count-1],false);began=UnityEngine.Time.time;phase=14;return;
        }
        if(phase==14){
            if(UnityEngine.Time.time-began<.1f)return;
            if(!target.IsBound||capture.IsPulling)throw new System.Exception("Enclosure after break failed");
            checks.Add("PASS: another freehand enclosure marks the target after the break.");
            queue(center,true);began=UnityEngine.Time.time;phase=15;return;
        }
        if(phase==15){
            if(UnityEngine.Time.time-began<.1f)return;
            if(!capture.IsPulling||capture.RopeState.remaining!=360)throw new System.Exception("Fresh rope after break failed");
            checks.Add("PASS: retouch after the new enclosure starts a fresh full-durability grip.");
            step=0;began=UnityEngine.Time.time;phase=7;
        }
        if(phase==7){
            if(UnityEngine.Time.time-began>10)throw new System.Exception("Active pull failed to exhaust the target");
            if(!target.IsBound)throw new System.Exception("Rope unexpectedly snapped: "+capture.Message);
            queue(pullPoint(-(45+step++%6*5)),true);
            if(!target.IsExhausted)return;
            checks.Add("PASS: sustained pulling reaches zero HP.");
            queue(center,false);began=UnityEngine.Time.time;phase=8;return;
        }
        if(phase==8){
            if(UnityEngine.Time.time-began<.15f)return;
            queue(center,true);began=UnityEngine.Time.time;phase=16;return;
        }
        if(phase==16){
            if(UnityEngine.Time.time-began<.1f)return;
            if(!capture.IsPulling)throw new System.Exception("Exhausted target could not be regripped");
            queue(pullPoint(164),true);began=UnityEngine.Time.time;phase=17;return;
        }
        if(phase==17){
            if(UnityEngine.Time.time-began<.1f)return;
            var status=UnityEngine.GameObject.Find("Durability").GetComponent<UnityEngine.UI.Text>();
            if(!target.IsExhausted||target.IsBound||capture.IsPulling
                ||target.LastReleaseReason!=ProjectZ.MapEdit.HuntingRopeReleaseReason.Overstretched
                ||target.LastSnapLength<=capture.RopeBreakDistance||!status.text.StartsWith("ROPE SNAPPED  |  DIST"))
                throw new System.Exception("Exhausted target did not show the distance snap");
            checks.Add("PASS: the exhausted animal shows the distance snap at "+target.LastSnapLength.ToString("F2")+" world units.");
            queue(center,false);began=UnityEngine.Time.time;phase=18;return;
        }
        if(phase==18){
            if(UnityEngine.Time.time-began<.1f)return;
            capture.SelectTool(ProjectZ.MapEdit.HuntingCaptureTool.Hand);queue(center,true);began=UnityEngine.Time.time;phase=9;return;
        }
        if(phase==9){if(UnityEngine.Time.time-began<.1f)return;queue(center,false);began=UnityEngine.Time.time;phase=10;return;}
        if(phase==10){
            if(UnityEngine.Time.time-began<.1f)return;
            if(!target.IsCollected||capture.Collected.Count!=recordsBefore+1)throw new System.Exception("Real hand click did not collect target");
            checks.Add("PASS: HAND collects the exhausted animal exactly once.");
            System.IO.File.WriteAllLines("../Document/Validation/HuntingRope_NdsRealtime_Validation.txt",checks);UnityEngine.Debug.Log("[NDS rope realtime] PASS");cleanup();
        }
    }catch(System.Exception e){System.IO.File.WriteAllText("../Document/Validation/HuntingRope_NdsRealtime_Validation.txt","FAIL: "+e+"\n"+string.Join("\n",checks));cleanup();}
};
UnityEditor.EditorApplication.update+=callback;
return "Scheduled circle, physical dragging, recovery, snap feedback and collection checks.";
