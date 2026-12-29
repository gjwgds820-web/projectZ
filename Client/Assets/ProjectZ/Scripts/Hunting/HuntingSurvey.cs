using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    internal enum TrailKind { Footprint, Droppings, Food }

    [Serializable]
    internal sealed class HuntingSign
    {
        public int ground;
        public TrailKind kind;
        public string model;
        public long minutes;
    }

    // Show the same candidates used by the field, without rolling a population.
    internal sealed class HuntingSurvey
    {
        static readonly Color Ink = new Color32(26, 64, 55, 255), Pine = new Color32(16, 85, 70, 255),
            Mint = new Color32(222, 239, 219, 255), Cream = new Color32(255, 250, 234, 255),
            Gold = new Color32(255, 202, 84, 255), Green = new Color32(16, 132, 95, 255);
        readonly HuntingInventory inventory;
        readonly Font font;
        readonly bool ko, fromZoo;
        readonly Func<string, string> name;
        readonly Func<double> now;
        readonly Action<int, string> confirm;
        readonly Action cancel;
        readonly RectTransform dim;
        RectTransform sheet;
        int ground, phase = -1;
        string target;
        readonly string[] seasons;

        internal static string[] Roster(int variant, long minutes)
        {
            return HuntingGroundTable.Load().For(variant, minutes).Entries
                .Select(e => e.Model).OrderBy(ZooPortraits.Number).ToArray();
        }

        internal HuntingSurvey(RectTransform parent, Font typeface, bool korean, HuntingInventory bag,
            int initial, string model, Func<string, string> modelName, Func<double> clock,
            Action<int, string> choose, Action close, bool park)
        {
            font = typeface;
            ko = korean;
            inventory = bag;
            ground = initial;
            target = model;
            name = modelName;
            now = clock;
            confirm = choose;
            cancel = close;
            fromZoo = park;
            seasons = ko ? new[] { "봄", "여름", "가을", "겨울" } : new[] { "Spring", "Summer", "Autumn", "Winter" };
            dim = Box(parent, "Hunting survey", 0, 0, 0, 0, new Color(.025f, .13f, .12f, .72f), 0, Close);
            dim.anchorMin = Vector2.zero;
            dim.anchorMax = Vector2.one;
            Tick();
        }

        internal void Tick()
        {
            if (!dim) return;
            double time = now();
            long minute = (long)Math.Floor(time + 1e-8);
            bool night = HuntingDayNightCycle.IsWildlifeSleepHour((float)(time % 1440 / 60));
            int season = NdsEncounterRules.SeasonIndex(minute);
            int window = 2 * season + (night ? 1 : 0);
            if (window != phase)
            {
                phase = window;
                Draw(minute, season, night);
            }
            var bounds = dim.rect;
            float scale = Mathf.Clamp(Mathf.Min((bounds.width - 20) / 954, (bounds.height - 18) / 568), .1f, 1.22f);
            sheet.localScale = Vector3.one * scale;
        }

        void Close()
        {
            dim.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(dim.gameObject);
            cancel();
        }

        void Refresh()
        {
            phase = -1;
            Tick();
        }

        void Draw(long minute, int season, bool night)
        {
            if (sheet)
            {
                sheet.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(sheet.gameObject);
            }
            sheet = Box(dim, "Survey", 0, 0, 954, 568, Cream, 32);
            sheet.GetComponent<ZooPlate>().raycastTarget = true;
            // Consume empty space on the sheet, keeping the outside tap dismissible.
            sheet.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
            Icon(sheet, ZooIcon.Binoculars, -424, 242, 36, Green);
            TextAt(sheet, W("사냥터 탐색", "Field survey"), -302, 243, 190, 30, Ink, true);
            TextAt(sheet, seasons[season] + "  ·  " + (night ? W("야간", "Night") : W("주간", "Daytime")),
                304, 242, 198, 20, Pine);
            var quit = Box(sheet, "Close", 426, 241, 47, 47, Mint, 24, Close);
            Icon(quit, ZooIcon.Cross, 0, 0, 23, Pine);
            for (int i = 0; i < 3; i++)
            {
                int id = i * 2;
                bool open = inventory.HasGround(id), active = id == ground;
                var tab = Box(sheet, "Island" + id, (i - 1) * 304, 171, 291, 67, active ? Pine : Mint, 19,
                    open && !active ? () => { ground = id; target = null; Refresh(); } : null);
                var image = Rect(tab, "Island", -87, 1, 85, 55).gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                HuntingShop.GroundArt(image, id);
                if (!open) image.color = new Color(1, 1, 1, .42f);
                TextAt(tab, HuntingShop.GroundName(id, ko), 26, 1, 139, 21, active ? Color.white : Ink);
                if (active || !open) Icon(tab, active ? ZooIcon.Check : ZooIcon.Lock, 112, 1, 24, active ? Gold : Pine);
            }

            int variant = ground + (night ? 1 : 0);
            var window = HuntingGroundTable.Load().For(variant, minute);
            var limits = window.Limits;
            var list = Roster(variant, minute);
            if (!list.Contains(target)) target = null;
            TextAt(sheet, W($"출현 가능 동물  {list.Length}종", $"Possible species  ·  {list.Length}"), -307, 104, 277, 21, Ink, true);
            TextAt(sheet, W("동물을 눌러 관심 동물로 지정하세요", "Tap a species to follow its tracks"),
                20, 103, 290, 16, Pine);
            var roster = Rect(sheet, "Roster", -139, -55, 612, 272);
            int columns = list.Length <= 12 ? 4 : 5;
            int rows = Mathf.Max(2, (list.Length + columns - 1) / columns);
            float w = 612f / columns, h = 272f / rows;
            for (int i = 0; i < list.Length; i++)
            {
                string key = list[i];
                bool selected = key == target;
                var cell = Box(roster, "Species" + i, (i % columns + .5f) * w - 306, 136 - (i / columns + .5f) * h,
                    w - 7, h - 7, selected ? Gold : Mint, 16, () => { target = selected ? null : key; Refresh(); });
                float size = Mathf.Min(h - 34, 89);
                var art = Rect(cell, "Portrait", 0, 11, size, size).gameObject.AddComponent<RawImage>();
                ZooPortraits.Set(art, key);
                art.raycastTarget = false;
                TextAt(cell, name(key), 0, -h * .5f + 21, w - 16, 17, Ink);
                if (selected) Icon(cell, ZooIcon.Check, w * .5f - 21, h * .5f - 20, 21, Pine);
            }

            TextAt(sheet, W("마지막으로 발견한 흔적", "Latest tracks"), 317, 104, 270, 21, Ink);
            for (int i = 0; i < 3; i++)
            {
                var kind = (TrailKind)i;
                var sign = inventory.LatestSign(ground, kind);
                var card = Box(sheet, "Trail" + i, 317, 36 - i * 91, 261, 83, new Color32(242,233,207,255), 17);
                var circle = Box(card, "Mark", -86, 0, 56, 56, Cream, 28);
                Icon(circle, Symbol(kind), 0, 0, 32, Tone(kind));
                TextAt(card, KindName(kind, ko), 33, 15, 164, 18, Pine, true);
                string label = W("아직 발견하지 못했어요", "No sightings yet");
                if (sign != null && ZooPortraits.Number(sign.model) > 0)
                {
                    long t = sign.minutes;
                    label = name(sign.model) + W($"  ·  {t/1440+1}일 {t/60%24:00}:{t%60:00}", $"  ·  D{t/1440+1} {t/60%24:00}:{t%60:00}");
                }
                TextAt(card, label, 33, -15, 165, 16, Ink, true);
            }
            var bar = Box(sheet, "Focus", -140, -233, 607, 64, Pine, 19);
            Icon(bar, ZooIcon.Focus, -270, 0, 28, Gold);
            TextAt(bar, target == null ? W("자유 탐색", "Explore freely") : W("관심 동물  ·  ", "Follow  ·  ") + name(target),
                -127, 1, 215, 20, Color.white, true);
            string summary = W($"한 번에 {limits.MinSpecies}~{limits.MaxSpecies}종 · {limits.MinAnimals}~{limits.MaxAnimals}마리",
                $"{limits.MinSpecies}–{limits.MaxSpecies} species · {limits.MinAnimals}–{limits.MaxAnimals} animals");
            if (target != null)
            {
                int chance = window.Entries.First(e => e.Model == target).Chance;
                var habitat = ZooSpecies.EnvironmentFor(target) switch
                {
                    ProjectZ.MapAuthoring.HabitatEnvironment.Forest => W("숲 사육장", "Forest habitat"),
                    ProjectZ.MapAuthoring.HabitatEnvironment.Waterside => W("수변 사육장", "Waterside habitat"),
                    _ => W("초원 사육장", "Grassland habitat")
                };
                summary = W($"출현 확률 {chance}% · {habitat}", $"{chance}% per hunt · {habitat}");
            }
            TextAt(bar, summary, 146, 0, 270, 16, Mint);
            var action = Box(sheet, "Confirm", 317, -233, 261, 64, Green, 19,
                () => { Close(); confirm(ground, target); });
            TextAt(action, fromZoo ? W("사냥터 이동", "Travel") : W("선택 완료", "Select"), -12, 1, 175, 23, Color.white);
            Icon(action, ZooIcon.Arrow, 95, 0, 23, Color.white);
        }

        internal static ZooIcon Symbol(TrailKind kind) => kind == TrailKind.Footprint ? ZooIcon.Paw :
            kind == TrailKind.Droppings ? ZooIcon.Droppings : ZooIcon.Leaf;
        internal static Color Tone(TrailKind kind) => kind == TrailKind.Footprint ? Pine :
            kind == TrailKind.Droppings ? new Color32(148, 83, 46, 255) : Green;
        internal static string KindName(TrailKind kind, bool ko) => kind switch
        {
            TrailKind.Footprint => ko ? "발자국" : "Footprints",
            TrailKind.Droppings => ko ? "배설물" : "Droppings",
            _ => ko ? "먹이 흔적" : "Feeding signs"
        };
        string W(string kr, string en) => ko ? kr : en;
        static RectTransform Rect(Transform parent, string id, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(id, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }
        static RectTransform Box(Transform parent, string id, float x, float y, float w, float h, Color color,
            float radius, Action click = null)
        {
            var rect = Rect(parent, id, x, y, w, h);
            var frame = rect.gameObject.AddComponent<ZooPlate>();
            frame.color = color;
            frame.radius = radius;
            frame.flat = click == null || radius == 0;
            frame.raised = !frame.flat;
            frame.raycastTarget = click != null;
            if (click != null)
            {
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = frame;
                button.onClick.AddListener(click.Invoke);
            }
            return rect;
        }
        static void Icon(Transform parent, ZooIcon icon, float x, float y, float size, Color color)
        {
            var graphic = Rect(parent, "Symbol", x, y, size, size).gameObject.AddComponent<ZooGlyph>();
            graphic.icon = icon;
            graphic.raycastTarget = false;
            graphic.color = color;
        }
        void TextAt(Transform parent, string label, float x, float y, float w, int size, Color color, bool left = false)
        {
            var text = Rect(parent, "Caption", x, y, w, size + 12).gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.text = label;
            text.font = font;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 11;
            text.resizeTextMaxSize = size;
            text.color = color;
            text.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
        }
    }
}
