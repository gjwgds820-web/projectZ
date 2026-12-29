using System;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    /// <summary>Passenger ferries call at the west berth. The east berth remains available for animal transports.</summary>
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

        [Tooltip("West passenger lane on the original quay at water level, in local space.")]
        public Vector3 berth = new Vector3(ZooLanding.PassengerX, -.73f, -49.39f);
        [Min(1)] public float dockSeconds = 30f;
        [Min(1)] public float sailingSeconds = 15f;
        [Min(0)] public float gapSeconds = 2f;
        [Min(1)] public float channelHalfWidth = 17f;
        [Min(1)] public float offshoreDistance = 160f;
        public Ferry[] fleet = Array.Empty<Ferry>();
        // The authored 62-second timeline stays stable in old saves. The active
        // ship determines real travel time for both legs of a single voyage.
        public double VisitSeconds => dockSeconds + 2 * sailingSeconds + gapSeconds;
        public double Elapsed => lastSample;
        public double SailingTime => ZooVisitorRules.Current.SailingSeconds(CurrentLevel);
        public double ServiceInterval => IntervalFor(CurrentLevel);
        internal double IntervalFor(int ship) => dockSeconds + 2 * ZooVisitorRules.Current.SailingSeconds(ship) + gapSeconds;
        // The visit boundary is the start of the inbound leg, before docking.
        double PathPhase => (lastSample + sailingSeconds) % VisitSeconds;
        internal bool Inbound => PathPhase < sailingSeconds;
        internal bool Offshore => PathPhase >= dockSeconds + 2 * sailingSeconds;
        int ShipFor(long visit) => selectedLevel == 0 ? 1 + (int)(visit % fleet.Length) : selectedLevel;
        public double SecondsToChange
        {
            get
            {
                double phase = ScaleLegs(PathPhase, sailingSeconds, SailingTime);
                if (Inbound) return SailingTime - phase;
                if (Docked) return SailingTime + dockSeconds - phase;
                return ServiceInterval - phase + ZooVisitorRules.Current.SailingSeconds(ShipFor(VisitIndex + 1));
            }
        }
        public long VisitIndex { get; private set; }
        public int CurrentLevel { get; private set; } = 1;
        public bool Docked { get; private set; }
        readonly System.Random random = new();
        double lastSample;
        int selectedLevel;
        ZooLanding landing;

        internal Vector3 DockFace => new Vector3(ZooLanding.PassengerX, berth.y, ZooLanding.DockZ);
        Vector3 RampFoot => DockFace + new Vector3(0, .6f + .21f * (CurrentLevel - 1), -.54f);
        public Vector3 CarrierStop => new Vector3(ZooLanding.CargoX, berth.y, ZooLanding.DockZ - 1.81f);
        internal void SetCargoGangway(bool lowered, float swell) =>
            landing?.SetCargoGangway(lowered, CarrierStop + new Vector3(0, .88f + swell, 1.1f));
        public Vector3 Landing => transform.TransformPoint(RampFoot);
        public Vector3 TicketPoint => transform.TransformPoint(ZooLanding.Counter);
        public Vector3 BoothPosition => transform.TransformPoint(ZooLanding.Booth);
        public Quaternion BoothRotation => transform.rotation * Quaternion.Euler(0, -90, 0);
        public Vector3 ExitQueue => transform.TransformPoint(ZooLanding.Queue);
        internal Vector3 ExitShore => transform.TransformPoint(-ZooLanding.LaneX, .197f, ZooLanding.ShoreEnd);
        internal Vector3 ExitApproach => transform.TransformPoint(ZooLanding.ExitTurn);
        internal Vector3 WaitingSpot(int row) => transform.TransformPoint(ZooLanding.Queue +
            new Vector3(ZooLanding.QueueStep * (row % 10), 0, ZooLanding.QueueDepth * (row / 10)));
        internal Vector3 GatePoint(int index) => index switch
        {
            0 => Landing,
            1 => transform.TransformPoint(ZooLanding.RampTop),
            2 => transform.TransformPoint(ZooLanding.Approach),
            3 => TicketPoint,
            4 => transform.TransformPoint(ZooLanding.LaneX, .205f, ZooLanding.QuayEnd),
            5 => transform.TransformPoint(ZooLanding.LaneX, .197f, ZooLanding.ShoreEnd),
            6 => transform.TransformPoint(.38f, .05f, -22f),
            7 => transform.TransformPoint(0, .05f, -15.54f),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        public Vector3[] ToGate => new[] { GatePoint(0), GatePoint(1), GatePoint(2), GatePoint(3),
            GatePoint(4), GatePoint(5), GatePoint(6), GatePoint(7) };

        public void RestoreVisit(ZooVisits visits)
        {
            if (fleet == null || fleet.Length == 0) return;
            // New parks begin at the first inbound leg, not with a boat already
            // at the quay. A disconnected park never advances this clock.
            double elapsed = visits.voyage < 0 && visits.elapsed == 0
                ? VisitSeconds - sailingSeconds : visits.elapsed;
            long trip = (long)((elapsed + sailingSeconds) / VisitSeconds);
            SetLevel(visits.voyage == trip ? visits.ship : visits.port);
            CurrentLevel = selectedLevel;
            ResumeVisit(elapsed);
            SetLevel(visits.port);
        }

        // Lock the manifest when the ship enters the channel. Record the same
        // clock sample that produced VisitIndex, even if Update runs later.
        public void RecordVisit(ZooVisits visits)
        {
            visits.elapsed = lastSample;
            if (VisitIndex > visits.voyage)
            {
                // Lock seats at the start of the inbound leg. A return-only boat cannot bring new arrivals.
                var rules = ZooVisitorRules.Current;
                int count = visits.ops.Passengers(CurrentLevel, visits.MinuteOfDay);
                int vip = rules.VipSeatForPassengers(count, random.Next(100));
                visits.Arrive(VisitIndex, CurrentLevel, vip, count);
            }
        }

        // The previous evening's unissued seats must never be reused after reopening.
        internal void BeginDay(ZooVisits visits, bool connected)
        {
            long next = Math.Max(VisitIndex, visits.voyage) + 1;
            ResumeVisit(next * VisitSeconds - sailingSeconds);
            RecordVisit(visits);
            SetService(connected);
        }

        // The first call restores the saved boat. Further purchases take effect only when
        // the next ship enters the channel, never halfway through a landing or departure.
        public void SetLevel(int level)
        {
            if (fleet == null || fleet.Length == 0) return;
            bool first = selectedLevel == 0;
            selectedLevel = Mathf.Clamp(level, 1, fleet.Length);
            if (first && Application.isPlaying) landing = ZooLanding.Create(transform);
            landing?.SetLevel(selectedLevel);
            if (!first) return;
            CurrentLevel = selectedLevel;
            SampleTraffic(lastSample);
        }

        public void ResumeVisit(double elapsed)
        {
            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < 0) elapsed = 0;
            SampleTraffic(elapsed);
        }

        // Convert between path and wall time, stretching only the two sailing
        // legs. The stop between them and the offshore gap run at normal speed.
        double ScaleLegs(double phase, double from, double to)
        {
            if (phase < from) return phase * to / from;
            if (phase < from + dockSeconds) return phase + to - from;
            if (phase < 2 * from + dockSeconds) return dockSeconds + (phase - dockSeconds) * to / from;
            return phase + 2 * (to - from);
        }

        public void AdvanceTraffic(double seconds)
        {
            if (!enabled || !(seconds > 0) || double.IsInfinity(seconds) || fleet == null || fleet.Length == 0) return;
            long visit = VisitIndex;
            double leg = SailingTime;
            double phase = ScaleLegs(PathPhase, sailingSeconds, leg) + seconds;
            double interval = ServiceInterval;
            while (phase >= interval)
            {
                phase -= interval;
                leg = ZooVisitorRules.Current.SailingSeconds(ShipFor(++visit));
                interval = dockSeconds + 2 * leg + gapSeconds;
                // The standalone preview rotates ships. In a park, all later
                // visits in this update use the same purchased vessel.
                if (selectedLevel != 0 && phase >= interval)
                {
                    visit += (long)(phase / interval);
                    phase %= interval;
                }
            }
            SampleTraffic(visit * VisitSeconds - sailingSeconds + ScaleLegs(phase, leg, sailingSeconds));
        }

        // A park without a connected attraction has no sailings. Preserve both
        // the clock and the current manifest until the route is reopened.
        internal void SetService(bool operating)
        {
            enabled = operating;
            if (operating) return;
            Docked = false;
            landing?.SetGangway(false, RampFoot);
            foreach (var boat in fleet)
                if (boat.root) boat.root.gameObject.SetActive(false);
        }

        void OnEnable() => ResumeVisit(lastSample);
        // In the standalone preview there is no visitor controller.
        void Update()
        {
            if (selectedLevel == 0) AdvanceTraffic(Time.deltaTime);
        }
        void OnDestroy() => landing?.Dispose();

        // A single clock prevents overlapping visits.
        public void SampleTraffic(double elapsedSeconds)
        {
            if (fleet == null || fleet.Length == 0 || VisitSeconds <= 0 || sailingSeconds <= 0) return;
            lastSample = Math.Max(0, elapsedSeconds);
            double clock = lastSample + sailingSeconds;
            long visit = (long)(clock / VisitSeconds);
            double local = clock % VisitSeconds - sailingSeconds;
            // The standalone scene preview still cycles through every model.
            if (selectedLevel == 0 || visit != VisitIndex) CurrentLevel = ShipFor(visit);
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
            Vector3 stop = DockFace - Vector3.forward * (boat.halfWidth + .34f);
            if (Docked)
            {
                boat.Pose(stop, direction > 0 ? 0 : 180, elapsedSeconds, 0);
                return;
            }

            bool arriving = local < 0;
            float t = (float)((arriving ? -local : local - dockSeconds) / sailingSeconds);
            var pose = Approach(stop, arriving ? -t : t, direction, offshoreDistance);
            boat.Pose(pose.position, pose.yaw, elapsedSeconds, stop.z - pose.position.z);
        }

        // Each boat turns within its own half of the harbour. Keep the full clipper
        // parallel until it clears the fenders, then turn its long bow out to sea.
        internal (Vector3 position, float yaw) Approach(Vector3 stop, float signedProgress, float direction, float distance)
        {
            float t = Mathf.Clamp01(Mathf.Abs(signedProgress));
            float south = distance * Mathf.Pow(t, 2.5f);
            float u = Mathf.Clamp01(t * Mathf.Pow(distance / 8f, .4f));
            float x = Mathf.Min(channelHalfWidth, 2.55f) * (2 - u) * u;
            float turn = Mathf.SmoothStep(0, 1, south / 8f);
            float sense = signedProgress < 0 ? -1 : 1;
            var position = stop + new Vector3(sense * direction * x, 0, -south);
            float yaw = (direction < 0 ? 180 : 0) + sense * direction * 90 * turn;
            return (position, yaw);
        }
    }
}
