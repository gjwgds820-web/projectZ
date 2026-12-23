using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform parkGuide;
        bool GuidingCare => !herd.Data.parkOpened && !string.IsNullOrEmpty(herd.Data.firstCareId) &&
            herd.Data.animals.Exists(a => a.id == herd.Data.firstCareId && (a.pending || a.Exhibited));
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
                Word("동물원을 구매해 주셔서 감사합니다.\n이제 이곳을 동물들의 새 보금자리로\n만들어 볼까요?",
                    "Thank you for buying this zoo! Let's turn it into a home for your animals."), NextGuide, () =>
            ExplainStep(Word("첫 보금자리", "A home for your animals"),
                Word("동물을 데려오려면 먼저 사육장을\n구매해야 해요. 동물이 지낼 곳을\n미리 준비해 두는 거예요.",
                    "Before you bring animals home, buy a habitat where they can live."), NextGuide, () =>
            ExplainStep(Word("사육장 구매", "Buying a habitat"),
                Word("사육장을 구매하는 방법을 알려드릴게요.\n먼저 상점에서 사육장들을 둘러보세요.",
                    "I'll show you how to buy a habitat. Let's visit the shop."),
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
                Word("사육장을 누른 채 원하는 곳으로 끌어 보세요.\n빈 땅을 끌면 지도가 움직여요.\n자리를 정하고 배치 완료를 누르면\n정문까지 길이 이어집니다.",
                    "Drag the habitat to a free spot. Drag empty ground to pan. Tap Place to connect it to the entrance."),
                Word("배치해 볼게요", "Try placing it"));
        }

        void ExplainHunt()
        {
            ExplainStep(Word("사육장 준비 완료", "Habitat ready"),
                Word("초원 사육장이 생겼어요!\n이제 이곳에 살 동물을 구해야겠군요.",
                    "Your grassland habitat is ready! Let's find animals to live here."), NextGuide, () =>
            ExplainStep(Word("동물을 만나는 두 가지 방법", "Finding animals"),
                Word("동물을 데려오는 방법은 두 가지예요.\n직접 사냥터에서 포획하거나\n외부에서 동물을 구매해 배치할 수 있어요.",
                    "You can catch animals yourself or buy them from outside the zoo and place them here."), NextGuide, () =>
            ExplainStep(Word("첫 사냥", "Your first hunt"),
                Word("먼저 직접 포획하는 방법을 배워 봐요.\n사냥터로 함께 이동하겠습니다.",
                    "First, let's learn to catch animals. We'll travel to the hunting ground together."),
                Word("사냥터 이동하기", "Go hunting"), Depart)));
        }

        void ContinueFirstSteps()
        {
            if (parkGuide || editing || switchingScene || Shopping) return;
            if (importFailed) { ImportReturns(); return; }
            if (herd.Data.NeedsLand)
            {
                if (herd.Data.landOrders.Count == 0) OpenLandMarket();
                else PlaceFirstPlot();
            }
            else if (herd.Data.FirstHunt) ExplainHunt();
            else if (GuidingCare)
            {
                if (Pending > 0) NextArrival();
                else GuideFirstCare();
            }
        }

        void ExplainAnimalPlacement(bool justReturned)
        {
            string title = justReturned ? Word($"첫 사냥 완료  +{ZooState.FirstHuntGold} G", $"First hunt  +{ZooState.FirstHuntGold} G")
                : Word("동물 배치하기", "Place your animals");
            ExplainStep(title, Word("사육장 안을 눌러 자리를 고르고\n배치하기를 눌러 주세요.\n같은 종은 한 사육장에 함께 살 수 있어요.",
                "Tap a spot inside the fence, then tap Place here. Animals of the same species can live together."), OkayGuide);
        }

        void PrepareShelter()
        {
            if (herd.Data.IsPurchased(MapFacilityKind.Shelter))
            {
                if (!ShelterOpen) BeginInstall(Building(MapFacilityKind.Shelter));
                else OpenShelter();
            }
            else OpenProduct(MapFacilityKind.Shelter);
        }

        void OfferShelterGuide()
        {
            var data = herd.Data;
            if (FirstStepsActive || importFailed || HuntReceiptOpen || parkGuide || editing || Shopping || switchingScene) return;
            if (ShelterOpen)
            {
                if (!data.shelterIntroSeen && data.shelterDebt == 0) ExplainShelterUse();
                return;
            }
            if (data.shelterGuideSeen || (Pending == 0 && (!data.welcomed || data.parkOpened))) return;
            bool owned = data.IsPurchased(MapFacilityKind.Shelter);
            void Answer(bool build)
            {
                data.shelterGuideSeen = true;
                if (!herd.Store.Save())
                {
                    data.shelterGuideSeen = false;
                    Notify(SaveError);
                    return;
                }
                if (build) PrepareShelter();
            }
            var hint = owned
                ? Word("보관함에 있는 보호소를 배치해 보세요.", "Place your shelter from storage.")
                : Word("상점에서 보호소를 지어 보세요.", "Get a shelter in Shop > Zoo > Buildings.");
            ExplainStep(Word("동물들의 보금자리", "A home for your animals"),
                hint + "\n" + Word("입소할 때와 이후 실제 24시간마다\n등급에 따라 보호비를 내요. 언제든 직접\n사육장에 배치하거나 분양할 수 있어요.",
                    "Pay by grade on entry and every 24 real hours. You can place or rehome animals at any time."),
                owned ? Word("보호소 배치", "Place shelter") : Word("보호소 짓기", "Build shelter"),
                () => Answer(true), () => Answer(false));
        }

        void ExplainShelterUse()
        {
            var data = herd.Data;
            bool arrivals = Pending > 0;
            string title = Word("보호소 이용하기", "Using the shelter");
            string hint = arrivals
                ? Word("귀환 동물에서 맡길 동물을 고르고", "Choose an animal in Arrivals")
                : Word("다음 사냥에서 돌아오면 동물을 고르고", "After your next hunt, choose an animal in Arrivals");
            ExplainStep(title,
                hint + Word($"\n입소를 눌러 보호비를 확인하세요.\n사육장에 자리가 날 때까지\n최대 {shelterLimit}마리를 맡길 수 있어요.",
                    $" and tap Admit to review the fee. You can shelter up to {shelterLimit} animals until you have room."),
                NextGuide, () =>
            ExplainStep(Word("보호비와 재배치", "Fees and placement"),
                Word("입소할 때 낸 금액을 실제 24시간마다\n다시 내요. 보호소를 눌러 동물을\n사육장에 배치하거나 분양하면\n다음 보호비부터 청구되지 않아요.",
                    "The admission fee repeats every 24 real hours. Open the shelter to place or rehome an animal at any time. Future fees then stop."),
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

        void GuideFirstCare()
        {
            var animal = herd.Data.animals.First(a => a.id == herd.Data.firstCareId);
            SetCurrent(animal);
            Visit(Page.Pen);
            if (animal.petted) ExplainFeeding();
            else ExplainStep(Word("첫 돌봄", "First care"),
                Word("새 보금자리에 잘 도착했어요!\n먼저 쓰다듬기를 눌러 주세요.\n동물과 친해지는 첫걸음이에요.",
                    "Your animals have settled in! Tap Pet to make a friend."), OkayGuide);
        }

        void ExplainFeeding()
        {
            ExplainStep(Word("먹이 주기", "Feeding time"),
                Word("이제 먹이 주기를 눌러 주세요.\n같은 동물을 쓰다듬고 먹이까지 주면\n친밀도가 올라가요.",
                    "Tap Feed. Petting and feeding the same animal increases its bond with you."), OkayGuide);
        }
    }
}
