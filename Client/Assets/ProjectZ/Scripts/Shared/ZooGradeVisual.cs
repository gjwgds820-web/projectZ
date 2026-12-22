using System;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public static class ZooGradeVisual
    {
        static readonly int Tint = Shader.PropertyToID("_ZooGradeTint");
        static Material sheen;

        // Both scenes call this once, after setting the authored species scale.
        // The extra material draws the skin's single submesh a second time. This
        // shares the real pose, LOD switches, refuge visibility and curved bounds.
        public static void Apply(GameObject model, ZooRarity grade)
        {
            if (grade <= ZooRarity.Common) return;
            model.transform.localScale *= ZooGrades.SizeMultiplier(grade);
            if (!sheen) sheen = Resources.Load<Material>("ZooGradeSheen");
            if (!sheen || !sheen.shader || !sheen.shader.isSupported) return;

            Color tint = ZooGrades.ColorFor(grade);
            tint.a = .64f + .12f * (grade - ZooRarity.Uncommon);
            var block = new MaterialPropertyBlock();
            block.SetColor(Tint, tint);
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.sharedMesh || skin.sharedMesh.subMeshCount != 1) continue;
                var slots = skin.sharedMaterials;
                int index = slots.Length;
                Array.Resize(ref slots, index + 1);
                slots[index] = sheen;
                skin.sharedMaterials = slots;
                skin.SetPropertyBlock(block, index);
            }
        }
    }
}
