using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    internal static class ProjectZAndroidBuild
    {
        internal const string PackageId = "com.projectz.zoo";
        internal static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Android"));
        static readonly string[] Scenes =
        {
            ZooMainChecks.ScenePath,
            "Assets/ProjectZ/Scenes/HuntingGround.unity",
            ZooShopScene.Path,
            ZooOfficeScene.Path,
            HuntLoadingScene.Path
        };

        internal static string FileStem(string name)
        {
            name = (name ?? "").Trim();
            return name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        }

        internal static string Validate(string name, string title, string version, int code)
        {
            var stem = FileStem(name);
            if (string.IsNullOrWhiteSpace(stem) || stem.Length > 100 || stem.EndsWith(".") || stem.EndsWith(" ") ||
                stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || stem.IndexOfAny("\\/:*?\"<>|".ToCharArray()) >= 0)
                return "폴더 경로 없이 유효한 파일명을 100자 이내로 입력하세요.";
            var first = stem.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (first == "CON" || first == "PRN" || first == "AUX" || first == "NUL" ||
                (first.Length == 4 && (first.StartsWith("COM") || first.StartsWith("LPT")) && char.IsDigit(first[3])))
                return "Windows에서 예약한 파일명입니다. 다른 이름을 사용하세요.";
            if (string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl))
                return "휴대폰에 표시할 앱 이름을 입력하세요.";
            if (string.IsNullOrWhiteSpace(version) || version.Any(char.IsControl))
                return "앱 버전을 입력하세요.";
            if (code < 1 || code > 2100000000) return "버전 코드는 1부터 2100000000까지 입력할 수 있습니다.";
            return null;
        }

        internal static string OutputPath(string name) => Path.Combine(Folder, FileStem(name) + ".apk");

        internal static BuildReport Build(string name, string title, string version, int code, out bool savedReport)
        {
            savedReport = false;
            var error = Validate(name, title, version, code);
            if (error != null) throw new ArgumentException(error);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new InvalidOperationException("Android 플랫폼 전환을 완료한 뒤 다시 시도하세요.");
            foreach (var scene in Scenes)
                if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(scene))
                    throw new FileNotFoundException("빌드에 필요한 씬을 찾을 수 없습니다. " + scene);
            Directory.CreateDirectory(Folder);
            var path = OutputPath(name);
            var android = NamedBuildTarget.Android;
            var product = PlayerSettings.productName;
            var id = PlayerSettings.GetApplicationIdentifier(android);
            var oldVersion = PlayerSettings.bundleVersion;
            var oldCode = PlayerSettings.Android.bundleVersionCode;
            var customKey = PlayerSettings.Android.useCustomKeystore;
            var backend = PlayerSettings.GetScriptingBackend(android);
            var arch = PlayerSettings.Android.targetArchitectures;
            var split = PlayerSettings.Android.splitApplicationBinary;
            var perCpu = PlayerSettings.Android.buildApkPerCpuArchitecture;
            var orientation = PlayerSettings.defaultInterfaceOrientation;
            var left = PlayerSettings.allowedAutorotateToLandscapeLeft;
            var right = PlayerSettings.allowedAutorotateToLandscapeRight;
            var portrait = PlayerSettings.allowedAutorotateToPortrait;
            var inverted = PlayerSettings.allowedAutorotateToPortraitUpsideDown;
            var bundle = EditorUserBuildSettings.buildAppBundle;
            var export = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            var development = EditorUserBuildSettings.development;
#if UNITY_ANDROID
            var symbols = UnityEditor.Android.UserBuildSettings.DebugSymbols.level;
#endif
            BuildReport report;
            try
            {
                PlayerSettings.productName = title.Trim();
                PlayerSettings.SetApplicationIdentifier(android, PackageId);
                PlayerSettings.bundleVersion = version.Trim();
                PlayerSettings.Android.bundleVersionCode = code;
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.Android.splitApplicationBinary = false;
                PlayerSettings.Android.buildApkPerCpuArchitecture = false;
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
                PlayerSettings.allowedAutorotateToLandscapeLeft = true;
                PlayerSettings.allowedAutorotateToLandscapeRight = true;
                PlayerSettings.allowedAutorotateToPortrait = false;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                EditorUserBuildSettings.development = false;
#if UNITY_ANDROID
                UnityEditor.Android.UserBuildSettings.DebugSymbols.level = Unity.Android.Types.DebugSymbolLevel.Full;
#endif
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    target = BuildTarget.Android,
                    scenes = Scenes,
                    locationPathName = path,
                    extraScriptingDefines = new[] { "PROJECTZ_TEST_TOPUPS" },
                    options = BuildOptions.CompressWithLz4HC | BuildOptions.DetailedBuildReport
                });
            }
            finally
            {
#if UNITY_ANDROID
                UnityEditor.Android.UserBuildSettings.DebugSymbols.level = symbols;
#endif
                EditorUserBuildSettings.development = development;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = export;
                EditorUserBuildSettings.buildAppBundle = bundle;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = inverted;
                PlayerSettings.allowedAutorotateToPortrait = portrait;
                PlayerSettings.allowedAutorotateToLandscapeRight = right;
                PlayerSettings.allowedAutorotateToLandscapeLeft = left;
                PlayerSettings.defaultInterfaceOrientation = orientation;
                PlayerSettings.Android.buildApkPerCpuArchitecture = perCpu;
                PlayerSettings.Android.splitApplicationBinary = split;
                PlayerSettings.Android.targetArchitectures = arch;
                PlayerSettings.SetScriptingBackend(android, backend);
                PlayerSettings.Android.useCustomKeystore = customKey;
                PlayerSettings.Android.bundleVersionCode = oldCode;
                PlayerSettings.bundleVersion = oldVersion;
                PlayerSettings.SetApplicationIdentifier(android, id);
                PlayerSettings.productName = product;
            }

            if (report == null) throw new InvalidOperationException("Unity 빌드 결과가 없습니다. Console을 확인하세요.");
            if (report.summary.result == BuildResult.Succeeded)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("APK 결과 파일이 없습니다.", path);
                try { WriteReport(report, path); savedReport = true; }
                catch (Exception e) { Debug.LogWarning("[Project Z] APK 생성 완료. 용량 보고서 저장 실패\n" + e.Message); }
            }
            return report;
        }

        internal static string ReportPath(string apk) =>
            Path.Combine(Folder, "Reports", Path.GetFileNameWithoutExtension(apk) + ".txt");

        static void WriteReport(BuildReport report, string path)
        {
            // PackedAssetInfo reports serialized bytes, not each file's share of the compressed APK.
            var totals = new Dictionary<string, ulong>(StringComparer.Ordinal);
            foreach (var archive in report.packedAssets)
            foreach (var item in archive.contents)
            {
                var key = item.sourceAssetPath;
                if (string.IsNullOrEmpty(key)) key = "(원본 경로 없음)";
                totals.TryGetValue(key, out var bytes);
                totals[key] = bytes + item.packedSize;
            }
            var output = ReportPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            using var writer = new StreamWriter(output, false, new UTF8Encoding(true));
            writer.WriteLine($"{Path.GetFileName(path)}   {new FileInfo(path).Length:N0} bytes   {DateTime.Now:yyyy-MM-dd HH:mm}");
            writer.WriteLine(string.Join("\n", Scenes));
            writer.WriteLine("\nUnity가 패킹한 에셋의 압축 전 크기를 원본 경로별로 합산했습니다.");
            writer.WriteLine("이 목록은 실제 APK 압축 용량이나 삭제 가능 여부를 뜻하지 않습니다.");
            writer.WriteLine("\n크기(bytes)\t원본 경로");
            foreach (var pair in totals.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal))
                writer.WriteLine($"{pair.Value}\t{pair.Key}");

            var streaming = Application.streamingAssetsPath;
            if (!Directory.Exists(streaming)) return;
            writer.WriteLine("\nStreamingAssets 원본 파일 크기(bytes)");
            foreach (var file in Directory.EnumerateFiles(streaming, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                writer.WriteLine($"{new FileInfo(file).Length}\tAssets/StreamingAssets/{file.Substring(streaming.Length + 1).Replace('\\', '/')}");
            }
        }
    }
}
