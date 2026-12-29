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
        const int AwayWidth = 956, AwayHeight = 626;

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
            if (receipt.seconds < 60 && receipt.Gross == 0 && receipt.Total == 0 && receipt.shelterBilled == 0 &&
                receipt.shelterDebt == 0 && receipt.wageDebt == 0 && receipt.rentDebt == 0 &&
                receipt.portions == 0 && receipt.cared == 0 && !receipt.stopped) return;
            awayReceipt.seconds += receipt.seconds;
            awayReceipt.visitors += receipt.visitors;
            awayReceipt.tickets += receipt.tickets;
            awayReceipt.shops += receipt.shops;
            awayReceipt.feed += receipt.feed;
            awayReceipt.shelterBilled += receipt.shelterBilled;
            awayReceipt.shelterPaid += receipt.shelterPaid;
            awayReceipt.shelterPayment += receipt.shelterPayment;
            awayReceipt.commission += receipt.commission;
            awayReceipt.transport += receipt.transport;
            awayReceipt.kioskRent += receipt.kioskRent;
            awayReceipt.wages += receipt.wages;
            awayReceipt.portions += receipt.portions;
            awayReceipt.cared += receipt.cared;
            awayReceipt.hungry = receipt.hungry;
            awayReceipt.stressed = receipt.stressed;
            awayReceipt.balance = receipt.balance;
            awayReceipt.shelterDebt = receipt.shelterDebt;
            awayReceipt.wageDebt = receipt.wageDebt;
            awayReceipt.rentDebt = receipt.rentDebt;
            awayReceipt.unpaidStaff = receipt.unpaidStaff;
            awayReceipt.unpaidKiosks = receipt.unpaidKiosks;
            awayReceipt.stopped = receipt.stopped;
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
            awayBox.localScale = Vector3.one * Mathf.Clamp01(Mathf.Min(
                (safe.rect.width - 32) / awayBox.rect.width, (safe.rect.height - 32) / awayBox.rect.height));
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
            awayBox = Panel(awayShade, "Offline earnings", Mid, 0, 0, AwayWidth, AwayHeight, Cream, 32);
            Glyph(awayBox, ZooIcon.Chart, -425, 264, 38, Forest);
            Copy(awayBox, Word("자리를 비운 동안", "While you were away"), -211, 264, 365, 52, 30, Ink);
            long days = r.seconds / ZooVisits.SecondsPerDay;
            string time = GameClockText(r.seconds % ZooVisits.SecondsPerDay);
            string elapsed = days > 0 ? Word($"게임 {days:N0}일 {time}", $"{days:N0}d {time} in-game")
                : Word($"게임 {time}", $"{time} in-game");
            Copy(awayBox, Word($"{elapsed} 경과   ·   입장객 {r.visitors:N0}명", $"{elapsed} away   ·   {r.visitors:N0} visitors"),
                217, 264, 456, 44, 19, Forest, TextAnchor.MiddleRight);

            string Debit(long amount) => amount == 0 ? "0 G" : $"−{amount:N0} G";
            RectTransform Section(string key, int x, int y, ZooIcon icon, string title, string sum)
            {
                var card = Panel(awayBox, key, Mid, x, y, 442, 190, Color.white, 20, true);
                Glyph(card, icon, -188, 64, 28, Emerald);
                Copy(card, title, -88, 64, 154, 36, 22, Forest);
                Copy(card, sum, 96, 64, 208, 36, 23, Forest, TextAnchor.MiddleRight);
                return card;
            }
            void Row(RectTransform card, int index, string title, string value, bool alert = false)
            {
                int y = 24 - 31 * index;
                Copy(card, title, -94, y, 212, 29, 18, alert ? Danger : Faded);
                Copy(card, value, 111, y, 178, 29, 19, alert ? Danger : Ink, TextAnchor.MiddleRight);
            }

            var sales = Section("Sales", -228, 126, ZooIcon.Tag, Word("수익", "Revenue"), $"+{r.Gross:N0} G");
            Row(sales, 0, Word("입장권과 세트 보너스", "Tickets and bonuses"), $"{r.tickets:N0} G");
            Row(sales, 1, Word("체험 먹이 판매", "Guest feed"), $"{r.feed:N0} G");
            Row(sales, 2, Word("매점 판매", "Shop sales"), $"{r.shops:N0} G");
            Row(sales, 3, Word("여객선", "Ferry"), r.stopped ? Word("운송료 부족", "Fare unpaid")
                : Word("운항 가능", "Available"), r.stopped);

            var animals = Section("Animals", 228, 126, ZooIcon.Paw, Word("동물 관리", "Animal care"), Debit(r.shelterPaid + r.shelterPayment));
            Row(animals, 0, Word("정기 보호비 납부", "Shelter fees paid"), Debit(r.shelterPaid));
            Row(animals, 1, Word("기존 미납금 상환", "Prior debt repaid"), Debit(r.shelterPayment));
            Row(animals, 2, Word("남은 보호비 미납", "Shelter balance due"), $"{r.shelterDebt:N0} G", r.shelterDebt > 0);
            Row(animals, 3, Word("자동 급여 사료", "Keeper feed used"), Word($"{r.portions:N0}개", $"{r.portions:N0} portions"));

            var staff = Section("Staff", -228, -78, ZooIcon.Keeper, Word("직원", "Staff"), Debit(r.wages));
            Row(staff, 0, Word("지급한 일당", "Wages paid"), Debit(r.wages));
            Row(staff, 1, Word($"일당 미납 · {r.unpaidStaff}명", $"Unpaid · {r.unpaidStaff} staff"), $"{r.wageDebt:N0} G", r.wageDebt > 0);
            Row(staff, 2, Word("자동 돌봄", "Animals cared for"), Word($"{r.cared}마리", $"{r.cared}"));
            Row(staff, 3, Word("스트레스 한계", "Stressed staff"), Word($"{r.stressed}명", $"{r.stressed}"), r.stressed > 0);

            var fees = Section("Fees", 228, -78, ZooIcon.Shop, Word("운영 비용", "Fees"), Debit(r.Fees));
            Row(fees, 0, Word("매점 관리비", "Rent paid"), Debit(r.kioskRent));
            Row(fees, 1, Word("여객선 운송료", "Ferry fares"), Debit(r.transport));
            Row(fees, 2, Word("판매 수수료", "Sales commissions"), Debit(r.commission));
            Row(fees, 3, Word($"관리비 미납 · {r.unpaidKiosks}곳", $"Rent due · {r.unpaidKiosks} shops"), $"{r.rentDebt:N0} G", r.rentDebt > 0);

            var total = Panel(awayBox, "Paid", Mid, -103, -220, 690, 62, Honey, 18, true);
            Glyph(total, ZooIcon.Coin, -310, 0, 33, Ink);
            Copy(total, Word("골드 변동", "Gold change"), -216, 0, 132, 40, 21, Ink);
            Copy(total, $"{r.Total:+#,0;-#,0;0} G", -38, 0, 224, 40, 24, Ink, TextAnchor.MiddleRight);
            Copy(total, Word($"잔액 {r.balance:N0} G", $"Balance {r.balance:N0} G"), 206, 0, 234, 40, 18, Ink, TextAnchor.MiddleRight);
            bool suspended = r.unpaidStaff > 0 || r.unpaidKiosks > 0;
            string hint = suspended ? Word("미납 일당과 관리비를 내면 업무와 영업이 재개돼요.", "Pay overdue wages and rent to resume work.")
                : r.shelterDebt > 0 ? Word("보호비를 정산해야 새로 입소할 수 있어요.", "Settle shelter debt to admit new animals.")
                : Word("사료와 매점 재료는 보유 재고에서 사용했어요.", "Feed and supplies came from existing stock.");
            Copy(awayBox, Word($"배고픔 {r.hungry}마리", $"Hungry animals {r.hungry}") + "   ·   " + hint,
                -103, -275, 690, 35, 17, suspended || r.hungry > 0 || r.shelterDebt > 0 ? Danger : Faded, TextAnchor.MiddleCenter);
            ButtonAt(awayBox, "Close offline", Word("확인", "OK"), ZooIcon.Check, 356, -236, 183, 76,
                Emerald, Color.white, () => CloseAwayPanel(true), 22);
        }
    }
}
