using System;
using System.Collections.Generic;
using ProjectZ.MapAuthoring;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // The receipt number determines the silhouette even in the placement preview.
    // Small natural details follow the permanent installation record, never the
    // current transform, so an upgrade, move or reload cannot reshuffle them.
    internal readonly struct ExhibitDesign
    {
        public readonly int variant, seed, color, ground, timber;

        public ExhibitDesign(HabitatRegion region, List<ZooEdit> edits)
        {
            int number = ZooStore.LandNumber(region.habitatId);
            int style = variant = (number - 1) % 3;
            int site = 0;
            foreach (var edit in edits)
            {
                if (!edit.install || edit.objectId != region.habitatId) continue;
                site = edit.q * 137 + edit.r * 317;
                break;
            }
            seed = (number * 53 + site) & 1023;
            int Choose(int a, int b, int c) => style == 0 ? a : style == 1 ? b : c;
            (color, ground, timber) = region.environment switch
            {
                HabitatEnvironment.Forest => (Choose(0x43945A,0x23876B,0x72A342),
                    Choose(0x60A63F,0x549D47,0x66A644),0x74432D),
                HabitatEnvironment.Waterside => (Choose(0x22BACC,0x389AD1,0x13ACA1),
                    Choose(0xF6D48D,0xF6DAA0,0xF5D385),0x1E5666),
                _ => (Choose(0xF6AB31,0xEF7941,0xE3A045),
                    Choose(0xACC94B,0xB1C645,0x9FC449),0x935336)
            };
        }
    }

    // Geometry belongs to the movable pen, not the ground tiles. A new display is
    // built only on opening a habitat or changing its design or resident mix.
    internal sealed class ZooExhibits : IDisposable
    {
        sealed class Display
        {
            public readonly Mesh solid, panes;
            public readonly Transform root;
            readonly Transform left, right;
            public int level, site, sharedWindows;
            public ZooDistrict scenery;
            public bool reinforced, epic;

            public Display(ZooPen pen, ExhibitPaint paint, Mesh shutter)
            {
                root = new GameObject("Wildlife exhibit").transform;
                root.SetParent(pen.Region.transform, false);
                solid = Surface("Habitat", paint.Solid, false);
                panes = Surface("Viewing windows", paint.Glass, true);
                var door = new GameObject("Keeper gate").transform;
                door.SetParent(root, false);
                door.localPosition = pen.KeeperDoor;
                door.localRotation = Quaternion.LookRotation(pen.KeeperBay.normal);
                left = Leaf("Left");
                right = Leaf("Right");
                Open(0);

                Transform Leaf(string name)
                {
                    var leaf = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                    leaf.transform.SetParent(door, false);
                    leaf.GetComponent<MeshFilter>().sharedMesh = shutter;
                    leaf.GetComponent<MeshRenderer>().sharedMaterial = paint.Solid;
                    return leaf.transform;
                }
            }

            public void Open(float progress)
            {
                float x = .256f + .505f * progress;
                left.localPosition = new V(-x, 0, .182f);
                right.localPosition = new V(x, 0, .182f);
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
        readonly Mesh shutter = new() { name = "Keeper door leaf" };
        readonly List<Display> opened = new();

        public ZooExhibits(ZooHerd herd, ZooMap map)
        {
            this.herd = herd;
            solid = new ExhibitMesh(paint);
            panes = new ExhibitMesh(paint, true);
            solid.Frame(V.zero, Quaternion.identity);
            ZooExhibitWalls.SlidingPanel(solid);
            solid.Upload(shutter);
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
                epic |= a.rarity >= ZooRarity.Epic;
            }
            int level = previewLevel > 0 ? previewLevel : herd.Data.Care(id).ExhibitLevel;
            if (!displays.TryGetValue(pen, out var display))
            {
                if (pen.Template && region.environment == HabitatEnvironment.Waterside &&
                    !region.transform.Find("AfterClearing"))
                {
                    var lagoon = pen.Template.transform.Find("AfterClearing");
                    if (lagoon) Object.Instantiate(lagoon, region.transform, false).name = "AfterClearing";
                }
                display = new Display(pen,paint,shutter);
                displays.Add(pen,display);
                var gate = region.transform.Find(id + "_Gate");
                if (gate) foreach (var r in gate.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
                var props = region.transform.Find("Decorations");
                if (props) foreach (var r in props.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
            }
            var design = new ExhibitDesign(region, herd.Data.edits);
            var scenery = pen.District & (ZooDistrict.Pond | ZooDistrict.Garden);
            if (display.sharedWindows == pen.SharedWindows && display.scenery == scenery &&
                display.level == level && display.reinforced == reinforced && display.epic == epic &&
                display.site == design.seed) return;
            Surround(pen, level, reinforced, epic, design);
            solid.Frame(V.zero,Quaternion.identity);
            ZooExhibitLandscape.Build(solid, pen, level, design);
            solid.Upload(display.solid);
            panes.Upload(display.panes);
            paint.Flush();
            display.level = level;
            display.reinforced = reinforced;
            display.epic = epic;
            display.sharedWindows = pen.SharedWindows;
            display.scenery = scenery;
            display.site = design.seed;
        }

        void Surround(ZooPen pen, int level, bool reinforced, bool epic, ExhibitDesign design)
        {
            var walls = new ZooExhibitWalls(solid, panes, pen, level, reinforced, epic, design);
            ZooPromenade.Furnish(solid, pen, level);
            foreach (var bay in pen.Circuit.Bays)
            {
                var centre = bay.Centre;
                var rotation = Quaternion.LookRotation(bay.normal);
                solid.Frame(centre,rotation);
                panes.Frame(centre,rotation);
                // Seed in local space so moving a habitat never re-rolls the scenery.
                int seed = Mathf.Abs(Mathf.RoundToInt(centre.x*317 + centre.z*137)) + 41*bay.index;
                walls.Edge(bay,seed + design.seed, bay == pen.KeeperBay);
            }
        }

        // Only the assigned worker actuates the door. Clear the previous frame's
        // gates when entering the office, editing, going on leave or reassigning.
        public void CloseKeeperDoors()
        {
            foreach (var display in opened) display.Open(0);
            opened.Clear();
        }

        public void PassKeeper(ZooPen pen, Vector3 position)
        {
            if (pen == null || !displays.TryGetValue(pen, out var display)) return;
            var delta = pen.Region.transform.InverseTransformPoint(position) - pen.KeeperDoor;
            delta.y = 0;
            float amount = 1 - Mathf.SmoothStep(0,1,Mathf.InverseLerp(.59f,1.23f,delta.magnitude));
            if (amount <= 0) return;
            display.Open(amount);
            opened.Add(display);
        }

        public void Dispose()
        {
            foreach (var d in displays.Values) d.Release();
            Object.Destroy(shutter);
            paint.Dispose();
        }
    }
}
