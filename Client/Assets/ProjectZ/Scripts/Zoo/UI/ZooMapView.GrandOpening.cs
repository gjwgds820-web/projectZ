using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text launchPark, welcomeText;
        RectTransform welcomeLayer, welcomeFrame, ticketBubble;
        float firstTicketTime;

        void ShowFirstTicket(int count, int fare)
        {
            if (!OpeningShowActive || firstTicketTime >= 0 || count < 1) return;
            firstTicketTime = welcomeTime;
            ticketBubble = Panel(welcomeFrame, "First ticket", Mid, 0, 0, 286, 60, Ink, 27, true);
            Glyph(ticketBubble, ZooIcon.Coin, -113, 0, 34, Honey);
            Copy(ticketBubble, Word($"표 구매 {count}장", $"Tickets ×{count}"), -36, 0, 116, 39, 21,
                Cream, TextAnchor.MiddleCenter);
            Copy(ticketBubble, $"+{fare:N0} G", 77, 0, 110, 39, 23, Honey, TextAnchor.MiddleCenter);
        }

        void FollowFirstTicket(Vector3 subject)
        {
            if (!ticketBubble) return;
            float elapsed = welcomeTime - firstTicketTime;
            if (elapsed >= 3.25f)
            {
                ticketBubble.gameObject.SetActive(false);
                ticketBubble = null;
                return;
            }
            var screen = (Vector2)view.WorldToScreenPoint(subject + Vector3.up * 2.35f);
            float scale = Mathf.Min(1, (welcomeFrame.rect.width - 20) / 286);
            ticketBubble.localScale = Vector3.one * scale * Mathf.Lerp(.86f, 1f, Mathf.Clamp01(elapsed * 6));
            float half = 148 * canvas.scaleFactor * scale;
            screen.x = Mathf.Clamp(screen.x, lastSafeArea.xMin + half, lastSafeArea.xMax - half);
            screen.y = Mathf.Clamp(screen.y + (44 + 6 * elapsed) * canvas.scaleFactor,
                lastSafeArea.yMin + 142 * canvas.scaleFactor, lastSafeArea.yMax - 42 * canvas.scaleFactor);
            SetMapPin(ticketBubble, screen);
        }
        CanvasGroup hiddenHud;
        ZooFireworks fireworks;
        float welcomeTime, outroTime;
        bool previousControls;
        bool OpeningShowActive => welcomeLayer != null;

        void StartOpeningShow()
        {
            if (!savingEnabled || editing || Shopping || switchingScene || OpeningShowActive || page != Page.Home ||
                FirstStepsActive || FirstReturnOpen || parkGuide) return;
            if (!guests.OpenPark())
            {
                Notify(guests.CanWelcomeGuests ? SaveError :
                    Word("먼저 길이 이어진 사육장에 동물을 배치해 주세요", "Place an animal in a connected habitat first."));
                return;
            }
            ZooSpotlight.Clear(canvas.transform);
            tracking = flying = following = false;
            previousControls = navigation.enabled;
            navigation.enabled = false;
            welcomeTime = outroTime = 0;
            firstTicketTime = -1;
            hiddenHud = safe.gameObject.AddComponent<CanvasGroup>();
            hiddenHud.blocksRaycasts = hiddenHud.interactable = false;
            hiddenHud.alpha = 0;
            welcomeLayer = At(canvas.transform, "Opening day", Mid, 0, 0, 0, 0);
            welcomeLayer.anchorMin = Vector2.zero;
            welcomeLayer.anchorMax = Vector2.one;
            var sky = At(welcomeLayer, "Fireworks", Mid, 0, 0, 0, 0);
            sky.anchorMin = Vector2.zero;
            sky.anchorMax = Vector2.one;
            fireworks = sky.gameObject.AddComponent<ZooFireworks>();
            fireworks.raycastTarget = false;
            var frame = welcomeFrame = At(welcomeLayer, "Safe frame", Mid, 0, 0, 0, 0);
            frame.anchorMin = safe.anchorMin;
            frame.anchorMax = safe.anchorMax;
            var strip = Panel(frame, "First visitors", Bottom, 0, 68, 478, 70, Pine, 35, true);
            Glyph(strip, ZooIcon.Paw, -200, 0, 38, Honey);
            welcomeText = Copy(strip, "", 22, 0, 396, 48, 23, Cream, TextAnchor.MiddleCenter);
            var skip = ButtonAt(frame, "Skip tour", Word("건너뛰기", "Skip"), ZooIcon.Arrow,
                0, 0, 152, 54, Pine, Cream, () => StopOpeningShow(true), 19);
            Anchor(skip, Vector2.one, new Vector2(-100, -54));
            WelcomeCamera(0);
        }

        void TickOpeningShow()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                StopOpeningShow(true);
                return;
            }
            float step = Mathf.Min(.2f, Time.deltaTime);
            welcomeTime += step;
            guests.Tick(step);
            foreach (var actor in actors.Values) actor.Advance(step);
            UpdateParkLight();
            WelcomeCamera(step);
        }

        void WelcomeCamera(float step)
        {
            if (fireworks && fireworks.enabled)
            {
                fireworks.Seconds = welcomeTime;
                if (welcomeTime > 3.8f) fireworks.enabled = false;
            }
            var stage = guests.WelcomeFrame(out var guest, out var animal);
            if (stage == ZooVisitors.WelcomeStep.Complete)
            {
                welcomeText.text = Word("첫 관람을 마쳤어요!", "Your first tour is complete!");
                outroTime += step;
            }
            else
            {
                welcomeText.text = stage switch
                {
                    ZooVisitors.WelcomeStep.Arrival => Word("동물원이 문을 열었어요!", "The zoo is open!"),
                    ZooVisitors.WelcomeStep.Watch => Word("첫 손님이 동물을 구경하고 있어요", "Your first visitors are watching!"),
                    ZooVisitors.WelcomeStep.Feed => Word("개장 기념 먹이 주기 체험", "Opening day feeding"),
                    _ => Word("첫 손님을 따라가 볼까요?", "Follow your first visitors")
                };
                var target = (guest + animal) * .5f;
                target.y = 0;
                float distance = Vector3.Distance(guest, animal);
                float zoom = stage == ZooVisitors.WelcomeStep.Arrival ? 9.8f :
                    Mathf.Max(navigation.minZoom, 1.65f + .69f * distance);
                float blend = 1f - Mathf.Exp(-(welcomeTime < 1.6f ? 2.6f : 6f) * step);
                navigation.focus = Vector3.Lerp(navigation.focus, target, blend);
                view.orthographicSize = Mathf.Lerp(view.orthographicSize, zoom, blend);
                navigation.ApplyView();
            }
            FollowFirstTicket(guest);
            if (outroTime > 1.65f || welcomeTime > 100f) StopOpeningShow(true);
        }

        void StopOpeningShow(bool restore)
        {
            if (!OpeningShowActive) return;
            guests.EndWelcome();
            welcomeLayer.gameObject.SetActive(false);
            Destroy(welcomeLayer.gameObject);
            welcomeLayer = ticketBubble = null;
            if (hiddenHud)
            {
                hiddenHud.alpha = 1;
                hiddenHud.interactable = hiddenHud.blocksRaycasts = true;
                Destroy(hiddenHud);
            }
            if (navigation) navigation.enabled = previousControls;
            if (!restore) return;
            tracking = false;
            SaveLife();
            ShowHome();
            Notify(Word("동물원 개장 완료", "The zoo is open!"));
        }
    }
}
