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
        RectTransform travelBlock;
        bool parkSaveFailed;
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
            if (travelBlock)
            {
                travelBlock.gameObject.SetActive(false);
                Destroy(travelBlock.gameObject);
                travelBlock = null;
            }
            herd.Data.hunting.DetachPark();
            guests.ResumeAfterHunt();
            checkpoint = Time.unscaledTime + 20;
            ShowHome();
            ImportReturns();
            if (parkSaveFailed) Notify(SaveError);
            parkSaveFailed = false;
        }
        int shelterLimit;
        bool ShelterOpen => herd.Data.IsInstalled(MapFacilityKind.Shelter);
        string ShelterAction => ShelterOpen ? Word("보호소 입소","Shelter") : Word("보호소 보기","Get shelter");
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
                if (!herd.IsOpen(pen)) { fallback ??= pen; continue; }
                if (!herd.AcceptsSpecies(a, pen)) { occupied ??= pen; continue; }
                if (Availability(a, pen) != ZooHerd.Reject.None) { full ??= pen; continue; }
                if (herd.SpeciesKey(pen) != null) return pen;
                empty ??= pen;
            }
            return empty ?? fallback ?? full ?? occupied ?? grass;
        }
        string SpeciesName(string key) => ko ? herd.Catalog.Visual(key).Name : ZooPortraits.English(key);
        string NameOf(ZooAnimal a) => a == null ? "" : ko ? a.name : a.name == "토리" ? "Tori" : ZooPortraits.English(a.prefabKey);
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
            bool urgent = false;
            if (visible)
                foreach (var a in herd.Data.animals)
                {
                    if (a.pending) ++count;
                    if (!a.Sheltered) continue;
                    ++sheltered;
                    urgent |= a.Remaining(now) <= 3600;
                }
            transitExtraVisible = count > 0 || sheltered > 0;
            transitBothVisible = count > 0 && sheltered > 0;
            Show(shelter, sheltered > 0);
            Show(arrivalsButton, count > 0);
            if (!visible) return;
            if (sheltered > 0)
                Change(shelter, ko ? $"보호소  {sheltered}/{shelterLimit}" : $"Shelter  {sheltered}/{shelterLimit}",
                    ZooIcon.Home, urgent ? Honey : Cream, urgent ? Ink : Forest);
            string label = importFailed ? Word("인계 재시도", "Retry") :
                herd.Data.IsInstalled(MapFacilityKind.Transport) ? Word("사냥 가기", "Hunt") : Word("사냥 준비", "Hunt prep");
            Change(transport, label, ZooIcon.Binoculars, Emerald, Color.white, !switchingScene);
            if (count > 0)
            {
                arrivalsButton.text = ko ? $"귀환  {count}마리" : $"Arrivals  {count}";
                Anchor(arrivalsButton, BR, new Vector2(-103, sheltered > 0 ? 261 : 191));
            }
            if (tip.gameObject.activeSelf && Current != null)
            {
                DrawPortrait(tipAvatar, Current);
                if (Current.pending || Current.Sheltered)
                {
                    tipTitle.text = AnimalName + "  ·  " + RegionName(Destination(Current).Region);
                    tipAction.text = Current.pending ? Word("동물원에 도착했어요", "Ready to place") : Word("보호소  ·  ","Shelter  ·  ") + RemainingLabel(Current);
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
            if (herd.Data.NeedsLand)
            {
                UpdateLifeUI();
                if (first && !herd.Data.FirstHunt)
                {
                    bool starter = herd.Data.animals.Any(a => a.huntId?.StartsWith("starter-", StringComparison.Ordinal) == true);
                    Notify(Word($"첫 사냥 완료   +{ZooState.FirstHuntGold} G", $"First hunt   +{ZooState.FirstHuntGold} G") +
                        (starter ? Word("  ·  기본 토끼 1마리", "  ·  1 rabbit") : ""), 5);
                    PlaceFirstPlot();
                }
            }
            else if (Pending > 0) NextArrival();
            else UpdateLifeUI();
            if (skipped > 0) Notify(Word($"미등록 동물 {skipped}마리는 포획 기록에 보관했어요", $"{skipped} unknown animals remain in the archive"), 5);
        }

        void Depart()
        {
            if (!savingEnabled || editing || switchingScene || HuntReceiptOpen) return;
            if (importFailed) { ImportReturns(); return; }
            if (herd.Data.NeedsFirstPurchase) { OpenLandMarket(); return; }
            if (!herd.Data.FirstHunt && !herd.Data.IsInstalled(MapFacilityKind.Transport)) { OpenProduct(MapFacilityKind.Transport); return; }
            herd.Data.Settle(herd.Store.Now);
            if (!herd.Store.Save()) { Notify(SaveError); return; }
            switchingScene = ZooTravel.Depart(this);
            if (!switchingScene) { Notify(Word("사냥터를 열 수 없습니다","Cannot open hunting ground")); return; }
            tracking = false;
            var block = travelBlock = Panel(lifeUI, "Travelling", Mid, 0, 0, 4096, 4096, new Color(0,.12f,.1f,.52f), 0, true);
            block.GetComponent<Image>().raycastTarget = true;
            var box = Panel(block, "Loading", Mid, 0, 0, 320, 74, Ink, 30);
            Glyph(box, ZooIcon.Map, -116, 0, 36, Mint);
            Copy(box, Word("사냥터로 이동 중…", "Travelling…"), 25, 0, 225, 48, 23, Cream, TextAnchor.MiddleCenter);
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
            var arrivals = herd.Data.animals.Where(a => a.pending).ToArray();
            if (arrivals.Length == 0) return;
            SetCurrent(arrivals[0]);
            if (arrivals.Length == 1) StartPlacement();
            else BrowseArrivals(false);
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
            if (!ShelterOpen) { OpenProduct(MapFacilityKind.Shelter); return; }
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
            if (!ShelterOpen) { OpenProduct(MapFacilityKind.Shelter); return; }
            if (Sheltered >= shelterLimit) { Notify(Word("보호소가 가득 찼어요", "Shelter is full")); return; }
            bool fromQueue = a.pending;
            if (!herd.Store.Admit(a, shelterLimit)) { Notify(SaveError); return; }
            RetireActor(a);
            if (fromQueue)
            {
                if (Pending > 0) NextArrival();
                else CloseJournal();
            }
            else BrowseArrivals(true);
            Notify(Word($"{NameOf(a)} 입소   ·   ", $"{NameOf(a)} in shelter   ·   ") + RemainingLabel(a));
        }

        ZooHerd.Reject Availability(ZooAnimal a, ZooPen pen)
        {
            if (!herd.IsOpen(pen)) return ZooHerd.Reject.Locked;
            return herd.Check(a, pen, a.habitatId == pen.Region.habitatId ? a.Offset : herd.Suggest(a, pen));
        }

        void ArrivalCard()
        {
            var group = Arrivals(storedList);
            string pageNo = $"   {Array.IndexOf(group,Current)+1} / {group.Length}";
            var status = Availability(Current, activePen);
            int price = herd.Cost(activePen);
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
            string help = storedList ? Word("배치하면 남은 보호 시간이 멈춰요", "Place to pause the timer") :
                !ShelterOpen ? Word("보호소를 배치하면 임시 보호가 가능해요", "Place a shelter for temporary care") :
                Sheltered >= shelterLimit ? Word("보호소 만원  ·  배치하거나 분양해 주세요", "Shelter full  ·  Place or adopt") :
                Word($"보호소  {Sheltered} / {shelterLimit}   ·   입소 후 누적 12시간", $"Shelter  {Sheltered} / {shelterLimit}   ·   12 h total");
            if (locked && herd.Data.Gold < price) help = Word($"개방까지 {price-herd.Data.Gold} G 부족해요", $"Need {price-herd.Data.Gold} G more");
            Summary((storedList ? Word("보호소","SHELTER") : Word("사냥에서 돌아왔어요","ARRIVALS")) + pageNo,
                storedList ? Word("보호 중","Sheltered") : Word("귀환 동물","Arrivals"), AnimalName + AppealText(Current),
                storedList ? RemainingLabel(Current) : PenName + "   ·   " + AnimalRef, reason, help, ZooIcon.Paw);
            if (storedList && Current.Remaining(herd.Store.Now) <= 3600) subtitle.color = Danger;
            if (!available) prompt.color = Danger;
            Change(firstAction, Word("다음 동물","Next"), ZooIcon.Arrow, Mist, Forest, group.Length > 1);
            Change(secondAction, storedList ? Word("상세 보기","Details") : ShelterAction,
                storedList ? ZooIcon.Info : ZooIcon.Home, Mist, Forest, storedList || Sheltered < shelterLimit);
            Change(primary, locked ? Word("사육장 땅 보기", "View plots") :
                Word("사육장 선택", "Choose habitat"), locked ? ZooIcon.Shop : ZooIcon.Move, Emerald, Color.white);
        }

        void ShowPen(ZooPen pen)
        {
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
