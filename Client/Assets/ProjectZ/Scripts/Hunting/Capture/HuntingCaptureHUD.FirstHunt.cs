using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class HuntingCaptureHUD
    {
        Button firstEquip, firstRope, firstBait;
        CanvasGroup fieldControls;
        RectTransform firstDialog;
        FirstHuntStep? shownLesson;
        HuntingCaptureTarget firstTarget;
        HuntingCameraController firstCamera;
        HuntingRopeGraphic firstStroke;
        List<Vector2> firstArc;
        bool explainedGear, explainedDeparture;
        float firstArcStart;

        void BuildFirstHuntTools()
        {
            fieldControls = safe.gameObject.AddComponent<CanvasGroup>();
            firstCamera = input.targetCamera ? input.targetCamera.GetComponent<HuntingCameraController>() : null;
            for (int i = 0; i < buttons.Count; i++)
            {
                var tool = (HuntingCaptureTool)i;
                if (tool is not (HuntingCaptureTool.Hand or HuntingCaptureTool.Rope or HuntingCaptureTool.Bait))
                {
                    buttons[i].gameObject.SetActive(false);
                    continue;
                }
                var rect = (RectTransform)buttons[i].transform;
                int column = tool == HuntingCaptureTool.Hand ? 0 : tool == HuntingCaptureTool.Rope ? 1 : 2;
                rect.anchorMin = new Vector2(column / 3f, .5f);
                rect.anchorMax = new Vector2((column + 1) / 3f, .5f);
                rect.offsetMin = new Vector2(6, -25);
                rect.offsetMax = new Vector2(-6, 25);
                buttonLabels[i].fontStyle = FontStyle.Bold;
                buttonLabels[i].text = tool == HuntingCaptureTool.Hand ? Word("손", "HAND") : Word("로프", "ROPE");
            }
            var arc = Rect("Practice loop", canvas.transform);
            Stretch(arc);
            arc.SetSiblingIndex(0);
            firstStroke = arc.gameObject.AddComponent<HuntingRopeGraphic>();
            firstStroke.width = 3f;
            firstStroke.raycastTarget = false;
            firstStroke.color = new Color32(255, 221, 111, 255);
            firstStroke.gameObject.SetActive(false);
            firstArc = new List<Vector2>(65);
        }

        // The modal is a sibling of the HUD. Block the underlying buttons as well
        // as field gestures and shortcuts without pausing the animals or animation.
        void FirstLesson(string title, string body, Action confirmed = null)
        {
            ZooSpotlight.Clear(canvas.transform);
            fieldControls.interactable = false;
            var lesson = capture.Tutorial;
            // While preparing, the session already blocks all field input.
            // During the hunt, the same flag gates capture, navigation and shortcuts.
            if (lesson != null) lesson.InputBlocked = true;
            if (firstDialog)
            {
                firstDialog.gameObject.SetActive(false);
                Destroy(firstDialog.gameObject);
            }
            firstDialog = ZooGuide.Show(canvas.transform, font, title, body, Word("확인", "OK"), () =>
            {
                firstDialog = null;
                fieldControls.interactable = true;
                if (lesson != null) lesson.InputBlocked = false;
                firstArcStart = Time.unscaledTime;
                confirmed?.Invoke();
                RefreshFirstPrompt();
            });
        }

        // Only button steps own the screen. The next pointer must reach the animal
        // as soon as HAND is selected, even if no other HUD frame has rendered.
        void RefreshFirstPrompt()
        {
            if (firstDialog) return;
            Button next = session.Phase switch
            {
                HuntingSessionPhase.Preparing when !session.FirstGearReady =>
                    !editingLoadout ? firstEquip : !session.FirstRopeEquipped ? firstRope : firstBait,
                HuntingSessionPhase.Preparing or HuntingSessionPhase.Finished => sessionAction,
                HuntingSessionPhase.Hunting when capture.Tutorial?.Phase == FirstHuntStep.Collect &&
                    capture.tool != HuntingCaptureTool.Hand => buttons[(int)HuntingCaptureTool.Hand],
                HuntingSessionPhase.Hunting when capture.Tutorial?.Phase == FirstHuntStep.PlaceBait &&
                    capture.tool != HuntingCaptureTool.Bait => buttons[(int)HuntingCaptureTool.Bait],
                _ => null
            };
            if (next && next.isActiveAndEnabled && next.IsInteractable())
                ZooSpotlight.Focus(canvas.transform, (RectTransform)next.transform,
                    fromLeft: session.Phase == HuntingSessionPhase.Hunting);
            else ZooSpotlight.Clear(canvas.transform);
        }

        void ShowFirstPreparation()
        {
            if (editingLoadout)
            {
                if (explainedGear) return;
                explainedGear = true;
                FirstLesson(Word("장비 장착", "Equip gear"),
                    Word("먼저 [[삼베 로프]]를 누르고, 동물을 유인할 [[기본 먹이]]도 장착하세요.\n로프는 계속 쓸 수 있고 먹이는 놓을 때마다 1개씩 줄어요.",
                        "Equip the [[Hemp Rope]], then the [[starter bait]].\nYour rope is reusable. Each bait placement uses one portion."));
                return;
            }
            bool ready = session.FirstGearReady;
            firstEquip.interactable = !ready;
            firstEquip.image.color = ready ? new Color32(42, 89, 75, 255) : new Color32(255, 202, 76, 255);
            var label = firstEquip.GetComponentInChildren<Text>();
            label.color = ready ? Color.white : DayPanel;
            label.text = ready ? Word("로프와 먹이 장착 완료", "Rope and bait equipped") : Word("장비 장착", "EQUIP GEAR");
            if (explainedDeparture) return;
            explainedDeparture = true;
            FirstLesson(Word("첫 사냥", "First hunt"),
                Word("초원섬에 도착했어요! [[토끼와 얼룩말]]을 포획할 때까지 시간은 흐르지 않아요.\n먼저 [[장비 장착]]을 눌러 볼까요?",
                    "Welcome to Grassland Island! Time stands still until you catch the [[rabbit and zebra]].\nTap [[EQUIP GEAR]] to get started."));
        }

        bool FirstToolAvailable(HuntingCaptureTool tool)
        {
            if (!capture.Tutorial.AllowsInput || !firstTarget) return false;
            return tool == capture.Tutorial.RequiredTool;
        }

        void UpdateFirstHunt()
        {
            var lesson = capture.Tutorial;
            if (lesson == null) return;
            var animal = lesson.Target;
            if (animal && (!firstTarget || firstTarget.Agent != animal))
                firstTarget = animal.GetComponent<HuntingCaptureTarget>();
            if (firstCamera && animal && !input.IsPointerCaptured)
            {
                var focus = animal.IsHidden && lesson.SecondAnimal ? lesson.BaitPoint :
                    animal.transform.position + Vector3.up * .6f;
                float follow = shownLesson.HasValue ? 1 - Mathf.Exp(-10f * Time.unscaledDeltaTime) : 1f;
                firstCamera.focus = Vector3.Lerp(firstCamera.focus, focus, follow);
                input.targetCamera.orthographicSize = Mathf.Clamp(6, firstCamera.minZoom, firstCamera.maxZoom);
                firstCamera.ApplyView();
            }
            if (lesson.Phase != shownLesson)
            {
                shownLesson = lesson.Phase;
                switch (lesson.Phase)
                {
                    case FirstHuntStep.Intro:
                        FirstLesson(Word("동물의 은신처", "A hiding place"),
                            Word("놀란 동물은 [[동굴]]로 도망가요. 잠깐 기다리면 스스로 나오기도 해요.\n먼저 [[토끼]]를 따라가 볼까요?",
                                "Startled animals hide in [[caves]]. Some come back out on their own.\nLet's follow the [[rabbit]] first."), lesson.BeginEscape);
                        break;
                    case FirstHuntStep.PlaceBait:
                        FirstLesson(Word("먹이로 유인하기", "Lure it out"),
                            Word("얼룩말이 동굴에서 나오지 않네요. [[먹이]]를 선택하고 동굴 앞 [[노란 원]] 안을 눌러 보세요.",
                                "The zebra is staying inside. Select [[BAIT]], then tap the [[yellow circle]] outside the cave."));
                        break;
                    case FirstHuntStep.Aim:
                        capture.SelectTool(HuntingCaptureTool.Rope);
                        FirstLesson(Word("다시 나왔어요", "Back in sight"),
                            Word("이제 로프를 걸어 볼까요? [[노란 선]]을 따라 동물 주위에 [[원]]을 한 바퀴 그리고 손을 떼세요.",
                                "Trace a [[full circle]] around the animal along the [[yellow line]], then lift your finger."));
                        break;
                    case FirstHuntStep.Eating:
                        capture.SelectTool(HuntingCaptureTool.Rope);
                        FirstLesson(Word("지금이 기회예요!", "Now's your chance!"),
                            Word("먹이를 먹는 동안 동물 주위에 [[원]]을 그리고 로프를 당기세요. HP가 0이 되면 [[손]]으로 포획해요.",
                                "While it eats, draw a [[circle]] and pull the rope. At zero HP, use [[HAND]] to collect it."));
                        break;
                    case FirstHuntStep.Pull:
                        firstArcStart = Time.unscaledTime;
                        if (capture.UsedCaptureCapacity == 0)
                            FirstLesson(Word("로프 당기기", "Pull the rope"),
                                Word("동물을 다시 누른 채 [[화살표 방향]]으로 끌어 주세요.\n로프를 팽팽하게 유지하다가 동물의 [[HP가 0]]이 되면 손을 떼세요.",
                                    "Press the animal again and drag [[along the arrow]].\nKeep the rope tight until [[HP reaches zero]], then release."));
                        break;
                    case FirstHuntStep.Second:
                        FirstLesson(Word("첫 포획 성공!", "First catch!"),
                            Word("토끼를 잡았어요! 놀란 [[얼룩말]]도 동굴로 달아나려 해요. 뒤따라가 봐요.",
                                "You caught the rabbit! The [[zebra]] is about to flee. Let's follow it to the cave."), lesson.BeginEscape);
                        break;
                }
            }
        }

        void DrawFirstGesture(bool visible, ref Rect bounds)
        {
            if (shownLesson == FirstHuntStep.PlaceBait && !firstDialog && capture.tool == HuntingCaptureTool.Bait)
            {
                firstStroke.gameObject.SetActive(true);
                float pulse = Mathf.Max(36, input.targetCamera.pixelHeight * .085f) * (1 + .08f * Mathf.Sin(Time.unscaledTime * 5));
                var point = capture.Tutorial.BaitScreen;
                firstArc.Clear();
                for (int i = 0; i <= 48; ++i)
                {
                    float angle = i * Mathf.PI / 24;
                    firstArc.Add(point + pulse * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
                }
                firstStroke.SetLine(firstArc);
                return;
            }
            bool trace = visible && !capture.IsPulling && FirstToolAvailable(HuntingCaptureTool.Rope) && capture.tool == HuntingCaptureTool.Rope;
            firstStroke.gameObject.SetActive(trace);
            if (!trace) return;
            if (shownLesson == FirstHuntStep.Pull)
            {
                // Show the retouch gesture next to the animal. The normal rope
                // renderer takes over as soon as the player grabs the animal.
                float h = input.targetCamera.pixelHeight;
                float t = Mathf.SmoothStep(0, 1, (Time.unscaledTime - firstArcStart) % 1.75f);
                Vector2 head = bounds.center + Vector2.right * (h * Mathf.Lerp(.10f, .21f, t));
                firstArc.Clear();
                firstArc.Add(bounds.center + Vector2.right * (.035f * h));
                firstArc.Add(head);
                firstArc.Add(head + new Vector2(-.024f, .018f) * h);
                firstArc.Add(head);
                firstArc.Add(head + new Vector2(-.024f, -.018f) * h);
                firstStroke.SetLine(firstArc);
                return;
            }
            // Trace around the same projected body as the capture check. Keep
            // the example visible under the player's stroke and clear of the HP bar.
            Vector2 center = bounds.center;
            float radius = input.targetCamera.pixelHeight * .136f;
            bounds.yMax = Mathf.Max(bounds.yMax, center.y + radius);
            int end = input.IsPointerCaptured ? 64 :
                Mathf.Clamp(Mathf.CeilToInt((Time.unscaledTime - firstArcStart) % 2.5f * 48f), 2, 64);
            firstArc.Clear();
            for (int i = 0; i <= end; ++i)
            {
                float a = i * (2 * Mathf.PI / 64);
                firstArc.Add(center + radius * new Vector2(Mathf.Sin(a), Mathf.Cos(a)));
            }
            firstStroke.SetLine(firstArc);
        }

        string FirstHuntHint()
        {
            if (shownLesson == FirstHuntStep.Fleeing)
                return Word("동물이 동굴로 도망가고 있어요.", "The animal is running into a cave.");
            if (shownLesson == FirstHuntStep.PlaceBait)
                return capture.tool != HuntingCaptureTool.Bait ? Word("아래에서 ‘먹이’를 선택하세요.", "Select BAIT below.")
                    : capture.LastPlacement == HuntingFieldPlacementResult.Unavailable
                    ? Word("먹이를 놓지 못했어요. 저장 공간을 확인하고 다시 눌러 주세요.", "Check free space and try placing bait again.")
                    : Word("노란 원 안을 눌러 먹이를 놓으세요.", "Tap inside the yellow ring to place bait.");
            if (shownLesson is FirstHuntStep.Waiting or FirstHuntStep.Returning)
                return Word("동굴 입구를 잘 살펴보세요.", "Watch the cave entrance.");
            if (shownLesson == FirstHuntStep.Pull)
                return firstTarget && firstTarget.IsExhausted && capture.IsPulling
                    ? Word("당기기 성공! 이제 손을 떼세요.", "Great pull! Release now.")
                    : capture.IsApplyingPull ? Word("그대로 유지하세요. HP가 줄고 있어요!", "Hold there! HP is going down.")
                    : capture.IsPulling ? Word("바깥쪽으로 조금 더 끌어 주세요.", "Drag a little farther away.")
                    : Word("동물을 다시 누른 채 화살표 방향으로 끌어 주세요.", "Press the animal again and drag along the arrow.");
            if (firstTarget && firstTarget.IsReadyForCollection)
                return capture.tool == HuntingCaptureTool.Hand
                    ? Word("동물을 눌러 포획하세요.", "Tap the animal to collect it.")
                    : Word("‘손’을 선택한 뒤 동물을 눌러 포획하세요.", "Select HAND, then tap the animal.");
            return capture.tool == HuntingCaptureTool.Rope
                ? Word("동물을 한 바퀴 둘러 그리고 손을 떼세요.", "Draw a full circle around the animal and release.")
                : Word("‘로프’를 선택하세요.", "Select ROPE.");
        }
    }
}
