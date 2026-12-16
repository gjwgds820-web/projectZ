using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    internal static class ZooPortraits
    {
        static readonly string[] AtlasOrder = { "Rabbit", "Gazelle", "Zebra", "Cheetah", "Elephant", "Rhino", "Fox", "Raccoon", "Hog", "Wolf", "Reindeer", "Hippo", "Penguin", "SeaLion", "Walrus" };
        static Texture2D atlas;

        internal static void Set(UnityEngine.UI.RawImage image, string model, Texture2D fallback = null)
        {
            int i = Array.IndexOf(AtlasOrder, model);
            if (!atlas) atlas = Resources.Load<Texture2D>("ZooPortraits");
            bool tile = i >= 0 && atlas && (i != 0 || !fallback);
            image.texture = tile ? atlas : fallback;
            image.uvRect = tile ? new Rect(i % 4 * .25f, (3 - i / 4) * .25f, .25f, .25f) : new Rect(0,0,1,1);
        }
    }

    internal static class ZooTravel
    {
        internal const string Zoo = "Assets/ProjectZ/MapEdit/Scene/ZooMain.unity";
        internal const string Field = "Assets/ProjectZ/MapEdit/Scene/HuntingGround.unity";
        static int? destination;
        internal static void RequestDestination(int variant) => destination = variant;
        internal static int TakeDestination(int fallback)
        {
            int value = destination ?? fallback;
            destination = null;
            return value;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDestination() => destination = null;

#if UNITY_EDITOR
        // A reused process ID must not reopen a previous batch run's park or returns.
        internal static string CheckFile(string name)
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            return Path.Combine(Application.temporaryCachePath,
                $"ZooCheck-{process.Id}-{process.StartTime.ToUniversalTime().Ticks}", name);
        }
#endif

        internal static string ParkPath
        {
            get
            {
#if UNITY_EDITOR
                if (Application.isBatchMode) return CheckFile("ZooMain.json");
#endif
                return ZooStore.SavePath;
            }
        }

        internal static string ArchivePath
        {
            get
            {
#if UNITY_EDITOR
                if (!string.IsNullOrEmpty(HuntingSession.ArchivePathOverrideForValidation))
                    return HuntingSession.ArchivePathOverrideForValidation;
                if (Application.isBatchMode) return CheckFile("HuntingCaptures.json");
#endif
                return Path.Combine(Application.persistentDataPath, "ProjectZ", "HuntingCaptures.json");
            }
        }

        internal static bool Load(string scene)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene)) return false;
            try { return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single) != null; }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is UnityException)
            {
                Debug.LogError("Scene change failed: " + error.Message);
                return false;
            }
        }
    }
}
