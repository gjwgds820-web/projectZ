using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        [Header("Zoo life")]
        [SerializeField] WildlifeCatalog zooCatalog;
        [SerializeField] TextAsset zooTable;
        [SerializeField] Texture2D rabbitPicture;
        [SerializeField] AnimationClip rabbitEat, rabbitGreet;

        enum Page { Home, Animal, Place, Pen, Staff, Hire, Regions, Income, Management, FeedSales, Arrivals, Expand, Records, Port, Shops, Site, Renovate, Rest }
        static readonly Color Forest = new Color32(22, 79, 63, 255);
        static readonly Color Emerald = new Color32(16, 135, 96, 255);
        static readonly Color Cream = new Color32(255, 251, 234, 255);
        static readonly Color Mist = new Color32(222, 242, 216, 255);
        static readonly Color Pale = new Color32(240, 245, 226, 255);
        static readonly Color Honey = new Color32(255, 197, 75, 255);
        static readonly Color Faded = new Color32(77, 109, 96, 255);
        static readonly Color Danger = new Color32(173, 60, 38, 255);
        static readonly Vector2 TL = new Vector2(0, 1), TR = Vector2.one, BL = Vector2.zero, BR = Vector2.right;
        static readonly Vector2 Mid = new Vector2(.5f, .5f), Right = new Vector2(1, .5f), Bottom = new Vector2(.5f, 0);
        RectTransform cycleButton;
        RectTransform lifeUI, wallet, dock, tip, card, note, portraitBox;
        Text goldText, rateText, tipTitle, tipAction, heading, subheading, title, subtitle, prompt, hint, toast;
        Text firstAction, secondAction, primary, leftNav, centreNav, rightNav;
        ZooGlyph portraitIcon;
        RawImage portrait;
        Page page;
        float cardStart, noteUntil;
        bool narrow;
        float lastWidth, lastHeight;
        readonly List<RectTransform> navigationButtons = new List<RectTransform>();

        static RectTransform At(Transform root, string key, Vector2 anchor, float x, float y, float width, float height)
        {
            var r = new GameObject(key, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(root, false);
            r.anchorMin = r.anchorMax = anchor;
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(width, height);
            return r;
        }

        static RectTransform Panel(Transform root, string key, Vector2 anchor, float x, float y, float w, float h,
            Color color, float radius = 19, bool flat = false)
        {
            var r = At(root, key, anchor, x, y, w, h);
            var plate = r.gameObject.AddComponent<ZooPlate>();
            plate.color = color;
            plate.radius = radius;
            plate.flat = flat;
            plate.raised = !flat;
            plate.raycastTarget = !flat;
            return r;
        }

        Text Copy(Transform root, string message, float x, float y, float w, float h, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
        {
            var r = At(root, "Text", Mid, x, y, w, h);
            var t = r.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = message;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.color = color;
            t.alignment = align;
            t.fontSize = size;
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = size;
            t.resizeTextMinSize = Mathf.Min(15, size);
            t.raycastTarget = false;
            return t;
        }

        static ZooGlyph Glyph(Transform root, ZooIcon icon, float x, float y, float size, Color tint)
        {
            var glyph = At(root, icon.ToString(), Mid, x, y, size, size).gameObject.AddComponent<ZooGlyph>();
            glyph.icon = icon; glyph.color = tint; glyph.raycastTarget = false;
            return glyph;
        }

        RawImage Picture(Transform root, float x, float y, float size)
        {
            var pic = At(root, "Rabbit", Mid, x, y, size, size).gameObject.AddComponent<RawImage>();
            pic.texture = rabbitPicture;
            pic.raycastTarget = false;
            return pic;
        }

        static void Action(RectTransform box, UnityAction click)
        {
            var b = box.gameObject.AddComponent<Button>();
            b.targetGraphic = box.GetComponent<Image>();
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var c = b.colors;
            c.pressedColor = new Color(.79f,.89f,.84f);
            c.disabledColor = new Color(.78f,.82f,.78f,.84f);
            c.fadeDuration = .085f;
            b.colors = c;
            b.onClick.AddListener(click);
        }

        Text ButtonAt(Transform root, string id, string caption, ZooIcon icon, float x, float y, int w, int h,
            Color background, Color ink, UnityAction click, int size = 21)
        {
            var box = Panel(root, id, Mid, x, y, w, h, background, Mathf.Min(21, h / 2));
            Action(box, click);
            Glyph(box, icon, -w * .5f + 27, 0, 28, ink);
            return Copy(box, caption, 17, 1, w - 51, h - 8, size, ink, TextAnchor.MiddleCenter);
        }

        static void Change(Text text, string caption, ZooIcon icon, Color background, Color ink, bool enabled = true)
        {
            text.text = caption;
            var glyph = text.transform.parent.GetComponentInChildren<ZooGlyph>(true);
            if (glyph.icon != icon) { glyph.icon = icon; glyph.SetVerticesDirty(); }
            glyph.color = ink;
            Style(text, background, ink, enabled);
        }

        void Decorate(Text button, ZooIcon icon)
        {
            var box = (RectTransform)button.transform.parent;
            Glyph(box, icon, -box.sizeDelta.x * .5f + 26, 0, 26, button.color);
            button.rectTransform.offsetMin = new Vector2(42, 3);
            button.rectTransform.offsetMax = new Vector2(-10, -3);
            button.resizeTextMaxSize = 20;
            navigationButtons.Add(box);
        }

        void CreateLifeUI()
        {
            lifeUI = At(safe, "Zoo life", Mid, 0, 0, 0, 0);
            lifeUI.anchorMin = BL; lifeUI.anchorMax = TR;
            wallet = Panel(lifeUI, "Park account", TL, 226, -52, 410, 62, Ink, 29);
            Glyph(wallet, ZooIcon.Coin, -172, 0, 38, Color.white);
            goldText = Copy(wallet, "0 G", -100, 1, 96, 40, 26, Cream);
            Panel(wallet, "Separator", Mid, -44, 0, 2, 28, new Color(1,1,1,.25f), 1, true);
            Glyph(wallet, ZooIcon.Chart, -17, 0, 24, Mint);
            rateText = Copy(wallet, "", 91, 1, 174, 38, 21, Mint);
            Action(wallet, () => Visit(Page.Income));
            Decorate(harborButton, ZooIcon.Anchor);
            Decorate(overview, ZooIcon.Map);
            Decorate(toggle, ZooIcon.Tag);
            Decorate(editButton, ZooIcon.Edit);

            dock = At(lifeUI, "Zoo menu", BL, 247, 57, 454, 66);
            leftNav = ButtonAt(dock, "Animals", Word("동물", "Animals"), ZooIcon.Paw, -153, 0, 142, 62, Cream, Forest, () => { if (page == Page.Animal || Current == null) OpenRecords(); else Visit(Page.Animal); });
            centreNav = ButtonAt(dock, "Habitats", Word("사육장", "Habitats"), ZooIcon.Leaf, 0, 0, 142, 62, Cream, Forest, () => Visit(Page.Regions));
            rightNav = ButtonAt(dock, "Staff", Word("사육사", "Keeper"), ZooIcon.Keeper, 153, 0, 142, 62, Cream, Forest, () => Visit(Page.Staff));
            tip = Panel(lifeUI, "Today's task", Bottom, 92, 63, 444, 78, Forest, 30);
            var face = Panel(tip, "Portrait", Mid, -180, 0, 58, 58, new Color32(255,225,197,255), 29, true);
            tipAvatar = Picture(face, 0, 1, 52);
            tipTitle = Copy(tip, "", -33, 13, 211, 32, 21, Cream);
            tipAction = Copy(tip, "", -33, -14, 211, 28, 17, Mint);
            var badge = Panel(tip, "Next", Mid, 146, 0, 126, 52, Honey, 19, true);
            Copy(badge, Word("바로 가기","Start"), -10, 0, 90, 34, 19, Ink, TextAnchor.MiddleCenter);
            Glyph(badge, ZooIcon.Arrow, 39, 0, 19, Ink);
            Action(tip, () => { if (Current == null) return; if (!Current.Exhibited) StartPlacement(); else ShowPen(Destination(Current)); });
            card = Panel(lifeUI, "Care journal", Right, -209, 0, 374, 436, Cream, 31);
            heading = Copy(card, "", -30, 169, 260, 46, 31, Ink);
            subheading = Copy(card, "", -28, 199, 262, 21, 15, Emerald);
            var close = Panel(card, "Close", Mid, 143, 174, 45, 45, Mist, 22, true);
            close.GetComponent<Image>().raycastTarget = true;
            Glyph(close, ZooIcon.Cross, 0, 0, 23, Forest);
            Action(close, CloseJournal);
            cycleButton = Panel(card, "Next animal", Mid, 80, 174, 47, 45, Mist, 22, true);
            cycleButton.GetComponent<Image>().raycastTarget = true;
            Glyph(cycleButton, ZooIcon.Arrow, 0, 0, 24, Forest);
            Action(cycleButton, () => SelectAnimal(herd.Data.animals[(selectedIndex + 1) % herd.Data.animals.Count]));
            var banner = Panel(card, "Summary", Mid, 0, 81, 334, 112, Mist, 23, true);
            portraitBox = Panel(banner, "Tile", Mid, -106, 0, 92, 92, new Color32(255,234,197,255), 46, true);
            portrait = Picture(portraitBox, 0, 1, 85);
            portraitIcon = Glyph(portraitBox, ZooIcon.Leaf, 0, 0, 58, Forest);
            title = Copy(banner, "", 52, 18, 194, 40, 25, Ink);
            subtitle = Copy(banner, "", 52, -20, 194, 36, 18, Forest);
            prompt = Copy(card, "", 0, -3, 312, 38, 20, Ink);
            hint = Copy(card, "", 0, -38, 312, 40, 17, Faded, TextAnchor.MiddleLeft, false);
            firstAction = ButtonAt(card, "First", "", ZooIcon.Focus, -85, -94, 158, 53, Mist, Forest, First, 19);
            secondAction = ButtonAt(card, "Second", "", ZooIcon.Lock, 85, -94, 158, 53, Mist, Forest, Second, 19);
            primary = ButtonAt(card, "Primary", "", ZooIcon.Paw, 0, -164, 330, 62, Emerald, Color.white, Primary, 23);
            note = Panel(lifeUI, "Feedback", new Vector2(.5f,1), 0, -122, 437, 53, Ink, 25);
            toast = Copy(note, "", 0, 0, 402, 43, 20, Cream, TextAnchor.MiddleCenter);
            CreateFeedback();
            CreateTransit();
            CreateTradeUI();
            CreateShelterUI();
            CreateRenovationUI();
            card.gameObject.SetActive(false);
            note.gameObject.SetActive(false);
            UpdateLifeUI();
        }

        void LayoutLife()
        {
            if (!lifeUI) return;
            float w = safe.rect.width, h = safe.rect.height;
            if (w <= 0 || h <= 0 || (w == lastWidth && h == lastHeight)) return;
            lastWidth = w; lastHeight = h;
            narrow = w < 1020;
            float scale = Mathf.Clamp((w - 36) / 958, .6f, 1f);
            wallet.localScale = Vector3.one * scale;
            wallet.anchoredPosition = new Vector2(20 + 205 * scale, -52);
            RefreshTradeUI(page == Page.Home && dock.gameObject.activeSelf);
            LayoutRenovation();
            int i = 0;
            foreach (var button in navigationButtons)
            {
                if (++i == 4) break;
                button.localScale = Vector3.one * scale;
                button.anchorMin = button.anchorMax = TR;
                button.anchoredPosition = new Vector2(-21 - (76 + (3-i) * 162) * scale, -52);
            }
            card.anchorMin = card.anchorMax = narrow ? Bottom : Right;
            card.anchoredPosition = narrow ? new Vector2(0, 327) : new Vector2(-210, 0);
            LayoutShelter();
            tip.anchoredPosition = w < 1160 ? new Vector2(0, 151) : new Vector2(Mathf.Min(272, w * .5f - 424), 63);
            dock.localScale = Vector3.one * Mathf.Clamp((w - 220) / 454, .74f, 1);
            dock.anchoredPosition = new Vector2(20 + 227 * dock.localScale.x, 57);
            if (page == Page.Place || page == Page.Pen || page == Page.Renovate)
                Fly(activePen.Region.transform.TransformPoint(activePen.Centre), PenZoom(page == Page.Place));
        }


        static string ClockText(long seconds)
        {
            var time = TimeSpan.FromSeconds(Math.Max(0,seconds));
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes:00}:{time.Seconds:00}";
        }

        string ActivityText() => resident.Current switch
        {
            ZooResident.Activity.Walk => Word("산책 중","Exploring"),
            ZooResident.Activity.Eat => Word("먹는 중","Eating"),
            ZooResident.Activity.Sleep => Word("잠자는 중","Asleep"),
            ZooResident.Activity.Greet => Word("인사 중","Saying hi"),
            _ => Word("쉬는 중","Resting")
        };

        void Summary(string label, string name, string main, string detail, string message, string help, ZooIcon icon)
        {
            subheading.text = label; heading.text = name;
            title.text = main; subtitle.text = detail;
            prompt.text = message; hint.text = help;
            prompt.color = Ink;
            subtitle.color = Forest;
            bool animal = icon == ZooIcon.Paw;
            if (animal) DrawPortrait(portrait, Current);
            portrait.gameObject.SetActive(animal);
            portraitIcon.gameObject.SetActive(!animal);
            if (!animal && portraitIcon.icon != icon) { portraitIcon.icon = icon; portraitIcon.SetVerticesDirty(); }
        }

        void UpdateLifeUI()
        {
            if (!lifeUI) return;
            var data = herd.Data;
            var care = data.Care(PenId);
            long now = herd.Store.Now;
            bool bonus = care.until > now, assigned = data.KeeperFor(PenId) != null;
            bool working = data.OnDuty(PenId, now);
            bool homePage = page == Page.Home;
            bool placed = Current != null && Current.Exhibited;
            string name = AnimalName;
            bool compatible = Current != null && Destination(Current) == activePen;
            if (page == Page.Pen) placed &= compatible;
            string species = Current == null ? "" : Word(herd.Catalog.Visual(Current.prefabKey).Name, Current.prefabKey);
            string count = Word($"{herd.Count(activePen)} / {activePen.Region.capacity}마리", $"{herd.Count(activePen)} / {activePen.Region.capacity} animals");
            var management = data.Management(now);
            string rate = Word($"Lv.{management.Level}  ·  입장 {management.Ticket} G", $"Lv.{management.Level}  ·  Ticket {management.Ticket} G");
            string left = ClockText(care.until - now);
            string careLabel = bonus ? Word("직접 돌봄  " + left, "Care  " + left) : working ? Word("사육사 관리 중","In good hands") :
                Word("돌봄이 필요해요","Needs care");
            goldText.text = $"{data.Gold:N0} G";
            rateText.text = rate;
            dock.gameObject.SetActive(!details.transform.parent.gameObject.activeSelf);
            tip.gameObject.SetActive(homePage && Current != null && dock.gameObject.activeSelf && !viewingHarbor && !viewingIsland);
            card.gameObject.SetActive(!homePage);
            tipTitle.text = placed ? name + "   ·   " + RegionName(Destination(Current).Region) : Word("첫 친구, " + name, "Meet " + name);
            tipAction.text = placed ? careLabel : Word("초원에 자리를 골라 주세요","Choose a spot in the grass");
            RefreshTransit(homePage && dock.gameObject.activeSelf);
            RefreshTradeUI(homePage && dock.gameObject.activeSelf);
            RefreshShelter(now);
            RefreshRenovation(homePage && dock.gameObject.activeSelf, now);
            void Nav(Text button, bool active) => Style(button, active ? Honey : Cream, Forest);
            bool records = page == Page.Animal || Current == null;
            Change(leftNav, records ? Word("도감", "Records") : Word("동물", "Animals"), records ? ZooIcon.Tag : ZooIcon.Paw,
                page == Page.Animal || page == Page.Place || page == Page.Records ? Honey : Cream, Forest);
            Nav(centreNav, page == Page.Pen || page == Page.Regions || page == Page.Renovate);
            Nav(rightNav, page == Page.Staff || page == Page.Hire);
            if (homePage) return;
            cycleButton.gameObject.SetActive(page == Page.Animal && data.animals.Count > 1);
            Progress(-1, Emerald);
            void PrimaryLabel(string caption, ZooIcon icon, bool active = true) =>
                Change(primary, caption, icon, active ? Emerald : Mist, active ? Color.white : Faded, active);
            void FirstLabel(string caption, ZooIcon icon, bool active = true) =>
                Change(firstAction, caption, icon, Mist, Forest, active);
            void SecondLabel(string caption, ZooIcon icon, bool active = true) =>
                Change(secondAction, caption, icon, Mist, Forest, active);
            switch (page)
            {
                case Page.Records: RecordCard(); break;
                case Page.Arrivals: ArrivalCard(); break;
                case Page.Expand:
                    int cost = herd.Cost(purchase);
                    Summary(Word("사육장 개방","NEW HABITAT"), RegionName(purchase.Region),
                        Word($"정원  {purchase.Region.capacity}마리", $"Capacity  {purchase.Region.capacity}"), $"{cost} G",
                        Word($"보유 골드  {data.Gold:N0} G", $"Balance    {data.Gold:N0} G"),
                        data.Gold < cost ? Word($"개방까지 {cost-data.Gold} G 부족해요", $"Need {cost-data.Gold} G more") :
                            Word("나무를 정리하고 사육장을 열어요","Clear the trees and open this habitat"), ZooIcon.Leaf);
                    FirstLabel(Word("목록","Habitats"), ZooIcon.Map);
                    SecondLabel(Word("취소","Cancel"), ZooIcon.Cross);
                    PrimaryLabel(Word($"{cost} G로 개방","Open for " + cost + " G"), ZooIcon.Open, data.Gold >= cost);
                    break;
                case Page.Place:
                    bool valid = issue == ZooHerd.Reject.None;
                    Summary(Current.Sheltered ? Word("보호소  ·  ", "SHELTER  ·  ") + RemainingLabel(Current) : Current.pending ? Word("사냥에서 돌아왔어요", "HUNT ARRIVAL") : Word("동물 배치","PLACEMENT"),
                        Word("자리 고르기","Pick a spot"), name + AppealText(Current), (name == species ? AnimalRef : species) + "   ·   " + PenName,
                        valid ? Word("이 자리에 놓을 수 있어요","This spot is available") : Word("여기에는 놓을 수 없어요","This spot is blocked"),
                        valid ? Word("울타리 안을 눌러 위치를 바꿔 보세요","Tap inside the fence to adjust") :
                            Word("울타리와 장식물에서 조금 떨어져 보세요","Stay clear of fences and objects"), ZooIcon.Paw);
                    prompt.color = valid ? Emerald : Danger;
                    FirstLabel(Word("추천 위치","Suggest"), ZooIcon.Focus);
                    SecondLabel(Current.pending ? Word("귀환 목록","Arrivals") : Current.Sheltered ? Word("보호 목록","Shelter") : Word("취소","Cancel"), Current.pending || Current.Sheltered ? ZooIcon.Home : ZooIcon.Cross);
                    PrimaryLabel(placed ? Word("여기로 이동","Move here") : Word("여기에 배치","Place here"), ZooIcon.Check, valid);
                    break;
                case Page.Animal:
                    Summary(Word("동물 수첩","ANIMALS") + (data.animals.Count > 1 ? $"  {selectedIndex+1}/{data.animals.Count}" : "") + "    " + Grade(herd.Catalog.Rule(Current.speciesId).Rarity) + AppealText(Current), name, name == species ? species + "  ·  " + AnimalRef : species,
                        placed ? PenName + "   ·   " + ActivityText() : Current.pending ? Word("귀환   ·   배치 대기","Awaiting placement") : Current.Sheltered ? RemainingLabel(Current) : Word("첫 친구   ·   배치 대기","First friend   ·   Waiting"),
                        Word($"친밀도  {Current.affection} / 100", $"Bond  {Current.affection} / 100"),
                        placed ? Word($"관람객용 먹이 한 컵  {Current.feedPrice} G", $"Visitor feed  {Current.feedPrice} G per cup") : ProfileHint(), ZooIcon.Paw);
                    Progress(Current.affection * .01f, new Color32(244,111,92,255));
                    if (placed) FirstLabel(following ? Word("추적 끄기","Unfollow") : Word("따라가기","Follow"), ZooIcon.Focus);
                    else FirstLabel(Word("도감 기록","Records"), ZooIcon.Tag);
                    SecondLabel(Current.locked ? Word("잠금 해제","Unlock") : Word("분양 잠금","Lock"), Current.locked ? ZooIcon.Lock : ZooIcon.Open);
                    PrimaryLabel(placed ? Word("자리 옮기기","Relocate") : Word(PenName + "에 배치","Choose a spot"), ZooIcon.Move);
                    break;
                case Page.Renovate: RenovationCard(care); break;
                case Page.Pen:
                    RenovationAction(care, now);
                    Summary(Word("사육장    ·    " + count, "HABITAT   /   " + count), PenName + "  ·  " + DesignName(care.exhibitUpgrades),
                        placed ? name + "   ·   " + ActivityText() : Word("비어 있어요","Vacant"),
                        Word($"먹이 판매  {care.feedOrders:N0}회 · {care.feedRevenue:N0} G", $"Feed   {care.feedOrders:N0} sold · {care.feedRevenue:N0} G"),
                        placed ? careLabel : Word("첫 입주자를 기다리고 있어요","Ready for its first animal"),
                        !placed ? compatible ? Word(name + "에게 잘 맞는 환경이에요","A suitable home") : Word("조건에 맞는 동물을 데려오세요","Bring a compatible animal") :
                        bonus ? Word("돌봄 완료!  친밀도가 올랐어요","All done! Your bond has grown") :
                        Word("먹이와 청소를 마치면 친밀도가 올라요","Feed and clean to increase bond"), placed ? ZooIcon.Paw : ZooIcon.Leaf);
                    if (bonus) Progress((care.until-now)/(float)ZooCare.Duration, Emerald);
                    else if (placed && !working) Progress(care.fed || care.cleaned ? .5f : 0, Honey);
                    FirstLabel(care.fed || bonus ? Word("급여 완료","Fed") : Word("먹이 주기","Feed"), care.fed || bonus ? ZooIcon.Check : ZooIcon.Carrot, placed && !care.fed && !bonus);
                    SecondLabel(care.cleaned || bonus ? Word("청소 완료","Clean") : Word("청소하기","Clean"), care.cleaned || bonus ? ZooIcon.Check : ZooIcon.Broom, placed && !care.cleaned && !bonus);
                    if (!placed) PrimaryLabel(compatible ? Word(name + " 데려오기","Bring " + name + " here") :
                        Pending > 0 ? Word("귀환 목록","Arrivals") : Word("사냥 가기","Hunt"), ZooIcon.Paw);
                    else if (!data.IsInstalled(MapFacilityKind.StaffOffice)) PrimaryLabel(Word("직원 사무소 보기","Staff office"), ZooIcon.Shop);
                    else PrimaryLabel(assigned ? Word("사육사 관리","Manage keeper") : Word("사육사 고용·배정","Hire / assign keeper"), ZooIcon.Keeper);
                    break;
                case Page.Rest:
                    int resting = data.keepers.Count(k => !k.OnDuty(now));
                    int beds = Building(MapFacilityKind.RestRoom).facility.capacity;
                    Summary(Word("직원 시설", "STAFF"), Word("휴게실", "Break room"),
                        Word($"휴식 중  {resting}명", $"{resting} off duty"),
                        Word($"침대  {Mathf.Min(resting,beds)} / {beds}개", $"Beds  {Mathf.Min(resting,beds)} / {beds}"),
                        Word($"근무 중  {data.keepers.Count - resting}명", $"{data.keepers.Count - resting} on duty"),
                        Word("사육사는 12시간 근무 후 12시간 쉬어요", "Keepers alternate 12 h of work and rest"), ZooIcon.Home);
                    FirstLabel(Word("사육장", "Habitats"), ZooIcon.Leaf);
                    SecondLabel(Word("돌아가기", "Back"), ZooIcon.Arrow);
                    PrimaryLabel(Word("사육사 관리", "Manage keepers"), ZooIcon.Keeper);
                    break;
                case Page.Staff: case Page.Hire: KeeperCard(); break;
                case Page.Regions:
                    int opened = herd.Pens.Count(herd.IsOpen);
                    Summary(Word("사육장 목록","HABITATS"), Word("내 사육장","Habitats"), Word("초원","Meadow"),
                        Word($"{herd.Count(grass)} / {grass.Region.capacity}마리", $"{herd.Count(grass)} / {grass.Region.capacity} animals"),
                        Word($"개방한 사육장   {opened} / 3", $"Open habitats   {opened} / 3"),
                        data.HasRenovation ? CrewStatus(now) : Word("보고 싶은 사육장을 선택하세요","Choose a habitat to visit"), ZooIcon.Leaf);
                    Progress(opened / 3f, Emerald);
                    FirstLabel(Word("숲","Forest"), herd.IsOpen(ForestPen) ? ZooIcon.Leaf : ZooIcon.Lock);
                    SecondLabel(Word("수변","Shore"), herd.IsOpen(ShorePen) ? ZooIcon.Leaf : ZooIcon.Lock);
                    PrimaryLabel(Word("초원 보기","Visit meadow"), ZooIcon.Arrow);
                    break;
                case Page.Port: case Page.Shops: case Page.Site: case Page.Income: case Page.Management: case Page.FeedSales:
                    TradeCard();
                    break;
            }
        }

        void First()
        {
            switch (page)
            {
                case Page.Place:
                    PreviewAnimal(herd.Suggest(Current, activePen));
                    Fly(activePen.Region.transform.TransformPoint(activePen.Centre), PenZoom(true));
                    break;
                case Page.Animal:
                    if (!resident) { OpenRecords(); break; }
                    following = !following;
                    if (following) Fly(resident.transform.position, navigation.minZoom);
                    else flying = false;
                    UpdateLifeUI();
                    break;
                case Page.Records: CycleRecord(-1); break;
                case Page.Pen: Tend(true); break;
                case Page.Renovate: CompareRenovation(); break;
                case Page.Arrivals: BrowseArrivals(storedList, true); break;
                case Page.Expand: Visit(Page.Regions); break;
                case Page.Regions: ShowPen(ForestPen); break;
                case Page.Income: OpenPort(); break;
                case Page.Port: Visit(Page.Income); break;
                case Page.Site: OpenProduct(null); break;
                case Page.Rest: Visit(Page.Regions); break;
                case Page.Shops: OpenKiosk(shopIndex + 1); break;
                case Page.Management: Visit(Page.Regions); break;
                case Page.FeedSales: Visit(Page.Management); break;
                case Page.Staff: case Page.Hire: KeeperFirst(); break;
            }
        }

        void Second()
        {
            switch (page)
            {
                case Page.Place: if (Current.pending || Current.Sheltered) BrowseArrivals(Current.Sheltered); else CloseJournal(); break;
                case Page.Records: CycleRecord(1); break;
                case Page.Arrivals: if (storedList) SelectAnimal(Current); else Admit(); break;
                case Page.Expand: CloseJournal(); break;
                case Page.Animal:
                    Current.locked = !Current.locked;
                    if (!herd.Store.Save()) { Current.locked = !Current.locked; Notify(SaveError); }
                    else Notify(Current.locked ? Word("분양되지 않도록 잠갔어요","Protected from adoption") : Word("분양 잠금을 해제했어요","Protection removed"));
                    UpdateLifeUI();
                    break;
                case Page.Pen: Tend(false); break;
                case Page.Renovate: Visit(Page.Pen); break;
                case Page.Regions: ShowPen(ShorePen); break;
                case Page.Income: OpenKiosk(0); break;
                case Page.Port: CloseJournal(); ShowHarbor(); break;
                case Page.Rest: CloseJournal(); break;
                case Page.Shops: OpenProduct(null); break;
                case Page.Site: StartShop(); break;
                case Page.Management: Visit(Page.Staff); break;
                case Page.FeedSales: Visit(Page.Income); break;
                case Page.Staff: case Page.Hire: KeeperSecond(); break;
            }
        }

        void Primary()
        {
            switch (page)
            {
                case Page.Records: if (Current == null) Depart(); else Visit(Page.Animal); break;
                case Page.Rest: Visit(Page.Staff); break;
                case Page.Place: ConfirmAnimal(); break;
                case Page.Arrivals: if (herd.IsOpen(activePen)) StartPlacement(); else OpenPen(activePen, true); break;
                case Page.Expand: OpenPen(purchase, false); break;
                case Page.Renovate: ConfirmRenovation(); break;
                case Page.Pen:
                    if (Current == null || Destination(Current) != activePen) Depart();
                    else if (!Current.Exhibited) StartPlacement();
                    else Visit(Page.Staff);
                    break;
                case Page.Animal: StartPlacement(); break;
                case Page.Income: Visit(Page.Management); break;
                case Page.Management: Visit(Page.FeedSales); break;
                case Page.FeedSales: Visit(Page.Regions); break;
                case Page.Port: case Page.Shops: case Page.Site: ConfirmTrade(); break;
                case Page.Regions: ShowPen(grass); break;
                case Page.Staff: case Page.Hire: KeeperPrimary(); break;
            }
        }

        void Tend(bool feed)
        {
            var c = herd.Data.Care(PenId);
            var before = (c.fed, c.cleaned, c.until);
            var bonds = herd.Data.animals.Where(a => a.habitatId == PenId).Select(a => (a, a.affection)).ToArray();
            if (!herd.Data.Tend(PenId, feed, herd.Store.Now)) return;
            if (!herd.Store.Save())
            {
                (c.fed, c.cleaned, c.until) = before;
                foreach (var (animal, value) in bonds) animal.affection = value;
                Notify(SaveError);
                return;
            }
            if (feed)
                foreach (var actor in actors.Values)
                    if (actor.Pen == activePen) actor.React(true);
            Respond(c.until > herd.Store.Now ? ZooIcon.Heart : feed ? ZooIcon.Carrot : ZooIcon.Star);
            Notify(c.until > herd.Store.Now ? Word("돌봄 완료!   친밀도 +1","All done!   Bond +1") :
                feed ? Word("먹이를 줬어요","Feeding time") : Word("사육장을 깨끗이 청소했어요","Habitat cleaned"));
            UpdateLifeUI();
        }
    }
}
