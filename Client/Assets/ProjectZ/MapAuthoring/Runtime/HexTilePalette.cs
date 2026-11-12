using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    [CreateAssetMenu(menuName = "Project Z/Map/Hex Tile Palette")]
    public sealed class HexTilePalette : ScriptableObject
    {
        [Min(.01f)] public float layerHeight = .2f;
        public List<HexTileBrush> tiles = new List<HexTileBrush>();
    }

    [Serializable]
    public sealed class HexTileBrush
    {
        public string label;
        public string category;
        public GameObject prefab;
        // Normalized to a flat-top hex of radius 1; the map supplies radius/rotation.
        public Vector3 offset;
        public Vector3 euler;
        public Vector3 scale = Vector3.one;
    }
}
