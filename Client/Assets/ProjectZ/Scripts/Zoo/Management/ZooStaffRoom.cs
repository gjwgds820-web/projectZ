using System;
using System.Linq;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit
{
    // Slot values are persisted as bit positions. New furniture is appended.
    public enum StaffFurniture { Bed, Desk, Sofa, Plants }

    public sealed partial class ZooState
    {
        public int staffFurnishings;
        public int staffPlaced;
        // One-based so older saves can be distinguished from a merge before edit zero.
        public int retiredRoomBoundary;

        public static int FurnitureCost(StaffFurniture item) => item switch
        {
            StaffFurniture.Bed => 25,
            StaffFurniture.Desk => 40,
            StaffFurniture.Sofa => 15,
            StaffFurniture.Plants => 20,
            _ => -1
        };

        public bool OwnsFurniture(StaffFurniture item) => FurnitureCost(item) > 0 && (staffFurnishings & (1 << (int)item)) != 0;
        public bool Furnished(StaffFurniture item) => FurnitureCost(item) > 0 && (staffPlaced & (1 << (int)item)) != 0;
        public static int RestBonus(StaffFurniture item) => item == StaffFurniture.Bed ? 5 : item == StaffFurniture.Sofa ? 3 : 0;
        public static int CareBonus(StaffFurniture item) => item == StaffFurniture.Desk ? 2 : item == StaffFurniture.Plants ? 1 : 0;
        public int RestMinutesSaved => (Furnished(StaffFurniture.Bed) ? RestBonus(StaffFurniture.Bed) : 0) +
                                       (Furnished(StaffFurniture.Sofa) ? RestBonus(StaffFurniture.Sofa) : 0);
        public int CareMinutesSaved => (Furnished(StaffFurniture.Desk) ? CareBonus(StaffFurniture.Desk) : 0) +
                                       (Furnished(StaffFurniture.Plants) ? CareBonus(StaffFurniture.Plants) : 0);
        public long RestSeconds => ZooKeeper.Shift - RestMinutesSaved * 60L;

        internal bool ValidStaffRoom()
        {
            if ((staffFurnishings & ~15) != 0 || (staffPlaced & ~staffFurnishings) != 0 ||
                staffFurnishings != 0 && !IsInstalled(MapFacilityKind.StaffOffice)) return false;
            if (retiredRoomBoundary == 0) return true;
            if (retiredRoomBoundary < 1 || retiredRoomBoundary - 1 > edits.Count ||
                !installed.Contains(MapFacilityKind.RestRoom) || !installed.Contains(MapFacilityKind.StaffOffice)) return false;
            for (int i = 0; i < edits.Count; ++i)
            {
                if (i < retiredRoomBoundary - 1 && edits[i].roadCount > retiredRoomBoundary - 1 - i) return false;
                if (i >= retiredRoomBoundary - 1 && edits[i].objectId == ZooStore.BuildingId(MapFacilityKind.RestRoom)) return false;
            }
            return true;
        }

        internal void MergeStaffBuildings()
        {
            const MapFacilityKind office = MapFacilityKind.StaffOffice, room = MapFacilityKind.RestRoom;
            bool bothBuilt = installed.Contains(office) && installed.Contains(room);
            // Existing placement records stay intact. Replay the old layout up to
            // this boundary, then retire only the duplicate building and its footprint.
            long refund = 0;
            if (bothBuilt && retiredRoomBoundary == 0)
            {
                retiredRoomBoundary = edits.Count + 1;
                if (edits.Any(e => e.install && e.objectId == ZooStore.BuildingId(room))) refund += ZooStore.BuildingPrice(room);
            }
            if (orders.Remove(room))
            {
                if (orders.Contains(office) || IsInstalled(office)) refund += ZooStore.BuildingPrice(room);
                else orders.Add(office);
            }
            if (installed.Contains(room) && orders.Remove(office)) refund += ZooStore.BuildingPrice(office);
            goldUnits += Math.Min(long.MaxValue - goldUnits, refund * 36000L);
        }
    }

    public sealed partial class ZooStore
    {
        // One purchase includes installation. Putting an owned item away and
        // returning it to its slot never charges the player again.
        public bool SetFurniture(StaffFurniture item, bool placed)
        {
            int price = ZooState.FurnitureCost(item);
            if (price < 1 || Data.NeedsLand || !Data.IsInstalled(MapFacilityKind.StaffOffice) ||
                Data.Furnished(item) == placed) return false;
            if (Data.OwnsFurniture(item)) price = 0;
            if (Data.Gold < price || !AutoCare(out _)) return false;
            int owned = Data.staffFurnishings, active = Data.staffPlaced, bit = 1 << (int)item;
            long now = Now, oldRest = Data.RestSeconds;
            long[] anchors = Data.keepers.Select(k => k.cycleStart).ToArray();
            return Trade(-price, () =>
            {
                Data.staffFurnishings |= bit;
                Data.staffPlaced = placed ? active | bit : active & ~bit;
                if (oldRest == Data.RestSeconds) return;
                // Preserve this shift's elapsed time. Changing a bed today must
                // not rewrite months of previous work/rest cycles.
                foreach (var k in Data.keepers)
                {
                    long start = k.CycleAt(now, oldRest);
                    k.cycleStart = now - start >= ZooKeeper.Shift + Data.RestSeconds ? now : start;
                }
            }, () =>
            {
                Data.staffFurnishings = owned;
                Data.staffPlaced = active;
                for (int i = 0; i < anchors.Length; ++i) Data.keepers[i].cycleStart = anchors[i];
            });
        }
    }
}
