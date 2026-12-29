using UnityEngine;

namespace ProjectZ.MapEdit
{
    // The authored grid supplies the mountain elevations, camera and curved-world material.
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
        readonly HuntingLandscape landscape;

        internal HuntingDestinationView(HuntingDayNightCycle clock, HuntingCaptureInput input)
        {
            this.clock = clock;
            camera = input != null ? input.GetComponent<HuntingCameraController>() : null;
            if (camera != null) home = camera.focus;
            palettes = Resources.Load<HuntingDestinations>("HuntingDestinations");
            if (palettes == null || !palettes.terrain || !input || !input.area || !input.area.map)
            {
                Debug.LogWarning("Hunting island palettes are missing. Keeping the default terrain.", clock);
                return;
            }

            foreach (var root in clock.gameObject.scene.GetRootGameObjects())
            {
                if (ocean == null) ocean = root.GetComponentInChildren<HuntingOceanSurface>();
            }
            if (ocean) landscape = new HuntingLandscape(input.area, ocean, palettes.terrain);
        }

        internal void Apply(int variant)
        {
            landscape?.Build(variant);
            if (ocean != null) ocean.SetDestination(variant);
            if (camera != null && camera.isActiveAndEnabled)
            {
                camera.focus = variant == 2 ? new Vector3(-4, 0, 1) : variant == 4 ? new Vector3(1, 0, 0) : home;
                camera.ApplyView();
            }
            clock.ApplyLighting();
        }

        public void Dispose()
        {
            landscape?.Dispose();
        }
    }
}
