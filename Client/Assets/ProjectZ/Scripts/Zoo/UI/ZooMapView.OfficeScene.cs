using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // The park keeps its clock, visitors and save writer. Only the active
        // destination owns the visible camera, HUD and pointer input.
        ZooOfficeScene officeScene;
        Canvas officeCanvas;
        RectTransform officeSafe;
        bool officeTransition;
        bool InOffice => officeRoom != null;

        void OpenOffice()
        {
            if (officeTransition || InOffice || Shopping || switchingScene) return;
            if (!ZooOfficeScene.Open(this))
            {
                Notify(Word("사무실을 열 수 없습니다", "Cannot open the office"));
                return;
            }
            officeTransition = true;
            tracking = flying = false;
            navigation.enabled = false;
            canvas.GetComponent<GraphicRaycaster>().enabled = false;
        }

        internal void EnterOffice(ZooOfficeScene scene)
        {
            if (!savingEnabled || switchingScene || Shopping || editing || offer != null ||
                herd.Data.FirstHunt || !herd.Data.IsInstalled(MapFacilityKind.StaffOffice))
            {
                scene.Leave();
                return;
            }
            Close();
            officeScene = scene;
            page = Page.Team;
            tracking = flying = false;
            navigation.enabled = false;
            view.enabled = false;
            canvas.enabled = false;
            canvas.GetComponent<GraphicRaycaster>().enabled = false;
            RestoreParkLight();

            var root = new GameObject("Office canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (root.scene != scene.gameObject.scene) SceneManager.MoveGameObjectToScene(root, scene.gameObject.scene);
            officeCanvas = root.GetComponent<Canvas>();
            officeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            officeCanvas.pixelPerfect = true;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 810);
            scaler.matchWidthOrHeight = .5f;
            officeSafe = At(root.transform, "Office safe area", Mid, 0, 0, 0, 0);
            officeSafe.anchorMin = BL;
            officeSafe.anchorMax = TR;
            officeZone = 0;
            cameraStation = -1;
            officeInfo = false;
            CreateTeam();
            savedOffice = herd.Data.OfficeLayout();
            officeRoom = new ZooOfficeRoom(scene.View, officeStage, herd.Data.officeExpansion);
            officeTransition = false;
            LayoutTeam();
            RefreshTeam();
            if (!herd.Data.bedroomSetupDone) PrepareBedroom(1);
            else if (requestedBedroom > 0) PrepareBedroom(requestedBedroom);
            requestedBedroom = 0;
        }

        void ResumeOffice()
        {
            SceneManager.SetActiveScene(officeScene.gameObject.scene);
            officeScene.View.enabled = true;
            officeCanvas.gameObject.SetActive(true);
            if (officeRoom.Expansion != herd.Data.officeExpansion)
            {
                officeRoom.Dispose();
                officeRoom = new ZooOfficeRoom(officeScene.View, officeStage, herd.Data.officeExpansion);
                officeZone = 0;
                cameraStation = -1;
                officeInfo = false;
                officeFocus = null;
                CloseOfficeAssignments();
                OfficeNote(Word($"사무실 Lv.{herd.Data.OfficeLevel}   ·   개인실 {herd.Data.Bedrooms}개", $"Office Lv.{herd.Data.OfficeLevel}   ·   {herd.Data.Bedrooms} rooms"));
            }
            savedOffice = herd.Data.OfficeLayout();
            LayoutTeam();
            RefreshTeam();
        }

        void LeaveOffice()
        {
            if (officeTransition || !officeScene) return;
            officeTransition = true;
            officeCanvas.GetComponent<GraphicRaycaster>().enabled = false;
            officeScene.Leave();
        }

        void DisposeOffice()
        {
            StopOfficeDrag();
            CloseIncubator();
            CloseOfficeAssignments();
            officeRows.Clear();
            assignmentRows.Clear();
            officeRoom?.Dispose();
            officeRoom = null;
            officeDraft = savedOffice = officePreview = null;
            requestedBedroom = 0;
            preparingBedroom = false;
            pinchSpan = 0;
            pinchActive = false;
            officeFocus = null;
            officeScene = null;
            officeCanvas = null;
        }

        internal void ExitOffice()
        {
            if (!officeTransition && page != Page.Team) return;
            bool entered = page == Page.Team;
            officeTransition = false;
            DisposeOffice();
            if (entered) page = Page.Home;
            if (!canvas || !view || !navigation) return;
            // A shop purchase can explicitly request placement on the map.
            // Finish that request only once the office scene has unloaded.
            if (Shopping)
            {
                ExitMarket();
                return;
            }
            navigation.enabled = true;
            view.enabled = true;
            canvas.enabled = true;
            canvas.GetComponent<GraphicRaycaster>().enabled = true;
            if (!savingEnabled) return;
            if (!Mathf.Approximately(view.aspect, framedAspect)) FitScreen();
            if (entered)
            {
                Close();
                if (newHatchling != null && newHatchling.pending)
                {
                    SetCurrent(newHatchling);
                    BrowseArrivals(false);
                }
                newHatchling = null;
            }
            else Notify(Word("사무실을 열 수 없습니다", "Cannot open the office"));
        }
    }
}
