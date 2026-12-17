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
            public Text Name, Detail, Time;
            public ZooAnimal Animal;
        }

        RectTransform journalBody, roster;
        Text rosterCount, transferAction, adoptAction;
        ShelterRow[] beds;
        int recordIndex;

        static string ShelterClock(ZooAnimal a, long now) =>
            TimeSpan.FromSeconds(a.Remaining(now)).ToString(@"hh\:mm\:ss");

        string RemainingLabel(ZooAnimal a)
        {
            string clock = ShelterClock(a, herd.Store.Now);
            return Word(clock + " 남음", clock + " left");
        }

        string ProfileHint()
        {
            if (Current.Sheltered) return Word("분양 잠금과 관계없이 기한이 끝나면 탈출해요", "Locking does not stop escape");
            if (Current.shelterUsed > 0) return Word("재입소 시  ", "On return  ") + RemainingLabel(Current);
            return Word("보호소에 맡기면 12시간 후 탈출해요", "Escape after 12 hours in shelter");
        }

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
            Glyph(roster, ZooIcon.Home, -129, 208, 36, Emerald);
            Copy(roster, Word("보호소","Shelter"), -37, 209, 130, 44, 28, Ink);
            var count = Panel(roster,"Capacity", Mid, 109, 209, 84, 35, Forest, 18, true);
            rosterCount = Copy(count, "", 0, 0, 73, 31, 18, Cream, TextAnchor.MiddleCenter);
            Copy(roster, Word("남은 시간순   ·   누적 12시간 보호","Soonest first   ·   12 hours total"), 0, 166, 288, 29, 17, Faded);
            beds = new ShelterRow[shelterLimit];
            for (int i = 0; i < beds.Length; i++)
            {
                var row = beds[i] = new ShelterRow();
                var box = row.Box = Panel(roster, "Slot " + (i + 1), Mid, 0, 106 - 72 * i, 310, 64, Pale, 19, true);
                box.GetComponent<Image>().raycastTarget = true;
                var circle = Panel(box, "Portrait", Mid, -119, 0, 48, 48, Cream, 24, true);
                row.Portrait = Picture(circle, 0, 0, 46);
                row.Name = Copy(box, "", -30, 11, 109, 29, 20, Ink);
                row.Detail = Copy(box, "", -30, -13, 109, 22, 15, Faded);
                row.Time = Copy(box, "", 84, 0, 108, 43, 21, Forest, TextAnchor.MiddleRight);
                Action(box, () =>
                {
                    if (row.Animal == null || !herd.Data.animals.Contains(row.Animal)) return;
                    SetCurrent(row.Animal);
                    Visit(Page.Arrivals);
                });
            }
            Copy(roster, Word("기한이 끝나면 분양금 없이 탈출해요", "No payout after escape"), 0, -232, 304, 27, 16, Danger, TextAnchor.MiddleCenter);
            CreateAdoptionUI();
        }

        void LayoutShelter()
        {
            if (!roster) return;
            bool extended = page == Page.Animal || page == Page.Arrivals;
            int h = extended || page == Page.Pen || page == Page.Renovate ? 502 : 436;
            card.sizeDelta = new Vector2(374, h);
            journalBody.anchoredPosition = new Vector2(0, (h - 436) / 2);
            card.localScale = Vector3.one * Mathf.Clamp((lastHeight - 200) / h, .6f, 1f);
            roster.localScale = card.localScale;
            roster.anchoredPosition = new Vector2(23 + 173 * roster.localScale.x, 0);
            roster.gameObject.SetActive(page == Page.Arrivals && storedList && !narrow);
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
                Change(transferAction, Sheltered < shelterLimit ? ShelterAction : Word("보호소 만원","Full"),
                    ZooIcon.Home, Mist, Forest, Sheltered < shelterLimit);
            else if (page == Page.Animal)
                Change(transferAction, Word("보호 목록","Shelter"), ZooIcon.Home, Mist, Forest);
            else Change(transferAction, Word("도감 기록", "Records"), ZooIcon.Tag, Mist, Forest);

            bool locked = Current.locked;
            int price = herd.Catalog.Rule(Current.speciesId).Gold;
            Change(adoptAction, locked ? Word("분양 잠김","Locked") : Word($"분양  {price} G", $"Adopt  {price} G"),
                locked ? ZooIcon.Lock : ZooIcon.Coin, locked ? Pale : Honey, locked ? Faded : Ink, !locked && !Current.Expired(now));
            if (offer != null) RefreshOffer(now);
            if (!roster.gameObject.activeSelf) return;
            var queue = herd.Data.ShelterQueue.ToArray();
            rosterCount.text = $"{queue.Length} / {shelterLimit}";
            for (int i = 0; i < beds.Length; i++)
            {
                var row = beds[i];
                var a = row.Animal = i < queue.Length ? queue[i] : null;
                bool chosen = a == Current;
                row.Box.GetComponent<Image>().color = chosen ? Forest : a == null ? Pale : Mist;
                row.Box.GetComponent<Image>().raycastTarget = a != null;
                row.Portrait.gameObject.SetActive(a != null);
                if (a != null) DrawPortrait(row.Portrait, a);
                row.Name.text = a == null ? Word("빈자리", "Vacant") : NameOf(a);
                row.Detail.text = a == null ? Word("입소 가능","Available") : "#" + a.id.Substring(0, 6).ToUpperInvariant();
                row.Name.color = chosen ? Color.white : a == null ? Faded : Ink;
                row.Detail.color = chosen ? Mint : Faded;
                row.Time.text = a == null ? "" : ShelterClock(a, now);
                row.Time.color = a != null && a.Remaining(now) <= 3600 ? chosen ? Honey : Danger : chosen ? Color.white : Forest;
            }
        }

        void Transfer()
        {
            if (page == Page.Arrivals)
            {
                if (storedList) OpenRecords(); else SelectAnimal(Current);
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
            string first = DateTimeOffset.TryParse(info.firstDate, out var date) ? date.ToLocalTime().ToString("yyyy.MM.dd") : "—";
            Summary(Word($"동물 도감   {recordIndex + 1} / {ids.Length}", $"COLLECTION   {recordIndex + 1} / {ids.Length}"),
                Word("포획 기록","History"), SpeciesName(key),
                $"No. {ZooPortraits.Number(key):D3}  ·  " + Word($"{ids.Length}/{herd.Catalog.SpeciesCount}종 발견", $"{ids.Length}/{herd.Catalog.SpeciesCount} found"),
                Word($"누적 포획  {info.caught}   ·   현재 보유  {info.owned}", $"Caught  {info.caught}   ·   Owned  {info.owned}"),
                Word($"첫 포획 {first}    분양 {info.adopted}   탈출 {info.escaped}", $"First {first}    Adopted {info.adopted}   Escaped {info.escaped}"), ZooIcon.Tag);
            portraitIcon.gameObject.SetActive(false);
            portrait.gameObject.SetActive(true);
            ZooPortraits.Set(portrait, key, rabbitPicture);
            Change(firstAction, Word("이전 종","Previous"), ZooIcon.Map, Mist, Forest, ids.Length > 1);
            Change(secondAction, Word("다음 종","Next"), ZooIcon.Arrow, Mist, Forest, ids.Length > 1);
            Change(primary, Current == null ? Word("사냥 가기","Hunt") : Word("동물 수첩","Animals"),
                Current == null ? ZooIcon.Map : ZooIcon.Paw, Emerald, Color.white);
        }

        RectTransform shield, dialog;
        RawImage offerImage;
        Text offerTitle, offerName, offerRef, offerPrice, balanceAfter, impact, warning, caution, acceptButton, cancelButton;
        ZooAdoptionOffer offer;
        bool reviewed, retry;
        float confirmAfter;

        string Grade(ZooRarity rarity) => rarity switch
        {
            ZooRarity.Epic => Word("에픽", "Epic"),
            ZooRarity.Rare => Word("희귀", "Rare"),
            _ => Word("일반", "Common")
        };

        void CreateAdoptionUI()
        {
            shield = Panel(lifeUI, "Confirm adoption", Mid, 0, 0, 4096, 4096, new Color(.02f,.12f,.10f,.65f), 0, true);
            shield.GetComponent<Image>().raycastTarget = true;
            dialog = Panel(shield, "Review", Mid, 0, 0, 468, 486, Cream, 32);
            offerTitle = Copy(dialog, "", 0, 198, 414, 48, 30, Ink, TextAnchor.MiddleCenter);
            var panel = Panel(dialog, "Identity", Mid, 0, 110, 416, 102, Mist, 22, true);
            var circle = Panel(panel, "Portrait", Mid, -151, 0, 82, 82, Cream, 41, true);
            offerImage = Picture(circle, 0, 1, 79);
            offerName = Copy(panel, "", -28, 17, 145, 41, 25, Ink);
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

        void ReviewOffer()
        {
            if (offer != null || Current == null || Current.locked) return;
            offer = herd.Store.Offer(Current);
            if (offer == null) { ProcessExpirations(); return; }
            tracking = retry = reviewed = false;
            confirmAfter = 0;
            shield.SetAsLastSibling();
            shield.gameObject.SetActive(true);
            DrawPortrait(offerImage, Current);
            offerName.text = AnimalName;
            offerPrice.text = $"+{offer.Rule.Gold} G";
            offerRef.text = Grade(offer.Rule.Rarity) + "   ·   " + AnimalRef;
            RefreshOffer(herd.Store.Now);
        }

        void RefreshOffer(long now)
        {
            var a = offer.Animal;
            var data = herd.Data;
            bool epic = offer.Rule.Rarity == ZooRarity.Epic;
            bool extra = offer.ExtraCheck && !reviewed;
            offerTitle.text = reviewed ? Word("마지막으로 확인해 주세요", "Final confirmation") : Word("분양할까요?", "Confirm adoption");
            balanceAfter.text = Word("보유 골드    ","Balance    ") + $"{data.Gold:N0} G   →   {data.Gold + offer.Rule.Gold:N0} G";
            impact.text = a.Exhibited ? Word($"관리 점수 −{a.appeal+a.affection}점   ·   동물원 레벨 유지",
                $"−{a.appeal+a.affection} pts   ·   Zoo level kept") :
                a.Sheltered ? Word("보호소  ·  ","Shelter  ·  ") + RemainingLabel(a) : Word("관리 점수 변동 없음","No score change");
            string special = epic ? Word("에픽 동물", "Epic animal") :
                offer.Rule.Rarity == ZooRarity.Rare ? Word("희귀 동물", "Rare animal") : "";
            string origin = !a.IsCatch ? Word("기본 지급 개체", "Starter animal") :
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
            if (shield) shield.gameObject.SetActive(false);
        }

        void ConfirmOffer()
        {
            if (offer == null || Time.unscaledTime < confirmAfter) return;
            if (offer.Animal != Current) { CancelOffer(); return; }
            var a = Current;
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
                case ZooAdoptionResult.Expired:
                    CancelOffer();
                    ProcessExpirations();
                    return;
                case ZooAdoptionResult.Completed:
                    CancelOffer();
                    RetireActor(a);
                    AfterDeparture(a);
                    Notify(Word($"{NameOf(a)} 분양 완료    +{payout} G", $"{NameOf(a)} adopted    +{payout} G"));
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
            if (a.pending && Pending > 0) BrowseArrivals(false);
            else if (a.Sheltered && Sheltered > 0) OpenShelter();
            else if (Current == null && previous != Page.Home) OpenRecords();
        }

        void ProcessExpirations()
        {
            var selected = Current;
            if (!herd.Store.Expire(out var gone)) { Notify(SaveError); return; }
            if (gone.Length == 0) return;
            if (selected != null && herd.Data.animals.Contains(selected))
                selectedIndex = herd.Data.animals.IndexOf(selected);
            else if (page == Page.Place || page == Page.Animal || page == Page.Arrivals || page == Page.ChoosePen)
                AfterDeparture(selected);
            else
            {
                // Do not interrupt unrelated panes or map editing when a timer runs out.
                var pen = activePen;
                SetCurrent(herd.Data.animals.FirstOrDefault());
                if (page != Page.Home) activePen = pen;
            }
            UpdateLifeUI();
            if (page == Page.Roster) RefreshDirectory();
            market?.RefreshPlotList();
            EscapeNotice(gone);
        }

        void EscapeNotice(ZooAnimal[] gone)
        {
            string who = gone.Length == 1 ? NameOf(gone[0]) : Word($"{gone.Length}마리", $"{gone.Length} animals");
            Notify(Word($"보호 시간 만료  ·  {who} 탈출  ·  분양금 없음", $"{who} escaped  ·  No payout"), 6);
        }
    }
}
