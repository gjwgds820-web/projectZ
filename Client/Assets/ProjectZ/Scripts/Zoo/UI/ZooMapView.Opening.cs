using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform firstSteps, gemBar;
        Text gemBalance, stepTitle, stepCopy, stepAction, tipButton;
        ZooGlyph stepIcon;
        Text addGems;

        void SetMapPin(RectTransform box, Vector2 point)
        {
            var activeCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, point, activeCamera, out var local))
                box.anchoredPosition = local;
        }

        static void RewardArt(RawImage image, int index, float size)
        {
            image.raycastTarget = false;
            image.texture = Resources.Load<Texture2D>("ZooShop/ParkRewards");
            image.uvRect = new Rect((index%2)*.5f, index<2 ? .5f : 0, .5f, .5f);
            image.rectTransform.sizeDelta = Vector2.one*size;
        }

        void CreateOpening()
        {
            gemBar = Panel(lifeUI, "Diamond wallet", TL, 514, -52, 152, 62, Ink, 29);
            RewardArt(At(gemBar,"Diamond",Mid,-46,0,42,42).gameObject.AddComponent<RawImage>(),0,46);
            gemBalance = Copy(gemBar,"",6,1,60,39,24,Cream,TextAnchor.MiddleCenter);
            addGems = Copy(gemBar,"+",52,2,30,36,28,Mint,TextAnchor.MiddleCenter);
            Action(gemBar, () => BrowseMarket("Diamonds30"));
            firstSteps = Panel(lifeUI,"First steps",Bottom,0,94,624,130,Cream,34);
            var emblem = Panel(firstSteps,"Expedition",Mid,-251,1,86,86,Mist,43,true);
            stepIcon = Glyph(emblem,ZooIcon.Map,0,0,54,Forest);
            stepTitle = Copy(firstSteps,"",-45,21,288,44,28,Ink);
            stepCopy = Copy(firstSteps,"",-45,-21,288,40,19,Faded);
            stepAction = ButtonAt(firstSteps,"Start journey","",ZooIcon.Arrow,203,0,176,74,Emerald,Color.white,() =>
            {
                if (herd.Data.FirstHunt || importFailed) Depart();
                else OpenLandMarket();
            },23);
        }

        void RefreshOpening(bool homePage)
        {
            var data = herd.Data;
            bool first = data.FirstHunt, opening = data.NeedsLand;
            bool free = homePage && !details.transform.parent.gameObject.activeSelf;
            gemBalance.text = $"{data.diamonds:N0}";
            wallet.GetComponent<Button>().interactable = !opening;
            gemBar.GetComponent<Button>().interactable = !opening;
            addGems.gameObject.SetActive(!opening);
            gemBalance.rectTransform.anchoredPosition = new Vector2(opening ? 20 : 6, 1);
            firstSteps.gameObject.SetActive(opening && free);
            if (!editing)
            {
                Show(overview, !opening && homePage);
                Show(toggle, !opening && homePage);
                Show(harborButton, !opening && homePage);
                Show(editButton, !opening && free);
            }

            if (!opening) return;
            var icon = first ? ZooIcon.Map : ZooIcon.Leaf;
            if (stepIcon.icon != icon) { stepIcon.icon = icon; stepIcon.SetVerticesDirty(); }
            stepTitle.text = first ? Word("첫 사냥을 떠나요", "Your first hunt") : Word("첫 사육장 땅 고르기", "Choose your first plot");
            stepCopy.text = first ? Word($"귀환 보상  {ZooState.FirstHuntGold} G   ·   최대 {data.CaptureLimit}마리", $"Return for {ZooState.FirstHuntGold} G   ·   {data.CaptureLimit} spots") :
                data.landOrders.Count > 0 ? Word("보관함에서 땅을 골라 배치하세요","Place a plot from storage") :
                Current == null ? Word("땅을 배치하면 길이 연결돼요", "Place a plot to connect its path") :
                Word($"{AnimalName}에게 맞는 땅은 {RegionName(Destination(Current).Region)}이에요", $"Best for {AnimalName}   ·   {RegionName(Destination(Current).Region)}");
            stepAction.text = importFailed ? Word("인계 재시도", "Retry") :
                first ? Word("사냥 가기", "Hunt") : Word("땅 상점", "Land shop");
        }

        bool NeedsPath(ZooPen pen) => herd.IsOpen(pen) && !guests.Roads.CanVisit(pen);

        void GuidePath(ZooPen pen)
        {
            var goal = placement.PenAccess(pen);
            ToggleEditing();
            SetTool(BuildTool.AddRoad);
            if (placement.PlanRoad(goal, pathPreview) != ZooPlacement.Problem.None) return;
            routeTarget = roadHover = goal;
            overlay.ShowRoute(pathPreview);
            Toolbar();
            var a = placement.Centre(pathPreview[0]);
            var b = placement.Centre(goal);
            navigation.focus = (a+b)*.5f + Vector3.back * 3;
            view.orthographicSize = Mathf.Clamp(Mathf.Max(Mathf.Abs(a.x-b.x)/view.aspect,Mathf.Abs(a.z-b.z))*.66f+8,10,navigation.maxZoom);
            navigation.ApplyView();
            Say(Word("추천 경로   ·   다른 칸을 누르면 목적지가 바뀌어요", "Suggested route   ·   Tap to change destination"));
        }
    }
}
