using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        bool awayPaused, awayUnfocused, awayWriteFailed;
        bool inputSuspended => awayPaused || awayUnfocused;
        ZooAwayReceipt awayReceipt;
        RectTransform awayShade, awayBox;

        internal void OfflineFocus(bool focused)
        {
            awayUnfocused = !focused;
            OnAvailabilityChanged();
        }

        internal void OfflinePause(bool paused)
        {
            awayPaused = paused;
            OnAvailabilityChanged();
        }

        void OnAvailabilityChanged()
        {
            // Only transient input is suspended. Visitor traffic continues on the live clock.
            if (guests != null) guests.Foreground = !inputSuspended;
            if (!inputSuspended) return;
            SuspendOfficeGestures();
            SuspendShelterBill();
        }

        void CollectAway()
        {
            var harbor = guests.Harbor;
            var priorWork = herd.Data.work;
            long priorTrip = herd.Data.visits.voyage;
            if (!herd.Store.SettleAbsence(
                id => guests.Roads.CanView(herd.Pen(id), herd),
                kiosk => guests.Roads.CanBuild(kiosk.cell), out var receipt,
                harbor.sailingSeconds, harbor.dockSeconds, harbor.gapSeconds, id => herd.Pen(id)))
            {
                awayWriteFailed = true;
                return;
            }
            awayWriteFailed = false;
            lastUnpaidCount = herd.Data.UnpaidStaff;
            if (receipt.seconds == 0) return;
            RefreshTradingWork(priorWork);
            guests.ResumeAfterAbsence(priorTrip);
            if (editing) guests.SetEditing(true);
            if (receipt.seconds < 60 && receipt.Total == 0 && receipt.wages == 0 && herd.Data.UnpaidStaff == 0) return;
            awayReceipt.seconds += receipt.seconds;
            awayReceipt.visitors += receipt.visitors;
            awayReceipt.tickets += receipt.tickets;
            awayReceipt.shops += receipt.shops;
            awayReceipt.feed += receipt.feed;
            awayReceipt.shelterPayment += receipt.shelterPayment;
            awayReceipt.commission += receipt.commission;
            awayReceipt.transport += receipt.transport;
            awayReceipt.kioskRent += receipt.kioskRent;
            awayReceipt.wages += receipt.wages;
            awayReceipt.cared += receipt.cared;
            awayReceipt.hungry = receipt.hungry;
            awayReceipt.stressed = receipt.stressed;
        }

        bool TickOffline()
        {
            if (!savingEnabled) return false;
            if (switchingScene || OpeningShowActive) return false;
            if (herd.Store.AwayPending && !awayWriteFailed)
            {
                CollectAway();
                CloseAwayPanel(false);
                UpdateLifeUI();
            }
            // Present the park receipt after returning to its enabled canvas.
            if (Shopping || InOffice || HuntReceiptOpen || FirstReturnOpen || parkGuide || editing || OperationsOpen) return false;
            if (!awayWriteFailed && awayReceipt.seconds == 0) return false;
            PlacePins();
            if (!awayShade) ShowAwayReport();
            awayBox.localScale = Vector3.one * Mathf.Clamp(Mathf.Min(
                (safe.rect.width - 32) / 572, (safe.rect.height - 32) / 542), .4f, 1f);
            AnimateGold();
            return true;
        }

        void CloseAwayPanel(bool acknowledge)
        {
            if (awayShade)
            {
                awayShade.gameObject.SetActive(false);
                Destroy(awayShade.gameObject);
                awayShade = null;
            }
            if (acknowledge && !awayWriteFailed) awayReceipt = default;
            if (acknowledge) awayWriteFailed = false; // The next tick retries the entire snapshot.
            tracking = false;
        }

        void ShowAwayReport()
        {
            tracking = false;
            awayShade = Panel(safe, "Away report", Mid, 0, 0, 0, 0, new Color(.02f,.13f,.11f,.61f), 0, true);
            awayShade.anchorMin = BL;
            awayShade.anchorMax = TR;
            awayShade.GetComponent<Image>().raycastTarget = true;
            if (awayWriteFailed)
            {
                awayBox = Panel(awayShade, "Retry payment", Mid, 0, 0, 572, 250, Cream, 32);
                Copy(awayBox, Word("오프라인 정산 보류", "Offline payout pending"), 0, 80, 520, 45, 27, Ink, TextAnchor.MiddleCenter);
                Copy(awayBox, SaveError, 0, 15, 510, 54, 20, Danger, TextAnchor.MiddleCenter);
                ButtonAt(awayBox, "Retry offline", Word("다시 시도", "Retry"), ZooIcon.Check, 0, -65, 240, 55,
                    Emerald, Color.white, () => CloseAwayPanel(true), 22);
                return;
            }

            var r = awayReceipt;
            awayBox = Panel(awayShade, "Offline earnings", Mid, 0, 0, 572, 542, Cream, 32);
            Glyph(awayBox, ZooIcon.Chart, -230, 220, 37, Forest);
            Copy(awayBox, Word("자리를 비운 동안", "While you were away"), 14, 220, 430, 50, 29, Ink);
            long days = r.seconds / ZooVisits.SecondsPerDay;
            string time = GameClockText(r.seconds % ZooVisits.SecondsPerDay);
            string elapsed = days > 0 ? Word($"게임 {days:N0}일 {time}", $"{days:N0}d {time} in-game")
                : Word($"게임 {time}", $"{time} in-game");
            Copy(awayBox, Word($"{elapsed} 경과   ·   입장객 {r.visitors:N0}명", $"{elapsed} away   ·   {r.visitors:N0} visitors"),
                0, 169, 508, 40, 20, Forest, TextAnchor.MiddleCenter);
            var rows = Panel(awayBox, "Sales", Mid, 0, 70, 514, 146, Color.white, 20, true);
            void Row(int i, ZooIcon icon, string title, long amount)
            {
                int y = 45 - 45*i;
                Glyph(rows, icon, -226, y, 26, Forest);
                Copy(rows, title, -80, y, 230, 40, 19, Faded);
                Copy(rows, $"{amount:N0} G", 133, y, 202, 40, 22, Ink, TextAnchor.MiddleRight);
            }
            Row(0, ZooIcon.Tag, Word("입장료와 세트 보너스", "Tickets and bonuses"), r.tickets);
            Row(1, ZooIcon.Shop, Word("매점 판매", "Shop sales"), r.shops);
            Row(2, ZooIcon.Carrot, Word("먹이 판매", "Feed sales"), r.feed);
            var total = Panel(awayBox, "Paid", Mid, 0, -47, 514, 75, Honey, 18, true);
            Glyph(total, ZooIcon.Coin, -224, 0, 35, Color.white);
            Copy(total, Word($"직원 일당 −{r.wages:N0} G\n수수료 −{r.commission:N0} · 매점료 −{r.kioskRent:N0}\n운송 −{r.transport:N0} · 보호 −{r.shelterPayment:N0}",
                $"Wages −{r.wages:N0} G\nFees −{r.commission:N0} · Rent −{r.kioskRent:N0}\nFerry −{r.transport:N0} · Care −{r.shelterPayment:N0}"),
                -54, 0, 292, 70, 16, Ink);
            Copy(total, $"{r.Total - r.shelterPayment:+#,0;-#,0;0} G", 163, 0, 145, 46, 24, Ink, TextAnchor.MiddleRight);
            bool warning = r.hungry > 0 || r.stressed > 0;
            Copy(awayBox, Word($"자동 돌봄 {r.cared}마리   ·   배고픔 {r.hungry}마리   ·   스트레스 한계 {r.stressed}명",
                $"Cared for {r.cared}   ·   Hungry {r.hungry}   ·   Stressed {r.stressed}"), 0, -108, 525, 35, 19,
                warning ? Danger : Forest, TextAnchor.MiddleCenter);
            int unpaid = herd.Data.UnpaidStaff;
            Copy(awayBox, unpaid > 0 ? Word($"일당 미납으로 {unpaid}명이 업무를 멈췄어요. 사무실에서 지급해 주세요.",
                $"{unpaid} staff suspended. Pay their wages in the office.") : warning ? Word("배고픔과 스트레스 한계는 인기와 돌봄 효율을 낮춰요", "Hunger and high stress reduce appeal and care speed")
                : Word("영업시간에 방문한 손님만 정산해요", "Only open hours earn visitor income"),
                0, -146, 518, 42, 17, unpaid > 0 ? Danger : Faded, TextAnchor.MiddleCenter);
            ButtonAt(awayBox, "Close offline", Word("확인", "OK"), ZooIcon.Check, 0, -212, 250, 56,
                Emerald, Color.white, () => CloseAwayPanel(true), 22);
        }
    }
}
