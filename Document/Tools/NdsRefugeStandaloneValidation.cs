using System;
using System.IO;
using System.Text.Json;
using ProjectZ.MapEdit;
static class Program
{
    static int checks;
    static void Check(bool ok,string label)
    { if(!ok)throw new Exception(label); checks++; }
    static void Invalid(Action action,string label)
    {
        bool rejected=false;
        try { action(); } catch(ArgumentException) { rejected=true; }
        Check(rejected,label);
    }
    static void Main(string[] args)
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));
        int vectors=0;
        foreach(var row in doc.RootElement.GetProperty("relocation_vectors").EnumerateArray())
        {
            int width=row.GetProperty("width").GetInt32(),height=row.GetProperty("height").GetInt32();
            var eligible=new bool[width*height];
            foreach(var cell in row.GetProperty("flaggedCells").EnumerateArray())
                eligible[cell.GetProperty("y").GetInt32()*width+cell.GetProperty("x").GetInt32()]=(cell.GetProperty("flags").GetInt32()&0x80)!=0;
            // Native source is fixed-point -> integer pixel -> signed /8 toward zero.
            // The pure C# selector accepts these grid coordinates, not pixels.
            int sourceX=row.GetProperty("sourceX").GetInt32()/8,sourceY=row.GetProperty("sourceY").GetInt32()/8;
            bool found=NdsRefugeSelection.TrySelect(eligible,width,height,sourceX,sourceY,
                row.GetProperty("rawX").GetInt32(),row.GetProperty("rawY").GetInt32(),out int x,out int y);
            string label="Native relocation vector "+vectors;
            Check(found==row.GetProperty("found").GetBoolean(),label+" found/fallback");
            Check(x==row.GetProperty("expectedX").GetInt32()/8,label+" selected column");
            Check(y==row.GetProperty("expectedY").GetInt32()/8,label+" selected row");
            vectors++;
        }
        Check(vectors==doc.RootElement.GetProperty("relocation_cases").GetInt32() && vectors==360,"All stored original ARM cases consumed");
        Check(!NdsRefugeSelection.TrySelect(new bool[25],5,5,2,2,0,0,out int emptyX,out int emptyY)
            && emptyX==2&&emptyY==2,"No candidate preserves source coordinates");
        var one=new[]{true};
        Check(NdsRefugeSelection.TrySelect(one,1,1,0,0,int.MaxValue,int.MaxValue,out int oneX,out int oneY)
            && oneX==0&&oneY==0,"Single-cell outside-source branch and maximum nonnegative raw draws");
        var narrow=new[]{true,true,true,true};
        Check(!NdsRefugeSelection.TrySelect(narrow,2,2,1,1,0,0,out int narrowX,out int narrowY)
            && narrowX==1&&narrowY==1,"Interior source with border-only candidates retains original position");
        var onlyOrigin=new bool[25];onlyOrigin[0]=true;
        Check(NdsRefugeSelection.TrySelect(onlyOrigin,5,5,-1,2,13,71,out int outsideX,out int outsideY)
            && outsideX==0&&outsideY==0,"Outside source may select a flagged border cell");
        Check(!NdsRefugeSelection.TrySelect(onlyOrigin,5,5,4,4,13,71,out int lastX,out int lastY)
            &&lastX==4&&lastY==4,"Last source index still enters native interior-source filtering");
        Invalid(()=>NdsRefugeSelection.TrySelect(null,1,1,0,0,0,0,out _,out _),"Null grid rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(Array.Empty<bool>(),0,1,0,0,0,0,out _,out _),"Zero width rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(Array.Empty<bool>(),1,0,0,0,0,0,out _,out _),"Zero height rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(one,-1,-1,0,0,0,0,out _,out _),"Negative dimensions rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(one,2,1,0,0,0,0,out _,out _),"Array size mismatch rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(one,1,1,0,0,-1,0,out _,out _),"Negative X draw rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(one,1,1,0,0,0,-1,out _,out _),"Negative Y draw rejected");
        Invalid(()=>NdsRefugeSelection.TrySelect(Array.Empty<bool>(),65536,65536,0,0,0,0,out _,out _),"Overflowing dimension product rejected before traversal");
        Console.WriteLine("PASS: "+checks+" assertions, including "+vectors+" direct original ARM relocation vectors.");
        Console.WriteLine("Scope: pure 2D cell selection. Unity refuge-cell tagging and the 3D adapter need separate integration validation.");
    }
}
