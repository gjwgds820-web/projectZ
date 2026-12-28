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
            launchPark = ButtonAt(lifeUI, "Open zoo", Word("개장하기", "Open zoo"), ZooIcon.Paw, 0, 0,
                224, 70, Honey, Ink, StartOpeningShow, 25);
            Anchor(launchPark, Bottom, new Vector2(0,155));
            Show(launchPark, false);
            gemBar = Panel(lifeUI, "Diamond wallet", TL, 20 + AccountSpan - GemWidth / 2, -52, GemWidth, 62, Ink, 29);
            RewardArt(At(gemBar,"Diamond",Mid,-50,0,42,42).gameObject.AddComponent<RawImage>(),0,46);
            gemBalance = Copy(gemBar,"",6,1,71,39,24,Cream,TextAnchor.MiddleCenter);
            gemBalance.resizeTextMinSize = 12;
            addGems = Copy(gemBar,"+",56,2,30,36,28,Mint,TextAnchor.MiddleCenter);
            Action(gemBar, () => BrowseMarket("Diamonds30"));
            firstSteps = Panel(lifeUI,"First steps",Bottom,0,94,624,130,Cream,34);
            var emblem = Panel(firstSteps,"Expedition",Mid,-251,1,86,86,Mist,43,true);
            stepIcon = Glyph(emblem,ZooIcon.Map,0,0,54,Forest);
            stepTitle = Copy(firstSteps,"",-45,21,288,44,28,Ink);
            stepCopy = Copy(firstSteps,"",-45,-21,288,40,19,Faded);
            stepAction = ButtonAt(firstSteps, "Start journey", "", ZooIcon.Arrow, 203, 0, 176, 74,
                Emerald, Color.white, ContinueFirstSteps, 23);
        }

        void RefreshOpening(bool homePage)
        {
            var data = herd.Data;
            bool opening = FirstStepsActive;
            bool free = homePage && !details.transform.parent.gameObject.activeSelf;
            gemBalance.text = $"{data.diamonds:N0}";
            wallet.GetComponent<Button>().interactable = !opening;
            gemBar.GetComponent<Button>().interactable = !opening;
            addGems.gameObject.SetActive(!opening);
            gemBalance.rectTransform.anchoredPosition = new Vector2(opening ? 20 : 6, 1);
            firstSteps.gameObject.SetActive(opening && free && !data.HasWork && !storageShade && !FirstReturnOpen);
            if (!editing)
            {
                Show(overview, !opening && homePage);
                Show(toggle, !opening && homePage);
                Show(harborButton, !opening && homePage);
                Show(editButton, !opening && free);
            }

            if (!opening) return;
            bool buy = data.NeedsFirstPurchase || data.NeedsLand && data.landOrders.Count == 0;
            bool place = data.NeedsLand && !buy;
            bool care = GuidingCare;
            bool arrivals = care && Pending > 0;
            var icon = buy ? ZooIcon.Shop : place ? ZooIcon.Move : !care ? ZooIcon.Map :
                arrivals ? ZooIcon.Paw : ZooIcon.Heart;
            if (stepIcon.icon != icon) { stepIcon.icon = icon; stepIcon.SetVerticesDirty(); }
            stepTitle.text = buy ? Word("첫 사육장 고르기","Your first habitat") :
                place ? Word("초원 사육장 배치","Place your meadow") :
                arrivals ? Word("동물 배치하기","Place your animals") :
                care ? Word("첫 돌봄","Your first care session") : Word("첫 사냥 떠나기","Your first hunt");
            stepCopy.text = buy ? Word("초원 사육장을 구매해 보세요","Buy a grassland habitat") :
                place ? Word("보유한 사육장을 선택하세요","Choose a stored habitat") :
                arrivals ? Word($"배치를 기다리는 동물 {Pending}마리", $"{Pending} waiting to be placed") :
                care ? Word("먹이를 주고 쓰다듬어 주세요","Feed and pet your animals") :
                Word("로프와 먹이로 두 마리를 잡아 보세요","Use rope and bait to catch two animals");
            stepAction.text = importFailed ? Word("인계 재시도","Retry") : buy ? Word("사육장 구매","Buy habitat") :
                place || arrivals ? Word("배치하기","Place") : care ? Word("돌보기","Care") : Word("사냥터 이동","Go hunting");
            if (place && data.FirstHunt && free && !storageShade && !editing && !Shopping && !switchingScene && !parkGuide)
                ZooSpotlight.Focus(canvas.transform, (RectTransform)stepAction.transform.parent);
        }

        void PlaceFirstPlot()
        {
            var state=herd.Data;
            if(!state.NeedsLand || state.landOrders.Count==0 || editing || Shopping || storageShade || parkGuide) return;
            var plot=herd.Pen(state.landOrders[0]);
            foreach(var item in placement.Items)
            {
                if(item.habitat!=plot.Region) continue;
                if (state.FirstHunt) ChooseFirstHabitat(item);
                else BeginInstall(item);
                return;
            }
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
