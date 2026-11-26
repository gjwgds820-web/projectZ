using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
class NdsRopeRecoilStandaloneValidation
{
    static int checks;
    static void Check(bool ok,string label) { checks++; if(!ok) throw new Exception(label); }
    static void Main(string[] args)
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));
        int index=0,frames=0;
        foreach(var c in doc.RootElement.GetProperty("inertiaCases").EnumerateArray())
        {
            var m=new NdsRopeRecoil();
            m.Begin(0,0,-c.GetProperty("initialDeltaX").GetInt32(),-c.GetProperty("initialDeltaY").GetInt32());
            bool blocked=c.GetProperty("mapBlocked").GetBoolean();
            int tick=0;
            foreach(var t in c.GetProperty("trace").EnumerateArray())
            {
                if(tick>0) m.Step((x,y)=>blocked);
                int[] actual={m.XQ12,m.YQ12,m.VelocityX,m.VelocityY};
                string[] keys={"x","y","vx","vy"};
                for(int j=0;j<4;j++) Check(actual[j]==t.GetProperty(keys[j]).GetInt32(),$"case{index} tick{tick} {keys[j]} actual{actual[j]} original{t.GetProperty(keys[j])}");
                tick++;frames++;
            }
            m.Clear(); Check(m.VelocityX==0 && m.VelocityY==0,"Clear resets inertia");
            index++;
        }
        Console.WriteLine($"PASS {checks} production recoil assertions, {index} original Q12 cases, {frames} original entry/update snapshots. Timer and FSM integration are separately validated in Unity.");
    }
}
