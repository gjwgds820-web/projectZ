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

        enum Page { Home, Animal, Place, Pen, Staff, Regions, Income, Management, FeedSales, Arrivals, Roster, ChoosePen, Port, Shops, Service, Site, Renovate, Team, Sets, ExpansionMap, Expansion }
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
        RectTransform journalClose, cycleButton;
        RectTransform lifeUI, wallet, dock, tip, card, note, portraitBox;
        Text goldText, levelText, rateText, tipTitle, tipAction, heading, subheading, title, subtitle, prompt, hint, toast;
        const float AccountWidth = 534, WalletGap = 10, GemWidth = 162;
        const float AccountSpan = AccountWidth + WalletGap + GemWidth;
        Text firstAction, secondAction, primary, leftNav, centreNav, rightNav;
        Text animalFeed, animalPet;
        ZooGlyph portraitIcon;
        Image portraitRing;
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
            // The three readouts share the income shortcut and its tutorial lock.
            wallet = Panel(lifeUI, "Park account", TL, 20 + AccountWidth / 2, -52, AccountWidth, 62, Color.clear, 0, true);
            wallet.GetComponent<ZooPlate>().raycastTarget = true;
            var gold = Panel(wallet, "Gold balance", Mid, -174, 0, 186, 62, Ink, 29);
            Glyph(gold, ZooIcon.Coin, -62, 0, 37, Color.white);
            goldText = Copy(gold, "0 G", 20, 1, 126, 40, 25, Cream, TextAnchor.MiddleCenter);
            goldText.resizeTextMinSize = 12;
            var level = Panel(wallet, "Zoo level", Mid, -20, 0, 102, 62, Forest, 29);
            levelText = Copy(level, "", 0, 1, 88, 40, 24, Mint, TextAnchor.MiddleCenter);
            var price = Panel(wallet, "Ticket price", Mid, 154, 0, 226, 62, Ink, 29);
            rateText = Copy(price, "", 0, 1, 206, 40, 21, Cream, TextAnchor.MiddleCenter);
            Action(wallet, () => Visit(Page.Income));
            Decorate(harborButton, ZooIcon.Anchor);
            Decorate(overview, ZooIcon.Map);
            Decorate(toggle, ZooIcon.Tag);
            Decorate(editButton, ZooIcon.Edit);

            dock = At(lifeUI, "Zoo menu", BL, 247, 57, 454, 66);
            leftNav = ButtonAt(dock, "Animals", Word("동물", "Animals"), ZooIcon.Paw, -153, 0, 142, 62, Cream, Forest, () => { if (page == Page.Animal || Current == null) OpenRecords(); else Visit(Page.Animal); });
            centreNav = ButtonAt(dock, "Habitats", Word("사육장", "Habitats"), ZooIcon.Leaf, 0, 0, 142, 62, Cream, Forest, () => Visit(Page.Regions));
            rightNav = ButtonAt(dock, "Staff", Word("직원", "Staff"), ZooIcon.Keeper, 153, 0, 142, 62, Cream, Forest, () => Visit(Page.Team));
            tip = Panel(lifeUI, "Today's task", Bottom, 92, 63, 444, 78, Forest, 30);
            var face = Panel(tip, "Portrait", Mid, -180, 0, 58, 58, new Color32(255,225,197,255), 29, true);
            tipAvatar = Picture(face, 0, 1, 52);
            tipTitle = Copy(tip, "", -33, 13, 211, 32, 21, Cream);
            tipTitle.resizeTextMinSize = 12;
            tipAction = Copy(tip, "", -33, -14, 211, 28, 17, Mint);
            var badge = Panel(tip, "Next", Mid, 146, 0, 126, 52, Honey, 19, true);
            tipButton = Copy(badge, Word("바로 가기","Start"), -10, 0, 90, 34, 19, Ink, TextAnchor.MiddleCenter);
            Glyph(badge, ZooIcon.Arrow, 39, 0, 19, Ink);
            Action(tip, () =>
            {
                if (Current == null) return;
                if (Current.pending || Current.Sheltered) BrowseArrivals(Current.Sheltered);
                else if (!Current.Exhibited) ChooseDestination();
                else if (NeedsPath(Destination(Current))) GuidePath(Destination(Current));
                else ShowPen(Destination(Current));
            });
            card = Panel(lifeUI, "Care journal", Right, -209, 0, 374, 436, Cream, 31);
            heading = Copy(card, "", -30, 169, 260, 46, 31, Ink);
            subheading = Copy(card, "", -28, 199, 262, 21, 15, Emerald);
            subheading.resizeTextMinSize = 12;
            journalClose = Panel(card, "Close", Mid, 143, 174, 45, 45, Mist, 22, true);
            journalClose.GetComponent<Image>().raycastTarget = true;
            Glyph(journalClose, ZooIcon.Cross, 0, 0, 23, Forest);
            Action(journalClose, () => { if (page == Page.Place) CancelAnimalPlacement(); else CloseJournal(); });
            cycleButton = Panel(card, "Next animal", Mid, 80, 174, 47, 45, Mist, 22, true);
            cycleButton.GetComponent<Image>().raycastTarget = true;
            Glyph(cycleButton, ZooIcon.Arrow, 0, 0, 24, Forest);
            Action(cycleButton, () => SelectAnimal(herd.Data.animals[(selectedIndex + 1) % herd.Data.animals.Count]));
            var banner = Panel(card, "Summary", Mid, 0, 81, 334, 112, Mist, 23, true);
            portraitRing = Panel(banner, "Grade", Mid, -106, 0, 100, 100, Mist, 50, true).GetComponent<Image>();
            portraitBox = Panel(banner, "Tile", Mid, -106, 0, 92, 92, new Color32(255,234,197,255), 46, true);
            portrait = Picture(portraitBox, 0, 1, 85);
            portraitIcon = Glyph(portraitBox, ZooIcon.Leaf, 0, 0, 58, Forest);
            title = Copy(banner, "", 52, 18, 194, 40, 25, Ink);
            title.resizeTextMinSize = 12;
            subtitle = Copy(banner, "", 52, -20, 194, 40, 18, Forest);
            subtitle.resizeTextMinSize = 13;
            prompt = Copy(card, "", 0, -3, 312, 38, 20, Ink);
            hint = Copy(card, "", 0, -38, 312, 40, 17, Faded, TextAnchor.MiddleLeft, false);
            firstAction = ButtonAt(card, "First", "", ZooIcon.Focus, -85, -94, 158, 53, Mist, Forest, First, 19);
            secondAction = ButtonAt(card, "Second", "", ZooIcon.Lock, 85, -94, 158, 53, Mist, Forest, Second, 19);
            animalFeed = ButtonAt(card, "Feed animal", "", ZooIcon.Carrot, -85, -94, 158, 53, Honey, Ink, () => CareForSelected(true), 19);
            animalPet = ButtonAt(card, "Pet animal", "", ZooIcon.Heart, 85, -94, 158, 53, Emerald, Color.white, () => CareForSelected(false), 19);
            primary = ButtonAt(card, "Primary", "", ZooIcon.Paw, 0, -164, 330, 62, Emerald, Color.white, Primary, 23);
            note = Panel(lifeUI, "Feedback", new Vector2(.5f,1), 0, -122, 437, 53, Ink, 25);
            toast = Copy(note, "", 0, 0, 402, 43, 20, Cream, TextAnchor.MiddleCenter);
            CreateFeedback();
            CreateOpening();
            CreateTransit();
            CreateTradeUI();
            CreateShelterUI();
            CreateRenovationUI();
            CreateParkHud();
            CreateExpansionUI();
            card.gameObject.SetActive(false);
            note.gameObject.SetActive(false);
            UpdateLifeUI();
        }

        int shownTicket = -1, shownLevel = -1;
        bool layoutNeedsLand;
        void LayoutLife()
        {
            if (!lifeUI) return;
            float w = safe.rect.width, h = safe.rect.height;
            if (w <= 0 || h <= 0 || (w == lastWidth && h == lastHeight && layoutNeedsLand == herd.Data.NeedsLand)) return;
            layoutNeedsLand = herd.Data.NeedsLand;
            lastWidth = w; lastHeight = h;
            FitHuntReceipt(w, h);
            narrow = w < 1020;
            float scale = Mathf.Clamp((w - 40) / (layoutNeedsLand ? AccountSpan : AccountSpan + 410), .35f, 1f);
            gemBar.localScale = Vector3.one * scale;
            gemBar.anchoredPosition = new Vector2(20 + (AccountSpan - GemWidth / 2) * scale, -52);
            firstSteps.localScale = Vector3.one * Mathf.Min(1f, (w-30)/624);
            firstSteps.anchoredPosition = new Vector2(0, 30+65*firstSteps.localScale.x);
            wallet.localScale = Vector3.one * scale;
            wallet.anchoredPosition = new Vector2(20 + AccountWidth / 2 * scale, -52);
            RefreshTradeUI(page == Page.Home && dock.gameObject.activeSelf);
            LayoutRenovation();
            card.anchorMin = card.anchorMax = narrow ? Bottom : Right;
            card.anchoredPosition = narrow ? new Vector2(0, 327) : new Vector2(-210, 0);
            LayoutShelter();
            // Keep the task clear of both the three management buttons and the hunt button.
            tip.localScale = Vector3.one * Mathf.Min(1f, (w-236)/444);
            tip.anchoredPosition = w < 1160 ? new Vector2(Mathf.Min(0, w*.5f - 198 - 222*tip.localScale.x), 151) :
                new Vector2(Mathf.Min(272, w * .5f - 424), 63);
            dock.localScale = Vector3.one * Mathf.Clamp((w - 220) / 454, .74f, 1);
            dock.anchoredPosition = new Vector2(20 + 227 * dock.localScale.x, 57);
            FitParkHud(w);
            LayoutExpansion();
            if (page == Page.Place || page == Page.Pen || page == Page.Renovate)
                Fly(activePen.Region.transform.TransformPoint(activePen.Centre), PenZoom(page == Page.Place));
        }


        static string GameClockText(long ticks) => ClockText(ticks * 60 / ZooVisits.SecondsPerMinute);

        static string ClockText(long seconds)
        {
            var time = TimeSpan.FromSeconds(Math.Max(0,seconds));
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes:00}:{time.Seconds:00}";
        }

        string SleepStatus => Word($"자는 중 · {ZooState.WakeHour:00}시 기상", $"Asleep until {ZooState.WakeHour:00}:00");
        string ActivityText() => herd.Data.AnimalsAsleep ? SleepStatus : resident.Current switch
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
            hint.color = Faded;
            subtitle.color = Forest;
            bool animal = icon == ZooIcon.Paw;
            portraitRing.color = animal && Current != null ? ZooGrades.ColorFor(Current.rarity) : Mist;
            if (animal) DrawPortrait(portrait, Current);
            ZooPortraits.ShowSex(heading, animal && page == Page.Animal ? Current.Female : null);
            ZooPortraits.ShowSex(title, animal && page != Page.Animal ? Current.Female : null);
            portrait.gameObject.SetActive(animal);
            portraitIcon.gameObject.SetActive(!animal);
            if (!animal && portraitIcon.icon != icon) { portraitIcon.icon = icon; portraitIcon.SetVerticesDirty(); }
        }

        void UpdateLifeUI()
        {
            if (!lifeUI) return;
            if (page == Page.Team) { RefreshTeam(); return; }
            if (staffPortrait) staffPortrait.gameObject.SetActive(false);
            var data = herd.Data;
            long now = herd.Store.Now;
            var careTarget = Current;
            bool homePage = page == Page.Home;
            bool placed = Current != null && Current.Exhibited;
            string name = AnimalName;
            if (page == Page.Pen) placed &= Current?.habitatId == PenId;
            var management = data.Management(now);
            int ticket = management.AdmissionPrice;
            if (shownLevel != management.Level)
            {
                shownLevel = management.Level;
                levelText.text = $"Lv. {shownLevel}";
            }
            if (shownTicket != ticket)
            {
                shownTicket = ticket;
                rateText.text = Word($"입장권 가격  {ticket:N0} G", $"Ticket price  {ticket:N0} G");
            }
            long remaining = placed ? careTarget.CareRemaining(now) : 0;
            bool restingAfterCare = remaining > 0;
            bool fed = placed && (restingAfterCare || careTarget.HasMeal(now));
            bool petted = placed && (restingAfterCare || careTarget.petted);
            bool sleeping = placed && data.AnimalsAsleep;
            bool feedingPage = placed && page == Page.Animal;
            bool canFeed = feedingPage && !sleeping && !restingAfterCare && careTarget.CanEat(now);
            int nextPortion = canFeed ? data.NextFeedGrade(activePen.Region.environment, now) : 0;
            string mealAction = !feedingPage || sleeping ? Word("먹이 주기","Feed") :
                restingAfterCare ? Word("급여 ", "Feed ") + GameClockText(remaining) :
                !canFeed ? Word("배부름","Full") :
                nextPortion == 0 ? Word("사료 구매","Buy feed") :
                Word($"먹이 +{ZooKeeperFeed.Gain(nextPortion)}%", $"Feed +{ZooKeeperFeed.Gain(nextPortion)}%");
            var mealIcon = sleeping ? ZooIcon.Carrot : restingAfterCare ? ZooIcon.Clock : !canFeed ? ZooIcon.Check :
                nextPortion == 0 ? ZooIcon.Shop : ZooIcon.Carrot;
            string careLabel = sleeping ? SleepStatus : restingAfterCare ? Word("다음 돌봄  " + GameClockText(remaining), "Care in  " + GameClockText(remaining)) :
                placed && careTarget.Hungry(now) ? Word("배고픔 · 먹이 필요","Hungry · Feed now") :
                fed ? Word("쓰다듬어 주세요","Ready for petting") : petted ? Word("먹이를 주세요","Ready for food") :
                Word("돌봄이 필요해요","Needs care");
            RefreshGold(data.Gold);
            RefreshOpening(homePage);
            dock.gameObject.SetActive(!FirstStepsActive && !details.transform.parent.gameObject.activeSelf);
            bool readyToOpen = homePage && dock.gameObject.activeSelf && !data.parkOpened && guests.CanWelcomeGuests;
            Show(launchPark, readyToOpen);
            tip.gameObject.SetActive(!readyToOpen && homePage && Current != null && dock.gameObject.activeSelf && !viewingHarbor && !viewingIsland);
            if (BondPanelOpen) RefreshBondPanel(now);
            card.gameObject.SetActive(!BondPanelOpen && !homePage && page != Page.ChoosePen && page != Page.ExpansionMap);
            if (page is Page.ChoosePen or Page.ExpansionMap or Page.Expansion) dock.gameObject.SetActive(false);
            if (tip.gameObject.activeSelf)
            {
                if (placed)
                {
                    var pen = Destination(Current);
                    bool pathNeeded = NeedsPath(pen);
                    tipTitle.text = name + "   ·   " + RegionName(pen.Region);
                    tipButton.text = pathNeeded ? Word("길 연결","Connect") : Word("바로 가기","Start");
                    tipAction.text = pathNeeded ? Word("관람로가 끊겨 있어요","Path needed") : careLabel;
                }
                else
                {
                    tipButton.text = Word("바로 가기","Start");
                    if (!Current.pending && !Current.Sheltered)
                    {
                        tipTitle.text = name + Word("  ·  첫 친구", "  ·  First friend");
                        tipAction.text = Word("사육장에 자리를 골라 주세요","Pick a spot in the habitat");
                    }
                }
            }
            RefreshTransit(homePage && dock.gameObject.activeSelf, now);
            RefreshTradeUI(homePage && dock.gameObject.activeSelf);
            RefreshShelter(now);
            RefreshRenovation(homePage && dock.gameObject.activeSelf, now);
            void Nav(Text button, bool active) => Style(button, active ? Honey : Cream, Forest);
            bool records = page == Page.Animal || Current == null;
            Change(leftNav, records ? Word("도감", "Records") : Word("동물", "Animals"), records ? ZooIcon.Tag : ZooIcon.Paw,
                page == Page.Animal || page == Page.Place ? Honey : Cream, Forest);
            Nav(centreNav, page == Page.Roster || page == Page.Pen || page == Page.Regions || page == Page.Renovate);
            Nav(rightNav, page == Page.Staff);
            UpdateParkHud(homePage && dock.gameObject.activeSelf && !editing);
            RefreshExpansionUI(homePage && dock.gameObject.activeSelf && !editing);
            if (page == Page.ExpansionMap) return;
            if (page == Page.Sets) { UpdateSetLedger(); return; }
            if (homePage || page == Page.Roster || page == Page.Regions || page == Page.ChoosePen) return;
            var care = page == Page.Pen || page == Page.Renovate ? data.Care(PenId) : null;
            string species = Current == null || page != Page.Place && page != Page.Animal ? "" :
                SpeciesName(Current.prefabKey);
            bool cycle = page == Page.Animal && data.animals.Count > 1;
            cycleButton.gameObject.SetActive(cycle);
            // Retain the sex icon's leading inset and fit even a 12-character name before the arrow.
            var nameRect = heading.rectTransform;
            nameRect.offsetMax = new Vector2(cycle ? 46 : 100, nameRect.offsetMax.y);
            heading.resizeTextMinSize = cycle ? 13 : 15;
            Progress(-1, Emerald);
            void PrimaryLabel(string caption, ZooIcon icon, bool active = true) =>
                Change(primary, caption, icon, active ? Emerald : Mist, active ? Color.white : Faded, active);
            void FirstLabel(string caption, ZooIcon icon, bool active = true) =>
                Change(firstAction, caption, icon, Mist, Forest, active);
            void SecondLabel(string caption, ZooIcon icon, bool active = true) =>
                Change(secondAction, caption, icon, Mist, Forest, active);
            switch (page)
            {
                case Page.Expansion: ExpansionCard(); break;
                case Page.Arrivals: ArrivalCard(); break;

                case Page.Place:
                    bool feesDue = NeedsShelterPayment(Current);
                    bool valid = issue == ZooHerd.Reject.None && !feesDue;
                    Summary(Current.Sheltered ? Word("보호소  ·  ", "SHELTER  ·  ") + ShelterStatus(Current) : Current.pending ? Word("사냥에서 돌아왔어요", "HUNT ARRIVAL") : Word("동물 배치","PLACEMENT"),
                        Word("자리 고르기","Pick a spot"), name + AppealText(Current), (name == species ? AnimalRef : species) + "   ·   " + PenName,
                        feesDue ? UnpaidShelterFees : valid ? Word("이 자리에 놓을 수 있어요","This spot is available") : Word("여기에는 놓을 수 없어요","This spot is blocked"),
                        feesDue ? Word("보호비를 납부한 뒤 배치해 주세요", "Pay the shelter bill before placing.") :
                        valid ? Word("울타리 안을 눌러 위치를 바꿔 보세요","Tap inside the fence to adjust") :
                            Word("울타리와 장식물에서 조금 떨어져 보세요","Stay clear of fences and objects"), ZooIcon.Paw);
                    prompt.color = valid ? Emerald : Danger;
                    FirstLabel(Word("추천 위치","Suggest"), ZooIcon.Focus);
                    if (!GuidingCare)
                        SecondLabel(Current.pending ? Word("귀환 목록","Arrivals") : Current.Sheltered ? Word("보호 목록","Shelter") : Word("취소","Cancel"), Current.pending || Current.Sheltered ? ZooIcon.Home : ZooIcon.Cross);
                    if (feesDue) PrimaryLabel(PayShelterFees, ZooIcon.Coin);
                    else PrimaryLabel(Word("배치하기","Place here"), ZooIcon.Check, valid);
                    break;
                case Page.Animal:
                    int feedChance = placed && data.zooLevel >= 2
                        ? ZooFeedPass.ChanceFor(Current.rarity, data.SetsAt(Current.habitatId)) : 0;
                    float growth = Current.Growth(now);
                    string identity = growth < 1 ? Word($"{species}  ·  아기  ·  성장 {(int)(growth * 100)}%",
                        $"{species}  ·  Baby  ·  {(int)(growth * 100)}% grown") :
                        (name == species ? AnimalRef : species) + "  ·  " + PersonalityOf(Current);
                    Summary(Word("동물 수첩","ANIMALS") + (data.animals.Count > 1 ? $"  {selectedIndex+1}/{data.animals.Count}" : "") + "    " + Grade(Current.rarity) + AppealText(Current), name, identity,
                        placed ? PenName + "   ·   " + ActivityText() + "\n" + AnimalNeedsLabel(Current, now) :
                            Current.pending ? Word("귀환   ·   배치 대기","Awaiting placement") : Current.Sheltered ? ShelterStatus(Current) : Word("첫 친구   ·   배치 대기","First friend   ·   Waiting"),
                        placed ? Word($"친밀도 {Current.affection}  ·  인기 {ZooPopularity.Score(data, Current)}  ·  포만감 {Current.Fullness(now)}%",
                            $"Bond {Current.affection}  ·  Appeal {ZooPopularity.Score(data, Current)}  ·  Full {Current.Fullness(now)}%") :
                            Word($"친밀도  {Current.affection} / 100", $"Bond  {Current.affection} / 100"),
                        placed ? Word($"관람 {guests.Admirers(Current)}명 · 손님 촬영 {guests.Photos(Current)}회 · 먹이 {Current.feedPrice}G ({feedChance}%)",
                            $"Watching {guests.Admirers(Current)} · Guest photos {guests.Photos(Current)} · Feed {Current.feedPrice}G ({feedChance}%)") : ProfileHint(), ZooIcon.Paw);
                    Progress(Current.affection * .01f, new Color32(244,111,92,255));
                    if (placed)
                    {
                        if (Current.Sick(data.visits.playSeconds) || Current.Hungry(now)) subtitle.color = Danger;
                        RefreshKeeperFeedOrder();
                        Change(animalFeed, mealAction, mealIcon, canFeed ? Honey : Mist, canFeed ? Ink : Faded, canFeed);
                        bool canPet = !sleeping && !petted;
                        Change(animalPet, petted && !sleeping ? Word("쓰다듬음","Petted") : Word("쓰다듬기","Pet"),
                            petted && !sleeping ? ZooIcon.Check : ZooIcon.Heart,
                            canPet ? Emerald : Mist, canPet ? Color.white : Faded, canPet);
                        FirstLabel(Word("교감하기","Bond"), ZooIcon.Star);
                    }
                    else FirstLabel(Word("이름 변경","Rename"), ZooIcon.Tag);
                    SecondLabel(Current.locked ? Word("잠금 해제","Unlock") : Word("분양 잠금","Lock"), Current.locked ? ZooIcon.Lock : ZooIcon.Open);
                    if (NeedsShelterPayment(Current)) PrimaryLabel(PayShelterFees, ZooIcon.Coin);
                    else PrimaryLabel(placed ? Word("사육장 변경하기","Change habitat") : Word("사육장 선택","Choose habitat"), ZooIcon.Move);
                    break;
                case Page.Renovate: RenovationCard(care); break;
                case Page.Pen:
                    if (GuidingCare && placed)
                    {
                        Show(renovateAction, false);
                        Summary(FirstCareTitle, PenName, name + "  " + AnimalRef,
                            Word($"친밀도 {Current.affection} / 100", $"Bond {Current.affection} / 100"),
                            fed ? Word("이제 쓰다듬어 주세요", "Now tap Pet") : Word("먹이를 주세요", "Tap Feed"),
                            Word("동물마다 따로 돌볼 수 있어요","Care is individual for each animal"), ZooIcon.Paw);
                        Progress(fed || petted ? .5f : 0, Honey);
                        Change(firstAction, fed ? Word("급여 완료","Fed") : Word("먹이 주기","Feed"),
                            fed ? ZooIcon.Check : ZooIcon.Carrot, fed ? Mist : Honey, fed ? Faded : Ink, !fed);
                        Change(secondAction, petted ? Word("완료","Done") : Word("쓰다듬기","Pet"),
                            petted ? ZooIcon.Check : ZooIcon.Heart, fed ? Honey : Mist, fed ? Ink : Faded, fed && !petted);
                        PrimaryLabel(Word("돌봄 보상  ·  친밀도 +1", "Care reward  ·  +1 bond"), ZooIcon.Heart, false);
                        break;
                    }
                    UpdateHabitatOverview(care, now);
                    RenovationAction(care, now);
                    if (careRows.Count > 0 && NeedsPath(activePen)) PrimaryLabel(Word("정문과 길 연결하기", "Connect to entrance"), ZooIcon.Edit);
                    else PrimaryLabel(Word("배치 가능 동물 보기", "View compatible animals"), ZooIcon.Paw);
                    break;
                case Page.Staff: KeeperCard(); break;

                case Page.Port: case Page.Shops: case Page.Service: case Page.Site: case Page.Income: case Page.Management: case Page.FeedSales:
                    TradeCard();
                    break;
            }
        }

        void CareForSelected(bool feed)
        {
            if (page != Page.Animal || !resident || resident.Animal != Current ||
                parkGuide || BondPanelOpen || offer != null || OpeningShowActive) return;
            Tend(feed);
        }

        void First()
        {
            if (parkGuide) return;
            switch (page)
            {
                case Page.Expansion: OpenExpansionMap(); break;
                case Page.Place:
                    PreviewAnimal(herd.Suggest(Current, activePen));
                    Fly(activePen.Region.transform.TransformPoint(activePen.Centre), PenZoom(true));
                    break;
                case Page.Animal:
                    if (!resident) { OpenAnimalRename(); break; }
                    OpenBondPanel();
                    break;
                case Page.Pen: Tend(true); break;
                case Page.Renovate: CompareRenovation(); break;
                case Page.Arrivals:
                    if (!storedList && Pending == 1)
                    {
                        CloseJournal();
                        Notify(Word("다음 사냥 전까지 배치, 분양 또는 입소해 주세요", "Place, adopt out or shelter before hunting again."));
                    }
                    else BrowseArrivals(storedList, true);
                    break;
                case Page.Income: OpenPort(); break;
                case Page.Port: Visit(Page.Income); break;
                case Page.Site: CloseJournal(); break;
                case Page.Shops: OpenKiosk(shopIndex + 1); break;
                case Page.Management: OpenSets(); break;
                case Page.FeedSales: Visit(Page.Management); break;
                case Page.Staff: Visit(Page.Regions); break;
            }
        }

        void Second()
        {
            if (parkGuide) return;
            switch (page)
            {
                case Page.Expansion: NextArea(); break;
                case Page.Place: CancelAnimalPlacement(); break;
                case Page.Arrivals: if (storedList) SelectAnimal(Current); else Admit(); break;
                case Page.Animal:
                    ToggleAdoptionLock();
                    break;
                case Page.Pen: Tend(false); break;
                case Page.Renovate: Visit(Page.Pen); break;
                case Page.Income: OpenKiosk(0); break;
                case Page.Port: CloseJournal(); ShowHarbor(); break;
                case Page.Shops: OpenProduct(null); break;
                case Page.Site: StartShop(siteKiosk); break;
                case Page.Management: Visit(Page.Team); break;
                case Page.FeedSales: Visit(Page.Income); break;
                case Page.Staff: KeeperSecond(); break;
            }
        }

        void Primary()
        {
            if (parkGuide || GuidingCare && page == Page.Pen) return;
            switch (page)
            {
                case Page.Expansion: ConfirmExpansion(); break;
                case Page.Place: if (NeedsShelterPayment(Current)) OpenShelterBill(); else ConfirmAnimal(); break;
                case Page.Arrivals:
                    if (!storedList && FullTransport) ReviewOffer();
                    else if (NeedsShelterPayment(Current)) OpenShelterBill();
                    else if (herd.IsOpen(activePen)) ChooseDestination();
                    else if (herd.Data.IsLandPurchased(activePen.Region))
                    {
                        CloseJournal();
                        BeginInstall(placement.Items.First(i => i.habitat == activePen.Region));
                    }
                    else BrowseMarket(PlotSku(activePen));
                    break;
                case Page.Renovate: ConfirmRenovation(); break;
                case Page.Pen:
                    if (herd.Count(activePen) > 0 && NeedsPath(activePen)) GuidePath(activePen);
                    else Visit(Page.Roster);
                    break;
                case Page.Animal: ChooseDestination(); break;
                case Page.Income: Visit(Page.Management); break;
                case Page.Management: Visit(Page.FeedSales); break;
                case Page.FeedSales: Visit(Page.Regions); break;
                case Page.Service: StartShop(Visits.kiosks[shopIndex]); break;
                case Page.Port: case Page.Shops: case Page.Site: ConfirmTrade(); break;
                case Page.Staff: KeeperPrimary(); break;
            }
        }

        void Tend(bool feed)
        {
            var animal = Current;
            if (herd.Data.AnimalsAsleep || animal == null || !animal.Exhibited || animal.habitatId != PenId ||
                animal.CareRemaining(herd.Store.Now) > 0 || !feed && animal.petted) return;
            bool lesson = GuidingCare;
            if (lesson && (animal.id != herd.Data.firstCareId || !feed && !animal.HasMeal(herd.Store.Now))) return;
            if (feed && !lesson)
            {
                if (!animal.CanEat(herd.Store.Now)) return;
                var habitat = activePen.Region.environment;
                if (herd.Data.NextFeedGrade(habitat, herd.Store.Now) == 0)
                {
                    BrowseMarket(ZooKeeperFeed.For(habitat, 1).Sku);
                    return;
                }
            }
            int before = animal.affection;
            if (!herd.Store.Tend(animal, feed))
            {
                Notify(SaveError);
                return;
            }
            if (actors.TryGetValue(animal, out var actor)) actor.React(feed);
            bool complete = animal.CareRemaining(herd.Store.Now) > 0;
            Respond(complete || !feed ? ZooIcon.Heart : ZooIcon.Carrot);
            if (lesson)
            {
                if (complete)
                {
                    if (GuidingCare)
                    {
                        GuideFirstCare();
                        return;
                    }
                    CloseJournal();
                    ExplainStep(Word("첫 돌봄 완료", "First care complete"),
                        Word("돌봄을 마쳐 [[친밀도]]가 1 올랐어요!\n이제 [[개장하기]]를 눌러\n첫 손님을 맞아 주세요.",
                            "Care complete! [[+1 bond]]! Tap [[Open zoo]] to welcome your first visitors."), OkayGuide, FocusParkLesson);
                }
                else
                {
                    UpdateLifeUI();
                    ExplainPetting();
                }
                return;
            }
            Notify(complete ? animal.affection > before ? Word("돌봄 완료!   친밀도 +1","All done!   Bond +1") :
                Word("돌봄 완료!   친밀도 최대","All done!   Max bond") :
                feed ? Word($"사료 1개 사용  ·  포만감 {animal.Fullness(herd.Store.Now)}%",
                    $"1 portion used  ·  Fullness {animal.Fullness(herd.Store.Now)}%") : Word("쓰다듬어 줬어요","Petted"));
            UpdateLifeUI();
        }
    }
}
