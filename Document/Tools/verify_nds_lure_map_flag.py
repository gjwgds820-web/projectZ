"""Original overlay12 map-variant flag selection used by overlay0 light controller.
Executes map-ID/flag branch for a supplied local-dark result. Does not model the
world-map geometry/time function which computes that result.
"""
import argparse,json,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_food_animation import AnimationMachine

def main(rompath,output):
 r=NdsRom(rompath)
 assert r.u32(0x0211f10c)==0xe59f0008 and r.u32(0x0211f114)==0xe5900014
 r.overlays[0]=r.overlays[12]
 assert r.u32(0x02111f2c)==0x020ff008
 table=r.u32(0x02111f28)
 assert table==0x020c8a78 and r.u32(0x02111f30)==table+4
 word=r.u32(0x0211075c);offset=word&0xffffff
 if offset&0x800000:offset-=1<<24
 assert word&0x0f000000==0x0b000000 and 0x0211075c+8+offset*4==0x0207b12c
 cases=[]
 for row in range(17):
  for dark in (0,1):
   m=AnimationMachine(r);globalstate=0x03010000
   m.store(0x020ff008,globalstate);m.store(globalstate+0x14,999)
   m.r[15]=0x02111ec4;m.r[6]=0x03020000
   m.execute({0x02111edc});assert m.load(globalstate+0x14)==0
   m.r[15]=0x02111ee4;m.r[0]=dark;m.r[5]=row*36;m.r[4]=r.u32(table+row*36)
   m.execute({0x02111f04})
   actual=m.r[4];expected=r.u32(table+row*36+dark*4)
   assert actual==expected and m.load(globalstate+0x14)==dark
   cases.append(dict(row=row,localDarkResult=dark,mapVariantId=actual,lightPulseEnabled=m.load(globalstate+0x14)))
 out=dict(romSha256=r.sha256,passed=True,cases=cases,
 scope='Original overlay12 instructions reset global light flag and select mapvariant based on supplied local-dark helper result. Native 3D globe/daylight math, scene load and full-game execution are not covered.',
 writeAnchors=['overlay12:0x02111ED8','overlay12:0x02111F00'],readAnchor='overlay0:0x0211F114',localDarkFunction='overlay12:0x02110730..0x0211082C',
 conclusion='Hunting light pulse gate uses the map-variant flag selected on map entry. It is not a fresh current-hour night comparison in the light controller.')
 Path(output).write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8');print('PASS',len(cases),'original overlay12 map flag/variant branches')
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('output');a=p.parse_args();main(a.rom,a.output)