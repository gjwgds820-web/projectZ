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
        Text transport, shelter;
        bool switchingScene, importFailed, storedList;
        int shelterLimit;
        bool ShelterOpen => herd.Data.IsInstalled(MapFacilityKind.Shelter);
        string ShelterAction => ShelterOpen ? Word("보호소 입소","Shelter") : Word("보호소 보기","Get shelter");
        ZooPen activePen, purchase;
        string PenId => activePen.Region.habitatId;
        string PenName => RegionName(activePen.Region);
        int Pending => herd.Data.animals.Count(a => a.pending);
        int Sheltered => herd.Data.animals.Count(a => a.Sheltered);
        ZooPen ForestPen => herd.Pens.First(p => p.Region.environment == HabitatEnvironment.Forest);
        ZooPen ShorePen => herd.Pens.First(p => p.Region.environment == HabitatEnvironment.Waterside);
        ZooPen Destination(ZooAnimal a) => a == null ? grass : a.Exhibited ? herd.Pen(a.habitatId) :
            herd.Pens.First(p => a.allowed.Contains(p.Region.environment));
        string NameOf(ZooAnimal a) => a == null ? "" : ko ? a.name : a.name == "토리" ? "Tori" : a.prefabKey;
        string AnimalName => NameOf(Current);
        string AnimalRef => "#" + Current.id.Substring(0, 6).ToUpperInvariant();

        void CreateTransit()
        {
            shelterLimit = map.GetFacilities().Single(f => f.kind == MapFacilityKind.Shelter).capacity;
            transport = ButtonAt(lifeUI, "GoHunting", "", ZooIcon.Map, 0, 0, 158, 56, Emerald, Color.white, Depart, 20);
            Anchor(transport, BR, new Vector2(-103, 121));
            shelter = ButtonAt(lifeUI, "Shelter", "", ZooIcon.Home, 0, 0, 158, 54, Cream, Forest, OpenShelter, 19);
            Anchor(shelter, BR, new Vector2(-103, 191));
        }

        void DrawPortrait(RawImage picture, ZooAnimal animal) => ZooPortraits.Set(picture, animal.prefabKey, rabbitPicture);

        void RefreshTransit(bool visible)
        {
            int count = Pending;
            Show(transport, visible);
            Show(shelter, visible && Sheltered > 0);
            bool urgent = herd.Data.animals.Any(a => a.Sheltered && a.Remaining(herd.Store.Now) <= 3600);
            Change(shelter, Word($"보호소  {Sheltered}/{shelterLimit}", $"Shelter  {Sheltered}/{shelterLimit}"),
                ZooIcon.Home, urgent ? Honey : Cream, urgent ? Ink : Forest);
            string label = importFailed ? Word("인계 재시도", "Retry") : count > 0 ? Word($"귀환  {count}마리", $"Arrivals  {count}") :
                herd.Data.IsInstalled(MapFacilityKind.Transport) ? Word("사냥 가기", "Hunt") : Word("사냥 준비", "Hunt prep");
            Change(transport, label, count > 0 ? ZooIcon.Paw : ZooIcon.Map, count > 0 ? Honey : Emerald, count > 0 ? Ink : Color.white, !switchingScene);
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
            if (Pending > 0) NextArrival();
            else UpdateLifeUI();
            if (skipped > 0) Notify(Word($"미등록 동물 {skipped}마리는 포획 기록에 보관했어요", $"{skipped} unknown animals remain in the archive"), 5);
        }

        void Depart()
        {
            if (!savingEnabled || editing || switchingScene) return;
            if (importFailed) { ImportReturns(); return; }
            if (Pending > 0) { BrowseArrivals(false); return; }
            if (!herd.Data.IsInstalled(MapFacilityKind.Transport)) { OpenProduct(MapFacilityKind.Transport); return; }
            herd.Data.Settle(herd.Store.Now);
            if (!herd.Store.Save()) { Notify(SaveError); return; }
            switchingScene = ZooTravel.Load(ZooTravel.Field);
            if (!switchingScene) { Notify(Word("사냥터를 열 수 없습니다","Cannot open hunting ground")); return; }
            tracking = false;
            var block = Panel(lifeUI, "Travelling", Mid, 0, 0, 4096, 4096, new Color(0,.12f,.1f,.52f), 0, true);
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
            return herd.Check(a, pen, a.Exhibited ? a.Offset : herd.Suggest(a, pen));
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
            Change(primary, locked ? Word($"{PenName} 개방  ·  {price} G", $"Open  ·  {price} G") :
                available ? Word("자리 고르기", "Choose a spot") : Word("자리 다시 찾기","Check again"),
                locked ? ZooIcon.Lock : ZooIcon.Move, Emerald, Color.white, !locked || herd.Data.Gold >= price);
        }

        void ShowPen(ZooPen pen)
        {
            if (!herd.IsOpen(pen)) { purchase = pen; Visit(Page.Expand); return; }
            var animal = herd.Data.animals.FirstOrDefault(a => a.habitatId == pen.Region.habitatId) ??
                herd.Data.animals.FirstOrDefault(a => !a.Exhibited && Destination(a) == pen);
            if (animal != null) SetCurrent(animal);
            activePen = pen;
            Visit(Page.Pen);
        }

        void OpenPen(ZooPen pen, bool placeNext)
        {
            if (!herd.Open(pen))
            {
                Notify(herd.Data.Gold < herd.Cost(pen) ? Word("골드가 부족해요","Not enough gold") : SaveError);
                return;
            }
            Reveal(pen);
            placement.SetExhibits(herd);
            if (placeNext) StartPlacement(); else ShowPen(pen);
            Notify(Word(RegionName(pen.Region) + " 사육장을 열었어요", "Habitat opened"));
        }

        void Reveal(ZooPen pen)
        {
            var region = pen.Region;
            if (!herd.IsOpen(pen)) return;
            exhibits.Refresh(pen);
            if (region.initiallyUnlocked) return;
            var root = region.transform;
            foreach (Transform t in root)
                if (t.name == "Trees") t.gameObject.SetActive(false);
                else if (t.name == "Gate" || t.name == region.habitatId + "_Gate" || t.name == "AfterClearing")
                    t.gameObject.SetActive(true);
            if (centres.ContainsKey(region)) return;
            centres.Add(region, pen.Centre);
            var label = Label(RegionName(region), 102, 44, Pine, Paper, () => Inspect(region));
            pins.Add(new Pin { label = (RectTransform)label.transform.parent, owner = root, offset = pen.Centre + Vector3.up * 1.2f, fixedPen = true });
        }
    }
}
