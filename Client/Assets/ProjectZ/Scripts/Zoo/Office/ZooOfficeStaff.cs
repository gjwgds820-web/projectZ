using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using V = UnityEngine.Vector3;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit
{
    // The room is a view of the saved shift clock. Its animations never advance
    // a shift, change stress or claim a second rest benefit.
    internal sealed class ZooOfficeStaff : IDisposable
    {
        static readonly int RestCapacity = ZooState.BedroomsAt(ZooState.MaxOfficeExpansion);
        enum Pose { Chair, Sofa, Bed, Stretch, Floor, Work, Visit }

        readonly Transform root;
        readonly ZooGuestArt.Builder art = new();
        readonly Material cloth, contact;
        readonly Mesh shadow;
        Actor[] people = Array.Empty<Actor>();
        readonly List<int> resting = new(RestCapacity);
        readonly Mesh[] legs = new Mesh[(int)Pose.Floor + 1];
        float time;

        public ZooOfficeStaff(Transform parent)
        {
            root = Node(parent, "Resting keepers");
            cloth = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Keeper uniforms", enableInstancing = true };
            cloth.SetTexture("_BaseMap", art.Palette);
            cloth.SetFloat("_Smoothness", .08f);
            contact = Resources.Load<Material>("ZooGuestShadow");
            art.Disc(V.zero, .32f, .22f, 0, Cream, 16);
            shadow = art.Bake("Keeper contact");
        }

        public bool Refresh(ZooState data, long now, OfficePose[] layout, ZooKeeper focus = null,
            int room = 0, OfficePose[] personal = null)
        {
            resting.Clear();
            if (people.Length < data.keepers.Count) Array.Resize(ref people, data.keepers.Count);
            int count = 0, next = 0, privateBeds = 0;
            long rest = data.RestSeconds;
            for (int i = 0; i < data.keepers.Count; ++i)
            {
                var person = data.keepers[i];
                if (!person.Assigned || person.Unpaid || person.OnLeave(now)) continue;
                int number = data.EmployeeRoom(person);
                if (person.OnDuty(now, rest))
                {
                    if (person.IsJanitor || data.FieldPhase(person, now) >= 0) continue;
                    if (person.IsIncubating && data.visits.OpenNow)
                    {
                        int first = (int)(now / 10 % ZooIncubator.MaxCount);
                        for (int slotId = 0; slotId < ZooIncubator.MaxCount; ++slotId)
                        {
                            int bay = (first + slotId) % ZooIncubator.MaxCount;
                            if (data.IncubatorAt(bay)?.Occupied != true) continue;
                            Show(i, Pose.Stretch, ZooOfficeRoom.IncubatorPosition(bay) + 1.37f * V.right, V.left);
                            break;
                        }
                        continue;
                    }
                    int slot = ZooState.WorkstationIndex(i);
                    if (slot < layout.Length && layout[slot].placed)
                    {
                        var desk = layout[slot];
                        Show(i, Pose.Work, desk.Center + desk.Rotation * new V(0, .49f, ZooOfficeRoom.WorkChairZ),
                            desk.Rotation * V.forward);
                    }
                    else if (number > 0)
                    {
                        // Before the PC is installed, use the keeper's own seat.
                        var pieces = room == number && personal != null ? personal : data.Bedroom(number);
                        var chair = pieces[(int)StaffFurniture.LoungeChair];
                        if (chair.placed)
                            Show(i, Pose.Work, chair.Center + V.up * ZooOfficeRoom.LoungeSeatY, chair.Rotation * V.forward);
                    }
                    continue;
                }

                // Personal beds are reserved for their owners. The live draft
                // follows the furniture while editing, just like the common bed.
                if (number > 0)
                {
                    var furniture = room == number && personal != null ? personal : data.Bedroom(number);
                    var personalBed = furniture[(int)StaffFurniture.Bed];
                    if (personalBed.placed)
                    {
                        LieDown(i, personalBed);
                        ++privateBeds;
                        continue;
                    }
                }
                if (privateBeds + resting.Count < RestCapacity) resting.Add(i);
                else if (person == focus && resting.Count > 0) resting[resting.Count - 1] = i;
            }

            if (resting.Count != 0)
            {
                var bed = layout[(int)StaffFurniture.Bed];
                var sofa = layout[(int)StaffFurniture.Sofa];
                if (bed.placed) LieDown(resting[next++], bed);
                if (sofa.placed)
                    Seat(Pose.Sofa, sofa.Center + sofa.Rotation * new V(-.43f, .46f, -.12f), sofa.Rotation * V.back);
                RestOnChair(layout[(int)StaffFurniture.LoungeChair]);
                RestOnChair(layout[(int)StaffFurniture.LoungeChair2]);
                if (sofa.placed)
                    Seat(Pose.Sofa, sofa.Center + sofa.Rotation * new V(.43f, .46f, -.12f), sofa.Rotation * V.back);

                // Test the same rotated footprints used by the editor. The
                // staggered rows are far enough apart even with arms extended.
                int floor = 0;
                for (int row = 0; row < 6 && next < resting.Count; row++)
                for (int col = 0; col < 6 && next < resting.Count; col++)
                {
                    // Keep the passage from the nursery door to the lounge clear.
                    if (col == 0 && row < 2) continue;
                    var point = new V(-1.5f + col*1.69f + (row % 2)*.15f, 0, (row - 2.5f)*1.84f);
                    if (!OfficeFloor.ClearForKeeper(point, layout)) continue;
                    bool stretch = floor++ % 2 == 0;
                    Seat(stretch ? Pose.Stretch : Pose.Floor, point, new V(stretch ? .55f : .84f, 0, -1));
                }
            }
            foreach (var actor in people) actor?.EndRefresh();
            return count > 0;

            void LieDown(int index, OfficePose mattress) =>
                Show(index, Pose.Bed, mattress.Center + mattress.Rotation * new V(.10f, .54f, 0), mattress.Rotation * V.right);

            void RestOnChair(OfficePose chair)
            {
                if (chair.placed) Seat(Pose.Chair, chair.Center + V.up * ZooOfficeRoom.LoungeSeatY, chair.Rotation * V.forward);
            }

            void Seat(Pose pose, V surface, V forward)
            {
                if (next < resting.Count) Show(resting[next++], pose, surface, forward);
            }

            void Show(int index, Pose pose, V surface, V forward)
            {
                var actor = people[index] ??= new Actor(this);
                actor.Seat(data.keepers[index], pose, surface, forward, time);
                ++count;
            }
        }

        sealed class Round
        {
            public ZooPen pen;
            public ZooWalkways network;
            public readonly List<V> path = new();
            public long sample = -1;
            public int phase = -1;
            public ZooKeeper staff;
            public string assignment;
            public float length, approach;
            public bool tending;
            public ZooAnimal subject;
            long responded;
            public void Update(ZooWalkways roads, ZooPen target, V office, ZooHerd herd, bool start)
            {
                if (!start && pen == target && network == roads && subject?.habitatId == assignment) return;
                pen = target;
                network = roads;
                path.Clear();
                if (roads.CanVisit(target))
                    roads.Route(roads.NearestReachable(office), roads.Approach(target), path);
                target.AppendKeeperEntry(path);
                // Pick a reachable resident once per round, rather than chasing
                // a moving target across the pool or cutting through scenery.
                var t = target.Region.transform;
                var landing = target.KeeperLanding;
                var work = landing;
                float best = float.PositiveInfinity;
                subject = null;
                foreach (var animal in herd.Data.animals)
                {
                    if (animal.habitatId != assignment) continue;
                    var delta = animal.Offset - landing;
                    float distance = delta.magnitude;
                    float range = Mathf.Min(3.4f, distance - herd.Radius(animal) - .38f);
                    var direction = delta.normalized;
                    var candidate = landing;
                    for (float step=.16f; step <= range; step+=.16f)
                    {
                        var next = landing + direction * step;
                        if (!target.KeeperCanStand(next)) break;
                        candidate = next;
                    }
                    float score = distance + 2f * (candidate - animal.Offset).magnitude;
                    if (score >= best) continue;
                    subject = animal;
                    work = candidate;
                    best = score;
                }
                if (work != landing) path.Add(t.TransformPoint(work + V.up * .023f));
                length = 0;
                for (int i = 1; i < path.Count; i++) length += V.Distance(path[i-1], path[i]);
                // Reserve time for the actual crossing even on a very long road.
                approach = Mathf.Max(0, length - (work - landing).magnitude - 3.45f);
            }

            public void Sample(float phase, out V position, out V facing, out float speed)
            {
                float outer = Mathf.Min(9, approach / 2.4f);
                float inner = (length - approach) / 2.4f;
                float travel = Mathf.Min(phase, 30 - phase);
                float distance = travel < outer ? approach * travel / outer : approach + (travel - outer) * 2.4f;
                speed = 0;
                position = path[path.Count - 1];
                facing = subject == null ? pen.Region.transform.TransformDirection(-pen.KeeperBay.normal) :
                    pen.Region.transform.TransformPoint(subject.Offset) - position;
                tending = travel >= outer + inner;
                if (tending) return;
                for (int i = 1; i < path.Count; i++)
                {
                    var delta = path[i] - path[i-1];
                    float segment = delta.magnitude;
                    if (segment > .001f && distance <= segment)
                    {
                        position = path[i-1] + delta * (distance / segment);
                        facing = delta * (phase > 15 ? -1 : 1);
                        speed = travel < outer ? approach / outer : 2.4f;
                        break;
                    }
                    distance -= segment;
                }
            }

            // The saved automatic care transaction remains the sole source
            // of food and affection. Show one reaction to a real recent meal.
            public void Respond(long now, IReadOnlyDictionary<ZooAnimal,ZooResident> residents, V at)
            {
                if (!tending || subject == null || subject.habitatId != assignment ||
                    subject.needs.keeperMeal <= responded || now - subject.needs.keeperMeal > 5 ||
                    !residents.TryGetValue(subject, out var actor) || actor.Paused) return;
                actor.AcceptFeed(at);
                responded = subject.needs.keeperMeal;
            }
        }

        // This projects cleaning onto the same connected roads guests use. Only
        // zoo operations removes litter, so rendering never awards a second cleanup.
        sealed class Patrol
        {
            readonly List<V> path = new();
            ZooWalkways network;
            ZooKeeper staff;
            int next;
            V position, facing = V.forward, goal;
            bool sweeping;
            long checkAt;

            public void Move(ZooWalkways roads, V office, ZooKeeper keeper, long now, List<V> litter,
                int number, out V at, out V direction, out float speed)
            {
                bool changed = network != roads || staff != keeper;
                if (changed)
                {
                    network = roads;
                    staff = keeper;
                    position = roads.NearestReachable(office);
                }
                bool task = number < litter.Count;
                if (changed || sweeping != task || task && goal != litter[number] ||
                    !task && next >= path.Count && now >= checkAt)
                {
                    sweeping = task;
                    goal = task ? litter[number] :
                        changed || goal != roads.Gate ? roads.Gate : roads.NearestReachable(office);
                    roads.Route(position, task ? roads.NearestReachable(goal) : goal, path);
                    next = 0;
                    checkAt = now + 8;
                }
                const float pace = 2.1f;
                float step = pace * Time.deltaTime;
                while (step > 0 && next < path.Count)
                {
                    var delta = path[next] - position;
                    if (delta.sqrMagnitude > .0001f) facing = delta.normalized;
                    float distance = delta.magnitude;
                    if (distance > step) { position += facing * step; break; }
                    position = path[next++];
                    step -= distance;
                    if (next == path.Count) checkAt = now + 3;
                }
                at = position;
                direction = task && next == path.Count ? goal - at : facing;
                speed = next < path.Count ? pace : 0;
            }
        }

        Patrol[] patrols = Array.Empty<Patrol>();
        Round[] routes = Array.Empty<Round>();
        long sampledSecond = -1;
        float sampledAt;
        public void HideRounds()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        public void Rounds(ZooHerd herd, ZooWalkways roads, V office, IReadOnlyDictionary<ZooAnimal,ZooResident> residents)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            var data = herd.Data;
            long now = herd.Store.Now;
            if (now != sampledSecond) { sampledSecond = now; sampledAt = Time.unscaledTime; }
            time += Time.deltaTime;
            if (people.Length < data.keepers.Count)
            {
                Array.Resize(ref people, data.keepers.Count);
                Array.Resize(ref routes, data.keepers.Count);
                Array.Resize(ref patrols, data.keepers.Count);
            }
            int janitors = 0;
            for (int i = 0; i < data.keepers.Count; ++i)
            {
                var keeper = data.keepers[i];
                if (keeper.IsJanitor)
                {
                    if (!keeper.OnDuty(now, data.RestSeconds) || !roads.HasEntrance) continue;
                    var patrol = patrols[i] ??= new Patrol();
                    patrol.Move(roads, office, keeper, now, data.visits.ops.litter, janitors++,
                        out var place, out var heading, out float pace);
                    Show(i, keeper, place, heading, pace);
                    continue;
                }
                var route = routes[i] ??= new Round();
                if (route.sample != now || route.staff != keeper || route.assignment != keeper.habitatId ||
                    route.phase >= 0 && route.network != roads)
                {
                    route.sample = now;
                    route.staff = keeper;
                    route.assignment = keeper.habitatId;
                    int previous = route.phase;
                    route.phase = data.FieldPhase(keeper, now);
                    if (route.phase >= 0)
                    {
                        var pen = herd.Pen(keeper.habitatId);
                        if (herd.IsOpen(pen)) route.Update(roads, pen, office, herd, previous < 0 || previous > route.phase);
                        else route.phase = -1;
                    }
                }
                if (route.phase < 0) continue;
                route.Sample(route.phase + Mathf.Clamp01(Time.unscaledTime - sampledAt), out var point, out var direction, out float speed);
                if (!data.AnimalsAsleep) route.Respond(now, residents, point);
                Show(i, keeper, point, direction, speed, route.tending);
            }
            foreach (var actor in people) actor?.EndRefresh();

            void Show(int index, ZooKeeper person, V location, V forward, float pace, bool tending = false)
            {
                var actor = people[index] ??= new Actor(this);
                forward.y = 0;
                actor.Visit(person, root.InverseTransformPoint(location), root.InverseTransformDirection(
                    forward.sqrMagnitude < .001f ? V.forward : forward), pace, time, tending);
            }
        }

        public Transform FieldActor(int index) => index < people.Length ? people[index]?.Visible : null;
        public ZooPen FieldPen(int index) => routes[index]?.pen;
        public bool Tending(int index) => routes[index]?.tending == true;

        public void Tick(float deltaTime)
        {
            time += deltaTime;
            foreach (var actor in people) actor?.Animate(time);
        }

        public void Dispose()
        {
            foreach (var actor in people) actor?.Release();
            foreach (var leg in legs) if (leg) Object.Destroy(leg);
            if (walkingLeg) Object.Destroy(walkingLeg);
            if (root) Object.Destroy(root.gameObject);
            Object.Destroy(shadow);
            Object.Destroy(cloth);
            Object.Destroy(art.Palette);
        }

        static Transform Node(Transform parent, string name)
        {
            var t = new GameObject(name) { layer = parent.gameObject.layer }.transform;
            t.SetParent(parent, false);
            return t;
        }

        MeshFilter Part(Transform parent, string name, bool floor = false)
        {
            var go = Node(parent, name).gameObject;
            var filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = floor ? contact : cloth;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = !floor;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return filter;
        }

        sealed class Actor
        {
            readonly ZooOfficeStaff room;
            readonly Transform anchor;
            readonly MeshFilter lower, torso, head, shade, left, right;
            MeshFilter leftLeg, rightLeg;
            float stride, pace;
            Mesh shirt, face, arm;
            ZooKeeper keeper;
            Pose pose;
            bool seated, tending;
            float offset, speed;

            public Transform Visible => anchor.gameObject.activeInHierarchy ? anchor : null;

            public Actor(ZooOfficeStaff room)
            {
                this.room = room;
                anchor = Node(room.root, "Keeper");
                lower = room.Part(anchor, "Legs");
                torso = room.Part(anchor, "Uniform");
                head = room.Part(torso.transform, "Head");
                left = room.Part(torso.transform, "Left arm");
                right = room.Part(torso.transform, "Right arm");
                shade = room.Part(anchor, "Shadow", true);
                shade.sharedMesh = room.shadow;
            }

            public void EndRefresh()
            {
                if (!seated && anchor.gameObject.activeSelf) anchor.gameObject.SetActive(false);
                seated = false;
            }

            public void Release()
            {
                if (shirt) Object.Destroy(shirt);
                if (face) Object.Destroy(face);
                if (arm) Object.Destroy(arm);
            }

            public void Visit(ZooKeeper person, V at, V forward, float speed, float time, bool care)
            {
                tending = care;
                pace = speed;
                stride += Time.deltaTime * speed * 5.3f;
                if (!leftLeg)
                {
                    leftLeg = room.Part(anchor, "Left boot");
                    rightLeg = room.Part(anchor, "Right boot");
                    leftLeg.sharedMesh = rightLeg.sharedMesh = room.BootLeg();
                    leftLeg.transform.localPosition = V.left * .104f;
                    rightLeg.transform.localPosition = V.right * .104f;
                }
                Seat(person, Pose.Visit, at, forward, time);
            }

            public void Seat(ZooKeeper person, Pose action, V at, V forward, float time)
            {
                seated = true;
                if (keeper != person || pose != action)
                {
                    Release();
                    keeper = person;
                    pose = action;
                    anchor.name = person.name + " / " + pose;
                    offset = (person.style * .719f) % 14f;
                    speed = .86f + (person.style % 17) * .018f;
                    var (skin, hair, cap, cut) = ZooKeeperPortrait.Colors(person.style);
                    if (pose != Pose.Visit) lower.sharedMesh = room.Legs(pose == Pose.Work ? Pose.Chair : pose);
                    torso.sharedMesh = shirt = room.Uniform(pose, Rgb(skin), Rgb(cap));
                    head.sharedMesh = face = room.Face(person, pose, Rgb(skin), Rgb(hair), Rgb(cap), cut);
                    bool movingArms = pose is Pose.Stretch or Pose.Work or Pose.Visit;
                    left.gameObject.SetActive(movingArms);
                    right.gameObject.SetActive(movingArms);
                    arm = pose switch
                    {
                        Pose.Stretch or Pose.Visit => room.Arm(Rgb(skin), Rgb(cap)),
                        Pose.Work => room.TypingArm(Rgb(skin)),
                        _ => null
                    };
                    left.sharedMesh = right.sharedMesh = arm;
                    left.transform.localPosition = pose == Pose.Work ? Elbow(-1) : new V(-.19f, .36f, 0);
                    right.transform.localPosition = pose == Pose.Work ? Elbow(1) : new V(.19f, .36f, 0);
                    head.transform.localPosition = new V(0, .64f, pose == Pose.Bed ? .15f : .032f);
                }
                if (!anchor.gameObject.activeSelf) anchor.gameObject.SetActive(true);
                bool bed = pose == Pose.Bed;
                float height = bed ? .15f : pose is Pose.Stretch or Pose.Visit ? .69f : .104f;
                anchor.localPosition = at + V.up * height;
                anchor.localRotation = bed ? Quaternion.LookRotation(V.up, -forward) : Quaternion.LookRotation(forward);
                lower.transform.localRotation = bed ? Quaternion.Euler(5, 0, 0) : Quaternion.identity;
                lower.transform.localScale = pose is Pose.Chair or Pose.Sofa or Pose.Work
                    ? new V(1, (at.y + height) / .57f, 1) : V.one;
                shade.transform.localPosition = bed ? new V(0, 0, -.143f) : new V(0, -height + .008f, .04f);
                shade.transform.localRotation = bed ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
                shade.transform.localScale = bed ? new V(.84f, 1, 3.2f) : V.one;
                Animate(time);
            }

            public void Animate(float seconds)
            {
                if (!anchor.gameObject.activeSelf) return;
                float t = seconds * speed + offset;
                float breath = Mathf.Sin(t * 1.67f);
                float nod = Mathf.SmoothStep(0, 1, Mathf.Cos(.89f * t));
                float pitch, turn, tilt;
                switch (pose)
                {
                    case Pose.Visit:
                        float swing = pace > 0 ? Mathf.Sin(stride) * 25 : 0;
                        leftLeg.transform.localRotation = Quaternion.Euler(swing, 0, 0);
                        rightLeg.transform.localRotation = Quaternion.Euler(-swing, 0, 0);
                        float offer = Mathf.SmoothStep(0, 1, .5f + .5f * Mathf.Cos(t * 2.5f));
                        left.transform.localRotation = Quaternion.Euler(pace > 0 ? -swing : -48, 0, -11);
                        right.transform.localRotation = Quaternion.Euler(pace > 0 ? swing : -27 - 54 * offer, 0, 12);
                        pitch = pace > 0 ? 4 : 8 + 16 * offer;
                        turn = 5 * breath;
                        tilt = swing * .1f;
                        if (tending)
                        {
                            // Lean over a resident, bring one hand back to the
                            // waist, then extend the palm at muzzle height.
                            float stroke = Mathf.SmoothStep(0,1,.5f + .5f * Mathf.Sin(t * 3.3f));
                            pitch = 18 + 22 * stroke;
                            turn = Mathf.Lerp(-14, 7, stroke);
                            tilt = -5 * stroke;
                            left.transform.localRotation = Quaternion.Euler(-52,12,18);
                            right.transform.localRotation = Quaternion.Euler(-40 - 66*stroke, -15, -9);
                        }
                        break;
                    case Pose.Bed:
                        pitch = 1.3f * breath;
                        turn = -15;
                        tilt = 3;
                        break;
                    case Pose.Stretch:
                        float lift = Mathf.SmoothStep(0, 1, (.5f - .5f * Mathf.Cos(t * .82f) - .2f) / .54f);
                        float angle = Mathf.Lerp(12, 150, lift);
                        left.transform.localRotation = Quaternion.Euler(-6, 0, -angle);
                        right.transform.localRotation = Quaternion.Euler(-6, 0, angle);
                        pitch = 2 - lift * 9;
                        tilt = lift * Mathf.Sin(t * 1.38f) * 8;
                        turn = 3 * breath;
                        break;
                    case Pose.Work:
                        // Each forearm pivots at its own elbow. Brief pauses let
                        // the keeper glance up from the keyboard at the monitor.
                        float typing = Mathf.SmoothStep(0, 1, .65f + .7f * Mathf.Sin(1.9f * t));
                        float reach = 4 * typing;
                        left.transform.localRotation = Quaternion.Euler(reach * Mathf.Sin(21 * t), 18 + breath * 3, 0);
                        right.transform.localRotation = Quaternion.Euler(reach * Mathf.Sin(19 * t + 2), -18 + breath * 2, 0);
                        pitch = 4 + typing * 2 + breath;
                        turn = Mathf.Sin(t * .73f) * 4;
                        tilt = .6f * breath;
                        break;
                    case Pose.Floor:
                        pitch = 6 + breath;
                        turn = 15 * Mathf.Sin(.75f * t);
                        tilt = 4;
                        break;
                    default:
                        pitch = (pose == Pose.Sofa ? -8 : -4) + nod * 8 + breath;
                        turn = pose == Pose.Sofa ? -15 : 19;
                        tilt = -3 - nod * 5;
                        break;
                }
                torso.transform.localRotation = Quaternion.Euler(pitch, 0, tilt);
                torso.transform.localScale = new V(1, 1 + .011f * breath, 1 + .023f * breath);
                float dip = pose switch
                {
                    Pose.Bed => 7,
                    Pose.Stretch => -6,
                    Pose.Work => -6 + nod * 19,
                    _ => 4 + 15 * nod
                };
                head.transform.localRotation = Quaternion.Euler(dip + breath * 1.5f, turn, tilt * .6f);
            }
        }

        const int Ink = 0x35272B, Pine = 0x1F5147, Cream = 0xFFF5CF, Brass = 0xFFC341;
        const int Boot = 0x644133, Sole = 0x422F2D, Trousers = 0x3C5363;

        static int Rgb(Color32 c) => (c.r << 16) | (c.g << 8) | c.b;

        Mesh Face(ZooKeeper person, Pose pose, int skin, int hair, int hat, int cut)
        {
            bool nap = pose == Pose.Bed;
            art.Orb(V.zero, .248f, .23f, .24f, skin);
            art.Orb(new V(0, .055f, -.065f), .266f, .229f, .219f, hair);
            for (int s = -1; s <= 1; s += 2)
            {
                art.Orb(new V(.24f * s, -.018f, 0), .04f, .063f, .045f, skin);
                art.Orb(new V(.212f * s, .048f, .091f), .036f, .102f, .059f, hair);
                if (person.female)
                {
                    art.Orb(new V(s * .20f, -.078f, -.099f), .087f, .147f, .112f, hair);
                    if (cut != 0)
                    {
                        art.Orb(new V(s * .221f, -.18f, -.11f), .072f, .087f, .074f, hair);
                        art.Disc(new V(s * .221f, -.177f, -.11f), .074f, .076f, .024f, hat);
                    }
                }
                float x = s * .095f;
                if (pose is Pose.Floor or Pose.Work)
                {
                    art.Orb(new V(x, -.024f, .208f), .024f, .037f, .018f, Ink);
                    art.Orb(new V(x - .004f, -.011f, .222f), .009f, .009f, .008f, Cream);
                }
                else
                {
                    // Eyelids follow the curved face instead of floating as a planar decal.
                    art.Beam(new V(s * .055f, -.018f, .235f), new V(x, -.033f, .218f), .014f, .015f, Ink);
                    art.Beam(new V(x, -.033f, .218f), new V(s * .131f, -.016f, .19f), .014f, .015f, Ink);
                }
                art.Orb(new V(s * .14f, -.062f, .157f), .032f, .016f, .021f, 0xE4806A);
            }
            art.Orb(new V(0, -.089f, .197f), .029f, .012f, .012f, Ink);
            if (cut == 2)
                for (int i = -1; i <= 1; i++)
                    art.Orb(new V(.094f * i, .147f, .156f), .082f, .065f, .071f, hair);
            else
                art.Orb(new V(cut == 0 ? -.094f : .094f, .15f, .151f), .133f, .069f, .063f, hair);

            if (!nap)
            {
                art.Disc(new V(0, .144f, 0), .329f, .291f, .025f, Pine, 16);
                art.Disc(new V(0, .163f, 0), .331f, .293f, .022f, hat, 16);
                art.Disc(new V(0, .18f, 0), .235f, .223f, .133f, hat, 12, .72f);
                art.Disc(new V(0, .181f, 0), .244f, .229f, .059f, Pine, 12, .91f);
                for (int i = 0; i < person.grade; ++i)
                    art.Orb(new V((2*i - person.grade + 1) * .034f, .21f, .218f), .022f, .022f, .018f,
                        person.grade == 3 ? Brass : Cream);
            }
            return art.Bake("Keeper face");
        }

        Mesh Uniform(Pose pose, int skin, int hat)
        {
            art.Disc(new V(0, .017f, 0), .191f, .15f, .342f, hat, 10, 1.05f);
            art.Disc(new V(0, .354f, 0), .202f, .158f, .078f, hat, 10, .52f);
            art.Disc(new V(0, .36f, 0), .124f, .12f, .13f, skin, 10);
            art.Disc(new V(0, .392f, 0), .169f, .153f, .045f, Cream, 10, .84f);
            art.Disc(new V(0, .05f, 0), .197f, .157f, .038f, Boot, 10);
            art.Box(new V(0, .069f, .151f), .065f, .045f, .016f, Brass);
            art.Box(new V(-.091f, .277f, .133f), .088f, .078f, .019f, Pine);
            art.Box(new V(-.091f, .297f, .144f), .054f, .02f, .009f, Cream);
            for (int i = 0; i < 3; ++i)
                art.Orb(new V(0, .18f + i * .075f, .147f), .014f, .014f, .014f, Cream);

            if (pose != Pose.Stretch && pose != Pose.Visit)
            {
                bool nap = pose == Pose.Bed;
                for (int s = -1; s <= 1; s += 2)
                {
                    V shoulder = new(.184f * s, .352f, 0);
                    V elbow = pose == Pose.Work ? Elbow(s) : new V(.242f * s, .16f, nap ? .041f : .077f);
                    V palm = new(.094f * s, nap ? .175f : .093f, nap ? .205f : .26f);
                    art.Orb(shoulder, .076f, .068f, .077f, hat);
                    art.Beam(shoulder, elbow, .13f, .126f, hat);
                    art.Orb(elbow, .067f, .065f, .067f, skin);
                    if (pose == Pose.Work) continue;
                    art.Beam(elbow, palm, .086f, .088f, skin);
                    art.Orb(palm, .068f, .05f, .059f, skin);
                }
            }
            return art.Bake("Keeper shirt");
        }

        static V Elbow(int side) => new(.226f * side, .19f, .132f);

        Mesh TypingArm(int skin)
        {
            var wrist = new V(0, .134f, .281f);
            art.Beam(V.zero, wrist, .098f, .094f, skin);
            art.Orb(wrist, .05f, .047f, .049f, skin);
            art.Orb(wrist + new V(0, 0, .06f), .066f, .047f, .08f, skin);
            return art.Bake("Typing forearm");
        }

        Mesh Arm(int skin, int hat)
        {
            art.Orb(V.zero, .076f, .068f, .077f, hat);
            art.Disc(V.down * .184f, .063f, .064f, .19f, hat, 8, 1.18f);
            art.Disc(V.down * .188f, .064f, .065f, .031f, Cream);
            art.Disc(V.down * .419f, .045f, .047f, .239f, skin, 8, 1.25f);
            art.Orb(V.down * .443f, .06f, .079f, .062f, skin);
            return art.Bake("Stretching arm");
        }

        Mesh walkingLeg;
        Mesh BootLeg()
        {
            if (walkingLeg) return walkingLeg;
            art.Disc(V.down * .45f, .083f, .085f, .49f, Trousers, 10);
            art.Disc(V.down * .60f, .085f, .09f, .17f, Boot, 10);
            art.Box(new V(0, -.617f, .04f), .166f, .11f, .245f, Boot);
            art.Box(new V(0, -.674f, .04f), .17f, .03f, .25f, Sole);
            return walkingLeg = art.Bake("Keeper walking boot");
        }

        Mesh Legs(Pose pose)
        {
            int idx = (int)pose;
            if (legs[idx]) return legs[idx];
            art.Orb(V.zero, .189f, .103f, .135f, Trousers);
            for (int s = -1; s <= 1; s += 2)
            {
                V hip = new(s * .096f, 0, 0);
                if (pose == Pose.Floor)
                {
                    var knee = new V(s * .30f, .047f, .246f);
                    var shoe = new V(-s * .143f, 0, s < 0 ? .303f : .412f);
                    art.Beam(hip, knee, .163f, .162f, Trousers);
                    art.Orb(knee, .084f, .084f, .084f, Trousers);
                    art.Beam(knee, shoe, .122f, .117f, Trousers);
                    art.Orb(shoe, .102f, .074f, .08f, Boot);
                    continue;
                }
                bool seated = pose is Pose.Chair or Pose.Sofa;
                var joint = new V(s * .113f, seated ? -.02f : -.316f, seated ? .326f : .025f);
                var ankle = new V(s * .132f, seated ? -.476f : -.596f, seated ? .365f : 0);
                art.Beam(hip, joint, .163f, .16f, Trousers);
                art.Orb(joint, .081f, .086f, .082f, Trousers);
                art.Beam(joint, ankle, .135f, .14f, Trousers);
                art.Disc(ankle, .083f, .087f, .122f, Boot);
                art.Box(ankle + new V(0, -.015f, .034f), .166f, .114f, .24f, Boot);
                art.Box(ankle + new V(0, -.078f, .034f), .171f, .032f, .247f, Sole);
            }
            return legs[idx] = art.Bake("Keeper boots");
        }
    }
}
