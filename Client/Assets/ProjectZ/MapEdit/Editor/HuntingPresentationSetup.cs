using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingPresentationSetup
    {
        [MenuItem("ProjectZ/Hunting/Update Animations and Day-Night Slider")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            if (SceneManager.GetActiveScene().path != "Assets/ProjectZ/MapEdit/Scene/HuntingGround.unity")
                throw new InvalidOperationException("Open HuntingGround first.");
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>("Assets/ProjectZ/MapEdit/Wildlife/WildlifeCatalog.asset");
            foreach (var binding in catalog.bindings)
            {
                var clips = binding.prefab.GetComponentInChildren<Animator>().runtimeAnimatorController.animationClips;
                bool marine = binding.key == "Penguin" || binding.key == "SeaLion" || binding.key == "Walrus";
                binding.controller = HuntingWildlifeSetup.CreateController(binding.key, clips, marine);
            }
            EditorUtility.SetDirty(catalog);
            var cycle = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightCycle>();
            if (cycle == null) throw new InvalidOperationException("HuntingDayNightCycle is missing.");
            var ui = UnityEngine.Object.FindFirstObjectByType<HuntingDayNightUI>();
            if (ui == null)
            {
                var root = new GameObject("HuntingHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                Undo.RegisterCreatedObjectUndo(root, "Add day-night slider");
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;
                var safe = Rect("SafeArea", root.transform);
                safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one;
                safe.offsetMin = safe.offsetMax = Vector2.zero;
                var panel = Rect("DayNight", safe);
                panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
                panel.anchoredPosition = new Vector2(-20, -20); panel.sizeDelta = new Vector2(244, 62);
                panel.gameObject.AddComponent<Image>().color = new Color(.04f, .07f, .10f, .78f);
                var trackArea = Rect("Slider", panel);
                trackArea.anchorMin = trackArea.anchorMax = new Vector2(.5f, .5f);
                trackArea.anchoredPosition = new Vector2(0, 7); trackArea.sizeDelta = new Vector2(204, 36);
                trackArea.gameObject.AddComponent<Image>().color = Color.clear;
                var slider = trackArea.gameObject.AddComponent<Slider>();
                slider.minValue = 0; slider.maxValue = 1; slider.wholeNumbers = false;
                slider.direction = Slider.Direction.LeftToRight;
                slider.navigation = new Navigation { mode = Navigation.Mode.None };
                var track = Rect("Track", trackArea);
                track.anchorMin = new Vector2(0, .5f); track.anchorMax = new Vector2(1, .5f);
                track.sizeDelta = new Vector2(0, 3); track.anchoredPosition = Vector2.zero;
                var line = track.gameObject.AddComponent<Image>();
                line.color = new Color(.80f, .86f, .9f, .75f); line.raycastTarget = false;
                var handle = Rect("Handle", trackArea);
                handle.sizeDelta = new Vector2(18, 18);
                var dot = handle.gameObject.AddComponent<HuntingSliderDot>(); dot.color = new Color(1, .94f, .72f);
                slider.handleRect = handle; slider.targetGraphic = dot;
                Label("Day", "00:00", panel, new Vector2(-86, -16), 11);
                Label("Night", "24:00", panel, new Vector2(82, -16), 11);
                var time = Label("Time", "12:00", panel, new Vector2(0, -16), 12);
                ui = root.AddComponent<HuntingDayNightUI>();
                ui.cycle = cycle; ui.slider = slider; ui.timeLabel = time; ui.safeArea = safe;
            }
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                Undo.RegisterCreatedObjectUndo(events, "Add HUD input");
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            if (ui.slider.handleRect.GetComponent<CanvasRenderer>() == null)
                ui.slider.handleRect.gameObject.AddComponent<CanvasRenderer>();
            ui.slider.handleRect.sizeDelta = new Vector2(18, -18);
            ui.slider.handleRect.GetComponent<HuntingSliderDot>().SetAllDirty();
            Undo.RecordObject(ui.slider, "Update hunting time slider");
            cycle.ApplyLighting();
            ui.slider.SetValueWithoutNotify(Mathf.Clamp(cycle.hour, 0, 24) / 24);
            EditorUtility.SetDirty(ui.slider); EditorUtility.SetDirty(ui);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Debug.Log("Updated 15 wildlife controllers (Idle/Walk/Swim/Sleep) and upper-right 00:00-24:00 slider.");
        }
        static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
        static Text Label(string name, string value, Transform parent, Vector2 position, int size)
        {
            var rect = Rect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(64, 22); rect.anchoredPosition = position;
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size; text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(.9f, .93f, .95f); text.text = value; text.raycastTarget = false;
            return text;
        }
    }
}
