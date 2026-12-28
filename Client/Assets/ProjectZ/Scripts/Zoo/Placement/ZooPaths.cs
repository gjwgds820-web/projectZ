using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using Cell = UnityEngine.Vector2Int;

namespace ProjectZ.MapEdit
{
    // Zero is the original pavement. Old save records replay with their old access rules.
    public enum ZooPathStyle { Sandstone, Terracotta, Staff }

    public sealed partial class ZooPlacement
    {
        readonly Dictionary<Cell, ZooPathStyle> finishes = new();
        bool replayStaffApproach;
        // Reconstruct old shelter edits with their original, public-only search.
        // A later habitat may already depend on one of those shared roads.
        bool UsePrivateRoad(Item item) => item.Office || item.PrivateAccess && (!replaying || replayStaffApproach);
        public ZooPathStyle Surface(Cell cell) => finishes.TryGetValue(cell, out var value) ? value : ZooPathStyle.Sandstone;
        public bool IsStaffPath(Cell cell) => Surface(cell) == ZooPathStyle.Staff;
        public bool IsPublicPath(Cell cell) => IsRoad(cell) && !IsStaffPath(cell);
        bool AccessAllowed(Cell cell, bool staff) => staff ? IsRoad(cell) : IsPublicPath(cell);

        // Besides protecting exhibit doors, keep every public spur reachable
        // without walking through the office. Authored trails have their own
        // spline graph, so any original anchor is a valid flood-fill root.
        bool ConnectedPaths(HashSet<Cell> cells)
        {
            if (cells.Count == 0) return true;
            var queue = new Queue<Cell>();
            if (HasAuthoredRoads)
            {
                foreach (var c in cells)
                    foreach (var dir in HexGrid.Directions)
                        if (originalRoads.Contains(c + dir)) { queue.Enqueue(c); break; }
                foreach (var c in queue) cells.Remove(c);
            }
            else if (cells.Remove(EntryCell)) queue.Enqueue(EntryCell);
            while (queue.Count > 0 && cells.Count > 0)
            {
                var at = queue.Dequeue();
                foreach (var direction in HexGrid.Directions)
                    if (cells.Remove(at + direction)) queue.Enqueue(at + direction);
            }
            return cells.Count == 0;
        }

        bool PublicAfterErase(Cell cell)
        {
            if (IsStaffPath(cell)) return true;
            var publicTiles = new HashSet<Cell>(added);
            publicTiles.Remove(cell);
            publicTiles.RemoveWhere(IsStaffPath);
            return ConnectedPaths(publicTiles);
        }

        public Problem CheckPaint(IReadOnlyList<Cell> cells, ZooPathStyle style)
        {
            if (cells == null || cells.Count == 0) return Problem.NoChange;
            if ((uint)style > (uint)ZooPathStyle.Staff || cells.Count > tiles.Count) return Problem.Fixed;
            bool staff = style == ZooPathStyle.Staff;
            bool changed = false;
            var brush = new HashSet<Cell>();
            foreach (var cell in cells)
            {
                if (!brush.Add(cell) || originalRoads.Contains(cell)) return Problem.Fixed;
                if (staff && (!HasAuthoredRoads && cell == EntryCell || SupportsService(cell))) return Problem.Restricted;
                if (added.Contains(cell))
                {
                    if (Surface(cell) == style) continue;
                }
                else
                {
                    var result = CheckGround(cell);
                    if (result != Problem.None) return result;
                    if (PavesOverKiosk(cell)) return Problem.Occupied;
                }
                changed = true;
            }
            if (!changed) return Problem.NoChange;
            if (staff)
            {
                foreach (var item in items)
                    if (item.Installed && !item.IsDecoration && !item.PrivateAccess && brush.Contains(DoorCell(item)))
                        return Problem.Restricted;
                foreach (var pen in circuits)
                    if (brush.Contains(PenAccess(pen))) return Problem.Restricted;
            }
            var all = new HashSet<Cell>(added);
            all.UnionWith(brush);
            if (!ConnectedPaths(all)) return Problem.Disconnected;
            var publicTiles = new HashSet<Cell>(added);
            publicTiles.RemoveWhere(IsStaffPath);
            if (staff) publicTiles.ExceptWith(brush);
            else publicTiles.UnionWith(brush);
            return ConnectedPaths(publicTiles) ? Problem.None : Problem.Restricted;
        }

        // A stroke can recolour an existing road and extend it in one operation.
        // Replay derives the previous surfaces from the preceding edits.
        public Problem PaintPath(IReadOnlyList<Cell> cells, ZooPathStyle style)
        {
            var result = CheckPaint(cells, style);
            if (result != Problem.None) return result;
            var painted = cells.ToArray();
            if (store != null && !store.SaveRoads(painted, false, style, true)) return Problem.Storage;
            var before = new (bool exists, ZooPathStyle style)[painted.Length];
            for (int i = 0; i < painted.Length; i++)
            {
                var c = painted[i];
                before[i] = (added.Contains(c), Surface(c));
                SetRoad(c, true, style);
            }
            bool Blocked()
            {
                for (int i = 0; i < painted.Length; i++)
                    if ((!before[i].exists || before[i].style == ZooPathStyle.Staff) && SupportsService(painted[i]))
                        return true;
                return false;
            }
            history.Push((() =>
            {
                for (int i = 0; i < painted.Length; i++)
                    SetRoad(painted[i], before[i].exists, before[i].style);
            }, painted, Blocked));
            Refresh();
            return Problem.None;
        }

        void RestoreStroke(List<ZooEdit> edits, ref int first, int legacy)
        {
            var start = edits[first];
            int length = start.roadCount == 0 ? 1 : start.roadCount;
            if (first < legacy || start.roadCount == 1 || length < 1 || length > tiles.Count || length > edits.Count - first)
                throw new System.IO.InvalidDataException("Invalid paving length");
            var cells = new Cell[length];
            for (int j = 0; j < length; ++j)
            {
                var step = edits[first + j];
                if (!step.paint || step.pathStyle != start.pathStyle || step.install || step.erase ||
                    !string.IsNullOrEmpty(step.objectId) || j > 0 && step.roadCount != 0)
                    throw new System.IO.InvalidDataException("Invalid paving stroke");
                cells[j] = step.Cell;
            }
            if (PaintPath(cells, start.pathStyle) != Problem.None)
                throw new System.IO.InvalidDataException("Invalid paving access");
            first += length - 1;
        }
    }
}
