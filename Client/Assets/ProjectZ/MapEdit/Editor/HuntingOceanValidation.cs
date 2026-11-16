using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingOceanValidation
    {
        struct Surface
        {
            public bool valid;
            public Vector3 position;
            public WildlifeHabitat habitat;
        }

        [MenuItem("ProjectZ/Rendering/Water/Validate Both Versions")]
        public static void Validate()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Validate in Edit mode.");
            var ocean = UnityEngine.Object.FindFirstObjectByType<HuntingOceanSurface>();
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            var spawner = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            if (ocean == null || area == null || spawner == null) throw new InvalidOperationException("Open HuntingGround first.");
            if (ocean.waterMaterial == null || ocean.waterMaterial.shader == null)
                throw new InvalidOperationException("Water material or shader reference is missing.");
            if (ocean.waterlessCoastMeshes.Length != 5 || ocean.waterlessCoastMeshes.Any(m => m == null))
                throw new InvalidOperationException("All five waterless coast meshes are required.");
            bool enabled = ocean.enabled;
            var presentation = ocean.presentation;
            int checkedPoints = 0, checkedPlans = 0;
            try
            {
                ocean.enabled = false;
                area.Rebuild();
                int land = area.LandNodeCount, sea = area.SeaNodeCount;
                var before = new List<Surface>();
                var points = new List<Vector3>();
                for (float z = -48; z <= 48; z += .8f)
                    for (float x = -48; x <= 48; x += .8f)
                    {
                        var p = new Vector3(x, 0, z);
                        bool valid = area.TrySampleSurface(p, out var surface, out var habitat);
                        points.Add(p); before.Add(new Surface { valid = valid, position = surface, habitat = habitat });
                    }
                var table = WildlifeTable.Parse(spawner.tableJson.text);
                var baseline = new List<List<HuntingWildlifeSpawner.SpawnChoice>>();
                for (int seed = 1; seed <= 10; seed++) baseline.Add(spawner.BuildPlan(table, new System.Random(seed)));

                foreach (WaterPresentation version in Enum.GetValues(typeof(WaterPresentation)))
                {
                    ocean.enabled = true;
                    ocean.SetPresentation(version);
                    area.Rebuild();
                    if (ocean.HiddenTileCount == 0 || ocean.CoastCount == 0 || ocean.ChunkCount == 0)
                        throw new InvalidOperationException("Water or coast replacements were not generated.");
                    if (area.LandNodeCount != land || area.SeaNodeCount != sea)
                        throw new InvalidOperationException("Water presentation changed the navigation node counts.");
                    for (int i = 0; i < points.Count; i++)
                    {
                        bool valid = area.TrySampleSurface(points[i], out var surface, out var habitat);
                        if (valid != before[i].valid || (valid && (habitat != before[i].habitat || Vector3.Distance(surface, before[i].position) > .00001f)))
                            throw new InvalidOperationException("Navigation changed at " + points[i]);
                        checkedPoints++;
                    }
                    for (int seed = 1; seed <= 10; seed++)
                    {
                        var plan = spawner.BuildPlan(table, new System.Random(seed));
                        var original = baseline[seed - 1];
                        if (plan.Count != 10 || plan.Count(p => p.group.Habitat == WildlifeHabitat.Land) != 7
                            || plan.Count(p => p.group.Habitat == WildlifeHabitat.Sea) != 3)
                            throw new InvalidOperationException("Expected seven land and three sea spawns.");
                        for (int i = 0; i < plan.Count; i++)
                            if (plan[i].animal.Id != original[i].animal.Id || plan[i].position != original[i].position)
                                throw new InvalidOperationException("Water presentation changed seeded spawning.");
                        checkedPlans++;
                    }
                    var renderers = Resources.FindObjectsOfTypeAll<MeshRenderer>()
                        .Where(r => r.gameObject.scene == ocean.gameObject.scene && r.sharedMaterial != null && r.sharedMaterial.name == "Hunting Ocean (runtime)").ToArray();
                    if (renderers.Length != ocean.ChunkCount || renderers.Select(r => r.sharedMaterial).Distinct().Count() != 1)
                        throw new InvalidOperationException("Expected one shared runtime material across water chunks.");
                    float expected = version == WaterPresentation.Hexagonal ? 1 : 0;
                    if (renderers.Any(r => r.sharedMaterial.GetFloat("_HexGridEnabled") != expected))
                        throw new InvalidOperationException("The selected water version did not reach the shader.");
                }

                if (!ocean.waterMaterial.shader.isSupported || ShaderUtil.ShaderHasError(ocean.waterMaterial.shader))
                    throw new InvalidOperationException("Water shader is unsupported or has compiler errors.");
                Debug.Log("[Ocean] BOTH VERSIONS PASS | Navigation samples=" + checkedPoints + " | Seeded spawn plans=" + checkedPlans
                    + " | Hidden water tiles=" + ocean.HiddenTileCount + " | Waterless coasts=" + ocean.CoastCount
                    + " | Water chunks=" + ocean.ChunkCount + " | Land/Sea nodes=" + land + "/" + sea, ocean);
            }
            finally
            {
                ocean.SetPresentation(presentation);
                ocean.enabled = enabled;
                area.Rebuild();
            }
        }
    }
}
