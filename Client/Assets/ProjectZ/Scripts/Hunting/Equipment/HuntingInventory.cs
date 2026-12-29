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
        [NonSerialized] internal ZooVisits parkClock;
        [NonSerialized] Action<double> simulatePark;
        [NonSerialized] double unsavedSeconds, queuedSeconds;
        [SerializeField] long calendarOffsetDays;
        [SerializeField] bool firstBaitGranted;
        [SerializeField] List<HuntingSign> signs = new();
        [NonSerialized] bool signsChanged;
        [NonSerialized] internal string requestedModel;
        internal double Forecast(ZooVisits clock) => clock.TotalMinutes + calendarOffsetDays * (double)ZooVisits.MinutesPerDay;
        internal HuntingSign LatestSign(int ground, TrailKind kind) =>
            signs?.Find(s => s != null && s.ground == ground && s.kind == kind);

        // One sighting per ground and sign type. Share the trip's normal write
        // boundaries instead of flushing the player's whole park on a marker tap.
        internal void InspectSign(int ground, TrailKind kind, string model, double minutes)
        {
            var sign = LatestSign(ground, kind);
            if (sign == null)
            {
                sign = new HuntingSign { ground = ground, kind = kind };
                (signs ??= new()).Add(sign);
            }
            sign.model = model;
            sign.minutes = (long)Math.Floor(minutes);
            signsChanged = true;
        }
        // Stored with the park wallet and stock, never imported as a completed hunt.
        [SerializeField] HuntingTrip activeHunt;
        internal HuntingTrip Trip => string.IsNullOrEmpty(activeHunt?.id) ? null : activeHunt;

        internal bool SaveTrip(HuntingTrip value)
        {
            var prior = activeHunt;
            activeHunt = value;
            if (Persist()) return true;
            activeHunt = prior;
            return false;
        }

        internal bool CloseArchivedTrip(ZooStore store)
        {
            var prior = activeHunt;
            activeHunt = null;
            if (store.Save()) return true;
            activeHunt = prior;
            return false;
        }

        // The opening hunt can be interrupted by closing the app after placing food.
        // Keep the saved remainder on retry. Only refill a missing mandatory portion.
        internal bool PrepareFirstBait()
        {
            var item = HuntingShop.Item(Tool.Bait, (int)HuntingFieldItemKind.Meat);
            int before = Count(item);
            if (firstBaitGranted && before > 0) return true;
            bool previous = firstBaitGranted;
            firstBaitGranted = true;
            Set(item, previous ? 1 : Math.Max(before, 5));
            if (Persist()) return true;
            Set(item, before);
            firstBaitGranted = previous;
            return false;
        }

        // Before the clocks were linked a hunt could skip to a random future day.
        // Preserve that seasonal progress without changing the park's time of day.
        internal double DepartureMinutes(double? priorHunt)
        {
            double minutes = parkClock.TotalMinutes + calendarOffsetDays * (double)ZooVisits.MinutesPerDay;
            if (priorHunt is double previous && previous > minutes)
            {
                if (previous - minutes < .00001) return previous;
                long days = (long)Math.Ceiling((previous - minutes) / ZooVisits.MinutesPerDay);
                calendarOffsetDays += days;
                minutes += days * (double)ZooVisits.MinutesPerDay;
            }
            return minutes;
        }

        // A live hunt uses the zoo's actual inventory and writer. Ticket, stall and
        // ammunition transactions therefore always include each other's latest changes.
        internal void AttachPark(ZooMapView park)
        {
            var store = park.OperatingStore;
            departureLevel = store.Data.zooLevel;
            parkClock = store.Data.visits;
            simulatePark = park.RunDuringHunt;
            persist = store.Save;
            unsavedSeconds = queuedSeconds = 0;
        }

        internal void DetachPark()
        {
            simulatePark = null;
            persist = null;
            parkClock = null;
            unsavedSeconds = queuedSeconds = 0;
        }

        internal void AdvanceParkClock(double seconds)
        {
            if (parkClock == null || seconds <= 0) return;
            if (simulatePark != null)
            {
                // Hidden guests don't need a simulation update on every rendered frame.
                queuedSeconds += seconds;
                if (queuedSeconds >= ZooVisitors.HuntStepSeconds)
                    RunPark(queuedSeconds - queuedSeconds % ZooVisitors.HuntStepSeconds);
            }
            else parkClock.AdvanceOnHunt(seconds);
            unsavedSeconds += seconds;
        }

        void RunPark(double seconds)
        {
            simulatePark(seconds);
            queuedSeconds -= seconds;
        }

        // A capture or equipment payment already flushed the field and park together.
        internal bool ClockSaveDue => unsavedSeconds >= 20;
        internal bool SaveParkClock() => (unsavedSeconds <= 0 && !signsChanged) || Persist();

        bool Persist()
        {
            // Include the fractional step on an early return, checkpoint or gear purchase.
            if (queuedSeconds > 0) RunPark(queuedSeconds);
            if (persist == null || !persist()) return false;
            signsChanged = false;
            unsavedSeconds = 0;
            return true;
        }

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
            if (stock == null || HuntingShop.Ground(latestGround) == null || calendarOffsetDays < 0 ||
                (Trip != null && !Trip.Valid(this)) ||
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
            if (Persist()) return true;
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

        // Consumables and the park clock share one checked snapshot while ZooMain is unloaded.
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
                    park.hunting == null || !park.hunting.Valid() || park.visits == null || !park.visits.Valid())
                    return new HuntingInventory();

                firstHunt = park.FirstHunt;
                park.hunting.departureLevel = park.zooLevel;
                park.hunting.parkClock = park.visits;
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
