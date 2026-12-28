using System;
using System.Linq;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    public sealed class ZooResident : MonoBehaviour
    {
        public enum Activity { Rest, Walk, Eat, Sleep, Greet }
        public ZooAnimal Animal { get; private set; }
        public ZooPen Pen { get; private set; }
        public Activity Current { get; private set; }
        public bool Paused { get; set; }
        public Vector3 DroppingPosition => Pen.Region.transform.TransformPoint(new Vector3(Animal.needs.x, 0, Animal.needs.z));
        internal Vector3 FeedPoint => Animal.Offset + Vector3.up * Mathf.Clamp(herd.Radius(Animal) * .45f, .12f, .36f);
        float? feedingYaw;
        ZooHerd herd;
        Animator animator;
        Transform model;
        AnimatorOverrideController actions;
        AnimationClip actionSlot, eat, greet;
        System.Random rng;
        Vector3 target;
        float greetingYaw = 201;
        bool greetingWalk, overnight;
        long growthSample;
        float timer, gait, speed;
        int cycle;
        static readonly int BodySpeed = Animator.StringToHash("BodySpeed");

        public static ZooResident Spawn(ZooHerd herd, ZooAnimal animal, ZooPen pen, AnimationClip eating, AnimationClip greeting, bool preview = false)
        {
            var obj = new GameObject(preview ? "Animal preview" : animal.name);
            obj.transform.SetParent(pen.Region.transform, false);
            var actor = obj.AddComponent<ZooResident>();
            actor.Animal = animal;
            actor.Pen = pen;
            actor.herd = herd;
            actor.rng = new System.Random(animal.id.GetHashCode());
            var data = herd.Catalog.Visual(animal.prefabKey);
            var binding = herd.Catalog.Model(animal.prefabKey);
            actor.speed = Mathf.Clamp(data.Speed, .75f, 2.3f);
            actor.model = binding.CreateModel(obj.transform).transform;
            float size = ZooGrades.SizeMultiplier(animal.rarity);
            actor.model.localPosition = Vector3.up * (data.SurfaceOffset * size);
            actor.model.localRotation = Quaternion.identity;
            actor.model.localScale = Vector3.one * data.Scale * (animal.prefabKey == "Rabbit" ? .84f : 1);
            ZooGradeVisual.Apply(actor.model.gameObject, animal.rarity);
            foreach (var col in actor.model.GetComponentsInChildren<Collider>()) col.enabled = false;
            if (!preview)
            {
                var hit = obj.AddComponent<SphereCollider>();
                // Keep the existing path clearances and saved positions valid.
                // The touch volume follows the visible body independently.
                hit.radius = herd.Radius(animal) * size;
                hit.center = Vector3.up * hit.radius * .7f;
            }
            actor.animator = actor.model.GetComponentInChildren<Animator>();
            var animator = actor.animator;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = binding.controller;
            if (animal.prefabKey == "Rabbit")
            {
                actor.actionSlot = binding.controller.animationClips.FirstOrDefault(c => c.name == "Swim");
                if (actor.actionSlot && eating && greeting)
                {
                    actor.actions = new AnimatorOverrideController(binding.controller);
                    actor.eat = eating;
                    actor.greet = greeting;
                    animator.runtimeAnimatorController = actor.actions;
                }
            }
            animator.Rebind();
            actor.Paused = preview;
            actor.SyncPose();
            return actor;
        }

        public void Relocate(ZooPen pen)
        {
            Pen = pen;
            transform.SetParent(pen.Region.transform, false);
            SyncPose();
        }

        public void SyncPose()
        {
            RefreshGrowth();
            transform.SetLocalPositionAndRotation(Animal.Offset, Quaternion.Euler(0, Animal.yaw, 0));
            cycle = 0;
            overnight = herd.Data.AnimalsAsleep;
            Play(overnight ? Activity.Sleep : Activity.Rest, 1.6f);
            animator.Update(0);
        }

        void Play(Activity activity, float duration)
        {
            greetingWalk = false;
            feedingYaw = null;
            Current = activity;
            timer = duration;
            string state = activity == Activity.Walk ? "Move" : activity == Activity.Sleep ? "Sleep" : "Idle";
            if (actions && (activity == Activity.Eat || activity == Activity.Greet))
            {
                actions[actionSlot] = activity == Activity.Eat ? eat : greet;
                state = "Swim";
            }
            float playback = activity == Activity.Walk ? .93f : .72f;
            // The goldfish's land clips put it on its side, even when idle.
            if (Animal.prefabKey == "Goldfish")
            {
                state = "Swim";
                playback = activity == Activity.Walk ? .8f : .4f;
            }
            animator.SetFloat(BodySpeed, playback);
            animator.CrossFadeInFixedTime("Base Layer." + state, .12f, 0, 0);
            if (animator.layerCount > 1)
                animator.CrossFadeInFixedTime(activity == Activity.Sleep ? "Eyes.Sleep" : "Eyes.Blink", .12f, 1, 0);
        }

        public void React(bool food = false)
        {
            if (herd.Data.AnimalsAsleep) return;
            Play(food ? Activity.Eat : Activity.Greet, food ? 3.1f : 1.3f);
        }

        // Move on the same local ground plane and collision grid as ordinary walks.
        // If the fence or another resident is in front, turn and greet in place.
        public Vector3 GreetOwner(Vector3 towardCamera, bool chaseBall = false)
        {
            if (herd.Data.AnimalsAsleep) return Animal.Offset;
            var direction = Pen.Region.transform.InverseTransformDirection(towardCamera);
            direction.y = 0;
            direction.Normalize();
            greetingYaw = Animal.affection >= ZooAnimal.LookAtBond || chaseBall
                ? Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg : 201;
            var start = Animal.Offset;
            target = start;
            if (Animal.affection >= ZooAnimal.ApproachBond || chaseBall)
            {
                for (int i = 1; i <= (chaseBall ? 21 : 13); i++)
                {
                    Vector3 step = start + direction * (.1f * i);
                    if (!herd.Free(Animal, Pen, step)) break;
                    target = step;
                }
            }
            if ((target - start).sqrMagnitude > .04f)
            {
                Play(Activity.Walk, 5);
                greetingWalk = true;
            }
            else React();
            return target;
        }

        internal void AcceptFeed(Vector3 window)
        {
            if (herd.Data.AnimalsAsleep) return;
            var direction = Pen.Region.transform.InverseTransformPoint(window) - Animal.Offset;
            React(true);
            feedingYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        }

        void RefreshGrowth()
        {
            if (Animal.hatchedAt <= 0 || growthSample == long.MaxValue) return;
            long now = herd.Store.Now;
            if (growthSample == now) return;
            float scale = Animal.GrowthScale(now);
            // Resize the visible model, shadows and collider together. Pathing
            // reserves adult clearance from day one, so growth cannot cause overlap.
            transform.localScale = Vector3.one * scale;
            growthSample = scale >= 1 ? long.MaxValue : now;
        }

        public void Advance(float dt)
        {
            RefreshGrowth();
            if (Paused) return;
            bool night = herd.Data.AnimalsAsleep;
            if (night != overnight)
            {
                overnight = night;
                Play(night ? Activity.Sleep : Activity.Rest, 1.6f);
                transform.localPosition = Animal.Offset;
                model.localRotation = Quaternion.identity;
            }
            if (night || dt <= 0) return;
            timer -= dt;
            if (timer <= 0)
            {
                int step = cycle++ % 6;
                if (greetingWalk) React();
                else if (step == 1) Play(Activity.Eat, 2.4f);
                else if (step == 3) Play(Activity.Rest, 2.2f);
                else if (step == 5) Play(Activity.Rest, 4);
                else ChooseWalk();
            }

            float hop = 0;
            if (Current == Activity.Walk)
            {
                var from = Animal.Offset;
                var direction = target - from;
                float desired = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                Animal.yaw = Mathf.MoveTowardsAngle(Animal.yaw, desired, 285 * dt);
                if (Mathf.Abs(Mathf.DeltaAngle(Animal.yaw, desired)) < 36)
                {
                    gait += dt * 2.1f;
                    float phase = Mathf.Max(0, Mathf.Sin(gait * Mathf.PI * 2));
                    if (Animal.prefabKey == "Rabbit") hop = .115f * phase;
                    var next = Vector3.MoveTowards(from, target, Mathf.Min(.1f, dt * speed * (.75f + phase * .75f)));
                    if (herd.Free(Animal, Pen, next)) { Animal.x = next.x; Animal.z = next.z; }
                    else timer = 0;
                    if ((target - next).sqrMagnitude < .0001f) timer = 0;
                }
            }
            else if (Current == Activity.Eat && feedingYaw.HasValue)
            {
                Animal.yaw = Mathf.MoveTowardsAngle(Animal.yaw, feedingYaw.Value, 240 * dt);
            }
            else if (Current == Activity.Greet)
            {
                Animal.yaw = Mathf.MoveTowardsAngle(Animal.yaw, greetingYaw, 290 * dt);
                float phase = Mathf.Clamp01((1.1f - timer) * 2.6f);
                bool delighted = Animal.affection >= ZooAnimal.HappyBond;
                if (delighted && timer < .69f) phase = Mathf.Clamp01((.66f - timer) * 2.6f);
                hop = Mathf.Min(.17f, .12f / Mathf.Max(.5f, herd.Radius(Animal))) * Mathf.Sin(phase * Mathf.PI);
            }
            transform.SetLocalPositionAndRotation(Animal.Offset + Vector3.up * hop, Quaternion.Euler(0, Animal.yaw, 0));
            // Models without a dedicated eating clip turn to the donor and dip
            // their muzzle twice. Keep the navigation footprint on the ground.
            float bite = !actions && feedingYaw.HasValue ? Mathf.Pow(Mathf.Sin(Mathf.Clamp01((2.45f - timer) / 2) * 2 * Mathf.PI), 2) : 0;
            float tilt = Current == Activity.Greet && Animal.affection >= ZooAnimal.HappyBond
                ? 8 * Mathf.Sin(timer * 9.666f) * Mathf.Sin(timer * Mathf.PI / 1.3f) : 0;
            model.localRotation = Quaternion.Euler(9 * bite, 0, tilt);
        }

        void ChooseWalk()
        {
            var from = Animal.Offset;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                var angle = (float)rng.NextDouble() * 360;
                var goal = from + Quaternion.Euler(0, angle, 0) * Vector3.forward * (1.2f + (float)rng.NextDouble() * 2.5f);
                int samples = Mathf.CeilToInt(Vector3.Distance(from, goal) / .11f);
                bool clear = true;
                for (int i = 1; i <= samples; i++)
                    if (!herd.Free(Animal, Pen, Vector3.Lerp(from, goal, (float)i / samples))) { clear = false; break; }
                if (!clear) continue;
                target = goal;
                Play(Activity.Walk, 7);
                return;
            }
            Play(Activity.Rest, 1.5f);
        }

        void OnDestroy() { if (actions) Destroy(actions); }
    }
}
