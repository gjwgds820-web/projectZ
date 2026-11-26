using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;

public static class NdsWireResponseStandaloneValidation
{
    static int assertions;
    static void Equal<T>(T expected, T actual, string label)
    {
        assertions++;
        if (!Equals(expected, actual)) throw new Exception(label + ": expected=" + expected + ", actual=" + actual);
    }
    static int[] Numbers(JsonElement e)
    {
        int[] a = new int[e.GetArrayLength()];
        for (int i = 0; i < a.Length; i++) a[i] = e[i].GetInt32();
        return a;
    }
    public static int Main(string[] args)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(args[0]));
        int n = 0;
        foreach (var test in document.RootElement.GetProperty("Vectors").EnumerateArray())
        {
            int[] p = Numbers(test.GetProperty("Input")), expected = Numbers(test.GetProperty("Direction"));
            NdsWireResponse.GetRepelDirectionQ12(p[0], p[1], p[2], p[3], p[4], p[5], out int x, out int y);
            Equal(expected[0], x, "Original repel X " + n);
            Equal(expected[1], y, "Original repel Y " + n++);
        }
        n = 0;
        foreach (var test in document.RootElement.GetProperty("MovementBranches").EnumerateArray())
        {
            int[] current = Numbers(test.GetProperty("Current")), direction = Numbers(test.GetProperty("Direction")), expected = Numbers(test.GetProperty("Destination"));
            NdsWireResponse.GetRetreatDestinationQ12(current[0], current[1], direction[0], direction[1], out int x, out int y);
            Equal(expected[0], x, "Destination X " + n);
            Equal(expected[1], y, "Destination Y " + n);
            Equal(test.GetProperty("EnterFast").GetBoolean(), NdsWireResponse.ShouldEnterFastState(test.GetProperty("State").GetInt32(), test.GetProperty("Hp").GetInt32()), "Fast-state gate " + n++);
        }
        Console.WriteLine("PASS: " + assertions + " production assertions against original Normal-wire response and movement branch.");
        Console.WriteLine("Original SDK executed; DS divide/sqrt peripheral outputs modeled. No full Unity movement/input claim.");
        return 0;
    }
}