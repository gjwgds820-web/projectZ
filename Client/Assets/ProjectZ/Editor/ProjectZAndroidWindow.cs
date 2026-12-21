using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using static ProjectZ.MapEdit.Editor.ProjectZAndroidBuild;

namespace ProjectZ.MapEdit.Editor
{
    internal sealed class ProjectZAndroidWindow : EditorWindow
    {
        const string Title = "Android 테스트 APK";
        const string Menu = "Project Z/Build/" + Title;
        const string Pending = "ProjectZ.AndroidBuild.Pending";
        static string Prefs => "ProjectZ.AndroidBuild." + Hash128.Compute(Application.dataPath) + ".";
        static bool Android => EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
        static bool Busy => EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating ||
                            EditorApplication.isCompiling || BuildPipeline.isBuildingPlayer;

        [SerializeField] string fileName, appName, version;
        [SerializeField] int code;
        [SerializeField] bool initialized, requested;
        bool resumed;
        bool Queued
        {
            get => requested && SessionState.GetBool(Pending, false);
            set { requested = value; SessionState.SetBool(Pending, value); }
        }

        [MenuItem("Project Z/Build/빌드 폴더 열기", false, 2)]
        static void OpenFolder()
        {
            Directory.CreateDirectory(Folder);
            EditorUtility.OpenWithDefaultApp(Folder);
        }

        [MenuItem(Menu, true)]
        static bool CanOpen() => !Busy;

        [MenuItem(Menu, false, 1)]
        static void Open()
        {
            var window = GetWindow<ProjectZAndroidWindow>(true, Title, true);
            window.minSize = window.maxSize = new Vector2(492, 314);
        }

        void OnEnable()
        {
            // Survive a target switch, but never inherit another window's or a previous session's request.
            resumed = Queued;
            if (initialized) return;
            initialized = true;
            appName = EditorPrefs.GetString(Prefs + "Title", "Project Z");
            version = EditorPrefs.GetString(Prefs + "Version", "0.1.2");
            code = Math.Max(PlayerSettings.Android.bundleVersionCode, EditorPrefs.GetInt(Prefs + "Code", 2)) + 1;
            fileName = SuggestedName();
        }

        string SuggestedName() => $"ProjectZ-{version.Trim()}-TEST-{code}";

        void OnGUI()
        {
            var previousWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 98;
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(16,16,12,12) }))
            {
                GUILayout.Label("Project Z   /   Android 테스트", EditorStyles.boldLabel);
                GUILayout.Label("가로 화면    ·    ARM64    ·    다이아 테스트 충전    ·    " + PackageId, EditorStyles.miniLabel);
                GUILayout.Space(10);
                string error;
                using (new EditorGUI.DisabledScope(Queued || Busy))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        fileName = EditorGUILayout.TextField("빌드 파일명", fileName);
                        if (GUILayout.Button("자동 이름", GUILayout.Width(78)))
                        {
                            GUI.FocusControl(null);
                            fileName = SuggestedName();
                        }
                    }
                    appName = EditorGUILayout.TextField("앱 표시 이름", appName);
                    bool auto = fileName == SuggestedName();
                    version = EditorGUILayout.TextField("버전", version);
                    code = EditorGUILayout.IntField("버전 코드", code);
                    if (auto) fileName = SuggestedName();
                    error = Validate(fileName, appName, version, code);
                }
                GUILayout.Space(9);
                GUILayout.Label("저장 위치", EditorStyles.boldLabel);
                EditorGUILayout.SelectableLabel("Builds/Android/" + FileStem(fileName) + ".apk",
                    EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
                else if (Queued) EditorGUILayout.HelpBox("Android 전환이 끝나면 빌드합니다. 창을 닫으면 예약이 취소됩니다.", MessageType.Info);
                else if (!Android) EditorGUILayout.HelpBox("처음 Android로 전환할 때 에셋을 다시 가져오는 데 시간이 걸릴 수 있습니다.", MessageType.Info);
                else if (File.Exists(OutputPath(fileName))) EditorGUILayout.HelpBox("같은 이름의 APK가 있습니다. 빌드 전에 덮어쓸지 확인합니다.", MessageType.Warning);
                else EditorGUILayout.HelpBox("버전 코드는 빌드 성공 후 다음 빌드에서 1 증가합니다.", MessageType.Info);
                GUILayout.FlexibleSpace();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("취소", GUILayout.Width(92), GUILayout.Height(30))) Close();
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(error != null || Queued || Busy))
                        if (GUILayout.Button(Android ? "APK 빌드" : "Android 전환 후 빌드", GUILayout.Width(188), GUILayout.Height(30)))
                            EditorApplication.delayCall += StartBuild;
                }
            }
            EditorGUIUtility.labelWidth = previousWidth;
        }

        void StartBuild()
        {
            if (!this || Queued || Busy) return;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                EditorUtility.DisplayDialog(Title, "Unity Hub에서 Android Build Support와 SDK, NDK, OpenJDK를 설치하세요.", "확인");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Android) { RunBuild(); return; }

            // The switch reloads editor assemblies. Only resume while this utility window is still open.
            resumed = false;
            Queued = true;
            try
            {
                if (EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android)) return;
                Queued = false;
                EditorUtility.DisplayDialog(Title, "Android 전환을 완료하지 못했습니다. Console을 확인하세요.", "확인");
            }
            catch (Exception e) { Queued = false; Failed(e); }
        }

        void OnDestroy() => Queued = false;

        void Update()
        {
            if (!resumed || !Queued || Busy || !Android) return;
            resumed = false;
            Queued = false;
            RunBuild();
        }

        void RunBuild()
        {
            try
            {
                string path = OutputPath(fileName);
                if (File.Exists(path) && !EditorUtility.DisplayDialog(Title,
                    "기존 APK를 덮어쓸까요?\n\n" + path, "덮어쓰기", "취소")) return;
                var report = Build(fileName, appName, version, code, out bool savedReport);
                var summary = report.summary;
                if (summary.result == BuildResult.Cancelled) return;
                if (summary.result != BuildResult.Succeeded)
                {
                    EditorUtility.DisplayDialog(Title, $"빌드에 실패했습니다. 오류 {summary.totalErrors}건\nConsole에서 자세한 내용을 확인하세요.", "확인");
                    return;
                }
                EditorPrefs.SetString(Prefs + "Title", appName.Trim());
                EditorPrefs.SetString(Prefs + "Version", version.Trim());
                EditorPrefs.SetInt(Prefs + "Code", code);
                string result = $"{Path.GetFileName(path)}\n{new FileInfo(path).Length / 1048576d:N1} MiB    ·    경고 {summary.totalWarnings}건";
                result += savedReport ? "\n\n에셋 용량 보고서를 Reports 폴더에 저장했습니다." :
                    "\n\n이번 용량 보고서를 저장하지 못했습니다. Console을 확인하세요.";
                if (EditorUtility.DisplayDialog("APK 빌드 완료", result, "파일 보기", "닫기"))
                    EditorUtility.RevealInFinder(path);
                Close();
            }
            catch (Exception e) { Failed(e); }
        }

        static void Failed(Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog(Title, "빌드 중 오류가 발생했습니다.\n\n" + e.Message, "확인");
        }
    }
}
