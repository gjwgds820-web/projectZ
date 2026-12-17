using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class ProjectZAccountReset
    {
        const string Menu = "ProjectZ/계정 초기화…";
        const string Title = "Project Z 계정 초기화";

        [MenuItem(Menu, true)]
        static bool CanReset() => !Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating && !BuildPipeline.isBuildingPlayer;

        [MenuItem(Menu, false, 2000)]
        static void ResetAccount()
        {
            if (!CanReset()) return;
            string backup = Path.Combine(Application.persistentDataPath, "ProjectZ-Backups",
                DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                var files = ProgressFiles(ZooStore.SavePath);
                if (files.Length == 0)
                {
                    EditorUtility.DisplayDialog(Title, "이 기기에 초기화할 Project Z 진행 기록이 없습니다.", "확인");
                    return;
                }
                if (!EditorUtility.DisplayDialog(Title,
                    "로컬 계정을 처음부터 시작할까요?\n\n동물원, 동물, 골드, 직원, 구매·배치한 건물, 사냥 기록과 게임 내 시간을 모두 초기화합니다.\n\n" +
                    "현재 진행 기록과 복구 파일을 이 폴더에 보관합니다.\n" + backup,
                    "백업 후 초기화", "취소") || !CanReset()) return;

                Archive(files, backup);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorUtility.DisplayDialog(Title, "초기화하지 못했습니다. 게임을 실행하기 전에 콘솔과 백업 경로를 확인해 주세요.\n\n" +
                    error.Message + "\n\n" + backup, "확인");
                return;
            }

            Debug.Log("Project Z 계정 초기화 완료. 기존 기록 보관 위치\n" + backup);
            if (EditorUtility.DisplayDialog(Title, "다음 실행부터 새 계정으로 시작합니다.\n\n백업 위치\n" + backup,
                "백업 폴더 보기", "닫기")) EditorUtility.RevealInFinder(backup);
        }

        // The zoo reads .bak even without a primary. The capture archive does
        // the same for .backup and would immediately import old animals again.
        static string[] ProgressFiles(string zoo)
        {
            string captures = Path.Combine(Path.GetDirectoryName(zoo), "HuntingCaptures.json");
            string[] known = { captures, captures + ".backup", captures + ".tmp",
                zoo, zoo + ".bak", zoo + ".tmp", zoo + ".damaged" };
            return known.Where(File.Exists).ToArray();
        }

        static void Archive(string[] paths, string backup)
        {
            Directory.CreateDirectory(backup);
            string Destination(string path) => Path.Combine(backup, Path.GetFileName(path));
            int moved = 0;
            try
            {
                for (; moved < paths.Length; ++moved) File.Move(paths[moved], Destination(paths[moved]));
            }
            catch (Exception failure)
            {
                var errors = new List<Exception> { failure };
                while (moved > 0)
                {
                    string path = paths[--moved];
                    try { File.Move(Destination(path), path); }
                    catch (Exception rollback) { errors.Add(rollback); }
                }
                if (errors.Count > 1) throw new AggregateException("일부 파일의 복원에 실패했습니다.", errors);
                throw;
            }
        }

        // This batch entry point only operates on a newly created test fixture.
        public static void Check()
        {
            string root = Path.Combine(Application.temporaryCachePath, "ProjectZAccountTest-" + Guid.NewGuid().ToString("N"));
            string zoo = Path.Combine(root, "ZooMain.v1.json");
            string backup = Path.Combine(root, "Backup");
            string unrelated = Path.Combine(root, "Settings.json");
            string[] expected = { "ZooMain.v1.json", "ZooMain.v1.json.bak", "ZooMain.v1.json.tmp",
                "ZooMain.v1.json.damaged", "HuntingCaptures.json", "HuntingCaptures.json.backup", "HuntingCaptures.json.tmp" };
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(unrelated, "keep");
                if (ProgressFiles(zoo).Length != 0) throw new InvalidOperationException("Unexpected account files");
                foreach (string name in expected) File.WriteAllText(Path.Combine(root, name), name);
                var files = ProgressFiles(zoo);
                if (files.Length != expected.Length) throw new InvalidOperationException("Missing recovery file");

                // A deterministic failure after several moves must leave all originals in place.
                Directory.CreateDirectory(backup);
                string conflict = Path.Combine(backup, Path.GetFileName(zoo));
                File.WriteAllText(conflict, "older");
                try { Archive(files, backup); throw new InvalidOperationException("Overwrote an existing backup"); }
                catch (IOException) { }
                if (File.ReadAllText(conflict) != "older" || expected.Any(n => File.ReadAllText(Path.Combine(root, n)) != n))
                    throw new InvalidOperationException("Incomplete account rollback");
                File.Delete(conflict);
                Archive(ProgressFiles(zoo), backup);
                if (ProgressFiles(zoo).Length != 0 || File.ReadAllText(unrelated) != "keep" ||
                    expected.Any(n => File.ReadAllText(Path.Combine(backup, n)) != n))
                    throw new InvalidOperationException("Incorrect account backup");
                Debug.Log("ZL_ACCOUNT_RESET PASS | isolated archive, recovery files, unrelated settings and rollback");
            }
            finally
            {
                foreach (string name in expected)
                {
                    File.Delete(Path.Combine(root, name));
                    File.Delete(Path.Combine(backup, name));
                }
                File.Delete(unrelated);
                if (Directory.Exists(backup)) Directory.Delete(backup);
                Directory.Delete(root);
            }
        }
    }
}
