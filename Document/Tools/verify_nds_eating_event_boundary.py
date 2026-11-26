"""Original state5 fresh-bite gate and event46/53 ordering; animation frame is a fixture."""
import sys,json,itertools
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_actor_event_matrix import *
class EatingArm(MatrixArm):
 def __init__(self,rom,event,frame,latch,active,quantity,fullness,stage):
  super().__init__(rom,5,event);self.frame=frame;self.write(0x030e0000+12,stage)
  self.write(CTRL+12,latch<<16);self.write(0x030e1000+0xd8,int(active));self.write(0x030e1000+0xd4,quantity);self.write(STAT+8,fullness)
 def call(self,a):
  if a==0x202d7f8:self.r[0]=self.frame
  else:super().call(a)
def main():
 r=NdsRom(sys.argv[1]);assert r.sha256==SHA;cases=[]
 for frame,latch,active,quantity,fullness,event,stage in itertools.product((0,1,2),(0,1),(False,True),(0,1000),(0,255),(46,53),(0,1)):
  m=EatingArm(r,event,frame,latch,active,quantity,fullness,stage);result=m.invoke(0x2113b94)
  fresh=frame==1 and latch==0;early=fresh and (not active or quantity==0 or fullness==255)
  assert (event not in m.queried)==early
  assert result==(1 if early else 9 if event==46 else 15)
  if not fresh:assert m.read(0x030e1000+0xd4)==quantity and m.read(STAT+8)==fullness
  if fresh and active and quantity==1000 and stage==1:assert m.read(0x030e1000+0xd4)<quantity and m.read(STAT+8)>fullness
  cases.append(dict(nativeStage=stage,frame=frame,latchBefore=latch,foodActive=active,quantityBefore=quantity,fullnessBefore=fullness,event=event,
   queried=event in m.queried,nextState=result,quantityAfter=m.read(0x030e1000+0xd4),fullnessAfter=m.read(STAT+8),latchAfter=(m.read(CTRL+12)>>16)&255))
 p=Path('Document/Validation/NdsEatingEventBoundary_2026-11-26.json')
 p.write_text(json.dumps(dict(passed=True,romSha256=r.sha256,cases=cases,scope=__doc__,conclusion='Food inactive/quantity/fullness early return is checked only on fresh animation frame1. Nonfresh frames retain eating state until another event changes it, even if shared food was depleted by a different actor. For positive-bite stage1 the bite is consumed before testing post-bite fullness, even if fullness was already at maximum. Stage0 has zero bite size and must not be mistaken for a pre-bite fullness gate. State5 update2113F3C is a no-op. Gun/field event predicates are after the bite branch.'),indent=2)+'\n',encoding='utf-8')
 print('PASS',len(cases),'original fresh-bite/event-order cases;',p)
if __name__=='__main__':main()
