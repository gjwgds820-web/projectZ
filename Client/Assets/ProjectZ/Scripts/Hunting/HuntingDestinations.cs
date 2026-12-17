using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // All three islands share the navigable hex grid and its curved-world shader.
    // These are the original KayKit palettes for that same set of UVs.
    internal sealed class HuntingDestinations : ScriptableObject
    {
        public Material terrain;
        public Texture2D maple;
        public Texture2D sunset;
    }

    internal sealed class HuntingDestinationView : System.IDisposable
    {
        readonly HuntingDestinations palettes;
        readonly HuntingDayNightCycle clock;
        readonly HuntingCameraController camera;
        readonly Vector3 home;
        readonly HuntingOceanSurface ocean;
        readonly Material terrain;
        readonly List<MeshRenderer> tiles = new List<MeshRenderer>();

        internal HuntingDestinationView(HuntingDayNightCycle clock, HuntingCaptureInput input)
        {
            this.clock = clock;
            camera = input != null ? input.GetComponent<HuntingCameraController>() : null;
            if (camera != null) home = camera.focus;
            palettes = Resources.Load<HuntingDestinations>("HuntingDestinations");
            if (palettes == null || !palettes.terrain || !palettes.maple || !palettes.sunset)
            {
                Debug.LogWarning("Hunting island palettes are missing. Keeping the default terrain.", clock);
                return;
            }

            // One per-scene material keeps SRP batching and never edits the project material.
            // Include the replacement coast generated outside the island hierarchy.
            terrain = new Material(palettes.terrain) { name = "Island palette", hideFlags = HideFlags.DontSave };
            var renderers = new List<MeshRenderer>();
            foreach (var root in clock.gameObject.scene.GetRootGameObjects())
            {
                if (ocean == null) ocean = root.GetComponentInChildren<HuntingOceanSurface>();
                root.GetComponentsInChildren(true, renderers);
                foreach (var renderer in renderers)
                {
                    if (renderer.sharedMaterial != palettes.terrain) continue;
                    renderer.sharedMaterial = terrain;
                    tiles.Add(renderer);
                }
            }
        }

        internal void Apply(int variant)
        {
            if (terrain != null)
                terrain.mainTexture = variant == 2 ? palettes.maple : variant == 4 ? palettes.sunset : palettes.terrain.mainTexture;
            if (ocean != null) ocean.SetDestination(variant);
            if (camera != null && camera.isActiveAndEnabled)
            {
                // Frame the western woods and the sunny bay instead of the home meadow.
                camera.focus = variant == 2 ? new Vector3(0, 0, -17) : variant == 4 ? new Vector3(16, 0, 18) : home;
                camera.ApplyView();
            }
            clock.ApplyLighting();
        }

        public void Dispose()
        {
            if (terrain == null) return;
            foreach (var renderer in tiles)
                if (renderer != null && renderer.sharedMaterial == terrain)
                    renderer.sharedMaterial = palettes.terrain;
            Object.Destroy(terrain);
        }
    }
}
