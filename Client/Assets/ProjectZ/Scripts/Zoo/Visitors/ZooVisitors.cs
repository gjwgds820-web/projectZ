using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit
{
    [Flags]
    public enum ZooSale { Admission = 1, Kiosk = 2, Feed = 4, Set = 8, Vip = 16 }

    // A family shares a route and speed. Children never spawn independently.
    public sealed partial class ZooVisitors : IDisposable
    {
        enum Stage { Ramp, Counter, Enter, Snack, Order, Enjoy, Exhibit, Tour, Watch, Feed, Exit, Pier, Wait, Embark }
        const float FeedSeconds = 3.5f;
        const float Shutter = .48f;
        sealed class Party
        {
            public Stage stage;
            public long trip;
            public int seat, next, buyers;
            public bool checkedLitter;
            public float wait, speed, stride, lane;
            public Vector3 pos, forward = Vector3.forward;
            public Transform[] people;
            public List<Vector3> path;
            public ZooKiosk stop;
            public int buyerMask;
            public float duration;
            public ZooAnimal subject;
            public ZooReaction reaction;
            public bool photographed, reviewed;
            public readonly HashSet<ZooKiosk> seen = new();
            public ZooPen pen;
            public readonly HashSet<ZooPen> visited = new();
            public ZooFeedPass[] passes;
            public ZooSetPass setPass;
            public Transform vipBadge;
            public bool vipSeat;
            public bool Vip => setPass?.Vip == true;
            public ZooSale Sale(ZooSale kind) => Vip ? kind | ZooSale.Vip : kind;
            public int customer;
            public ZooAnimal recipient;
            public Vector3 landing;
            public bool delivered;
            public int viewpoint, direction;
            public int lookout;
            public float lookoutPause;
            public Vector3 circuitOrigin;
            public int Count => passes.Length;

            public void Go(Stage dest, List<Vector3> points)
            {
                stage = dest;
                path = points;
                next = 0;
                lookout = 0;
                lookoutPause = 0;
                wait = 0;
            }
        }

        public readonly ZooHarbor Harbor;
        public ZooWalkways Roads { get; private set; }
        public bool Operating { get; private set; }
        public int Inside { get; private set; }
        public int Waiting { get; private set; }
        public int Active
        {
            get
            {
                int total = 0;
                foreach (var party in parties) total += party.Count;
                return total;
            }
        }
        public readonly Dictionary<Transform, ZooKiosk> Stands = new();
        public Transform Counter { get; private set; }
        readonly ZooHerd herd;
        readonly ZooVisits data;
        readonly ZooMap map;
        readonly ZooPlacement placement;
        readonly ZooGuestArt art = new();
        internal Transform BondProp(Transform parent, bool treat) => art.BondProp(parent, treat);
        readonly Transform root, guests;
        readonly List<Party> parties = new();
        // Photographs describe this live visit simulation only, never a second source of income.
        readonly Dictionary<string, int> photos = new();
        public int Photos(ZooAnimal animal) => animal?.id != null && photos.TryGetValue(animal.id, out int count) ? count : 0;
        public int Admirers(ZooAnimal animal)
        {
            if (animal == null || !animal.Exhibited) return 0;
            int total = 0;
            foreach (var p in parties)
                if (p.pen?.Region.habitatId == animal.habitatId &&
                    (p.stage == Stage.Watch && p.subject == animal || p.stage == Stage.Feed && p.recipient == animal))
                    total += p.Count;
            return total;
        }
        readonly System.Random random = new();
        readonly IReadOnlyDictionary<ZooAnimal,ZooResident> residents;
        readonly Action<Vector3, int, int, ZooSale> receipt;
        readonly Action failed;
        readonly Camera view;
        readonly AudioSource footsteps;
        readonly AudioClip[] steps;
        float footDelay;
        bool hunting;
        int stepClip;
        long unloading = -1;
        float releaseIn, boardIn;
        int seat;

        public ZooVisitors(Camera view, ZooMap map, ZooHerd herd, ZooPlacement placement,
            IReadOnlyDictionary<ZooAnimal,ZooResident> residents, Action<Vector3, int, int, ZooSale> receipt, Action failed)
        {
            this.map = map;
            this.herd = herd;
            this.placement = placement;
            this.residents = residents;
            this.receipt = receipt;
            this.failed = failed;
            data = herd.Data.visits;
            ResumeReviews();
            root = new GameObject("Park visitors").transform;
            root.SetParent(map.transform, false);
            guests = new GameObject("Ferry passengers").transform;
            guests.SetParent(root, false);
            this.view = view;
            // Footsteps Pack Expanded, SingleSteps / EarthgroundSteps. One shared, rate-limited source.
            steps = Resources.LoadAll<AudioClip>("ZooFootsteps");
            footsteps = root.gameObject.AddComponent<AudioSource>();
            footsteps.playOnAwake = false;
            footsteps.spatialBlend = 0;
            Harbor = map.GetComponentInChildren<ZooHarbor>();
            Harbor.RestoreVisit(data);
            UpdatePort();
            Rebuild();
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            art.Dispose();
        }

        Transform Stand(bool ticket, int level, Vector3 position, Quaternion angle, ZooKioskKind kind = ZooKioskKind.Snack)
        {
            var t = ticket || kind == ZooKioskKind.Snack
                ? art.Booth(root, ticket, level)
                : ZooAmenityArt.Create(kind, root, position, angle, level);
            t.SetPositionAndRotation(position, angle);
            var b = t.gameObject.AddComponent<BoxCollider>();
            b.center = Vector3.up * .85f;
            b.size = new Vector3(1.55f, 1.7f, 1.2f);
            // The canopy projects over the path. Make the roof selectable while keeping
            // the space underneath available to pedestrians and ground editing.
            if (!ticket && kind == ZooKioskKind.Rest)
            {
                var roof = t.gameObject.AddComponent<BoxCollider>();
                roof.center = new Vector3(0, 1.82f, .63f);
                roof.size = new Vector3(1.55f, .26f, 2.17f);
            }
            return t;
        }

        public Transform SampleStand(Vector2Int cell, ZooKiosk copy = null) =>
            Stand(false, copy?.level ?? 1, Roads.KioskPosition(cell), Roads.KioskRotation(cell),
                copy?.kind ?? herd.Data.pendingKioskKind);

        public void UpdatePort()
        {
            Harbor.SetLevel(data.port);
            if (Counter) Object.Destroy(Counter.gameObject);
            Counter = Stand(true, data.port, Harbor.BoothPosition, Harbor.BoothRotation);
        }

        // Do not display paused figures over a path the player has just removed.
        public void SetEditing(bool editing)
        {
            if (!editing) return; // Rebuild restores the clock after checking the new graph.
            Harbor.enabled = false;
            guests.gameObject.SetActive(false);
        }

        public void Rebuild()
        {
            Roads = new ZooWalkways(map, placement);
            Roads.RehomeBins(data.ops);
            RefreshShops();
            RefreshDestinations(true);
        }

        // Resident changes do not rebuild the path graph or snack stands.
        public void RefreshExhibits() => RefreshDestinations(false);

        void RefreshDestinations(bool roadsChanged)
        {
            Operating = herd.Data.parkOpened && CanWelcomeGuests;
            Harbor.SetService(Operating && (data.OpenNow || parties.Count > 0));
            guests.gameObject.SetActive(Operating);
            if (!Operating)
            {
                foreach (var p in parties)
                {
                    ReviewVisit(p);
                    RemovePeople(p);
                }
                parties.Clear();
                Inside = Waiting = 0;
                unloading = -1;
                return;
            }
            foreach (var p in parties)
            {
                if (p.stage == Stage.Watch && !WatchingResident(p))
                {
                    p.subject = null;
                    p.wait = 0;
                }
                bool touring = p.stage is Stage.Tour or Stage.Watch or Stage.Feed ||
                    p.stage == Stage.Exhibit && p.next >= p.path.Count - 2;
                if (!roadsChanged)
                {
                    if (p.pen == null || Roads.CanView(p.pen, herd)) continue;
                    // Redirect on the main path. Anyone on a loop walks back to
                    // its entrance, skipping the now-empty viewing stops.
                    if (p.stage == Stage.Exhibit && !touring) Visit(p);
                    if (p.stage == Stage.Watch) p.wait = 0;
                    continue;
                }
                if (touring && Roads.CanVisit(p.pen))
                {
                    // A moved circuit is rigid in habitat space.
                    var delta = p.pen.Region.transform.position - p.circuitOrigin;
                    p.circuitOrigin += delta;
                    p.pos += delta;
                    for (int i = p.next; i < p.path.Count; ++i) p.path[i] += delta;
                    Pose(p, 0, false);
                    continue;
                }
                if (p.stage < Stage.Snack || p.stage > Stage.Exit) continue;
                // If the paving underneath a paid guest was erased, re-enter at the
                // arch during the edit transition. Never walk across the gap or pay twice.
                if (touring || !Roads.OnNetwork(p.pos))
                {
                    if (p.stage == Stage.Feed) EndFeed(p);
                    p.pos = Roads.Gate;
                    p.pen = null;
                    p.Go(p.stage == Stage.Exit ? Stage.Exit : Stage.Enter, new() { Roads.Gate });
                }
                switch (p.stage)
                {
                    case Stage.Snack: case Stage.Order:
                        if (!Roads.CanView(p.pen, herd)) p.pen = null;
                        RedirectOrder(p);
                        break;
                    // A completed transaction must not be replayed when the path changes.
                    case Stage.Enjoy: case Stage.Exhibit: Visit(p); break;
                    case Stage.Exit: p.Go(Stage.Exit, Roads.Route(p.pos, Roads.Gate, p.path)); break;
                }
                Pose(p, 0, false);
            }
        }

        // Keep the original purchase roll. Never collect payment at an abandoned counter.
        void RedirectOrder(Party p)
        {
            if (data.kiosks.Contains(p.stop) && Roads.CanBuild(p.stop.cell))
            {
                var path = Roads.Route(p.pos, Roads.Spot(p.stop.cell), p.path);
                if (path.Count > 0) { p.Go(Stage.Snack, path); return; }
            }
            p.stop = null;
            Visit(p);
        }

        public void RefreshShops(ZooKiosk changed = null)
        {
            if (changed != null)
                foreach (var p in parties)
                    if (p.stop == changed && p.stage is Stage.Snack or Stage.Order)
                        RedirectOrder(p);
            foreach (var stand in Stands.Keys)
            {
                stand.gameObject.SetActive(false);
                Object.Destroy(stand.gameObject);
            }
            Stands.Clear();
            foreach (var kiosk in data.kiosks)
                Stands.Add(Stand(false, kiosk.level, Roads.KioskPosition(kiosk.cell), Roads.KioskRotation(kiosk.cell), kiosk.kind), kiosk);
        }

        // The manifest may have changed by the time a party first becomes visible.
        void CreatePeople(Party p)
        {
            int seed = unchecked((int)p.trip * 13 + p.seat * 7);
            var age = p.seat % 4 == 2 ? ZooAge.Senior : ZooAge.Adult;
            var leader = art.Guest(guests, age, seed, p.vipSeat);
            p.vipBadge = p.vipSeat ? art.VipBadge(leader) : null;
            p.people = p.Count == 2 ? new[] { leader, art.Guest(guests, ZooAge.Child, seed + 5) } : new[] { leader };
        }

        static void RemovePeople(Party p)
        {
            if (p.people == null) return;
            foreach (var guest in p.people)
            {
                guest.gameObject.SetActive(false);
                Object.Destroy(guest.gameObject);
            }
        }

        // Boarding order matches the persisted seat prefix. One family, one senior,
        // one adult per four seats, plus a final family on the largest ship.
        void Unload()
        {
            int kind = seat % 4;
            var party = new Party
            {
                trip = unloading, seat = seat, pos = Harbor.Landing, stride = seat,
                vipSeat = data.IsVip(seat),
                speed = kind == 2 ? 1.86f : kind == 0 ? 2.03f : 2.22f,
                passes = new ZooFeedPass[kind == 0 ? 2 : 1],
                lane = kind == 2 ? -.34f : kind == 0 ? .07f : .38f
            };
            if (!hunting) CreatePeople(party);
            for (int i = 0; i < party.Count; i++) party.passes[i] = new ZooFeedPass();
            if (awaitingWelcome && welcomeParty == null)
            {
                awaitingWelcome = false;
                welcomeParty = party;
            }
            party.Go(Stage.Ramp, new List<Vector3>(4) { party.pos, Harbor.GatePoint(1), Harbor.GatePoint(2), Harbor.TicketPoint });
            parties.Add(party);
            seat += party.Count;
            releaseIn = ZooVisitorRules.Current.PartyInterval(herd.Data.zooLevel);
        }

        public void Tick(float dt)
        {
            // Keep the first morning for the tutorial. Once opened, even a closed or
            // disconnected park advances independently of ship speed and the visitor list.
            if (hunting || !herd.Data.parkOpened) return;
            TickStep(dt);
        }

        internal const double HuntStepSeconds = 3d / 16;

        internal void TickDuringHunt(double seconds)
        {
            if (!(seconds > 0 && seconds <= HuntingSessionTimeline.DurationSeconds)) return;
            hunting = true;
            // One exact binary step divides all three sailing times. Substep long
            // updates so a landing, customer or closing time cannot be skipped.
            while (seconds > HuntStepSeconds)
            {
                TickStep(HuntStepSeconds);
                seconds -= HuntStepSeconds;
            }
            TickStep(seconds);
        }

        internal void ResumeAfterAbsence(long priorTrip)
        {
            // A boarding group can still be walking to the ticket counter when
            // the app pauses. Offline accounting has already consumed its seats.
            bool departed = priorTrip != data.voyage || !data.OpenNow || data.pendingOpening;
            for (int i = parties.Count - 1; i >= 0; --i)
            {
                Party party = parties[i];
                if (!departed && party.stage is not (Stage.Ramp or Stage.Counter)) continue;
                ReviewVisit(party);
                RemovePeople(party);
                parties.RemoveAt(i);
            }
            Harbor.RestoreVisit(data);
            RefreshExhibits();
            unloading = Harbor.Docked ? Harbor.VisitIndex : -1;
            seat = data.issued;
            releaseIn = .45f;
            boardIn = 0;
            if (departed) Inside = Waiting = 0;
        }

        public void ResumeAfterHunt()
        {
            if (!hunting) return;
            hunting = false;
            foreach (var p in parties)
            {
                if (p.people == null) CreatePeople(p);
                // A held prop or thrown pellet may have finished while away.
                else foreach (var member in p.people) art.Pose(member, 0, true);
                Pose(p, 0, p.next < p.path.Count, snap: true);
            }
        }

        void TickStep(double seconds)
        {
            double from = data.playSeconds;
            data.AdvanceClock(seconds);
            TickParkServices(from, seconds);
            if (data.pendingOpening && data.OpenNow && Operating)
            {
                unloading = -1;
                Harbor.BeginDay(data, Operating);
                data.pendingOpening = false;
            }
            if (!Operating) return;
            if (data.ops.stopped && data.OpenNow && herd.Data.Gold >= data.ops.Fare(data.ship))
            {
                data.ops.stopped = false;
                Harbor.SetService(true);
            }
            if (Harbor.enabled)
            {
                Harbor.AdvanceTraffic(seconds + data.sailingWhileAway);
                data.sailingWhileAway = 0;
                Harbor.RecordVisit(data);
                if (data.OpenNow && !data.ops.Paid(data.voyage) && data.PassengerLimit > 0 &&
                    (Harbor.Inbound || Harbor.Docked))
                {
                    if (herd.Data.Gold < data.ops.Fare(data.ship))
                    {
                        data.ops.stopped = true;
                        Harbor.SetService(false);
                    }
                    else if (Harbor.Docked && !herd.Store.PayFerry(data.voyage, data.ship))
                    {
                        Harbor.SetService(false);
                        data.ops.stopped = true;
                        failed();
                        return;
                    }
                }
            }
            float dt = (float)seconds;
            if (dt <= 0) return;
            if (!data.OpenNow && parties.Count == 0 && Harbor.Offshore)
            {
                Harbor.SetService(false);
                return;
            }
            if (data.OpenNow && Harbor.Docked && unloading != Harbor.VisitIndex)
            {
                unloading = Harbor.VisitIndex;
                seat = data.issued;
                releaseIn = .45f;
            }
            footDelay -= dt;
            releaseIn -= dt;
            boardIn -= dt;
            if (data.OpenNow && Harbor.Docked && seat < data.PassengerLimit && releaseIn <= 0 &&
                data.elapsed % Harbor.VisitSeconds < Harbor.dockSeconds - 2f) Unload();

            Inside = Waiting = 0;
            for (int i = 0; i < parties.Count;)
            {
                Party p = parties[i];
                if (!Advance(p, dt))
                {
                    ReviewVisit(p);
                    RemovePeople(p);
                    parties.RemoveAt(i);
                    continue;
                }
                if (p.stage == Stage.Wait) Waiting += p.Count;
                if (p.stage >= Stage.Enter && p.stage <= Stage.Exit) Inside += p.Count;
                i++;
            }
        }

        bool Advance(Party p, float dt)
        {
            if (!data.OpenNow)
            {
                // Parties already at the pier join the return queue without buying a ticket.
                // Guests on the recessed viewing loop leave at its gate, never across the pen.
                if (p.stage is Stage.Ramp or Stage.Counter) QueueForFerry(p, false);
                else if (p.stage is Stage.Snack or Stage.Order ||
                    p.stage == Stage.Exhibit && p.next < p.path.Count - 2) Visit(p);
                else if (p.stage == Stage.Watch) p.wait = 0;
            }
            if (p.path.Count == 0) return false;
            if (!p.checkedLitter && p.stage == Stage.Exhibit && p.next > 0 &&
                p.next >= 1 + (p.path.Count - 1) * ((int)(p.trip % 5) + 1) / 7)
                DropLitter(p);
            // Roll on the public path in both directions, never on the viewing deck.
            // Returning past the same counter cannot grant an additional roll.
            if (p != welcomeParty && data.OpenNow && (p.stage == Stage.Exit ||
                p.stage == Stage.Exhibit && p.next < p.path.Count - 2))
            {
                foreach (var shop in data.kiosks)
                {
                    if (p.seen.Contains(shop) || !Roads.CanBuild(shop.cell) || (Roads.Spot(shop.cell) - p.pos).sqrMagnitude > 16) continue;
                    if (TryStop(p, shop)) break;
                }
            }
            if (p.lookoutPause > 0 && data.OpenNow)
            {
                p.lookoutPause -= dt;
                Pose(p, dt, false);
                return true;
            }
            bool walking = p.next < p.path.Count;
            if (walking)
            {
                float step = p.speed * dt * (p == welcomeParty && p.stage is Stage.Enter or Stage.Exhibit ? 1.7f : 1);
                while (step > 0 && p.next < p.path.Count)
                {
                    var offset = p.path[p.next] - p.pos;
                    float distance = offset.magnitude;
                    if (distance > .001f)
                    {
                        var forward = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
                        if (forward.sqrMagnitude > .5f) p.forward = forward;
                        p.pos = Vector3.MoveTowards(p.pos, p.path[p.next], step);
                    }
                    if (step < distance) break;
                    p.pos = p.path[p.next];
                    step -= distance;
                    p.next++;
                    if (p.next == p.lookout && data.OpenNow)
                    {
                        // Stop on the actual promenade. This is an extra view,
                        // never another feeding roll or a second admission.
                        p.lookout = 0;
                        p.lookoutPause = 1.6f;
                        Face(p, p.pen.Region.transform.TransformPoint(p.pen.Centre));
                        break;
                    }
                }
                if (!hunting)
                {
                    int foot = (int)(p.stride / Mathf.PI);
                    p.stride += dt * p.speed * 5.5f;
                    if (foot != (int)(p.stride / Mathf.PI) && p.stage >= Stage.Snack && p.stage <= Stage.Exit)
                        Footfall(p.pos);
                }
            }
            if (p.next >= p.path.Count)
            {
                p.wait -= dt;
                if (p.stage == Stage.Watch) Observe(p);
                if (p.wait <= 0 && !Arrived(p)) return false;
            }
            Pose(p, dt, walking);
            return true;
        }

        void Pose(Party p, float dt, bool walking, bool snap = false)
        {
            if (hunting) return;
            var facing = Quaternion.LookRotation(p.forward);
            bool watching = p.stage == Stage.Watch || p.stage == Stage.Feed;
            bool react = p.stage == Stage.Watch && p.subject != null;
            bool reverseLane = watching && p.Count == 2 &&
                p.pen.Region.transform.TransformDirection(p.pen.Circuit.Facing(p.viewpoint)).x < -.9f;
            float turn = snap ? 1 : 1 - Mathf.Exp(-15 * dt);
            for (int i = 0; i < p.Count; ++i)
            {
                var t = p.people[i];
                float lane = p.Count == 2 ? (i == 0 ? -.23f : .23f) : 0;
                // Do not swap family members as the subject moves around their stop.
                if (reverseLane) lane = -lane;
                // Keep right on the narrow loop so clockwise and counter-clockwise
                // families can pass. Ease back to centre as they turn onto a deck.
                if (p.stage == Stage.Tour)
                {
                    float passing = Mathf.Clamp01(Mathf.Min(p.next, p.path.Count-p.next-1)*.5f);
                    lane = Mathf.Lerp(lane+p.lane*.60f, .345f+lane*.74f,passing);
                }
                else if (p.stage == Stage.Enter && p.next == 0)
                    // Spread out only once past the ticket booth.
                    lane += p.lane * Mathf.Clamp01(1 - Vector3.Distance(p.pos, p.path[0]) / 2);
                else if (p.stage >= Stage.Enter && p.stage <= Stage.Exit)
                    lane += watching ? p.lane * .63f : p.lane;
                if (p.stage == Stage.Counter) lane -= .1f;
                // Ease each person's lateral offset through the same turn as
                // their body, rather than jumping between two offset lanes.
                t.rotation = Quaternion.Slerp(t.rotation, facing, turn);
                t.position = p.pos + t.rotation * new Vector3(lane, 0, -i * .11f);
                bool enjoying = p.stage == Stage.Enjoy && (p.buyerMask & (1 << i)) != 0;
                art.Pose(t, p.stride + i, walking, react || enjoying);
                if (p.stage == Stage.Feed) FeedPose(p, i, t);
                else if (react)
                {
                    var action = i > 0 && p.reaction == ZooReaction.Photo ? ZooReaction.Cheer : p.reaction;
                    art.WatchPose(t, action, 1 - p.wait / p.duration, Shutter, view.transform.rotation, i == 0);
                }
                else if (enjoying)
                    art.EnjoyPose(t, p.stop.kind, 1 - p.wait / p.duration,
                        i == 0 && (p.seat % 4 == 2 || (p.trip + p.seat) % 2 == 0));
            }
            if (p.vipBadge) art.PoseVipBadge(p.vipBadge, p.people[0], view);
        }

        void Footfall(Vector3 pos)
        {
            if (steps.Length == 0 || footDelay > 0 || view.orthographicSize >= 14) return;
            var point = view.WorldToViewportPoint(pos);
            if (point.z < 0 || point.x <= 0 || point.x >= 1 || point.y <= 0 || point.y >= 1) return;
            float volume = Mathf.InverseLerp(14, 5, view.orthographicSize);
            footsteps.panStereo = (point.x - .5f) * .8f;
            footsteps.PlayOneShot(steps[stepClip++ % steps.Length], .23f * volume);
            footDelay = .19f;
        }

#if UNITY_EDITOR
        // Sample during play, including mid-turn, after edits, and while guests
        // are feeding. Check each rendered person as well as the family anchor.
        public void ValidatePaths()
        {
            if (Operating != (herd.Data.parkOpened && CanWelcomeGuests))
                throw new InvalidOperationException("Ferry service does not match the reachable exhibits");
            if (!Operating && (Active != 0 || Harbor.enabled || Harbor.fleet.Any(f => f.root && f.root.gameObject.activeSelf)))
                throw new InvalidOperationException("Guests or ferries in a disconnected park");
            if (!guests.gameObject.activeSelf) return;
            var pier = Harbor.ToGate;
            var queue = Harbor.ExitQueue;
            foreach (var party in parties)
            {
                if (party.path.Count == 0 || party.pen != null && !Roads.CanVisit(party.pen))
                    throw new InvalidOperationException("Unreachable visitor destination in " + party.stage);
                Check(party.pos, true);
                if (!hunting)
                    foreach (var member in party.people) Check(member.position, false);

                void Check(Vector3 point, bool centre)
                {
                    bool Near(Vector3 a, Vector3 b, float radius)
                    {
                        var delta = point - a;
                        var span = b - a;
                        delta.y = span.y = 0;
                        float t = Mathf.Clamp01(Vector3.Dot(delta, span) / Mathf.Max(.00001f, span.sqrMagnitude));
                        return (delta - span*t).sqrMagnitude <= radius*radius;
                    }
                    if (party.stage <= Stage.Enter || party.stage >= Stage.Pier)
                    {
                        for (int i = 1; i < pier.Length; i++)
                            if (Near(pier[i-1], pier[i], .65f)) return;
                        if (Near(pier[7], pier[6] + Vector3.left*.76f, .65f) ||
                            Near(pier[6] + Vector3.left*.76f, Harbor.ExitShore, .65f) ||
                            Near(Harbor.ExitShore, Harbor.ExitApproach, .65f) ||
                            Near(Harbor.ExitApproach, queue, 1.5f) ||
                            Near(queue, Harbor.WaitingSpot(9), 1.38f) ||
                            Near(queue, pier[1], .76f) ||
                            Near(pier[1], Harbor.ExitApproach, .76f)) return;
                    }
                    else
                    {
                        if (centre ? Roads.OnNetwork(point) : Roads.NearTrail(point, .71f)) return;
                        if (party.pen != null)
                        {
                            var circuit = party.pen.Circuit;
                            point = party.pen.Region.transform.InverseTransformPoint(point);
                            var loop = circuit.Points;
                            for (int i = 0; i < loop.Length; ++i)
                                if (Near(loop[i], loop[(i+1)%loop.Length], ZooCircuit.HalfWidth)) return;
                            for (int i = 0; i < circuit.Stops.Length; ++i)
                            {
                                var view = circuit.View(i);
                                var step = view - circuit.Facing(i) * .85f;
                                if (Near(view, step, .76f) || Near(step, loop[circuit.Stops[i]], .76f)) return;
                            }
                        }
                    }
                    throw new InvalidOperationException($"Visitor off path at {point} in {party.stage}, group {party.seat}");
                }
            }
        }
#endif

        bool TryStop(Party p, ZooKiosk shop)
        {
            // One independent roll per guest at each encountered shop, never once per frame.
            if (!Roads.CanBuild(shop.cell) || !p.seen.Add(shop) || !shop.Serving) return false;
            p.buyers = p.buyerMask = 0;
            int rate = ZooPlacement.ServiceRate(data.kiosks, shop);
            for (int i = 0; i < p.Count; i++)
                if ((p.Vip && shop.UnitPrice > 0) || random.Next(100) < rate)
                {
                    p.buyers++;
                    p.buyerMask |= 1 << i;
                }
            if (p.buyers == 0) return false;
            var path = Roads.Route(p.pos, Roads.Spot(shop.cell));
            if (path.Count == 0) return false;
            p.stop = shop;
            p.Go(Stage.Snack, path);
            return true;
        }

        void Visit(Party p)
        {
            if (!data.OpenNow)
            {
                p.pen = null;
                p.Go(Stage.Exit, Roads.Route(p.pos, Roads.Gate, p.path));
                return;
            }
            if (!Roads.CanView(p.pen, herd))
            {
                p.pen = null;
                // Weighted reservoir sampling for the first stop, then the closest
                // unvisited gate. Everyone still tours all reachable enclosures.
                int totalWeight = 0;
                float nearest = float.PositiveInfinity;
                var pens = placement.OpenPens;
                for (int i = 0; i < pens.Count; i++)
                {
                    var pen = pens[i];
                    if (p.visited.Contains(pen) || !Roads.CanView(pen, herd)) continue;
                    if (p.visited.Count == 0)
                    {
                        int weight = ZooPopularity.VisitWeight(herd.Data, pen.Region.habitatId, pen);
                        if (weight > 0 && random.Next(totalWeight += weight) < weight) p.pen = pen;
                        continue;
                    }
                    float distance = (pen.Gate.position - p.pos).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    p.pen = pen;
                }
                if (p.pen == null)
                {
                    p.Go(Stage.Exit, Roads.Route(p.pos, Roads.Gate, p.path));
                    return;
                }
            }
            // Shops can interrupt the inbound walk, never the circuit itself.
            p.viewpoint = 0;
            p.direction = ((p.trip + p.seat + p.seat/4) & 1) == 0 ? 1 : -1;
            if ((p.pen.District & ZooDistrict.Access) != 0)
            {
                int pressure = 0;
                foreach (var other in parties)
                    if (other != p && other.pen == p.pen)
                        pressure += other.direction * other.Count;
                if (pressure != 0) p.direction = pressure > 0 ? -1 : 1;
            }
            p.circuitOrigin = p.pen.Region.transform.position;
            var root = p.pen.Region.transform;
            var loop = p.pen.Circuit;
            var path = Roads.Route(p.pos, Roads.Approach(p.pen), p.path);
            if (path.Count == 0)
            {
                p.Go(Stage.Exit, Roads.Route(p.pos, Roads.Gate, p.path));
                return;
            }
            path.Add(root.TransformPoint(loop.View(0)-loop.Facing(0)*.85f));
            path.Add(root.TransformPoint(loop.View(0)));
            p.Go(Stage.Exhibit, path);
        }

        static void Face(Party p, Vector3 point)
        {
            Vector3 dir = Vector3.ProjectOnPlane(point - p.pos, Vector3.up);
            if (dir.sqrMagnitude > .01f) p.forward = dir.normalized;
        }

        bool WatchingResident(Party p) => p.subject != null &&
            p.subject.habitatId == p.pen.Region.habitatId &&
            residents.TryGetValue(p.subject, out var actor) && actor;

        void Watch(Party p, bool populated)
        {
            p.stage = Stage.Watch;
            p.subject = null;
            p.wait = 0;
            if (!populated) return;

            // Each window gives the family another viewing angle. Keep the physical stop
            // on the walkway even when the selected resident walks to the other side.
            int totalWeight = 0;
            foreach (var animal in herd.Data.animals)
            {
                if (animal.habitatId != p.pen.Region.habitatId ||
                    !residents.TryGetValue(animal, out var actor) || !actor) continue;
                int weight = ZooPopularity.Score(herd.Data, animal);
                if (weight > 0 && random.Next(totalWeight += weight) < weight) p.subject = animal;
            }
            if (p.subject == null) return;
            int score = ZooPopularity.Score(herd.Data, p.subject);
            int reaction = random.Next(100);
            if ((p.pen.District & ZooDistrict.Pond) != 0) reaction = Math.Max(0, reaction - 15);
            p.reaction = ZooPopularity.Reaction(score, reaction);
            p.photographed = false;
            p.wait = p.duration = ZooPopularity.WatchSeconds(score) + (float)random.NextDouble() * .85f;
            Observe(p);
        }

        void Observe(Party p)
        {
            if (!WatchingResident(p))
            {
                p.subject = null;
                p.wait = 0;
                return;
            }
            Face(p, residents[p.subject].transform.position);
            // Crossing the shutter time counts once, including on a slow frame.
            if (p.reaction != ZooReaction.Photo || p.photographed || p.wait > p.duration * (1 - Shutter)) return;
            p.photographed = true;
            photos[p.subject.id] = Photos(p.subject) + 1;
        }

        // The party has already watched the animals from the front window.
        // Take turns at this dispenser; each visitor has their own roll and cap.
        bool OfferFeed(Party p)
        {
            var region = p.pen.Region;
            int level = herd.Data.Management(herd.Store.Now).Level;
            // A single complimentary feeding demonstrates the gesture at level one.
            // It never registers a sale or changes the normal purchase odds.
            if (p == welcomeParty && !welcomeServed && p.subject != null)
            {
                welcomeServed = true;
                p.customer = 0;
                p.recipient = p.subject;
                p.subject = null;
                p.forward = region.transform.TransformDirection(p.pen.Circuit.Facing(0));
                p.landing = p.recipient.Offset;
                p.delivered = false;
                p.stage = Stage.Feed;
                p.wait = FeedSeconds;
                return true;
            }
            if (level < 2) return false;
            var sets = herd.Data.SetsAt(region.habitatId);
            while (++p.customer < p.Count)
            {
                var pass = p.passes[p.customer];
                if (pass.Purchases >= level - 1) continue;
                ZooAnimal animal = null;
                int available = 0;
                foreach (var a in herd.Data.animals)
                {
                    if (a.habitatId != region.habitatId || !residents.TryGetValue(a, out var actor) || !actor) continue;
                    if (random.Next(++available) == 0) animal = a;
                }
                if (animal == null) return false;
                int chance = ZooFeedPass.ChanceFor(animal.rarity, sets, p.Vip);
                if (!pass.TryBuy(region.habitatId, level, random.Next(100), chance)) continue;
                if (!herd.Store.SellFeed(region.habitatId, animal, out int paid, p.setPass))
                {
                    pass.ReleaseUnpaid();
                    failed();
                    continue;
                }
                p.recipient = animal;
                p.forward = region.transform.TransformDirection(p.pen.Circuit.Facing(0));
                p.landing = animal.Offset;
                p.delivered = false;
                p.stage = Stage.Feed;
                p.wait = FeedSeconds;
                receipt(p.pos, 1, paid, p.Sale(ZooSale.Feed));
                return true;
            }
            return false;
        }

        void FeedPose(Party p, int index, Transform guest)
        {
            var region = p.pen.Region;
            var bay = p.pen.Circuit.Bays[0];
            var offset = ZooExhibitEntry.FeedPickup(region.environment);
            var frame = Quaternion.LookRotation(bay.normal);
            Vector3 At(Vector3 point) => region.transform.TransformPoint(bay.Centre + frame * point);
            bool serving = index == p.customer;
            float elapsed = FeedSeconds - p.wait;
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed, p.wait) / .43f);
            float side = Mathf.Sign(offset.x) * (serving ? (index == 0 ? .40f : .46f) : -.23f);
            var place = At(new Vector3(side, .094f, serving ? .84f : 1.05f));
            guest.position = Vector3.Lerp(guest.position, place, blend);
            // Stagger the waiting family member behind the buyer as they swap sides.
            if (!serving)
            {
                guest.position += region.transform.TransformDirection(bay.normal) * (blend * (1-blend) * 1.22f);
                return;
            }
            float phase = Mathf.Clamp01((elapsed - .43f) / (FeedSeconds - .86f));
            if (!p.delivered && p.recipient.habitatId == region.habitatId &&
                residents.TryGetValue(p.recipient, out var actor) && actor)
            {
                p.landing = actor.FeedPoint;
                if (phase >= .93f)
                {
                    actor.AcceptFeed(p.pos);
                    p.delivered = true;
                }
            }
            art.FeedPose(guest, At(offset), region.transform.TransformPoint(p.landing), phase);
        }

        // A long frame can skip the last pose of the throw.
        void EndFeed(Party p)
        {
            if (!hunting)
            {
                if (!p.delivered && p.recipient.habitatId == p.pen.Region.habitatId &&
                    residents.TryGetValue(p.recipient, out var actor) && actor)
                    actor.AcceptFeed(p.pos);
                art.FeedPose(p.people[p.customer], Vector3.zero, Vector3.zero, 1);
            }
            p.recipient = null;
        }

        bool Arrived(Party p)
        {
            switch (p.stage)
            {
                case Stage.Ramp:
                    p.stage = Stage.Counter;
                    p.forward = Vector3.right;
                    p.wait = .8f;
                    break;
                case Stage.Counter:
                    if (p.trip != data.voyage || p.seat < data.issued) return false;
                    if (p.seat > data.issued) break;
                    if (!herd.Store.Issue(p.trip, p.seat, p.Count, out int fare, out p.setPass))
                    {
                        failed();
                        p.wait = 3;
                        break;
                    }
                    receipt(Harbor.TicketPoint, p.Count, fare, p.Sale(ZooSale.Admission));
                    p.path.Clear();
                    for (int i = 4; i <= 6; i++) p.path.Add(Harbor.GatePoint(i));
                    p.path.Add(Roads.Gate);
                    p.Go(Stage.Enter, p.path);
                    break;
                case Stage.Enter:
                    Visit(p);
                    break;
                case Stage.Snack:
                    Face(p, Roads.KioskPosition(p.stop.cell));
                    p.stage = Stage.Order;
                    p.wait = 1.6f;
                    break;
                case Stage.Order:
                    // Another party may have bought the last item while this party was walking.
                    p.buyers = Math.Min(p.buyers, p.stop.Servings);
                    if (p.buyers == 0) { p.stop = null; Visit(p); break; }
                    if (!herd.Store.Sell(p.stop, p.buyers, p.setPass, out int payment))
                    {
                        failed();
                        p.wait = 3;
                        break;
                    }
                    if (payment > 0)
                        receipt(p.pos, p.buyers, payment, p.Sale(ZooSale.Kiosk));
                    p.stage = Stage.Enjoy;
                    p.wait = p.duration = p.stop.kind == ZooKioskKind.Rest ? 3.8f : 2.4f;
                    break;
                case Stage.Enjoy: Visit(p); break;
                case Stage.Exhibit:
                case Stage.Tour:
                    if (p.stage == Stage.Tour && p.viewpoint == 0)
                    {
                        p.visited.Add(p.pen);
                        p.pen = null;
                        Visit(p);
                        break;
                    }
                    p.forward = p.pen.Region.transform.TransformDirection(p.pen.Circuit.Facing(p.viewpoint));
                    bool watching = data.OpenNow && Roads.CanView(p.pen, herd);
                    if (watching && p.stage == Stage.Exhibit)
                    {
                        if (!herd.Store.ViewExhibit(p.setPass, p.pen.Region.habitatId, out int extra))
                        {
                            failed();
                            p.wait = 3;
                            break;
                        }
                        if (extra > 0) receipt(p.pos, p.Count, extra, p.Sale(ZooSale.Set));
                    }
                    Watch(p, watching);
                    break;
                case Stage.Feed:
                case Stage.Watch:
                    if (p.stage == Stage.Feed)
                    {
                        EndFeed(p);
                        if (p == welcomeParty) welcomeFinished = true;
                    }
                    else p.customer = -1;
                    if (p.viewpoint == 0 && data.OpenNow && !(p == welcomeParty && welcomeFinished) && OfferFeed(p)) break;
                    p.subject = null;
                    var leg = p.pen.Circuit.Leg(p.pen.Region.transform, p.viewpoint, p.direction, out int next);
                    p.Go(Stage.Tour, leg);
                    if (p.viewpoint == 0 && (p.pen.District & ZooDistrict.Loop) != 0)
                        p.lookout = leg.Count / 2;
                    p.viewpoint = next;
                    break;
                case Stage.Exit:
                    ReviewVisit(p);
                    QueueForFerry(p, true);
                    break;
                case Stage.Pier:
                    p.stage = Stage.Wait;
                    p.forward = Vector3.back;
                    break;
                case Stage.Wait:
                    // With service suspended the pier handles departures. Do not leave
                    // visitors stranded overnight, or bring an unpaid boat to the dock.
                    if (data.ops.stopped && !Harbor.enabled) return false;
                    double local = data.elapsed % Harbor.VisitSeconds;
                    if (Harbor.Docked && boardIn <= 0 && local >= 2 && local < Harbor.dockSeconds - 7)
                    {
                        p.speed = 2.7f;
                        p.path.Clear();
                        // Leave the waiting line at the west end, beside the passenger ramp.
                        p.path.Add(Harbor.ExitQueue);
                        p.path.Add(Harbor.GatePoint(1));
                        p.path.Add(Harbor.Landing);
                        p.Go(Stage.Embark, p.path);
                        boardIn = 1.15f;
                    }
                    break;
                case Stage.Embark:
                    return false;
            }
            return true;
        }

        void QueueForFerry(Party p, bool fromPark)
        {
            // Match the ten painted queue markers and the parallel overflow row.
            bool Occupied(Vector3 spot)
            {
                foreach (var group in parties)
                    if ((group.stage == Stage.Wait || group.stage == Stage.Pier) &&
                        (group.path[group.path.Count - 1] - spot).sqrMagnitude < .5f) return true;
                return false;
            }
            int row = 0;
            while (row < 19 && Occupied(Harbor.WaitingSpot(row))) row++;
            p.path.Clear();
            if (fromPark)
            {
                p.path.Add(Harbor.GatePoint(6) + Vector3.left * .76f);
                p.path.Add(Harbor.ExitShore);
            }
            else if (p.stage == Stage.Ramp && p.next <= 1) p.path.Add(Harbor.GatePoint(1));
            p.path.Add(Harbor.ExitApproach);
            p.path.Add(Harbor.WaitingSpot(row));
            p.Go(Stage.Pier, p.path);
        }
    }
}
