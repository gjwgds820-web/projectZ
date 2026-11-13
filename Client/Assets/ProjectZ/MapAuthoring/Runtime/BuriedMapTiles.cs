using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapAuthoring
{
    // Buried decoration keeps editing data without GameObjects, renderers or colliders.
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BuriedMapTiles : MonoBehaviour
    {
        [Serializable]
        public sealed class Tile
        {
            public Vector2Int coordinate;
            public int level;
            public GameObject sourcePrefab;
            public int rotationSteps;
            public Transform parent;
            public string name;
            public string visualName;
            public Vector3 visualPosition;
            public Quaternion visualRotation;
            public Vector3 visualScale;
        }

        [HideInInspector] public List<Tile> tiles = new List<Tile>();
    }
}
