using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Real pointer routing through CaptureInput -> RopeCapture -> FieldGear.
    // Only disposable gear is mutated; original inventory/items/actors are restored.
    public static class HuntingWireGestureValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        [MenuItem("Tools/Project Z/Hunting/Validate Wire Replacement Gesture (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
            var input=UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            if(input==null) throw new InvalidOperationException("Hunting capture input missing.");
            var capture=input.GetComponent<HuntingRopeCapture>();
            using var loadout=new HuntingLoadoutValidationScope(capture,true);
            var area=input.area; var originals=area.Animals.ToArray();
            var clock=UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var camera=input.targetCamera; var nav=camera.GetComponent<HuntingCameraController>();
            var oldPosition=camera.transform.position; float oldSize=camera.orthographicSize,oldScale=Time.timeScale;
            bool oldPaused=EditorApplication.isPaused,oldRunning=clock.timeRunning,oldNavigation=nav.enabled;
            var oldTool=capture.tool; var oldWire=capture.WireKind;var oldGear=capture.FieldGear;
            var gearProperty=typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.FieldGear));
            var fixture=new GameObject("WireGestureFixture") {hideFlags=HideFlags.HideAndDontSave};
            var gear=fixture.AddComponent<HuntingFieldGear>();
            var checks=new List<string>();
            void Check(bool ok,string message) {if(!ok)throw new InvalidOperationException(message);checks.Add(message);}
            void Focus(Vector3 point)
            {
                camera.orthographicSize=8;
                camera.transform.position=point+Vector3.up*.7f-camera.transform.forward*30;
            }
            bool Tap(Vector3 point)
            {
                Vector2 screen=input.ProjectCapturePoint(point);
                Check(camera.pixelRect.Contains(screen) && !input.IsOverUI(screen),"Wire gesture point is inside the unobstructed gameplay view");
                int beforeItems=gear.PlacedCount,beforeStock=gear.Remaining(capture.WireKind);
                input.BeginPointer(screen);bool queued=input.EndPointer(screen);
                Check(gear.PlacedCount==beforeItems && gear.Remaining(capture.WireKind)==beforeStock,
                    "Raw wire input stores intent without early removal, placement or inventory mutation");
                HuntingRopeValidation.StepNativeInput(input);
                return queued && capture.LastPlacement==HuntingFieldPlacementResult.Placed && !capture.IsAimingWire;
            }
            string report=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/HuntingWireGesture_Unity_Validation.json"));
            try
            {
                EditorApplication.isPaused=true;Time.timeScale=1;clock.timeRunning=false;nav.enabled=false;
                input.CancelPointer();capture.ReleaseRope();
                foreach(var actor in originals)area.Unregister(actor);
                gear.Initialize(area,input.curvedWorld,clock);gearProperty.SetValue(capture,gear);
                var kind=HuntingFieldItemKind.NormalAlpha;gear.SetStock(kind,5);
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Wire,(int)kind),"Wire is equipped for this isolated input fixture");
                capture.SelectFieldItem(kind);capture.SelectTool(HuntingCaptureTool.Wire);
                var items=(IList)typeof(HuntingFieldGear).GetField("items",Private).GetValue(gear);
                var starts=new List<Vector3>();var ends=new List<Vector3>();
                Vector3 direction=Vector3.ProjectOnPlane(camera.transform.right,Vector3.up).normalized;
                float span=gear.WireLength(kind)*.75f;
                foreach(var point in area.GetSpawnPoints(WildlifeHabitat.Land))
                {
                    if(starts.Any(p=>HuntingWildlifeArea.HorizontalDistanceSquared(p,point)<Mathf.Pow(2*span+1,2)))continue;
                    if(!area.TrySampleSurface(point+direction*span,out var end,out var habitat) || habitat!=WildlifeHabitat.Land
                        || Mathf.Abs(end.y-point.y)>.02f || !area.IsPointSafe(point,WildlifeHabitat.Land)
                        || !area.IsPointSafe(end,WildlifeHabitat.Land) || !area.IsSegmentSafe(point,end))continue;
                    starts.Add(point);ends.Add(end);if(starts.Count==3)break;
                }
                Check(starts.Count==3,"Three separated flat land wire gestures are available");
                for(int i=0;i<2;i++)
                {
                    Focus(starts[i]);
                    Check(!Tap(starts[i]) && capture.IsAimingWire && gear.PlacedCount==i && gear.Remaining(kind)==5-i,
                        "Wire "+i+": first tap begins preview without placing or spending");
                    input.MovePointer(input.ProjectCapturePoint(ends[i]));
                    Check(Tap(ends[i]) && !capture.IsAimingWire && gear.PlacedCount==i+1 && gear.Remaining(kind)==4-i,
                        "Wire "+i+": endpoint tap completes placement and spends exactly one");
                }
                object first=items[0],second=items[1];Focus(starts[2]);
                Check(!Tap(starts[2]) && capture.IsAimingWire && items.Count==1 && ReferenceEquals(items[0],second)
                    && !items.Contains(first) && gear.Remaining(kind)==3,
                    "The third start's native family3 phase removes the oldest wire and leaves stock unchanged");
                input.CancelPointer();
                Check(!capture.IsAimingWire && items.Count==1 && ReferenceEquals(items[0],second) && gear.Remaining(kind)==3,
                    "Cancelling the replacement preview neither restores the old wire nor consumes stock");
                Check(!Tap(starts[2]) && capture.IsAimingWire && items.Count==1 && ReferenceEquals(items[0],second),
                    "A new attempt with one remaining wire preserves that wire");
                Check(!Tap(starts[2]) && capture.LastPlacement==HuntingFieldPlacementResult.WireTooShort
                    && capture.IsAimingWire && gear.Remaining(kind)==3 && items.Count==1,
                    "An invalid short endpoint retains preview and does not spend stock");
                Check(Tap(ends[2]) && !capture.IsAimingWire && gear.Remaining(kind)==2 && items.Count==2
                    && ReferenceEquals(items[0],second),"Completing the replacement consumes exactly one stock and fills the free slot");
                Check(!input.EndPointer(input.ProjectCapturePoint(ends[2])) && gear.Remaining(kind)==2 && items.Count==2,
                    "An extra release without a new press cannot duplicate placement or inventory consumption");
                gear.SetStock(kind,0);Focus(starts[0]);
                Check(!Tap(starts[0]) && !capture.IsAimingWire && capture.LastPlacement==HuntingFieldPlacementResult.NoStock
                    && items.Count==2 && ReferenceEquals(items[0],second),"No-stock start is rejected before deleting an existing wire");
                Directory.CreateDirectory(Path.GetDirectoryName(report));
                File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new {passed=true,checks,
                    scope="Actual BeginPointer/MovePointer/EndPointer intent followed by the Area post-family3 phase, with disposable gear. Original inventory and placed items are preserved."},Newtonsoft.Json.Formatting.Indented));
                Debug.Log("[Hunting][WireGesture] PASS "+checks.Count+" actual input checks.");
            }
            catch(Exception e)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(report));
                File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new {passed=false,error=e.ToString(),checks},Newtonsoft.Json.Formatting.Indented));throw;
            }
            finally
            {
                Time.timeScale=1;input.CancelPointer();capture.ReleaseRope();
                gearProperty.SetValue(capture,oldGear);UnityEngine.Object.DestroyImmediate(fixture);
                if(oldGear!=null)area.RegisterFieldGear(oldGear);
                foreach(var actor in originals)if(actor!=null)area.Register(actor);
                loadout.Dispose();capture.SelectFieldItem(oldWire);capture.SelectTool(oldTool);
                camera.transform.position=oldPosition;camera.orthographicSize=oldSize;
                clock.timeRunning=oldRunning;nav.enabled=oldNavigation;Time.timeScale=oldScale;EditorApplication.isPaused=oldPaused;
            }
        }
    }
}
