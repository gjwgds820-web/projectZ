using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Tool = ProjectZ.MapEdit.HuntingCaptureTool;

namespace ProjectZ.MapEdit
{
    public enum HuntingShelf { Grounds, Rope, Ammo, Lures, Traps, Wire }

    // Keys are based on gameplay IDs, independent of the shelf and of the illustration's position.
    public sealed class HuntingOffer
    {
        public readonly HuntingShelf Shelf;
        public readonly Tool Tool;
        public readonly int Variant, Price, Tile;
        public readonly string Key;
        public bool Ground => Shelf == HuntingShelf.Grounds;
        public bool Consumable => !Ground && Shelf != HuntingShelf.Rope;
        public int MaxPurchase => Consumable ? 99 : 1;

        internal HuntingOffer(HuntingShelf shelf, Tool tool, int variant, int price, int tile)
        {
            Shelf = shelf;
            Tool = tool;
            Variant = variant;
            Price = price;
            Tile = tile;
            Key = (Ground ? "Ground" : tool.ToString()) + "_" + variant;
        }

        public string Name(bool ko) => Shelf switch
        {
            HuntingShelf.Grounds => HuntingShop.GroundName(Variant,ko),
            HuntingShelf.Rope => NdsRopeRules.DisplayName((NdsRopeGrade)Variant,ko),
            HuntingShelf.Ammo => HuntingGunKit.DisplayName((HuntingGunId)Variant,ko),
            _ => HuntingFieldGear.DisplayName((HuntingFieldItemKind)Variant,ko)
        };

        public string Effect(bool ko) => Shelf switch
        {
            HuntingShelf.Grounds => Variant switch
            {
                0 => ko ? "푸른 초원에서 시작하는 첫 사냥터" : "Your first island of open meadows",
                2 => ko ? "여름과 가을엔 단풍섬에서 순록을 찾아보세요" : "Find reindeer on Maple Isle in summer and autumn",
                _ => ko ? "노을빛 들판에서 하이에나를 찾아보세요" : "Look for hyenas on the sunset plains"
            },
            HuntingShelf.Rope => HuntingItemText.RopeEffect((NdsRopeGrade)Variant,ko),
            HuntingShelf.Ammo => HuntingItemText.AmmoEffect((HuntingGunId)Variant,ko),
            _ => HuntingItemText.Field((HuntingFieldItemKind)Variant,ko).effect
        };

        public void Art(RawImage image)
        {
            var (sheet, columns, rows) = Shelf switch
            {
                HuntingShelf.Grounds => ("Grounds", 3, 1),
                HuntingShelf.Rope => ("Cord", 3, 4),
                HuntingShelf.Ammo => ("Charges", 4, 3),
                HuntingShelf.Lures => ("Lure", 4, 2),
                HuntingShelf.Traps => ("Pods", 4, 2),
                _ => ("Reels", 3, 2)
            };
            image.texture = Resources.Load<Texture2D>("ZooShop/"+sheet);
            image.uvRect = new Rect((float)(Tile%columns)/columns, 1f-(float)(1+Tile/columns)/rows, 1f/columns, 1f/rows);
            var max = image.rectTransform.sizeDelta;
            image.rectTransform.sizeDelta = Vector2.one*Mathf.Min(max.x,max.y);
            image.raycastTarget = false;
        }
    }

    public static partial class HuntingShop
    {
        public static readonly IReadOnlyList<HuntingOffer> Offers = Create().AsReadOnly();
        static readonly Dictionary<string,HuntingOffer> keys = Offers.ToDictionary(o => o.Key);
        static readonly Dictionary<(Tool,int),HuntingOffer> items =
            Offers.Where(o => !o.Ground).ToDictionary(o => (o.Tool,o.Variant));
        static readonly Dictionary<int,HuntingOffer> islands =
            Offers.Where(o => o.Ground).ToDictionary(o => o.Variant);

        static List<HuntingOffer> Create()
        {
            var list = new List<HuntingOffer>();
            void Shelf<T>(HuntingShelf category, Tool tool, IReadOnlyList<T> variants, params int[] prices)
            {
                if (variants.Count != prices.Length) throw new InvalidOperationException("Missing prices for " + category);
                for (int i=0; i<variants.Count; i++)
                    list.Add(new HuntingOffer(category,tool,Convert.ToInt32(variants[i]),prices[i],i));
            }

            Shelf(HuntingShelf.Grounds, Tool.Move, new[]{0,2,4}, 0,60,120);
            Shelf(HuntingShelf.Rope, Tool.Rope, NdsRopeRules.Grades, 0,10,15,20,25,30,40,45,50,60,70,80);
            Shelf(HuntingShelf.Ammo, Tool.Gun, HuntingGunKit.All, 3,4,4,5,5,6,5,6,6,7,7,8);
            Shelf(HuntingShelf.Lures, Tool.Bait, HuntingFieldGear.BaitKinds, 1,2,3,3,3,4,2,3);
            Shelf(HuntingShelf.Traps, Tool.Bait, HuntingFieldGear.TrapKinds, 2,3,3,3,4,5,5,6);
            Shelf(HuntingShelf.Wire, Tool.Wire, HuntingFieldGear.WireKinds, 2,3,3,4,4,5);
            return list;
        }

        public static HuntingOffer Find(string key) => key != null && keys.TryGetValue(key,out var item) ? item : null;
        public static HuntingOffer Item(Tool tool, int variant) => items.TryGetValue((tool,variant),out var item) ? item : null;
        public static HuntingOffer Ground(int variant) => islands.TryGetValue(variant,out var island) ? island : null;
        public static string GroundName(int variant, bool korean) => variant switch
        {
            0 => korean ? "초록섬" : "Green Isle",
            2 => korean ? "단풍섬" : "Maple Isle",
            4 => korean ? "노을섬" : "Sunset Isle",
            _ => ""
        };

        public static void GroundArt(RawImage image, int mapVariantId) => Ground(mapVariantId)?.Art(image);
        public static void Art(RawImage image, Tool tool, int variant) => Item(tool,variant)?.Art(image);
    }
}
