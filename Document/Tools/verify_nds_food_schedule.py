"""Original main-creature slot update + actor FSM + SDK animation order.
Controlled sprite assets, viewport and graphics submission; no ROM bytes exported.
"""
import sys,json,argparse,datetime
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_common_order import CommonArm,PARENT,INNER,VIS,STAT,SPEC,VTABLE
from nds_static import NdsRom
from native_enclosure_oracle import MASK,signed
RECORD=VIS-4
MANAGER,RECT,SEQ,FRAMES,FOOD,PVT=0x03100000,0x03110000,0x03120000,0x03121000,0x03130000,0x03140000
class FoodScheduleArm(CommonArm):
 def __init__(self,rom,durations=(25,31),offscreen=False,entry=False):
  super().__init__(rom,state=5,hp=1000)
  self.schedule=[];self.draws=[];self.durations=durations;self.entry=entry
  self.write(PARENT,PVT);self.write(PVT+12,0x210edfc);self.write(PARENT+0x118,0)
  self.write(RECORD+0x6f4,2);self.write(RECORD+0x704,PARENT);self.write(RECORD+0x6d4,1);self.write(RECORD+0x6dc,4096)
  self.write(rom.u32(0x2064b0c),MANAGER);self.write(MANAGER+12,RECORD);self.write(MANAGER+0xc1b0,MASK)
  self.write(VIS+0x24,(1000 if offscreen else 100)*4096);self.write(VIS+0x28,100*4096)
  self.write(VIS+0x58,1<<24)
  self.write(RECT,(10<<16)|((-10)&65535));self.write(RECT+4,(10<<16)|10)
  self.write(INNER+0xa4,FOOD);self.write(SPEC+12,3);self.write(STAT+8,0);self.write(FOOD+0xd4,1000);self.write(FOOD+0xd8,1)
  self.reset_clock()
  if entry:
   self.write(INNER+8,2)
   for dest,source in ((0x48,0x24),(0x4c,0x28),(0xa8,0x24),(0xac,0x28)):self.write(INNER+dest,self.read(VIS+source))
 def reset_clock(self):
  for off,v in ((0,FRAMES),(4,FRAMES),(12,1),(20,4096),(28,SEQ)):self.write(VIS+0x70+off,v)
  self.write(SEQ,len(self.durations));self.write(SEQ+8,2);self.write(SEQ+12,FRAMES)
  for i,d in enumerate(self.durations):self.write(FRAMES+i*8+4,d)
 def call(self,a):
  if a in (0x2064fc8,0x20659f8,0x2064100,0x210edfc,0x2065a04,0x2046e9c,0x202eedc,0x201c7b4) or 0x202d400<=a<0x202d900:
   if a in (0x210edfc,0x2065a04,0x2046e9c,0x202d61c,0x202d7f8):
    self.schedule.append(dict(tick=self.frame,call=hex(a),arg=hex(self.r[0]),frame=(self.read(VIS+0x70)-FRAMES)//8))
   self.r[15]=a
  elif a==0x2112008:self.r[15]=a
  elif a==0x210f5e8 and self.entry:self.reset_clock() # controlled animation asset selection; real entry caller
  elif a==0x20472ec:self.r[0]=RECT
  elif a==0x2047490:self.draws.append(dict(tick=self.frame,sprite=hex(self.r[1])))
  elif a in (0x202ecd8,0x2046760):pass # cell data upload and graphics flags, no clock mutation
  else:super().call(a)
 def game_tick(self):
  self.frame+=1;before=self.read(FOOD+0xd4);start=len(self.schedule)
  self.r[1]=1;self.invoke(0x2064fc8,MANAGER)
  return dict(tick=self.frame,frameAfter=(self.read(VIS+0x70)-FRAMES)//8,bit=before-self.read(FOOD+0xd4),trace=self.schedule[start:])
def main():
 p=argparse.ArgumentParser();p.add_argument('--rom',default=r'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds');p.add_argument('--out',default='Document/Validation/Nds_Food_Schedule_2026-11-26.json');a=p.parse_args();rom=NdsRom(a.rom)
 cases=[];steps=0
 for entry in (False,True):
  for duration in ((25,31),(31,31),(31,37),(31,)):
   for offscreen in (False,True):
    m=FoodScheduleArm(rom,duration,offscreen,entry);rows=[m.game_tick() for _ in range(300)]
    bites=[r['tick'] for r in rows if r['bit']]
    expected=[] if len(duration)==1 else list(range(duration[0]+1,301,sum(duration)))
    assert bites==expected,(duration,offscreen,bites,expected)
    for row in rows:
     calls=[t['call'] for t in row['trace'] if t['arg'] in (hex(PARENT),hex(VIS),hex(VIS+0x70))]
     if entry and row['tick']==1:
      assert '0x202d7f8' not in calls and '0x202d61c' in calls,calls
     else:
      assert calls[:2]==['0x210edfc','0x202d7f8'],calls
      assert calls.index('0x202d7f8')<calls.index('0x202d61c')
    main_draws=len([d for d in m.draws if d['sprite']==hex(VIS)])
    assert main_draws==(0 if offscreen else 300),(offscreen,main_draws)
    cases.append(dict(entryFromState2=entry,durations=duration,offscreen=offscreen,biteTicks=bites,mainDraws=main_draws,frames=rows));steps+=m.steps
 data=dict(status='PASS',romSha256=rom.sha256,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),cases=cases,armInstructions=steps,
  scope='Actual 32-slot manager2064FC8, main-creature2064100, parent210EDFC, actor5 FSM, SDK frame getter and animation tick, and render culling2065A04. RAM NANR fixture uses original numeric durations. Graphics cell upload/copy and sprite bounds are controlled callbacks; movement/status helpers inherit bounded common-order fixtures. Half of cases start inside state5 frame0/counter0; half execute actual state2 arrival/exit, state5 entry and same-update SDK advance. Animation asset selection210F5E8 is a controlled clock reset; original asset loading and full-game hardware remain separate.')
 Path(a.out).write_text(json.dumps(data,separators=(',',':'))+'\n',encoding='utf-8');print('PASS',len(cases),'cases',steps,'original ARM instructions; visible/offscreen bites',cases[0]['biteTicks'])
if __name__=='__main__':main()
