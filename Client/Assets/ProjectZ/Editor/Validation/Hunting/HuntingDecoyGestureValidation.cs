using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Actual input dispatch; animation timers/lifetime arithmetic have separate native validators.
    public static class HuntingDecoyGestureValidation
    {
        [MenuItem("Tools/Project Z/Hunting/Validate Decoy Touch Gesture (Play Mode)")]
        public static void ValidatePlay()
        {
            if(!EditorApplication.isPlaying)throw new InvalidOperationException("Enter Play mode first.");
            var input=UnityEngine.Object.FindFirstObjectByType<HuntingCaptureInput>();
            if(input==null)throw new InvalidOperationException("Hunting capture input missing.");
            var capture=input.GetComponent<HuntingRopeCapture>();
            using var loadout=new HuntingLoadoutValidationScope(capture,true);
            var area=input.area;var originals=area.Animals.ToArray();
            var clock=UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            var camera=input.targetCamera;var nav=camera.GetComponent<HuntingCameraController>();
            var oldPosition=camera.transform.position;float oldSize=camera.orthographicSize,oldScale=Time.timeScale;
            bool oldPaused=EditorApplication.isPaused,oldRunning=clock.timeRunning,oldNavigation=nav.enabled;
            var oldTool=capture.tool;var oldFood=capture.BaitKind;var oldGear=capture.FieldGear;
            var gearProperty=typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.FieldGear));
            var fixture=new GameObject("DecoyGestureFixture"){hideFlags=HideFlags.HideAndDontSave};
            var gear=fixture.AddComponent<HuntingFieldGear>();var checks=new List<string>();
            void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message+" | preview="+gear.HasDecoyPreview+" placed="+gear.PlacedCount+" stock="+gear.Remaining(HuntingFieldItemKind.Decoy)+" lastPlacement="+capture.LastPlacement);checks.Add(message);}
            void Focus(Vector3 point){camera.orthographicSize=8;camera.transform.position=point+Vector3.up*.7f-camera.transform.forward*30;}
            Vector2 Screen(Vector3 point)
            {
                var screen=input.ProjectCapturePoint(point);
                Check(camera.pixelRect.Contains(screen)&&!input.IsOverUI(screen),"Decoy gesture uses unobstructed gameplay coordinates");return screen;
            }
            string report=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/HuntingDecoyGesture_Unity_Validation.json"));
            try
            {
                EditorApplication.isPaused=true;Time.timeScale=1;clock.timeRunning=false;nav.enabled=false;
                input.CancelPointer();capture.ReleaseRope();foreach(var actor in originals)area.Unregister(actor);
                gear.Initialize(area,input.curvedWorld,clock);gearProperty.SetValue(capture,gear);
                var kind=HuntingFieldItemKind.Decoy;gear.SetStock(kind,5);
                Check(capture.TryToggleEquipment(HuntingCaptureTool.Bait,(int)kind),"Decoy is equipped for the isolated input fixture");
                capture.SelectFieldItem(kind);capture.SelectTool(HuntingCaptureTool.Bait);
                var points=area.GetSpawnPoints(WildlifeHabitat.Land);
                var start=points.First(point=>area.IsPointSafe(point,WildlifeHabitat.Land));
                var other=points.First(point=>HuntingWildlifeArea.HorizontalDistanceSquared(point,start)>16 && area.IsPointSafe(point,WildlifeHabitat.Land));
                Focus(start);Canvas.ForceUpdateCanvases();
                var startScreen=Screen(start);
                Vector3 direction=Vector3.ProjectOnPlane(camera.transform.right,Vector3.up).normalized;
                var aimScreen=Screen(start+direction*1.5f);
                input.BeginPointer(startScreen);
                Check(!gear.HasDecoyPreview && gear.PlacedCount==0 && gear.Remaining(kind)==5,
                    "Raw first touchdown stores placement intent without creating the preview early");
                HuntingRopeValidation.StepNativeInput(input);
                Check(gear.HasDecoyPreview && gear.Remaining(kind)==5,"First touchdown creates direction preview without spending stock");
                var previewPosition=gear.DecoyPreviewPosition;int previewCount=gear.PlacedCount;
                Check(previewCount==1,"The preview occupies exactly one decoy slot");
                input.MovePointer(aimScreen);HuntingRopeValidation.StepNativeInput(input);
                Check(gear.HasDecoyPreview && gear.DecoyPreviewPosition==previewPosition && gear.Remaining(kind)==5,
                    "Moving the continuously held pointer does not commit direction or spend stock");
                input.EndPointer(aimScreen);HuntingRopeValidation.StepNativeInput(input);
                Check(gear.HasDecoyPreview && gear.PlacedCount==previewCount && gear.Remaining(kind)==5,
                    "Releasing the initial touch leaves the direction preview uncommitted");
                Vector2? uiPoint=null;var rect=camera.pixelRect;
                for(int y=1;y<30&&!uiPoint.HasValue;y++)for(int x=1;x<30;x++)
                {
                    var p=new Vector2(rect.xMin+rect.width*x/30f,rect.yMin+rect.height*y/30f);
                    if(input.IsOverUI(p)){uiPoint=p;break;}
                }
                Check(uiPoint.HasValue,"A visible HUD point exists for the blocked-touch regression");
                input.BeginPointer(uiPoint.Value);input.EndPointer(uiPoint.Value);HuntingRopeValidation.StepNativeInput(input);
                Check(gear.HasDecoyPreview && gear.Remaining(kind)==5 && gear.PlacedCount==previewCount,
                    "A touch over the HUD cannot commit the decoy preview");
                Check(input.TryRopeWorldPoint(aimScreen,previewPosition.y,out var aim) && (aim-previewPosition).sqrMagnitude>.1f,
                    "The second gameplay touchdown resolves to a distinct world direction");
                input.BeginPointer(aimScreen);
                Check(gear.HasDecoyPreview && gear.Remaining(kind)==5 && gear.PlacedCount==1,
                    "A new gameplay touchdown queues direction without advancing the native controller early");
                HuntingRopeValidation.StepNativeInput(input);
                Check(!gear.HasDecoyPreview && gear.Remaining(kind)==4 && gear.PlacedCount==1,
                    "The next native controller tick commits the queued direction and consumes exactly one stock");
                input.EndPointer(aimScreen);input.EndPointer(aimScreen);HuntingRopeValidation.StepNativeInput(input);
                Check(!gear.HasDecoyPreview && gear.Remaining(kind)==4 && gear.PlacedCount==1,
                    "Touch release and duplicate release cannot spend another stock or place another decoy");
                Focus(other);var otherScreen=Screen(other);input.BeginPointer(otherScreen);input.EndPointer(otherScreen);
                Check(gear.PlacedCount==1 && gear.Remaining(kind)==4,"A second raw placement cannot mutate the active decoy before its native phase");
                HuntingRopeValidation.StepNativeInput(input);
                Check(!gear.HasDecoyPreview && gear.PlacedCount==1 && gear.Remaining(kind)==4
                    && capture.LastPlacement==HuntingFieldPlacementResult.CapacityFull,
                    "An active decoy rejects a new placement through the real input path without consuming stock");
                gear.ClearPlacedItems();Check(gear.PlacedCount==0&&!gear.HasDecoyPreview,"Fixture cleanup removes active and preview controller state");
                Directory.CreateDirectory(Path.GetDirectoryName(report));
                File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new{passed=true,checks,
                    scope="Actual BeginPointer/MovePointer/EndPointer intent and Area post-family5 controller contract using disposable field equipment. Native auto-confirm/lifetime arithmetic is checked separately."},Newtonsoft.Json.Formatting.Indented));
                Debug.Log("[Hunting][DecoyGesture] PASS "+checks.Count+" actual input checks.");
            }
            catch(Exception e)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(report));
                File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new{passed=false,error=e.ToString(),checks},Newtonsoft.Json.Formatting.Indented));throw;
            }
            finally
            {
                Time.timeScale=1;input.CancelPointer();capture.ReleaseRope();gear.ClearPlacedItems();
                gearProperty.SetValue(capture,oldGear);UnityEngine.Object.DestroyImmediate(fixture);
                if(oldGear!=null)area.RegisterFieldGear(oldGear);foreach(var actor in originals)if(actor!=null)area.Register(actor);
                loadout.Dispose();capture.SelectFieldItem(oldFood);capture.SelectTool(oldTool);
                camera.transform.position=oldPosition;camera.orthographicSize=oldSize;clock.timeRunning=oldRunning;nav.enabled=oldNavigation;
                Time.timeScale=oldScale;EditorApplication.isPaused=oldPaused;
            }
        }
    }
}
