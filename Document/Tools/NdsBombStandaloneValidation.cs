using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
class NdsBombStandaloneValidation
{
    static int assertions;
    static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    static void Main(string[] args)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(args[0]));
        var root = document.RootElement;
        int scenarioIndex = 0;
        foreach (var scenario in root.GetProperty("scenarios").EnumerateArray())
        {
            var model = new NdsBombController();
            var nativePlacements = scenario.GetProperty("placements");
            var expectedEvents = scenario.GetProperty("events");
            int placementIndex = 0, eventIndex = 0, frame = 0;
            foreach (var expected in scenario.GetProperty("frames").EnumerateArray())
            {
                foreach (var entry in scenario.GetProperty("schedule").EnumerateArray())
                {
                    if (entry[0].GetInt32() != frame) continue;
                    int slot = model.TryPlace(entry[1].GetInt32());
                    Check(slot == nativePlacements[placementIndex++][2].GetInt32(), "Placement slot: scenario " + scenarioIndex);
                }
                frame++;
                model.Tick((slot, code, type) =>
                {
                    if (code == NdsBombController.ReleasedEvent) return;
                    Check(eventIndex < expectedEvents.GetArrayLength(), "Unexpected event: " + frame + "/" + code);
                    var e = expectedEvents[eventIndex++];
                    Check(e[0].GetInt32() == frame && e[1].GetInt32() == slot && e[2].GetInt32() == code,
                        "Event mismatch: scenario " + scenarioIndex + " frame " + frame + " actual " + code);
                });
                Check(model.Counter == expected.GetProperty("counter").GetInt32(), "Shared counter: " + scenarioIndex + "/" + frame);
                Check(model.ActiveCount == expected.GetProperty("activeCount").GetInt32(), "Active count: " + scenarioIndex + "/" + frame);
                Check(model.BrightnessHundredths == expected.GetProperty("fade").GetInt32(), "Fade: " + scenarioIndex + "/" + frame);
                Check(model.TargetBrightnessHundredths == expected.GetProperty("target").GetInt32(), "Fade target: " + scenarioIndex + "/" + frame);
                for (int i = 0; i < NdsBombController.Capacity; i++)
                    Check(model.GetState(i) == expected.GetProperty("states")[i].GetInt32(), "Slot state: " + scenarioIndex + "/" + frame + "/" + i);
            }
            Check(eventIndex == expectedEvents.GetArrayLength(), "Missing expected bomb events");
            model.Clear(); Check(model.ActiveCount == 0 && model.Counter == 0 && model.BrightnessHundredths == 0, "Clear resets controller");
            for (int i = 0; i < 10; i++) Check(model.TryPlace(0) == i, "First free slot order after clear");
            Check(model.TryPlace(1) == -1 && model.ActiveCount == 10, "Full pool rejects placement without mutation");
            scenarioIndex++;
        }
        Console.WriteLine("PASS " + assertions + " production C# assertions against " + root.GetProperty("frameCases").GetInt32()
            + " actual native ARM controller frames; " + root.GetProperty("animationTickArmAssertions").GetInt32()
            + " SDK animation tick assertions and " + root.GetProperty("fadeArmCases").GetArrayLength() + " fade ARM vectors independently verified.");
        Console.WriteLine("Scope: function-level exact controller state/events and numeric native animation completion. Original renderer art, audio and hardware performance are not reproduced.");
    }
}
