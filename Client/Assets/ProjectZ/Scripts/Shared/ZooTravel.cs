using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    public static class ZooPortraits
    {
        static readonly string[] AtlasOrder = { "Rabbit", "Gazelle", "Zebra", "Cheetah", "Elephant", "Rhino", "Fox", "Raccoon", "Hog", "Wolf", "Reindeer", "Hippo", "Penguin", "SeaLion", "Walrus" };
        // Each column in the portrait textures belongs to a model, independent of encounter rarity.
        static readonly string[] Additional = {
            "ArcticFox", "Ox", "PolarBear", "SnowOwl", "SnowWeasel", "Buffalo",
            "Chick", "Cow", "Donkey", "Duck", "Hen", "Pig",
            "Rooster", "Sheep", "Crow", "Eagle", "Hornbill", "Owl",
            "Snake", "Cat", "Dog", "Dove", "Goldfish", "Mouse",
            "Parrot", "Pigeon", "Tortoise", "Flamingo", "Hyena", "Ostrich",
        };
        static Texture2D atlas, additionalAtlas;
        public static string English(string key) => key switch
        {
            "ArcticFox" => "Arctic Fox", "PolarBear" => "Polar Bear", "SnowWeasel" => "Snow Weasel",
            "SnowOwl" => "Snowy Owl", "SeaLion" => "Sea Lion", _ => key
        };

        public static int Number(string key)
        {
            int index = Array.IndexOf(AtlasOrder, key);
            if (index >= 0) return index + 1;
            index = Array.IndexOf(Additional, key);
            return index < 0 ? 0 : AtlasOrder.Length + index + 1;
        }

        internal static void Set(UnityEngine.UI.RawImage image, string model, Texture2D fallback = null)
        {
            int i = Array.IndexOf(AtlasOrder, model);
            if (i < 0)
            {
                int tileIndex = Array.IndexOf(Additional, model);
                if (tileIndex >= 0)
                {
                    if (!additionalAtlas) additionalAtlas = Resources.Load<Texture2D>("ZooPortraitsExtra");
                    image.texture = additionalAtlas;
                    image.uvRect = new Rect(tileIndex % 6 / 6f, (4 - tileIndex / 6) / 5f, 1f/6, 1f/5);
                    return;
                }
            }
            if (!atlas) atlas = Resources.Load<Texture2D>("ZooPortraits");
            bool tile = i >= 0 && atlas && (i != 0 || !fallback);
            image.texture = tile ? atlas : fallback;
            image.uvRect = tile ? new Rect(i % 4 * .25f, (3 - i / 4) * .25f, .25f, .25f) : new Rect(0,0,1,1);
        }
    }

    internal static class ZooTravel
    {
        internal const string Zoo = "Assets/ProjectZ/Scenes/ZooMain.unity";
        internal const string Field = "Assets/ProjectZ/Scenes/HuntingGround.unity";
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
        internal static string SampleFolder => UnityEditor.SessionState.GetString("ProjectZ.ParkSample.Folder", "");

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
                if (SampleFolder.Length>0) return Path.Combine(SampleFolder,"ZooMain.json");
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
                if (SampleFolder.Length>0) return Path.Combine(SampleFolder,"HuntingCaptures.json");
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
