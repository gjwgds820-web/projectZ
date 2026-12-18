using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooDecoration
    {
        internal readonly struct Design
        {
            public readonly string sku, ko, en;
            public readonly int price;
            public readonly bool garden;

            public Design(string sku, string ko, string en, int price, bool garden = false)
            {
                this.sku = sku; this.ko = ko; this.en = en;
                this.price = price; this.garden = garden;
            }
        }

        internal static readonly Design[] Designs =
        {
            new("PlazaFountain", "중앙 광장 분수", "Plaza fountain", 24),
            new("CranePair", "두루미 조각상", "Crane sculpture", 16),
            new("TrailMap", "공원 안내 지도", "Park directory", 7),
            new("Gazebo", "팔각 정자", "Garden gazebo", 22),
            new("RoseArch", "장미 아치", "Rose arch", 12),
            new("PicnicTable", "파라솔 테이블", "Picnic table", 10),
            new("FlowerCart", "꽃수레", "Flower cart", 9),
            new("Pennants", "축제 깃발", "Festival flags", 6),
            new("LilyPond", "수련 연못", "Lily pond", 15, true),
            new("PawHedge", "발바닥 토피어리", "Paw topiary", 11, true),
            new("BambooGrove", "대나무 정원", "Bamboo grove", 8, true),
            new("BirchGrove", "자작나무 숲", "Birch grove", 9, true),
            new("IslandPalms", "야자수 화단", "Island palms", 10, true),
            new("CherryTree", "벚꽃나무", "Cherry blossom", 14, true),
            new("Cascade", "바위 폭포", "Rock cascade", 20, true)
        };

        internal static Design DesignOf(string sku)
        {
            foreach (var design in Designs) if (design.sku == sku) return design;
            return default;
        }

        internal const string Prefix = "decor_";
        public string id, sku;
        public const int Limit = 5;
        public const int FirstPlacementXp = 2;
        public bool installed, rewarded;

        internal static bool IsKey(string key) => key != null && key.StartsWith(Prefix, StringComparison.Ordinal);
    }

    public sealed partial class ZooState
    {
        public List<ZooDecoration> decorations = new();
        public int DecorationCount(string sku,bool storedOnly=false)
        {
            int count=0;
            foreach(var d in decorations)
                if(d.sku==sku && (!storedOnly || !d.installed)) count++;
            return count;
        }
        public int DecorationXp
        {
            get
            {
                int xp=0;
                foreach(var item in decorations)
                    if(item.rewarded) xp+=ZooDecoration.FirstPlacementXp;
                return xp;
            }
        }

        internal bool ValidDecorations()
        {
            if (decorations == null) return false;
            var ids = new HashSet<string>();
            var used = new HashSet<string>();
            var active = new HashSet<string>();
            foreach (var item in decorations)
            {
                if (item == null || !ZooDecoration.IsKey(item.id) || item.id.Length != ZooDecoration.Prefix.Length + 32 ||
                    !Guid.TryParseExact(item.id.Substring(ZooDecoration.Prefix.Length), "N", out _) ||
                    !ids.Add(item.id) || ZooStore.DecorationPrice(item.sku) < 0) return false;
                if (item.installed) active.Add(item.id);
            }

            // Reconstruct ownership by order ID, including removals and re-placement.
            var placed = new HashSet<string>();
            foreach (var edit in edits)
            {
                if (!ZooDecoration.IsKey(edit.objectId)) continue;
                if (!ids.Contains(edit.objectId) || edit.turns < 0 || edit.turns >= 6 || edit.roadCount != 0) return false;
                if (edit.install)
                {
                    if (edit.erase || !placed.Add(edit.objectId)) return false;
                    used.Add(edit.objectId);
                }
                else if (edit.erase ? !placed.Remove(edit.objectId) : !placed.Contains(edit.objectId)) return false;
            }
            if (!placed.SetEquals(active)) return false;
            // Also reconstruct first placements from saves made before XP existed.
            foreach (var item in decorations) item.rewarded=used.Contains(item.id);
            return true;
        }
    }

    public sealed partial class ZooStore
    {
        public static int DecorationPrice(string sku) => sku switch
        {
            "Bench" => 5,
            "StreetLight" => 6,
            "FlowerBed_01" or "FlowerBed_02" or "FlowerBed_03" or "FlowerBed_09" or "FlowerBed_12" => 4,
            _ => ZooDecoration.DesignOf(sku) is { price: > 0 } design ? design.price : -1
        };

        public bool PurchaseDecoration(string sku)
        {
            int price = DecorationPrice(sku);
            var items = Data.decorations;
            if (price < 0 || Data.DecorationCount(sku) >= ZooDecoration.Limit) return false;
            var item = new ZooDecoration { id = ZooDecoration.Prefix + Guid.NewGuid().ToString("N"), sku = sku };
            return Trade(-price, () => items.Add(item), () => items.Remove(item));
        }

        internal bool InstallDecoration(string id, ZooEdit install)
        {
            var item = Data.decorations.Find(d => d.id == id);
            if (item == null || item.installed || !install.install || install.objectId != id ||
                install.erase || install.turns < 0 || install.turns >= 6) return false;
            bool alreadyRewarded=item.rewarded;
            return Trade(0, () =>
            {
                item.installed = true;
                item.rewarded = true;
                Data.edits.Add(install);
            }, () =>
            {
                Data.edits.RemoveAt(Data.edits.Count - 1);
                item.installed = false;
                item.rewarded = alreadyRewarded;
            });
        }

        internal bool StoreDecoration(string id)
        {
            var item=Data.decorations.Find(d=>d.id==id);
            if(item==null || !item.installed) return false;
            var removal=new ZooEdit { objectId=id, erase=true };
            return Trade(0, () =>
            {
                Data.edits.Add(removal);
                item.installed=false;
            }, () =>
            {
                Data.edits.RemoveAt(Data.edits.Count-1);
                item.installed=true;
            });
        }
    }
}
