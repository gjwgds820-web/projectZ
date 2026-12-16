using System;
using System.Collections.Generic;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit
{
    public enum ZooSale { Admission, Kiosk, Feed }

    // A family shares a route and speed. Children never spawn independently.
    public sealed class ZooVisitors : IDisposable
    {
        enum Stage { Ramp, Counter, Enter, Snack, Order, Exhibit, Tour, Watch, Feed, Exit, Pier, Wait, Embark }
        const float FeedSeconds = 3.5f;
        sealed class Party
        {
            public Stage stage;
            public long trip;
            public int seat, next, buyers;
            public float wait, speed, stride, lane;
            public Vector3 pos, forward = Vector3.forward;
            public Transform[] people;
            public List<Vector3> path;
            public ZooKiosk stop;
            public readonly HashSet<ZooKiosk> seen = new();
            public ZooPen pen;
            public readonly HashSet<ZooPen> visited = new();
            public ZooFeedPass[] passes;
            public int customer;
            public ZooAnimal recipient;
            public Vector3 landing;
            public bool delivered;
            public int viewpoint, direction;
            public Vector3 circuitOrigin;
            public int Count => people.Length;

            public void Go(Stage dest, List<Vector3> points)
            {
                stage = dest;
                path = points;
                next = 0;
                wait = 0;
            }
        }

        public readonly ZooHarbor Harbor;
        public ZooWalkways Roads { get; private set; }
        public int Inside { get; private set; }
        public int Waiting { get; private set; }
        public int Active => parties.Sum(p => p.Count);
        public readonly Dictionary<Transform, ZooKiosk> Stands = new();
        public Transform Counter { get; private set; }
        readonly ZooHerd herd;
        readonly ZooVisits data;
        readonly ZooMap map;
        readonly ZooPlacement placement;
        readonly ZooGuestArt art = new();
        readonly Transform root;
        readonly List<Party> parties = new();
        readonly System.Random random = new();
        readonly IReadOnlyDictionary<ZooAnimal,ZooResident> residents;
        readonly Action<Vector3, int, int, ZooSale> receipt;
        readonly Action failed;
        readonly Camera view;
        readonly AudioSource footsteps;
        readonly AudioClip[] steps;
        float footDelay;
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
            root = new GameObject("Park visitors").transform;
            root.SetParent(map.transform, false);
            this.view = view;
            // Footsteps Pack Expanded, SingleSteps / EarthgroundSteps. One shared, rate-limited source.
            steps = Resources.LoadAll<AudioClip>("ZooFootsteps");
            footsteps = root.gameObject.AddComponent<AudioSource>();
            footsteps.playOnAwake = false;
            footsteps.spatialBlend = 0;
            Harbor = map.GetComponentInChildren<ZooHarbor>();
            Harbor.SetLevel(data.voyage >= 0 && (long)((data.elapsed + Harbor.sailingSeconds) / Harbor.VisitSeconds) == data.voyage
                ? data.ship : data.port);
            Harbor.ResumeVisit(data.elapsed);
            Harbor.SetLevel(data.port);
            UpdatePort();
            Rebuild();
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            art.Dispose();
        }

        Transform Stand(bool ticket, int level, Vector3 position, Quaternion angle)
        {
            var t = art.Booth(root, ticket, level);
            t.SetPositionAndRotation(position, angle);
            var b = t.gameObject.AddComponent<BoxCollider>();
            b.center = Vector3.up * .85f;
            b.size = new Vector3(1.55f, 1.7f, 1.2f);
            return t;
        }

        public Transform SampleStand(Vector2Int cell) =>
            Stand(false, 1, Roads.KioskPosition(cell), Roads.KioskRotation(cell));

        public void UpdatePort()
        {
            Harbor.SetLevel(data.port);
            if (Counter) Object.Destroy(Counter.gameObject);
            Counter = Stand(true, data.port, Harbor.BoothPosition, Harbor.BoothRotation);
        }

        public void Rebuild()
        {
            Roads = new ZooWalkways(map, placement);
            RefreshShops();
            foreach (var p in parties)
            {
                switch (p.stage)
                {
                    case Stage.Snack: p.Go(Stage.Snack, Roads.Route(p.pos, Roads.Spot(p.stop.cell))); break;
                    case Stage.Exhibit: Visit(p); break;
                    case Stage.Tour: case Stage.Watch: case Stage.Feed:
                        // A layout edit may have moved the whole exhibit while time
                        // was paused. Retain the family's place on the circuit.
                        var delta = p.pen.Region.transform.position - p.circuitOrigin;
                        p.circuitOrigin += delta;
                        p.pos += delta;
                        for (int i = p.next; i < p.path.Count; ++i) p.path[i] += delta;
                        break;
                    case Stage.Exit: p.Go(Stage.Exit, Roads.Route(p.pos, Roads.Gate)); break;
                }
            }
        }

        public void RefreshShops()
        {
            foreach (var stand in Stands.Keys)
            {
                stand.gameObject.SetActive(false);
                Object.Destroy(stand.gameObject);
            }
            Stands.Clear();
            foreach (var kiosk in data.kiosks)
                Stands.Add(Stand(false, kiosk.level, Roads.KioskPosition(kiosk.cell), Roads.KioskRotation(kiosk.cell)), kiosk);
        }

        // Boarding order matches the persisted seat prefix. One family, one senior,
        // one adult per four seats, plus a final family on the largest ship.
        void Unload()
        {
            int kind = seat % 4;
            int seed = unchecked((int)unloading * 13 + seat * 7);
            var leader = art.Guest(root, kind == 2 ? ZooAge.Senior : ZooAge.Adult, seed);
            var party = new Party
            {
                trip = unloading, seat = seat, pos = Harbor.Landing, stride = seat,
                speed = kind == 2 ? 1.86f : kind == 0 ? 2.03f : 2.22f,
                people = kind == 0 ? new[] { leader, art.Guest(root, ZooAge.Child, seed + 5) } : new[] { leader },
                lane = kind == 2 ? -.34f : kind == 0 ? .07f : .38f
            };
            party.passes = new ZooFeedPass[party.Count];
            for (int i = 0; i < party.Count; i++) party.passes[i] = new ZooFeedPass();
            party.Go(Stage.Ramp, Harbor.ToGate.Take(4).ToList());
            parties.Add(party);
            seat += party.Count;
            releaseIn = 1.65f;
        }

        public void Tick(float dt)
        {
            data.elapsed = Harbor.Elapsed;
            if (dt <= 0) return;
            if (Harbor.Docked && unloading != Harbor.VisitIndex)
            {
                unloading = Harbor.VisitIndex;
                data.Arrive(unloading, Harbor.CurrentLevel);
                seat = data.issued;
                releaseIn = .45f;
            }
            footDelay -= dt;
            releaseIn -= dt;
            boardIn -= dt;
            if (Harbor.Docked && seat < ZooVisits.Capacity(data.ship) && releaseIn <= 0 &&
                Harbor.Elapsed % Harbor.VisitSeconds < Harbor.dockSeconds - 2f) Unload();

            Inside = Waiting = 0;
            for (int i = 0; i < parties.Count;)
            {
                Party p = parties[i];
                if (!Advance(p, dt))
                {
                    foreach (var guest in p.people) Object.Destroy(guest.gameObject);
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
            if (p.stage == Stage.Exhibit)
            {
                foreach (var shop in data.kiosks)
                {
                    if (p.seen.Contains(shop) || (Roads.Spot(shop.cell) - p.pos).sqrMagnitude > 16) continue;
                    if (TryStop(p, shop)) break;
                }
            }
            bool walking = p.next < p.path.Count;
            if (walking)
            {
                float step = p.speed * dt;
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
                    step -= distance;
                    p.next++;
                }
                int foot = (int)(p.stride / Mathf.PI);
                p.stride += dt * p.speed * 5.5f;
                if (foot != (int)(p.stride / Mathf.PI) && p.stage >= Stage.Snack && p.stage <= Stage.Exit)
                    Footfall(p.pos);
            }
            if (p.next >= p.path.Count && (p.wait -= dt) <= 0 && !Arrived(p)) return false;
            var facing = Quaternion.LookRotation(p.forward);
            for (int i = 0; i < p.Count; ++i)
            {
                var t = p.people[i];
                float lane = p.Count == 2 ? (i == 0 ? -.23f : .23f) : 0;
                bool watching = p.stage == Stage.Watch || p.stage == Stage.Feed;
                if (watching && p.forward.x < -.9f) lane = -lane;
                // Keep right on the narrow loop so clockwise and counter-clockwise
                // families can pass. Ease back to centre as they turn onto a deck.
                if (p.stage == Stage.Tour)
                {
                    float passing = Mathf.Clamp01(Mathf.Min(p.next, p.path.Count-p.next-1)*.5f);
                    lane = Mathf.Lerp(lane+p.lane*.60f, .345f+lane*.74f,passing);
                }
                else if (p.stage >= Stage.Enter && p.stage <= Stage.Exit)
                    lane += watching ? p.lane * .63f : p.lane;
                if (p.stage == Stage.Counter) lane -= .1f;
                t.position = p.pos + facing * new Vector3(lane, 0, -i * .11f);
                t.rotation = Quaternion.Slerp(t.rotation, facing, 1 - Mathf.Exp(-15 * dt));
                art.Pose(t, p.stride + i, walking);
                if (p.stage == Stage.Feed) FeedPose(p, i, t);
            }
            return true;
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

        bool TryStop(Party p, ZooKiosk shop)
        {
            // One independent roll per guest at each encountered shop, never once per frame.
            if (!p.seen.Add(shop)) return false;
            p.buyers = 0;
            for (int i = 0; i < p.Count; i++)
                if (shop.WillBuy(random.Next(100))) p.buyers++;
            if (p.buyers == 0) return false;
            p.stop = shop;
            p.Go(Stage.Snack, Roads.Route(p.pos, Roads.Spot(shop.cell)));
            return true;
        }

        void Visit(Party p)
        {
            if (p.pen == null)
            {
                var open = herd.Pens.Where(z => herd.IsOpen(z) && !p.visited.Contains(z)).ToList();
                var exhibited = open.Where(z => herd.Count(z) > 0).ToList();
                if (exhibited.Count == 0 && p.visited.Count > 0)
                {
                    p.Go(Stage.Exit, Roads.Route(p.pos, Roads.Gate));
                    return;
                }
                var options = exhibited.Count == 0 ? open : exhibited;
                p.pen = p.visited.Count == 0 ? options[random.Next(options.Count)] :
                    options.OrderBy(z => (z.Gate.position - p.pos).sqrMagnitude).First();
            }
            // Shops can interrupt the inbound walk, never the circuit itself.
            p.viewpoint = 0;
            p.direction = ((p.trip + p.seat + p.seat/4) & 1) == 0 ? 1 : -1;
            p.circuitOrigin = p.pen.Region.transform.position;
            var root = p.pen.Region.transform;
            var loop = p.pen.Circuit;
            // Join the through lane first. Snapping the old diagonal forest
            // spur directly to the deck takes the left lane through the scope.
            var approach = root.TransformPoint(loop.Points[0] + Vector3.up*.071f);
            var path = Roads.Route(p.pos, approach);
            if (path.Count > 0)
            {
                path.Add(approach);
                path.Add(root.TransformPoint(loop.View(0)-loop.Facing(0)*.85f));
                path.Add(root.TransformPoint(loop.View(0)));
            }
            p.Go(Stage.Exhibit, path);
            // When the main route passes no shop, a customer can seek out a side street.
            if (p.seen.Count == 0 && data.kiosks.Count > 0 &&
                !data.kiosks.Any(k => path.Any(point => (Roads.Spot(k.cell) - point).sqrMagnitude <= 16)))
                TryStop(p, data.kiosks[random.Next(data.kiosks.Count)]);
        }

        static void Face(Party p, Vector3 point)
        {
            Vector3 dir = Vector3.ProjectOnPlane(point - p.pos, Vector3.up);
            if (dir.sqrMagnitude > .01f) p.forward = dir.normalized;
        }

        // The party has already watched the animals from the front window.
        // Take turns at this dispenser; each visitor has their own roll and cap.
        bool OfferFeed(Party p)
        {
            var region = p.pen.Region;
            int level = herd.Data.Management(herd.Store.Now).Level;
            if (level < 2) return false;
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
                if (!pass.TryBuy(region.habitatId, level, random.Next(100))) continue;
                if (!herd.Store.SellFeed(region.habitatId, animal, out int paid))
                {
                    pass.ReleaseUnpaid();
                    failed();
                    continue;
                }
                p.recipient = animal;
                p.landing = animal.Offset;
                p.delivered = false;
                p.stage = Stage.Feed;
                p.wait = FeedSeconds;
                receipt(p.pos, 1, paid, ZooSale.Feed);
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
            if (!p.delivered && p.recipient.habitatId == p.pen.Region.habitatId &&
                residents.TryGetValue(p.recipient, out var actor) && actor)
                actor.AcceptFeed(p.pos);
            art.FeedPose(p.people[p.customer], Vector3.zero, Vector3.zero, 1);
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
                    if (!herd.Store.Issue(p.trip, p.seat, p.Count, out int fare))
                    {
                        failed();
                        p.wait = 3;
                        break;
                    }
                    receipt(Harbor.TicketPoint, p.Count, fare, ZooSale.Admission);
                    p.Go(Stage.Enter, Harbor.ToGate.Skip(4).Append(Roads.Gate).ToList());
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
                    if (!herd.Store.Sell(p.stop, p.buyers))
                    {
                        failed();
                        p.wait = 3;
                        break;
                    }
                    receipt(p.pos, p.buyers, ZooKiosk.Price(p.stop.level) * p.buyers, ZooSale.Kiosk);
                    Visit(p);
                    break;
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
                    p.stage = Stage.Watch;
                    p.wait = 2.25f + (float)random.NextDouble()*1.8f;
                    break;
                case Stage.Feed:
                case Stage.Watch:
                    if (p.stage == Stage.Feed) EndFeed(p);
                    else p.customer = -1;
                    if (p.viewpoint == 0 && OfferFeed(p)) break;
                    var leg = p.pen.Circuit.Leg(p.pen.Region.transform, p.viewpoint, p.direction, out int next);
                    p.viewpoint = next;
                    p.Go(Stage.Tour, leg);
                    break;
                case Stage.Exit:
                    var path = Harbor.ToGate;
                    var queue = Harbor.ExitQueue;
                    int row = 0;
                    while (parties.Any(a => (a.stage == Stage.Wait || a.stage == Stage.Pier) &&
                        (a.path.Last() - (queue + Vector3.left * row)).sqrMagnitude < .5f)) row++;
                    p.Go(Stage.Pier, new List<Vector3> {
                        path[6] + Vector3.left * 1.61f, path[5] + Vector3.left * 1.61f,
                        new Vector3(queue.x + 1.8f, queue.y, queue.z + 1.3f), queue + Vector3.left * row });
                    break;
                case Stage.Pier:
                    p.stage = Stage.Wait;
                    p.forward = Vector3.back;
                    break;
                case Stage.Wait:
                    double local = Harbor.Elapsed % Harbor.VisitSeconds;
                    if (Harbor.Docked && boardIn <= 0 && local >= 2 && local < Harbor.dockSeconds - 7)
                    {
                        p.speed = 2.7f;
                        p.Go(Stage.Embark, new List<Vector3> { Harbor.ToGate[1], Harbor.Landing });
                        boardIn = 1.15f;
                    }
                    break;
                case Stage.Embark:
                    return false;
            }
            return true;
        }
    }
}
