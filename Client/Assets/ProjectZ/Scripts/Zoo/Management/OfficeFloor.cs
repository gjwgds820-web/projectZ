using System;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public struct OfficePose : IEquatable<OfficePose>
    {
        public bool placed;
        public float x, z;
        public int turns;
        public Vector3 Center => new Vector3(x, 0, z);
        public Quaternion Rotation => Quaternion.Euler(0, turns * 90f, 0);
        public bool Equals(OfficePose other) => placed == other.placed && x == other.x && z == other.z && turns == other.turns;
        public override bool Equals(object obj) => obj is OfficePose other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(placed, x, z, turns);
    }

    // Coordinates are in the room's local XZ plane. Editing, save validation
    // and resting employees use the same footprints and reserved floor areas.
    public static class OfficeFloor
    {
        public const float HalfWidth = 8f, HalfDepth = 5.75f;
        public const float LoungeMinX = -2.2f;
        public const float OuterDepth = 8.25f, Aisle = 2.75f, Bay = 6;
        public static float RightEdge(int expansion) => HalfWidth + Bay * (expansion + 1);
        public static readonly Rect Hatchery = Rect.MinMaxRect(-HalfWidth, -OuterDepth, -2.4f, OuterDepth);
        public static Rect Bedroom(int room)
        {
            float x = HalfWidth + Bay * ((room - 1) / 2);
            return new Rect(x, room % 2 == 1 ? Aisle : -OuterDepth, Bay, OuterDepth - Aisle);
        }

        public static OfficePose[] InitialBedroom(int number)
        {
            var layout = new OfficePose[ZooState.FurnitureCount];
            var box = Bedroom(number);
            bool rear = number % 2 == 1;
            float z = (rear ? 1 : -1) * 6.95f;
            layout[0] = At(StaffFurniture.Bed, new Vector3(box.xMin + 1.6f, 0, z), 0);
            layout[1] = At(StaffFurniture.Desk, new Vector3(box.xMax - 1.5f, 0, z), rear ? 0 : 2);
            layout[(int)StaffFurniture.LoungeChair] = ChairAtDesk(layout[1]);
            return layout;
        }

        public static OfficePose ChairAtDesk(OfficePose desk) => At(StaffFurniture.LoungeChair,
            desk.Center + desk.Rotation * Vector3.back * .8f, desk.turns);

        public static void AddStandardFurniture(OfficePose[] layout, int expansion)
        {
            PlaceNear(layout, (int)StaffFurniture.MeetingTable, expansion, 1.6f, -5.8f);
            var table = layout[(int)StaffFurniture.MeetingTable];
            PlaceNear(layout, (int)StaffFurniture.LoungeChair, expansion, table.x, table.z - 1.2f);
            PlaceNear(layout, (int)StaffFurniture.LoungeChair2, expansion, table.x, table.z + 1.2f, 2);
        }

        public static void AddWorkstation(OfficePose[] layout, int keeperIndex, int expansion)
        {
            // Three seats per row. Start at the rear, preserving the clear central passage.
            int row = Mathf.Min(keeperIndex / 3, 4);
            PlaceNear(layout, ZooState.WorkstationIndex(keeperIndex), expansion,
                .4f + 2.5f * (keeperIndex % 3), 6.3f - 2.5f * row);
        }

        static void PlaceNear(OfficePose[] layout, int index, int expansion, float x, float z, int turns = 0)
        {
            var item = ZooState.FurnitureAt(index);
            bool TryAt(float px, float pz)
            {
                var pose = At(item, new Vector3(px, 0, pz), turns);
                if (!CanPlace(index, pose, layout, 0, expansion)) return false;
                layout[index] = pose;
                return true;
            }

            if (TryAt(x, z)) return;
            // Search the shared floor first. Never move a user's existing furniture.
            for (int ring = 1; ring <= 30; ++ring)
            for (int offset = -ring; offset < ring; ++offset)
            {
                float r = .5f * ring, d = .5f * offset;
                if (TryAt(x + d, z - r) || TryAt(x + r, z + d) ||
                    TryAt(x - d, z + r) || TryAt(x - r, z - d)) return;
            }
            // If no legal position remains, the piece belongs to this employee in storage.
        }

        public static bool BlocksDoor(Rect rect, int bay)
        {
            float x = HalfWidth + Bay * (bay + .5f);
            return rect.xMin < x + .85f && rect.xMax > x - .85f &&
                (rect.yMax > Aisle - 1.2f || rect.yMin < -Aisle + 1.2f);
        }
        // Keep a path through the partition, including the landing on the lounge side.
        public static readonly Rect Entrance = Rect.MinMaxRect(Hatchery.xMax, -4.52f, -.75f, -3.48f);

        static float Snap(float value) => Mathf.Round(value * 10f) / 10f;

        public static OfficePose At(StaffFurniture item, Vector3 position, int turns) => new OfficePose
        {
            placed = (uint)item <= (uint)StaffFurniture.Workstation,
            x = Snap(position.x),
            z = Snap(position.z),
            turns = turns & 3
        };

        public static Rect Bounds(StaffFurniture item, OfficePose pose, bool personal = false)
        {
            // Include the pulled-out swivel chair, the legs of seated keepers
            // and the planter's off-centre canopy. The front faces -Z at turn 0.
            var (side, front, back) = item switch
            {
                StaffFurniture.Bed => (1.06f, .60f, .60f),
                StaffFurniture.Desk => (.87f, personal ? .12f : .95f, .80f),
                StaffFurniture.Sofa => (1.10f, .92f, .55f),
                StaffFurniture.Plants => (.55f, .69f, .43f),
                StaffFurniture.Workstation =>
                    (1.18f, 1.02f, .99f),
                StaffFurniture.MeetingTable => (1.08f, .59f, .59f),
                StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2 => (.39f, .39f, .58f),
                _ => throw new ArgumentOutOfRangeException(nameof(item))
            };
            float x = pose.x, z = pose.z;
            return pose.turns switch
            {
                1 => Rect.MinMaxRect(x - front, z - side, x + back, z + side),
                2 => Rect.MinMaxRect(x - side, z - back, x + side, z + front),
                3 => Rect.MinMaxRect(x - back, z - side, x + front, z + side),
                _ => Rect.MinMaxRect(x - side, z - front, x + side, z + back)
            };
        }

        public static bool CanPlace(StaffFurniture item, OfficePose pose, OfficePose[] layout, int room = 0, int expansion = 0) =>
            (uint)item <= (uint)StaffFurniture.Workstation && CanPlace((int)item, pose, layout, room, expansion);

        public static bool CanPlace(int index, OfficePose pose, OfficePose[] layout, int room = 0, int expansion = 0)
        {
            if (layout == null || (uint)index >= layout.Length || !pose.placed || (uint)pose.turns > 3 ||
                pose.x != Snap(pose.x) || pose.z != Snap(pose.z)) return false;
            return Clear(Bounds(ZooState.FurnitureAt(index), pose, room > 0), layout, index, room, expansion);
        }

        public static bool ClearForKeeper(Vector3 point, OfficePose[] layout)
        {
            const float radius = .69f;
            return Clear(Rect.MinMaxRect(point.x - radius, point.z - radius,
                point.x + radius, point.z + radius), layout, -1);
        }

        static bool Clear(Rect rect, OfficePose[] layout, int ignore, int room = 0, int expansion = 0)
        {
            // Keep the entire furniture or keeper footprint on the lounge side
            // of the partition. The rear wall projects farther than the cut edges.
            if (layout == null || layout.Length < ZooState.FurnitureCount || room < 0 || room > ZooState.BedroomsAt(expansion) ||
                room > 0 && layout.Length != ZooState.FurnitureCount) return false;
            if (room == 0)
            {
                if (!(rect.xMin >= LoungeMinX && rect.xMax <= RightEdge(expansion) - .15f &&
                      rect.yMin >= -OuterDepth + .12f && rect.yMax <= OuterDepth - .35f) ||
                    rect.Overlaps(Entrance)) return false;
                if (rect.xMax > HalfWidth - .12f)
                {
                    if (rect.yMin < -Aisle + .18f || rect.yMax > Aisle - .18f) return false;
                    for (int i = 0; i <= expansion; i++) if (BlocksDoor(rect, i)) return false;
                }
            }
            else
            {
                var box = Bedroom(room);
                if (!(rect.xMin >= box.xMin + .15f && rect.xMax <= box.xMax - .15f &&
                      rect.yMin >= box.yMin + .20f && rect.yMax <= box.yMax - .28f)) return false;
                if (rect.xMin < box.center.x + .85f && rect.xMax > box.center.x - .85f &&
                    (room % 2 == 1 ? rect.yMin < box.yMin + 1.25f : rect.yMax > box.yMax - 1.25f))
                    return false;
            }
            for (int i = 0; i < layout.Length; ++i)
            {
                if (i == ignore || !layout[i].placed) continue;
                if (rect.Overlaps(Bounds(ZooState.FurnitureAt(i), layout[i], room > 0))) return false;
            }
            return true;
        }
    }
}
