using System;
using System.Collections.Generic;
using UnityEngine;
namespace ProjectZ.MapEdit
{
    [CreateAssetMenu(menuName = "ProjectZ/Wildlife Catalog")]
    public sealed class WildlifeCatalog : ScriptableObject
    {
        [Serializable] public sealed class Binding
        {
            public string key;
            public GameObject prefab;
            public RuntimeAnimatorController controller;

            public GameObject CreateModel(Transform parent, Func<GameObject, Transform, GameObject> factory = null)
            {
                var model = factory == null ? UnityEngine.Object.Instantiate(prefab, parent) : factory(prefab, parent);
                if (model == null) throw new InvalidOperationException("Animal instantiation returned null: " + key);

                // Keep the lowest-detail mesh visible at map scale without changing
                // the source prefab, near LODs, or the refuge's renderer overrides.
                foreach (var group in model.GetComponentsInChildren<LODGroup>(true))
                {
                    var levels = group.GetLODs();
                    int last = levels.Length - 1;
                    if (last < 0 || levels[last].screenRelativeTransitionHeight <= 0f) continue;
                    levels[last].screenRelativeTransitionHeight = 0f;
                    group.SetLODs(levels);
                }
                return model;
            }
        }
        public List<Binding> bindings = new List<Binding>();
        public Binding Find(string key)
        {
            foreach (var item in bindings) if (item != null && item.key == key) return item;
            return null;
        }
        public void Validate(WildlifeTable table)
        {
            var keys = new HashSet<string>();
            foreach (var b in bindings)
                if (b == null || string.IsNullOrEmpty(b.key) || !keys.Add(b.key))
                    throw new InvalidOperationException("Wildlife Catalog contains a missing or duplicate key.");
            foreach (var animal in table.Animals.Values)
            {
                if (!animal.Enabled) continue;
                var b = Find(animal.PrefabKey);
                if (b == null || b.prefab == null || b.controller == null ||
                    b.prefab.GetComponentInChildren<Animator>() == null)
                    throw new InvalidOperationException(animal.Id + ": missing prefab/Animator/controller for " + animal.PrefabKey);
            }
        }
    }
}
