using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public enum HuntingGunId
    {
        HandAlpha, HandBeta, RapidAlpha, RapidBeta, SleepAlpha, SleepBeta,
        StunAlpha, StunBeta, ScatterAlpha, ScatterBeta, StunScatterAlpha, StunScatterBeta
    }
    public enum HuntingGunEffect { Stop, Sleep, Stun }
    public enum HuntingGunFireState { Fired, Empty, CoolingDown, InvalidAim, Unavailable }
    public readonly struct HuntingGunFireResult
    {
        public HuntingGunFireState State { get; }
        public bool Fired => State == HuntingGunFireState.Fired;
        public HuntingCaptureTarget Target { get; }
        public string Message { get; }
        public HuntingGunFireResult(HuntingGunFireState state, HuntingCaptureTarget target, string message)
        { State = state; Target = target; Message = message; }
    }

    public sealed class HuntingGunKit
    {
        public static IReadOnlyList<HuntingGunId> All { get; } =
            Array.AsReadOnly((HuntingGunId[])Enum.GetValues(typeof(HuntingGunId)));
        static readonly string[] EnglishFamilies = { "HAND GUN", "RAPID GUN", "SLEEP RIFLE", "STUN RIFLE", "SHOT GUN", "STUN SHOT" };
        static readonly string[] KoreanFamilies = { "핸드 건", "래피드 건", "슬립 라이플", "스턴 라이플", "샷 건", "스턴 샷" };
        readonly int[] ammunition = new int[12];
        readonly double[] nextFire = new double[12];
        readonly System.Random random;
        public HuntingGunId Selected { get; private set; } = HuntingGunId.HandAlpha;
        public int Ammo => AmmoFor(Selected);
        public int PendingProjectileCount => 0;
        // YDIK ARM9 0x020C90CC: twelve16-byte rows. Catalog verified statically.
        public const bool NativeCatalogVerified = true;
        // Visual-pool limits, native scatter payload byte2, frame-edge cadence,
        // weapon-switch cooldown behavior and RNG stream still require verification.
        public const bool NativeSpecialEffectsVerified = false;

        public HuntingGunKit(int startingAmmo, System.Random random = null)
        {
            this.random = random ?? new System.Random();
            for (int i = 0; i < ammunition.Length; i++) ammunition[i] = Math.Max(0, startingAmmo);
        }
        public bool Select(HuntingGunId id)
        {
            if (!Valid(id)) return false;
            Selected = id; return true;
        }
        public int AmmoFor(HuntingGunId id) => Valid(id) ? ammunition[(int)id] : 0;
        public void SetAmmo(HuntingGunId id, int count)
        {
            if (!Valid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            ammunition[(int)id] = Math.Max(0, count);
        }
        public float CooldownRemaining(double now)
            => Finite(now) ? (float)Math.Max(0, nextFire[(int)Selected] - now) : 0;
        public static bool Valid(HuntingGunId id) => (uint)id < 12;
        public static int CooldownTicks(HuntingGunId id)
        {
            if (!Valid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            return ((int)id / 2) switch { 1 => 5, 4 or 5 => 60, _ => 30 };
        }
        // 0x02125C8C increments from0 and exits when >6: center plus six jitter samples.
        // The Korean help says six; this count follows the actual handler.
        public static int PelletCount(HuntingGunId id)
        {
            if (!Valid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            return (int)id / 2 is 4 or 5 ? 7 : 1;
        }
        public static HuntingGunEffect Effect(HuntingGunId id) => ((int)id / 2) switch
        { 2 => HuntingGunEffect.Sleep, 3 or 5 => HuntingGunEffect.Stun, _ => HuntingGunEffect.Stop };

        // 0x02125E44..E9C reads species+0x72; 0/1 map to1,2 to2,3 to3.
        // 0x02111CBC adds60*multiplier for alpha or120*multiplier for beta.
        public static int StopTicks(HuntingGunId id, int nativeGunClass)
        {
            if (!Valid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            if (nativeGunClass < 0 || nativeGunClass > 3) throw new ArgumentOutOfRangeException(nameof(nativeGunClass));
            return (1 + (int)id % 2) * 60 * Math.Max(1, nativeGunClass);
        }
        // Native sleep/stun resistance: classes0/1 always,2 parity roll,3 immune.
        public static bool StatusApplies(int nativeClass, int coinRoll)
            => nativeClass >= 0 && (nativeClass <= 1 || (nativeClass == 2 && (coinRoll & 1) == 0));
        public static string DisplayName(HuntingGunId id, bool korean)
            => Valid(id) ? (korean ? KoreanFamilies : EnglishFamilies)[(int)id / 2]
                + ((int)id % 2 == 0 ? " α" : " β") : string.Empty;

        public HuntingGunFireResult Fire(HuntingCaptureInput input, Vector2 screen, double now)
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || input == null || !input.AcceptsPlayerInput || !Finite(now))
                return new HuntingGunFireResult(HuntingGunFireState.Unavailable, null, "Cannot fire now.");
            var camera = input.targetCamera;
            if (camera == null || !Finite(screen.x) || !Finite(screen.y) || !camera.pixelRect.Contains(screen) || input.IsOverUI(screen))
                return new HuntingGunFireResult(HuntingGunFireState.InvalidAim, null, "Aim inside the hunting view.");
            var gate = TrySpendCartridge(now);
            if (gate != HuntingGunFireState.Fired)
                return new HuntingGunFireResult(gate, null, gate == HuntingGunFireState.Empty ? "No ammo left." : "Reloading.");

            var capture = input.GetComponent<HuntingRopeCapture>();
            bool hasWorld = input.TryRopeWorldPoint(screen, 0, out var center);
            Vector3 right = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            Vector3 up = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up).normalized;
            HuntingCaptureTarget lastHit = null;
            for (int i = 0; i < PelletCount(Selected); i++)
            {
                var sample = screen;
                if (i > 0)
                {
                    int dx = random.Next(32) - 16, dy = random.Next(32) - 16;
                    if (hasWorld && capture != null)
                        sample = input.ProjectCapturePoint(center + (right * dx - up * dy) * capture.WorldDistance(1));
                    else sample += new Vector2(dx, -dy) * (camera.pixelRect.height / 192f);
                }
                var animal = input.FindProjectileTarget(sample);
                if (animal == null) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (ApplyHit(target, Selected)) lastHit = target;
            }
            return new HuntingGunFireResult(HuntingGunFireState.Fired, lastHit, lastHit != null ? "Hit." : "Fired.");
        }
        internal HuntingGunFireState TrySpendCartridge(double now)
        {
            if (!Finite(now)) return HuntingGunFireState.Unavailable;
            int index = (int)Selected;
            if (ammunition[index] == 0) return HuntingGunFireState.Empty;
            if (now + 1e-9 < nextFire[index]) return HuntingGunFireState.CoolingDown;
            ammunition[index]--;
            nextFire[index] = now + CooldownTicks(Selected) / 60d;
            return HuntingGunFireState.Fired;
        }
        internal bool ApplyHit(HuntingCaptureTarget target, HuntingGunId gun)
        {
            if (target == null || !Valid(gun) || !target.isActiveAndEnabled || target.IsCollected || target.IsReadyForCollection
                || target.Agent == null || target.Agent.IsHidden) return false;
            if (!target.Agent.ApplyShotStop(StopTicks(gun, target.GunResistanceClass) / 60f)) return false;
            var effect = Effect(gun);
            if (effect == HuntingGunEffect.Stop) return true;
            target.Agent.ScheduleNativeGunReturnToIdle();
            int family = effect == HuntingGunEffect.Sleep ? 8 : 10;
            if (StatusApplies(target.GetGearResistanceClass(family), random.Next(2)))
            {
                if (effect == HuntingGunEffect.Sleep) target.Agent.ApplyNativeGunSleep();
                else target.Agent.ApplyNativeGunStun(20 + random.Next(10));
            }
            return true;
        }
        // Compatibility hooks: native impacts finish in Fire, with no delayed collision queue.
        public HuntingCaptureTarget Tick(HuntingCaptureInput input, double now) => null;
        public void CancelPending() { }
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
