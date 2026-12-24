using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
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

        // The name stays plain text. Reserve a leading slot only while this label
        // represents an individual, including when the same card is reused for a facility.
        internal static void ShowSex(UnityEngine.UI.Text label, bool? female)
        {
            const string key = "Animal sex";
            var child = label.transform.Find(key);
            if (!child && !female.HasValue) return;
            ZooGlyph glyph;
            if (!child)
            {
                var go = new GameObject(key, typeof(RectTransform));
                go.SetActive(false);
                go.transform.SetParent(label.transform, false);
                glyph = go.AddComponent<ZooGlyph>();
                glyph.raycastTarget = false;
                glyph.rectTransform.anchorMin = glyph.rectTransform.anchorMax = new Vector2(0, .5f);
                glyph.rectTransform.sizeDelta = Vector2.one * Mathf.Clamp(label.fontSize + 1, 17, 29);
            }
            else glyph = child.GetComponent<ZooGlyph>();

            var rect = label.rectTransform;
            float size = glyph.rectTransform.sizeDelta.x;
            if (glyph.gameObject.activeSelf != female.HasValue)
            {
                rect.offsetMin += Vector2.right * ((size + 3) * (female.HasValue ? 1 : -1));
                glyph.gameObject.SetActive(female.HasValue);
            }
            if (!female.HasValue) return;
            var symbol = female.Value ? ZooIcon.Female : ZooIcon.Male;
            if (glyph.icon != symbol) { glyph.icon = symbol; glyph.SetVerticesDirty(); }
            bool dark = label.color.grayscale > .65f;
            glyph.color = female.Value
                ? dark ? new Color32(255, 166, 203, 255) : new Color32(184, 40, 100, 255)
                : dark ? new Color32(126, 212, 255, 255) : new Color32(26, 96, 174, 255);
            float left = label.alignment == TextAnchor.MiddleCenter
                ? Mathf.Max(0, (rect.rect.width - label.preferredWidth) * .5f) : 0;
            glyph.rectTransform.anchoredPosition = new Vector2(left - size * .5f - 3, 0);
        }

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
        static ZooMapView parked;
        static EventSystem parkInput;
        static HuntingCameraController parkCamera;
        static GameObject[] hiddenRoots;
        internal static void RequestDestination(int variant) => destination = variant;
        internal static int TakeDestination(int fallback)
        {
            int value = destination ?? fallback;
            destination = null;
            return value;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDestination()
        {
            destination = null;
            parked = null;
            parkInput = null;
            parkCamera = null;
            hiddenRoots = null;
            SceneManager.sceneLoaded -= ActivateField;
        }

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

        // Retain the running park, including visitors between stops and their purchase passes.
        // The field owns rendering, input and physics until it is unloaded.
        internal static bool Depart(ZooMapView park)
        {
            if (parked || !park || SceneManager.GetSceneByPath(Field).isLoaded ||
                SceneManager.GetSceneByPath(HuntLoadingScene.Path).isLoaded ||
                !Application.CanStreamedLevelBeLoaded(Field)) return false;
            var loading = ZooSceneLoader.Load(HuntLoadingScene.Path);
            if (loading == null) return false;
            parked = park;
            // Block both UI and the map's direct keyboard/touch input from the first frame.
            var input = EventSystem.current;
            if (input && input.gameObject.scene == park.gameObject.scene)
            {
                parkInput = input;
                input.enabled = false;
            }
            if (park.TryGetComponent<HuntingCameraController>(out var camera) && camera.enabled)
            {
                parkCamera = camera;
                camera.enabled = false;
            }
            loading.completed += BeginTransfer;
            return true;
        }

        static void BeginTransfer(AsyncOperation _)
        {
            var scene = SceneManager.GetSceneByPath(HuntLoadingScene.Path);
            var cover = ZooSceneLoader.Root<HuntLoadingScene>(scene);
            if (!parked || !cover || !cover.Ready || !SceneManager.SetActiveScene(scene))
            {
                RestorePark();
                if (scene.isLoaded && SceneManager.sceneCount > 1) SceneManager.UnloadSceneAsync(scene);
                return;
            }
            // The park is suspended by HuntingSession.Awake. The loading scene
            // remains alive through that handoff and owns the coroutine.
            cover.StartCoroutine(Transfer(cover));
        }

        static IEnumerator Transfer(HuntLoadingScene cover)
        {
            yield return null;
            var operation = parked ? OpenField() : null;
            while (operation != null && !operation.isDone)
            {
                cover.Report(operation.progress);
                yield return null;
            }
            SceneManager.sceneLoaded -= ActivateField;
            var field = SceneManager.GetSceneByPath(Field);
            if (field.isLoaded && hiddenRoots != null)
            {
                cover.Report(1);
                yield return null;
            }
            else
            {
                // A missing field or missing HuntingSession must never strand the park.
                if (field.isLoaded) SceneManager.UnloadSceneAsync(field);
                RestorePark();
            }
            var scene = cover.gameObject.scene;
            if (scene.isLoaded && SceneManager.sceneCount > 1) SceneManager.UnloadSceneAsync(scene);
            if (cover) cover.gameObject.SetActive(false);
        }

        static AsyncOperation OpenField()
        {
            SceneManager.sceneLoaded += ActivateField;
            var operation = ZooSceneLoader.Load(Field);
            if (operation == null) SceneManager.sceneLoaded -= ActivateField;
            return operation;
        }

        static void ActivateField(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Field) return;
            SceneManager.sceneLoaded -= ActivateField;
            // Start creates additional HUD roots and configures the scene's lighting.
            SceneManager.SetActiveScene(scene);
        }

        internal static ZooMapView ParkForHunt(Scene field)
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(HuntingSession.ArchivePathOverrideForValidation)) return null;
#endif
            if (!parked || field.path != Field || !parked.gameObject.scene.isLoaded) return null;
            if (hiddenRoots == null)
            {
                hiddenRoots = Array.FindAll(parked.gameObject.scene.GetRootGameObjects(), root => root.activeSelf);
                foreach (var root in hiddenRoots) root.SetActive(false);
            }
            return parked;
        }

        internal static bool LeaveField(Scene field, bool restart)
        {
            if (!parked || !parked.gameObject.scene.isLoaded || !field.isLoaded || field.path != Field) return false;
            var operation = SceneManager.UnloadSceneAsync(field);
            if (operation == null) return false;
            operation.completed += _ =>
            {
                if (!parked) return;
                if (restart && OpenField() != null) return;
                RestorePark();
            };
            return true;
        }

        static void RestorePark()
        {
            var park = parked;
            parked = null;
            destination = null;
            if (!park) return;
            SceneManager.SetActiveScene(park.gameObject.scene);
            if (parkInput) parkInput.enabled = true;
            if (parkCamera) parkCamera.enabled = true;
            parkInput = null;
            parkCamera = null;
            if (hiddenRoots != null)
                foreach (var root in hiddenRoots) if (root) root.SetActive(true);
            hiddenRoots = null;
            park.ResumeFromHunt();
        }

        internal static bool Load(string scene, LoadSceneMode mode = LoadSceneMode.Single)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene)) return false;
            try { return SceneManager.LoadSceneAsync(scene, mode) != null; }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is UnityException)
            {
                Debug.LogError("Scene change failed: " + error.Message);
                return false;
            }
        }
    }
}
