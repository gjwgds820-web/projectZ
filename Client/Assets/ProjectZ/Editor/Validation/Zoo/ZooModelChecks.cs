using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectZ.MapAuthoring;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooModelChecks
    {
        [MenuItem("Tools/Project Z/Map/Validate Zoo Models")]
        public static void Run()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>(WildlifeTableEditor.CatalogPath);
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>(WildlifeTableEditor.JsonAssetPath);
            var table = WildlifeTable.Parse(data.text);
            catalog.Validate(table);
            var animals = table.Animals.Values.Where(a => a.Enabled).ToArray();
            if (animals.Length != 45 || catalog.bindings.Count != animals.Length ||
                animals.Select(a => a.PrefabKey).Distinct().Count() != animals.Length ||
                catalog.bindings.Select(b => b.prefab).Distinct().Count() != animals.Length ||
                catalog.bindings.Select(b => b.controller).Distinct().Count() != animals.Length)
                throw new InvalidOperationException("Expected 45 distinct animal prefabs and controllers.");

            var shadow = Resources.Load<Material>("ZooGuestShadow");
            if (!shadow || !shadow.shader || shadow.shader.name != "Universal Render Pipeline/Unlit" ||
                !shadow.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || shadow.GetFloat("_ZWrite") != 0 ||
                shadow.GetFloat("_Surface") != 1 || shadow.GetColor("_BaseColor").a is <= 0 or >= 1 ||
                ShaderUtil.ShaderHasError(shadow.shader))
                throw new InvalidOperationException("Missing or invalid transparent visitor shadow material.");

            var sheen = Resources.Load<Material>("ZooGradeSheen");
            if (!sheen || !sheen.shader || !sheen.shader.isSupported || !sheen.HasProperty("_ZooGradeTint") ||
                ShaderUtil.ShaderHasError(sheen.shader))
                throw new InvalidOperationException("Missing or invalid animal grade shader.");
            var properties = new MaterialPropertyBlock();
            int checkedMeshes = 0, checkedGrades = 0;
            var scene = EditorSceneManager.NewPreviewScene();
            var baked = new Mesh();
            var failures = new List<string>();
            try
            {
                foreach (var animal in animals)
                {
                    GameObject instance = null;
                    try
                    {
                        var binding = catalog.Find(animal.PrefabKey);
                        if (binding.prefab.name != animal.PrefabKey || binding.controller.name != animal.PrefabKey + "_Wander")
                            throw new InvalidOperationException("Wrong visual binding");
                        ZooSpecies.EnvironmentFor(animal.PrefabKey);
                        instance = binding.CreateModel(null,
                            (prefab, _) => (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene));
                        foreach (var group in instance.GetComponentsInChildren<LODGroup>(true))
                        {
                            var lods = group.GetLODs();
                            if (lods.Length == 0 || lods[^1].screenRelativeTransitionHeight != 0f ||
                                !lods[^1].renderers.Any(r => r && r.enabled))
                                throw new InvalidOperationException("Missing visible mesh at maximum zoom out");
                        }
                        instance.transform.localScale = Vector3.one * animal.Scale;
                        var animator = instance.GetComponentInChildren<Animator>();
                        animator.runtimeAnimatorController = binding.controller;
                        var controller = (AnimatorController)binding.controller;
                        var body = controller.layers.Single(l => l.name == "Base Layer").stateMachine;
                        var eyes = controller.layers.Single(l => l.name == "Eyes").stateMachine;
                        foreach (string name in new[] { "Idle", "Move", "Swim", "Sleep" })
                            if (!body.states.Single(s => s.state.name == name).state.motion)
                                throw new InvalidOperationException("Missing body animation " + name);
                        foreach (string name in new[] { "Blink", "Sleep" })
                            if (!eyes.states.Single(s => s.state.name == name).state.motion)
                                throw new InvalidOperationException("Missing eye animation " + name);

                        var meshes = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                        ZooGradeVisual.Apply(instance, ZooRarity.Common);
                        if (instance.transform.localScale != Vector3.one * animal.Scale ||
                            meshes.Any(m => m.sharedMaterials.Contains(sheen)))
                            throw new InvalidOperationException("Common grade changed the original model");
                        var grade = (ZooRarity)((int)ZooRarity.Uncommon + checkedGrades++ % 4);
                        ZooGradeVisual.Apply(instance, grade);
                        if (instance.transform.localScale != Vector3.one * animal.Scale * ZooGrades.SizeMultiplier(grade))
                            throw new InvalidOperationException("Incorrect grade scale");
                        foreach (var part in meshes)
                        {
                            var materials = part.sharedMaterials;
                            if (!part.sharedMesh || materials.Length == 0 ||
                                materials.Any(m => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader" ||
                                    ShaderUtil.ShaderHasError(m.shader)))
                                throw new InvalidOperationException("Missing mesh, material or shader at " + part.name);
                            if (part.sharedMesh.subMeshCount != 1 || materials.Length != 2 ||
                                materials[0] == sheen || materials[1] != sheen)
                                throw new InvalidOperationException("Grade overlay must preserve every skin at " + part.name);
                            part.GetPropertyBlock(properties, 1);
                            var tint = properties.GetColor("_ZooGradeTint");
                            if (tint.a <= 0 || tint.maxColorComponent <= 0)
                                throw new InvalidOperationException("Missing grade color at " + part.name);
                            checkedMeshes++;
                        }
                        var mesh = meshes.Where(r => r.enabled && r.gameObject.activeInHierarchy)
                            .OrderByDescending(r => r.sharedMesh.vertexCount).First();
                        string state = animal.Habitat == WildlifeHabitat.Sea ? "Swim" : "Move";
                        var clip = (AnimationClip)body.states.Single(s => s.state.name == state).state.motion;
                        if (!clip.isLooping || clip.length <= 0)
                            throw new InvalidOperationException("Invalid movement clip " + clip.name);

                        // Bake the real skinned mesh. A nonempty controller by itself
                        // does not ensure that its curves actually move this rig.
                        Vector3[] Sample(float phase)
                        {
                            clip.SampleAnimation(animator.gameObject, phase * clip.length);
                            mesh.BakeMesh(baked);
                            var vertices = baked.vertices;
                            if (vertices.Length == 0 || !(baked.bounds.size.sqrMagnitude > 0))
                                throw new InvalidOperationException("Empty skinned mesh");
                            var transform = mesh.localToWorldMatrix;
                            for (int i = 0; i < vertices.Length; ++i) vertices[i] = transform.MultiplyPoint3x4(vertices[i]);
                            return vertices;
                        }
                        var first = Sample(.08f);
                        var second = Sample(.39f);
                        if (!first.Where((v, i) => (v - second[i]).sqrMagnitude > .00000001f).Any())
                            throw new InvalidOperationException("Static pose during " + state);
                    }
                    catch (Exception ex) { failures.Add(animal.PrefabKey + ": " + ex.Message); }
                    finally { if (instance) UnityEngine.Object.DestroyImmediate(instance); }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(baked);
                EditorSceneManager.ClosePreviewScene(scene);
            }
            if (failures.Count > 0) throw new InvalidOperationException("Zoo models: " + string.Join(" | ", failures));
            Debug.Log($"ZL_MODELS PASS | {animals.Length} distinct prefabs, {checkedMeshes} skinned meshes across LODs, grade scale and sheen, poses and visitor shadow");
        }
    }
}
