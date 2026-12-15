using System;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    /// <summary>One berth. A ferry leaves to the south before the next one enters the harbour.</summary>
    [DisallowMultipleComponent]
    public sealed class ZooHarbor : MonoBehaviour
    {
        [Serializable]
        public sealed class Ferry
        {
            public Transform root;
            public Transform hull;
            public Transform portOar, starboardOar;
            public Transform wake;
            [Min(.1f)] public float halfWidth;

            internal void Pose(Vector3 position, float yaw, double elapsed, float distanceFromPier)
            {
                root.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
                float motion = Mathf.SmoothStep(0, 1, distanceFromPier / 1.5f);
                float phase = (float)(elapsed % 60) * (2 * Mathf.PI / 60);
                hull.SetLocalPositionAndRotation(Vector3.up * (.047f * Mathf.Sin(23 * phase) * motion),
                    Quaternion.Euler(1.65f * Mathf.Sin(17 * phase) * motion, 0, 1.1f * Mathf.Sin(23 * phase + .8f) * motion));

                if (portOar && starboardOar)
                {
                    // Fold the oars against the gunwales when alongside the pier.
                    float rowing = Mathf.SmoothStep(0, 1, (distanceFromPier - 1) * .5f);
                    float stroke = 42 * phase;
                    float pitch = (14f + 12f * Mathf.Cos(stroke)) * rowing;
                    float sweep = Mathf.Lerp(90, 32f * Mathf.Sin(stroke), rowing);
                    portOar.localRotation = Quaternion.Euler(pitch, sweep, 0);
                    starboardOar.localRotation = Quaternion.Euler(-pitch, -sweep, 0);
                }
                if (!wake) return;
                bool underway = distanceFromPier > .25f;
                if (wake.gameObject.activeSelf != underway) wake.gameObject.SetActive(underway);
                if (underway) wake.localScale = new Vector3(.94f + .09f * Mathf.Sin(39 * phase), 1, 1 + .07f * Mathf.Sin(32 * phase));
            }
        }

        [Tooltip("Centre of the outer face of the quay at water level, in local space.")]
        public Vector3 berth = new Vector3(0, -.73f, -49.39f);
        [Min(1)] public float dockSeconds = 30f;
        [Min(1)] public float sailingSeconds = 15f;
        [Min(0)] public float gapSeconds = 2f;
        [Min(1)] public float channelHalfWidth = 17f;
        [Min(1)] public float offshoreDistance = 160f;
        public Ferry[] fleet = Array.Empty<Ferry>();
        public double VisitSeconds => dockSeconds + 2 * sailingSeconds + gapSeconds;
        public double Elapsed => Math.Max(0, Time.timeAsDouble - startedAt);
        public long VisitIndex { get; private set; }
        public int CurrentLevel { get; private set; } = 1;
        public bool Docked { get; private set; }
        double startedAt, lastSample;
        int selectedLevel;
        ZooLanding landing;

        // Keep the gangway clear of the centre mooring post and the lifebuoy to its right.
        Vector3 RampFoot => berth + new Vector3(-1f, .6f + .21f * (CurrentLevel - 1), -.54f);
        public Vector3 Landing => transform.TransformPoint(RampFoot);
        public Vector3 TicketPoint => transform.TransformPoint(ZooLanding.Counter);
        public Vector3 BoothPosition => transform.TransformPoint(ZooLanding.Booth);
        public Quaternion BoothRotation => transform.rotation * Quaternion.Euler(0, -90, 0);
        public Vector3 ExitQueue => transform.TransformPoint(ZooLanding.Queue);
        public Vector3[] ToGate => new[]
        {
            Landing, transform.TransformPoint(ZooLanding.RampTop), transform.TransformPoint(ZooLanding.Approach),
            TicketPoint, transform.TransformPoint(.38f, .205f, -42.45f),
            transform.TransformPoint(.38f, .197f, -22.7f), transform.TransformPoint(.38f, .05f, -22f),
            transform.TransformPoint(0, .05f, -15.54f)
        };

        // The first call restores the saved boat. Further purchases take effect only when
        // the next ship enters the channel, never halfway through a landing or departure.
        public void SetLevel(int level)
        {
            if (fleet == null || fleet.Length == 0) return;
            bool first = selectedLevel == 0;
            selectedLevel = Mathf.Clamp(level, 1, fleet.Length);
            if (!first) return;
            if (Application.isPlaying) landing = ZooLanding.Create(transform);
            CurrentLevel = selectedLevel;
            SampleTraffic(lastSample);
        }

        public void ResumeVisit(double elapsed)
        {
            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < 0) elapsed = 0;
            startedAt = Time.timeAsDouble - elapsed;
            SampleTraffic(elapsed);
        }

        void OnEnable() => ResumeVisit(lastSample);
        void Update() => SampleTraffic(Elapsed);
        void OnDestroy() => landing?.Dispose();

        // Start with the rowboat already at the quay. A single clock prevents overlapping visits.
        public void SampleTraffic(double elapsedSeconds)
        {
            if (fleet == null || fleet.Length == 0 || VisitSeconds <= 0 || sailingSeconds <= 0) return;
            lastSample = Math.Max(0, elapsedSeconds);
            double clock = lastSample + sailingSeconds;
            long visit = (long)(clock / VisitSeconds);
            double local = clock % VisitSeconds - sailingSeconds;
            // The standalone scene preview still cycles through every model.
            if (selectedLevel == 0) CurrentLevel = 1 + (int)(visit % fleet.Length);
            else if (visit != VisitIndex) CurrentLevel = selectedLevel;
            VisitIndex = visit;
            Docked = local >= 0 && local < dockSeconds;
            landing?.SetGangway(Docked, RampFoot);
            int index = local < dockSeconds + sailingSeconds ? CurrentLevel - 1 : -1;
            for (int i = 0; i < fleet.Length; i++)
            {
                var root = fleet[i].root;
                if (root && root.gameObject.activeSelf != (i == index)) root.gameObject.SetActive(i == index);
            }
            if (index < 0) return;
            var boat = fleet[index];
            if (!boat.root || !boat.hull) return;

            float direction = (visit & 1) == 0 ? 1 : -1;
            Vector3 stop = berth - Vector3.forward * (boat.halfWidth + .34f);
            if (Docked)
            {
                boat.Pose(stop, direction > 0 ? 0 : 180, elapsedSeconds, 0);
                return;
            }

            // The tangent starts parallel to the quay and turns south. The entire ship clears
            // even the portrait overview before it is hidden. No route circles the island.
            bool arriving = local < 0;
            float t = (float)((arriving ? -local : local - dockSeconds) / sailingSeconds);
            const float turnFraction = .42f;
            float u = Mathf.Clamp01(t / turnFraction);
            float x = channelHalfWidth * u * u * (3 - 2 * u);
            float south = offshoreDistance * Mathf.Pow(t, 3.5f);
            Vector3 offset = new Vector3(direction * (arriving ? -x : x), 0, -south);
            float dx = channelHalfWidth * 6 * u * (1 - u) / turnFraction;
            float dz = 3.5f * offshoreDistance * Mathf.Pow(t, 2.5f);
            float yaw = Mathf.Atan2(arriving ? -dz : dz, direction * dx) * Mathf.Rad2Deg;
            if (t == 0) yaw = direction > 0 ? 0 : 180;
            boat.Pose(stop + offset, yaw, elapsedSeconds, south);
        }
    }
}
