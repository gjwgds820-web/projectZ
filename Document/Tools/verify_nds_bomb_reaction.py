"""Bounded original state15 reaction entry/transition execution. No ROM bytes exported.
Real SDK magnitude/normalize/add/sub instructions execute; DIV/SQRT hardware, map
occupancy, input events, animation selection, resistance and final outcome are fixtures.
"""
import argparse,json,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_support_lure import SupportArm,CTRL,STACK
from native_enclosure_oracle import signed,STOP
SHA='2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'
PARENT,VIS,STAT=0x030a0000,0x030b0000,0x030c0000
class ReactionArm(SupportArm):
 def __init__(self,rom,xy,cls,blocked=False):
  super().__init__(rom);self.cls=cls;self.blocked=blocked;self.event=46;self.queried=[];self.outcomes=0;self.in_range=True
  self.write(CTRL+0x30,PARENT);self.write(CTRL+0x40,VIS);self.write(CTRL+0x34,STAT)
  self.write(VIS+0x24,xy[0]);self.write(VIS+0x28,xy[1]);self.write(VIS+0x2c,0)
  self.write(CTRL+0x188,0);self.write(CTRL+0x18c,0)
  self.write(rom.u32(0x2115e74),0x030d0000);self.write(0x030d0004,0x030d1000)
 def call(self,a):
  if a==0x02002a14:self.r[15]=a
  elif a==0x02043594:self.queried.append(self.r[1]);self.r[0]=int(self.event==self.r[1])
  elif a==0x02112618:assert self.r[1]==2;self.r[0]=self.cls
  elif a==0x021121a0:self.r[0]=int(self.in_range)
  elif a==0x021121f0:self.outcomes+=1;self.r[0]=1
  elif a==0x0210f5e8:assert self.r[1]==15
  else:super().call(a)
 def enter(self):
  # Damage application after15F30 is separately covered by the bomb damage audit.
  self.execute(0x2115e7c,0x2115f30)
 def phase(self):return (self.read(CTRL+12)>>16)&255
 def snapshot(self):
  return dict(phase=self.phase(),counter=self.read(CTRL+16)&65535,
   x=signed(self.read(VIS+0x24)),y=signed(self.read(VIS+0x28)),height=signed(self.read(VIS+0x2c)),
   vx=signed(self.read(CTRL+0x190)),vy=signed(self.read(CTRL+0x194)),vz=signed(self.read(CTRL+0x198)),ground=self.read(VIS+0x440))
def main():
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('--output',default='Document/Validation/NdsBombReaction_2026-11-26.json');a=p.parse_args()
 rom=NdsRom(a.rom);assert rom.sha256==SHA
 cases=[];frames=0
 points=[(0,0),(1,0),(16,0),(32,0),(64,0),(95,0),(1,1),(16,16),(32,32),(64,64),(-16,3),(-60,-60)]
 for cls in range(4):
  for blocked in (False,True):
   for x,y in points:
    m=ReactionArm(rom,(x*4096,y*4096),cls,blocked);m.enter();trace=[m.snapshot()];done=0
    for tick in range(1,501):
     result=m.invoke(0x2115b18);trace.append(m.snapshot());frames+=1
     assert 46 not in m.queried and set(m.queried)<={53}
     if result>=0:done=tick;assert result==1;break
    assert done and m.outcomes==1
    phase_one=next(i for i,r in enumerate(trace) if r['phase']==1)
    phase_four=next(i for i,r in enumerate(trace) if r['phase']==4)
    wait=181 if cls<2 else 61 if cls==2 else 0
    assert phase_four==phase_one+1+wait,(cls,x,y,phase_one,phase_four)
    assert done==phase_four+1
    cases.append(dict(x=x,y=y,resistanceClass=cls,mapBlocked=blocked,releaseTick=done,ballisticEndTick=phase_one,waitTicks=wait,trace=trace))
 # Execute same-state exit+entry for airborne and phase2 re-hits, retaining the
 # height and ushort counter exactly as the original entry does.
 for restart in (2,15):
  m=ReactionArm(rom,(0,0),1);m.enter();trace=[m.snapshot()];done=0
  for tick in range(1,501):
   if tick==restart:
    before=m.snapshot();m.event=53
    assert m.invoke(0x2115b18)==15
    m.invoke(0x2116040);m.enter();m.event=46;result=-1
    assert m.snapshot()['height']==before['height'] and m.snapshot()['counter']==before['counter']
   else:result=m.invoke(0x2115b18)
   trace.append(m.snapshot());frames+=1
   if result>=0:done=tick;assert result==1;break
  assert done
  cases.append(dict(x=0,y=0,resistanceClass=1,mapBlocked=False,restartTick=restart,releaseTick=done,trace=trace))
 # Any phase can restart on a range-accepted event53. Event46 never restarts it.
 reset=[]
 for phase in range(5):
  for event in (46,53):
   for in_range in (False,True):
    m=ReactionArm(rom,(32*4096,0),1);m.enter();m.write(CTRL+12,phase<<16);m.event=event;m.in_range=in_range
    result=m.invoke(0x2115b18)
    assert (result==15)==(event==53 and in_range)
    reset.append(dict(phase=phase,event=event,inRange=in_range,nextState=result))
 out=dict(passed=True,romSha256=rom.sha256,frameCases=frames,scenarios=cases,reentryCases=reset,
  scope='Original state15 kinematic entry through15F30 and complete transition15B18..5E70 plus original SDK VEC_Mag/VEC_Normalize/VEC_Add/VEC_Sub instructions. Exact integer DIV/SQRT MMIO modeled. Animation call, map occupancy, resistance lookup, event presence and final helper result are controlled fixtures. Original HP damage entry and outcome helper are excluded here; not full hardware/game execution.')
 Path(a.output).write_text(json.dumps(out,separators=(',',':'))+'\n',encoding='utf-8')
 print('PASS',frames,'original reaction frames;',len(cases),'scenarios;',len(reset),'reentry cases;',a.output)
 print('release tick ranges by class:',[(cls,min(c['releaseTick'] for c in cases if c['resistanceClass']==cls),max(c['releaseTick'] for c in cases if c['resistanceClass']==cls)) for cls in range(4)])
if __name__=='__main__':main()
