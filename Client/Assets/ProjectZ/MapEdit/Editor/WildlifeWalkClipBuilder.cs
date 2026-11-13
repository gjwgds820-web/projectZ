using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Bake once in the editor. The source FBX stays intact; runtime uses a continuous walk cycle.
    public static class WildlifeWalkClipBuilder
    {
        const string Folder = "Assets/ProjectZ/MapEdit/Wildlife/Animations";
        const int Samples = 96;
        const int Keys = 48;
        const int Harmonics = 3;

        internal static AnimationClip Build(string species, AnimationClip source)
        {
            if (source == null || source.length <= 0) throw new ArgumentException("Missing source Walk clip.");
            string path = Folder + "/" + species + "_Walk.anim";
            var target = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (target == null)
            {
                target = new AnimationClip();
                AssetDatabase.CreateAsset(target, path);
            }
            EditorUtility.CopySerialized(source, target);
            target.name = species + "_Walk";
            target.hideFlags = HideFlags.None;
            target.frameRate = 60;
            float length = source.length;
            foreach (var binding in AnimationUtility.GetCurveBindings(source))
            {
                if (binding.type != typeof(Transform)) continue;
                var curve = AnimationUtility.GetEditorCurve(source, binding);
                bool body = binding.path.EndsWith("/body", StringComparison.Ordinal);
                bool rotation = binding.propertyName.StartsWith("m_LocalRotation", StringComparison.Ordinal);
                bool position = binding.propertyName.StartsWith("m_LocalPosition", StringComparison.Ordinal);
                bool scale = binding.propertyName.StartsWith("m_LocalScale", StringComparison.Ordinal);
                if (!rotation && !position && !scale) continue;
                // Preserve constant rig values exactly and avoid adding redundant keys.
                var sourceKeys = curve.keys;
                if (sourceKeys.All(k => Mathf.Abs(k.value - sourceKeys[0].value) < .0000001f)) continue;
                float mean = 0;
                var cosine = new float[Harmonics + 1];
                var sine = new float[Harmonics + 1];
                for (int sample = 0; sample < Samples; sample++)
                {
                    float phase = sample / (float)Samples;
                    float value = curve.Evaluate(phase * length);
                    mean += value / Samples;
                    for (int h = 1; h <= Harmonics; h++)
                    {
                        float angle = phase * Mathf.PI * 2 * h;
                        cosine[h] += 2 * value * Mathf.Cos(angle) / Samples;
                        sine[h] += 2 * value * Mathf.Sin(angle) / Samples;
                    }
                }
                for (int h = 1; h <= Harmonics; h++)
                {
                    // Equal body motion on both footfalls removes the original long dip/short dip.
                    // Keep the leg swing and timing, gently filtering sharp changes in acceleration.
                    float gain = h == 3 ? .35f : 1;
                    if (body) gain = h % 2 == 0 ? (rotation ? .45f : .5f) : 0;
                    cosine[h] *= gain; sine[h] *= gain;
                }
                var keys = new Keyframe[Keys + 1];
                for (int key = 0; key <= Keys; key++)
                {
                    // The last key has the exact same value AND velocity as the first key.
                    float phase = key == Keys ? 0 : key / (float)Keys;
                    float value = mean, tangent = 0;
                    for (int h = 1; h <= Harmonics; h++)
                    {
                        float omega = Mathf.PI * 2 * h;
                        float angle = phase * omega;
                        value += cosine[h] * Mathf.Cos(angle) + sine[h] * Mathf.Sin(angle);
                        tangent += omega / length * (-cosine[h] * Mathf.Sin(angle) + sine[h] * Mathf.Cos(angle));
                    }
                    keys[key] = new Keyframe(key * length / Keys, value, tangent, tangent);
                }
                AnimationUtility.SetEditorCurve(target, binding, new AnimationCurve(keys));
            }
            var settings = AnimationUtility.GetAnimationClipSettings(target);
            settings.loopTime = true;
            settings.loopBlend = false;
            AnimationUtility.SetAnimationClipSettings(target, settings);
            EditorUtility.SetDirty(target);
            return target;
        }

        [MenuItem("ProjectZ/Wildlife/Rebuild Continuous Walk Clips")]
        public static void Rebuild()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>("Assets/ProjectZ/MapEdit/Wildlife/WildlifeCatalog.asset");
            foreach (var binding in catalog.bindings)
            {
                var clips = binding.prefab.GetComponentInChildren<Animator>().runtimeAnimatorController.animationClips;
                bool marine = binding.key == "Penguin" || binding.key == "SeaLion" || binding.key == "Walrus";
                binding.controller = HuntingWildlifeSetup.CreateController(binding.key, clips, marine);
            }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("Rebuilt continuous Walk clips for " + catalog.bindings.Count + " wildlife species.");
        }
    }
}