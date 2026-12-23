using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    internal enum FirstHuntStep { Aim, Fleeing, Hidden, Waiting, Returning, Retry, Second, Pull, Collect, Done }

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
        internal readonly List<Vector3> Escape = new();
        readonly HuntingWildlifeAgent companion;
        readonly HuntingCaptureInput input;
        readonly HuntingRopeCapture capture;
        bool blocked;
        double pullTime;

        internal FirstHuntGuide(HuntingCaptureInput input, List<HuntingWildlifeAgent> pair)
        {
            if (!input || !input.TryGetComponent(out capture) || pair.Count != FirstHuntRoster.PairSize ||
                pair[0].animalId != pair[1].animalId || pair[0].habitat != WildlifeHabitat.Land)
                throw new InvalidOperationException("First hunt requires a meadow pair and a rope controller.");
            this.input = input;
            // The second animal's actual prefab capsule may block one route.
            // Try both leaders with both colliders registered before departure.
            for (int i = 0; i < pair.Count; ++i)
            {
                var actor = pair[i];
                var start = actor.transform.position;
                if (!input.area.TryGetNearestRefuge(start, WildlifeRefugeKind.Cave, out var cave) ||
                    !input.area.TryRevealPoint(cave.point, WildlifeHabitat.Land, actor, out _) ||
                    !input.area.TryCreateRefugeRoute(start, cave, Escape, actor) || Escape.Count == 0) continue;
                Cave = cave;
                Target = actor;
                companion = pair[1 - i];
                return;
            }
            throw new InvalidOperationException("The first meadow pair needs a clear path to the cave.");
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
        bool CanLoop => Phase is FirstHuntStep.Aim or FirstHuntStep.Retry or FirstHuntStep.Second;
        internal bool AllowsInput => !blocked && (CanLoop || Phase is FirstHuntStep.Pull or FirstHuntStep.Collect);
        internal HuntingCaptureTool RequiredTool => Phase == FirstHuntStep.Collect
            ? HuntingCaptureTool.Hand : HuntingCaptureTool.Rope;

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
            Phase = Phase == FirstHuntStep.Aim ? FirstHuntStep.Fleeing : FirstHuntStep.Pull;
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

        internal void Hidden() => Phase = FirstHuntStep.Hidden;
        internal void ConfirmHidden()
        {
            if (Phase == FirstHuntStep.Hidden) Phase = FirstHuntStep.Waiting;
        }
        internal void Returning() => Phase = FirstHuntStep.Returning;
        internal void Returned() => Phase = FirstHuntStep.Retry;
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
