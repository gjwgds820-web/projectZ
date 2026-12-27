using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingLoadoutValidation
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Use a detached copy of the real first-hunt checkpoint so restart and
        // write-failure checks never consume the player's remaining portions.
        internal static void CheckOpeningBait(HuntingInventory copy)
        {
            var prepare = typeof(HuntingInventory).GetMethod("PrepareFirstBait", Private);
            var persist = typeof(HuntingInventory).GetField("persist", Private);
            int saved = 0;
            bool canWrite = true;
            persist.SetValue(copy, (Func<bool>)(() => { if (!canWrite) return false; ++saved; return true; }));
            bool Restock() => (bool)prepare.Invoke(copy, null);
            int Count() => copy.Count(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat);
            bool Use() => copy.TrySpend(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat);
            if (Count() != 4 || !Restock() || Count() != 4 || saved != 0)
                throw new InvalidOperationException("Re-entering first hunt granted a second starter bundle.");
            for (int i = 0; i < 4; ++i)
                if (!Use()) throw new InvalidOperationException("Could not consume a remaining starter portion.");
            canWrite = false;
            if (Restock() || Count() != 0 || Use() || saved != 4)
                throw new InvalidOperationException("Failed emergency refill must be rolled back.");
            canWrite = true;
            if (!Restock() || !Restock() || Count() != 1 || saved != 5)
                throw new InvalidOperationException("Empty retries require exactly one replacement portion.");
        }

        static (HuntingCaptureTool, int) Representative(int family) => family switch {
            1 => (HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
            2 => (HuntingCaptureTool.Gun, (int)HuntingGunId.HandBeta),
            3 => (HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.NormalAlpha),
            4 => (HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat),
            5 => (HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Decoy),
            6 => (HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.LightAlpha),
            7 => (HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.BlastTrap),
            8 => (HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.NormalMine),
            9 => (HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.CaptureTrap),
            _ => throw new ArgumentOutOfRangeException(nameof(family)) };
        static List<(HuntingCaptureTool tool, int variant)> Items(HuntingRopeCapture capture)
            => (List<(HuntingCaptureTool, int)>)typeof(HuntingRopeCapture).GetField("equippedItems", Private).GetValue(capture);
        static void PrepareFixture(HuntingRopeCapture capture, IEnumerable<(HuntingCaptureTool, int)> entries)
        {
            typeof(HuntingRopeCapture).GetProperty(nameof(HuntingRopeCapture.IsLoadoutLocked)).SetValue(capture, false);
            capture.FieldGear.ClearNativeWireKindLock();
            var items = Items(capture); items.Clear(); items.AddRange(entries);
        }

        [MenuItem("Tools/Project Z/Hunting/Validate Native Loadout Families (Play Mode)")]
        public static void ValidatePlay()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play mode first.");
            var source = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            var hud = UnityEngine.Object.FindFirstObjectByType<HuntingCaptureHUD>();
            if (source == null || hud == null) throw new InvalidOperationException("Hunting scene is required.");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Document/Validation"));
            string report = Path.Combine(folder, "HuntingLoadout_Unity_Validation.json");
            var oracle = JObject.Parse(File.ReadAllText(Path.Combine(folder, "Nds_Wire_Loadout_2026-11-26.json")));
            var hudCaptureField = typeof(HuntingCaptureHUD).GetField("capture", Private);
            var hudMenuField = typeof(HuntingCaptureHUD).GetField("menuOpen", Private);
            var hudPreviousTool = typeof(HuntingCaptureHUD).GetField("previousTool", Private);
            var updatePicker = typeof(HuntingCaptureHUD).GetMethod("UpdateEquipmentPicker", Private);
            var fieldOptions = typeof(HuntingCaptureHUD).GetField("fieldOptions", Private);
            var savedHudCapture = hudCaptureField.GetValue(hud);
            var savedMenu = hudMenuField.GetValue(hud);
            var savedPrevious = hudPreviousTool.GetValue(hud);
            float oldScale = Time.timeScale;
            bool oldPaused = EditorApplication.isPaused;
            int oldPopulation = source.area.Animals.Count, oldSpawned = source.Spawned.Count;
            int checks = 0, gateCases = 0, selectionCases = 0;
            var milestones = new List<string>();
            void Check(bool ok, string message)
            { if (!ok) throw new InvalidOperationException(message); checks++; }
            void Milestone(bool ok, string message) { Check(ok, message); milestones.Add(message); }
            void Picker(HuntingRopeCapture capture, HuntingCaptureTool tool, params int[] variants)
            {
                hudCaptureField.SetValue(hud, capture);
                capture.SelectTool(tool);
                updatePicker.Invoke(hud, new object[] { 640f });
                GameObject.Find("EquipmentChoice").GetComponent<Button>().onClick.Invoke();
                updatePicker.Invoke(hud, new object[] { 640f }); Canvas.ForceUpdateCanvases();
                var options = (List<int>)fieldOptions.GetValue(hud);
                Check(options.OrderBy(v => v).SequenceEqual(variants.OrderBy(v => v)), "Actual HUD picker contains exactly the post-departure native family variants for " + tool);
                var menu = GameObject.Find("EquipmentMenu");
                Check(menu != null && menu.GetComponentsInChildren<Button>().Length == variants.Length, "Actual visible HUD option count matches the locked loadout.");
                menu.transform.Find("Option0").GetComponent<Button>().onClick.Invoke();
                updatePicker.Invoke(hud, new object[] { 640f });
                Check(GameObject.Find("EquipmentMenu") == null, "Actual option-button selection closes the locked HUD picker.");
            }
            try
            {
                EditorApplication.isPaused = true; Time.timeScale = 1;
                Check((string)oracle["Status"] == "PASS" && (int)oracle["GateCases"] == 3438 && (int)oracle["GetterCases"] == 72,
                    "The independent original ARM family gate/getter oracle passed.");
                using (var fixture = new HuntingSeasonalSpawnValidation.DepartureFixture(source))
                {
                    var capture = fixture.capture;
                    foreach (var vector in (JArray)oracle["GateVectors"])
                    {
                        int[] existing = vector["Families"].Values<int>().ToArray();
                        if (existing.Length > 4) continue; // Candidate must fit the actual five saved input slots.
                        int candidate = (int)vector["Candidate"];
                        bool accepted = (bool)vector["Accepted"];
                        var entries = existing.Select(Representative).ToList();
                        entries.Add(Representative(candidate));
                        PrepareFixture(capture, entries); capture.LockLoadout();
                        Check(capture.EquippedItemCount == existing.Length + (accepted ? 1 : 0), "Production first-family gate differs from original ARM vector " + gateCases);
                        Check(Items(capture).Select(item => HuntingRopeCapture.NativeEquipmentFamily(item.tool, item.variant))
                            .SequenceEqual(existing.Concat(accepted ? new[] { candidate } : Array.Empty<int>())),
                            "Production gate changed original saved-entry order at vector " + gateCases);
                        gateCases++;
                    }
                    Milestone(gateCases == 2304, "All2304 original gate vectors within the five saved-slot bound match production LockLoadout.");
                    foreach (var vector in (JArray)oracle["SelectionVectors"])
                    {
                        var entries = new List<(HuntingCaptureTool, int)>();
                        foreach (var row in vector["Entries"])
                            entries.Add((int)row[0] == 3 ? (HuntingCaptureTool.Wire, (int)HuntingFieldGear.WireKinds[(int)row[1]]) : Representative((int)row[0]));
                        PrepareFixture(capture, entries); capture.LockLoadout();
                        Check(capture.FieldGear.NativeWireKindLocked && capture.FieldGear.NativeWireKind == HuntingFieldGear.WireKinds[(int)vector["WireSubtype"]],
                            "Production wire controller snapshot differs from original getter vector " + selectionCases);
                        selectionCases++;
                    }
                    Milestone(selectionCases == 30, "All30 saved-order wire subtype vectors reach the real controller lock.");
                    PrepareFixture(capture, new[] { Representative(1), Representative(2),
                        (HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma), Representative(6), Representative(5), Representative(3) });
                    Check(fixture.session.CanStart && fixture.session.StartHunt(), "The real production StartHunt accepts the legacy five-slot loadout.");
                    Milestone(fixture.session.Phase == HuntingSessionPhase.Hunting && capture.IsLoadoutLocked
                        && capture.EquippedItemCount == 4 && fixture.spawner.Spawned.Count > 0,
                        "Real departure spawns the population and retains first Rope plus Gun/Light/Decoy from the first five saved entries.");
                    Check(capture.IsEquipped(Representative(1).Item1, Representative(1).Item2)
                        && !capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.HardGamma)
                        && !capture.IsToolAvailable(HuntingCaptureTool.Wire) && capture.FieldGear.NativeWireKindLocked
                        && !capture.FieldGear.NativeWireKind.HasValue, "A duplicate rope and sixth saved wire cannot become field equipment.");
                    capture.SelectRopeGrade(NdsRopeGrade.HardGamma); capture.SelectGun(HuntingGunId.HandAlpha);
                    Check(capture.ropeGrade == NdsRopeGrade.DigiAlpha && capture.Guns.Selected == HuntingGunId.HandBeta
                        && !capture.TryToggleEquipment(HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat),
                        "Post-departure selection and preparation APIs cannot introduce uncarried subtypes.");
                    Picker(capture, HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha);
                    Picker(capture, HuntingCaptureTool.Gun, (int)HuntingGunId.HandBeta);
                    Picker(capture, HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.LightAlpha, (int)HuntingFieldItemKind.Decoy);
                    Milestone(true, "Actual HUD buttons expose only the first saved rope/gun and both distinct Bait families after real departure.");
                    hudCaptureField.SetValue(hud, savedHudCapture);
                }
                using (var fixture = new HuntingSeasonalSpawnValidation.DepartureFixture(source))
                {
                    var capture = fixture.capture;
                    PrepareFixture(capture, new[] { Representative(1), Representative(3), Representative(4), Representative(5), Representative(6) });
                    Check(fixture.session.StartHunt(), "The second real departure accepts Rope/Wire/Food/Decoy/Light together.");
                    Check(capture.EquippedItemCount == 5 && capture.FieldGear.NativeWireKindLocked
                        && capture.FieldGear.NativeWireKind == HuntingFieldItemKind.NormalAlpha,
                        "The actual departure fixes the carried wire controller subtype while retaining all three Bait families.");
                    Picker(capture, HuntingCaptureTool.Bait, (int)HuntingFieldItemKind.Meat, (int)HuntingFieldItemKind.Decoy, (int)HuntingFieldItemKind.LightAlpha);
                    Picker(capture, HuntingCaptureTool.Wire, (int)HuntingFieldItemKind.NormalAlpha);
                    int stock = capture.FieldGear.Remaining(HuntingFieldItemKind.MagnetAlpha);
                    Check(!capture.FieldGear.BeginWireAttempt(HuntingFieldItemKind.MagnetAlpha, out var rejection)
                        && rejection == HuntingFieldPlacementResult.Unavailable && capture.FieldGear.Remaining(HuntingFieldItemKind.MagnetAlpha) == stock,
                        "The field controller rejects a different wire family subtype without spending stock after production departure.");
                    Milestone(true, "Food/Decoy/Light coexist despite sharing the Bait toolbar; wire subtype is fixed for the session.");
                    hudCaptureField.SetValue(hud, savedHudCapture);
                }
                using (var fixture = new HuntingSeasonalSpawnValidation.DepartureFixture(source))
                {
                    PrepareFixture(fixture.capture, new[] { (HuntingCaptureTool.Gun, -1), (HuntingCaptureTool.Hand, 0), Representative(4) });
                    Check(fixture.session.StartHunt() && fixture.capture.EquippedItemCount == 1
                        && fixture.capture.IsEquipped(Representative(4).Item1, Representative(4).Item2),
                        "Invalid saved variants are discarded without replacing the valid family during real departure.");
                }
                using (var fixture = new HuntingSeasonalSpawnValidation.DepartureFixture(source))
                {
                    var capture = fixture.capture;
                    typeof(HuntingRopeCapture).GetProperty("Inventory", Private).SetValue(capture, new HuntingInventory());
                    PrepareFixture(capture, Array.Empty<(HuntingCaptureTool, int)>());
                    foreach (var product in HuntingShop.Offers.Where(p => !p.Ground && p.Price > 0))
                        Check(!capture.TryToggleEquipment(product.Tool, product.Variant),
                            "Empty inventory cannot equip " + product.Key);
                    Check(capture.TryToggleEquipment(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
                        "The starter rope remains available after supplies run out.");
                    // Stale choices from previous trips must not displace a valid starter choice.
                    PrepareFixture(capture, new[] { (HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiBeta),
                        Representative(1), Representative(2), Representative(3), Representative(4) });
                    capture.LockLoadout();
                    Milestone(capture.EquippedItemCount == 1 && capture.IsEquipped(HuntingCaptureTool.Rope, (int)NdsRopeGrade.DigiAlpha),
                        "Departure removes unowned equipment and depleted supplies before locking the loadout.");
                }
                Check(source.area.Animals.Count == oldPopulation && source.Spawned.Count == oldSpawned,
                    "Independent departures leave the live hunt population unchanged.");
                File.WriteAllText(report, Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = true, checks, gateCases, selectionCases, milestones,
                    nativeEvidence = "Nds_Wire_Loadout_2026-11-26.json",
                    scope = "Original ARM first-family gate and getter compared with production LockLoadout; actual StartHunt, wire-controller snapshot, actual HUD selection. Same-family replacement while preparing is a ProjectZ UI convenience, not a claim of decoded original menu behavior."
                }, Newtonsoft.Json.Formatting.Indented));
                Debug.Log("[Hunting][Loadout] PASS " + checks + " checks including actual departure and HUD.");
            }
            catch (Exception error)
            {
                File.WriteAllText(report, Newtonsoft.Json.JsonConvert.SerializeObject(new { passed = false, checks, gateCases, selectionCases, milestones, error = error.ToString() }, Newtonsoft.Json.Formatting.Indented));
                throw;
            }
            finally
            {
                hudCaptureField.SetValue(hud, savedHudCapture); hudMenuField.SetValue(hud, savedMenu); hudPreviousTool.SetValue(hud, savedPrevious);
                updatePicker.Invoke(hud, new object[] { 640f });
                Time.timeScale = oldScale; EditorApplication.isPaused = oldPaused;
            }
        }
    }
}
