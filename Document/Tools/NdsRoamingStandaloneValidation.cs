using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
static class Program
{
 static int checks;
 static void Check(bool ok,string label) { if(!ok)throw new Exception(label); checks++; }
 static void Main(string[] args)
 {
  using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));
  foreach(var sequence in doc.RootElement.GetProperty("sequences").EnumerateArray())
  {
   int seed=sequence.GetProperty("seed").GetInt32();var rng=new NdsHuntingRandom(seed);
   foreach(var row in sequence.GetProperty("draws").EnumerateArray())
   {int stream=row[0].GetInt32(),limit=row[1].GetInt32(),expected=row[2].GetInt32();
    Check((stream<0?rng.NextScaled(limit):rng.NextRaw(stream))==expected,"Native RNG seed="+seed+", stream="+stream+", limit="+limit);}
  }
  foreach(var row in doc.RootElement.GetProperty("scaled").EnumerateArray())
   Check(NdsHuntingRandom.ScaleRaw(row[0].GetInt32(),row[1].GetInt32())==row[2].GetInt32(),"Native scaled draw");
  foreach(var row in doc.RootElement.GetProperty("modes").EnumerateArray())
   Check((int)NdsRoamingRules.SelectMode(row[0].GetInt32()==0?0:1,row[1].GetInt32()!=0)+2==row[2].GetInt32(),"Native mode transition");
  foreach(var row in doc.RootElement.GetProperty("food").EnumerateArray())
   Check((int)NdsRoamingRules.FoodMode(row[0].GetInt32(),row[1].GetInt32())+2==row[2].GetInt32(),"Native food approach threshold");
  foreach(var row in doc.RootElement.GetProperty("decisions").EnumerateArray())
  {
   int roll=row[0].GetInt32();Check(NdsRoamingRules.SelectDestination(roll)==row[1].GetBoolean(),"Native idle gate");
   Check((NdsRoamingRules.SelectMode(roll,false)==NdsRoamingMode.Walk)==row[2].GetBoolean(),"Native slow flag");
   Check(NdsRoamingRules.DestinationKind(roll)==row[3].GetInt32(),"Native destination kind");
  }
  foreach(var row in doc.RootElement.GetProperty("trig").EnumerateArray())
   foreach(int radius in new[]{32,64})
   {NdsRoamingRules.DestinationOffset(row[0].GetInt32(),radius,out float x,out float y);
    Check(x==row[1].GetInt32()*radius/4096f&&y==row[2].GetInt32()*radius/4096f,"Native quantized circular destination");}
  foreach(var row in doc.RootElement.GetProperty("fastFatigue").EnumerateArray())
  {
   int maximum=row[0].GetInt32();int stage=maximum==360?0:maximum==2520?1:maximum==3960?2:maximum==6120?3:4;
   var f=new NdsWildlifeFatigue(stage);typeof(NdsWildlifeFatigue).GetProperty("Value").SetValue(f,row[1].GetInt32());
   Check(f.MustLeaveFastWalk==row[2].GetBoolean(),"Native high-fatigue transition");
  }
  for(int mode=0;mode<2;mode++)for(int poison=0;poison<2;poison++)for(int sleepy=0;sleepy<2;sleepy++)
   Check(Math.Abs(NdsRoamingRules.SpeedMultiplier((NdsRoamingMode)mode,sleepy!=0,poison!=0)-(mode==1?2f:poison!=0||sleepy!=0?1f/3:1))<.00001f,"Movement status and fast-mode bypass");
  foreach(int fps in new[]{30,60,120,144})
  {
   var f=new NdsWildlifeFatigue(2);f.ApplySleepAmmunition();int before=f.Value;f.EnterFastWalk();
   for(int i=0;i<fps;i++)f.Advance(1d/fps,NdsFatigueActivity.FastWalk,true,()=>0);
   Check(f.Value==before-60&&!f.IsDrowsy&&!f.IsResting,"Fast movement lowers fatigue even when full; FPS="+fps);
  }
  Console.WriteLine("PASS: "+checks+" native RNG/roaming and production fatigue assertions.");
 }
}
