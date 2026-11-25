// Run through Unity MCP eval while HuntingGround is in Play mode.
// Exercises the real player loop; writes Document/Validation/HuntingRope_Hold_Realtime_Validation.txt.

if(!UnityEditor.EditorApplication.isPlaying)throw new System.Exception("Enter Play first.");
var input=UnityEngine.Object.FindFirstObjectByType<ProjectZ.MapEdit.HuntingCaptureInput>();var capture=input.GetComponent<ProjectZ.MapEdit.HuntingRopeCapture>();var camera=input.targetCamera;
var nav=camera.GetComponent<ProjectZ.MapEdit.HuntingCameraController>();var clock=UnityEngine.Object.FindFirstObjectByType<ProjectZ.MapEdit.HuntingDayNightCycle>();
var spawner=UnityEngine.Object.FindFirstObjectByType<ProjectZ.MapEdit.HuntingWildlifeSpawner>();var originals=input.area.Animals.ToArray();
bool paused=UnityEditor.EditorApplication.isPaused,navigation=nav.enabled,running=clock.timeRunning;float hour=clock.hour,size=camera.orthographicSize,scale=UnityEngine.Time.timeScale;var cameraPosition=camera.transform.position;var tool=capture.tool;
input.CancelPointer();capture.ReleaseRope();capture.SelectTool(ProjectZ.MapEdit.HuntingCaptureTool.Rope);nav.enabled=false;clock.timeRunning=false;clock.hour=22;UnityEngine.Time.timeScale=1;
foreach(var a in originals)input.area.Unregister(a);
var start=input.area.GetSpawnPoints(ProjectZ.MapEdit.WildlifeHabitat.Land).OrderByDescending(p=>input.area.Refuges.Min(r=>(r.point-p).sqrMagnitude)).First();
var create=typeof(ProjectZ.MapEdit.Editor.HuntingRopeValidation).GetMethod("Create",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
var actor=(ProjectZ.MapEdit.HuntingWildlifeAgent)create.Invoke(null,new object[]{spawner,start,ProjectZ.MapEdit.WildlifeHabitat.Land,"Rabbit"});
var target=actor.GetComponent<ProjectZ.MapEdit.HuntingCaptureTarget>();var row=ProjectZ.MapEdit.WildlifeTable.Parse(spawner.tableJson.text).Animals["animal_rabbit"];target.Configure(row);actor.moveSpeed=row.Speed;
camera.orthographicSize=5;camera.transform.position=start+UnityEngine.Vector3.up*.7f-camera.transform.forward*30;
var loop=(System.Collections.Generic.List<UnityEngine.Vector2>)typeof(ProjectZ.MapEdit.Editor.HuntingRopeValidation).GetMethod("Loop",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{input,actor});
var touch=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Touchscreen>();
System.Action<UnityEngine.Vector2,UnityEngine.InputSystem.TouchPhase> queue=(p,phase)=>UnityEngine.InputSystem.InputSystem.QueueStateEvent(touch,new UnityEngine.InputSystem.LowLevel.TouchState{touchId=1,position=p,phase=phase});
int point=-1,state=0,observedFrames=0;float heldAt=0;double began=UnityEditor.EditorApplication.timeSinceStartup,next=began+.2;UnityEngine.Vector2 fixedPoint=default;
UnityEditor.EditorApplication.CallbackFunction callback=null;
System.Action cleanup=()=>{
 UnityEditor.EditorApplication.update-=callback;
 UnityEngine.InputSystem.InputSystem.RemoveDevice(touch);
 if(input!=null){input.CancelPointer();capture.ReleaseRope();capture.SelectTool(tool);}
 if(actor!=null)UnityEngine.Object.DestroyImmediate(actor.gameObject);
 foreach(var a in originals)if(a!=null)input.area.Register(a);
 if(camera!=null){camera.transform.position=cameraPosition;camera.orthographicSize=size;nav.enabled=navigation;}
 if(clock!=null){clock.hour=hour;clock.timeRunning=running;}UnityEngine.Time.timeScale=scale;UnityEditor.EditorApplication.isPaused=paused;
};
callback=()=>{
 try{
  double now=UnityEditor.EditorApplication.timeSinceStartup;if(now-began>40)throw new System.Exception("Realtime hold timed out.");
  if(!UnityEditor.EditorApplication.isPlaying)throw new System.Exception("Play interrupted during validation.");
  if(now<next)return;next=now+.02;
  if(state==0){
   point++;if(point<loop.Count){queue(loop[point],point==0?UnityEngine.InputSystem.TouchPhase.Began:UnityEngine.InputSystem.TouchPhase.Moved);return;}
   queue(loop[loop.Count-1],UnityEngine.InputSystem.TouchPhase.Ended);state=1;next=now+.2;return;
  }
  if(state==1){
   if(!target.IsBound)throw new System.Exception("Actual touch circle did not mark rabbit.");
   input.TryScreenBounds(actor,out var bounds,out _);fixedPoint=bounds.center;queue(fixedPoint,UnityEngine.InputSystem.TouchPhase.Began);state=2;next=now+.15;heldAt=UnityEngine.Time.time;return;
  }
  if(target.Hp!=target.maxHp || target.IsBeingDragged)throw new System.Exception("Fixed touch caused damage or forced movement.");
  observedFrames++;
  if(target.IsBound){if(!capture.IsPulling)throw new System.Exception("Fixed touch lost grip.");queue(fixedPoint,UnityEngine.InputSystem.TouchPhase.Moved);return;}
  var reason=target.LastReleaseReason;
  if(reason!=ProjectZ.MapEdit.HuntingRopeReleaseReason.Overstretched && reason!=ProjectZ.MapEdit.HuntingRopeReleaseReason.DurabilityDepleted && reason!=ProjectZ.MapEdit.HuntingRopeReleaseReason.Escaped)throw new System.Exception("Unexpected hold end: "+reason);
  string report="PASS: Real player-loop touch input; freehand circle -> release -> retouch -> fixed position.\nHP="+target.Hp+"/"+target.maxHp+"; reason="+reason+"; seconds="+(UnityEngine.Time.time-heldAt).ToString("F3")+"; observed samples="+observedFrames+".\nNo manual Tick or InputSystem.Update calls. No automatic damage or forced dragging.\n";
  System.IO.File.WriteAllText("../Document/Validation/HuntingRope_Hold_Realtime_Validation.txt",report);UnityEngine.Debug.Log("[Rope hold realtime] "+report);cleanup();
 }catch(System.Exception e){System.IO.File.WriteAllText("../Document/Validation/HuntingRope_Hold_Realtime_Validation.txt","FAIL: "+e);cleanup();}
};
UnityEditor.EditorApplication.update+=callback;UnityEditor.EditorApplication.isPaused=false;return "Scheduled actual player-loop stationary touch regression.";

