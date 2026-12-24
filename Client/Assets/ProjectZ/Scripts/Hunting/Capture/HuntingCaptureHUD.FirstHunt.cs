using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class HuntingCaptureHUD
    {
        Button firstEquip, firstRope;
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
                if (tool != HuntingCaptureTool.Hand && tool != HuntingCaptureTool.Rope)
                {
                    buttons[i].gameObject.SetActive(false);
                    continue;
                }
                var rect = (RectTransform)buttons[i].transform;
                int column = tool == HuntingCaptureTool.Hand ? 0 : 1;
                rect.anchorMin = new Vector2(column * .5f, .5f);
                rect.anchorMax = new Vector2((column + 1) * .5f, .5f);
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
                HuntingSessionPhase.Preparing when !session.FirstRopeEquipped => editingLoadout ? firstRope : firstEquip,
                HuntingSessionPhase.Preparing or HuntingSessionPhase.Finished => sessionAction,
                HuntingSessionPhase.Hunting when capture.Tutorial?.Phase == FirstHuntStep.Collect &&
                    capture.tool != HuntingCaptureTool.Hand => buttons[(int)HuntingCaptureTool.Hand],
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
                    Word("로프는 여러 번 쓸 수 있어요. 탄약, 유인 장비, 함정, 와이어는 한 번 쓰면 사라져요.\n[[삼베 로프]]를 누르고 [[설정 완료]]를 눌러 주세요.",
                        "Ropes can be reused. Ammo, lures, traps and wires are consumed on use.\nTap the [[Hemp Rope]], then tap [[DONE]]."));
                return;
            }
            bool ready = session.FirstRopeEquipped;
            firstEquip.interactable = !ready;
            firstEquip.image.color = ready ? new Color32(42, 89, 75, 255) : new Color32(255, 202, 76, 255);
            var label = firstEquip.GetComponentInChildren<Text>();
            label.color = ready ? Color.white : DayPanel;
            label.text = ready ? Word("삼베 로프 장착 완료", "Hemp Rope equipped") : Word("장비 장착", "EQUIP GEAR");
            if (explainedDeparture) return;
            explainedDeparture = true;
            FirstLesson(Word("첫 사냥", "First hunt"),
                Word("초원섬에 도착했어요! [[두 마리]]를 포획할 때까지 시간은 흐르지 않아요.\n먼저 [[장비 장착]]을 눌러 볼까요?",
                    "Welcome to Grassland Island! The clock will stay still until you catch [[two animals]].\nTap [[EQUIP GEAR]] to get started."));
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
            if (firstCamera && animal && !animal.IsHidden && !input.IsPointerCaptured)
            {
                var focus = animal.transform.position + Vector3.up * .6f;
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
                    case FirstHuntStep.Aim:
                        FirstLesson(Word("포획 방법", "How to catch"),
                            Word("로프를 들었어요. [[노란 선]]을 따라 동물 주위에 [[원]]을 한 바퀴 그리고 손을 떼세요.",
                                "Your rope is ready. Trace a [[full circle]] around the animal along the [[yellow line]], then lift your finger."));
                        break;
                    case FirstHuntStep.Hidden:
                        FirstLesson(Word("동굴로 숨었어요", "Into the cave"),
                            Word("놀란 동물은 [[숲속]]이나 [[바위 동굴]]로 도망가기도 해요.\n잠깐 기다려 볼까요?",
                                "Startled animals may hide in [[forests]] or [[rocky caves]]. Let's wait here a moment."),
                            () => lesson.ConfirmHidden());
                        break;
                    case FirstHuntStep.Retry:
                        capture.SelectTool(HuntingCaptureTool.Rope);
                        FirstLesson(Word("다시 나왔어요", "Back in sight"),
                            Word("숨었던 동물이 이렇게 돌아오기도 해요.\n다시 동물 주위에 [[원]]을 그려 [[로프]]를 걸어 주세요.",
                                "Animals can come back out! Draw another [[circle]] around it to attach the [[rope]]."));
                        break;
                    case FirstHuntStep.Pull:
                        firstArcStart = Time.unscaledTime;
                        if (capture.UsedCaptureCapacity == 0)
                            FirstLesson(Word("로프 당기기", "Pull the rope"),
                                Word("동물을 다시 누른 채 [[화살표 방향]]으로 끌어 주세요.\n로프를 팽팽하게 유지하다가 동물의 [[HP가 0]]이 되면 손을 떼세요.",
                                    "Press the animal again and drag [[along the arrow]].\nKeep the rope tight until [[HP reaches zero]], then release."));
                        break;
                    case FirstHuntStep.Second:
                        capture.SelectTool(HuntingCaptureTool.Rope);
                        FirstLesson(Word("첫 포획 성공!", "First catch!"),
                            Word("이제 [[한 마리]] 더 포획해 볼까요?\n동물 주위에 원을 그리고 로프를 당긴 뒤, [[손]]을 선택해 동물을 눌러 주세요.",
                                "Let's catch [[one more animal]]!\nCircle it, pull the rope, select [[HAND]], then tap the animal."));
                        break;
                }
            }
        }

        void DrawFirstGesture(bool visible, ref Rect bounds)
        {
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
            if (shownLesson == FirstHuntStep.Hidden)
                return Word("동물이 동굴에 숨었어요.", "The animal is hiding in a cave.");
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
