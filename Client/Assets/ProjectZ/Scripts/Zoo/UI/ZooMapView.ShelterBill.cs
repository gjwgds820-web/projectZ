using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        Text shelterFeesButton, billOutstanding, billWallet, billExplanation, billHint, billPay, billClose;
        RectTransform billShade, billBox;
        bool shelterDebtSeen;
        long shownDebt, shownWallet;
        (long debt, int daily) shortcutFees;
        bool ShelterBillOpen => billShade != null;

        void RefreshShelterShortcut()
        {
            long debt = herd.Data.shelterDebt;
            int daily = debt > 0 ? 0 : herd.Store.DailyShelterTotal;
            if (shortcutFees == (debt, daily)) return;
            shortcutFees = (debt, daily);
            bool visible = debt > 0 || daily > 0;
            if (shelterFeesButton.transform.parent.gameObject.activeSelf != visible)
            {
                Show(shelterFeesButton, visible);
                if (lastWidth > 0) FitParkHud(lastWidth);
            }
            if (!visible) return;
            if (debt > 0)
                Change(shelterFeesButton, Word($"보호비 미납  {debt:N0} G", $"Due  {debt:N0} G"),
                    ZooIcon.Coin, Danger, Color.white);
            else
                Change(shelterFeesButton, Word($"하루 보호비  {daily:N0} G", $"Shelter/day  {daily:N0} G"),
                    ZooIcon.Coin, Cream, Forest);
        }

        void SuspendShelterBill()
        {
            CloseShelterBill();
            shelterDebtSeen = false;
        }

        // Run after offline and hunt receipts. Keep simulation and automatic repayment running.
        void TickShelterBill()
        {
            bool due = herd.Data.shelterDebt > 0;
            if (!due) shelterDebtSeen = false;
            if (ShelterBillOpen)
            {
                FitShelterBill();
                if (shownDebt != herd.Data.shelterDebt || shownWallet != herd.Data.Gold) RefreshShelterBill();
                return;
            }
            if (!due || shelterDebtSeen || editing || FirstStepsActive || tracking || offer != null ||
                hiringShade || storageShade || BondPanelOpen || hudMenu.gameObject.activeSelf ||
                page is not (Page.Home or Page.Arrivals)) return;
            OpenShelterBill();
        }

        void FitShelterBill()
        {
            float fit = Mathf.Min((safe.rect.width - 32) / billBox.sizeDelta.x, (safe.rect.height - 32) / billBox.sizeDelta.y);
            billBox.localScale = Vector3.one * Mathf.Clamp(fit, .1f, 1);
        }

        void OpenShelterBill()
        {
            if (!savingEnabled || ShelterBillOpen || switchingScene || Shopping || parkGuide || HuntReceiptOpen ||
                awayShade || offlineSuspended || herd.Store.AwayPending || OpeningShowActive) return;
            HideParkMenu();
            tracking = false;
            billShade = At(safe, "Shelter bill", Mid, 0, 0, 0, 0);
            billShade.anchorMin = BL;
            billShade.anchorMax = TR;
            var dim = Panel(billShade, "Dismiss bill", Mid, 0, 0, 0, 0, new Color(.02f,.13f,.11f,.61f), 0, true);
            dim.anchorMin = BL;
            dim.anchorMax = TR;
            dim.GetComponent<Image>().raycastTarget = true;
            Action(dim, CloseShelterBill);
            dim.GetComponent<Button>().transition = Selectable.Transition.None;

            billBox = Panel(billShade, "Shelter account", Mid, 0, 0, 556, 484, Cream, 32);
            FitShelterBill();
            Glyph(billBox, ZooIcon.Home, -224, 192, 36, Forest);
            Copy(billBox, Word("보호소 정산", "Shelter fees"), 23, 192, 428, 47, 28, Ink);
            var due = Panel(billBox, "Outstanding", Mid, 0, 126, 504, 66, new Color32(255, 235, 203, 255), 19, true);
            Glyph(due, ZooIcon.Coin, -215, 0, 36, Ink);
            Copy(due, Word("미납 보호비", "Amount due"), -98, 0, 176, 42, 22, Ink);
            billOutstanding = Copy(due, "", 107, 0, 238, 46, 27, Danger, TextAnchor.MiddleRight);
            var ledger = Panel(billBox, "Daily fees", Mid, 0, 29, 504, 102, Color.white, 19, true);
            Copy(ledger, Word($"하루 보호비  ·  {Sheltered}마리", $"Daily fees  ·  {Sheltered} animals"), -88, 22, 270, 40, 20, Forest);
            Copy(ledger, $"{herd.Store.DailyShelterTotal:N0} G", 136, 22, 180, 40, 21, Ink, TextAnchor.MiddleRight);
            Copy(ledger, Word("보유 골드", "Your gold"), -121, -21, 204, 40, 20, Forest);
            billWallet = Copy(ledger, "", 95, -21, 262, 40, 21, Ink, TextAnchor.MiddleRight);
            billExplanation = Copy(billBox, "", 0, -78, 508, 94, 19, Forest, TextAnchor.MiddleCenter);
            billHint = Copy(billBox, "", 0, -139, 512, 36, 18, Faded, TextAnchor.MiddleCenter);
            billClose = ButtonAt(billBox, "Close shelter bill", Word("닫기", "Close"), ZooIcon.Cross,
                -157, -190, 182, 60, Mist, Forest, CloseShelterBill);
            billPay = ButtonAt(billBox, "Pay shelter debt", "", ZooIcon.Coin, 100, -190, 296, 60,
                Emerald, Color.white, PayShelterBill);
            RefreshShelterBill();
        }

        void RefreshShelterBill()
        {
            shownDebt = herd.Data.shelterDebt;
            shownWallet = herd.Data.Gold;
            long payment = Math.Min(shownDebt, shownWallet);
            bool due = shelterDebtSeen = shownDebt > 0;
            billOutstanding.text = $"{shownDebt:N0} G";
            billOutstanding.color = due ? Danger : Emerald;
            billWallet.text = $"{shownWallet:N0} G";
            billExplanation.text = due
                ? Word("미납 중에도 동물은 계속 보호해요.\n납부 전에는 추가 입소와 귀환 동물 배치가 제한돼요.\n동물원 영업 수익의 50%로 미납액을 자동 납부해요.",
                    "Animals remain safe. New admissions and placement of new catches are paused until paid.\n50% of zoo sales goes toward the balance.")
                : Word("입소비에 첫날 보호비가 포함돼요.\n입소 후 실제 24시간이 지날 때마다\n각 동물의 입소비와 같은 금액이 청구돼요.",
                    "The admission fee covers the first day.\nEach animal renews at its grade rate every 24 real hours.");
            billHint.color = Faded;
            billHint.text = !due ? Word("미납된 보호비가 없어요", "All fees paid")
                : payment == 0 ? Word("골드가 생기면 직접 납부할 수도 있어요", "You can also pay directly when you have gold.")
                : payment < shownDebt ? Word($"일부 납부 후 미납액  {shownDebt - payment:N0} G", $"Still due after payment  {shownDebt - payment:N0} G")
                : Word($"납부 후 보유 골드  {shownWallet - payment:N0} G", $"Gold after payment  {shownWallet - payment:N0} G");
            Anchor(billClose, Mid, new Vector2(due ? -157 : 0, -190));
            Show(billPay, due);
            if (due) Change(billPay, payment == 0 ? Word("골드 부족", "Not enough gold")
                : Word($"{payment:N0} G 납부", $"Pay {payment:N0} G"), ZooIcon.Coin,
                payment > 0 ? Emerald : Pale, payment > 0 ? Color.white : Faded, payment > 0);
        }

        void PayShelterBill()
        {
            if (!ShelterBillOpen) return;
            // An animal can reach its 24-hour renewal while the payment window is open.
            if (!herd.Store.SettleShelterFees())
            {
                billHint.color = Danger;
                billHint.text = SaveError;
                return;
            }
            long payment = Math.Min(shownDebt, shownWallet);
            if (payment <= 0 || payment != Math.Min(herd.Data.Gold, herd.Data.shelterDebt))
            {
                RefreshShelterBill();
                billHint.text = Word("금액이 바뀌었어요. 다시 확인해 주세요.", "The amount changed. Please review it.");
                return;
            }
            bool paid = herd.Store.PayShelterDebt();
            UpdateLifeUI();
            RefreshShelterBill();
            if (!paid)
            {
                billHint.color = Danger;
                billHint.text = SaveError;
                return;
            }
            CloseShelterBill();
            Notify(Word($"보호비 {payment:N0} G를 납부했어요", $"Paid {payment:N0} G in shelter fees"));
        }

        void CloseShelterBill()
        {
            if (!billShade) return;
            billShade.gameObject.SetActive(false);
            Destroy(billShade.gameObject);
            billShade = billBox = null;
            tracking = false;
        }
    }
}
