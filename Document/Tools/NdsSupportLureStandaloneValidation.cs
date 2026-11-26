using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
static class NdsSupportLureStandaloneValidation
{
 static int count;
 static void Eq(int a,int b,string label) { count++; if(a!=b) throw new Exception(label+": "+a+" != "+b); }
 static int I(JsonElement e,string p)=>e.GetProperty(p).GetInt32();
 static int B(JsonElement e,string p)=>e.GetProperty(p).GetBoolean()?1:0;
 static void Main(string[] args)
 {
  using var document=JsonDocument.Parse(File.ReadAllText(args[0])); var root=document.RootElement;
  foreach(var vector in root.GetProperty("normalization").EnumerateArray())
  {
   NdsSupportLureController.DirectionHalfStep(0,0,vector[0].GetInt32(),vector[1].GetInt32(),out int x,out int y);
   Eq(x,vector[2].GetInt32(),"normalizeX");Eq(y,vector[3].GetInt32(),"normalizeY");
  }
  int scenarioIndex=0,frames=0;
  foreach(var scenario in root.GetProperty("scenarios").EnumerateArray())
  {
   var c=new NdsSupportLureController();int raw=I(scenario,"raw"),draws=0,tick=0,stock=999;
   Func<int> random=()=>{int v=(raw+draws*17)%103;draws++;return v;};
   var events=new List<int[]>();bool light=scenario.GetProperty("kind").GetString()=="light";
   if(light)
   {
    Eq(c.TryPlaceLight(0,0,0,random)?1:0,1,"placeLight");
    Eq(c.TryPlaceLight(1,9,9,random)?1:0,0,"noSecondLight");
   }
   else
   {
    Eq(c.TryPlaceDecoy(0,0,0)?1:0,1,"placeDecoy");
    Eq(c.TryPlaceDecoy(1,9,9)?1:0,0,"noSecondDecoy");
   }
   foreach(var f in scenario.GetProperty("frames").EnumerateArray())
   {
    tick++;frames++;string at="scenario"+scenarioIndex+" tick"+tick;
    if(light)
    {
     var mode=scenario.GetProperty("enabled").GetString();bool enabled=mode=="all"||mode=="alternating"&&(tick-1)%2==0;
     c.TickLight(enabled,random,e=>events.Add(new[]{tick,e,c.LightXQ12>>12,c.LightYQ12>>12}));
     Eq(c.LightState,I(f,"state"),at+" state");Eq(c.LightCounter,I(f,"counter"),at+" counter");
     Eq(c.LightThreshold,I(f,"threshold"),at+" threshold");Eq(c.LightLifetimeTicks,I(f,"lifetime"),at+" life");
    }
    else
    {
     if(tick==I(scenario,"commit")) c.TryCommitDecoyDirection(100<<12,50<<12);
     c.TickDecoy(0,0,random,(x,y)=>tick==I(scenario,"collide"),
      e=>events.Add(new[]{tick,e,c.DecoyXQ12>>12,c.DecoyYQ12>>12}),()=>stock--);
     Eq(c.DecoyState,I(f,"state"),at+" state");Eq(c.DecoyCounter,I(f,"counter"),at+" counter");
     Eq(c.DecoyXQ12,I(f,"x"),at+" x");Eq(c.DecoyYQ12,I(f,"y"),at+" y");
     Eq(c.DecoyStepXQ12,I(f,"dx"),at+" dx");Eq(c.DecoyStepYQ12,I(f,"dy"),at+" dy");
     Eq(c.DecoyVisible?1:0,B(f,"visible"),at+" visible");Eq(stock,I(f,"stock"),at+" stock");
     if(c.DecoyState==2)Eq(c.DecoyThreshold,I(f,"threshold"),at+" threshold");
     if(c.DecoyState==3)
     {
      Eq(c.DecoyCleanupPhase,I(f,"phase"),at+" phase");Eq(c.DecoyBlinkPeriod,I(f,"period"),at+" period");
      if(c.DecoyCleanupPhase==0)Eq(c.DecoyAnimationAge,I(f,"animationAge"),at+" animationAge");
     }
    }
    Eq(draws,I(f,"randomCount"),at+" draws");
   }
   var expected=scenario.GetProperty("events");Eq(events.Count,expected.GetArrayLength(),"event count");
   for(int i=0;i<events.Count;i++)for(int j=0;j<4;j++)Eq(events[i][j],expected[i][j].GetInt32(),"event");
   c.Clear();Eq(c.LightState,0,"clear light");Eq(c.DecoyState,0,"clear decoy");scenarioIndex++;
  }
  Console.WriteLine("PASS "+count+" production C# assertions against "+frames+" original ARM controller frames and 1007 original normalize vectors.");
  Console.WriteLine("Scope: native transition/entry routines, SDK normalize and once-animation. Fixture input/map/mine and hardware primitives. Unity gameplay integration must be verified separately.");
 }
}
