using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    internal enum FirstHuntStep { Intro, Fleeing, Waiting, Returning, Aim, Second, PlaceBait, Eating, Pull, Collect, Done }

    // Lives on the two real meadow actors for this trip only. The route is checked
    // while the departure can still roll back, before any save is committed.
    internal sealed class FirstHuntGuide
    {
        internal const double HideSeconds = 3;
        internal const int PracticeHp = 10;
        const double SecondsPerHp = .08;
        internal FirstHuntStep Phase { get; private set; }
        internal HuntingWildlifeAgent Target { get; private set; }
        internal readonly WildlifeRefuge Cave;
        readonly List<Vector3> firstRoute = new(), secondRoute = new(), foodRoute = new();
        internal List<Vector3> Escape => Target == companion ? secondRoute : firstRoute;
        internal Vector3 BaitPoint { get; private set; }
        internal Vector2 BaitScreen => input.ProjectCapturePoint(BaitPoint);
        internal bool SecondAnimal => Target == companion;
        readonly HuntingWildlifeAgent companion;
        readonly HuntingCaptureInput input;
        readonly HuntingRopeCapture capture;
        bool blocked;
        double pullTime;

        internal FirstHuntGuide(HuntingCaptureInput input, List<HuntingWildlifeAgent> pair,
            List<HuntingWildlifeSpawner.SpawnChoice> plan)
        {
            if (!input || !input.TryGetComponent(out capture) || pair.Count != FirstHuntRoster.PairSize ||
                pair[0].habitat != WildlifeHabitat.Land || pair[1].habitat != WildlifeHabitat.Land ||
                pair[0].GetComponent<HuntingCaptureTarget>().NativeSpeciesId != FirstHuntRoster.Rabbit ||
                pair[1].GetComponent<HuntingCaptureTarget>().NativeSpeciesId != FirstHuntRoster.Zebra)
                throw new InvalidOperationException("First hunt requires a rabbit, a zebra and a rope controller.");
            this.input = input;
            Target = pair[0];
            companion = pair[1];
            // The zebra's capsule can obstruct one approach. Try the same two
            // prevalidated land positions in reverse, keeping the rabbit first.
            for (int i = 0; i < pair.Count; ++i)
            {
                if (i > 0)
                {
                    (plan[0].position, plan[1].position) = (plan[1].position, plan[0].position);
                    Target.transform.position = plan[0].position + Vector3.up * Target.surfaceOffset;
                    companion.transform.position = plan[1].position + Vector3.up * companion.surfaceOffset;
                }
                var start = Target.transform.position;
                if (!input.area.TryGetNearestRefuge(start, WildlifeRefugeKind.Cave, out var cave) ||
                    !input.area.TryRevealPoint(cave.point, WildlifeHabitat.Land, Target, out _) ||
                    !input.area.TryCreateRefugeRoute(start, cave, firstRoute, Target) || firstRoute.Count == 0 ||
                    !PrepareBaitRoute(companion, cave)) continue;
                Cave = cave;
                return;
            }
            throw new InvalidOperationException("The first meadow pair needs a clear path to the cave.");
        }

        bool PrepareBaitRoute(HuntingWildlifeAgent second, WildlifeRefuge cave)
        {
            // By the second escape the first actor has left the field. Plan with
            // terrain constraints only, including a valid food tile near the mouth.
            var area = input.area;
            if (!area.TryCreateRefugeRoute(second.transform.position, cave, secondRoute) || secondRoute.Count == 0)
                return false;
            foodRoute.Clear();
            var from = secondRoute[secondRoute.Count - 1];
            for (int i = secondRoute.Count - 2; i >= -1; --i)
            {
                var to = i < 0 ? second.transform.position : secondRoute[i];
                int samples = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .4f));
                for (int j = 1; j <= samples; j++)
                {
                    var candidate = Vector3.Lerp(from, to, (float)j / samples);
                    if (HuntingWildlifeArea.HorizontalDistanceSquared(candidate, cave.point) < 6.25f ||
                        !area.TrySampleSurface(candidate, out var point, out var habitat) || habitat != WildlifeHabitat.Land ||
                        !area.IsPointSafe(point, habitat) || !area.IsSegmentSafe(point, point)) continue;
                    BaitPoint = point;
                    foodRoute.Add(Vector3.MoveTowards(point, from, .42f));
                    return true;
                }
                foodRoute.Add(to);
                from = to;
            }
            return false;
        }

        internal void Start()
        {
            Target.Guide = companion.Guide = this;
            Target.GetComponent<HuntingCaptureTarget>().PrepareGuidedCatch();
            companion.GetComponent<HuntingCaptureTarget>().PrepareGuidedCatch();
            capture.StartTutorial(this);
        }

        internal bool InputBlocked
        {
            get => blocked;
            set
            {
                if (blocked == value) return;
                blocked = value;
                if (blocked) input.CancelPointer();
            }
        }
        bool CanLoop => Phase is FirstHuntStep.Aim or FirstHuntStep.Eating;
        internal bool AllowsInput => !blocked && (CanLoop || Phase is FirstHuntStep.Pull or FirstHuntStep.Collect or FirstHuntStep.PlaceBait);
        internal HuntingCaptureTool RequiredTool => Phase switch
        {
            FirstHuntStep.Collect => HuntingCaptureTool.Hand,
            FirstHuntStep.PlaceBait => HuntingCaptureTool.Bait,
            _ => HuntingCaptureTool.Rope
        };

        internal void BeginEscape()
        {
            if (Phase is not (FirstHuntStep.Intro or FirstHuntStep.Second)) return;
            Phase = FirstHuntStep.Fleeing;
            Target.RunToGuidedCave();
        }

        internal HuntingFieldPlacementResult PlaceBait(Vector2 tap)
        {
            if (!AllowsInput || Phase != FirstHuntStep.PlaceBait || !Target.IsHidden ||
                capture.tool != HuntingCaptureTool.Bait || capture.BaitKind != HuntingFieldItemKind.Meat)
                return HuntingFieldPlacementResult.Unavailable;
            // Snap a tap within the circle to the prevalidated point on the path.
            float radius = Mathf.Max(42, input.targetCamera.pixelHeight * .10f);
            if ((tap - BaitScreen).sqrMagnitude > radius * radius) return HuntingFieldPlacementResult.InvalidSurface;
            if (capture.FieldGear.TryPlace(capture.BaitKind, BaitPoint, BaitPoint, out var result))
                Phase = FirstHuntStep.Waiting;
            return result;
        }

        internal void ReturnRoute(List<Vector3> route, Vector3 start)
        {
            if (SecondAnimal) route.AddRange(foodRoute);
            else
            {
                for (int i = firstRoute.Count - 2; i >= 0; --i) route.Add(firstRoute[i]);
                route.Add(start);
            }
            Phase = FirstHuntStep.Returning;
        }

        internal static void Sample(List<Vector2> points, Vector2 point, float height)
        {
            float spacing = Mathf.Max(2, height / 192);
            if (points.Count == 0 || (points[points.Count - 1] - point).sqrMagnitude >= spacing * spacing)
            {
                if (points.Count >= 512) points.RemoveRange(0, 128);
                points.Add(point);
            }
        }

        // Accept a slow or slightly open loop in either direction. A swipe or
        // repeated back-and-forth movement has too little net rotation.
        internal bool TryLoop(List<Vector2> points)
        {
            if (!CanLoop || !AllowsInput || points.Count < 5 || !input.TryScreenBounds(Target, out var body, out _)) return false;
            float minSpan = input.targetCamera.pixelHeight * .04f;
            Vector2 min = points[0], max = min;
            for (int i = 1; i < points.Count; ++i)
            {
                min = Vector2.Min(min, points[i]);
                max = Vector2.Max(max, points[i]);
            }
            var size = max - min;
            if (Mathf.Min(size.x, size.y) < minSpan) return false;
            var center = (min + max) * .5f;
            var pivot = Vector2.Lerp(body.center, center, .3f);
            if (Mathf.Abs(center.x - body.center.x) > (size.x + body.width) * .5f ||
                Mathf.Abs(center.y - body.center.y) > (size.y + body.height) * .5f) return false;
            float sweep = 0;
            for (int i = 1; i < points.Count; ++i)
                sweep += Vector2.SignedAngle(points[i - 1] - pivot, points[i] - pivot);
            return Mathf.Abs(sweep) >= 250 && Target.GetComponent<HuntingCaptureTarget>().QueueNativeEnclosure(capture);
        }

        internal HuntingWildlifeAgent PickTarget(Vector2 pointer)
        {
            if (!AllowsInput || !input.TryScreenBounds(Target, out var rect, out _)) return null;
            float padding = Mathf.Max(input.pickPaddingPixels, input.targetCamera.pixelHeight * .035f);
            return Rect.MinMaxRect(rect.xMin - padding, rect.yMin - padding,
                rect.xMax + padding, rect.yMax + padding).Contains(pointer) ? Target : null;
        }

        internal bool Enclose(HuntingCaptureTarget target)
        {
            if (!CanLoop || !AllowsInput || !input.AcceptsPlayerInput || target.Agent != Target ||
                capture.tool != HuntingCaptureTool.Rope || !capture.IsToolAvailable(HuntingCaptureTool.Rope) ||
                !target.Bind(capture)) return false;
            capture.AcceptNativeEnclosureMark(target);
            Phase = FirstHuntStep.Pull;
            return true;
        }

        // Both practice animals have ten HP. Charge only for time spent under
        // tension. Pausing, loosening or lifting early never removes the tag.
        internal void TickPull(float seconds)
        {
            if (Phase != FirstHuntStep.Pull || !capture.IsApplyingPull) return;
            var target = capture.BoundTarget;
            if (!target || target.Agent != Target || target.IsExhausted) return;
            pullTime += seconds;
            var damage = Math.Floor(pullTime / SecondsPerHp);
            if (damage < 1) return;
            target.Pull(capture, (float)damage);
            pullTime -= damage * SecondsPerHp;
        }

        internal bool FinishPull()
        {
            var target = capture.BoundTarget;
            if (Phase != FirstHuntStep.Pull || !AllowsInput || !capture.IsPulling ||
                !target || target.Agent != Target || !target.IsExhausted) return false;
            target.Release();
            target.EnterNativeReadyState();
            Phase = FirstHuntStep.Collect;
            return true;
        }

        internal void Hidden() => Phase = SecondAnimal ? FirstHuntStep.PlaceBait : FirstHuntStep.Waiting;
        internal void ResumeAfterRabbit()
        {
            Target = companion;
            Phase = FirstHuntStep.Second;
        }
        internal void StartMeal() => capture.FieldGear.BeginGuidedMeal(Target);
        internal void Returned() => Phase = SecondAnimal ? FirstHuntStep.Eating : FirstHuntStep.Aim;
        internal void Collected(HuntingWildlifeAgent animal)
        {
            if (animal != Target || Phase != FirstHuntStep.Collect) return;
            if (animal != companion)
            {
                Target = companion;
                pullTime = 0;
                Phase = FirstHuntStep.Second;
            }
            else
            {
                Target = null;
                Phase = FirstHuntStep.Done;
            }
        }
    }
}
