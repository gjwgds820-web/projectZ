using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;

public static class NdsWireContactStandaloneValidation
{
    static int assertions;
    static void Equal<T>(T expected, T actual, string message)
    {
        assertions++;
        if (!Equals(expected, actual)) throw new Exception(message + ": expected=" + expected + ", actual=" + actual);
    }
    static int[] Numbers(JsonElement json)
    {
        int[] values = new int[json.GetArrayLength()];
        for (int i = 0; i < values.Length; ++i) values[i] = json[i].GetInt32();
        return values;
    }
    static NdsWireContact.Slot Slot(JsonElement s, int subtype) => new NdsWireContact.Slot(
        s[0].GetInt32(), s[1].GetInt32(), s[2].GetInt32(), s[3].GetInt32(),
        s[4].GetBoolean(), subtype == 2 || subtype == 3);

    public static int Main(string[] args)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(args[0]));
        int index = 0;
        foreach (var sample in document.RootElement.GetProperty("SegmentCases").EnumerateArray())
        {
            int[] p = Numbers(sample.GetProperty("Coordinates"));
            bool actual = NdsWireContact.IntersectsNativeSegments(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]);
            Equal(sample.GetProperty("Result").GetBoolean(), actual, "Original segment " + index++);
        }
        index = 0;
        foreach (var sample in document.RootElement.GetProperty("ContactCases").EnumerateArray())
        {
            int[] actor = Numbers(sample.GetProperty("Actor"));
            int subtype = sample.GetProperty("Subtype").GetInt32();
            var slots = sample.GetProperty("Slots");
            int actual = NdsWireContact.FindFirstContact(actor[0], actor[1], actor[2], actor[3],
                Slot(slots[0], subtype), Slot(slots[1], subtype));
            Equal(sample.GetProperty("Result").GetInt32(), actual, "Original contact " + index++);
        }
        // Adapter-specific mixed types are deliberately outside the original shared-subtype oracle.
        // Empty slots must not consume the magnet halving step.
        var vertical = new NdsWireContact.Slot(0, -40960, 0, 40960, true, true);
        Equal(-1, NdsWireContact.FindFirstContact(0, 0, 65536, 65536, default, default), "Empty pool");
        Equal(0, NdsWireContact.FindFirstContact(0, 0, 65536, 65536, vertical, default), "First active index");
        Equal(1, NdsWireContact.FindFirstContact(0, 0, 65536, 65536, default, vertical), "Second active index");
        Console.WriteLine("PASS: " + assertions + " production assertions against original ARM wire vectors and explicit empty-slot invariants.");
        Console.WriteLine("No Unity input, renderer-cell parity or 3D footprint equivalence is claimed.");
        return 0;
    }
}