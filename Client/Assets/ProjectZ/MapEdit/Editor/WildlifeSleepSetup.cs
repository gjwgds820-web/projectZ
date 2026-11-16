using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class WildlifeSleepSetup
    {
        const string CatalogPath = "Assets/ProjectZ/MapEdit/Wildlife/WildlifeCatalog.asset";

        internal static void ConfigureController(AnimatorController controller, AnimationClip[] sourceClips)
        {
            var pose = sourceClips.FirstOrDefault(c => c.name == "Lay")
                ?? sourceClips.FirstOrDefault(c => c.name == "Sit");
            var eyesClip = sourceClips.FirstOrDefault(c => c.name == "Eyes_Sleep");
            if (pose == null || eyesClip == null)
                throw new InvalidOperationException(controller.name + ": missing Lay/Sit or Eyes_Sleep.");

            var bodyMachine = controller.layers[0].stateMachine;
            ConfigureState(bodyMachine, pose, .8f);
            if (!controller.layers.Any(l => l.name == "Eyes"))
                throw new InvalidOperationException(controller.name + ": Eyes layer is missing.");
            var eyes = controller.layers.First(l => l.name == "Eyes").stateMachine;
            ConfigureState(eyes, eyesClip, .4f);
            EditorUtility.SetDirty(controller);
        }

        static void ConfigureState(AnimatorStateMachine machine, AnimationClip clip, float speed)
        {
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Sleep");
            if (state == null) state = machine.AddState("Sleep");
            state.motion = clip;
            state.speed = speed;
            state.speedParameterActive = false;
            state.writeDefaultValues = true;
            EditorUtility.SetDirty(state);
            EditorUtility.SetDirty(machine);
        }

        [MenuItem("ProjectZ/Wildlife/Configure Night Sleep (21-07)")]
        public static void Install()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>(CatalogPath);
            if (catalog == null) throw new InvalidOperationException("Wildlife catalog is missing.");
            // Validate every source before editing any existing controller.
            foreach (var binding in catalog.bindings)
            {
                var clips = SourceClips(binding);
                if (!(binding.controller is AnimatorController) || !clips.Any(c => c.name == "Lay" || c.name == "Sit")
                    || !clips.Any(c => c.name == "Eyes_Sleep"))
                    throw new InvalidOperationException("Sleep clips/controller missing: " + binding.key);
            }
            foreach (var binding in catalog.bindings)
            {
                var controller = (AnimatorController)binding.controller;
                ConfigureController(controller, SourceClips(binding));
                AssetDatabase.SaveAssetIfDirty(controller);
            }
            Debug.Log("[Wildlife][Sleep] Installed body/eye sleep states for " + catalog.bindings.Count
                + " species. Schedule: 21:00 inclusive to 07:00 exclusive. Elephant uses Sit.");
        }

        internal static AnimationClip[] SourceClips(WildlifeCatalog.Binding binding)
        {
            return binding.prefab.GetComponentInChildren<Animator>().runtimeAnimatorController.animationClips;
        }
    }
}