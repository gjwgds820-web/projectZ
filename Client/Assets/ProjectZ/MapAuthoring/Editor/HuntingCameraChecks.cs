using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using ProjectZ.MapEdit;

[InitializeOnLoad]
public static class HuntingCameraChecks
{
    static Mouse mouse;
    static Touchscreen touch;
    static HuntingCameraController controller;
    static Camera camera;
    static Vector3 initial;
    static float size;
    static int step,next;
    static HuntingCameraChecks() { if(File.Exists("Temp/HuntingCamera.test")) EditorApplication.update+=Tick; }
    static void Touch(int id,UnityEngine.InputSystem.TouchPhase phase,Vector2 p) => InputSystem.QueueStateEvent(touch,new TouchState{touchId=id,phase=phase,position=p});
    static void Tick()
    {
        if(!EditorApplication.isPlaying || EditorApplication.isPaused || !File.Exists("Temp/HuntingCamera.test") || Time.frameCount<next) return;
        try
        {
            switch(step)
            {
                case 0:
                    controller=UnityEngine.Object.FindFirstObjectByType<HuntingCameraController>(); camera=controller.GetComponent<Camera>();
                    if(Vector3.Distance(controller.transform.position,new Vector3(24,24,8))>.02f || Quaternion.Angle(controller.transform.rotation,Quaternion.Euler(45,-90,0))>.01f || Mathf.Abs(camera.orthographicSize-13.5f)>.01f) throw new Exception("Authored start changed");
                    initial=controller.focus; mouse=InputSystem.AddDevice<Mouse>();
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(400,400)}.WithButton(MouseButton.Left)); break;
                case 1:
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(500,400)}.WithButton(MouseButton.Left)); break;
                case 2:
                    if(Vector3.Distance(initial,controller.focus)<.01f) throw new Exception("Left mouse drag failed");
                    size=camera.orthographicSize;
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(400,400),scroll=new Vector2(0,120)}); break;
                case 3:
                    if(Mathf.Abs(camera.orthographicSize * controller.wheelZoomFactor - size) > .01f) throw new Exception("One wheel notch should zoom in by the configured factor");
                    size=camera.orthographicSize;
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(400,400),scroll=new Vector2(0,-120)}); break;
                case 4:
                    if(Mathf.Abs(camera.orthographicSize - size * controller.wheelZoomFactor) > .01f) throw new Exception("One wheel notch should reverse the zoom");
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(400,400)});
                    touch=InputSystem.AddDevice<Touchscreen>();
                    Touch(1,UnityEngine.InputSystem.TouchPhase.Began,new Vector2(300,300)); break;
                case 5:
                    initial=controller.focus; Touch(1,UnityEngine.InputSystem.TouchPhase.Moved,new Vector2(380,350)); break;
                case 6:
                    if(Vector3.Distance(initial,controller.focus)<.01f) throw new Exception("Touch pan failed");
                    Touch(2,UnityEngine.InputSystem.TouchPhase.Began,new Vector2(580,350)); break;
                case 7:
                    size=camera.orthographicSize;
                    Touch(1,UnityEngine.InputSystem.TouchPhase.Moved,new Vector2(330,350));
                    Touch(2,UnityEngine.InputSystem.TouchPhase.Moved,new Vector2(630,350)); break;
                case 8:
                    if(camera.orthographicSize>=size) throw new Exception("Pinch zoom in failed");
                    size=camera.orthographicSize;
                    Touch(1,UnityEngine.InputSystem.TouchPhase.Moved,new Vector2(400,350));
                    Touch(2,UnityEngine.InputSystem.TouchPhase.Moved,new Vector2(560,350)); break;
                case 9:
                    if(camera.orthographicSize<=size) throw new Exception("Pinch zoom out failed");
                    Finish("PASS: exact start pose/size; left mouse drag; wheel in/out; one-finger pan; two-finger pinch in/out. Synthetic Input System devices in Play mode.\n"); return;
            }
            step++; next=Time.frameCount+10;
        }
        catch(Exception e) { Finish("FAIL: "+e); }
    }
    static void Finish(string result)
    {
        if(mouse!=null) InputSystem.RemoveDevice(mouse);
        if(touch!=null) InputSystem.RemoveDevice(touch);
        File.WriteAllText("../Document/Validation/HuntingCamera_Runtime_Checks.txt",result);
        File.Delete("Temp/HuntingCamera.test");
        EditorApplication.update-=Tick; EditorApplication.isPlaying=false;
    }
}
