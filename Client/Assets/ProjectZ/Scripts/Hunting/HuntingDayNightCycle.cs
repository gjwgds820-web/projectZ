using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    [DefaultExecutionOrder(-100)]
    public sealed class HuntingDayNightCycle : MonoBehaviour
    {
        public Light sun;
        public Camera worldCamera;
        [Min(30)] public float dayLengthSeconds = 24 * 60 * HuntingSessionTimeline.SecondsPerMinute;
        [Range(0,24)] public float hour = 10;
        public bool timeRunning = true;
        [Range(.05f,1)] public float lightingInterval = .1f;
        float elapsed;
        bool suspended, waitingForGameplayFrame;
        HuntingCalendar calendar;
        HuntingCalendar Calendar => calendar ?? (calendar = new HuntingCalendar(HuntingSessionTimeline.MinutesFromHour(Mathf.Repeat(hour, 24))));
        public double TotalMinutes => Calendar.TotalMinutes;
        public int SeasonIndex => Calendar.SeasonIndex;
        public int DayWithinSeason => Calendar.DayWithinSeason;
        public double PreviewDepartureMinutes => Calendar.NextDepartureMinutes(Mathf.Repeat(hour, 24));
        public HuntingSession Session { get; private set; }
        public int LightingUpdates { get; private set; }
        public bool IsWildlifeSleepTime => IsWildlifeSleepHour(hour);

        // Inclusive at 21:00, exclusive at 07:00, including the midnight wrap.
        public static bool IsWildlifeSleepHour(float value)
        {
            float normalizedHour = Mathf.Repeat(value, 24);
            return normalizedHour >= 21 || normalizedHour < 7;
        }
        void Awake()
        {
            Session = GetComponent<HuntingSession>();
            _ = Calendar;
        }
        internal void RestoreCalendar(double totalMinutes)
        {
            calendar = new HuntingCalendar(totalMinutes);
            hour = calendar.DisplayHour;
        }
        internal void ResumeHunt() => waitingForGameplayFrame = true;
        internal bool StartHunt(HuntingSessionTimeline timeline)
        {
            if (!Calendar.StartHunt(timeline, hour, HuntingSessionTimeline.ClosingHour)) return false;
            // Unity's first unscaled delta can include synchronous scene and wildlife preparation.
            // Establish a fresh baseline on the first playable frame, as on mobile resume.
            waitingForGameplayFrame = true;
            hour = Calendar.DisplayHour;
            return true;
        }
        void Start() { ApplyLighting(); }
        void OnApplicationPause(bool paused)
        {
            // A mobile resume can report the whole background period in its first frame.
            if (suspended && !paused) waitingForGameplayFrame = true;
            suspended = paused;
        }
        void Update()
        {
            if (suspended) return;
            if (!timeRunning || Time.timeScale <= 0)
            {
                waitingForGameplayFrame = true;
                return;
            }
            if (waitingForGameplayFrame)
            {
                // A continued trip starts during additive loading. The frame that
                // releases the cover can also include seconds of synchronous work.
                if (!SceneManager.GetSceneByPath(HuntLoadingScene.Path).IsValid())
                    waitingForGameplayFrame = false;
                return;
            }
            if (Session != null && Session.isActiveAndEnabled) Session.Advance(Time.unscaledDeltaTime);
            else Advance(Time.deltaTime);
        }
        public void Advance(float seconds)
        {
            if (Session && Session.isActiveAndEnabled && Session.IsFirstHunt) return;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0) return;
            if (Mathf.Abs((float)Calendar.Hour - Mathf.Repeat(hour, 24)) > .0001f)
                Calendar.SelectDepartureHour(Mathf.Repeat(hour, 24));
            AdvanceGameMinutes(seconds * 1440d / Mathf.Max(30, dayLengthSeconds), seconds);
        }
        internal void AdvanceGameMinutes(double minutes, float seconds)
        {
            Calendar.Advance(minutes);
            hour = Calendar.DisplayHour;
            elapsed += seconds;
            float interval = Mathf.Max(.05f, lightingInterval);
            if (elapsed < interval) return;
            elapsed %= interval;
            ApplyLighting();
        }
        [ContextMenu("Apply current hour")]
        public void ApplyLighting()
        {
            float elevation=Mathf.Sin((hour-6)/24*Mathf.PI*2);
            float daylight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.12f,.35f,elevation));
            float sunset=1-Mathf.Clamp01(Mathf.Abs(elevation)/.35f);
            int island = Session != null ? Session.SelectedGround : 0;
            var noon = island == 2 ? new Color(1,.91f,.79f) : island == 4 ? new Color(1,.77f,.58f) : new Color(1,.96f,.86f);
            var ambient = island == 2 ? new Color(.60f,.60f,.65f) : island == 4 ? new Color(.68f,.54f,.65f) : new Color(.55f,.60f,.65f);
            if(sun!=null)
            {
                float angle=(hour-6)*15;
                if(elevation<0) angle+=180;
                sun.transform.rotation=Quaternion.Euler(angle,-35,0);
                sun.intensity=Mathf.Lerp(.12f,1.1f,daylight);
                var day=Color.Lerp(noon,new Color(1,.52f,.28f),sunset*.8f);
                sun.color=Color.Lerp(new Color(.40f,.53f,.82f),day,daylight);
                sun.shadowStrength=Mathf.Lerp(0,.65f,daylight);
            }
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=Color.Lerp(new Color(.10f,.14f,.23f),ambient,daylight);
            if(worldCamera!=null) worldCamera.backgroundColor=Color.Lerp(new Color(.04f,.07f,.13f),new Color(.22f,.36f,.43f),daylight);
            LightingUpdates++;
        }
    }
}
