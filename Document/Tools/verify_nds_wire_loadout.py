"""Native hunting-loadout family deduplication and subtype getter branches.
Fixture RAM only. Asset loading and full hunt initialization are not emulated.
"""
import argparse, itertools, json, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_food_animation import AnimationMachine
GLOBAL=0x0212e1a4
TABLE=0x03010000

def gate(rom, families, candidate, special=0):
 m=AnimationMachine(rom);m.store(GLOBAL,len(families),1);m.store(GLOBAL+0x2c,TABLE);m.store(GLOBAL+0x348,special)
 for i,f in enumerate(families):m.store(TABLE+i*12+4,f)
 m.r[0]=GLOBAL;m.r[9]=candidate;m.r[13]=0x030f0000;m.r[15]=0x0211d73c
 m.execute({0x0211d784,0x0211d8ec})
 return m.r[15]==0x0211d784,m.steps

def getter(rom, entries, family, special=0, override=0):
 m=AnimationMachine(rom);m.store(GLOBAL,len(entries),1);m.store(GLOBAL+0x2c,TABLE)
 m.store(GLOBAL+0x348,special);m.store(GLOBAL+0x34c,override)
 for i,(f,s) in enumerate(entries):m.store(TABLE+i*12+4,f);m.store(TABLE+i*12+8,s)
 return m.call(0x0211f004,family,0),m.steps

def main():
 ap=argparse.ArgumentParser();ap.add_argument('--rom',default=r'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds');args=ap.parse_args();rom=NdsRom(args.rom)
 cases=[];instructions=0
 for n in range(6):
  for families in itertools.combinations(range(1,10),n):
   for candidate in range(1,10):
    actual,steps=gate(rom,families,candidate);instructions+=steps
    assert actual==(candidate not in families)
    cases.append({'Families':families,'Candidate':candidate,'Accepted':actual})
 selections=[]
 for subtype in range(6):
  for index in range(5):
   entries=[(1,0),(2,1),(4,2),(5,0)];entries.insert(index,(3,subtype))
   result,steps=getter(rom,entries,3);instructions+=steps;assert result==subtype
   selections.append({'Entries':entries,'WireSubtype':result})
 # Actual getter uses the first matching family and also has an explicit override.
 for first,second in itertools.product(range(6),repeat=2):
  result,steps=getter(rom,[(3,first),(3,second)],3);instructions+=steps;assert result==first
 for subtype in range(6):
  result,steps=getter(rom,[(3,(subtype+1)%6)],3,3,subtype);instructions+=steps;assert result==subtype
  accepted,steps=gate(rom,[1],3,3);instructions+=steps;assert not accepted
 # Guard original wire initializer write/call anchors and absence of another
 # immediate subtype store in its controller code; this is static evidence.
 assert rom.u32(0x021260dc)==0xebffe3c8
 assert rom.u32(0x021260e0)==0xe58a003c
 stores=[a for a in range(0x02126014,0x02127530,4) if rom.u32(a)&0x0ff00fff==0x0580003c]
 assert stores==[0x021260e0],stores
 output={'Status':'PASS','RomSha256':rom.sha256,'GateCases':len(cases),'GetterCases':72,'OriginalArmInstructions':instructions,'WireSubtypeStoreAddresses':[hex(a) for a in stores],'GateVectors':cases,'SelectionVectors':selections,'Scope':'Actual duplicate-family gate and family/subtype getter, with no sprite pointer (asset work bypassed by native branch). Static initializer/store anchors supplement execution. No claim of full inventory/equipment UI emulation.'}
 path=Path('Document/Validation/Nds_Wire_Loadout_2026-11-26.json');path.write_text(json.dumps(output,separators=(',',':'))+'\n',encoding='utf-8')
 print(json.dumps({k:v for k,v in output.items() if k not in ('GateVectors','SelectionVectors')}))

if __name__=='__main__':main()