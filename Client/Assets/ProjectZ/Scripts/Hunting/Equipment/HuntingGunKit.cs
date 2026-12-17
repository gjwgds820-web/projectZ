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
        static readonly string[] EnglishFamilies = { "Pause Shot", "Quick Shot", "Sleep Shot", "Stun Shot", "Spread Shot", "Stun Spread" };
        static readonly string[] KoreanFamilies = { "정지탄", "속사탄", "수면탄", "마비탄", "확산탄", "마비 확산탄" };
        // Standalone fixtures use local stock. In a park session the saved
        // inventory is authoritative, even after the hunting scene reloads.
        readonly int[] ammunition = new int[12];
        readonly HashSet<HuntingCaptureTarget> struck = new();
        HuntingInventory inventory;
        internal void BindInventory(HuntingInventory value) => inventory = value;
        // Native gun object +0x38 is shared by all twelve selections.
        double nextFire;
        NdsHuntingRandom nativeRandom;
        public HuntingGunId Selected { get; private set; } = HuntingGunId.HandAlpha;
        public int Ammo => AmmoFor(Selected);
        public int PendingProjectileCount => 0;
        // YDIK ARM9 0x020C90CC: twelve16-byte rows. Catalog verified statically.
        public const bool NativeCatalogVerified = true;
        // Visual-pool limits, native scatter payload byte2 and RNG stream
        // still require verification. Shared cadence is traced below.
        public const bool NativeSpecialEffectsVerified = false;

        public HuntingGunKit(int startingAmmo, System.Random random = null)
        {
            nativeRandom = new NdsHuntingRandom((random ?? new System.Random()).Next());
            for (int i = 0; i < ammunition.Length; i++) ammunition[i] = Math.Max(0, startingAmmo);
        }
        public void SetNativeRandom(NdsHuntingRandom generator)
            => nativeRandom = generator ?? throw new ArgumentNullException(nameof(generator));
        public bool Select(HuntingGunId id)
        {
            if (!Valid(id)) return false;
            Selected = id; return true;
        }
        public int AmmoFor(HuntingGunId id) => Valid(id)
            ? inventory?.Count(HuntingCaptureTool.Gun, (int)id) ?? ammunition[(int)id] : 0;
        public void SetAmmo(HuntingGunId id, int count)
        {
            if (!Valid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            ammunition[(int)id] = Math.Max(0, count);
        }
        public float CooldownRemaining(double now)
            => Finite(now) ? (float)Math.Max(0, nextFire - now) : 0;
        public static bool Valid(HuntingGunId id) => (uint)id < 12;
        public static int CooldownTicks(HuntingGunId id)
        {
            if (!Valid(id)) throw new ArgumentOutOfRangeException(nameof(id));
            return ((int)id / 2) switch { 1 => 5, 4 or 5 => 60, _ => 30 };
        }
        // 0x02125CD0..CE0 decrements a positive counter and returns even when it
        // becomes zero. The next update may fire: 31/6/61 updates between shots.
        public static int RetryIntervalTicks(HuntingGunId id) => CooldownTicks(id) + 1;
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
        // Native class0/1 and3 do not consume the parity stream at all.
        internal static bool NativeStatusApplies(HuntingWildlifeAgent animal, int nativeClass, int stream)
            => StatusApplies(nativeClass, nativeClass == 2 ? animal.RollNativeRaw(stream) : 0);
        public static string DisplayName(HuntingGunId id, bool korean)
            => Valid(id) ? ((int)id % 2 == 0 ? "" : korean ? "강화 " : "Super ")
                + (korean ? KoreanFamilies : EnglishFamilies)[(int)id / 2] : string.Empty;

        public HuntingGunFireResult Fire(HuntingCaptureInput input, Vector2 screen, double now)
        {
            if (!Application.isPlaying || Time.timeScale <= 0 || input == null || !input.AcceptsPlayerInput || !Finite(now))
                return new HuntingGunFireResult(HuntingGunFireState.Unavailable, null, "Cannot fire now.");
            var camera = input.targetCamera;
            if (camera == null || !Finite(screen.x) || !Finite(screen.y) || !camera.pixelRect.Contains(screen) || input.IsOverUI(screen))
                return new HuntingGunFireResult(HuntingGunFireState.InvalidAim, null, "Aim inside the hunting view.");
            var gate = TrySpendCartridge(now);
            if (gate == HuntingGunFireState.Unavailable)
                return new HuntingGunFireResult(gate, null, "Could not save inventory.");
            if (gate != HuntingGunFireState.Fired)
                return new HuntingGunFireResult(gate, null, gate == HuntingGunFireState.Empty ? "No ammo left." : "Reloading.");

            var capture = input.GetComponent<HuntingRopeCapture>();
            bool hasWorld = input.TryRopeWorldPoint(screen, 0, out var center);
            Vector3 right = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            Vector3 up = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up).normalized;
            HuntingCaptureTarget lastHit = null;
            // Native event46 occupies one pending actor event slot: equal-priority
            // repeats before the actor update are rejected (0x02043424..34CC).
            struck.Clear();
            input.ProjectTargets();
            var firedGun = Selected;
            for (int i = 0; i < PelletCount(Selected); i++)
            {
                var sample = screen;
                if (i > 0)
                {
                    int dx = nativeRandom.NextRaw(178) % 32 - 16, dy = nativeRandom.NextRaw(179) % 32 - 16;
                    if (hasWorld && capture != null)
                        sample = input.ProjectCapturePoint(center + (right * dx - up * dy) * capture.WorldDistance(1));
                    else sample += new Vector2(dx, -dy) * (camera.pixelRect.height / 192f);
                }
                var animal = input.PickProjectedTarget(sample);
                if (animal == null) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target != null && struck.Add(target) && animal.QueueNativeActorEvent(46, () => ApplyHit(target, firedGun))) lastHit = target;
            }
            return new HuntingGunFireResult(HuntingGunFireState.Fired, lastHit, "Fired.");
        }
        internal HuntingGunFireState TrySpendCartridge(double now)
        {
            if (!Finite(now)) return HuntingGunFireState.Unavailable;
            int index = (int)Selected;
            if (now + 1e-9 < nextFire) return HuntingGunFireState.CoolingDown;
            // 0x02125D38..D68 sets the shared retry timer before the ammunition
            // check at D8C. Even an empty trigger starts the selected retry delay.
            double retryAt = now + RetryIntervalTicks(Selected) / 60d;
            if (Ammo == 0)
            {
                nextFire = retryAt;
                return HuntingGunFireState.Empty;
            }
            if (inventory == null) ammunition[index]--;
            else if (!inventory.TrySpend(HuntingCaptureTool.Gun, index)) return HuntingGunFireState.Unavailable;
            // A failed inventory write rolls back both the round and the retry timer.
            nextFire = retryAt;
            return HuntingGunFireState.Fired;
        }
        internal bool ApplyHit(HuntingCaptureTarget target, HuntingGunId gun)
        {
            if (target == null || !Valid(gun) || !target.isActiveAndEnabled || target.IsCollected || target.IsReadyForCollection
                || target.Agent == null || target.Agent.IsHidden || target.Agent.IsFieldShocked || target.Agent.IsNativeBombReacting || target.IsTrapApproaching) return false;
            int state = target.Agent.NativeInteractionState;
            if (state != 1 && state != 2 && state != 3 && state != 4 && state != 5 && state != 8
                && state != 9 && state != 13 && state != 17 && state != 18 && state != 19) return false;
            bool wasNaturallyResting = state == 4;
            if (!target.Agent.ApplyShotStop(StopTicks(gun, target.GunResistanceClass) / 60f)) return false;
            target.Agent.CancelNativeGunOutcome();
            var effect = Effect(gun);
            if (effect == HuntingGunEffect.Stop)
            {
                target.Agent.ScheduleNativeGunFastWalk();
                if (wasNaturallyResting) target.Agent.ClampNativeRestReactionFatigue();
                return true;
            }
            target.Agent.ScheduleNativeGunReturnToIdle();
            int family = effect == HuntingGunEffect.Sleep ? 8 : 10;
            if (NativeStatusApplies(target.Agent, target.GetGearResistanceClass(family), effect == HuntingGunEffect.Sleep ? 178 : 179))
            {
                if (effect == HuntingGunEffect.Sleep) target.Agent.ApplyNativeGunSleep();
                else target.Agent.ApplyNativeGunStun();
            }
            // Natural-rest transition0x02113924 applies this cap after the gun
            // helper, so Sleep's80% becomes70% rather than overriding the cap.
            if (wasNaturallyResting) target.Agent.ClampNativeRestReactionFatigue();
            return true;
        }
        // Compatibility hooks: impacts are consumed by the shared native actor event slot.
        public HuntingCaptureTarget Tick(HuntingCaptureInput input, double now) => null;
        public void CancelPending() { }
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
