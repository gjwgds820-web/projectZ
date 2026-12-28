using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooSetChecks
    {
        static void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Exhibit sets: " + test);
        }

        public static void Run(ZooMap map, ZooSpecies species, string path)
        {
            try
            {
                ZooPlacement.PrepareLand(map);
                var regions = map.GetHabitats();
                string Pen(HabitatEnvironment type, int copy = 1) =>
                    regions.Single(r => r.environment == type && ZooStore.LandNumber(r.habitatId) == copy).habitatId;
                string grass = Pen(HabitatEnvironment.Grassland), forest = Pen(HabitatEnvironment.Forest);
                string shore = Pen(HabitatEnvironment.Waterside), spare = Pen(HabitatEnvironment.Grassland, 2);
                string woods = Pen(HabitatEnvironment.Forest, 2), coast = Pen(HabitatEnvironment.Waterside, 2);
                var store = new ZooStore(path, species, regions);
                store.Load();
                var park = store.Data;
                park.customPark = false;
                park.forestOpen = park.shoreOpen = true;
                park.installed.Add(MapFacilityKind.Shelter);
                foreach (string id in new[] { spare, woods, coast })
                    park.edits.Add(new ZooEdit { objectId = id, install = true });

                // Select real compatible species. Different encounter variants of
                // the same displayed animal must count as one species.
                var kinds = HuntingSpeciesTable.Load().Profiles.Values.GroupBy(p => p.VisualPrefabKey).ToArray();
                int[] Group(HabitatEnvironment habitat, int index) => kinds
                    .Where(g => ZooSpecies.EnvironmentFor(g.Key) == habitat).OrderByDescending(g => g.Count())
                    .ElementAt(index).Select(p => p.SpeciesId).ToArray();
                var herd = Group(HabitatEnvironment.Grassland, 0);
                var grove = Group(HabitatEnvironment.Forest, 0);
                var lagoon = Group(HabitatEnvironment.Waterside, 0);
                ZooAnimal Add(int speciesId, string id)
                {
                    var animal = species.Create(speciesId, species.Key(speciesId));
                    animal.habitatId = id;
                    park.animals.Add(animal);
                    return animal;
                }
                var first = Add(herd[0], grass);
                Add(herd[1], grass);
                var waiting = Add(grove[0], "");
                waiting.pending = true;
                waiting.huntId = "set-test-return";
                var held = Add(lagoon[0], "");
                park.goldUnits = store.ShelterFee(held) * 36000L;
                Check(store.Admit(held, 5) && park.goldUnits == 0, "hold a third species in the shelter");
                var sales = park.visits;
                sales.Arrive(1, 1);
                Check(park.SetsAt(grass).Diversity == 1 && park.SetsAt(grass).Group == 2 &&
                    park.SetsAt(grass).ExtraTicketPercent == 0 && park.SetsAt(grass).FeedChance == 40,
                    "two variants, sheltered and waiting animals do not unlock any effect");
                Check(!store.ViewExhibit(null, grass, out int noTicket) && noTicket == 0 && sales.setRevenue == 0 &&
                    sales.ticketRevenue == 0 && park.Gold == 0, "no revenue before admission");
                Check(store.Issue(1, 0, 2, out int fare, out var pass) && fare == park.Ticket * 2 &&
                    sales.setRevenue == 0 && park.Gold + sales.ops.fees.tickets == fare, "issue base admission only");
                Check(store.ViewExhibit(pass, grass, out int paid) && paid == 0, "two residents below threshold");

                Add(herd[0], grass);
                Check(park.SetsAt(grass).ExtraTicketPercent == 5 && park.SetsAt(grass).FeedChance == 40,
                    "three of one species unlock one ticket bonus");
                int oneSet = ((fare / 2 * 5 + 50) / 100) * 2;
                park.zooLevel += 20;
                Check(store.Save() && park.Ticket > fare / 2, "raise the price after admission");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Check(!store.ViewExhibit(pass, grass, out paid) && paid == 0 && park.Gold + sales.ops.fees.tickets == fare &&
                        sales.setRevenue == 0 && sales.ticketRevenue == fare, "failed payment leaves pass and ledger intact");
                Check(store.ViewExhibit(pass, grass, out paid) && paid == oneSet &&
                    store.ViewExhibit(pass, grass, out paid) && paid == 0 && sales.setRevenue == oneSet,
                    "retry pays the original party fare exactly once");

                Add(grove[0], forest);
                Add(lagoon[0], shore);
                Check(park.SetsAt(grass).Diversity == 3 && park.SetsAt(grass).ExtraTicketPercent == 10 &&
                    park.SetsAt(forest).ExtraTicketPercent == 5 && park.SetsAt(spare).ExtraTicketPercent == 0,
                    "diversity applies only to populated exhibits");
                Check(store.ViewExhibit(pass, spare, out paid) && paid == 0 &&
                    store.ViewExhibit(pass, forest, out paid) && paid == oneSet &&
                    store.ViewExhibit(pass, shore, out paid) && paid == 0 && sales.setRevenue == 2 * oneSet,
                    "an empty exhibit cannot spend the diversity bonus");
                Add(herd[0], grass);
                Add(herd[0], grass);
                Check(park.SetsAt(grass).FeedChance == 50 && park.SetsAt(forest).FeedChance == 40,
                    "five of one kind add ten percentage points locally");
                Add(Group(HabitatEnvironment.Forest, 1)[0], woods);
                var fifth = Add(Group(HabitatEnvironment.Waterside, 1)[0], coast);
                var both = park.SetsAt(grass);
                Check(both.Diversity == 5 && both.Group == 5 && both.FeedChance == 60 &&
                    park.SetsAt(forest).FeedChance == 50 && park.SetsAt(spare).FeedChance == 40,
                    "five species stack with the local group");
                var cup = new ZooFeedPass();
                Check(!cup.TryBuy(grass, 2, 60, both.FeedChance) && !cup.TryBuy(grass, 2, 0, both.FeedChance) &&
                    cup.TryBuy(forest, 2, 49, park.SetsAt(forest).FeedChance) && !cup.TryBuy(shore, 2, 0, 50) &&
                    new ZooFeedPass().TryBuy(grass, 2, 59, both.FeedChance), "chance boundaries, no rerolls or bypassing the limit");
                Check(store.ViewExhibit(pass, grass, out paid) && paid == 0 && sales.setRevenue == 2 * oneSet,
                    "reaching five does not repay the ticket bonuses");
                Check(store.Issue(1, 2, 1, out int nextFare, out var fresh) &&
                    store.ViewExhibit(fresh, grass, out paid) && paid == 2 * ((nextFare * 5 + 50) / 100),
                    "another party collects both bonuses together");
                long total = sales.setRevenue;
                Check(total == 2 * oneSet + paid && sales.ticketRevenue == fare + nextFare + total &&
                    park.Gold + sales.ops.fees.tickets == sales.ticketRevenue, "set income is included exactly once in ticket sales");

                long balance = park.Gold + store.AdoptionGold(first);
                park.goldUnits += store.ShelterFee(fifth) * 36000L;
                Check(store.Adopt(store.Offer(first), true) == ZooAdoptionResult.Completed &&
                    store.Admit(fifth, 5) && park.Gold == balance && park.SetsAt(grass).FeedChance == 40 &&
                    park.SetsAt(grass).ExtraTicketPercent == 10, "adoption and shelter immediately remove the fifth members");
                store.Load();
                park = store.Data;
                Check(!store.Recovered && park.visits.setRevenue == total &&
                    park.visits.ticketRevenue == fare + nextFare + total && park.Gold == balance &&
                    park.SetsAt(grass).Group == 4 && park.SetsAt(grass).Diversity == 4 &&
                    !store.Issue(1, 0, 2, out _, out _) && park.Gold == balance,
                    "reload preserves earned bonuses, occupied exhibits and the issued manifest");
                Debug.Log("ZL_SETS PASS | 3/5 thresholds, party receipts, no rerolls, storage, rollback and reload");
            }
            finally
            {
                foreach (string suffix in new[] { "", ".tmp", ".bak", ".damaged" })
                    File.Delete(path + suffix);
            }
        }
    }
}
