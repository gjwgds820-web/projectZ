using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingCaptureBalanceValidation
    {
        // The old 18 HP/sec and ten-second refill requirements were superseded
        // by the user's NDS-rules selection. Expected constants here come from
        // YDIK, independently recorded in the ARM oracle checked in the first step.
        [MenuItem("Tools/Project Z/Wildlife/Validate Capture Balance")]
        public static void Validate()
        {
            Directory.CreateDirectory("../Document/Validation");
            var checks = new List<string>();
            void Check(bool ok, string label)
            {
                if (!ok) throw new InvalidOperationException(label);
                checks.Add(label);
            }
            try
            {
                NdsRopeValidation.ValidateArithmetic();
                Check(true, "1800 native ARM steps and 360 damage-rate cases pass the independent oracle");
                string json = File.ReadAllText(WildlifeTableEditor.JsonSourcePath);
                var table = WildlifeTable.Parse(json);
                Check(table.Animals.Count == 45, "All 45 authored animal profiles load");
                foreach (var animal in table.Animals.Values)
                {
                    Check(animal.MaxHp > 0 && animal.Strength > 0 && animal.CaptureResistance > 0
                        && animal.FleeMultiplier >= 1 && animal.FleeMultiplier <= 5
                        && animal.RopeResistanceType >= 0 && animal.RopeResistanceType <= 2,
                        animal.Id + " has bounded capture profile data");
                    Check(animal.CaptureRank >= 1 && animal.CaptureRank <= 3
                        && (int)animal.CaptureStage >= 1 && (int)animal.CaptureStage <= 5,
                        animal.Id + " maps to a supported native capture stage and rank");
                }
                foreach (int distance in new[] { 39, 40, 79, 80, 160, 161 })
                {
                    var rope = new NdsRopeState(NdsRopeGrade.DigiAlpha, 512);
                    rope.Step(distance * 4096, 0, 1, false);
                    var expected = distance < 40 ? NdsRopePhase.Slack
                        : distance < 80 ? NdsRopePhase.Taut
                        : distance <= 160 ? NdsRopePhase.Strong : NdsRopePhase.Broken;
                    Check(rope.phase == expected, "Native distance boundary " + distance);
                    Check(rope.remaining == (distance < 40 ? 360 : distance > 160 ? 0 : 359),
                        "Native first-tick durability at distance " + distance);
                }
                for (int grade = 0; grade < 12; grade++)
                {
                    int maximum = new[] { 360, 720, 1020 }[grade % 3];
                    var rope = new NdsRopeState((NdsRopeGrade)grade, 512)
                    { remaining = maximum - 25 };
                    for (int tick = 1; tick <= 3; tick++)
                    {
                        int damage = rope.Step(20 * 4096, 0, 1, false);
                        Check(damage == 0 && rope.remaining == Math.Min(maximum - 25 + tick * 10, maximum),
                            "Grade " + grade + ": slack adds ten units per native tick and clamps, tick " + tick);
                    }
                    rope.Step(161 * 4096, 0, 1, false);
                    int brokenDamage = rope.Step(20 * 4096, 0, 1, false);
                    Check(rope.IsBroken && rope.remaining == 0 && brokenDamage == 0,
                        "Grade " + grade + ": a snapped rope cannot recover or deal new damage");
                }

                int DamageAtFixedTension(int distance)
                {
                    var state = new NdsRopeState(NdsRopeGrade.DigiGamma, 512);
                    int dealt = 0;
                    for (int tick = 0; tick < 60; tick++)
                        dealt += state.Step(distance * 4096, 0, 1, false);
                    Check(!state.IsBroken, "Gamma rope survives one second at fixed tension " + distance);
                    return dealt;
                }
                Check(DamageAtFixedTension(50) == 7,
                    "Stationary normal tension accumulates seven HP from sixty Q12 eighth-HP ticks");
                Check(DamageAtFixedTension(100) == 15,
                    "Stationary strong tension doubles native accumulation to fifteen HP");
                Check(DamageAtFixedTension(20) == 0, "A stationary slack grip never damages HP");

                // The ARM routine subtracts ONE Q12 unit after damage, even when
                // this tick deals multiple HP. The former world-distance adapter
                // discarded all whole units, diverging as soon as the rate exceeded 4096.
                var worldStep = typeof(NdsRopeState).GetMethod("StepAtWorldDistance",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Check(worldStep != null, "Gameplay world-distance native-step adapter exists");
                foreach (int distance in new[] { 50, 100 })
                {
                    var native = new NdsRopeState(NdsRopeGrade.DigiGamma, 8192);
                    var world = new NdsRopeState(NdsRopeGrade.DigiGamma, 8192);
                    for (int tick = 1; tick <= 6; tick++)
                    {
                        int nativeDamage = native.Step(distance * 4096, 0, 2, true);
                        int worldDamage = (int)worldStep.Invoke(world, new object[]
                        { NdsRopeRules.SquaredLength(distance * 4096, 0), 2, true });
                        int expectedDamage = distance == 50 ? tick + 1 : 3 * tick + 1;
                        int expectedCarry = (distance == 50 ? 4096 : 12288) * tick;
                        Check(nativeDamage == expectedDamage && native.damageCarry == expectedCarry,
                            "Rate 8192 native single-unit carry, distance " + distance + ", tick " + tick);
                        Check(worldDamage == expectedDamage && world.damageCarry == expectedCarry
                            && world.remaining == native.remaining && world.capacity == native.capacity
                            && world.phase == native.phase,
                            "Rate 8192 gameplay/native equivalence, distance " + distance + ", tick " + tick);
                    }
                }

                var weak = new NdsRopeState(NdsRopeGrade.DigiAlpha, 0);
                var strong = new NdsRopeState(NdsRopeGrade.DigiAlpha, 0);
                var brace = new NdsRopeState(NdsRopeGrade.DigiAlpha, 0);
                weak.Step(100 * 4096, 0, 1, false);
                strong.Step(100 * 4096, 0, 2, false);
                brace.Step(100 * 4096, 0, 2, true);
                Check(weak.remaining == 359 && strong.remaining == 357 && brace.remaining == 356,
                    "Native resistance type 2 and bracing consume the recorded extra durability units");
                Check(NdsRopeRules.DamageRate(NdsRopeGrade.DigiAlpha, NdsCaptureStage.Champion, 1, 100) == 0,
                    "A basic rope cannot damage a stage outside its native equipment tier");

                var raw = JsonUtility.FromJson<WildlifeTable.Document>(json);
                foreach (string bad in new[] { "", "NaN", "0", "-1", "10001" })
                {
                    string previous = raw.Animal[0].MaxHP; raw.Animal[0].MaxHP = bad;
                    bool rejected = false;
                    try { WildlifeTable.Parse(JsonUtility.ToJson(raw)); }
                    catch (FormatException) { rejected = true; }
                    raw.Animal[0].MaxHP = previous;
                    Check(rejected, "Invalid HP rejected: " + bad);
                }
                File.WriteAllText("../Document/Validation/HuntingCapture_Balance_Validation.txt",
                    "PASS: " + checks.Count + " checks (NDS rules; supersedes 2026-11-17 custom balance expectations)\n"
                    + string.Join("\n", checks));
                Debug.Log("[Capture balance] Native-rule checks passed: " + checks.Count);
            }
            catch (Exception e)
            {
                File.WriteAllText("../Document/Validation/HuntingCapture_Balance_Validation.txt",
                    "FAIL: " + e + "\nCompleted checks:\n" + string.Join("\n", checks));
                throw;
            }
        }
    }
}
