using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
static class Program
{
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    static bool Near(double a, double b) => Math.Abs(a-b) < 1e-7;
    static uint U(JsonElement p,string key,uint fallback=0) => p.TryGetProperty(key,out var v)?v.GetUInt32():fallback;
    static void Main(string[] args)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(args[0]));
        foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray())
        {
            var input=row.GetProperty("input");var expected=row.GetProperty("output");
            var c=new NdsHuntingClock(U(input,"minutes"),U(input,"carry"),input.GetProperty("previous").GetUInt64(),
                U(input,"running",1)!=0,U(input,"days"));
            c.Paused=U(input,"paused")!=0;c.ExtraMinutes=U(input,"extra");
            c.Sample(input.GetProperty("now").GetUInt64());
            Check(c.Minutes==U(expected,"minutes")&&c.Carry==U(expected,"carry")&&c.AddedMinutes==U(expected,"added")
                &&c.PreviousTicks==expected.GetProperty("previous").GetUInt64()&&c.Running==(U(expected,"running")!=0)
                &&c.Year==U(expected,"days"),"Original clock ARM vector "+checks);
        }
        var trace=document.RootElement.GetProperty("nominal60HzTrace");
        foreach(int fps in new[]{30,60,120,144})
        {
            var t=new HuntingSessionTimeline();Check(t.Start(12,22),"Start");
            Check(t.NativeClock.PreviousTicks==1000000&&t.NativeClock.Minutes==720&&t.LogicalTickCount==0,"Start primes without progress");
            double consumed=0;int frames=0;
            while(t.Phase==HuntingSessionPhase.Hunting&&frames<=fps*201)
            {
                consumed+=t.Advance(1d/fps);frames++;
                if(t.LogicalTickCount==0){Check(t.ElapsedMinutes==0,"Subtick no progress");continue;}
                var r=trace[(int)t.LogicalTickCount-1];
                Check(t.NativeClock.PreviousTicks==r[1].GetUInt64()&&t.NativeClock.Minutes==r[2].GetUInt32()
                    &&t.NativeClock.Carry==r[3].GetUInt32()&&t.NativeClock.AddedMinutes==r[4].GetUInt32()
                    &&t.ElapsedMinutes==r[2].GetUInt32()-720,"Production timeline/native frame; FPS="+fps+" frame="+frames);
            }
            Check(t.Phase==HuntingSessionPhase.Finished&&Near(consumed,180)&&t.CurrentHour==15 && t.RemainingSeconds==0,"Nominal deadline/consumed time "+fps);
        }
        var hitch=new HuntingSessionTimeline();hitch.Start(12,22);double used=0;
        foreach(double dt in new[]{.001,.006,.01,.4,2.5,17.083,5d,1000d})
        {
            used+=hitch.Advance(dt);
            if(hitch.LogicalTickCount==0)continue;
            var r=trace[(int)hitch.LogicalTickCount-1];
            Check(hitch.NativeClock.Minutes==r[2].GetUInt32()&&hitch.NativeClock.Carry==r[3].GetUInt32()
                &&hitch.ElapsedMinutes==r[2].GetUInt32()-720,"Hitch partition native frame parity");
        }
        Check(hitch.Phase==HuntingSessionPhase.Finished&&Near(used,180),"Hitch excludes overshoot");
        var boundary=new HuntingSessionTimeline();boundary.Start(12,22);
        boundary.Advance(24d/25);Check(boundary.ElapsedMinutes==0&&boundary.NativeClock.Carry==384,"24 ticks before minute");
        boundary.Advance(1d/25);Check(boundary.ElapsedMinutes==1&&boundary.NativeClock.Carry==0,"25th tick advances native minute");
        foreach(double invalid in new[]{0d,-1d,double.NaN,double.PositiveInfinity})
            Check(boundary.Advance(invalid)==0&&boundary.ElapsedMinutes==1,"Invalid delta immutable");
        foreach(double minute in new[]{600.5,839.75,840.5,1319.5})
        {
            var t=new HuntingSessionTimeline();t.Start(minute/60,22);
            Check(Near(t.CurrentHour*60,minute)&&t.ElapsedMinutes==0,"Fractional save preserved at departure");
            t.Advance(179.99);
            Check(t.Phase==HuntingSessionPhase.Hunting && Near(t.RemainingSeconds,.01),"Fractional or late save still has 180 seconds");
            Check(Near(t.Advance(1000),.01),"Overshoot ignored");
            Check(Near(t.CurrentHour*60,Math.Min(Math.Floor(minute)+180,1320))
                &&t.Phase==HuntingSessionPhase.Finished,"Fractional save final integer native deadline");
        }
        var manual=new HuntingSessionTimeline();manual.Start(8,22);manual.Advance(30);
        Check(manual.End(HuntingEndReason.Returned)&&manual.CurrentHour==8.5,"Manual return retains elapsed minute");
        var custom=new HuntingSessionTimeline();custom.Start(23.5,24);custom.Advance(180);
        Check(custom.CurrentHour==24&&custom.Phase==HuntingSessionPhase.Finished,"Custom midnight boundary");
        Console.WriteLine("PASS: "+checks+" production clock/native ARM, scheduler, hitch, save boundary assertions.");
    }
}
