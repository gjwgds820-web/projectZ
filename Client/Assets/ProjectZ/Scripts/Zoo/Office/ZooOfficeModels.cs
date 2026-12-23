using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Point directly at the eight Office_2 meshes and their shared URP atlas.
    // No imported demo scenes, physics colliders or duplicate model data.
    public sealed class ZooOfficeModels : ScriptableObject
    {
        public Material atlas;
        public Mesh computer, chair, workstation, swivel, bed, sofa, planter, tree;
    }
}
