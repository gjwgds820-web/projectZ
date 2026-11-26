"""Exhaustive static transition-event query inventory plus bounded controlled branches.
This is not full original game execution. Query existence differs from accepting
an effect; range/outcome predicates and presentation/RNG calls are controlled.
"""
import sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_bomb_reaction import *
from verify_nds_gun_states import TRANSITIONS,NAMES,branch
EVENTS=[16,17,19,20,33,35,37,46,53,54,55,56,58]
class StopCall(Exception):pass
class MatrixArm(ReactionArm):
 def __init__(self,rom,state,event,variant='active',in_range=True):
  super().__init__(rom,(0,0),1);self.event=event;self.state=state;self.variant=variant;self.in_range=in_range;self.dispatch=[]
  self.write(PARENT+0x4e8,0 if state==11 else 1000);self.write(PARENT+0x4ec,1000);self.write(PARENT+0x51c,1000)
  self.write(PARENT+0x11c,1);self.write(PARENT+0x130,1)
  self.write(CTRL+0x54,8);self.write(CTRL+0x20,1<<16);self.write(CTRL+0x1d8,1000000)
  self.write(CTRL+0x38,0x030e0000);self.write(CTRL+0x10,100);self.write(STAT+8,1)
  self.write(CTRL+0xa4,0x030e1000);self.write(0x030e1000+0xd8,1);self.write(0x030e1000+0xd4,1000)
  self.write(0x030e0000+0x1c,255)
  if variant=='timer0':self.write(PARENT+0x11c,0);self.write(PARENT+0x130,0)
  if variant=='hp0':self.write(PARENT+0x4e8,0)
  if variant=='marked':self.write(PARENT+0x118,1)
  if variant=='counter1':self.write(CTRL+0x10,1)
  if variant=='trap_held':self.write(CTRL+12,1<<16)
  if variant=='food_empty':self.write(0x030e1000+0xd4,0)
  if variant=='food_inactive':self.write(0x030e1000+0xd8,0)
 def call(self,a):
  if a==0x2043594:self.queried.append(self.r[1]);self.r[0]=int(self.event==self.r[1])
  elif a==0x210f5d4:self.r[0]=int(self.read(PARENT+0x11c)>0)
  elif a==0x210f718:self.r[0]=int(self.read(PARENT+0x130)>0)
  elif a==0x210f6d8:self.write(self.r[0]+0x118,self.r[1]);self.dispatch.append(dict(kind='mark_set',value=self.r[1],pc=hex(self.r[14]-4)))
  elif a in(0x210f5e8,0x210f888,0x210f200,0x2119cc8):self.dispatch.append(dict(kind='presentation',callee=hex(a),pc=hex(self.r[14]-4)))
  elif a==0x202d7f8:self.r[0]=int(self.variant in('food_empty','food_inactive'))
  elif a==0x2111cbc:self.dispatch.append(dict(kind='gun_helper',pc=hex(self.r[14]-4)));self.r[15]=a
  elif a==0x21121a0:self.dispatch.append(dict(kind='field_range',limit=self.read(self.r[13]),accepted=self.in_range,pc=hex(self.r[14]-4)));self.r[0]=int(self.in_range)
  elif a==0x21121f0:self.dispatch.append(dict(kind='field_outcome_controlled_idle',pc=hex(self.r[14]-4)));self.r[0]=1
  elif a in(0x21123b0,0x211252c):self.dispatch.append(dict(kind='support_helper_controlled_true',callee=hex(a),pc=hex(self.r[14]-4)));self.r[0]=1
  elif a==0x2111ad4:self.dispatch.append(dict(kind='touch_helper_delegated',callee=hex(a),pc=hex(self.r[14]-4)));raise StopCall(hex(a))
  elif a==0x2112618:self.r[0]=1
  elif a==0x210eb84:self.r[0]=1
  elif a==0x2042668:self.r[0]=1
  else:super().call(a)
def immediate(w):
 v=w&255;n=((w>>8)&15)*2
 return ((v>>n)|(v<<(32-n)))&0xffffffff if n else v
def main():
 rom=NdsRom(sys.argv[1]);assert rom.sha256==SHA;matrix=[];runs=[]
 for state,start in enumerate(TRANSITIONS):
  end=rom.u32(0x212cf48+state*32+8);queries=[]
  assert rom.u32(0x212cf48+state*32)==start
  for pc in range(start,end,4):
   w=rom.u32(pc)
   if w&0xf000000==0xb000000 and branch(pc,w)==0x2043594:
    moves=[(p,immediate(rom.u32(p))) for p in range(max(start,pc-24),pc,4) if rom.u32(p)&0x0ffff000==0x03a01000]
    assert moves,(state,hex(pc));queries.append(dict(event=moves[-1][1],pc=hex(pc)))
  matrix.append(dict(state=state,name=NAMES[state],transition=hex(start),end=hex(end),staticQueries=queries,
   requestedQueries=[e for e in EVENTS if any(q['event']==e for q in queries)]))
  variants=['active']
  if state in(6,9,10,14):variants+=['timer0']
  if state in(8,14):variants+=['hp0']
  if state==8:variants+=['marked']
  if state in(4,17,19):variants+=['counter1']
  if state==5:variants+=['food_empty','food_inactive']
  if state==16:variants+=['trap_held']
  for variant in variants:
   for event in EVENTS:
    for in_range in ((True,False) if event in(53,55,58) else (True,)):
     m=MatrixArm(rom,state,event,variant,in_range);result=None;stop=None
     try:result=m.invoke(start)
     except (StopCall,AssertionError) as e:stop=str(e)
     # Unknown tail calls are reported, not silently replaced or claimed executed.
     runs.append(dict(state=state,event=event,variant=variant,inRange=in_range,queried=event in m.queried,
      querySequence=m.queried,nextState=result,savedState=m.read(CTRL+0x54),dispatch=m.dispatch,
      mark=m.read(PARENT+0x118),drag=m.read(CTRL+0x84),pull=m.read(CTRL+0x58),stoppedAt=stop))
 # Exact branch assertions for critical previously omitted boundaries.
 def row(s,e,v='active',inside=True):return next(x for x in runs if x['state']==s and x['event']==e and x['variant']==v and x['inRange']==inside)
 for s in(6,10):
  for e in EVENTS:assert not row(s,e,'timer0')['queried'] and row(s,e,'timer0')['nextState']==8
 for e in EVENTS:assert not row(14,e,'timer0')['queried'] and row(14,e,'timer0')['nextState']==17
 for e in EVENTS:assert not row(14,e,'hp0')['queried'] and row(14,e,'hp0')['nextState']==10
 assert row(9,35,'timer0')['nextState']==6
 for e in(46,53,55,58):assert not row(9,e,'timer0')['queried'] and row(9,e,'timer0')['nextState']==8
 for s in(10,11):
  assert row(s,53)['nextState']==15
  for e in(55,58):assert row(s,e)['nextState']==1 and any(d['kind']=='field_outcome_controlled_idle' for d in row(s,e)['dispatch'])
 for v in('food_empty','food_inactive'):
  for e in EVENTS:assert not row(5,e,v)['queried'] and row(5,e,v)['nextState']==1
 for s in range(20):assert 33 not in matrix[s]['requestedQueries']
 for s in(4,17,19):
  for e in(46,53,55,58):assert row(s,e,'counter1')['queried']
 fatigue=[]
 for event in(35,46,53,55,58):
  m=MatrixArm(rom,4,event);m.write(STAT+12,900);m.write(CTRL+0x20,(1<<16)|(1<<8))
  result=m.invoke(TRANSITIONS[4]);expected=900 if event==35 else 700
  assert m.read(STAT+12)==expected
  fatigue.append(dict(state=4,event=event,nextState=result,fatigueBefore=900,fatigueAfter=expected,sleepGunPayload=event==46))
 out=dict(passed=True,romSha256=rom.sha256,events=EVENTS,matrix=matrix,controlledCases=len(runs),runs=runs,naturalRestFatigueCases=fatigue,
  scope=__doc__,limits='staticQueries proves query existence only, not effect success. Controlled branches model range true/false and field outcome return1, support predicate true, presentation and RNG. Gun helper body executes original ARM. Unmodeled tails are retained in stoppedAt, not counted as complete execution. Event16 delegates to original touch helper and stops; its body is not verified here. No production runtime/Editor files changed.')
 Path('Document/Validation/NdsActorEventMatrix_2026-11-26.json').write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8')
 print('PASS static20state inventory;',len(runs),'controlled cases;',sum(x['stoppedAt'] is None for x in runs),'complete handler executions;',sum(x['stoppedAt'] is not None for x in runs),'explicit delegated/unknown tails')
 print('stop kinds:',sorted(set(x['stoppedAt'] for x in runs if x['stoppedAt'])))
 for s in(4,5,6,9,10,11,14,17):
  print(s,[(e,row(s,e)['nextState'],row(s,e)['stoppedAt']) for e in(35,46,53,55,58)])
if __name__=='__main__':main()
