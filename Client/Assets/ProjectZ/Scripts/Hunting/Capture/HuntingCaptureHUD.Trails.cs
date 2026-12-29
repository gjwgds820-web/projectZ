using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class HuntingCaptureHUD
    {
        HuntingSurvey survey;
        RectTransform trailLayer, trailMarker, trailSearch;
        ZooPlate searchPlate;
        readonly RectTransform[] prints = new RectTransform[3];
        ZooGlyph trailSymbol, searchSymbol;
        Text trailCaption;
        HuntingCameraController trailCamera;
        HuntingCaptureTarget source;
        Vector3 tracePoint, lastSeen, travelStart;
        string traceModel;
        TrailKind traceKind;
        System.Random trailRandom;
        float expires, panStarted;
        bool inspected, panning;
        int nextKind;

        void SurveyGround(int variant)
        {
            if (survey != null || !session || session.Inventory == null || session.IsFirstHunt ||
                session.Phase != HuntingSessionPhase.Preparing || session.Resuming) return;
            survey = new HuntingSurvey(safe, font, korean, session.Inventory, variant,
                variant == session.SelectedGround ? session.TargetModel : null, session.SpeciesName,
                () => clock.PreviewDepartureMinutes,
                (id, model) => { if (session.TrySelectGround(id)) session.SelectTarget(model); },
                () => survey = null, false);
        }

        void BuildTrails()
        {
            trailRandom = new System.Random(session.Population.SessionSeed ^ 0x56B2D);
            nextKind = trailRandom.Next(3);
            trailCamera = input.targetCamera.GetComponent<HuntingCameraController>();
            trailLayer = Rect("Trails", safe);
            Stretch(trailLayer);
            trailLayer.SetAsFirstSibling();

            RectTransform Control(string id, float width, float height)
            {
                var control = Rect(id, trailLayer);
                control.sizeDelta = new Vector2(width, height);
                var plate = control.gameObject.AddComponent<ZooPlate>();
                plate.color = new Color32(255, 241, 194, 248);
                plate.radius = height / 2;
                var button = control.gameObject.AddComponent<Button>();
                button.targetGraphic = plate;
                button.onClick.AddListener(InspectTrail);
                return control;
            }
            ZooGlyph Glyph(RectTransform parent, float size, float x)
            {
                var glyph = Rect("Track", parent);
                glyph.sizeDelta = Vector2.one * size;
                glyph.anchoredPosition = new Vector2(x, 0);
                var icon = glyph.gameObject.AddComponent<ZooGlyph>();
                icon.raycastTarget = false;
                return icon;
            }
            trailMarker = Control("Inspect", 52, 52);
            trailSymbol = Glyph(trailMarker, 29, 0);
            trailSearch = Control("Search", 174, 45);
            searchPlate = trailSearch.GetComponent<ZooPlate>();
            trailSearch.anchorMin = trailSearch.anchorMax = Vector2.up;
            searchSymbol = Glyph(trailSearch, 25, -63);
            trailCaption = Label(trailSearch, "Hint", 16);
            trailCaption.rectTransform.offsetMin = new Vector2(39, 2);
            trailCaption.rectTransform.offsetMax = new Vector2(-7, 2);
            trailCaption.fontStyle = FontStyle.Bold;
            trailCaption.color = new Color32(21, 73, 59, 255);
            trailCaption.resizeTextForBestFit = true;
            trailCaption.resizeTextMaxSize = 16;
            trailCaption.resizeTextMinSize = 11;
            for (int i = 0; i < prints.Length; i++)
            {
                var paw = Glyph(trailLayer, 19 + i, 0);
                paw.icon = ZooIcon.Paw;
                paw.color = new Color32(255, 235, 148, 245);
                var edge = paw.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(0, .18f, .08f, .75f);
                prints[i] = paw.rectTransform;
            }
        }

        // One old position per sighting. This stream never consumes spawn, grade or capture rolls.
        void FindTrail(float time)
        {
            var table = HuntingSpeciesTable.Load();
            float best = -1;
            source = null;
            foreach (var animal in session.Population.Spawned)
            {
                if (!animal || !animal.isActiveAndEnabled || animal.IsHidden ||
                    !animal.TryGetComponent(out HuntingCaptureTarget candidate) || candidate.IsCollected ||
                    candidate.NativeSpeciesId < 0 || candidate.IsReadyForCollection || candidate.IsBound) continue;
                string key = table.Get(candidate.NativeSpeciesId).VisualPrefabKey;
                float score = (float)trailRandom.NextDouble() / Mathf.Max(1, (int)candidate.Rarity);
                if (key == session.TargetModel) score += 2;
                if (score <= best) continue;
                best = score;
                source = candidate;
                traceModel = key;
            }
            inspected = panning = false;
            expires = time + (source ? 10 : 1);
            if (!source) return;
            traceKind = (TrailKind)(nextKind++ % 3);
            trailSymbol.icon = searchSymbol.icon = HuntingSurvey.Symbol(traceKind);
            trailSymbol.color = searchSymbol.color = HuntingSurvey.Tone(traceKind);
            trailSymbol.SetVerticesDirty();
            searchSymbol.SetVerticesDirty();
            tracePoint = source.transform.position;
            trailCaption.text = traceModel == session.TargetModel ? Word("관심 동물 흔적", "Target tracks") :
                HuntingSurvey.KindName(traceKind, korean) + Word(" 살피기", " found");
        }

        bool CanInspect => source && source.isActiveAndEnabled && !source.IsCollected && !source.IsReadyForCollection &&
            !source.Agent.IsHidden && !source.IsBound;

        void InspectTrail()
        {
            if (!CanInspect || inspected || menuOpen || confirmReturn || capture.BoundTarget ||
                session.Phase != HuntingSessionPhase.Hunting) return;
            inspected = true;
            expires = Time.unscaledTime + 3.6f;
            session.Inventory.InspectSign(session.SelectedGround, traceKind, traceModel, clock.TotalMinutes);
            trailCaption.text = session.SpeciesName(traceModel) + " · " + HuntingSurvey.KindName(traceKind, korean);
            lastSeen = source.transform.position;
            if (!trailCamera) return;
            travelStart = trailCamera.focus;
            panStarted = Time.unscaledTime;
            panning = true;
        }

        void UpdateTrails(float width)
        {
            if (!session.Population || session.Inventory == null || !input || !input.targetCamera) return;
            if (!trailLayer) BuildTrails();
            if (input.IsPointerCaptured || capture.BoundTarget || capture.IsAimingWire || menuOpen)
            {
                panning = false;
                trailLayer.gameObject.SetActive(false);
                return;
            }
            float time = Time.unscaledTime;
            if (time >= expires || (source && !CanInspect)) FindTrail(time);
            trailLayer.gameObject.SetActive(source);
            if (!source) return;
            if (panning)
            {
                float t = Mathf.SmoothStep(0, 1, (time - panStarted) / .46f);
                var focus = lastSeen;
                focus.y = travelStart.y;
                trailCamera.focus = Vector3.Lerp(travelStart, focus, t);
                trailCamera.ApplyView();
                panning = t < 1;
            }
            Vector2 Local(Vector3 p)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, input.ProjectCapturePoint(p), null, out var point);
                return point;
            }
            var bounds = safe.rect;
            trailSearch.anchoredPosition = new Vector2(103, width < 640 ? -157 : -94);
            searchPlate.raycastTarget = !inspected;
            var point = Local(tracePoint);
            var location = Local(source.transform.position);
            var marker = point + Vector2.left * 42;
            // Never place a hit area on top of the animal, timer, tool dock or equipment.
            bool visible = !inspected && marker.x > bounds.xMin + 28 && marker.x < bounds.xMax - 28 &&
                marker.y < bounds.yMax - (width < 640 ? 185 : 123) && marker.y > bounds.yMin + 163 &&
                (marker - location).sqrMagnitude > 40 * 40;
            trailMarker.gameObject.SetActive(visible);
            if (visible) trailMarker.anchoredPosition = marker;
            Vector2 end = inspected ? Local(lastSeen) : point;
            for (int i = 0; i < prints.Length; i++)
            {
                var print = prints[i];
                bool show = inspected && (point - end).sqrMagnitude > 55 * 55 && time > panStarted + i * .12f;
                print.gameObject.SetActive(show);
                if (!show) continue;
                print.anchoredPosition = Vector2.Lerp(point, end, .16f + .26f * i);
                print.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.up, end - point));
            }
        }
    }
}
