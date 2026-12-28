using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // A single reusable mesh shared by all habitats. Its location is recorded by
    // the simulation at the time of the drop, not inferred from today's pose.
    internal sealed class ZooDroppings : MonoBehaviour
    {
        readonly List<Transform> models = new();
        readonly List<ZooAnimal> owners = new();
        ExhibitPaint paint;
        Mesh model;

        internal static ZooDroppings Create(Transform parent)
        {
            var root = new GameObject("Habitat droppings");
            root.transform.SetParent(parent, false);
            var display = root.AddComponent<ZooDroppings>();
            display.BuildModel();
            return display;
        }

        void BuildModel()
        {
            paint = new ExhibitPaint();
            var shape = new ExhibitMesh(paint);
            // Uneven, overlapping coils and a tapered tip keep the silhouette
            // legible at the park camera's grazing angle without a floating icon.
            shape.Ball(new Vector3(0,.108f,0), new Vector3(.31f,.133f,.264f), 0x76412E, 11, 5);
            shape.Ball(new Vector3(.017f,.215f,-.006f), new Vector3(.222f,.119f,.205f), 0x965435, 10, 5);
            shape.Ball(new Vector3(-.02f,.307f,0), new Vector3(.148f,.101f,.133f), 0xA9623E, 9, 5);
            shape.Rod(new Vector3(-.024f,.344f,0), new Vector3(.064f,.446f,.033f), .106f,.021f,0xA9623E);
            shape.Ball(new Vector3(-.091f,.366f,-.046f), new Vector3(.043f,.018f,.026f),
                0xE2A76C, 7, 3, Quaternion.Euler(0,-14,27));
            shape.Ball(new Vector3(-.29f,.05f,.122f), new Vector3(.071f,.059f,.064f), 0x89442A, 7, 4);
            shape.Ball(new Vector3(.24f,.038f,-.185f), new Vector3(.055f,.047f,.051f), 0x86472D, 7, 4);
            model = new Mesh { name = "Habitat dropping" };
            shape.Upload(model);
            paint.Flush();
        }

        Transform AddModel()
        {
            var obj = new GameObject("Dropping");
            obj.transform.SetParent(transform, false);
            obj.AddComponent<MeshFilter>().sharedMesh = model;
            obj.AddComponent<MeshRenderer>().sharedMaterial = paint.Solid;
            models.Add(obj.transform);
            return obj.transform;
        }

        internal void Sync(Dictionary<ZooAnimal, ZooResident> actors)
        {
            int previous = owners.Count;
            owners.Clear();
            foreach (var pair in actors)
            {
                var animal = pair.Key;
                var actor = pair.Value;
                if (!actor || !animal.HasDung || !actor.isActiveAndEnabled ||
                    actor.Pen.Region.habitatId != animal.needs.habitat) continue;
                int i = owners.Count;
                var item = i < models.Count ? models[i] : AddModel();
                if (!item.gameObject.activeSelf) item.gameObject.SetActive(true);
                var position = actor.DroppingPosition;
                if (item.position != position) item.position = position;
                owners.Add(animal);
            }
            for (int i = owners.Count; i < previous; i++) models[i].gameObject.SetActive(false);
        }

        // Use the projected pile footprint with a small minimum finger target.
        // No physics colliders are added to the construction or visitor layers.
        internal ZooAnimal Hit(Camera camera, Vector2 tap, float uiScale)
        {
            float radius = Mathf.Max(17 * uiScale, .35f * camera.pixelHeight / (2 * camera.orthographicSize));
            float distance = radius * radius;
            ZooAnimal found = null;
            for (int i = 0; i < owners.Count; ++i)
            {
                if (!owners[i].HasDung) continue;
                var centre = camera.WorldToScreenPoint(models[i].position + Vector3.up * .17f);
                if (centre.z <= 0) continue;
                float delta = ((Vector2)centre - tap).sqrMagnitude;
                if (delta > distance) continue;
                distance = delta;
                found = owners[i];
            }
            return found;
        }

        void OnDestroy()
        {
            if (model) Destroy(model);
            paint?.Dispose();
        }
    }
}
