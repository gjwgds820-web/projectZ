using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // The first four IDs also index the purchased furniture mask. The remaining
    // common-room slots are the table, two chairs and a desk per hiring slot.
    public enum StaffFurniture { Bed, Desk, Sofa, Plants, MeetingTable, LoungeChair, LoungeChair2, Workstation }

    public sealed partial class ZooState
    {
        public int staffFurnishings;
        public int staffPlaced;
        internal const int PurchasedFurnitureCount = 4;
        public const int FurnitureCount = (int)StaffFurniture.Workstation;
        internal const int LegacyFurnitureCount = 10;
        public static int WorkstationIndex(int keeperIndex) => FurnitureCount + keeperIndex;
        public static StaffFurniture FurnitureAt(int index) =>
            index < FurnitureCount ? (StaffFurniture)index : StaffFurniture.Workstation;

        // A previous ten-slot save is ambiguous with the new layout for three employees.
        public bool officeStaffLayout;
        public OfficePose[] officePoses;
        public int[] officeSlots;

        int CommonFurnitureCount => WorkstationIndex(keepers?.Count ?? 0);
        bool OldLevelLayout => !officeStaffLayout && officePoses?.Length == LegacyFurnitureCount;

        public OfficePose[] OfficeLayout()
        {
            if (officeStaffLayout && officePoses?.Length == CommonFurnitureCount)
                return (OfficePose[])officePoses.Clone();

            var layout = new OfficePose[CommonFurnitureCount];
            int preserved = 0;
            if (OldLevelLayout)
            {
                // Old slots 4..6 were the level desks, and 7..9 were the table and chairs.
                Array.Copy(officePoses, layout, PurchasedFurnitureCount);
                Array.Copy(officePoses, 7, layout, (int)StaffFurniture.MeetingTable, 3);
                preserved = Math.Min(Mathf.Clamp(OfficeLevel, 0, MaxOfficeExpansion + 1), layout.Length - FurnitureCount);
                Array.Copy(officePoses, 4, layout, FurnitureCount, preserved);
            }
            else
            {
                if (officePoses?.Length == PurchasedFurnitureCount) officePoses.CopyTo(layout, 0);
                else
                {
                    for (int i = 0; i < PurchasedFurnitureCount; i++)
                    {
                        var item = (StaffFurniture)i;
                        if (!Furnished(item)) continue;
                        int slot = officeSlots?.Length == PurchasedFurnitureCount ? officeSlots[i] : i;
                        var point = new Vector3(-.6f + 3f * (slot % 3), 0, slot < 3 ? 1.4f : -2.5f);
                        layout[i] = OfficeFloor.At(item, point, 0);
                    }
                }
                // Legacy saves with staff retained their previously supplied lounge furniture.
                if ((uint)officeExpansion <= MaxOfficeExpansion && keepers?.Count > 0 && !officeStaffLayout)
                    OfficeFloor.AddStandardFurniture(layout, officeExpansion);
            }
            if ((uint)officeExpansion <= MaxOfficeExpansion)
                for (int i = preserved; i < layout.Length - FurnitureCount; ++i)
                    OfficeFloor.AddWorkstation(layout, i, officeExpansion);
            return layout;
        }

        internal OfficePose[] WithNewWorkstation()
        {
            var next = OfficeLayout();
            Array.Resize(ref next, next.Length + 1);
            // The new computer belongs to this keeper but starts in storage.
            return next;
        }

        void MigrateOfficeLayout()
        {
            if (officePoses?.Length == PurchasedFurnitureCount || OldLevelLayout)
            {
                officePoses = OfficeLayout();
                officeStaffLayout = true;
            }
            MigrateBedrooms();
        }

        internal bool CheckOfficeLayout(OfficePose[] layout, out int active, int number = 0)
        {
            active = 0;
            if (layout == null || layout.Length != (number == 0 ? CommonFurnitureCount : FurnitureCount)) return false;
            for (int i = 0; i < layout.Length; i++)
            {
                if (layout[i].Equals(default)) continue;
                if (!CanUseFurniture(i, number) || !OfficeFloor.CanPlace(i, layout[i], layout, number, officeExpansion)) return false;
                if (i < PurchasedFurnitureCount) active |= 1 << i;
            }
            return true;
        }

        public int EmployeeSatisfaction(ZooKeeper employee, long now)
        {
            if (employee == null || !keepers.Contains(employee)) return 0;
            int score = 60;
            for (int i = 0; i < PurchasedFurnitureCount; i++)
                if (Furnished((StaffFurniture)i)) score += 10;
            return score - (employee.Stress(now, RestSeconds) * 3 + 5) / 10;
        }

        public int StaffSatisfaction(long now)
        {
            if (keepers.Count == 0) return 0;
            int stress = 0, comfort = 60;
            for (int i = 0; i < PurchasedFurnitureCount; ++i)
                if (Furnished((StaffFurniture)i)) comfort += 10;
            long rest = RestSeconds;
            foreach (var keeper in keepers) stress += keeper.Stress(now, rest);
            return comfort - (stress * 3 + keepers.Count * 5) / (keepers.Count * 10);
        }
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
        public long RestSeconds => ZooKeeper.Shift - RestMinutesSaved * ZooVisits.SecondsPerMinute;

        internal bool ValidStaffRoom()
        {
            if ((staffFurnishings & ~15) != 0 || (staffPlaced & ~staffFurnishings) != 0 ||
                staffFurnishings != 0 && !IsInstalled(MapFacilityKind.StaffOffice)) return false;
            MigrateOfficeLayout();
            if (officeSlots is { Length: > 0 })
            {
                if (officePoses is { Length: > 0 } || officeSlots.Length != PurchasedFurnitureCount) return false;
                for (int i = 0; i < officeSlots.Length; i++)
                    if (Furnished((StaffFurniture)i) ? (uint)officeSlots[i] >= 6 : officeSlots[i] != -1) return false;
            }
            if (officePoses is { Length: > 0 } || officeSlots is { Length: > 0 })
            {
                var layout = officePoses is { Length: > 0 } ? officePoses : OfficeLayout();
                if (!CheckOfficeLayout(layout, out int mask) || mask != staffPlaced) return false;
            }
            if (!ValidBedrooms()) return false;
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
            MigrateOfficeLayout();
            if (officePoses is not { Length: > 0 } && (staffPlaced != 0 || officeSlots is { Length: > 0 }))
            {
                officePoses = OfficeLayout();
                officeStaffLayout = true;
                officeSlots = null;
            }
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
        public bool PurchaseFurniture(StaffFurniture item)
        {
            int price = ZooState.FurnitureCost(item);
            if (price < 1 || Data.NeedsLand || !Data.IsInstalled(MapFacilityKind.StaffOffice) ||
                Data.OwnsFurniture(item) || Data.Gold < price) return false;
            int previous = Data.staffFurnishings;
            return Trade(-price, () => Data.staffFurnishings |= 1 << (int)item,
                () => Data.staffFurnishings = previous);
        }

        public bool SaveOfficeLayout(OfficePose[] layout)
        {
            if (Data.NeedsLand || !Data.IsInstalled(MapFacilityKind.StaffOffice) ||
                !Data.CheckOfficeLayout(layout, out int active)) return false;
            if (Data.OfficeLayout().SequenceEqual(layout)) return true;
            // Settle the time before this edit once, with the previously saved bonuses.
            if (!AutoCare(out _)) return false;
            var next = (OfficePose[])layout.Clone();
            var previous = Data.officePoses;
            bool previousSchema = Data.officeStaffLayout;
            var legacy = Data.officeSlots;
            int oldActive = Data.staffPlaced;
            long now = Now, oldRest = Data.RestSeconds;
            long[] anchors = Data.keepers.Select(k => k.cycleStart).ToArray();
            return ChangeStaffSchedule(now, () =>
            {
                Data.officePoses = next;
                Data.officeStaffLayout = true;
                Data.officeSlots = null;
                Data.staffPlaced = active;
                if (oldRest == Data.RestSeconds) return;
                foreach (var k in Data.keepers)
                {
                    if (k.OnLeave(now)) continue;
                    long start = k.CycleAt(now, oldRest);
                    k.cycleStart = now - start >= ZooKeeper.Shift + Data.RestSeconds ? now : start;
                }
            }, () =>
            {
                Data.officePoses = previous;
                Data.officeStaffLayout = previousSchema;
                Data.officeSlots = legacy;
                Data.staffPlaced = oldActive;
                for (int i = 0; i < anchors.Length; ++i) Data.keepers[i].cycleStart = anchors[i];
            });
        }
    }
}
