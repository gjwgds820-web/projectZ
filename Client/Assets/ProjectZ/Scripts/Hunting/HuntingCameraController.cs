using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.EventSystems;

namespace ProjectZ.MapEdit
{
    [RequireComponent(typeof(Camera))]
    public sealed class HuntingCameraController : MonoBehaviour
    {
        public Vector2 mapMin = new Vector2(-49,-49), mapMax = new Vector2(49,49);
        [Min(0)] public float boundaryInset = 3;
        [Min(1)] public float moveSpeed = 15;
        public float minZoom = 6, maxZoom = 22;
        [Tooltip("Keep the whole island in frame when the viewport extends past one of its edges.")]
        public bool allowMapOverview;
        [Tooltip("Optional clearance above terrain at the near edge of a north-facing orthographic view.")]
        public AnimationCurve clearanceByZ;
        [Tooltip("Magnification per mouse wheel notch. Pinch zoom stays proportional to finger distance.")]
        [Range(1.01f, 2f)] public float wheelZoomFactor = 1.25f;
        [HideInInspector] public Vector3 focus;
        // The zoo may reserve a single-pointer drag that starts on a placement
        // preview. A second finger always hands the gesture back to the camera.
        internal System.Func<Vector2,bool> grabsPlacement;
        bool placing;
        Camera view;
        HuntingCaptureInput captureInput;
        bool CaptureOwnsPointer => captureInput != null && captureInput.IsPointerCaptured;
        CurvedWorldController curvedWorld;
        Vector3 offset;
        Vector2 previous;
        float pinchDistance;
        int gesture, fingerA=-1, fingerB=-1;
        bool blocked;
        readonly Plane ground = new Plane(Vector3.up,Vector3.zero);

        void OnEnable() { InitializeFromTransform(); }
        void OnDisable() { ResetGesture(); }
        void OnApplicationFocus(bool focused) { if(!focused) ResetGesture(); }
        public void InitializeFromTransform()
        {
            view=GetComponent<Camera>();
            captureInput=GetComponent<HuntingCaptureInput>();
            curvedWorld=GetComponent<CurvedWorldController>();
            var ray=new Ray(transform.position,transform.forward);
            if(!ground.Raycast(ray,out float distance)) { enabled=false; return; }
            focus=ray.GetPoint(distance);
            offset=transform.position-focus;
            ResetGesture();
        }
        void ResetGesture() { gesture=0; fingerA=fingerB=-1; blocked=placing=false; pinchDistance=0; }
        bool OverUI(int id=-1) => EventSystem.current!=null && EventSystem.current.IsPointerOverGameObject(id);
        bool GroundPoint(Vector2 screen,out Vector3 point)
        {
            var ray=view.ScreenPointToRay(screen);
            if(curvedWorld!=null && curvedWorld.isActiveAndEnabled && curvedWorld.curvature>0)
                return curvedWorld.TryGroundPoint(ray,out point);
            if(ground.Raycast(ray,out float distance)) { point=ray.GetPoint(distance); return true; }
            point=default; return false;
        }
        void Pan(Vector2 from,Vector2 to)
        {
            if(GroundPoint(from,out var a) && GroundPoint(to,out var b)) focus+=a-b;
            transform.position=focus+offset;
        }
        public void Zoom(float multiplier,Vector2 anchor)
        {
            bool hit=GroundPoint(anchor,out var before);
            view.orthographicSize=Mathf.Clamp(view.orthographicSize*multiplier,minZoom,maxZoom);
            if(hit && GroundPoint(anchor,out var after)) focus+=before-after;
            ApplyView();
        }
        // Input System normally sends one unit per notch. Native Windows
        // deltas use 120 units, including synthetic mouse events in the editor.
        public float WheelMultiplier(float scroll)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange ||
                Mathf.Abs(scroll) >= 120f)
                scroll /= 120f;
#endif
            return Mathf.Pow(wheelZoomFactor, -Mathf.Clamp(scroll, -3f, 3f));
        }

        void LateUpdate()
        {
            if (captureInput != null && !captureInput.AcceptsCameraInput)
            {
                ResetGesture();
                return;
            }
            var keys=Keyboard.current;
            if(keys!=null && !CaptureOwnsPointer)
            {
                Vector2 move=new Vector2((keys.dKey.isPressed||keys.rightArrowKey.isPressed?1:0)-(keys.aKey.isPressed||keys.leftArrowKey.isPressed?1:0),
                    (keys.wKey.isPressed||keys.upArrowKey.isPressed?1:0)-(keys.sKey.isPressed||keys.downArrowKey.isPressed?1:0));
                move=Vector2.ClampMagnitude(move,1);
                var right=Vector3.ProjectOnPlane(transform.right,Vector3.up).normalized;
                var forward=Vector3.ProjectOnPlane(transform.up,Vector3.up).normalized;
                focus+=(right*move.x+forward*move.y)*moveSpeed*Time.unscaledDeltaTime;
                transform.position=focus+offset;
            }
            TouchControl a=null,b=null;
            if(Touchscreen.current!=null)
                foreach(var touch in Touchscreen.current.touches)
                    if(touch.press.isPressed) { if(a==null) a=touch; else if(b==null) b=touch; }
            if(a!=null)
            {
                int idA=a.touchId.ReadValue(), idB=b==null?-1:b.touchId.ReadValue();
                Vector2 p=a.position.ReadValue();
                int mode=b==null?1:2;
                Vector2 center=b==null?p:(p+b.position.ReadValue())*.5f;
                float distance=b==null?0:Vector2.Distance(p,b.position.ReadValue());
                if(gesture!=mode || idA!=fingerA || idB!=fingerB)
                {
                    bool previousBlock=gesture!=0 && blocked;
                    placing=gesture==0 && mode==1 && grabsPlacement?.Invoke(p)==true;
                    gesture=mode; fingerA=idA; fingerB=idB;
                    blocked=previousBlock || OverUI(idA) || (b!=null && OverUI(idB));
                }
                else if(!blocked && !placing && !CaptureOwnsPointer)
                {
                    Pan(previous,center);
                    if(mode==2 && distance>5 && pinchDistance>5) Zoom(pinchDistance/distance,center);
                }
                previous=center; pinchDistance=distance;
            }
            else
            {
                if(fingerA!=-1) ResetGesture();
                var mouse=Mouse.current;
                if(mouse!=null)
                {
                    Vector2 p=mouse.position.ReadValue();
                    bool pressed=mouse.leftButton.isPressed||mouse.middleButton.isPressed||mouse.rightButton.isPressed;
                    if(pressed && gesture==0) { gesture=1; blocked=OverUI(); previous=p; placing=mouse.leftButton.isPressed && grabsPlacement?.Invoke(p)==true; }
                    else if(pressed) { if(!blocked && !placing && !CaptureOwnsPointer) Pan(previous,p); previous=p; }
                    else if(!pressed) ResetGesture();
                    float scroll=mouse.scroll.ReadValue().y;
                    if(Mathf.Abs(scroll)>.01f && !placing && !OverUI() && !CaptureOwnsPointer) Zoom(WheelMultiplier(scroll),p);
                }
            }
            ApplyView();
        }
        public void ApplyView()
        {
            if(view==null) InitializeFromTransform();
            if(allowMapOverview && view.orthographic)
            {
                // Leave room for the hills at the near edge while zooming out.
                float groundSpan=view.orthographicSize/Mathf.Max(.01f, Mathf.Abs(transform.forward.y));
                float clearance=15f;
                if(clearanceByZ!=null && clearanceByZ.length>0)
                    clearance=Mathf.Max(clearance,clearanceByZ.Evaluate(focus.z-groundSpan));
                offset=-transform.forward*(groundSpan*Mathf.Abs(transform.up.y)+clearance);
            }
            transform.position=focus+offset;
            Vector2 low=Vector2.one*float.PositiveInfinity, high=Vector2.one*float.NegativeInfinity;
            for(int i=0;i<4;i++)
            {
                var ray=view.ViewportPointToRay(new Vector3(i%2,i/2,0));
                if(!ground.Raycast(ray,out float distance)) continue;
                var p=ray.GetPoint(distance)-focus;
                low=Vector2.Min(low,new Vector2(p.x,p.z)); high=Vector2.Max(high,new Vector2(p.x,p.z));
            }
            Vector2 safeMin=mapMin+Vector2.one*boundaryInset, safeMax=mapMax-Vector2.one*boundaryInset;
            var span=high-low;
            if(allowMapOverview && view.orthographic)
            {
                // On the axis where the island fits, centre it instead of cropping the other axis.
                Vector2 padding=Vector2.Max(Vector2.zero, (span-(safeMax-safeMin))*.5f);
                safeMin-=padding;
                safeMax+=padding;
            }
            float fit=Mathf.Min(1,Mathf.Min((safeMax.x-safeMin.x)/span.x,(safeMax.y-safeMin.y)/span.y));
            if(fit<1) { view.orthographicSize*=fit; low*=fit; high*=fit; }
            focus.x=Mathf.Clamp(focus.x,safeMin.x-low.x,safeMax.x-high.x);
            focus.z=Mathf.Clamp(focus.z,safeMin.y-low.y,safeMax.y-high.y);
            transform.position=focus+offset;
        }
    }
}
