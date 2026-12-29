using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit.Editor
{
    // Optional continuation of the isolated first-day route, after the shelter is installed.
    public static class HuntingShelterChecks
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Shelter departure: " + reason);
        }

        public static IEnumerator AfterFirstDay(ZooMapView park)
        {
            var directory = SessionState.GetString("ProjectZ.ParkSample.Folder", "");
            Check(Application.isBatchMode && !string.IsNullOrEmpty(directory), "isolated preview required");
            var path = Path.Combine(directory, "ZooMain.json");
            var herd = (ZooHerd)typeof(ZooMapView).GetField("herd", Private).GetValue(park);
            var store = herd.Store;
            var data = store.Data;
            Check(File.Exists(path) && (string)typeof(ZooStore).GetField("path", Private).GetValue(store) == path &&
                !data.FirstHunt && !data.animals.Any(a => a.pending || a.Sheltered), "wrong preview park");
            ZooState Snapshot() => JsonUtility.FromJson<ZooState>(File.ReadAllText(path));

            var hunt = new HuntingCaptureArchive.Hunt
            {
                id = Guid.NewGuid().ToString("N"), endedUtc = DateTime.UtcNow.ToString("O"), animals = new()
            };
            int[] profiles = { 8, 12, 34, 72, 137 };
            for (int i = 0; i < profiles.Length; i++)
                hunt.animals.Add(new HuntingCaptureArchive.Animal
                    { animalId = $"nds_{profiles[i]:D3}", rarity = (ZooRarity)(i + 1), capacityCost = 1 });
            data.goldUnits += 10000 * 36000L;
            Check(store.Import(new HuntingCaptureArchive.Document { version = 1, hunts = new() { hunt } }, out int skipped)
                && skipped == 0, "test captures");
            var arrivals = data.animals.Where(a => a.huntId == hunt.id).ToArray();
            Check(arrivals.Length == profiles.Length && arrivals.All(a => a.pending), "return five animals");
            ZooAnimal Current() => (ZooAnimal)typeof(ZooMapView).GetProperty("Current", Private).GetValue(park);
            const string next = "Journal body/First", second = "Journal body/Second", close = "Journal body/Close";
            const string confirm = "Review/Confirm", cancel = "Review/Cancel", shelter = "Zoo life/Shelter";
            const string transfer = "Care journal/Transfer", adopt = "Care journal/Adoption", huntButton = "Zoo life/GoHunting";
            typeof(ZooMapView).GetMethod("NextArrival", Private).Invoke(park, null);
            yield return close;
            yield return huntButton;
            Check(Current() == arrivals[0] && park.isActiveAndEnabled, "unresolved returns reopen before another hunt");
            yield return next;
            Check(Current() == arrivals[1], "choose a different arrival first");
            long balance = data.goldUnits;
            yield return second;
            yield return cancel;
            Check(Current() == arrivals[1] && data.goldUnits == balance && arrivals.All(a => a.pending) &&
                !Snapshot().ShelterQueue.Any(), "cancel preserves selected arrival and gold");
            for (int remaining = arrivals.Length; remaining > 0; --remaining)
            {
                var animal = Current();
                Check(animal.pending && arrivals.Contains(animal), "next choice is a remaining animal");
                yield return second;
                yield return confirm;
                balance -= store.ShelterFee(animal) * 36000L;
                var receipt = Snapshot();
                Check(animal.Sheltered && !animal.pending && receipt.goldUnits == balance &&
                    receipt.ShelterQueue.Any(a => a.id == animal.id) && receipt.animals.Count(a => a.pending) == remaining - 1,
                    "each confirmed admission charges its grade once and advances the list");
            }

            data.diamonds = ZooStore.RenameGems;
            yield return shelter;
            var named = Current();
            Check(named.Sheltered && !named.namedByPlayer && named.affection == 0, "select a shelter resident");
            // Let the gold debit animation finish before the separate diamond purchase.
            var settled = Time.unscaledTime + 1f;
            while (Time.unscaledTime < settled) yield return null;
            yield return second;
            yield return next;
            var input = (InputField)typeof(ZooMapView).GetField("bondInput", Private).GetValue(park);
            input.text = "초롱이";
            yield return null;
            yield return "Name editor/Save";
            var renamed = Snapshot();
            Check(renamed.diamonds == 0 && renamed.ShelterQueue.Single(a => a.id == named.id) is
                { name: "초롱이", namedByPlayer: true, affection: 5 } &&
                renamed.ShelterQueue.Where(a => a.id != named.id).All(a => a.affection == 0), "individual first-name bonus");
            yield return transfer;
            yield return transfer;
            Check(named.locked && store.Offer(named) == null, "manual lock prevents adoption");
            yield return close;
            Debug.Log("ZL_SHELTER_ADMIT PASS | return order, cancel, five confirmations, grade fees, name and bond");

            int history = data.departures.Count;
            var residents = data.ShelterQueue.Select(a => (a.id, a.locked)).ToArray();
            Check(residents.Length == 5 && residents.Count(a => a.locked) == 1, "mixed locks");
            yield return huntButton;
            yield return "Survey/Confirm";
            yield return "SessionPanel/Continue";
            var session = Object.FindFirstObjectByType<HuntingSession>();
            Check(session && !session.IsFirstHunt && session.Phase == HuntingSessionPhase.Hunting,
                "one start action enters a normal hunt");
            var away = Snapshot();
            Check(away.goldUnits == balance && away.departures.Count == history &&
                away.ShelterQueue.Select(a => (a.id, a.locked)).SequenceEqual(residents) &&
                data.ShelterQueue.Select(a => (a.id, a.locked)).SequenceEqual(residents),
                "departure preserves all five animals without a payout");
            Check(session.EndHunt() && session.ReturnToZoo(), "return empty-handed");
            while (!park.isActiveAndEnabled) yield return null;
            yield return null;
            Check(data.goldUnits == balance && !data.animals.Any(a => a.pending) &&
                data.ShelterQueue.Select(a => (a.id, a.locked)).SequenceEqual(residents), "empty hunt keeps the shelter intact");

            yield return shelter;
            Check(Current() == named && named.locked, "protected animal still available");
            yield return transfer;
            var offer = store.Offer(named);
            Check(!named.locked && offer != null, "unlock for manual adoption");
            yield return adopt;
            yield return cancel;
            Check(data.departures.Count == history && data.goldUnits == balance && Current() == named,
                "manual adoption cancelled");
            yield return adopt;
            yield return confirm;
            if (offer.ExtraCheck)
            {
                Check(data.departures.Count == history && data.goldUnits == balance, "wait for additional confirmation");
                var ready = Time.unscaledTime + .4f;
                while (Time.unscaledTime < ready) yield return null;
                yield return confirm;
            }
            var saved = Snapshot();
            Check(saved.goldUnits == balance + offer.Rule.Gold * 36000L && saved.departures.Count == history + 1 &&
                saved.departures.Last().animalId == named.id &&
                saved.ShelterQueue.Select(a => a.id).SequenceEqual(residents.Skip(1).Select(a => a.id)),
                "manual adoption pays for only the confirmed resident");
            Debug.Log("ZL_SHELTER_DEPARTURE PASS | mixed locks, direct hunt, empty return, manual adoption and payout");

            yield return close;
            data.shelterDebt = 300;
            data.goldUnits = 120 * 36000L;
            Check(store.Save(), "unpaid fee fixture");
            const string pay = "Shelter account/Pay shelter debt";
            // Wait past the previous sale toast and the next UI refresh. The notice
            // must stay open until dismissed, even after polling the day clock.
            settled = Time.unscaledTime + 3f;
            while (Time.unscaledTime < settled) yield return null;
            yield return "Shelter account/Close shelter bill";
            yield return null;
            Check(!GameObject.Find("Shelter bill") && data.shelterDebt == 300, "no repeated debt popup");
            var pair = new HuntingCaptureArchive.Hunt
            {
                id = Guid.NewGuid().ToString("N"), endedUtc = DateTime.UtcNow.ToString("O"), animals = new()
            };
            // First-hunt species vary. Use the resident species so this tests the
            // debt restriction without also triggering the mixed-pen restriction.
            int resident = data.animals.First(a => a.Exhibited).speciesId;
            for (int i = 0; i < 2; i++)
                pair.animals.Add(new HuntingCaptureArchive.Animal
                    { animalId = $"nds_{resident:D3}", rarity = ZooRarity.Common, capacityCost = 1 });
            Check(store.Import(new HuntingCaptureArchive.Document { version = 1, hunts = new() { pair } }, out _),
                "return to a park with unpaid fees");
            typeof(ZooMapView).GetMethod("NextArrival", Private).Invoke(park, null);
            var waiting = Current();
            const string primary = "Journal body/Primary";
            yield return primary;
            Check(waiting.pending && !GameObject.Find("Select habitat"), "debt redirects placement to the bill");
            yield return pay;
            Check(Snapshot().shelterDebt == 180 && data.Gold == 0, "pay available gold only");
            data.goldUnits = 250 * 36000L;
            Check(!GameObject.Find(second).GetComponent<Button>().IsInteractable() &&
                waiting.pending && !waiting.Sheltered, "unpaid fees disable admission even with enough gold");
            yield return primary;
            yield return pay;
            Check(Snapshot().shelterDebt == 0 && data.Gold == 70 && data.ShelterQueue.Count() == 4,
                "clear balance and preserve all protected animals");
            yield return second;
            var submit = GameObject.Find("Review/Confirm").GetComponent<Button>();
            Check(!submit.IsInteractable() && waiting.pending && data.Gold == 70, "insufficient gold leaves the animal pending");
            yield return cancel;
            yield return primary;
            Check(GameObject.Find("Select habitat"), "payment restores placement");
            var meadow = herd.Pens.First(p => herd.IsOpen(p));
            typeof(ZooMapView).GetMethod("PickPen", Private).Invoke(park, new object[] { meadow });
            yield return primary;
            Check(waiting.Exhibited && !waiting.pending && Current() != waiting && Current().pending,
                "placement returns to the remaining animal");
            yield return adopt;
            yield return confirm;
            Check(!Snapshot().animals.Any(a => a.pending) && !GameObject.Find("Shelter roster"),
                "manual adoption of the last return closes the selection");
            Debug.Log("ZL_SHELTER_BILL PASS | automatic notice, two restrictions, partial and full settlement, placement, adoption");
        }
    }
}
