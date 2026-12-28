using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Cell = UnityEngine.Vector2Int;
using Problem = ProjectZ.MapEdit.ZooPlacement.Problem;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        ZooPathStyle pathStyle;
        readonly Text[] pavingOptions = new Text[3];
        readonly List<Cell> pathStroke = new();
        Cell? strokeStart;
        Vector3 lastSample;
        bool PaintingPath => editing && tool == BuildTool.AddRoad && selected == null && !GuidedInstall;
        string FinishName(ZooPathStyle style) => style switch
        {
            ZooPathStyle.Terracotta => Word("벽돌길", "Brick"),
            ZooPathStyle.Staff => Word("직원 전용", "Staff only"),
            _ => Word("사암길", "Sandstone")
        };

        void CreatePathPicker()
        {
            for (int i = 0; i < pavingOptions.Length; i++)
            {
                var style = (ZooPathStyle)i;
                var label = pavingOptions[i] = Label(FinishName(style), 198, 52, Ink, Paper, () =>
                {
                    pathStyle = style;
                    SetTool(BuildTool.AddRoad);
                });
                Anchor(label, Bottom, new Vector2((i - 1) * 211, 170));
                label.rectTransform.anchoredPosition = new Vector2(18, 0);
                label.rectTransform.sizeDelta = new Vector2(-52, -8);
                label.resizeTextMaxSize = 21;
                Color tint = style switch
                {
                    ZooPathStyle.Terracotta => new Color32(209, 111, 77, 255),
                    ZooPathStyle.Staff => new Color32(103, 147, 171, 255),
                    _ => new Color32(243, 194, 126, 255)
                };
                var swatch = Panel(label.transform.parent, "Paving swatch", Mid, -71, 0, 31, 30, tint, 8, true);
                if (style == ZooPathStyle.Staff)
                {
                    for (int s = -1; s <= 1; s++)
                    {
                        var slash = Panel(swatch, "Staff crossing", Mid, s * 8, 0, 3, 13, Cream, 1, true);
                        slash.localRotation = Quaternion.Euler(0, 0, -18);
                    }
                }
                Show(label, false);
            }
        }

        void RefreshPathPicker(bool show)
        {
            for (int i = 0; i < pavingOptions.Length; i++)
            {
                var option = pavingOptions[i];
                Show(option, show);
                bool chosen = i == (int)pathStyle;
                if (show) Style(option, chosen ? Mint : Ink, chosen ? Ink : Paper);
            }
        }

        Problem PreviewPath(Cell cell)
        {
            pathPreview.Clear();
            if (placement.IsAdded(cell)) pathPreview.Add(cell);
            else
            {
                var issue = placement.PlanRoad(cell, pathPreview, pathStyle);
                if (issue != Problem.None) return issue;
            }
            return placement.CheckPaint(pathPreview, pathStyle);
        }

        // Drag an existing path to paint. Starting on open ground leaves one-
        // finger panning intact. A tap on open ground still plans a shortest spur.
        bool CanStartPath(Vector2 point) => PaintingPath && !routeTarget.HasValue &&
            GroundCell(point, out var cell) && placement.IsAdded(cell);

        void CancelStroke()
        {
            if (strokeStart.HasValue) overlay?.Clear();
            strokeStart = null;
            pathStroke.Clear();
        }

        bool TrackPath(Vector2 point, bool pressed, bool released, int id)
        {
            if (pressed)
            {
                CancelStroke();
                if (!tracking || !CanStartPath(point) || !GroundPoint(point, out lastSample)) return false;
                strokeStart = placement.CellAt(lastSample);
                pathStroke.Add(strokeStart.Value);
                flying = false;
                grabbedPlacement = draggingPlacement = false;
            }
            if (!strokeStart.HasValue) return false;
            if (!tracking || finger != id || !PaintingPath || !GroundPoint(point, out var at) ||
                !view.pixelRect.Contains(point) ||
                released && EventSystem.current && EventSystem.current.IsPointerOverGameObject(id))
            {
                CancelStroke();
                tracking = false;
                return true;
            }
            var cell = placement.CellAt(at);
            if (placement.CellAt(lastSample) != cell)
            {
                // Sample between touch events so fast swipes cannot skip a hex.
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(lastSample, at) / (map.hexRadius * .3f)), 1, 256);
                for (int i = 1; i <= steps; i++)
                {
                    var next = placement.CellAt(Vector3.Lerp(lastSample, at, i / (float)steps));
                    if (pathStroke.Count > 0 && next == pathStroke[^1]) continue;
                    if (pathStroke.Count > 1 && next == pathStroke[^2]) pathStroke.RemoveAt(pathStroke.Count - 1);
                    else if (!pathStroke.Contains(next))
                    {
                        // Branch from a public trunk without recolouring its first tile.
                        if (pathStroke.Count == 1 && pathStroke[0] == strokeStart.Value && !placement.IsRoad(next))
                            pathStroke.Clear();
                        pathStroke.Add(next);
                    }
                }
                lastSample = at;
                var valid = placement.CheckPaint(pathStroke, pathStyle);
                if (valid == Problem.None)
                {
                    overlay.ShowRoute(pathStroke, pathStyle);
                    Say(Word($"{FinishName(pathStyle)} {pathStroke.Count}칸  ·  손을 떼면 적용합니다",
                        $"{FinishName(pathStyle)}  ·  {pathStroke.Count} tiles  ·  Release to paint"));
                }
                else
                {
                    overlay.ShowRoad(cell, false, false);
                    Say(Explain(valid), true);
                }
            }
            if (!released) return true;
            tracking = false;
            var issue = placement.PaintPath(pathStroke, pathStyle);
            CancelStroke();
            FinishPathEdit(cell, issue, false);
            return true;
        }
    }
}
