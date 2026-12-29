using UnityEngine;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // One expedition, one hero, one captured animal. The parked carrier also
    // stays alive while the player builds a shelter for the reserved offer.
    public sealed class ZooAnimalCarrier
    {
        public const float TripSeconds = 2.3f;
        internal static readonly V Pad = new V(.68f, 0, -.04f);
        readonly ZooHarbor harbor;
        readonly Transform head, arm, scarf;
        public Transform Root { get; }
        public Transform Animal { get; }
        public Transform Hero { get; }
        public bool Docked { get; private set; }
        public bool Departed { get; private set; }

        internal ZooAnimalCarrier(ZooHarbor harbor, ZooGuestArt art, ZooSpecies catalog, ZooAnimal offer)
        {
            this.harbor = harbor;
            Root = new GameObject("Animal transport").transform;
            Root.SetParent(harbor.transform, false);
            Root.localPosition = harbor.CarrierStop;
            bool aquatic = offer.prefabKey == "Goldfish";
            art.AddCargoDeck(Root, aquatic);
            Hero = art.ExpeditionHero(Root, out head, out arm, out scarf);
            Animal = catalog.Model(offer.prefabKey).CreateModel(Root).transform;
            Animal.localRotation = Quaternion.Euler(0, 124, 0);
            Animal.localPosition = V.zero;
            Animal.localScale = V.one * catalog.Visual(offer.prefabKey).Scale;
            ZooGradeVisual.Apply(Animal.gameObject, offer.rarity);

            // Fit all LODs before sailing. Use the visual bounds rather than the
            // pivot so long tails and tall birds stay inside the starboard pad.
            bool found = false;
            var bounds = new Bounds();
            foreach (var body in Animal.GetComponentsInChildren<Renderer>())
            {
                if (body is not (MeshRenderer or SkinnedMeshRenderer) || !body.enabled) continue;
                if (found) bounds.Encapsulate(body.bounds);
                else { bounds = body.bounds; found = true; }
            }
            var at = Pad + V.up * (aquatic ? 1.29f : .88f);
            if (found && bounds.size.sqrMagnitude > .0001f)
            {
                var limit = aquatic ? new V(1.78f, 1.10f, 1.17f) : new V(2.40f, 2.12f, 1.94f);
                float fit = Mathf.Min(limit.x / Mathf.Max(.01f, bounds.size.x),
                    limit.y / Mathf.Max(.01f, bounds.size.y), limit.z / Mathf.Max(.01f, bounds.size.z));
                var feet = new V(bounds.center.x, bounds.min.y, bounds.center.z);
                Animal.localScale *= fit;
                at -= Root.InverseTransformPoint(feet) * fit;
            }
            Animal.localPosition = at;
            foreach (var box in Animal.GetComponentsInChildren<Collider>(true)) box.enabled = false;
        }

        public void Sample(float age, bool leaving = false, float sinceDeparture = 0)
        {
            float approach = Mathf.Clamp01(age / TripSeconds);
            float away = leaving ? Mathf.Clamp01(sinceDeparture / TripSeconds) : 0;
            float run = Mathf.SmoothStep(0, 1, away) - Mathf.SmoothStep(1, 0, approach);
            var pose = harbor.Approach(harbor.CarrierStop, run, 1, 32f);
            float swell = .045f * Mathf.Sin(2.7f * age);
            Root.SetLocalPositionAndRotation(pose.position + V.up*swell, Quaternion.Euler(0, pose.yaw, 0));
            Docked = !leaving && approach >= .99f;
            Departed = leaving && away >= 1;
            harbor.SetCargoGangway(Docked, swell);

            // Feet and rope stay planted. Greet the player at the quay, look
            // towards the catch while waiting and give a shorter farewell.
            float phase = Mathf.Max(0, age - TripSeconds + .45f) % 9f;
            float wave = leaving ? 1 - away : Mathf.SmoothStep(0, 1, phase / .46f) *
                (1 - Mathf.SmoothStep(0, 1, (phase - 2f) / .5f));
            float look = Animal.gameObject.activeSelf ? (1 - wave) * .5f * (1 - Mathf.Cos(phase * 1.45f)) : 0;
            head.localRotation = Quaternion.Euler(-23 + 11*look + 2*Mathf.Sin(age * 3), -27*look, 3*wave);
            arm.localRotation = Quaternion.Euler(-15 + 9*wave, 0, 19 + wave*(116 + 18*Mathf.Sin(age * 8.7f)));
            scarf.localRotation = Quaternion.Euler(0, Mathf.Sin(age*4)*7, Mathf.Abs(run)*16 + Mathf.Sin(age*6)*7);
        }
    }
}
