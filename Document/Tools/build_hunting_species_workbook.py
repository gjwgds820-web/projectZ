"""Extract numeric encounter species profiles; rebuild Excel and run real JSONConverter.
Only encounter species metadata is exported. No ROM files or assets are copied.
"""
from pathlib import Path
import argparse, hashlib, json, struct, subprocess, sys
from nds_static import NdsRom
from build_hunting_encounter_workbook import write_workbook, meta
ROOT=Path(__file__).resolve().parents[2]
REACTIONS=['CaptureRank','RopeResistanceType','GunResistanceClass','BombResistanceClass','NativeResistance74','FoodResistanceClass','LightResistanceClass','DecoyResistanceClass','MineResistanceClass','SleepResistanceClass','PoisonResistanceClass','StunResistanceClass','BlindResistanceClass','MagnetResistanceClass']
def run(rom):
 image=NdsRom(rom)
 encounters=json.loads((ROOT/'Document/Research/NdsHunting_EncounterTables.json').read_text(encoding='utf-8-sig'))
 ids=sorted({entry['speciesId'] for row in encounters['encounters']['rows'] for entry in row['entries']})
 visuals=json.loads((ROOT/'DataTable/Json/Wildlife.xlsx.json').read_text(encoding='utf-8-sig'))['Animal']
 food=json.loads((ROOT/'Document/Research/NdsHunting_FoodTiming.json').read_text(encoding='utf-8-sig'))
 assert food['RomSha256']==image.sha256
 food_by_id={row['SpeciesId']:row for row in food['Species']}
 def string(address):
  out=bytearray()
  while image.u8(address): out.append(image.u8(address)); address+=1
  return out.decode('ascii')
 hp=[image.u16(0x020c9528+i*16) for i in range(25)]
 profiles=[]
 for species in ids:
  address=0x020c0894+species*132; band=image.u16(address+0x30)
  # Deterministic presentation substitution only. This does not assign animal identity
  # or real habitat to the original species. All capture rules come from native data.
  visual=visuals[(species-8)%len(visuals)]
  p={'SpeciesId':species,'Name':string(image.u32(address)), 'ResourceKey':string(image.u32(address+4)),
   'Stage':image.u32(address+12),'CapacityCost':image.u8(address+0x1d),
   'SpeedFloat':struct.unpack('<f',image.read(address+0x2c,4))[0],
   'HpBand':band,'HpBase':hp[band], 'HpRandomSlots':((hp[min(band+1,24)]-hp[band])//2)//10,
   'NativeAttribute':image.u32(address+0x18),'DistributionClass':image.u32(address+0x10),'PrimaryTrait':image.u32(address+0x48),'SecondaryTrait':image.u32(address+0x4c),
   'VisualPrefabKey':visual['PrefabKey']}
  for prefix,source in [('', 'NormalEating'),('Marked','MarkedEating')]:
   timing=food_by_id[species][source];durations=timing['FrameDurationsTicks']
   assert timing['LoopStartFrame']==0 and timing['PlayMode']==2 and len(durations) in (1,2)
   p[prefix+'FoodFirstFrameTicks']=durations[0]
   p[prefix+'FoodSecondFrameTicks']=durations[1] if len(durations)>1 else 0
   p[prefix+'FoodFrameCount']=len(durations)
  for i,key in enumerate(REACTIONS): p[key]=image.u8(address+0x70+i)
  assert 1<=p['Stage']<=5 and p['HpRandomSlots']>0 and p['CapacityCost']>0
  assert all(0<=p[key]<=3 for key in REACTIONS)
  profiles.append(p)
 evidence={'romSha256':image.sha256,'speciesTable':'0x020c0894','recordStride':132,
  'hpGrowthTable':'0x020c9528','hpGrowthBases':hp,'species':profiles,
  'anchors':{'initializer':'0x0206159c','hp':'0x02061794..0x0206181c','trait':'0x02061648..0x02061724','speed':'0x02110b7c..0x02110e20','memory':'0x02110514..0x021105d4','initialPopulation':'0x0211dbd4..0x0211dff4'},
  'presentation':'VisualPrefabKey substitutes the existing animal models only; it is not native species identity or habitat evidence.'}
 (ROOT/'Document/Research/NdsHunting_SpeciesProfiles.json').write_text(json.dumps(evidence,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 headers=list(profiles[0]); rows=[[p[h] for h in headers] for p in profiles]
 metadata=[['RomSha256','SpeciesTable','RecordStride','HpGrowthTable'],[image.sha256,'0x020c0894',132,'0x020c9528']]
 overview=[['Topic','Meaning'],['Species','142 native species present in original encounter tables'],['VisualPrefabKey','Presentation substitution only; original species identity is always SpeciesId'],['HP','HpBase + 10 * (raw stream183 % HpRandomSlots)'],['Speed','Q12 round((float32 SpeedFloat - 0.3) * trait factor * 4096)'],['Workflow','Edit Excel, run JSONConverter.exe, verify JSON; do not edit runtime JSON directly']]
 sheets=[('overview',overview),('Metadata',metadata),('Species',[headers]+rows)]
 excel=ROOT/'DataTable/Excel/NOAH_HuntingSpecies.xlsx'; write_workbook(excel,sheets)
 exe=ROOT/'DataTable/xlcsToJson/Build/JSONConverter.exe'
 subprocess.run([str(exe),'--input',str(excel),'--output',str(ROOT/'DataTable/Json'),'--log',str(ROOT/'Document/Validation/HuntingSpecies_Converter.txt')],check=True)
 output=ROOT/'DataTable/Json/NOAH_HuntingSpecies.xlsx.json'; result=json.loads(output.read_text(encoding='utf-8-sig'))
 for name,sheetrows in sheets[1:]:
  assert result[name]==[dict(zip(sheetrows[0],map(str,r))) for r in sheetrows[1:]],name+' converter mismatch'
 asset=ROOT/'Client/Assets/ProjectZ/Resources/Tables/NOAH_HuntingSpecies.json'; asset.write_bytes(output.read_bytes()); meta(asset)
 report={'passed':True,'species':len(profiles),'encounterSpeciesComplete':sorted(ids)==sorted(int(p['SpeciesId']) for p in result['Species']),
 'converterExecuted':str(exe),'excelSha256':hashlib.sha256(excel.read_bytes()).hexdigest(),'jsonSha256':hashlib.sha256(output.read_bytes()).hexdigest(),
 'runtimeBytesEqual':asset.read_bytes()==output.read_bytes(),'memoryCosts':sorted({p['CapacityCost'] for p in profiles}),'foodTimingSpecies':len(profiles),'foodTimingFieldsPerSpecies':6, 'scope':'ROM numeric table to Excel to actual converter to runtime data, not Play Mode verification.'}
 (ROOT/'Document/Validation/HuntingSpecies_Table_Validation.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8'); print(json.dumps(report))
if __name__=='__main__':
 parser=argparse.ArgumentParser(); parser.add_argument('rom'); run(parser.parse_args().rom)
