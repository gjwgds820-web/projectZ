"""Execute original HP, trait and actor velocity ARM blocks with modeled math ABI.
No ROM bytes/assets exported; outputs numeric oracle vectors only.
"""
import argparse,json,struct,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_roaming import Machine,STOP
class MathProxy:
 def __init__(self,rom): self.rom=rom; self.machine=None
 def u32(self,address):
  w=self.rom.u32(address); m=self.machine
  if m is None or m.r[15]!=address or w&0x0f000000!=0x0b000000: return w
  off=w&0xffffff
  if off&0x800000:off-=1<<24
  target=address+8+off*4
  def d(i):return struct.unpack('<d',struct.pack('<II',m.r[i],m.r[i+1]))[0]
  def out(v): m.r[0],m.r[1]=struct.unpack('<II',struct.pack('<d',v))
  if target==0x0202a9f4:
   a,b=m.r[0],m.r[1];m.r[0],m.r[1]=a//b,a%b
  elif target==0x0202a1e0:out(struct.unpack('<f',struct.pack('<I',m.r[0]))[0])
  elif target==0x020292d8:out(d(0)-d(2))
  elif target==0x02028850:out(d(0)+d(2))
  elif target==0x02028dc0:out(d(0)*d(2))
  elif target==0x02028c6c:m.r[0]=int(d(0))&0xffffffff
  elif target==0x02029948:
   a,b=d(0),d(2);m.n=a<b;m.z=a==b;m.c=a>=b;m.v=False
  else:raise ValueError('Unmodeled math call '+hex(target))
  return 0xe1a00000 # ABI helper completes; keep execution at caller's next instruction.
def machine(rom):
 proxy=MathProxy(rom);m=Machine(proxy);proxy.machine=m;return m

def main(rompath,output):
 rom=NdsRom(rompath);root=Path(__file__).resolve().parents[2]
 source=json.loads((root/'Document/Research/NdsHunting_SpeciesProfiles.json').read_text(encoding='utf-8-sig'))
 trait=[]
 for cls in range(5):
  for raw in range(103):
   m=machine(rom);m.r[0]=raw;m.r[7]=0x03000000;m.r[13]=0x03010000;m.r[15]=0x02061650;m.write(m.r[13]+0x10,cls)
   m.execute({0x02061724});trait.append([cls,raw,m.read(0x03000018)])
 hp=[]
 for band in sorted({p['HpBand'] for p in source['species']}):
  base=rom.u16(0x020c9528+band*16);delta=rom.u16(0x020c9528+min(band+1,24)*16)-base
  for raw in range(103):
   m=machine(rom);m.r[0]=raw;m.r[5]=delta//2;m.r[7]=0x03000000;m.r[15]=0x020617f8;m.write(m.r[7]+0xac,base)
   m.execute({0x02061820});value=m.read(0x03000050);assert value==m.read(0x03000058)
   hp.append([band,raw,value])
 velocity=[]
 for p in source['species']:
  for t in range(8):
   m=machine(rom);m.r[0]=0x03000000;m.r[2]=0x03001000;m.r[3]=0x03002000;m.r[13]=0x03010000;m.r[14]=STOP;m.r[15]=0x02110b7c
   m.write(m.r[2],p['SpeciesId']);m.write(m.r[2]+0x18,t);m.execute({STOP})
   velocity.append([p['SpeciesId'],t,m.read(0x03000044)])
 # Independent formula checks provide a readable failure before Unity comparison.
 for cls,raw,value in trait:
  v=raw%8; a,b={0:(-1,-1),1:(6,5),2:(4,6),3:(5,4),4:(-1,-1)}[cls]
  expected=(a if raw==0 else b if raw<=4 else 0 if v in (a,b) else v) if cls in (1,2,3) else v
  assert value==expected,(cls,raw,value,expected)
 for band,raw,value in hp:
  p=next(p for p in source['species'] if p['HpBand']==band);assert value==p['HpBase']+10*(raw%p['HpRandomSlots'])
 for species,t,value in velocity:
  p=next(p for p in source['species'] if p['SpeciesId']==species)
  expected=int((p['SpeedFloat']-.3)*(1.4299999475479126 if t==p['PrimaryTrait'] else 2 if t==p['SecondaryTrait'] else 1)*4096+.5)
  assert value==expected,(species,t,value,expected)
 evidence={'romSha256':rom.sha256,'passed':True,'trait':trait,'hp':hp,'velocityQ12':velocity,
 'scope':'Original ARM branch/integer instructions interpreted. Softfloat and signed division ABI modeled with host IEEE754/integer math. Not a full emulator or exact whole-game RNG ordering claim.'}
 Path(output).write_text(json.dumps(evidence,separators=(',',':'))+'\n',encoding='utf-8')
 print(json.dumps({'passed':True,'traitCases':len(trait),'hpCases':len(hp),'velocityCases':len(velocity)}))
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('rom');ap.add_argument('output');a=ap.parse_args();main(a.rom,a.output)
