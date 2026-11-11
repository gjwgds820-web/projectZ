using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    public enum HexOrientation { FlatTop, PointyTop }

    /// <summary>Axial coordinates on the map's local XZ plane.</summary>
    public static class HexGrid
    {
        public static readonly Vector2Int[] Directions = {
            new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 1),
            new Vector2Int(-1, 0), new Vector2Int(0, -1), new Vector2Int(1, -1)
        };

        public static Vector3 Position(Vector2Int cell, float radius, HexOrientation orientation)
        {
            return orientation == HexOrientation.FlatTop
                ? new Vector3(1.5f * radius * cell.x, 0, Mathf.Sqrt(3) * radius * (cell.y + cell.x * .5f))
                : new Vector3(Mathf.Sqrt(3) * radius * (cell.x + cell.y * .5f), 0, 1.5f * radius * cell.y);
        }

        public static Vector2Int Cell(Vector3 point, float radius, HexOrientation orientation)
        {
            float q = orientation == HexOrientation.FlatTop
                ? point.x * (2f / 3f) / radius : (Mathf.Sqrt(3) * point.x - point.z) / (3 * radius);
            float r = orientation == HexOrientation.FlatTop
                ? (-point.x + Mathf.Sqrt(3) * point.z) / (3 * radius) : point.z * (2f / 3f) / radius;
            float s = -q - r;
            int x = Mathf.RoundToInt(q), y = Mathf.RoundToInt(r), z = Mathf.RoundToInt(s);
            float dx = Mathf.Abs(x - q), dy = Mathf.Abs(y - r), dz = Mathf.Abs(z - s);
            if (dx > dy && dx > dz) x = -y - z;
            else if (dy > dz) y = -x - z;
            return new Vector2Int(x, y);
        }

        public static Vector3 Corner(int index, float radius, HexOrientation orientation)
        {
            float angle = (60 * index + (orientation == HexOrientation.PointyTop ? 30 : 0)) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
        }

        public static Vector2Int NeighbourAcrossEdge(Vector2Int cell, int edge, HexOrientation orientation)
        {
            var midpoint = (Corner(edge, 1, orientation) + Corner(edge + 1, 1, orientation)) * .5f;
            return Cell(Position(cell, 1, orientation) + midpoint * 2, 1, orientation);
        }

        public static bool IsConnected(ISet<Vector2Int> cells)
        {
            if (cells.Count == 0) return false;
            var queue = new Queue<Vector2Int>();
            var visited = new HashSet<Vector2Int>();
            foreach (var cell in cells) { queue.Enqueue(cell); visited.Add(cell); break; }
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var direction in Directions)
                    if (cells.Contains(current + direction) && visited.Add(current + direction)) queue.Enqueue(current + direction);
            }
            return visited.Count == cells.Count;
        }
    }
}
