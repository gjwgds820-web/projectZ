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
    public enum HuntingGunFireState { InvalidAim, Fired, Empty, Cooling }

    public readonly struct HuntingGunSettings
    {
        public readonly string KoName, EnName;
        public readonly HuntingGunEffect Effect;
        public readonly float EffectSeconds, SpreadWorldUnits, BurstInterval;
        public readonly int StartingAmmo, BurstRounds, StopPower;
        public int Projectiles => SpreadWorldUnits > 0 ? 6 : 1;

        internal HuntingGunSettings(string koName, string enName, HuntingGunEffect effect,
            float effectSeconds, int startingAmmo, float spread = 0, int burstRounds = 1, float burstInterval = 0, int stopPower = 1)
        {
            KoName = koName; EnName = enName; Effect = effect;
            EffectSeconds = effectSeconds; StartingAmmo = startingAmmo; SpreadWorldUnits = spread;
            BurstRounds = burstRounds; BurstInterval = burstInterval;
            StopPower = stopPower;
        }
    }

    public readonly struct HuntingGunFireResult
    {
        public readonly HuntingGunFireState State;
        public readonly HuntingCaptureTarget Target;
        public readonly int Rounds;
        public bool Fired => State == HuntingGunFireState.Fired;
        public string Message => State switch
        {
            HuntingGunFireState.Empty => "No ammo left.",
            HuntingGunFireState.Cooling => "Wait for the gun to be ready.",
            HuntingGunFireState.InvalidAim => "Aim inside the play area.",
            _ => Target != null ? "Hit! Switch to ROPE to capture."
                : Rounds > 1 ? "Burst fired." : "Missed."
        };

        internal HuntingGunFireResult(HuntingGunFireState state, HuntingCaptureTarget target = null, int rounds = 0)
        {
            State = state; Target = target; Rounds = rounds;
        }
    }

    /// <summary>Session inventory and aiming for the twelve ProjectZ capture guns.</summary>
    public sealed class HuntingGunKit
    {
        public const float CooldownSeconds = 1f;
        public const int MaximumAmmo = 99;
        public static IReadOnlyList<HuntingGunId> All { get; } =
            Array.AsReadOnly((HuntingGunId[])Enum.GetValues(typeof(HuntingGunId)));

        // Effect lengths and spread are tuned for ProjectZ's current 3D hunting area.
        static readonly HuntingGunSettings[] Profiles =
        {
            new("핸드 건 α", "HAND GUN α", HuntingGunEffect.Stop, 0, 10),
            new("핸드 건 β", "HAND GUN β", HuntingGunEffect.Stop, 0, 6, stopPower: 2),
            new("래피드 건 α", "RAPID GUN α", HuntingGunEffect.Stop, 0, 12, burstRounds: 3, burstInterval: .14f),
            new("래피드 건 β", "RAPID GUN β", HuntingGunEffect.Stop, 0, 9, burstRounds: 3, burstInterval: .1f, stopPower: 2),
            new("슬립 라이플 α", "SLEEP RIFLE α", HuntingGunEffect.Sleep, 4f, 8),
            new("슬립 라이플 β", "SLEEP RIFLE β", HuntingGunEffect.Sleep, 6f, 5, stopPower: 2),
            new("스턴 라이플 α", "STUN RIFLE α", HuntingGunEffect.Stun, 2f, 8),
            new("스턴 라이플 β", "STUN RIFLE β", HuntingGunEffect.Stun, 3.25f, 5, stopPower: 2),
            new("샷 건 α", "SHOT GUN α", HuntingGunEffect.Stop, 0, 8, spread: 1.55f),
            new("샷 건 β", "SHOT GUN β", HuntingGunEffect.Stop, 0, 5, spread: 2.05f, stopPower: 2),
            new("스턴 샷 α", "STUN SHOT α", HuntingGunEffect.Stun, 1.25f, 8, spread: 1.25f),
            new("스턴 샷 β", "STUN SHOT β", HuntingGunEffect.Stun, 2.25f, 5, spread: 1.7f, stopPower: 2)
        };

        readonly int[] ammunition = new int[Profiles.Length];
        readonly Dictionary<HuntingCaptureTarget, int> impacts = new();
        readonly System.Random spreadRandom;
        double nextFire;
        HuntingGunId pendingGun;
        int pendingRounds;
        Vector3 pendingAim;
        double nextBurstRound;

        public HuntingGunId Selected { get; private set; } = HuntingGunId.HandAlpha;
        public HuntingGunSettings Settings => SettingsFor(Selected);
        public int Ammo => AmmoFor(Selected);

        public HuntingGunKit(int startingHandAmmo, System.Random spreadRandom = null)
        {
            this.spreadRandom = spreadRandom ?? new System.Random();
            for (int i = 0; i < Profiles.Length; i++) ammunition[i] = Profiles[i].StartingAmmo;
            SetAmmo(HuntingGunId.HandAlpha, startingHandAmmo);
        }

        public static HuntingGunSettings SettingsFor(HuntingGunId id) => Profiles[(int)id];
        public static string DisplayName(HuntingGunId id, bool korean)
        {
            var settings = SettingsFor(id);
            return korean ? settings.KoName : settings.EnName;
        }

        public bool Select(HuntingGunId id)
        {
            if (!IsValid(id)) return false;
            Selected = id;
            return true;
        }

        public int AmmoFor(HuntingGunId id) => IsValid(id) ? ammunition[(int)id] : 0;
        public void SetAmmo(HuntingGunId id, int quantity)
        {
            if (IsValid(id)) ammunition[(int)id] = Mathf.Clamp(quantity, 0, MaximumAmmo);
        }

        static bool IsValid(HuntingGunId id) => (uint)id < Profiles.Length;
        public float CooldownRemaining(double now) => (float)Math.Max(0, nextFire - now);

        public HuntingGunFireResult Fire(HuntingCaptureInput input, Vector2 position, double now)
        {
            if (Ammo == 0) return new HuntingGunFireResult(HuntingGunFireState.Empty);
            if (CooldownRemaining(now) > 0) return new HuntingGunFireResult(HuntingGunFireState.Cooling);
            if (input == null || input.area == null || input.targetCamera == null
                || !input.targetCamera.pixelRect.Contains(position) || input.IsOverUI(position))
                return new HuntingGunFireResult(HuntingGunFireState.InvalidAim);

            // A long frame can span the rest of a burst and the full reload.
            // Resolve those rounds before replacing the burst with a new one.
            Tick(input, now);
            var settings = Settings;
            int rounds = Mathf.Min(Ammo, settings.BurstRounds);
            if (rounds == 0) return new HuntingGunFireResult(HuntingGunFireState.Empty);
            ammunition[(int)Selected]--;
            nextFire = now + CooldownSeconds;

            var aimedAnimal = input.FindProjectileTarget(position);
            Vector3 aim = rounds > 1 || settings.Projectiles > 1 ? AimWorld(input, position, aimedAnimal) : Vector3.zero;
            var hit = FireRound(input, FindImpactTarget(aimedAnimal), aim, settings);
            if (rounds > 1)
            {
                pendingGun = Selected;
                pendingRounds = rounds - 1;
                pendingAim = aim;
                nextBurstRound = now + settings.BurstInterval;
            }
            return new HuntingGunFireResult(HuntingGunFireState.Fired, hit, rounds);
        }

        /// <summary>Resolve scheduled rapid shots against the current animal positions.</summary>
        public HuntingCaptureTarget Tick(HuntingCaptureInput input, double now)
        {
            if (pendingRounds == 0) return null;
            if (input == null || input.targetCamera == null || input.area == null)
            {
                CancelPending();
                return null;
            }
            var settings = SettingsFor(pendingGun);
            HuntingCaptureTarget hit = null;
            while (pendingRounds > 0 && now >= nextBurstRound)
            {
                if (AmmoFor(pendingGun) == 0)
                {
                    CancelPending();
                    break;
                }
                ammunition[(int)pendingGun]--;
                var screen = input.targetCamera.WorldToScreenPoint(pendingAim);
                if (screen.z > 0)
                {
                    var target = FireRound(input, FindImpactTarget(input.FindProjectileTarget(screen)), pendingAim, settings);
                    if (target != null) hit = target;
                }
                pendingRounds--;
                nextBurstRound += settings.BurstInterval;
            }
            return hit;
        }

        public void CancelPending() => pendingRounds = 0;

        static Vector3 AimWorld(HuntingCaptureInput input, Vector2 position, HuntingWildlifeAgent aimedAnimal)
        {
            // Convert a click to a world-space point on the camera-facing plane
            // at the target's depth, or the sampled surface when aiming nearby.
            var camera = input.targetCamera;
            float depth = camera.nearClipPlane;
            if (aimedAnimal != null)
            {
                if (input.TryScreenBounds(aimedAnimal, out _, out var targetDepth)) depth = targetDepth;
            }
            else
            {
                float baseHeight = input.curvedWorld != null ? input.curvedWorld.groundHeight : 0f;
                if (input.TryRopeWorldPoint(position, baseHeight, out var surface))
                {
                    var curve = input.curvedWorld;
                    var visibleSurface = curve != null && curve.isActiveAndEnabled ? curve.BendPoint(surface) : surface;
                    depth = camera.WorldToScreenPoint(visibleSurface).z;
                }
            }
            return camera.ScreenToWorldPoint(new Vector3(position.x, position.y, Mathf.Max(camera.nearClipPlane, depth)));
        }

        HuntingCaptureTarget FireRound(HuntingCaptureInput input, HuntingCaptureTarget aimedTarget, Vector3 aim, HuntingGunSettings settings)
        {
            if (settings.Projectiles == 1)
                return ApplyImpact(aimedTarget, settings, 1) ? aimedTarget : null;

            impacts.Clear();
            AddImpact(aimedTarget);
            var camera = input.targetCamera;
            for (int pellet = 1; pellet < settings.Projectiles; pellet++)
            {
                float angle = (float)spreadRandom.NextDouble() * Mathf.PI * 2;
                float radius = Mathf.Sqrt((float)spreadRandom.NextDouble()) * settings.SpreadWorldUnits;
                var offset = camera.transform.right * Mathf.Cos(angle) + camera.transform.up * Mathf.Sin(angle);
                var pelletScreen = camera.WorldToScreenPoint(aim + offset * radius);
                AddImpact(FindImpactTarget(input.FindProjectileTarget(pelletScreen)));
            }

            HuntingCaptureTarget firstHit = null;
            foreach (var impact in impacts)
            {
                if (ApplyImpact(impact.Key, settings, impact.Value) && firstHit == null) firstHit = impact.Key;
            }
            impacts.Clear();
            return firstHit;
        }

        void AddImpact(HuntingCaptureTarget target)
        {
            if (target == null) return;
            impacts.TryGetValue(target, out var previous);
            impacts[target] = previous + 1;
        }

        static HuntingCaptureTarget FindImpactTarget(HuntingWildlifeAgent animal)
        {
            if (animal == null) return null;
            var target = animal.GetComponent<HuntingCaptureTarget>();
            return target != null && target.CanReceiveFieldEffects ? target : null;
        }

        static bool ApplyImpact(HuntingCaptureTarget target, HuntingGunSettings settings, int hits)
        {
            if (target == null || target.Agent == null) return false;
            var animal = target.Agent;
            int resistance = target.GearResistanceClass;
            if (settings.Effect != HuntingGunEffect.Stop)
            {
                for (int i = 0; i < hits; i++)
                    if (resistance < 2 || resistance == 2 && animal.RollGearEffect(2) == 0)
                        return settings.Effect == HuntingGunEffect.Sleep
                            ? animal.ApplyFieldSleep(settings.EffectSeconds) : animal.ApplyFieldStun(settings.EffectSeconds);

                // A resisted special round still has the gun's ordinary stopping impulse.
            }
            return animal.ApplyShotStop(settings.StopPower * Mathf.Min(resistance + 1, 3) * hits);
        }
    }
}
