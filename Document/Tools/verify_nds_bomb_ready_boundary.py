"""Bounded original normal-parent/idle Hand33 and bomb HP0/common boundary audit.
Visual dispatch, RNG, event presence and the state15 phase4 outcome (normal idle)
are fixtures. All named native handler bodies and HP arithmetic execute original ARM.
"""
import sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_bomb_reaction import *
class BoundaryArm(ReactionArm):
 def __init__(self,rom,hp=0):
  super().__init__(rom,(0,0),1);self.event=-1;self.visual=[];self.sent=[];self.order=[];self.hp_reads=[]
  self.write(PARENT+0x4e8,hp);self.write(PARENT+0x4ec,1000);self.write(PARENT+0x51c,10000)
  self.write(STAT+0x58,1000);self.write(STAT+8,1000);self.write(CTRL+0x1d8,1000000);self.write(CTRL+0x38,0x030e0000)
 def call(self,a):
  if a in(0x210f968,0x210f200):self.r[15]=a
  elif a==0x2112618:self.r[0]=1
  elif a==0x210eb84:self.r[0]=1
  elif a==0x210f5e8:pass
  elif a==0x2043424:self.visual.append((self.r[0],self.r[1]))
  elif a==0x2043530:self.sent.append(self.r[1])
  elif a==0x20435a8:
   self.order.append(dict(stage='state_dispatch',hp=signed(self.read(PARENT+0x4e8))))
   # Actual phase4 branch is tested separately; this hook preserves its observable
   # default next state (idle1), allowing wrapper/common arithmetic to execute.
   self.r[0]=0
  elif a==0x2046d98:pass
  else:super().call(a)
 def read(self,a):
  if hasattr(self,'hp_reads') and a in (PARENT+0x4e8,CTRL+0x4e8):self.hp_reads.append(hex(self.r[15]))
  return super().read(a)
def main():
 r=NdsRom(sys.argv[1]);assert r.sha256==SHA;cases=[]
 for hp in (0,1,100):
  for event in (-1,33):
   m=BoundaryArm(r,hp);m.event=event;m.hp_reads=[]
   state=m.invoke(0x211274c)
   assert state==-1 and m.read(PARENT+0x4f8)==0 and not m.hp_reads
   cases.append(dict(handler='inner_idle1',hp=hp,event=event,nextState=state,ready=0,queries=m.queried))
   p=BoundaryArm(r,hp);p.event=event;p.write(CTRL+0x4e8,hp);p.hp_reads=[]
   state=p.invoke(0x210fc08)
   assert state==-1 and p.read(CTRL+0x4f8)==0 and not p.hp_reads
   assert p.visual==([(CTRL+0x520,4)] if event==33 else [])
   cases.append(dict(handler='normal_parent1',hp=hp,event=event,nextState=state,ready=0,visualDispatch=p.visual))
 for ready in (0,1):
  m=BoundaryArm(r);m.write(PARENT+0x4f8,ready);m.r[4]=PARENT;m.r[7]=0x030e0000
  m.execute(0x21170e8,0x2117148)
  assert m.sent==([22] if ready else [33])
  cases.append(dict(handler='hand_target_branch',ready=ready,event=m.sent[0]))
 for hp in (0,1,100):
  m=BoundaryArm(r,hp);m.r[1]=500;m.write(CTRL+0x4e8,hp);m.write(CTRL+0x4ec,1000);m.invoke(0x210f968)
  assert m.read(CTRL+0x4e8)==0 and m.read(CTRL+0x4f8)==0
  cases.append(dict(handler='native_damage',before=hp,after=0,ready=0))
 for hp,poison in ((0,False),(1,True),(29,True)):
  m=BoundaryArm(r,hp);m.write(CTRL+0x1d4,360)
  if poison:m.write(PARENT+0x334,1);m.write(CTRL+0x1c4,179);m.write(CTRL+0x1c8,999)
  m.invoke(0x211097c)
  after=m.read(PARENT+0x4e8)
  assert m.order==[dict(stage='state_dispatch',hp=hp)]
  assert after==(max(0,hp-30) if poison else hp+50)
  assert m.read(PARENT+0x4f8)==0
  cases.append(dict(handler='inner_update_common_overlap',before=hp,poison=poison,dispatchOrder=m.order,after=after,ready=0))
 out=dict(passed=True,romSha256=r.sha256,cases=cases,scope=__doc__,conclusion='Normal parent1 and inner idle1 do not make HP0 READY. Hand on nonREADY sends33, only parent visual4, no inner transition. HP arithmetic never sets READY. Inner FSM precedes poison/recovery common. State15 default outcome returns idle1; bomb HP0 is not automatically collectible.')
 Path('Document/Validation/NdsBombReadyBoundary_2026-11-26.json').write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8')
 print('PASS',len(cases),'bounded original readiness/common cases')
if __name__=='__main__':main()
