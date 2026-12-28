using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Serialized values are stable. The original timed habitat upgrade keeps its save fields.
    public enum ZooWorkKind { None, Habitat, Office, Shelter, Kiosk, PortUpgrade, KioskUpgrade,
        OfficeExpansion, Incubator, IncubatorUpgrade }

    [Serializable]
    public struct ZooWork
    {
        public ZooWorkKind kind;
        public string target;
        public Vector2Int cell;
        public int slot;
        public long start, finish;
        public bool tutorial;
        public bool Active => kind != ZooWorkKind.None;
        public bool Kiosk => kind == ZooWorkKind.Kiosk || kind == ZooWorkKind.KioskUpgrade;
        public bool AffectsTrading => Kiosk || kind == ZooWorkKind.PortUpgrade;
        public bool Machine => kind == ZooWorkKind.Incubator || kind == ZooWorkKind.IncubatorUpgrade;
        public bool AtMachine(int index) => Machine && slot == index;
        public bool AtKiosk(ZooKiosk shop) => Kiosk && shop != null && cell == shop.cell;
        public bool Blocks(MapFacilityKind facility) => kind == ZooWorkKind.Office && facility == MapFacilityKind.StaffOffice ||
            kind == ZooWorkKind.Shelter && facility == MapFacilityKind.Shelter;
        public static int Minutes(ZooWorkKind kind) => kind switch
        {
            ZooWorkKind.Habitat or ZooWorkKind.Shelter or ZooWorkKind.Incubator or ZooWorkKind.Kiosk => 1,
            ZooWorkKind.Office or ZooWorkKind.PortUpgrade or ZooWorkKind.OfficeExpansion => 2,
            ZooWorkKind.KioskUpgrade or ZooWorkKind.IncubatorUpgrade => 1,
            _ => 0
        };
        public static int Duration(ZooWorkKind kind) => Minutes(kind) * ZooVisits.SecondsPerMinute;
    }

    public sealed partial class ZooState
    {
        public ZooWork work;
        public bool HasWork => work.Active || HasRenovation;
        public long WorkRemaining(long now) => work.Active ?
            Math.Max(0,work.finish-Math.Max(work.start,Math.Max(settledAt,now))) : RenovationRemaining(now);
        public int RushPrice(long now) => work.tutorial ? 0 :
            (int)((WorkRemaining(now) + ZooVisits.SecondsPerMinute - 1) / ZooVisits.SecondsPerMinute);
        public bool Constructing(string id) => work.kind == ZooWorkKind.Habitat && id == work.target;
        public const int InitialSites = 4;
        public int HabitatCapacity => InitialSites + expansions.Count;
    }

    public sealed partial class ZooStore
    {
        public int PlacedHabitats => habitats.Values.Count(Data.IsOpen);
        public bool HabitatRoom => PlacedHabitats < Data.HabitatCapacity;

        ZooWork Order(ZooWorkKind kind, string target = "", Vector2Int cell = default, int slot = 0)
        {
            long start = Now;
            return new ZooWork { kind = kind, target = target, cell = cell, slot = slot, start = start,
                finish = checked(start + ZooWork.Duration(kind)),
                tutorial = (kind == ZooWorkKind.Habitat && Data.FirstHunt) ||
                    (kind == ZooWorkKind.Shelter && Data.shelterGuideSeen && !Data.shelterIntroSeen) };
        }

        bool Book(int price, ZooWork order, Action reserve = null, Action cancel = null)
        {
            if (Data.HasWork || price < 0 || !order.Active) return false;
            return Trade(-price, () => { Data.work = order; reserve?.Invoke(); },
                () => { cancel?.Invoke(); Data.work = default; });
        }

        bool ValidWork(ZooState park)
        {
            var job = park.work;
            if (park.visits.kiosks.Any(k => k.constructing != (job.kind == ZooWorkKind.Kiosk && job.cell == k.cell)) ||
                park.storedKiosks.Any(k => k.constructing)) return false;
            if (!job.Active) return true;
            if (park.HasRenovation || job.start <= 0 || job.finish <= job.start || job.finish - job.start > ZooVisits.SecondsPerDay ||
                job.tutorial && !(job.kind == ZooWorkKind.Habitat && park.FirstHunt ||
                    job.kind == ZooWorkKind.Shelter && park.shelterGuideSeen && !park.shelterIntroSeen)) return false;
            if (job.Machine && ((uint)job.slot >= ZooIncubator.MaxCount || park.IncubatorAt(job.slot) == null ||
                park.IncubatorAt(job.slot).Occupied)) return false;
            return job.kind switch
            {
                ZooWorkKind.Habitat => !string.IsNullOrEmpty(job.target) && habitats.TryGetValue(job.target,out var h) &&
                    park.IsOpen(h) && !park.animals.Exists(a => a.habitatId == job.target),
                ZooWorkKind.Office => park.installed.Contains(MapFacilityKind.StaffOffice),
                ZooWorkKind.Shelter => park.installed.Contains(MapFacilityKind.Shelter),
                ZooWorkKind.Kiosk => park.visits.kiosks.Exists(k => k.cell == job.cell),
                ZooWorkKind.KioskUpgrade => park.visits.kiosks.Exists(k => k.cell == job.cell && ZooKiosk.UpgradeCost(k.level)>0),
                ZooWorkKind.PortUpgrade => ZooVisits.UpgradeCost(park.visits.port)>0,
                ZooWorkKind.OfficeExpansion => park.IsInstalled(MapFacilityKind.StaffOffice) &&
                    park.officeExpansion < ZooState.MaxOfficeExpansion,
                ZooWorkKind.Incubator => true,
                ZooWorkKind.IncubatorUpgrade => park.IncubatorAt(job.slot).UpgradeCost > 0,
                _ => false
            };
        }

        // The site is reserved on booking. A single successful write opens it or
        // advances the level, pays for acceleration and releases the shared crew.
        public bool FinishWork(bool rush = false)
        {
            var job = Data.work;
            if (!job.Active && !Data.HasRenovation) return false;
            long now = Now;
            int price = Data.RushPrice(now);
            if (!rush && Data.WorkRemaining(now)>0 || price > Data.diamonds) return false;
            if (!job.Active)
            {
                long expiry = Data.renovationUntil;
                Data.diamonds -= price;
                Data.renovationUntil = Math.Min(expiry, now);
                if (CompleteRenovation(out var finished) && finished != null) return true;
                Data.renovationUntil = expiry;
                Data.diamonds += price;
                return false;
            }
            var kiosk = job.Kiosk ? Data.visits.kiosks.Find(k=>k.cell==job.cell) : null;
            var unit = job.Machine ? Data.IncubatorAt(job.slot) : null;
            if (job.Kiosk && kiosk==null || job.Machine && unit==null) return false;
            return Trade(0,()=>ApplyCompletion(job,1,price),()=>ApplyCompletion(job,-1,price));
        }

        // Used inside either the live purchase or the catch-up transaction.
        // A failed write must put both the order and its previous level back.
        void ApplyCompletion(ZooWork job, int direction, int price = 0)
        {
            var kiosk = job.Kiosk ? Data.visits.kiosks.Find(k=>k.cell==job.cell) : null;
            Data.diamonds -= direction * price;
            Data.work = direction == 1 ? default : job;
            switch(job.kind)
            {
                case ZooWorkKind.Kiosk: kiosk.constructing = direction < 0; break;
                case ZooWorkKind.KioskUpgrade: kiosk.level += direction; break;
                case ZooWorkKind.PortUpgrade: Data.visits.port += direction; break;
                case ZooWorkKind.OfficeExpansion: Data.officeExpansion += direction; break;
                case ZooWorkKind.IncubatorUpgrade: Data.IncubatorAt(job.slot).level += direction; break;
            }
        }
    }
}
