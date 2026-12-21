using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectZ.MapEdit.Editor
{
    // Sentis ships its GPU operators in Resources, even when the player has no inference code.
    // Scope the rules to the audited package version. Never change package sources or scene shaders.
    internal sealed class ProjectZAndroidShaders : IPreprocessBuildWithReport, IFilterBuildAssemblies,
        IPreprocessComputeShaders, IPreprocessShaders, IPostprocessBuildWithReport
    {
        const string Root = "Packages/com.unity.ai.inference/Runtime/Core/Resources/Sentis/";
        const string Conv = Root + "ComputeShaders/ConvGeneric.compute";
        const string Group = "GROUP_OC_PER_GROUP_LT_ANYVARIANTS";
        static bool android, unusedPixelOps;
        static int skippedGroups, skippedPixels;
        public int callbackOrder => 1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            android = report.summary.platform == BuildTarget.Android &&
                UnityEditor.PackageManager.PackageInfo.FindForAssetPath(Conv)?.version == "2.6.1";
            unusedPixelOps = false;
            skippedGroups = skippedPixels = 0;
        }

        // Check the actual player assemblies (including Android-only code) before shader compilation.
        // Do not remove assemblies. An unknown dependency must keep the complete pixel backend.
        public string[] OnFilterAssemblies(BuildOptions options, string[] assemblies)
        {
            if (!android) return assemblies;
            unusedPixelOps = false;
            try
            {
                unusedPixelOps = assemblies.Length > 0 &&
                    !AssetDatabase.GetAllAssetPaths().Any(IsModel) && !assemblies.Any(UsesInference);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Project Z] Sentis 의존성 확인 실패. 픽셀 셰이더를 모두 유지합니다.\n" + e.Message);
            }
            Debug.Log($"[Project Z] Android Sentis pixel operators unused = {unusedPixelOps}");
            return assemblies;
        }

        static bool IsModel(string path) =>
            path.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".sentis", StringComparison.OrdinalIgnoreCase);

        static bool UsesInference(string path)
        {
            const string runtime = "Unity.InferenceEngine";
            if (Path.GetFileNameWithoutExtension(path).StartsWith(runtime, StringComparison.Ordinal)) return false;
            using var module = ModuleDefinition.ReadModule(path);
            return module.AssemblyReferences.Any(a => a.Name == runtime);
        }

        public void OnProcessComputeShader(ComputeShader shader, string kernel, IList<ShaderCompilerData> variants)
        {
            if (!android || !BuildPipeline.isBuildingPlayer || shader.name != "ConvGeneric" ||
                AssetDatabase.GetAssetPath(shader) != Conv) return;
            switch (kernel)
            {
                case "Conv1D_OutTransposed_4eoc_4esp":
                case "Conv1DComplex_OutTransposed_4eoc_4esp":
                case "Conv1D_Scaled_OutTransposed_4eoc_4esp":
                case "Conv1D_Scaled_Complex_OutTransposed_4eoc_4esp":
                case "Conv1D_OutTransposedDouble_4eoc_4esp":
                    break;
                default: return;
            }

            // These five transpose kernels output 16 x 4 channels. The divider-1 grouped path
            // requires NON_UNIFORM_CONVGROUP_PER_OC, which does not support TRANSPOSE_OUTPUT.
            // Both the ungrouped STFT path and the matching divider-64 variant remain valid.
            var unsupported = shader.keywordSpace.FindKeyword(Group);
            if (!unsupported.isValid) return;
            for (int i = variants.Count - 1; i >= 0; --i)
            {
                if (!variants[i].shaderKeywordSet.IsEnabled(unsupported)) continue;
                variants.RemoveAt(i);
                skippedGroups++;
            }
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (!android || !unusedPixelOps || !BuildPipeline.isBuildingPlayer) return;
            const string prefix = "Hidden/Sentis/";
            switch (shader.name)
            {
                case prefix + "ConvTranspose":
                case prefix + "GridSample":
                case prefix + "Pad":
                case prefix + "ScatterElements":
                case prefix + "ScatterND":
                case prefix + "SliceSet":
                    break;
                default: return;
            }
            if (AssetDatabase.GetAssetPath(shader) != Root + "PixelShaders/" + shader.name.Substring(prefix.Length) + ".shader") return;
            skippedPixels += variants.Count;
            variants.Clear();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (android)
                Debug.Log($"[Project Z] Android Sentis variants skipped: unsupported compute {skippedGroups}, unused pixel backend {skippedPixels}");
            android = unusedPixelOps = false;
        }
    }
}
