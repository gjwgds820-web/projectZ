using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RawImage tipAvatar;
        Text transport, shelter, arrivalsButton;
        bool switchingScene, importFailed, storedList;
        bool parkSaveFailed;
        ZooAnimal selectedAtDeparture;
        internal ZooStore OperatingStore => herd.Store;

        internal void RunDuringHunt(double seconds)
        {
            herd.Store.DeferHuntSales = true;
            try { guests.TickDuringHunt(seconds); }
            finally { herd.Store.DeferHuntSales = false; }
        }

        internal void ResumeFromHunt()
        {
            switchingScene = false;
            herd.Data.hunting.DetachPark();
            guests.ResumeAfterHunt();
            checkpoint = Time.unscaledTime + 20;
            SetCurrent(selectedAtDeparture != null && herd.Data.animals.Contains(selectedAtDeparture)
                ? selectedAtDeparture : herd.Data.animals.FirstOrDefault());
            selectedAtDeparture = null;
            ShowHome();
            ImportReturns();
            if (parkSaveFailed) Notify(SaveError);
            parkSaveFailed = false;
        }
        int shelterLimit;
        bool ShelterOpen => herd.Data.IsInstalled(MapFacilityKind.Shelter);
        bool NeedsShelterPayment(ZooAnimal animal) => animal?.pending == true && herd.Data.shelterDebt > 0;
        string UnpaidShelterFees => Word($"미납 보호비 {herd.Data.shelterDebt:N0} G", $"Shelter fees due  {herd.Data.shelterDebt:N0} G");
        string PayShelterFees => Word("미납 보호비 납부", "Pay shelter fees");
        string ShelterAction => herd.Data.shelterDebt > 0 ? Word("입소 제한", "Fees due") : !ShelterOpen
            ? herd.Data.IsPurchased(MapFacilityKind.Shelter) ? Word("보호소 배치","Place shelter") : Word("보호소 짓기","Build shelter")
            : Sheltered >= shelterLimit ? Word("보호소 관리","Manage")
            : Word($"입소 {herd.Store.ShelterFee(Current):N0} G", $"Shelter {herd.Store.ShelterFee(Current):N0} G");
        ZooPen activePen;
        string PenId => activePen.Region.habitatId;
        string PenName => RegionName(activePen.Region);
        int Pending => herd.Data.animals.Count(a => a.pending);
        int Sheltered => herd.Data.animals.Count(a => a.Sheltered);
        ZooPen Destination(ZooAnimal a)
        {
            if (a == null) return grass;
            if (a.Exhibited) return herd.Pen(a.habitatId);
            ZooPen fallback = null, full = null, empty = null, occupied = null;
            foreach (var pen in herd.Pens)
            {
                if (!a.allowed.Contains(pen.Region.environment)) continue;
                if (!herd.IsOpen(pen))
                {
                    if (fallback == null || herd.Data.IsLandPurchased(pen.Region) &&
                        !herd.Data.IsLandPurchased(fallback.Region)) fallback = pen;
                    continue;
                }
                if (!herd.AcceptsSpecies(a, pen)) { occupied ??= pen; continue; }
                if (Availability(a, pen) != ZooHerd.Reject.None) { full ??= pen; continue; }
                if (herd.SpeciesKey(pen) != null) return pen;
                empty ??= pen;
            }
            return empty ?? fallback ?? full ?? occupied ?? grass;
        }
        string SpeciesName(string key) => ko ? herd.Catalog.Visual(key).Name : ZooPortraits.English(key);
        string NameOf(ZooAnimal a) => a == null ? "" : ko || a.namedByPlayer ? a.name : a.name == "토리" ? "Tori" : ZooPortraits.English(a.prefabKey);
        string AnimalName => NameOf(Current);
        string AnimalRef => "#" + Current.id.Substring(0, 6).ToUpperInvariant();

        void CreateTransit()
        {
            shelterLimit = map.GetFacilities().Single(f => f.kind == MapFacilityKind.Shelter).capacity;
            transport = ButtonAt(lifeUI, "GoHunting", "", ZooIcon.Map, 0, 0, 158, 56, Emerald, Color.white, Depart, 20);
            Anchor(transport, BR, new Vector2(-103, 121));
            shelter = ButtonAt(lifeUI, "Shelter", "", ZooIcon.Home, 0, 0, 158, 54, Cream, Forest, OpenShelter, 19);
            arrivalsButton = ButtonAt(lifeUI, "Arrivals", "", ZooIcon.Paw, 0, 0, 158, 54, Honey, Ink, () => BrowseArrivals(false), 19);
            Anchor(shelter, BR, new Vector2(-103, 191));
        }

        void DrawPortrait(RawImage picture, ZooAnimal animal) => ZooPortraits.Set(picture, animal.prefabKey, rabbitPicture);

        bool transitExtraVisible, transitBothVisible;

        void RefreshTransit(bool visible, long now)
        {
            Show(transport, visible);
            int count = 0, sheltered = 0;
            if (visible)
                foreach (var a in herd.Data.animals)
                {
                    if (a.pending) ++count;
                    if (!a.Sheltered) continue;
                    ++sheltered;
                }
            transitExtraVisible = count > 0 || sheltered > 0;
            transitBothVisible = count > 0 && sheltered > 0;
            Show(shelter, sheltered > 0);
            Show(arrivalsButton, count > 0);
            if (!visible) return;
            if (sheltered > 0)
                Change(shelter, ko ? $"보호소  {sheltered}/{shelterLimit}" : $"Shelter  {sheltered}/{shelterLimit}",
                    ZooIcon.Home, Cream, Forest);
            string label = importFailed ? Word("인계 재시도", "Retry") : Word("사냥 가기", "Hunt");
            Change(transport, label, ZooIcon.Binoculars, Emerald, Color.white, !switchingScene);
            if (count > 0)
            {
                arrivalsButton.text = ko ? $"귀환  {count}마리" : $"Arrivals  {count}";
                Anchor(arrivalsButton, BR, new Vector2(-103, sheltered > 0 ? 235 : 165));
            }
            if (tip.gameObject.activeSelf && Current != null)
            {
                DrawPortrait(tipAvatar, Current);
                ZooPortraits.ShowSex(tipTitle, Current.Female);
                if (Current.pending || Current.Sheltered)
                {
                    tipTitle.text = AnimalName + "  ·  " + RegionName(Destination(Current).Region);
                    tipAction.text = Current.pending ? Word("동물원에 도착했어요", "Ready to place") : ShelterStatus(Current);
                }
            }
        }

        void ImportReturns()
        {
            if (!savingEnabled || switchingScene) return;
            // Also handles re-opening the park from a saved hunt checkpoint.
            if (!herd.Store.SettleHunt(out var receipt))
            {
                importFailed = true;
                UpdateLifeUI();
                Notify(Word("정산 보류  ·  수익은 보관 중이에요. 다시 시도해 주세요", "Payout saved for later. Please retry."), 6);
                return;
            }
            ImportCaptures();
            if (receipt.Total > 0) ShowHuntReceipt(receipt);
            else OfferShelterGuide();
        }

        RectTransform huntReceipt;
        bool HuntReceiptOpen => huntReceipt != null;

        void FitHuntReceipt(float width, float height)
        {
            if (!huntReceipt || width < 160 || height < 160) return;
            huntReceipt.GetChild(0).localScale = Vector3.one * Mathf.Min(1f, (width - 32) / 540, (height - 32) / 456);
        }

        void ShowHuntReceipt(ZooHuntProceeds receipt)
        {
            // SettleHunt has already committed the income. Dismiss only the overlay.
            tracking = false;
            huntReceipt = Panel(lifeUI, "Hunt receipt", Mid, 0, 0, 0, 0, new Color(.02f,.13f,.11f,.61f), 0, true);
            huntReceipt.anchorMin = BL;
            huntReceipt.anchorMax = TR;
            huntReceipt.GetComponent<Image>().raycastTarget = true;
            var box = Panel(huntReceipt, "Zoo income", Mid, 0, 0, 540, 456, Cream, 32);
            FitHuntReceipt(safe.rect.width, safe.rect.height);
            Glyph(box, ZooIcon.Chart, -218, 181, 37, Forest);
            Copy(box, Word("사냥 중 동물원 수익", "Zoo income during your hunt"), 20, 181, 416, 50, 28, Ink);
            var rows = Panel(box, "Sales", Mid, 0, 48, 492, 200, Color.white, 20, true);
            void Row(int index, ZooIcon icon, string label, string amount)
            {
                int y = 72 - 48 * index;
                Glyph(rows, icon, -210, y, 28, Forest);
                Copy(rows, label, -80, y, 210, 42, 20, Faded);
                Copy(rows, amount, 124, y, 200, 42, 22, Ink, TextAnchor.MiddleRight);
            }
            Row(0, ZooIcon.Anchor, Word("입장객", "Visitors"), Word($"{receipt.Admissions:N0}명", $"{receipt.Admissions:N0}"));
            Row(1, ZooIcon.Tag, Word("입장료와 세트 보너스", "Tickets and set bonuses"), $"{receipt.Tickets:N0} G");
            Row(2, ZooIcon.Shop, Word("매점 판매", "Shop sales"), $"{receipt.Shops:N0} G");
            Row(3, ZooIcon.Carrot, Word("먹이 판매", "Feed sales"), $"{receipt.Feed:N0} G");
            var total = Panel(box, "Total", Mid, 0, -95, 492, 62, Honey, 18, true);
            Glyph(total, ZooIcon.Coin, -210, 0, 36, Color.white);
            Copy(total, Word($"수수료 −{receipt.Commission:N0} G\n보호비 −{receipt.ShelterPayment:N0} G",
                $"Fees −{receipt.Commission:N0} G\nCare −{receipt.ShelterPayment:N0} G"), -77, 0, 216, 54, 16, Ink);
            Copy(total, $"+{receipt.Net - receipt.ShelterPayment:N0} G", 126, 0, 194, 44, 27, Ink, TextAnchor.MiddleRight);
            ButtonAt(box, "Dismiss receipt", Word("확인", "OK"), ZooIcon.Check, 0, -173, 244, 58, Emerald, Color.white, () =>
            {
                huntReceipt.gameObject.SetActive(false);
                Destroy(huntReceipt.gameObject);
                huntReceipt = null;
                tracking = false;
                OfferShelterGuide();
            }, 23);
        }

        void ImportCaptures()
        {
            bool first = herd.Data.FirstHunt;
            importFailed = false;
            int skipped = 0;
            try
            {
                var source = new HuntingCaptureArchive(ZooTravel.ArchivePath).Read();
                importFailed = !herd.Store.Import(source, out skipped);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                ex is InvalidDataException || ex is NotSupportedException)
            {
                importFailed = true;
                Debug.LogWarning("Cannot read captured animals: " + ex.Message, this);
            }
            if (importFailed)
            {
                UpdateLifeUI();
                Notify(Word("인계 실패 · 포획 기록은 보존했어요. 다시 시도해 주세요", "Transfer failed. Your catches are safe. Retry."), 6);
                return;
            }
            if (herd.Data.FirstHunt)
            {
                UpdateLifeUI();
                if (herd.Data.NeedsFirstPurchase)
                {
                    if (!herd.Data.welcomed) WelcomeOwner();
                    else OpenLandMarket();
                }
                else if (herd.Data.work.Active) ShowConstruction();
                else if (!herd.Data.NeedsLand) ExplainHunt();
            }
            else if (GuidingCare) ResumeFirstReturn(first);
            else if (herd.Data.NeedsLand)
            {
                UpdateLifeUI();
                if (first) PlaceFirstPlot();
            }
            else if (Pending > 0) NextArrival();
            else UpdateLifeUI();
            if (skipped > 0) Notify(Word($"미등록 동물 {skipped}마리는 포획 기록에 보관했어요", $"{skipped} unknown animals remain in the archive"), 5);
        }

        void Depart()
        {
            if (!savingEnabled || editing || switchingScene || Shopping || parkGuide || HuntReceiptOpen) return;
            if (importFailed) { ImportReturns(); return; }
            if (herd.Data.work.tutorial || herd.Data.work.Blocks(MapFacilityKind.Shelter)) { ShowConstruction(); return; }
            if (herd.Data.NeedsFirstPurchase) { OpenLandMarket(); return; }
            if (herd.Data.FirstHunt && herd.Data.NeedsLand) { PlaceFirstPlot(); return; }
            if (FirstReturnOpen || GuidingOpening || OpeningShowActive) return;
            if (GuidingCare) { ContinueFirstSteps(); return; }
            if (!herd.Data.FirstHunt && Pending > 0)
            {
                BrowseArrivals(false);
                Notify(Word("귀환 동물의 배치, 분양 또는 입소를 마쳐 주세요", "Place, adopt out or shelter your arrivals first."), 4);
                return;
            }
            // Without exhibits there is no admission income to pay for a first shelter.
            bool stranded = ClosedForAnimals && herd.Data.animals.Count == 0 &&
                !herd.Data.IsPurchased(MapFacilityKind.Shelter) && herd.Data.Gold < ZooStore.BuildingPrice(MapFacilityKind.Shelter);
            if (!herd.Data.FirstHunt && !ShelterOpen && !stranded)
            {
                RequireShelterBeforeHunt();
                return;
            }
            herd.Data.Settle(herd.Store.Now);
            if (!herd.Store.Save()) { Notify(SaveError); return; }
            selectedAtDeparture = Current;
            switchingScene = ZooTravel.Depart(this);
            if (!switchingScene) { Notify(Word("사냥터를 열 수 없습니다","Cannot open hunting ground")); return; }
            tracking = false;
        }

        void SetCurrent(ZooAnimal animal)
        {
            CancelPreview();
            selectedIndex = animal == null ? 0 : herd.Data.animals.IndexOf(animal);
            resident = null;
            if (animal != null) actors.TryGetValue(animal, out resident);
            activePen = Destination(animal);
        }

        void NextArrival()
        {
            var arrival = herd.Data.animals.FirstOrDefault(a => a.pending);
            if (arrival == null) { CloseJournal(); return; }
            SetCurrent(arrival);
            if (GuidingCare) StartPlacement();
            else
            {
                storedList = false;
                Visit(Page.Arrivals);
            }
        }

        ZooAnimal[] Arrivals(bool stored) =>
            (stored ? herd.Data.ShelterQueue : herd.Data.animals.Where(a => a.pending)).ToArray();

        void BrowseArrivals(bool stored, bool advance = false)
        {
            storedList = stored;
            var group = Arrivals(stored);
            if (group.Length == 0) { CloseJournal(); return; }
            int at = Array.IndexOf(group, Current);
            SetCurrent(group[at < 0 ? 0 : (at + (advance ? 1 : 0)) % group.Length]);
            Visit(Page.Arrivals);
        }

        void OpenShelter()
        {
            if (herd.Data.shelterDebt > 0 && Sheltered == 0) { OpenShelterBill(); return; }
            if (!ShelterOpen) { PrepareShelter(); return; }
            if (Sheltered > 0)
            {
                SetCurrent(herd.Data.ShelterQueue.First());
                BrowseArrivals(true);
            }
            else if (Pending > 0) BrowseArrivals(false);
            else SelectAnimal(herd.Data.animals.FirstOrDefault(a => !a.Exhibited) ?? Current);
        }

        void Admit()
        {
            var a = Current;
            if (a == null || a.Sheltered) return;
            if (herd.Data.shelterDebt > 0) { OpenShelterBill(); return; }
            if (!ShelterOpen) { PrepareShelter(); return; }
            if (Sheltered >= shelterLimit)
            {
                OpenShelter();
                Notify(Word("보호소가 가득 찼어요. 배치하거나 분양해 주세요", "Shelter full. Place or adopt out an animal."), 4);
                return;
            }
            ReviewAdmission(a);
        }

        void CommitAdmission(ZooAnimal a)
        {
            if (!ShelterOpen || !offer.Matches(a) || a.Sheltered || Sheltered >= shelterLimit ||
                !herd.Data.animals.Contains(a))
            {
                CancelOffer();
                UpdateLifeUI();
                return;
            }
            if (herd.Data.shelterDebt > 0)
            {
                CancelOffer();
                OpenShelterBill();
                return;
            }
            if (herd.Data.Gold < herd.Store.ShelterFee(a)) { RefreshAdmission(a); return; }
            bool fromQueue = a.pending;
            if (!herd.Store.Admit(a, shelterLimit))
            {
                retry = herd.Data.shelterDebt == 0 && herd.Data.Gold >= herd.Store.ShelterFee(a);
                RefreshAdmission(a);
                return;
            }
            CancelOffer();
            RetireActor(a);
            if (fromQueue) NextArrival();
            else BrowseArrivals(true);
            Notify(Word($"{NameOf(a)} 입소   ·   ", $"{NameOf(a)} in shelter   ·   ") + ShelterStatus(a), animal: a);
        }

        ZooHerd.Reject Availability(ZooAnimal a, ZooPen pen)
        {
            if (!herd.IsOpen(pen)) return ZooHerd.Reject.Locked;
            return herd.Check(a, pen, a.habitatId == pen.Region.habitatId ? a.Offset : herd.Suggest(a, pen));
        }

        void ArrivalCard()
        {
            var group = Arrivals(storedList);
            if (roster.gameObject.activeSelf) RefreshRoster(group);
            string pageNo = $"   {Array.IndexOf(group,Current)+1} / {group.Length}";
            var status = Availability(Current, activePen);
            var environment = activePen.Region.environment;
            bool locked = status == ZooHerd.Reject.Locked;
            bool available = status == ZooHerd.Reject.None;
            int slots = activePen.Region.capacity - herd.Count(activePen);
            string reason = status switch
            {
                ZooHerd.Reject.None => Word($"{PenName} 배치 가능   ·   빈자리 {slots}칸", $"{PenName}   ·   {slots} open spots"),
                ZooHerd.Reject.Locked => Word(PenName + " 사육장이 필요해요", "Requires " + PenName),
                ZooHerd.Reject.Species => SpeciesConflict(activePen),
                ZooHerd.Reject.Capacity => Word(PenName + " 정원이 가득 찼어요", "Habitat is full"),
                _ => Word("안전한 자리가 부족해요", "No safe spot available")
            };
            if (locked)
            {
                var other = herd.Pens.FirstOrDefault(pen => herd.IsOpen(pen) &&
                    pen.Region.environment == activePen.Region.environment && !herd.AcceptsSpecies(Current, pen));
                if (other != null)
                {
                    var occupant = SpeciesName(herd.SpeciesKey(other));
                    reason = Word($"기존 사육장에는 {occupant}만 살 수 있어요", $"Cannot share with {occupant}");
                }
            }
            string help = storedList ? Word("언제든 배치하거나 분양할 수 있어요", "Place or adopt out at any time.") :
                !ShelterOpen ? Word("보호소를 지으면 동물을 맡길 수 있어요", "Build a shelter to keep animals.") :
                Sheltered >= shelterLimit ? Word("보호소 만원  ·  관리에서 자리를 비워 주세요", "Shelter full  ·  Manage to free a slot") :
                Word($"보호소 {Sheltered}/{shelterLimit}  ·  하루 보호비 {herd.Store.DailyShelterFee(Current):N0} G",
                     $"Shelter {Sheltered}/{shelterLimit}  ·  Daily fee {herd.Store.DailyShelterFee(Current):N0} G");
            bool stored = locked && herd.Data.IsLandPurchased(activePen.Region);
            if (stored) help = Word("보관함에 배치할 사육장이 있어요", "A habitat is waiting in storage.");
            else if (locked)
            {
                var store = herd.Store;
                int price = herd.Cost(activePen);
                if (!herd.Data.hunting.HasHabitat(environment))
                    help = Word("해당 사냥터를 먼저 해금해 주세요", "Unlock the matching hunting ground first.");
                else if (!store.CanBuyLand(environment))
                {
                    int next = store.NextLandExpansion(environment);
                    help = next > 0 ? Word($"총 {next}개 구역 해금 후 추가 구매 가능", $"Unlock {next} areas in total for more plots.")
                        : Word("이 사육장은 모두 구매했어요", "All plots of this type are owned.");
                }
                else if (herd.Data.Gold < price)
                    help = Word($"구매까지 {price-herd.Data.Gold} G 부족해요", $"Need {price-herd.Data.Gold} G more");
            }
            bool paymentRequired = NeedsShelterPayment(Current);
            if (paymentRequired)
            {
                reason = UnpaidShelterFees;
                help = Word("납부 후 배치·입소 가능  ·  분양은 가능해요", "Pay to place or shelter. Adoption is available.");
            }
            else if (storedList && herd.Data.shelterDebt > 0)
                help = UnpaidShelterFees + Word("  ·  배치·분양 가능", "  ·  Can place or adopt");
            bool ferry = Current.huntId?.StartsWith("ferry-",StringComparison.Ordinal)==true;
            if (!storedList && FullTransport)
                help = Word("이 동물을 분양하거나 보호소에서 자리를 비워 주세요", "Rehome this arrival or make space in the shelter.");
            Summary((storedList ? Word("보호소","SHELTER") : ferry ? Word("동물 수송선","TRANSPORT") : Current.Hatched ? Word("알에서 깨어났어요","HATCHED") :
                Word("사냥에서 돌아왔어요","ARRIVALS")) + pageNo + "   " + Grade(Current.rarity),
                storedList ? Word("보호 중","Sheltered") : ferry ? Word("수송선 동물","New arrival") : Current.Hatched ? Word("부화 동물","Hatchling") :
                    Word("귀환 동물","Arrivals"), AnimalName + AppealText(Current),
                storedList ? ShelterStatus(Current) : PenName + "   ·   " + AnimalRef, reason, help, ZooIcon.Paw);
            if (!available || paymentRequired) prompt.color = Danger;
            if (storedList && herd.Data.shelterDebt > 0) hint.color = Danger;
            if (!storedList && group.Length == 1)
                Change(firstAction, Word("나중에", "Later"), ZooIcon.Clock, Mist, Forest);
            else
                Change(firstAction, Word("다음 동물","Next"), ZooIcon.Arrow, Mist, Forest, group.Length > 1);
            Change(secondAction, storedList ? Word("상세 보기","Details") : ShelterAction,
                storedList ? ZooIcon.Info : paymentRequired ? ZooIcon.Lock : ZooIcon.Home, Mist, Forest, !paymentRequired);
            if (!storedList && FullTransport)
                Change(primary,Word("이 동물 분양하기","Rehome this arrival"),ZooIcon.Coin,Honey,Ink,!Current.locked);
            else if (paymentRequired) Change(primary, PayShelterFees, ZooIcon.Coin, Emerald, Color.white);
            else Change(primary, stored ? Word("보관한 땅 배치", "Place plot") : locked ? Word("새 사육장 보기", "View plots") :
                Word("사육장 선택", "Choose habitat"), locked && !stored ? ZooIcon.Shop : ZooIcon.Move, Emerald, Color.white);
        }

        void ShowPen(ZooPen pen)
        {
            if (herd.Data.Constructing(pen.Region.habitatId)) { ShowConstruction(); return; }
            if (!herd.IsOpen(pen)) { BrowseMarket(PlotSku(pen)); return; }
            if (Current?.habitatId != pen.Region.habitatId)
            {
                var animal = herd.Data.animals.FirstOrDefault(a => a.habitatId == pen.Region.habitatId) ??
                    Compatible(pen).FirstOrDefault(a => !a.Exhibited);
                if (animal != null) SetCurrent(animal);
            }
            activePen = pen;
            Visit(Page.Pen);
        }

        void Reveal(ZooPen pen)
        {
            var region = pen.Region;
            if (!herd.IsOpen(pen)) return;
            exhibits.Refresh(pen);
            var root = region.transform;
            foreach (Transform t in root)
                if (t.name == "Trees") t.gameObject.SetActive(false);
                else if (t.name == "Gate" || t.name == region.habitatId + "_Gate" || t.name == "AfterClearing")
                    t.gameObject.SetActive(true);
            if (centres.ContainsKey(region)) return;
            centres.Add(region, pen.Centre);
            var label = Label(RegionName(region), 102, 44, Pine, Paper, () => Inspect(region));
            pins.Add(new Pin { label = (RectTransform)label.transform.parent, owner = root, offset = pen.Centre + Vector3.up * 1.2f });
        }
    }
}
