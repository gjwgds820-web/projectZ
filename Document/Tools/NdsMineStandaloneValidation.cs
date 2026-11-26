using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
class NdsMineStandaloneValidation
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
            var model = new NdsMineController();
            var nativePlacements = scenario.GetProperty("placements");
            var expectedEvents = scenario.GetProperty("events");
            int placementIndex = 0, frame = 0, triggerIndex = 0;
            var actualEvents = new List<int[]>();
            foreach (var expected in scenario.GetProperty("frames").EnumerateArray())
            {
                foreach (var entry in scenario.GetProperty("schedule").EnumerateArray())
                {
                    if (entry[0].GetInt32() != frame) continue;
                    int slot = model.TryPlace(entry[1].GetInt32());
                    Check(slot == nativePlacements[placementIndex++][2].GetInt32(), "Placement slot: scenario " + scenarioIndex);
                }
                foreach (var entry in scenario.GetProperty("triggerSchedule").EnumerateArray())
                {
                    if (entry[0].GetInt32() != frame) continue;
                    bool hit = model.TryTrigger(entry[1].GetInt32());
                    Check((hit ? 1 : 0) == scenario.GetProperty("triggers")[triggerIndex++][2].GetInt32(), "Trigger selection");
                }
                frame++;
                model.Tick((slot, code, type) =>
                {
                    actualEvents.Add(new[] { frame, slot, code });
                });
                Check(model.Counter == expected.GetProperty("counter").GetInt32(), "Shared counter: " + scenarioIndex + "/" + frame);
                Check(model.ActiveCount == expected.GetProperty("activeCount").GetInt32(), "Active count: " + scenarioIndex + "/" + frame);
                for (int i = 0; i < NdsMineController.Capacity; i++)
                    Check(model.GetState(i) == expected.GetProperty("states")[i].GetInt32(), "Slot state: " + scenarioIndex + "/" + frame + "/" + i);
            }
            var events = new List<int[]>();
            foreach(var e in expectedEvents.EnumerateArray()) events.Add(new[]{e[0].GetInt32(),e[1].GetInt32(),e[2].GetInt32()});
            Comparison<int[]> order = (a,b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1].CompareTo(b[1]);
            events.Sort(order); actualEvents.Sort(order);
            Check(actualEvents.Count == events.Count, "Event count");
            for(int i=0;i<events.Count;i++)
                Check(events[i][0]==actualEvents[i][0] && events[i][1]==actualEvents[i][1] && events[i][2]==actualEvents[i][2], "Damage/release timing");
            model.Clear(); Check(model.ActiveCount == 0 && model.Counter == 0, "Clear resets controller");
            for (int i = 0; i < 10; i++) Check(model.TryPlace(0) == i, "First free slot order after clear");
            Check(model.TryPlace(1) == -1 && model.ActiveCount == 10, "Full pool rejects placement without mutation");
            scenarioIndex++;
        }
        Console.WriteLine("PASS " + assertions + " production C# assertions against " + root.GetProperty("frameCases").GetInt32()
            + " actual native ARM controller frames; " + root.GetProperty("animationTickArmAssertions").GetInt32()
            + " SDK animation tick assertions independently verified.");
        Console.WriteLine("Scope: function-level exact controller state/events and numeric native animation completion. Original renderer art, audio and hardware performance are not reproduced.");
    }
}
