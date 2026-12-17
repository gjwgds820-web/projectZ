using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooDecoration
    {
        internal const string Prefix = "decor_";
        public string id, sku;
        public bool installed;

        internal static bool IsKey(string key) => key != null && key.StartsWith(Prefix, StringComparison.Ordinal);
    }

    public sealed partial class ZooState
    {
        public List<ZooDecoration> decorations = new();

        internal bool ValidDecorations()
        {
            if (decorations == null) return false;
            var ids = new HashSet<string>();
            var held = new HashSet<string>();
            var active = new HashSet<string>();
            foreach (var item in decorations)
            {
                if (item == null || !ZooDecoration.IsKey(item.id) || item.id.Length != ZooDecoration.Prefix.Length + 32 ||
                    !Guid.TryParseExact(item.id.Substring(ZooDecoration.Prefix.Length), "N", out _) ||
                    !ids.Add(item.id) || ZooStore.DecorationPrice(item.sku) < 0) return false;
                if (item.installed) active.Add(item.id);
                else if (!held.Add(item.sku)) return false;
            }

            // Each copy has one installation, optionally followed by moves.
            // A held copy must never acquire a footprint during replay.
            var placed = new HashSet<string>();
            foreach (var edit in edits)
            {
                if (!ZooDecoration.IsKey(edit.objectId)) continue;
                if (edit.erase || edit.turns < 0 || edit.turns >= 6 || !active.Contains(edit.objectId)) return false;
                if (edit.install ? !placed.Add(edit.objectId) : !placed.Contains(edit.objectId)) return false;
            }
            return placed.Count == active.Count;
        }
    }

    public sealed partial class ZooStore
    {
        public static int DecorationPrice(string sku) => sku switch
        {
            "Bench" => 5,
            "StreetLight" => 6,
            "FlowerBed_01" or "FlowerBed_02" or "FlowerBed_03" or "FlowerBed_09" or "FlowerBed_12" => 4,
            _ => -1
        };

        public bool PurchaseDecoration(string sku)
        {
            int price = DecorationPrice(sku);
            var items = Data.decorations;
            if (price < 0 || items.Exists(d => d.sku == sku && !d.installed)) return false;
            var item = new ZooDecoration { id = ZooDecoration.Prefix + Guid.NewGuid().ToString("N"), sku = sku };
            return Trade(-price, () => items.Add(item), () => items.Remove(item));
        }

        internal bool InstallDecoration(string id, ZooEdit install)
        {
            var item = Data.decorations.Find(d => d.id == id);
            if (item == null || item.installed || !install.install || install.objectId != id ||
                install.erase || install.turns < 0 || install.turns >= 6) return false;
            return Trade(0, () =>
            {
                item.installed = true;
                Data.edits.Add(install);
            }, () =>
            {
                Data.edits.RemoveAt(Data.edits.Count - 1);
                item.installed = false;
            });
        }
    }
}
