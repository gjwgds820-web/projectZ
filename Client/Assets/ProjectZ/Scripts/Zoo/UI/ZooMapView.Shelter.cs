using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        sealed class ShelterRow
        {
            public RectTransform Box;
            public RawImage Portrait;
            public Image Ring;
            public Text Name, Detail, Time;
            public ZooAnimal Animal;
        }

        RectTransform journalBody, roster;
        Text rosterTitle, rosterCount, rosterSummary, rosterHint, transferAction, adoptAction;
        ShelterRow[] beds;
        int recordIndex;

        string ShelterStatus(ZooAnimal a) =>
            Word($"보호비 {herd.Store.DailyShelterFee(a):N0} G/일", $"Fee {herd.Store.DailyShelterFee(a):N0} G/day") +
            (a.locked ? Word(" · 잠금", " · Locked") : "");

        string ProfileHint() => herd.Data.shelterDebt > 0 ? UnpaidShelterFees :
            Current.Sheltered ? Word("배치나 분양 시 다음 보호비부터 중단돼요", "Daily fees stop when placed or adopted.") :
            Word("사육장 배치, 분양 또는 보호소 입소를 선택하세요", "Place, adopt out or shelter this animal.");

        void CreateShelterUI()
        {
            // The journal body can slide up to make room for a contextual action row.
            journalBody = At(card, "Journal body", Mid, 0, 0, 374, 436);
            for (int i = card.childCount - 2; i >= 0; i--)
            {
                var child = card.GetChild(i);
                child.SetParent(journalBody, false);
                child.SetAsFirstSibling();
            }
            transferAction = ButtonAt(card, "Transfer", "", ZooIcon.Home, -85, -202, 158, 52, Mist, Forest, Transfer, 18);
            adoptAction = ButtonAt(card, "Adoption", "", ZooIcon.Coin, 85, -202, 158, 52, Honey, Ink, ReviewOffer, 18);

            roster = Panel(lifeUI, "Shelter roster", new Vector2(0, .5f), 196, 0, 346, 502, Cream, 30);
            var top = new Vector2(.5f, 1);
            var header = At(roster, "Header", top, 0, -43, 346, 86);
            Glyph(header, ZooIcon.Paw, -129, 0, 36, Emerald);
            rosterTitle = Copy(header, "", -24, 1, 156, 44, 28, Ink);
            var count = Panel(header, "Capacity", Mid, 109, 1, 84, 35, Forest, 18, true);
            rosterCount = Copy(count, "", 0, 0, 73, 31, 18, Cream, TextAnchor.MiddleCenter);
            rosterSummary = Copy(header, "", 0, -40, 306, 29, 17, Faded, TextAnchor.MiddleCenter);
            beds = new ShelterRow[Math.Max(shelterLimit, ZooState.MaxCaptureLimit)];
            for (int i = 0; i < beds.Length; i++)
            {
                var row = beds[i] = new ShelterRow();
                var box = row.Box = Panel(roster, "Slot " + (i + 1), top, 0, -145 - 72 * i, 310, 64, Pale, 19, true);
                box.GetComponent<Image>().raycastTarget = true;
                row.Ring = Panel(box, "Grade", Mid, -119, 0, 54, 54, Cream, 27, true).GetComponent<Image>();
                var circle = Panel(box, "Portrait", Mid, -119, 0, 48, 48, Cream, 24, true);
                row.Portrait = Picture(circle, 0, 0, 46);
                row.Name = Copy(box, "", -17, 12, 135, 29, 20, Ink);
                row.Name.resizeTextMinSize = 11;
                row.Detail = Copy(box, "", 27, -13, 223, 22, 15, Faded);
                row.Detail.resizeTextMinSize = 11;
                row.Time = Copy(box, "", 97, 12, 84, 28, 18, Forest, TextAnchor.MiddleRight);
                row.Time.resizeTextMinSize = 11;
                Action(box, () =>
                {
                    if (offer != null || ShelterBillOpen || row.Animal == null || !herd.Data.animals.Contains(row.Animal)) return;
                    SetCurrent(row.Animal);
                    Visit(Page.Arrivals);
                });
            }
            rosterHint = Copy(roster, "", 0, 0, 306, 29, 16, Forest, TextAnchor.MiddleCenter);
            rosterHint.rectTransform.anchorMin = rosterHint.rectTransform.anchorMax = Bottom;
            rosterHint.rectTransform.anchoredPosition = Vector2.up * 24;
            CreateAdoptionUI();
        }

        void LayoutShelter()
        {
            if (!roster) return;
            bool extended = page == Page.Animal || page == Page.Arrivals;
            bool lesson = GuidingCare;
            bool placingFirstAnimals = lesson && page == Page.Place;
            bool careRow = page == Page.Animal && Current?.Exhibited == true;
            Show(animalFeed, careRow);
            Show(animalPet, careRow);
            journalClose.gameObject.SetActive(!lesson || page is not (Page.Place or Page.Pen));
            Show(secondAction, page != Page.Service && !placingFirstAnimals);
            int careSpace = careRow ? 66 : 0;
            int h = extended || page == Page.Pen && !lesson || page == Page.Renovate ? 502 : 436;
            h += careSpace;
            card.sizeDelta = new Vector2(374, h);
            journalBody.anchoredPosition = new Vector2(0, (h - 436) / 2);
            card.localScale = Vector3.one * Mathf.Clamp((lastHeight - 200) / h, .6f, 1f);
            roster.localScale = card.localScale;
            roster.anchoredPosition = new Vector2(23 + 173 * roster.localScale.x, 0);
            bool arrivals = page == Page.Arrivals && !storedList;
            roster.gameObject.SetActive(page == Page.Arrivals && !narrow);
            // Reapply the whole layout together on every refresh, including clock ticks
            // and safe-area changes while the stage selector stays open.
            bool comparing = page == Page.Renovate;
            if (stages.gameObject.activeSelf != comparing) stages.gameObject.SetActive(comparing);
            float extraRow = comparing ? stages.sizeDelta.y + 14 : careSpace;
            // The body moves down by one row. Footer positions are relative to the taller card.
            ((RectTransform)primary.transform.parent).anchoredPosition = new Vector2(0, arrivals ? -98 : -164 - extraRow);
            ((RectTransform)firstAction.transform.parent).anchoredPosition = new Vector2(placingFirstAnimals ? 0 : -85, arrivals ? -235 : -94 - extraRow);
            ((RectTransform)secondAction.transform.parent).anchoredPosition = arrivals ? new Vector2(-85, -168) : new Vector2(85, -94 - extraRow);
            int footerY = -202 - careSpace / 2;
            ((RectTransform)adoptAction.transform.parent).anchoredPosition = new Vector2(85, arrivals ? -135 : footerY);
            ((RectTransform)transferAction.transform.parent).anchoredPosition = new Vector2(arrivals ? 85 : -85, footerY);
            dialog.localScale = Vector3.one * Mathf.Clamp(Mathf.Min((lastHeight - 44) / 486, (lastWidth - 32) / 468), .55f, 1);
        }

        void RefreshShelter(long now)
        {
            LayoutShelter();
            bool extended = page == Page.Animal || page == Page.Arrivals;
            Show(adoptAction, extended);
            Show(transferAction, extended);
            Show(renovateAction, page == Page.Pen);
            if (!extended) return;
            bool admit = page == Page.Animal && !Current.Sheltered;
            if (page == Page.Arrivals && !storedList)
                Change(transferAction, Word("상세 보기","Details"), ZooIcon.Info, Mist, Forest);
            else if (admit)
                Change(transferAction, herd.Data.shelterDebt > 0 ? PayShelterFees : ShelterAction, ZooIcon.Home, Mist, Forest);
            else if (page == Page.Animal)
                Change(transferAction, Word("보호 목록","Shelter"), ZooIcon.Home, Mist, Forest);
            else if (herd.Data.shelterDebt > 0)
                Change(transferAction, PayShelterFees, ZooIcon.Coin, Mist, Forest);
            else Change(transferAction, Current.locked ? Word("잠금 해제","Unlock") : Word("분양 잠금","Lock"),
                Current.locked ? ZooIcon.Lock : ZooIcon.Open, Mist, Forest);

            bool locked = Current.locked;
            int price = herd.Store.AdoptionGold(Current);
            Change(adoptAction, locked ? Word("분양 잠김","Locked") : Word($"분양  {price} G", $"Adopt  {price} G"),
                locked ? ZooIcon.Lock : ZooIcon.Coin, locked ? Pale : Honey, locked ? Faded : Ink, !locked);
            if (offer != null) RefreshOffer(now);
        }

        void RefreshRoster(ZooAnimal[] queue)
        {
            int visible = storedList ? shelterLimit : Math.Min(queue.Length, beds.Length);
            int start = Array.IndexOf(queue, Current) / beds.Length * beds.Length;
            roster.sizeDelta = new Vector2(346, 142 + visible * 72);
            rosterTitle.text = storedList ? Word("보호소", "Shelter") : Current.Hatched ?
                Word("배치 대기", "Waiting") : Word("귀환 동물", "Arrivals");
            rosterCount.text = storedList ? $"{queue.Length} / {shelterLimit}" : Word($"{queue.Length}마리", $"{queue.Length}");
            bool debt = herd.Data.shelterDebt > 0;
            rosterSummary.text = storedList
                ? Word($"하루 보호비 합계  {herd.Store.DailyShelterTotal:N0} G", $"Total daily fees  {herd.Store.DailyShelterTotal:N0} G")
                : Word("원하는 동물부터 선택하세요", "Select an animal in any order");
            rosterHint.text = debt ? UnpaidShelterFees : storedList
                ? Word("배치하거나 분양할 때까지 보호해요", "Kept until placed or adopted.")
                : Word("다음 사냥 전까지 배치·분양·입소해 주세요", "Finish all arrivals before the next hunt.");
            rosterHint.color = debt ? Danger : Forest;
            for (int i = 0; i < beds.Length; i++)
            {
                var row = beds[i];
                var a = row.Animal = start + i < queue.Length ? queue[start + i] : null;
                row.Box.gameObject.SetActive(i < visible);
                if (i >= visible) continue;
                bool chosen = a == Current;
                row.Box.GetComponent<Image>().color = chosen ? Forest : a == null ? Pale : Mist;
                row.Box.GetComponent<Image>().raycastTarget = a != null;
                row.Ring.color = a == null ? Cream : ZooGrades.ColorFor(a.rarity);
                row.Portrait.gameObject.SetActive(a != null);
                if (a != null) DrawPortrait(row.Portrait, a);
                row.Name.text = a == null ? Word("빈자리", "Vacant") : NameOf(a);
                row.Detail.text = a == null ? debt ? Word("입소 제한", "Fees due") : Word("입소 가능","Available")
                    : Grade(a.rarity) + "  #" + a.id.Substring(0, 6).ToUpperInvariant()
                        + (storedList && a.locked ? Word("  ·  잠금", "  ·  Locked") : "");
                row.Name.color = chosen ? Color.white : a == null ? Faded : Ink;
                ZooPortraits.ShowSex(row.Name, a?.Female);
                row.Detail.color = chosen ? Mint : Faded;
                row.Time.text = a == null ? "" : storedList
                    ? $"{herd.Store.DailyShelterFee(a):N0}" + Word(" G/일", " G/day")
                    : a.locked ? Word("분양 잠김", "Locked") : Word($"분양 +{herd.Store.AdoptionGold(a)} G", $"Adopt +{herd.Store.AdoptionGold(a)} G");
                row.Time.color = chosen ? Honey : Forest;
            }
        }

        void Transfer()
        {
            if (page == Page.Arrivals)
            {
                if (!storedList) SelectAnimal(Current);
                else if (herd.Data.shelterDebt > 0) OpenShelterBill();
                else ToggleAdoptionLock();
            }
            else if (Current.Sheltered) BrowseArrivals(true);
            else Admit();
        }

        void OpenRecords()
        {
            var ids = herd.Data.RecordedSpecies.ToArray();
            if (ids.Length == 0) { CloseJournal(); Notify(Word("아직 도감 기록이 없어요", "No records yet")); return; }
            int index = Array.IndexOf(ids, Current == null ? -1 : ZooSpecies.CollectionId(Current.speciesId));
            recordIndex = Mathf.Max(index, 0);
            Visit(Page.Records);
        }

        void CycleRecord(int delta)
        {
            int count = herd.Data.RecordedSpecies.Count();
            recordIndex = (recordIndex + delta + count) % count;
            UpdateLifeUI();
        }

        void RecordCard()
        {
            var ids = herd.Data.RecordedSpecies.ToArray();
            int id = ids[recordIndex];
            var info = herd.Data.RecordFor(id);
            string key = herd.Catalog.Key(id);
            int females = herd.Data.animals.Count(a => a.prefabKey == key && a.Female);
            int males = info.owned - females;
            string first = DateTimeOffset.TryParse(info.firstDate, out var date) ? date.ToLocalTime().ToString("yyyy.MM.dd") : "—";
            var best = herd.Data.animals.Where(a => a.IsCatch && a.prefabKey == key).Select(a => a.rarity)
                .Concat(herd.Data.departures.Where(d => d.IsCatch && herd.Catalog.Key(d.speciesId) == key).Select(d => d.rarity))
                .DefaultIfEmpty(ZooRarity.Legacy).Max();
            Summary(Word($"동물 도감   {recordIndex + 1} / {ids.Length}    최고 {Grade(best)}", $"COLLECTION   {recordIndex + 1} / {ids.Length}    Best {Grade(best)}"),
                Word("포획 기록","History"), SpeciesName(key),
                $"No. {ZooPortraits.Number(key):D3}  ·  " + Word($"{ids.Length}/{herd.Catalog.SpeciesCount}종 발견", $"{ids.Length}/{herd.Catalog.SpeciesCount} found"),
                Word($"누적 포획 {info.caught}  ·  보유 {info.owned} (암컷 {females} · 수컷 {males})",
                    $"Caught {info.caught}  ·  Own {info.owned} ({females} female, {males} male)"),
                Word($"첫 포획 {first}    분양 {info.adopted}   탈출 {info.escaped}", $"First {first}    Adopted {info.adopted}   Escaped {info.escaped}"), ZooIcon.Tag);
            portraitIcon.gameObject.SetActive(false);
            portrait.gameObject.SetActive(true);
            portraitRing.color = ZooGrades.ColorFor(best);
            ZooPortraits.Set(portrait, key, rabbitPicture);
            Change(firstAction, Word("이전 종","Previous"), ZooIcon.Map, Mist, Forest, ids.Length > 1);
            Change(secondAction, Word("다음 종","Next"), ZooIcon.Arrow, Mist, Forest, ids.Length > 1);
            Change(primary, Current == null ? Word("사냥 가기","Hunt") : Word("동물 수첩","Animals"),
                Current == null ? ZooIcon.Map : ZooIcon.Paw, Emerald, Color.white);
        }

        RectTransform shield, dialog;
        RawImage offerImage;
        Image offerRing;
        Text offerTitle, offerName, offerRef, offerPrice, balanceAfter, impact, warning, caution, acceptButton, cancelButton;
        ZooAdoptionOffer offer;
        bool reviewed, retry, admitting;
        float confirmAfter;

        string Grade(ZooRarity rarity) => ZooGrades.Label(rarity, ko);

        void CreateAdoptionUI()
        {
            shield = Panel(lifeUI, "Confirm adoption", Mid, 0, 0, 4096, 4096, new Color(.02f,.12f,.10f,.65f), 0, true);
            shield.GetComponent<Image>().raycastTarget = true;
            dialog = Panel(shield, "Review", Mid, 0, 0, 468, 486, Cream, 32);
            offerTitle = Copy(dialog, "", 0, 198, 414, 48, 30, Ink, TextAnchor.MiddleCenter);
            var panel = Panel(dialog, "Identity", Mid, 0, 110, 416, 102, Mist, 22, true);
            offerRing = Panel(panel, "Grade", Mid, -151, 0, 90, 90, Cream, 45, true).GetComponent<Image>();
            var circle = Panel(panel, "Portrait", Mid, -151, 0, 82, 82, Cream, 41, true);
            offerImage = Picture(circle, 0, 1, 79);
            offerName = Copy(panel, "", -28, 17, 145, 41, 25, Ink);
            offerName.resizeTextMinSize = 12;
            offerRef = Copy(panel, "", -2, -18, 195, 31, 17, Forest);
            var badge = Panel(panel, "Payout", Mid, 130, 0, 127, 51, Honey, 23, true);
            Glyph(badge, ZooIcon.Coin, -39, 0, 32, Ink);
            offerPrice = Copy(badge, "", 16, 0, 83, 40, 21, Ink, TextAnchor.MiddleCenter);
            balanceAfter = Copy(dialog, "", 0, 27, 412, 37, 21, Forest, TextAnchor.MiddleCenter);
            impact = Copy(dialog, "", 0, -11, 416, 34, 17, Faded, TextAnchor.MiddleCenter);
            var detail = Panel(dialog, "Consequences", Mid, 0, -76, 416, 78, new Color32(255,235,203,255), 18, true);
            Glyph(detail, ZooIcon.Info, -177, 0, 30, Danger);
            warning = Copy(detail, "", 20, 0, 342, 66, 18, Danger);
            caution = Copy(dialog, "", 0, -139, 420, 38, 17, Faded, TextAnchor.MiddleCenter);
            cancelButton = ButtonAt(dialog, "Cancel", Word("취소","Cancel"), ZooIcon.Cross, -131, -189, 152, 60, Mist, Forest, CancelOffer, 20);
            acceptButton = ButtonAt(dialog, "Confirm", "", ZooIcon.Check, 84, -189, 248, 60, Forest, Color.white, ConfirmOffer, 21);
            shield.gameObject.SetActive(false);
        }

        void ToggleAdoptionLock()
        {
            if (offer != null || Current == null) return;
            if (!herd.Store.SetAdoptionLock(Current, !Current.locked)) Notify(SaveError);
            else Notify(Current.locked ? Word("분양되지 않도록 잠갔어요","Protected from adoption") : Word("분양 잠금을 해제했어요","Protection removed"));
            UpdateLifeUI();
        }

        void ReviewAdmission(ZooAnimal animal)
        {
            if (offer != null || animal != Current) return;
            // An adoption lock protects against sale only. A locked animal may still move.
            offer = new ZooAdoptionOffer(animal, herd.Catalog.Rule(animal.speciesId).ForGrade(animal.rarity));
            admitting = true;
            ShowOffer();
        }

        void RefreshAdmission(ZooAnimal animal)
        {
            int fee = herd.Store.ShelterFee(animal);
            long gold = herd.Data.Gold;
            bool debt = herd.Data.shelterDebt > 0;
            bool enough = gold >= fee && !debt;
            offerTitle.text = enough ? Word("보호소에 맡길까요?", "Move to the shelter?") :
                Word("보호할 수 없습니다", "Cannot admit this animal");
            offerPrice.text = $"−{fee:N0} G";
            balanceAfter.text = debt ? UnpaidShelterFees : enough
                ? Word("보유 골드    ","Balance    ") + $"{gold:N0} G   →   {gold - fee:N0} G"
                : Word($"보유 {gold:N0} G   ·   {fee - gold:N0} G 부족", $"Balance {gold:N0} G   ·   Need {fee - gold:N0} G more");
            impact.text = Word($"보호소  {Sheltered} / {shelterLimit}마리   ·   입소 시 첫날 비용 결제",
                $"Shelter  {Sheltered} / {shelterLimit}   ·   First day paid on admission");
            int daily = herd.Store.DailyShelterFee(animal);
            warning.text = Word($"실제 24시간마다 보호비 {daily:N0} G가 들어요.\n직접 배치하거나 분양할 때까지 보호해요.",
                $"Care costs {daily:N0} G every 24 real hours until you place or adopt out this animal.");
            caution.text = retry ? SaveError : debt ? Word("미납 보호비를 먼저 납부해 주세요", "Pay outstanding fees before admission.") :
                Word("사육장에 다시 배치할 때는 무료예요", "Returning to a habitat is free.");
            caution.color = retry || debt ? Danger : Faded;
            Change(acceptButton, debt ? PayShelterFees : enough ? Word($"{fee:N0} G로 입소", $"Admit for {fee:N0} G") : Word("골드 부족","Not enough gold"),
                debt ? ZooIcon.Coin : ZooIcon.Home, enough || debt ? Forest : Pale, enough || debt ? Color.white : Faded, enough || debt);
        }

        void ReviewOffer()
        {
            if (offer != null || Current == null || Current.locked) return;
            offer = herd.Store.Offer(Current);
            if (offer == null) { UpdateLifeUI(); return; }
            admitting = false;
            ShowOffer();
        }

        void ShowOffer()
        {
            tracking = retry = reviewed = false;
            confirmAfter = 0;
            shield.SetAsLastSibling();
            shield.gameObject.SetActive(true);
            offerRing.color = ZooGrades.ColorFor(Current.rarity);
            DrawPortrait(offerImage, Current);
            offerName.text = AnimalName;
            ZooPortraits.ShowSex(offerName, Current.Female);
            offerPrice.text = $"+{offer.Rule.Gold} G";
            offerRef.text = Grade(offer.Rule.Rarity) + "   ·   " + AnimalRef;
            RefreshOffer(herd.Store.Now);
        }

        void RefreshOffer(long now)
        {
            var a = offer.Animal;
            if (admitting) { RefreshAdmission(a); return; }
            var data = herd.Data;
            bool extra = offer.ExtraCheck && !reviewed;
            offerTitle.text = reviewed ? Word("마지막으로 확인해 주세요", "Final confirmation") : Word("분양할까요?", "Confirm adoption");
            balanceAfter.text = Word("보유 골드    ","Balance    ") + $"{data.Gold:N0} G   →   {data.Gold + offer.Rule.Gold:N0} G";
            impact.text = a.Exhibited ? Word($"관리 점수 −{a.appeal+a.affection}점   ·   동물원 레벨 유지",
                $"−{a.appeal+a.affection} pts   ·   Zoo level kept") :
                a.Sheltered ? Word("보호소  ·  ","Shelter  ·  ") + ShelterStatus(a) : Word("관리 점수 변동 없음","No score change");
            string special = offer.Rule.Rarity >= ZooRarity.Rare ?
                Grade(offer.Rule.Rarity) + Word(" 동물", " animal") : "";
            string origin = a.Hatched ? Word("부화소에서 태어난 동물", "Hatched in the zoo") :
                !a.IsCatch ? Word("기본 지급 개체", "Starter animal") :
                a.firstCatch ? Word("이 종의 첫 포획 개체", "First catch of this species") : "";
            string label = string.Join("  ·  ", new[] { special, origin }.Where(s => s.Length > 0));
            warning.text = (label.Length == 0 ? Word("다른 동물원으로 떠나요.", "This animal will leave your zoo.") : label)
                + "\n" + Word("분양한 동물은 다시 데려올 수 없어요.", "You cannot undo this adoption.");
            caution.text = retry ? SaveError : Word("분양 후에도 도감 기록은 남아요", "Collection records will be kept");
            caution.color = retry ? Danger : Faded;
            Change(acceptButton, extra ? Word("한 번 더 확인", "Review again") : Word($"{offer.Rule.Gold} G에 분양", $"Adopt for {offer.Rule.Gold} G"),
                extra ? ZooIcon.Arrow : ZooIcon.Check, reviewed ? Danger : Forest, Color.white);
        }

        void CancelOffer()
        {
            offer = null;
            admitting = false;
            if (shield) shield.gameObject.SetActive(false);
        }

        void ConfirmOffer()
        {
            if (offer == null || Time.unscaledTime < confirmAfter) return;
            if (offer.Animal != Current) { CancelOffer(); return; }
            var a = Current;
            if (admitting) { CommitAdmission(a); return; }
            int payout = offer.Rule.Gold;
            switch (herd.Store.Adopt(offer, reviewed))
            {
                case ZooAdoptionResult.NeedsConfirmation:
                    reviewed = true;
                    confirmAfter = Time.unscaledTime + .35f;
                    RefreshOffer(herd.Store.Now);
                    return;
                case ZooAdoptionResult.SaveFailed:
                    retry = true;
                    RefreshOffer(herd.Store.Now);
                    return;
                case ZooAdoptionResult.Completed:
                    CancelOffer();
                    RetireActor(a);
                    AfterDeparture(a);
                    Notify(Word($"{NameOf(a)} 분양 완료    +{payout} G", $"{NameOf(a)} adopted    +{payout} G"), animal: a);
                    return;
                default:
                    CancelOffer();
                    UpdateLifeUI();
                    return;
            }
        }

        void RetireActor(ZooAnimal a)
        {
            if (!actors.TryGetValue(a, out var actor)) return;
            actors.Remove(a);
            guests.RefreshExhibits();
            exhibits.Refresh(actor.Pen);
            if (actor == resident) resident = null;
            actor.gameObject.SetActive(false);
            Destroy(actor.gameObject);
        }

        void AfterDeparture(ZooAnimal a)
        {
            var previous = page;
            CancelOffer();
            SetCurrent(herd.Data.animals.FirstOrDefault());
            CloseJournal();
            if ((a.pending || a.Sheltered) && Pending > 0) NextArrival();
            else if (a.Sheltered && Sheltered > 0) OpenShelter();
            else if (!a.pending && Current == null && previous != Page.Home) OpenRecords();
        }

    }
}
