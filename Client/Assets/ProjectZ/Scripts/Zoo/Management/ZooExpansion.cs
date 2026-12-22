using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public static class ZooExpansion
    {
        // IDs are permanent. Keep prerequisite IDs lower than the area they unlock.
        public const int Count = 9;

        [Serializable] sealed class Area
        {
            public int id = -1, price = 0, level = 0;
            public string ko = "", en = "";
            public int[] requires = null;
            [NonSerialized] public int requiredMask;
        }

        [Serializable] sealed class Table { public Area[] entries = null; }
        static Area[] areas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => areas = null;

        static Area[] Read()
        {
            var asset = Resources.Load<TextAsset>("Tables/ZooExpansion");
            var rows = asset ? JsonUtility.FromJson<Table>(asset.text)?.entries : null;
            if (rows == null || rows.Length != Count)
                throw new InvalidDataException("Missing park expansion table");

            var byId = new Area[Count];
            foreach (var row in rows)
            {
                if (row == null || !Known(row.id) || byId[row.id] != null ||
                    row.level < 1 || row.price <= 0 || row.requires == null ||
                    string.IsNullOrWhiteSpace(row.ko) || string.IsNullOrWhiteSpace(row.en))
                    throw new InvalidDataException("Invalid park expansion rule");
                foreach (int parent in row.requires)
                {
                    if (parent < 0 || parent >= row.id || (row.requiredMask & (1 << parent)) != 0)
                        throw new InvalidDataException("Invalid expansion prerequisite for " + row.id);
                    row.requiredMask |= 1 << parent;
                }
                byId[row.id] = row;
            }
            return byId;
        }

        internal static bool Known(int id) => id >= 0 && id < Count;
        static Area Rule(int id) => Known(id) ? (areas ??= Read())[id] : null;

        public static string Name(int id, bool ko)
        {
            var area = Rule(id);
            return area == null ? "" : ko ? area.ko : area.en;
        }

        public static int Price(int id) => Rule(id)?.price ?? 0;
        public static int Level(int id) => Rule(id)?.level ?? 0;
        public static int[] Requires(int id)
        {
            var ids = Rule(id)?.requires;
            return ids == null || ids.Length == 0 ? Array.Empty<int>() : (int[])ids.Clone();
        }

        internal static bool Connected(int id, int opened)
        {
            var area = Rule(id);
            return area != null && (opened & area.requiredMask) == area.requiredMask;
        }
    }

    [Serializable]
    public sealed class ZooExpansionReceipt
    {
        public int id = -1;
        // Apply this area immediately after the first editCount entries during replay.
        // Several areas can be bought without an intervening edit.
        public int editCount = -1;
    }

    public sealed partial class ZooState
    {
        public List<ZooExpansionReceipt> expansions = new();

        internal int ExpansionUndoFloor => Math.Max(Math.Max(retiredRoomBoundary, retiredTransportBoundary) - 1,
            expansions.Count == 0 ? 0 : expansions[expansions.Count - 1].editCount);

        public bool AreaOpen(int id)
        {
            if (!ZooExpansion.Known(id)) return false;
            foreach (var receipt in expansions)
                if (receipt.id == id) return true;
            return false;
        }

        // Affordability is separate so the map can display how much gold is missing.
        public bool CanExpand(int id)
        {
            if (!ZooExpansion.Known(id) || FirstHunt || NeedsLand || zooLevel < ZooExpansion.Level(id)) return false;
            int opened = 0;
            foreach (var receipt in expansions)
            {
                if (receipt.id == id) return false;
                opened |= 1 << receipt.id;
            }
            return ZooExpansion.Connected(id, opened);
        }

        internal bool ValidExpansions()
        {
            if (expansions.Count == 0) return true;
            if (expansions.Count > ZooExpansion.Count || FirstHunt || NeedsLand) return false;

            // Prices and level thresholds govern future purchases only. Validate
            // historical order against area topology and indivisible path edits.
            int opened = 0, cursor = 0;
            foreach (var receipt in expansions)
            {
                if (receipt == null || !ZooExpansion.Known(receipt.id) || (opened & (1 << receipt.id)) != 0 ||
                    !ZooExpansion.Connected(receipt.id, opened) || receipt.editCount < legacyLayoutCount ||
                    receipt.editCount < cursor || receipt.editCount > edits.Count) return false;
                opened |= 1 << receipt.id;
                while (cursor < receipt.editCount)
                {
                    int length = edits[cursor].roadCount;
                    if (length == 0) { cursor++; continue; }
                    if (length < 2 || length > receipt.editCount - cursor) return false;
                    for (int i = 0; i < length; i++)
                    {
                        var step = edits[cursor + i];
                        if (step.install || step.erase || !string.IsNullOrEmpty(step.objectId) ||
                            i > 0 && step.roadCount != 0) return false;
                    }
                    cursor += length;
                }
            }
            return true;
        }
    }

    public sealed partial class ZooStore
    {
        internal bool BuyExpansion(int id)
        {
            if (!Data.CanExpand(id)) return false;
            int price = ZooExpansion.Price(id);
            if (price <= 0 || Data.Gold < price) return false;
            var receipt = new ZooExpansionReceipt { id = id, editCount = Data.edits.Count };
            return Trade(-price, () => Data.expansions.Add(receipt), () => Data.expansions.Remove(receipt));
        }
    }
}
