using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    /// <summary>Optional references for the main island. Other maps may still have a flat hierarchy.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ZooMap))]
    public sealed class ZooLayout : MonoBehaviour
    {
        public Transform harbor, entrance, buildings, habitats, paths, decorations, ocean, terrain, expansion;
        public Transform groundTiles, cliffs;
        public Material pathSurface, pathEdge, allowed, blocked, route;
        public Material meadow;

        public Transform TileParent(Vector2Int cell, int level)
        {
            var container = level == 0 ? groundTiles : cliffs;
            return container.Find("Row_" + cell.y) ?? container;
        }
    }
}
