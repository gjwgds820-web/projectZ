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
        public const int MaxOfficeExpansion = 4;
        public int officeExpansion;
        public int OfficeLevel => 1 + officeExpansion;
        public static int BedroomsAt(int expansion) => 2 * (expansion + 1);
        public int Bedrooms => BedroomsAt(officeExpansion);
        public StaffBedroom[] officeBedrooms;
        public bool bedroomSetupDone;
        public static int OfficeExpansionCost(int stage) => stage switch { 1 => 300, 2 => 600, 3 => 900, 4 => 1200, _ => -1 };

        // Old employees used their roster index. Freeze that mapping before a
        // dismissal, so a colleague never takes over another person's bedroom.
        public int EmployeeRoom(ZooKeeper employee)
        {
            if (employee == null || !keepers.Contains(employee)) return 0;
            if (employee.bedroom > 0) return employee.bedroom <= Bedrooms ? employee.bedroom : 0;

            // Old saves could have more staff than bedrooms. Assign old records
            // to remaining rooms in order, without displacing explicit owners.
            int remaining = 0, taken = 0;
            bool found = false;
            foreach (var colleague in keepers)
            {
                if (colleague == null) continue;
                if (colleague.bedroom > 0) taken |= 1 << colleague.bedroom;
                else if (colleague == employee) found = true;
                else if (!found) remaining++;
            }
            for (int number = 1; number <= Bedrooms; number++)
                if ((taken & (1 << number)) == 0 && remaining-- == 0) return number;
            return 0;
        }

        public ZooKeeper RoomOwner(int number)
        {
            if (number < 1 || number > Bedrooms) return null;
            foreach (var keeper in keepers)
                if (EmployeeRoom(keeper) == number) return keeper;
            return null;
        }

        static readonly OfficePose[] emptyBedroom = new OfficePose[FurnitureCount];

        internal OfficePose[] Bedroom(int number) =>
            officeBedrooms != null && number <= officeBedrooms.Length && officeBedrooms[number - 1] != null
                ? officeBedrooms[number - 1].furniture : emptyBedroom;

        public static bool ReadyForKeeper(OfficePose[] furniture) => furniture?.Length == FurnitureCount &&
            furniture[(int)StaffFurniture.Bed].placed && furniture[(int)StaffFurniture.Desk].placed &&
            furniture[(int)StaffFurniture.LoungeChair].placed;

        public bool BedroomReady(int number) => number >= 1 && number <= Bedrooms && ReadyForKeeper(Bedroom(number));

        public int RecruitingRoom(string id)
        {
            var current = KeeperFor(id);
            if (current != null)
            {
                int assigned = EmployeeRoom(current);
                return assigned > 0 ? assigned : Bedrooms + 1;
            }
            int first = Bedrooms + 1;
            for (int i = 1; i <= Bedrooms; ++i)
            {
                if (RoomOwner(i) != null) continue;
                if (BedroomReady(i)) return i;
                first = Math.Min(first, i);
            }
            return first;
        }

        public OfficePose[] RoomLayout(int number) =>
            number == 0 ? OfficeLayout() : (OfficePose[])Bedroom(number).Clone();

        public bool CanUseFurniture(int index, int number) =>
            (uint)index < (number == 0 ? CommonFurnitureCount : FurnitureCount) && CanUseFurniture(FurnitureAt(index), number);

        public bool CanUseFurniture(StaffFurniture piece, int number)
        {
            if (number < 0 || number > Bedrooms) return false;
            if (number > 0) return piece is StaffFurniture.Bed or StaffFurniture.Desk or StaffFurniture.LoungeChair || OwnsFurniture(piece);
            return piece switch
            {
                StaffFurniture.Workstation => keepers?.Count > 0,
                StaffFurniture.MeetingTable or StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2 => true,
                _ => OwnsFurniture(piece)
            };
        }

        internal void MigrateBedrooms()
        {
            if ((uint)officeExpansion > MaxOfficeExpansion || officeBedrooms?.Length > Bedrooms) return;
            // An older park could hire without ever saving its implied bedroom layout.
            // Materialize only occupied rooms, preserving deliberately stored furniture.
            bool legacyStaff = !bedroomSetupDone && keepers.Count > 0;
            if (legacyStaff)
            {
                int count = Math.Min(keepers.Count, Bedrooms);
                int length = officeBedrooms?.Length ?? 0;
                if (length < count)
                {
                    Array.Resize(ref officeBedrooms, count);
                    for (int i = length; i < count; ++i)
                        officeBedrooms[i] = new StaffBedroom { furniture = OfficeFloor.InitialBedroom(i + 1) };
                }
                bedroomSetupDone = true;
            }
            if (officeBedrooms == null) return;
            for (int i = 0; i < officeBedrooms.Length; ++i)
            {
                var old = officeBedrooms[i]?.furniture;
                if (old == null) continue;
                if (old.Length == PurchasedFurnitureCount || old.Length == LegacyFurnitureCount)
                {
                    var moved = new OfficePose[FurnitureCount];
                    Array.Copy(old, moved, PurchasedFurnitureCount);
                    // The old front row started one bay to the right, after the fixed computer area.
                    if (old.Length == PurchasedFurnitureCount && i % 2 == 1)
                        for (int j = 0; j < old.Length; ++j)
                            if (moved[j].placed)
                                moved[j].x = Mathf.Round((moved[j].x - OfficeFloor.Bay) * 10f) / 10f;
                    officeBedrooms[i].furniture = old = moved;
                }
                // The chair was part of the desk mesh in earlier occupied rooms.
                const int chair = (int)StaffFurniture.LoungeChair;
                if (legacyStaff && old.Length == FurnitureCount && old[1].placed && !old[chair].placed)
                {
                    var candidate = OfficeFloor.ChairAtDesk(old[1]);
                    if (OfficeFloor.CanPlace(chair, candidate, old, i + 1, officeExpansion)) old[chair] = candidate;
                }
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
            return Book(price, Order(ZooWorkKind.OfficeExpansion, BuildingId(MapFacilityKind.StaffOffice)));
        }

        public bool SaveRoomLayout(int room, OfficePose[] layout)
        {
            if (room == 0) return SaveOfficeLayout(layout);
            if (room < 1 || room > Data.Bedrooms || Data.NeedsLand || !Data.IsInstalled(MapFacilityKind.StaffOffice)
                || !Data.CheckOfficeLayout(layout, out _, room)) return false;
            bool beforeGuide = Data.bedroomSetupDone;
            bool complete = beforeGuide || room == 1 && ZooState.ReadyForKeeper(layout);
            if (Data.Bedroom(room).SequenceEqual(layout) && complete == beforeGuide) return true;
            var before = Data.officeBedrooms;
            var updated = new StaffBedroom[Data.Bedrooms];
            for (int i = 0; i < updated.Length; i++)
                updated[i] = new StaffBedroom { furniture = i+1 == room ? (OfficePose[])layout.Clone() : Data.RoomLayout(i+1) };
            return Trade(0, () => { Data.officeBedrooms = updated; Data.bedroomSetupDone = complete; },
                () => { Data.officeBedrooms = before; Data.bedroomSetupDone = beforeGuide; });
        }
    }
}
