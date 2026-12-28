using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform parkGuide;
        bool GuidingPlot => editing && savingEnabled && herd.Data.FirstHunt;
        bool GuidingCare => !herd.Data.parkOpened && (!string.IsNullOrEmpty(herd.Data.firstCareId)
            ? herd.Data.animals.Exists(a => a.id == herd.Data.firstCareId && (a.pending || a.Exhibited))
            : !string.IsNullOrEmpty(herd.Data.firstPairHuntId) &&
              herd.Data.animals.Count(a => a.huntId == herd.Data.firstPairHuntId && a.pending) == 2);
        bool FirstStepsActive => herd.Data.FirstHunt || herd.Data.NeedsLand || GuidingCare;

        void ExplainStep(string caption, string message, string action, Action complete = null, Action later = null)
        {
            if (parkGuide || switchingScene || Shopping) return;
            bool controls = navigation.enabled;
            navigation.enabled = false;
            tracking = grabbedPlacement = draggingPlacement = false;
            void Finish(Action next)
            {
                parkGuide = null;
                navigation.enabled = controls;
                next?.Invoke();
            }
            parkGuide = ZooGuide.Show(canvas.transform, font, caption, message, action, () => Finish(complete),
                Word("나중에", "Later"), later == null ? null : () => Finish(later));
        }

        string NextGuide => Word("다음", "Next");
        string OkayGuide => Word("확인", "OK");

        void WelcomeOwner()
        {
            ExplainStep(Word("환영합니다, 원장님!", "Welcome, Director!"),
                Word("[[동물원]]을 구매해 주셔서 감사합니다.\n이제 이곳을 동물들의 새 보금자리로\n만들어 볼까요?",
                    "Thank you for buying this zoo! Let's turn it into a home for your animals."), NextGuide, () =>
            ExplainStep(Word("첫 보금자리", "A home for your animals"),
                Word("동물을 데려오려면 먼저 [[사육장]]을\n구매해야 해요. 동물이 지낼 곳을\n미리 준비해 두는 거예요.",
                    "Before you bring animals home, buy a [[habitat]] where they can live."), NextGuide, () =>
            ExplainStep(Word("사육장 구매", "Buying a habitat"),
                Word("사육장을 구매하는 방법을 알려드릴게요.\n먼저 [[상점]]에서 사육장들을 둘러보세요.",
                    "I'll show you how to buy a habitat. Let's visit the [[shop]]."),
                Word("사육장 구매", "Shop for habitats"), () =>
                {
                    herd.Data.welcomed = true;
                    if (!herd.Store.Save()) herd.Data.welcomed = false;
                    OpenLandMarket();
                })));
        }

        void ExplainPlotPlacement()
        {
            ExplainStep(Word("사육장 배치하기", "Place the habitat"),
                Word("사육장을 끌어 자리를 고르세요.\n[[회전 60°]]로 출입구 방향을 바꿀 수 있어요.\n[[배치 완료]]를 누르면 정문까지 길이 이어집니다.",
                    "Drag the habitat to a free spot. Use [[Turn 60°]] to aim its gate. Tap [[Place]] to connect it to the entrance."),
                Word("배치해 볼게요", "Try placing it"), FocusFirstPlot);
        }

        void ExplainHunt()
        {
            ExplainStep(Word("사육장 준비 완료", "Habitat ready"),
                Word("[[초원 사육장]]이 생겼어요!\n이제 이곳에 살 동물을 구해야겠군요.",
                    "Your grassland habitat is ready! Let's find animals to live here."), NextGuide, () =>
            ExplainStep(Word("동물을 만나는 두 가지 방법", "Finding animals"),
                Word("① 사냥터에서 [[직접 포획하기]]\n\n② 외부에서 [[동물 구매하기]]",
                    "1. [[Catch animals]] on a hunt.\n\n2. [[Buy animals]] from outside the zoo."), NextGuide, () =>
            ExplainStep(Word("첫 사냥", "Your first hunt"),
                Word("먼저 [[직접 포획하는 방법]]을 배워 봐요.\n사냥터로 함께 이동하겠습니다.",
                    "First, let's learn to catch animals. We'll travel to the hunting ground together."),
                Word("사냥터 이동하기", "Go hunting"), Depart)));
        }

        void ContinueFirstSteps()
        {
            if (parkGuide || FirstReturnOpen || editing || switchingScene || Shopping || page != Page.Home) return;
            if (importFailed) { ImportReturns(); return; }
            if (herd.Data.NeedsLand)
            {
                if (herd.Data.landOrders.Count == 0) OpenLandMarket();
                else PlaceFirstPlot();
            }
            else if (herd.Data.FirstHunt) ExplainHunt();
            else if (GuidingCare) ResumeFirstReturn(false);
        }

        void ExplainAnimalPlacement(bool justReturned)
        {
            string title = justReturned ? Word("첫 사냥 완료", "First hunt complete")
                : Word("동물 배치하기", "Place your animals");
            ExplainStep(title, Word("사육장 안을 눌러 자리를 고르거나\n[[추천 위치]]를 사용해 보세요.\n위치를 정했다면 [[배치하기]]를 눌러 주세요.",
                "Tap inside the fence or use [[Suggest]] to choose a spot. Tap [[Place here]] when you're ready."), OkayGuide);
        }

        void PrepareShelter()
        {
            if (!ShelterOpen && herd.Data.HasWork) { ShowConstruction(); return; }
            if (herd.Data.IsPurchased(MapFacilityKind.Shelter))
            {
                if (!ShelterOpen) BeginInstall(Building(MapFacilityKind.Shelter));
                else OpenShelter();
            }
            else OpenProduct(MapFacilityKind.Shelter);
        }

        // Completing care for both arrivals unlocks manual opening. Keep editing gestures
        // available only for the two steps where the player is choosing a position.
        bool GuidingOpening => savingEnabled && herd.Data.welcomed && !herd.Data.parkOpened &&
            !importFailed && page == Page.Home && launchPark && launchPark.transform.parent.gameObject.activeInHierarchy;

        void FocusParkLesson()
        {
            if (workPanel || editing || parkGuide || switchingScene || Shopping || FirstReturnOpen || storageShade) return;
            if (GuidingOpening)
                ZooSpotlight.Focus(canvas.transform, (RectTransform)launchPark.transform.parent);
            else if (GuidingCare && page == Page.Pen)
                ZooSpotlight.Focus(canvas.transform, (RectTransform)(Current.HasMeal(herd.Store.Now) ? secondAction : firstAction).transform.parent);
            else if (GuidingCare && page == Page.Place)
                ZooSpotlight.Focus(canvas.transform, (RectTransform)(issue == ZooHerd.Reject.None ? primary : firstAction).transform.parent, false);
        }

        bool buildingFirstShelter;
        bool GuidingShelter => buildingFirstShelter && !ShelterOpen;

        void RequireShelterBeforeHunt()
        {
            if (herd.Data.HasWork) { ShowConstruction(); return; }
            var data = herd.Data;
            bool owned = data.IsPurchased(MapFacilityKind.Shelter);
            int price = ZooStore.BuildingPrice(MapFacilityKind.Shelter);
            if (!owned && data.Gold < price)
            {
                ExplainStep(Word("다음 사냥 준비", "Before the next hunt"),
                    Word($"다음 사냥 전에는 [[보호소]]가 필요해요.\n건설 비용은 [[{price} G]]예요.\n입장료를 모은 뒤 다시 사냥을 눌러 주세요.",
                         $"You'll need a [[shelter]] before the next hunt. Earn [[{price} G]] in ticket sales, then tap Hunt again."), OkayGuide);
                return;
            }
            var hint = owned ? Word("보유 중인 [[보호소]]를 배치해 주세요.", "Place your [[shelter]].") :
                Word($"먼저 [[보호소]]를 지어 주세요.  ·  {price} G", $"First build a [[shelter]] for {price} G.");
            ExplainStep(Word("다음 사냥 준비", "Before the next hunt"),
                hint + Word("\n사육장에 바로 배치하기 어려운 동물을\n보호소에 맡겨 둘 수 있어요.",
                    "\nThe shelter can look after animals while you make room for them."),
                owned ? Word("보호소 배치", "Place shelter") : Word("보호소 짓기", "Build shelter"), () =>
                {
                    bool prior = data.shelterGuideSeen;
                    data.shelterGuideSeen = true;
                    if (!herd.Store.Save())
                    {
                        data.shelterGuideSeen = prior;
                        Notify(SaveError);
                        return;
                    }
                    StartShelterLesson();
                });
        }

        void StartShelterLesson()
        {
            buildingFirstShelter = true;
            PrepareShelter();
            if (!Shopping && !editing) buildingFirstShelter = false;
        }

        void OfferShelterGuide()
        {
            var data = herd.Data;
            if (FirstStepsActive || importFailed || HuntReceiptOpen || parkGuide || editing || Shopping || switchingScene) return;
            if (data.work.Blocks(MapFacilityKind.Shelter))
            {
                if (data.work.tutorial) ShowConstruction();
                return;
            }
            if (ShelterOpen)
            {
                buildingFirstShelter = false;
                if (!data.shelterIntroSeen && data.shelterDebt == 0) ExplainShelterUse();
            }
            // Resume a purchase or an unplaced order only after the second hunt was requested.
            else if (data.shelterGuideSeen && !data.shelterIntroSeen && data.parkOpened && Pending == 0 &&
                (data.IsPurchased(MapFacilityKind.Shelter) || data.Gold >= ZooStore.BuildingPrice(MapFacilityKind.Shelter)))
                StartShelterLesson();
        }

        void ExplainShelterUse()
        {
            var data = herd.Data;
            bool arrivals = Pending > 0;
            string title = Word("보호소 이용하기", "Using the shelter");
            string hint = arrivals
                ? Word("귀환 동물에서 맡길 동물을 고르고", "Choose an animal in Arrivals")
                : Word("다음 사냥에서 돌아오면 [[동물]]을 고르고", "After your next hunt, choose an animal in Arrivals");
            ExplainStep(title,
                hint + Word($"\n[[입소]]를 눌러 보호비를 확인하세요.\n사육장에 자리가 날 때까지\n최대 {shelterLimit}마리를 맡길 수 있어요.",
                    $" and tap Admit to review the fee. You can shelter up to {shelterLimit} animals until you have room."),
                NextGuide, () =>
            ExplainStep(Word("보호비와 재배치", "Fees and placement"),
                Word("입소할 때 낸 금액을 [[게임 24시간마다]]\n다시 내요. 보호소를 눌러 동물을\n사육장에 배치하거나 분양하면\n다음 보호비부터 청구되지 않아요.",
                    "The admission fee repeats every 24 game hours. Open the shelter to place or rehome an animal at any time. Future fees then stop."),
                arrivals ? Word("귀환 동물 보기", "View arrivals") : OkayGuide, () =>
                {
                    data.shelterIntroSeen = true;
                    if (!herd.Store.Save())
                    {
                        data.shelterIntroSeen = false;
                        Notify(SaveError);
                        return;
                    }
                    if (Pending > 0) BrowseArrivals(false);
                    else if (!data.parkOpened && guests.CanWelcomeGuests)
                        Notify(Word("개장하기를 눌러 첫 손님을 맞아 보세요", "Tap Open zoo to welcome your first visitors."), 5);
                }));
        }

        string FirstCareTitle
        {
            get
            {
                var animal = Current;
                bool pair = animal.IsCatch && herd.Data.animals.Exists(a => a != animal && a.huntId == animal.huntId);
                return Word("첫 돌봄", "First care") + (!pair ? "" : string.IsNullOrEmpty(herd.Data.firstPairHuntId) ? "   2 / 2" : "   1 / 2");
            }
        }

        void GuideFirstCare()
        {
            var animal = herd.Data.animals.First(a => a.id == herd.Data.firstCareId);
            SetCurrent(animal);
            Visit(Page.Pen);
            if (resident)
            {
                Fly(resident.transform.position, navigation.minZoom);
                following = true;
            }
            if (animal.HasMeal(herd.Store.Now)) ExplainPetting();
            else ExplainStep(FirstCareTitle, Word(
                $"이번에는 {AnimalName} 차례예요.\n[[먹이 주기]]를 눌러 밥을 주세요.",
                $"It's time to care for {AnimalName}.\nTap [[Feed]] to serve a meal."), OkayGuide);
        }

        void ExplainPetting()
        {
            ExplainStep(FirstCareTitle,
                Word("잘 먹었어요! 이제 [[쓰다듬기]]를 눌러 주세요.\n먹이를 주고 쓰다듬으면 [[친밀도]]가 1 올라요.",
                    "Meal served! Tap [[Pet]] to finish caring for this animal and gain [[+1 bond]]."), OkayGuide);
        }
    }
}
