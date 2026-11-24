using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    public enum HuntingSessionPhase { Preparing, Hunting, Finished }
    public enum HuntingEndReason { None, Manual, Deadline }

    [DisallowMultipleComponent, RequireComponent(typeof(HuntingDayNightCycle))]
    public sealed class HuntingSession : MonoBehaviour
    {
        // YDIK overlay 0, 0x0211A238: departure + eight hours, capped at 22:00.
        const int CutoffMinute = 22 * 60;
        const int HuntLengthMinutes = 8 * 60;

        [SerializeField] HuntingRopeCapture capture;

        HuntingDayNightCycle clock;
        HuntingCaptureInput input;
        int departureMinute, deadlineMinute;
        double remainingMinutes;
        float previousTimeScale;
        bool pausedAtResults, restarting;

        public HuntingSessionPhase Phase { get; private set; }
        public HuntingEndReason EndReason { get; private set; }
        public float DepartureHour => (Phase == HuntingSessionPhase.Preparing ? PreviewDepartureMinute : departureMinute) / 60f;
        public float DeadlineHour => (Phase == HuntingSessionPhase.Preparing ? DeadlineFor(PreviewDepartureMinute) : deadlineMinute) / 60f;
        public double RemainingMinutes => Phase == HuntingSessionPhase.Preparing
            ? Math.Max(0, DeadlineFor(PreviewDepartureMinute) - PreviewDepartureMinute) : remainingMinutes;
        public double RemainingSeconds => RemainingMinutes * SecondsPerWorldMinute;
        public bool CanStart => isActiveAndEnabled && Phase == HuntingSessionPhase.Preparing && input != null && RemainingMinutes > 0;

        int PreviewDepartureMinute => clock != null ? Mathf.FloorToInt(Mathf.Repeat(clock.hour, 24) * 60 + .001f) % 1440 : 0;
        double SecondsPerWorldMinute => clock != null ? Mathf.Max(30, clock.dayLengthSeconds) / 1440d : 0;
        static int DeadlineFor(int departure) => Math.Min(departure + HuntLengthMinutes, CutoffMinute);

        void Awake()
        {
            clock = GetComponent<HuntingDayNightCycle>();
            if (capture != null) input = capture.GetComponent<HuntingCaptureInput>();
        }

        public bool StartHunt()
        {
            if (!CanStart) return false;
            departureMinute = PreviewDepartureMinute;
            deadlineMinute = DeadlineFor(departureMinute);
            remainingMinutes = deadlineMinute - departureMinute;
            capture.LockCaptureCapacity();
            capture.LockLoadout();
            input.CancelPointer();
            Phase = HuntingSessionPhase.Hunting;
            clock.timeRunning = true;
            clock.hour = departureMinute / 60f;
            clock.ApplyLighting();
            return true;
        }

        internal void Advance(float seconds)
        {
            if (Phase != HuntingSessionPhase.Hunting || seconds <= 0f) return;
            double secondsPerMinute = SecondsPerWorldMinute;
            double step = Math.Min(remainingMinutes, seconds / secondsPerMinute);
            remainingMinutes -= step;
            clock.AdvanceToHour((float)((deadlineMinute - remainingMinutes) / 60d), (float)(step * secondsPerMinute));
            if (remainingMinutes <= 0)
            {
                clock.ApplyLighting();
                Finish(HuntingEndReason.Deadline);
            }
        }

        public bool EndHunt() => Finish(HuntingEndReason.Manual);

        bool Finish(HuntingEndReason reason)
        {
            if (Phase != HuntingSessionPhase.Hunting) return false;
            Phase = HuntingSessionPhase.Finished;
            EndReason = reason;
            input.CancelPointer();
            capture.ReleaseRope();
            capture.Guns.CancelPending();
            previousTimeScale = Time.timeScale;
            pausedAtResults = true;
            Time.timeScale = 0f;
            return true;
        }

        public bool Restart()
        {
            if (Phase != HuntingSessionPhase.Finished || restarting) return false;
            int buildIndex = gameObject.scene.buildIndex;
            if (buildIndex < 0 || !Application.CanStreamedLevelBeLoaded(buildIndex)) return false;

            restarting = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single) != null;
            return restarting;
        }

        void OnDisable()
        {
            if (!pausedAtResults) return;
            if (Time.timeScale == 0f) Time.timeScale = previousTimeScale;
            pausedAtResults = false;
        }
    }
}
