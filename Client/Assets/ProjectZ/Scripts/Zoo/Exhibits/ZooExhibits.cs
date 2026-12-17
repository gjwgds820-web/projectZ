using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // Geometry belongs to the movable pen, not the ground tiles. A new display is
    // built only on opening a habitat or changing its design or resident mix.
    internal sealed class ZooExhibits : IDisposable
    {
        sealed class Display
        {
            public readonly Mesh solid, panes;
            public readonly Transform root;
            public int level;
            public bool reinforced, epic;

            public Display(Transform parent, ExhibitPaint paint)
            {
                root = new GameObject("Wildlife exhibit").transform;
                root.SetParent(parent, false);
                solid = Surface("Habitat", paint.Solid, false);
                panes = Surface("Viewing windows", paint.Glass, true);
            }

            Mesh Surface(string name, Material material, bool transparent)
            {
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                var mesh = new Mesh { name = name };
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = transparent ? ShadowCastingMode.Off : ShadowCastingMode.On;
                return mesh;
            }

            public void Release()
            {
                Object.Destroy(solid);
                Object.Destroy(panes);
                if (root) Object.Destroy(root.gameObject);
            }
        }

        readonly ZooHerd herd;
        readonly ExhibitPaint paint = new();
        readonly ExhibitMesh solid, panes;
        readonly Dictionary<ZooPen, Display> displays = new();

        public ZooExhibits(ZooHerd herd, ZooMap map)
        {
            this.herd = herd;
            solid = new ExhibitMesh(paint);
            panes = new ExhibitMesh(paint, true);
            // Keep authored transforms, gates and obstacle bounds for editing, routes and old saves.
            // The editor's original rails still serve as layout markers, including after relocation.
            var fences = map.GetComponentInChildren<GeneratedMapFences>();
            foreach (var r in fences.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
        }

        public void Refresh(ZooPen pen, int previewLevel = 0)
        {
            var region = pen.Region;
            string id = region.habitatId;
            bool reinforced = false, epic = false;
            foreach (var a in herd.Data.animals)
            {
                if (a.habitatId != id) continue;
                reinforced |= a.prefabKey is "Wolf" or "Cheetah" or "Elephant" or "Rhino" or "Hippo";
                epic |= herd.Catalog.Rule(a.speciesId).Rarity == ZooRarity.Epic;
            }
            int level = previewLevel > 0 ? previewLevel : herd.Data.Care(id).ExhibitLevel;
            if (!displays.TryGetValue(pen, out var display))
            {
                display = new Display(region.transform,paint);
                displays.Add(pen,display);
                var gate = region.transform.Find(id + "_Gate");
                if (gate) foreach (var r in gate.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
                var props = region.transform.Find("Decorations");
                if (props) foreach (var r in props.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
            }
            if (display.level == level && display.reinforced == reinforced && display.epic == epic) return;
            Surround(pen, level, reinforced, epic);
            solid.Frame(V.zero,Quaternion.identity);
            ZooExhibitLandscape.Build(solid, pen, level);
            solid.Upload(display.solid);
            panes.Upload(display.panes);
            paint.Flush();
            display.level = level;
            display.reinforced = reinforced;
            display.epic = epic;
        }

        void Surround(ZooPen pen, int level, bool reinforced, bool epic)
        {
            var walls = new ZooExhibitWalls(solid, panes, pen, level, reinforced, epic);
            ZooPromenade.Furnish(solid, pen, level);
            foreach (var bay in pen.Circuit.Bays)
            {
                var centre = bay.Centre;
                var rotation = Quaternion.LookRotation(bay.normal);
                solid.Frame(centre,rotation);
                panes.Frame(centre,rotation);
                // Seed in local space so moving a habitat never re-rolls the scenery.
                int seed = Mathf.Abs(Mathf.RoundToInt(centre.x*317 + centre.z*137)) + 41*bay.index;
                walls.Edge(bay,seed);
            }
        }

        public void Dispose()
        {
            foreach (var d in displays.Values) d.Release();
            paint.Dispose();
        }
    }
}
