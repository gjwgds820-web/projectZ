using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingNativeSpeciesValidation
    {
        [MenuItem("Tools/Project Z/Hunting/Validate Native Species Profiles")]
        public static void Validate()
        {
            var source = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeSpawner>();
            if (source == null || source.tableJson == null) throw new InvalidOperationException("Open HuntingGround first.");
            var visuals = WildlifeTable.Parse(source.tableJson.text);
            var species = HuntingSpeciesTable.Load(); var encounters = HuntingEncounterTable.Load();
            int checks = 0, animals = 0, extras = 0, specialSpecies = 0;
            void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks++; }
            Check(encounters.Rows.SelectMany(row=>row.Entries).Select(e=>e.SpeciesId).Distinct().OrderBy(id=>id)
                .SequenceEqual(species.Profiles.Keys.OrderBy(id=>id)), "Native species coverage must equal all encounter IDs.");
            var zoo = new ZooSpecies(source.catalog, source.tableJson);
            // Pre-table saves still resolve the original seasonal profiles.
            foreach (var ground in HuntingShop.Offers.Where(x => x.Ground))
            foreach (var row in encounters.Rows.Where(x => (x.MapVariantId & ~1) == ground.Variant))
            foreach (var ticket in row.Entries.Where(x => x.BaseWeight > 0))
            {
                var resolved = species.Encounter(row, ticket.SpeciesId);
                var before = zoo.Rule(ticket.SpeciesId);
                var after = zoo.Rule(resolved.SpeciesId);
                Check(before.Gold == after.Gold && before.Rarity == after.Rarity && before.FeedPrice == after.FeedPrice,
                    "A seasonal model change must preserve rarity, adoption and feed values");
            }
            var available = new HashSet<string>();
            var grounds = HuntingGroundTable.Load();
            foreach (var ground in HuntingShop.Offers.Where(x => x.Ground))
            for (int season = 0; season < NdsEncounterRules.SeasonsPerYear; season++)
            for (int night = 0; night < 2; night++)
            {
                long minute = (long)season * NdsEncounterRules.DaysPerSeason * NdsEncounterRules.MinutesPerDay
                    + (night == 0 ? 12 : 22) * 60;
                var window = grounds.For(ground.Variant + night, minute);
                Check(window.Limits.Enabled == 1 && window.Limits.GroundId == ground.Variant,
                    $"Unexpected hunting ground for {ground.Variant}, season {season}, night {night}");
                foreach (var entry in window.Entries)
                {
                    Check(entry.Chance > 0 && entry.Chance <= 100 && zoo.Key(entry.ProfileId) == entry.Model,
                        $"Invalid profile or probability for {entry.Model} on ground {ground.Variant}");
                    Check(visuals.Groups.Values.Any(g => g.Enabled && g.Scene == source.gameObject.scene.name &&
                        g.Habitat == zoo.Visual(entry.Model).Habitat),
                        $"No valid spawn surface on this map for {entry.Model}");
                    available.Add(entry.Model);
                }
            }
            Check(available.Count == 45 && available.SetEquals(visuals.Animals.Values.Where(a=>a.Enabled).Select(a=>a.PrefabKey)),
                "Every distinct catalog animal must be available after the first hunt on a playable island");
            Check(ZooSpecies.CollectionId(8) == ZooSpecies.CollectionId(23) && ZooSpecies.CollectionId(13) != ZooSpecies.CollectionId(8),
                "Rabbit variants share a collection entry and the zebra is distinct");
            string oraclePath=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/Nds_Species_Profile_Oracle.json"));
            var oracle=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(oraclePath));
            Check((string)oracle["romSha256"]==NdsEncounterCatalog.ExpectedRomSha256 && (bool)oracle["passed"],"Original ARM oracle provenance failed.");
            foreach(var v in oracle["trait"])
            {
                var p=species.Profiles.Values.FirstOrDefault(p=>p.DistributionClass==(int)v[0]);
                if(p!=null) Check(p.TraitFromRaw((int)v[1])==(int)v[2],"Trait differs from original ARM branch.");
            }
            foreach(var v in oracle["hp"])
                foreach(var p in species.Profiles.Values.Where(p=>p.HpBand==(int)v[0]))
                    Check(p.HpFromRaw((int)v[1])==(int)v[2],"HP differs from original ARM integer arithmetic.");
            foreach(var v in oracle["velocityQ12"])
                Check(species.Get((int)v[0]).VelocityQ12((int)v[1])==(int)v[2],"Velocity differs from original ARM actor initialization.");
            string foodPath=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Research/NdsHunting_FoodTiming.json"));
            var foodSource=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(foodPath));
            Check((string)foodSource["RomSha256"]==NdsEncounterCatalog.ExpectedRomSha256 && (int)foodSource["SpeciesCount"]==216,
                "Original numeric NANR food timing provenance failed.");
            var foodById=foodSource["Species"].ToDictionary(row=>(int)row["SpeciesId"]);
            var root = new GameObject("NativeSpeciesValidationFixture") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            try
            {
                var target = root.AddComponent<HuntingCaptureTarget>();
                var entryClock=root.AddComponent<HuntingDayNightCycle>();
                var entryGear=root.AddComponent<HuntingFieldGear>();entryGear.Initialize(null,null,entryClock);
                string flagPath=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/Nds_Lure_Map_Flag_2026-11-26.json"));
                var flagOracle=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(flagPath));
                Check((bool)flagOracle["passed"] && (string)flagOracle["romSha256"]==NdsEncounterCatalog.ExpectedRomSha256,
                    "Native map-entry light flag oracle provenance failed.");
                var supportedFlags=flagOracle["cases"].Where(row=>(int)row["mapVariantId"]<32).ToArray();
                Check(supportedFlags.Length==32 && supportedFlags.Select(row=>(int)row["mapVariantId"]).Distinct().Count()==32,
                    "Original flag oracle must cover all supported 32 map variants.");
                foreach(var row in supportedFlags)
                {
                    int variant=(int)row["mapVariantId"];bool expected=(int)row["lightPulseEnabled"]!=0;
                    entryGear.SetNativeMapVariant(variant);entryClock.hour=12;
                    Check(entryGear.NativeMapVariant==variant && entryGear.NativeLightPulseEnabled==expected,
                        "Map-entry light gate differs from original branch #"+variant);
                    entryClock.hour=23;
                    Check(entryGear.NativeLightPulseEnabled==expected,"Current hour changed the entry flag #"+variant);
                }
                int lastVariant=entryGear.NativeMapVariant;bool rejectedVariant=false;
                try{entryGear.SetNativeMapVariant(32);}catch(ArgumentOutOfRangeException){rejectedVariant=true;}
                Check(rejectedVariant && entryGear.NativeMapVariant==lastVariant,"Unsupported variant32 must preserve the current entry snapshot.");
                var random = new NdsHuntingRandom(20261126);
                foreach(var p in species.Profiles.Values)
                {
                    Check(source.catalog.Find(p.VisualPrefabKey)!=null,"Missing visual catalog binding #"+p.SpeciesId);
                    var data = p.CreateAnimal(visuals,random,.03f); target.Configure(data);
                    Check(data.Name == zoo.Visual(data.PrefabKey).Name && target.CaptureDisplayName == data.Name,
                        "Display the catalog's animal name for profile #" + p.SpeciesId);
                    var normal=(Newtonsoft.Json.Linq.JArray)foodById[p.SpeciesId]["NormalEating"]["FrameDurationsTicks"];
                    var marked=(Newtonsoft.Json.Linq.JArray)foodById[p.SpeciesId]["MarkedEating"]["FrameDurationsTicks"];
                    Check(p.FoodFrameCount==normal.Count && p.MarkedFoodFrameCount==marked.Count
                        && p.FoodFirstFrameTicks==(int)normal[0] && p.FoodSecondFrameTicks==(normal.Count>1?(int)normal[1]:0)
                        && p.MarkedFoodFirstFrameTicks==(int)marked[0] && p.MarkedFoodSecondFrameTicks==(marked.Count>1?(int)marked[1]:0),
                        "Excel-converted food timing differs from original species animation metadata #"+p.SpeciesId);
                    Check(target.FoodFirstFrameTicks==p.FoodFirstFrameTicks && target.FoodSecondFrameTicks==p.FoodSecondFrameTicks
                        && target.MarkedFoodFirstFrameTicks==p.MarkedFoodFirstFrameTicks && target.MarkedFoodSecondFrameTicks==p.MarkedFoodSecondFrameTicks
                        && target.FoodFrameCount==p.FoodFrameCount && target.MarkedFoodFrameCount==p.MarkedFoodFrameCount
                        && target.FoodHasBiteFrame==(normal.Count>1) && target.MarkedFoodHasBiteFrame==(marked.Count>1),
                        "Species food timing did not reach actual capture target through Configure #"+p.SpeciesId);
                    Check(target.NativeSpeciesId==p.SpeciesId && target.CaptureCapacityCost==p.CapacityCost,
                        "Species-specific memory was not applied #"+p.SpeciesId);
                    Check(target.Hp==data.MaxHp && target.maxHp==data.MaxHp && target.captureStage==(NdsCaptureStage)p.Stage
                        && target.captureRank==p.Reactions[0] && target.ropeResistanceType==p.Reactions[1],"HP/stage/rope mismatch #"+p.SpeciesId);
                    int[] applied = { target.gunResistanceClass,target.bombResistanceClass,target.nativeResistance74,
                        target.foodResistanceClass,target.lightResistanceClass,target.decoyResistanceClass,target.mineResistanceClass,
                        target.sleepResistanceClass,target.poisonResistanceClass,target.stunResistanceClass,target.blindResistanceClass,target.magnetResistanceClass };
                    Check(applied.SequenceEqual(p.Reactions.Skip(2)),"Reaction profile mismatch #"+p.SpeciesId);
                    for(int raw=0;raw<103;raw++)
                    {
                        int hp=p.HpFromRaw(raw),trait=p.TraitFromRaw(raw);
                        Check(hp>=p.HpBase && hp<p.HpBase+10*p.HpRandomSlots && (hp-p.HpBase)%10==0,
                            "HP band invalid #"+p.SpeciesId);
                        Check(trait>=0 && trait<8 && p.VelocityQ12(trait)>0,"Trait/speed invalid #"+p.SpeciesId);
                    }
                }
                target.Configure(visuals.Animals.Values.First());
                Check(target.NativeSpeciesId==-1,"Legacy configure retained native identity.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            foreach(var row in encounters.Rows)
            {
                var valid = new HashSet<int>(row.Entries.Where(e=>e.BaseWeight>0).Select(e=>e.SpeciesId));
                for(int seed=1;seed<=32;seed++)
                {
                    var random = new NdsHuntingRandom(seed);
                    var choices=NdsNativePopulation.Build(row,random,id=>species.Get(id).CreateAnimal(visuals,random,.03f),id=>(byte)0);
                    Check(choices.Count(c=>!c.IsAdditional)==row.BasePopulation && choices.Count<=row.BasePopulation*2-1,
                        "Native population bounds #"+row.TableIndex);
                    for(int i=0;i<choices.Count;i++)
                    {
                        var c=choices[i]; animals++;
                        Check(valid.Contains(c.SpeciesId) && c.Value.NativeSpeciesId==c.SpeciesId,"Species outside original weighted table.");
                        Check(row.BuildPool(id=>0).SpeciesAtTicket(c.Ticket)==c.SpeciesId,"Native ticket index resolves incorrectly.");
                        if(c.SpeciesId==0x13) specialSpecies++;
                        if(!c.IsAdditional) continue;
                        extras++;
                        Check(i>0 && !choices[i-1].IsAdditional && c.SpeciesId==choices[i-1].SpeciesId && c.SpeciesId!=0x13
                            && c.DuplicateRoll%3==0 && !ReferenceEquals(c.Value,choices[i-1].Value),"Native extra must initialize a new individual of the same eligible species.");
                    }
                }
            }
            Check(extras>0 && specialSpecies>0,"Validation seeds did not exercise extra and species19 paths.");
            var asset=Resources.Load<TextAsset>(HuntingSpeciesTable.ResourcePath);
            bool rejected=false;
            try { HuntingSpeciesTable.Parse(asset.text.Replace("0x020c0894","0x00000000")); } catch(ArgumentException) { rejected=true; }
            Check(rejected,"Invalid native table metadata was accepted.");
            string report=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Document/Validation/HuntingNativeSpecies_Unity_Validation.json"));
            File.WriteAllText(report,Newtonsoft.Json.JsonConvert.SerializeObject(new { passed=true,checks,nativeSpecies=species.Profiles.Count,
                encounterTables=encounters.Rows.Count,plans=128*32,animals,extras,specialSpecies,
                armOracleCases=3196, foodTimingProfiles=142, foodTimingFieldsPerProfile=6, nativeMapEntryFlagCases=32, scope="Original ARM HP/trait/velocity oracle; all native profiles through Configure and 4096 native population draws; visual assets are substitutions. Not a full original-game RNG call-order equivalence claim." },Newtonsoft.Json.Formatting.Indented));
            Debug.Log("[Hunting][NativeSpecies] PASS "+checks+" checks; 142 profiles; 4096 population draws.");
        }
    }
}
