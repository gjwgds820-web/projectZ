using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
class NdsBombReactionStandaloneValidation
{
    static int assertions;
    static void Check(bool pass,string label) { assertions++; if (!pass) throw new Exception(label); }
    static void Main(string[] args)
    {
        using var d=JsonDocument.Parse(File.ReadAllText(args[0]));
        int scenarioIndex=0;
        foreach(var s in d.RootElement.GetProperty("scenarios").EnumerateArray())
        {
            var m=new NdsBombReaction();
            m.Begin(s.GetProperty("x").GetInt32()*4096,s.GetProperty("y").GetInt32()*4096,0,0,s.GetProperty("resistanceClass").GetInt32());
            bool blocked=s.GetProperty("mapBlocked").GetBoolean();
            int frame=0,release=s.GetProperty("releaseTick").GetInt32();
            foreach(var t in s.GetProperty("trace").EnumerateArray())
            {
                if(s.TryGetProperty("restartTick",out var restart) && frame==restart.GetInt32())
                    m.Begin(m.XQ12,m.YQ12,0,0,s.GetProperty("resistanceClass").GetInt32(),m.HeightQ12);
                else if(frame>0) Check(m.Step((x,y)=>blocked)==(frame==release),"State15 release tick "+scenarioIndex+"/"+frame);
                int[] actual={m.Phase,m.Counter,m.XQ12,m.YQ12,m.HeightQ12,m.VelocityX,m.VelocityY,m.VelocityZ,m.Grounded?1:0};
                string[] keys={"phase","counter","x","y","height","vx","vy","vz","ground"};
                for(int i=0;i<keys.Length;i++)
                    Check(actual[i]==t.GetProperty(keys[i]).GetInt32(),$"Scenario{scenarioIndex} frame{frame} {keys[i]} expected{t.GetProperty(keys[i])} actual{actual[i]}");
                Check(m.Active==(frame<release),"Reaction remains input-blocking through phase4");
                frame++;
            }
            Check(!m.Step((x,y)=>blocked),"Finished reaction does not finish twice");
            scenarioIndex++;
        }
        Console.WriteLine("PASS "+assertions+" production reaction assertions versus "+d.RootElement.GetProperty("frameCases")+" original ARM/SDK frames.");
    }
}
