using System;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class StaffBedroom
    {
        public OfficePose[] furniture;
    }

    public sealed partial class ZooState
    {
        public const int MaxOfficeExpansion = 2;
        public int officeExpansion;
        public int OfficeLevel => 1 + officeExpansion;
        public static int BedroomsAt(int expansion) => 2 * (expansion + 1);
        public int Bedrooms => BedroomsAt(officeExpansion);
        public StaffBedroom[] officeBedrooms;
        public static int OfficeExpansionCost(int stage) => stage switch { 1 => 300, 2 => 600, _ => -1 };

        // Room numbers follow the stable hiring slots. A replacement takes over the
        // same room, and furniture is retained even when a room has no occupant.
        public ZooKeeper RoomOwner(int number) =>
            number >= 1 && number <= Bedrooms && number <= keepers.Count ? keepers[number - 1] : null;

        static readonly OfficePose[][] defaults = Enumerable.Range(1, BedroomsAt(MaxOfficeExpansion))
            .Select(OfficeFloor.InitialBedroom).ToArray();

        internal OfficePose[] Bedroom(int number) =>
            officeBedrooms != null && number <= officeBedrooms.Length && officeBedrooms[number - 1] != null
                ? officeBedrooms[number - 1].furniture : defaults[number - 1];

        public OfficePose[] RoomLayout(int number) =>
            number == 0 ? OfficeLayout() : (OfficePose[])Bedroom(number).Clone();

        public bool CanUseFurniture(int index, int number) =>
            (uint)index < (number == 0 ? CommonFurnitureCount : FurnitureCount) && CanUseFurniture(FurnitureAt(index), number);

        public bool CanUseFurniture(StaffFurniture piece, int number)
        {
            if (number < 0 || number > Bedrooms) return false;
            if (number > 0) return piece is StaffFurniture.Bed or StaffFurniture.Desk || OwnsFurniture(piece);
            return piece switch
            {
                StaffFurniture.Workstation => keepers?.Count > 0,
                StaffFurniture.MeetingTable or StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2 => true,
                _ => OwnsFurniture(piece)
            };
        }

        internal void MigrateBedrooms()
        {
            if (officeBedrooms == null || officeBedrooms.Length > Bedrooms) return;
            for (int i = 0; i < officeBedrooms.Length; ++i)
            {
                var old = officeBedrooms[i]?.furniture;
                if (old == null || old.Length != PurchasedFurnitureCount && old.Length != LegacyFurnitureCount) continue;
                var moved = new OfficePose[FurnitureCount];
                Array.Copy(old, moved, PurchasedFurnitureCount);
                // The old front row started one bay to the right, after the fixed computer area.
                if (old.Length == PurchasedFurnitureCount && i % 2 == 1)
                    for (int j = 0; j < old.Length; ++j)
                        if (moved[j].placed)
                            moved[j].x = Mathf.Round((moved[j].x - OfficeFloor.Bay) * 10f) / 10f;
                officeBedrooms[i].furniture = moved;
            }
        }

        bool ValidBedrooms()
        {
            if ((uint)officeExpansion > MaxOfficeExpansion || officeBedrooms?.Length > Bedrooms) return false;
            if (officeExpansion == 0 && !(officeBedrooms?.Length > 0)) return true;
            if (!IsInstalled(MapFacilityKind.StaffOffice)) return false;
            if (officeBedrooms == null) return true;
            for (int i = 0; i < officeBedrooms.Length; i++)
            {
                // JsonUtility materializes null serializable class entries on reload.
                var poses = officeBedrooms[i]?.furniture;
                if (!CheckOfficeLayout(poses, out _, i + 1)) return false;
            }
            return true;
        }
    }

    public sealed partial class ZooStore
    {
        public bool ExpandOffice(int stage)
        {
            int price = ZooState.OfficeExpansionCost(stage);
            if (stage != Data.officeExpansion + 1 || price < 1 || Data.Gold < price || Data.NeedsLand ||
                !Data.IsInstalled(MapFacilityKind.StaffOffice)) return false;
            int before = Data.officeExpansion;
            return Trade(-price, () => Data.officeExpansion = stage, () => Data.officeExpansion = before);
        }

        public bool SaveRoomLayout(int room, OfficePose[] layout)
        {
            if (room == 0) return SaveOfficeLayout(layout);
            if (room < 1 || room > Data.Bedrooms || Data.NeedsLand || !Data.IsInstalled(MapFacilityKind.StaffOffice)
                || !Data.CheckOfficeLayout(layout, out _, room)) return false;
            if (Data.Bedroom(room).SequenceEqual(layout)) return true;
            var before = Data.officeBedrooms;
            var updated = new StaffBedroom[Data.Bedrooms];
            for (int i = 0; i < updated.Length; i++)
                updated[i] = new StaffBedroom { furniture = i+1 == room ? (OfficePose[])layout.Clone() : Data.RoomLayout(i+1) };
            return Trade(0, () => Data.officeBedrooms = updated, () => Data.officeBedrooms = before);
        }
    }
}
