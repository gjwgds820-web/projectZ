using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    // One modal above the live zoo, market or field. No changes to global time or focus.
    public sealed class ZooGuide : MonoBehaviour
    {
        RectTransform sheet;
        float fit = 1, openedAt;
        Rect safeArea;
        Vector2 viewport;
        static readonly Color32 Pine = new(23, 78, 66, 255);
        static readonly Color32 Cream = new(255, 251, 231, 255);
        static readonly Color32 Gold = new(255, 203, 77, 255);

        static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent, false);
            t.anchorMin = t.anchorMax = new Vector2(.5f,.5f);
            t.anchoredPosition = new Vector2(x,y);
            t.sizeDelta = new Vector2(w,h);
            return t;
        }

        static ZooPlate Plate(RectTransform t, Color fill, int radius, bool raised = false)
        {
            var plate = t.gameObject.AddComponent<ZooPlate>();
            plate.color = fill;
            plate.radius = radius;
            plate.flat = !raised;
            plate.raised = raised;
            plate.raycastTarget = false;
            return plate;
        }

        public static RectTransform Show(Transform parent, Font font, string title, string body, string button, Action onClick,
            string later = null, Action onLater = null)
        {
            ZooSpotlight.Clear(parent);
            // Always cover the camera's entire output, including the strips beside
            // a mobile cutout. Only the readable card follows the safe area.
            var canvas = parent.GetComponentInParent<Canvas>();
            var root = Box(canvas ? canvas.rootCanvas.transform : parent, "Guide", 0,0,0,0);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = Mathf.Max(100, (canvas ? canvas.sortingOrder : 0) + 1);
            root.gameObject.AddComponent<GraphicRaycaster>();
            bool choice = onLater != null;
            // A guided step gets exactly one veil, drawn after the card by ZooSpotlight.
            // The transparent backdrop still catches taps during the handoff. Optional
            // prompts leave both actions available and use a normal backdrop instead.
            var backdrop = root.gameObject.AddComponent<Image>();
            backdrop.color = choice ? new Color32(4, 18, 23, 207) : Color.clear;
            backdrop.raycastTarget = true;
            var events = EventSystem.current;
            if (events && !events.alreadySelecting && events.currentSelectedGameObject)
                events.SetSelectedGameObject(null);
            var layer = root.gameObject.AddComponent<ZooGuide>();
            layer.openedAt = Time.unscaledTime;
            var card = layer.sheet = Box(root,"Welcome",0,0,722,336);
            Plate(card, Cream, 36, true);
            Plate(Box(card,"Portrait rim",-246,31,162,162), Gold, 81);
            Plate(Box(card,"Portrait backing",-246,31,150,150), new Color32(208,238,208,255), 75);
            Box(card,"Guide keeper",-246,33,146,146).gameObject.AddComponent<ZooKeeperPortrait>().Set(true,0,2);
            Plate(Box(card,"Paw badge",-188,-23,51,51),Pine,26);
            var paw = Box(card,"Paw",-188,-23,34,34).gameObject.AddComponent<ZooGlyph>();
            paw.icon = ZooIcon.Paw;
            paw.color = Gold;
            paw.raycastTarget = false;
            void Label(RectTransform rect, string value, int size, bool heading, TextAnchor align)
            {
                var text = rect.gameObject.AddComponent<Text>();
                text.supportRichText = rect.name == "Message";
                text.text = text.supportRichText
                    ? value.Replace("[[", "<b><color=#087452>").Replace("]]", "</color></b>")
                    : value;
                text.font = font;
                text.raycastTarget = false;
                text.fontStyle = heading ? FontStyle.Bold : FontStyle.Normal;
                text.color = heading ? Pine : new Color32(36,63,56,255);
                text.alignment = align;
                text.fontSize = text.resizeTextMaxSize = size;
                text.resizeTextMinSize = 16;
                text.resizeTextForBestFit = true;
                text.lineSpacing = 1.12f;
            }
            Label(Box(card,"Title",96,108,450,55),title,32,true,TextAnchor.MiddleLeft);
            Label(Box(card,"Message",96,17,450,136),body,25,false,TextAnchor.MiddleLeft);
            void Finish(Action selected)
            {
                if (!root || !root.gameObject.activeSelf) return;
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
                selected?.Invoke();
            }
            if (choice)
            {
                var other = Box(card,"Later",-170,-104,230,72);
                var back = Plate(other, new Color32(220,239,225,255),30,true);
                back.raycastTarget = true;
                Label(Box(other,"Label",0,0,204,56),later,23,true,TextAnchor.MiddleCenter);
                var skip = other.gameObject.AddComponent<Button>();
                skip.targetGraphic = back;
                skip.navigation = new Navigation { mode = Navigation.Mode.None };
                skip.onClick.AddListener(() => Finish(onLater));
            }
            var action = Box(card,"Continue",choice ? 126 : 0,-104,318,72);
            var fill = Plate(action,Gold,30,choice);
            fill.raycastTarget = true;
            Label(Box(action,"Label",-13,0,246,56),button,25,true,TextAnchor.MiddleCenter);
            var arrow = Box(action,"Arrow",122,0,28,28).gameObject.AddComponent<ZooGlyph>();
            arrow.icon = ZooIcon.Arrow;
            arrow.color = Pine;
            arrow.raycastTarget = false;
            var go = action.gameObject.AddComponent<Button>();
            go.targetGraphic = fill;
            if (!choice) go.transition = Selectable.Transition.None;
            go.navigation = new Navigation { mode = Navigation.Mode.None };
            go.onClick.AddListener(() =>
            {
                if (!go || !go.interactable) return;
                go.interactable = false;
                Finish(onClick);
            });
            layer.Fit();
            if (!choice) ZooSpotlight.Focus(root, action, dialogue: true);
            return root;
        }

        void OnRectTransformDimensionsChange() { if (sheet) Fit(); }

        void Fit()
        {
            var rect = ((RectTransform)transform).rect;
            if (rect.width < 64 || rect.height < 64) return;
            viewport = new Vector2(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
            safeArea = Screen.safeArea;
            var safe = safeArea.width > 0 && safeArea.height > 0 ? safeArea : new Rect(Vector2.zero, viewport);
            var center = safe.center / viewport;
            sheet.anchorMin = sheet.anchorMax = center;
            var usable = rect.size * (safe.size / viewport);
            fit = Mathf.Clamp(Mathf.Min((usable.x - 42) / 722, (usable.y - 40) / 336), .05f, 1f);
            ApplyScale();
        }

        void Update()
        {
            if (Screen.safeArea != safeArea || Screen.width != viewport.x || Screen.height != viewport.y) Fit();
            else ApplyScale();
        }

        void ApplyScale()
        {
            // Use the same easing on the creation frame and every subsequent frame.
            float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / .18f);
            float scale = fit * (1 - .055f * (1 - t) * (1 - t));
            if (sheet.localScale.x != scale) sheet.localScale = Vector3.one * scale;
        }
    }
}
