using System;
using System.Collections.Generic;
using System.IO;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Tool = ProjectZ.MapEdit.HuntingCaptureTool;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class HuntingInventory
    {
        [Serializable]
        sealed class Entry
        {
            public string key;
            public int count;
        }

        [SerializeField] int latestGround;
        // Older parks have no upgrades. Store the purchased steps so they start with two slots.
        [SerializeField] internal int captureUpgrades;
        [SerializeField] List<Entry> stock = new();
        [NonSerialized] internal Func<bool> persist;
        [NonSerialized] internal int departureLevel = 1;

        public int LatestGround => latestGround;
        public int CaptureLimit => ZooState.BaseCaptureLimit + captureUpgrades;
        public bool HasGround(int mapVariantId) => HuntingShop.Ground(mapVariantId) != null && mapVariantId <= latestGround;
        public bool HasHabitat(HabitatEnvironment environment) => HasGround(HuntingShop.GroundFor(environment));
        public bool HasItem(Tool tool, int variant) => Count(tool,variant) > 0;
        public int Count(Tool tool, int variant) => Count(HuntingShop.Item(tool,variant));

        // Level unlocks a purchase only. Prior purchases remain usable after balance changes.
        public bool Unlocked(HuntingOffer offer, int zooLevel) => offer != null &&
            ((!offer.Consumable && Count(offer) > 0) ||
             (zooLevel >= offer.RequiredLevel && (!offer.Ground || offer.Variant <= latestGround + 2)));

        internal static HuntingInventory Starter() => new HuntingInventory();

        public int Count(HuntingOffer item)
        {
            if (item == null) return 0;
            if (item.Ground) return HasGround(item.Variant) ? 1 : 0;
            if (item.Tool == Tool.Rope && item.Variant == (int)NdsRopeGrade.DigiAlpha) return 1;
            foreach (var entry in stock)
                if (entry.key == item.Key) return entry.count;
            return 0;
        }

        internal void Set(HuntingOffer item, int value)
        {
            if (item.Ground) { latestGround = value; return; }
            var entry = stock.Find(e => e.key == item.Key);
            if (value == 0) stock.Remove(entry);
            else if (entry != null) entry.count = value;
            else stock.Add(new Entry { key = item.Key, count = value });
        }

        internal bool Valid()
        {
            if (stock == null || HuntingShop.Ground(latestGround) == null ||
                captureUpgrades < 0 || captureUpgrades > ZooState.MaxCaptureLimit - ZooState.BaseCaptureLimit) return false;
            var seen = new HashSet<string>();
            foreach (var entry in stock)
            {
                var item = HuntingShop.Find(entry?.key);
                if (item == null || item.Ground || item.Price == 0 || entry.count <= 0 ||
                    (!item.Consumable && entry.count != 1) || !seen.Add(entry.key)) return false;
            }
            return true;
        }

        public bool TrySpend(Tool tool, int variant)
        {
            var item = HuntingShop.Item(tool,variant);
            int before = Count(item);
            if (before == 0 || !item.Consumable || persist == null) return false;
            Set(item,before-1);
            if (persist()) return true;
            Set(item,before);
            return false;
        }
    }

    public sealed partial class ZooStore
    {
        public bool PurchaseHunting(string key, int quantity = 1)
        {
            var item = HuntingShop.Find(key);
            var bag = Data.hunting;
            if (!bag.Unlocked(item,Data.zooLevel) || item.Price <= 0 || quantity < 1 || quantity > item.MaxPurchase) return false;
            int before = item.Ground ? bag.LatestGround : bag.Count(item);
            if (!item.Consumable && bag.Count(item) > 0) return false;
            if (before > int.MaxValue - quantity) return false;
            int after = item.Ground ? item.Variant : before + quantity;
            return Trade(-quantity*item.Price, () => bag.Set(item,after), () => bag.Set(item,before));
        }
    }

    public static partial class HuntingShop
    {
        public static HuntingInventory ReadOwned() => ReadOwned(ZooTravel.ParkPath);

        // The zoo scene saves just before travel and unloads. While away, only the
        // stock changes. Refuse to overwrite a replaced, unreadable or stale park.
        public static HuntingInventory ReadOwned(string path) => ReadOwned(path, out _);

        internal static HuntingInventory ReadOwned(string path, out bool firstHunt)
        {
            firstHunt = false;
            try
            {
                if (!File.Exists(path)) return new HuntingInventory();
                string snapshot = File.ReadAllText(path);
                var park = JsonUtility.FromJson<ZooState>(snapshot);
                if (park == null || !park.starterGranted || park.version != ZooState.CurrentVersion ||
                    park.hunting == null || !park.hunting.Valid()) return new HuntingInventory();

                firstHunt = park.FirstHunt;
                park.hunting.departureLevel = park.zooLevel;
                park.hunting.persist = () =>
                {
                    try
                    {
                        if (File.ReadAllText(path) != snapshot) return false;
                        var next = JsonUtility.ToJson(park);
                        ZooStore.Publish(path,next,false);
                        snapshot = next;
                        return true;
                    }
                    catch (Exception e) when (StorageError(e))
                    {
                        Debug.LogWarning("Could not save hunting inventory. " + e.Message);
                        return false;
                    }
                };
                return park.hunting;
            }
            catch (Exception e) when (StorageError(e))
            {
                Debug.LogWarning("Could not load hunting inventory. " + e.Message);
                return new HuntingInventory();
            }
        }

        static bool StorageError(Exception e) => e is IOException || e is UnauthorizedAccessException ||
            e is NotSupportedException || e is ArgumentException;
    }
}
