using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
public static class NdsTouchReactionStandaloneValidation
{
    static int assertions;
    static void Equal<T>(T expected, T actual, string label)
    { assertions++; if (!Equals(expected, actual)) throw new Exception(label + ": expected=" + expected + ", actual=" + actual); }
    static int[] Numbers(JsonElement e)
    { var a = new int[e.GetArrayLength()]; for(int i=0;i<a.Length;i++) a[i]=e[i].GetInt32(); return a; }
    public static int Main(string[] args)
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(args[0])); var root=doc.RootElement;
        var shake=new NdsTouchReaction(); shake.Begin();
        foreach(var row in root.GetProperty("shake").EnumerateArray())
        {
            Equal(row.GetProperty("amplitude").GetInt32(),shake.Amplitude,"Shake amplitude");
            Equal(row.GetProperty("counter").GetInt32(),shake.Counter,"Shake counter");
            Equal(row.GetProperty("height").GetInt32(),shake.HeightQ12,"Shake height");
            Equal(row.GetProperty("transition").GetInt32(),shake.IsActive?-1:shake.FollowupState,"Shake expiry before events");
            shake.AdvanceCommonTick();
        }
        int n=0;
        foreach(var row in root.GetProperty("vectors").EnumerateArray())
        {
            int[] p=Numbers(row.GetProperty("input")), expected=Numbers(row.GetProperty("destination"));
            int state=NdsTouchReaction.GetDisturbanceDestinationQ12(p[0],p[1],p[2],p[3],p[4],p[5]!=0,out int x,out int y);
            Equal(row.GetProperty("state").GetInt32(),state,"Disturbance state "+n);
            Equal(expected[0],x,"Disturbance X "+n); Equal(expected[1],y,"Disturbance Y "+n++);
        }
        n=0;
        foreach(var row in root.GetProperty("movement").EnumerateArray())
        {
            int[] p=Numbers(row.GetProperty("input")), expected=Numbers(row.GetProperty("delta"));
            NdsTouchReaction.ScaleRetreatStepQ12(p[0],p[1],p[2],p[3]!=0,out int x,out int y);
            Equal(expected[0],x,"Mode1 X "+n);Equal(expected[1],y,"Mode1 Y "+n++);
        }
        foreach(var row in root.GetProperty("goals").EnumerateArray())
        {
            int[] p=Numbers(row.GetProperty("input"));
            Equal(row.GetProperty("reached").GetBoolean(),NdsTouchReaction.ReachedDestinationQ12(p[0],p[1],p[2],p[3]),"Goal quantization");
        }
        foreach(var row in root.GetProperty("stateEventQueries").EnumerateArray())
        {
            int state=row.GetProperty("state").GetInt32();bool mark=false,disturb=false;
            foreach(var e in row.GetProperty("events").EnumerateArray()){mark|=e.GetInt32()==35;disturb|=e.GetInt32()==16;}
            Equal(mark,NdsTouchReaction.AcceptsMark(state),"Original mark handler "+state);
            Equal(disturb,NdsTouchReaction.AcceptsDisturbance(state),"Original disturbance handler "+state);
        }
        Console.WriteLine("PASS: "+assertions+" production assertions against original state6 shake, event16 destination, mode1 movement, integer arrival and event handler matrix.");
        Console.WriteLine("Actual original ARM/SDK with controlled float/DIV/SQRT/environment calls; not whole Unity integration.");
        return 0;
    }
}
