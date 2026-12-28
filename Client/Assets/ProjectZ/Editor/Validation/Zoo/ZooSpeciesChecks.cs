using System;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;
using Reject = ProjectZ.MapEdit.ZooHerd.Reject;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooSpeciesChecks
    {
        static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Habitat species: " + detail);
        }

        public static void Run(ZooMap map, ZooSpecies catalog, string path)
        {
            try
            {
                ZooPlacement.PrepareLand(map);
                var store = new ZooStore(path, catalog, map.GetHabitats());
                store.Load();
                var herd = new ZooHerd(store, catalog, map);
                var layout = new ZooPlacement(map);
                layout.Restore(store);
                var shores = herd.Pens.Where(p => p.Region.environment == HabitatEnvironment.Waterside).ToList();
                Require(shores.Count > 1, "waterside copies");
                foreach (var shore in shores)
                {
                    var fish = catalog.Create(39, "금붕어");
                    var radius = herd.Radius(fish);
                    Require(fish.prefabKey == "Goldfish" && shore.Cells.Any(c => shore.Fits(c, radius) &&
                        !shore.InWater(c, radius) && !herd.Free(fish, shore, c)), "a fish cannot move onto the bank");
                    for (int i = 0; i < shore.Region.capacity; ++i)
                    {
                        var next = catalog.Create(39, "금붕어");
                        var point = herd.Suggest(next, shore);
                        Require(herd.Free(next, shore, point) && shore.InWater(point, radius),
                            $"swimming space for fish {i + 1} in {shore.Region.habitatId}");
                        next.x = point.x;
                        next.z = point.z;
                        next.habitatId = shore.Region.habitatId;
                        store.Data.animals.Add(next);
                    }
                    store.Data.animals.Clear();
                }
                Debug.Log("ZL_LAGOON PASS | goldfish confined to the pool at full capacity in all waterside copies");
                var groups = HuntingSpeciesTable.Load().Profiles.Values.GroupBy(profile => profile.VisualPrefabKey).ToList();
                foreach (var group in groups)
                {
                    var pen = herd.Pens.First(p => p.Region.environment == ZooSpecies.EnvironmentFor(group.Key));
                    for (int i = 0; i < ZooSetRules.Current.feedThreshold; ++i)
                    {
                        var next = catalog.Create(group.First().SpeciesId, group.Key);
                        var point = herd.Suggest(next, pen);
                        Require(herd.Free(next, pen, point), $"room for {group.Key} number {i + 1}");
                        next.x = point.x;
                        next.z = point.z;
                        next.habitatId = pen.Region.habitatId;
                        store.Data.animals.Add(next);
                    }
                    store.Data.animals.Clear();
                }
                Debug.Log($"ZL_FIVE PASS | {groups.Count} species fit the feeding bonus threshold in their own exhibit");
                var trip = new HuntingCaptureArchive.Hunt { id = "single-species", animals = new() };
                foreach (int id in new[] { 8, 23, 13, 13 })
                    trip.animals.Add(new HuntingCaptureArchive.Animal { animalId = $"nds_{id:D3}" });
                Require(store.Import(new HuntingCaptureArchive.Document { version = 1, hunts = new() { trip } }, out int skipped)
                    && skipped == 0, "import");
                var state = store.Data;
                var first = state.animals[0];
                var second = state.animals[1];
                var zebra = state.animals[2];
                var anotherZebra = state.animals[3];
                Require(first.prefabKey == second.prefabKey && first.speciesId != second.speciesId, "shared model fixture");

                var plots = herd.Pens.Where(p => p.Region.environment == HabitatEnvironment.Grassland).Take(2).ToArray();
                Require(plots.Length == 2, "two grassland plots");
                state.goldUnits = 2L * ZooStore.LandPrice(HabitatEnvironment.Grassland) * 36000;
                foreach (var pen in plots)
                {
                    var item = layout.Items.Single(i => i.habitat == pen.Region);
                    Require(herd.PurchaseLand(pen) && layout.SuggestLand(item, Vector3.zero, out var target)
                        && layout.InstallFinished(store, item, target, 0) == ZooPlacement.Problem.None, "prepare grassland");
                    layout.SetExhibits(herd);
                }
                var a = plots[0];
                var b = plots[1];
                Reject Place(ZooAnimal animal, ZooPen pen) => herd.Place(animal, pen, herd.Suggest(animal, pen));
                Require(herd.SpeciesKey(a) == null && herd.AcceptsSpecies(zebra, a) && Place(first, a) == Reject.None
                    && Place(second, a) == Reject.None && herd.Count(a) == 2, "distinct hunting profiles of one species stay together");
                Require(herd.SpeciesKey(a) == first.prefabKey && !herd.AcceptsSpecies(anotherZebra, a)
                    && Place(anotherZebra, a) == Reject.Species && anotherZebra.pending, "different species rejected while space remains");
                Require(Place(zebra, a) == Reject.Species && zebra.pending && Place(zebra, b) == Reject.None,
                    "separate pens may host different species in the same environment");
                Require(Place(second, b) == Reject.Species && second.habitatId == a.Region.habitatId
                    && herd.Count(b) == 1, "rejected transfer keeps original resident");
                Require(store.Adopt(store.Offer(zebra), true) == ZooAdoptionResult.Completed && herd.SpeciesKey(b) == null,
                    "last departure frees pen");
                Require(Place(first, b) == Reject.None && herd.SpeciesKey(a) == second.prefabKey, "one resident remains");
                using (File.Open(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    Require(Place(second, b) == Reject.Save && !herd.AcceptsSpecies(anotherZebra, a)
                        && herd.Count(b) == 1, "failed move preserves both groups");
                Require(Place(second, b) == Reject.None && herd.SpeciesKey(a) == null && Place(anotherZebra, a) == Reject.None,
                    "last move frees pen for another species");
                store.Load();
                Require(!store.Recovered && herd.SpeciesKey(a) == anotherZebra.prefabKey && herd.SpeciesKey(b) == first.prefabKey
                    && herd.Count(b) == 2, "pen species restored");

                // Simulate a malformed primary snapshot with otherwise valid IDs and capacity.
                Require(store.Save(), "backup");
                store.Data.animals.Single(animal => animal.id == second.id).habitatId = a.Region.habitatId;
                string mixed = JsonUtility.ToJson(store.Data);
                File.WriteAllText(path, mixed);
                store.Load();
                Require(store.Recovered && herd.Count(a) == 1 && herd.Count(b) == 2 && File.ReadAllText(path) == mixed,
                    "mixed primary rejected without overwriting it");
                Debug.Log("ZL_SPECIES PASS | one species per pen, transfers, last departure, rollback and save recovery");
            }
            finally
            {
                foreach (var suffix in new[] { "", ".bak", ".tmp", ".damaged" }) File.Delete(path + suffix);
            }
        }
    }
}
