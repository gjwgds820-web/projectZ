"""Bounded original state6/7 and event16 ARM oracle; no ROM bytes are exported."""
import argparse,json,sys,struct,itertools,random
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_support_lure import SupportArm,CTRL,STACK
from native_enclosure_oracle import signed,MASK,STOP
from verify_nds_gun_states import branch,NAMES
PARENT,VIS,STAT=0x030a0000,0x030b0000,0x030c0000
SHA='2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'
class TouchArm(SupportArm):
 def __init__(self,rom):
  super().__init__(rom);self.pointer=(0,0,2);self.event=-1;self.in_range=False;self.outcome=17;self.queries=[];self.steps=0;self.modes=[]
  self.write(CTRL+0x30,PARENT);self.write(CTRL+0x40,VIS);self.write(CTRL+0x34,STAT);self.write(CTRL+0x54,8)
 def call(self,a):
  if a in (0x02002b8c,0x02002a14,0x0210f704,0x0210f718,0x0210f6d8,0x02111efc,0x0210f968):self.r[15]=a
  elif a==0x021214a4:
   for ptr,value in zip(self.r[:3],self.pointer):self.write(ptr,value&MASK)
  elif a==0x0202a2d8:self.r[0]=self.bits(signed(self.r[0]))
  elif a==0x0202968c:self.r[0]=self.bits(self.f(self.r[0])+self.f(self.r[1]))
  elif a==0x0202a554:self.r[0]=self.bits(self.f(self.r[0])-self.f(self.r[1]))
  elif a==0x0202a264:self.r[0]=int(self.f(self.r[0]))&MASK
  elif a==0x02043594:self.queries.append(self.r[1]);self.r[0]=int(self.r[1]==self.event)
  elif a==0x021121a0:self.r[0]=int(self.in_range)
  elif a==0x021121f0:self.r[0]=self.outcome
  elif a==0x02110e54:self.modes.append(self.r[1])
  elif a in (0x0210f5e8,0x0210f200):pass # animation/visual notification only
  else:super().call(a)
 @staticmethod
 def f(x):return struct.unpack('<f',struct.pack('<I',x))[0]
 @staticmethod
 def bits(x):return struct.unpack('<I',struct.pack('<f',x))[0]
 def invoke(self,a,stop=STOP):
  self.steps+=self.execute(a,stop);return signed(self.r[0])
 def shake(self):
  if self.read(PARENT+0x130)>0:
   self.r[4]=VIS;self.r[5]=PARENT;self.invoke(0x210f558,0x210f5b0)
  return dict(amplitude=self.read(PARENT+0x130),counter=self.read(PARENT+0x134),height=signed(self.read(VIS+0x2c)))

def main():
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('--output',default='Document/Validation/NdsTouchReaction_2026-11-26.json');a=p.parse_args()
 rom=NdsRom(a.rom);assert rom.sha256==SHA
 m=TouchArm(rom);m.invoke(0x2114044);shake=[]
 for tick in range(8):
  row=dict(tick=tick,amplitude=m.read(PARENT+0x130),counter=m.read(PARENT+0x134),height=signed(m.read(VIS+0x2c)))
  m.event=46;row['transition']=m.invoke(0x2113f44);assert 46 not in m.queries
  shake.append(row)
  if tick<7:m.shake()
 assert [r['amplitude'] for r in shake]==[4,4,4,4,2,2,1,0]
 assert shake[-1]['transition']==8 and all(r['transition']==-1 for r in shake[:-1])
 instructions=m.steps
 transitions=[]
 for state,event,active,inside,goal in itertools.product((6,7),(-1,16,17,19,35,46,53,55,58),(False,True),(False,True),(False,True)):
  m=TouchArm(rom);m.event=event;m.in_range=inside;m.write(PARENT+0x130,4 if active else 0)
  m.write(CTRL+0x48,0 if goal else 100*4096);m.write(CTRL+0x4c,0)
  result=m.invoke(0x2113f44 if state==6 else 0x2114080)
  expected=8 if state==6 and not active else 6 if state==7 and event==35 else 15 if event==53 and inside else 17 if event in (55,58) and inside else 1 if state==7 and goal else -1
  assert result==expected,(state,event,active,inside,goal,result,expected)
  assert 46 not in m.queries
  transitions.append(dict(state=state,event=event,active=active,inRange=inside,atGoal=goal,nextState=result,marked=m.read(PARENT+0x118),savedState=m.read(CTRL+0x54)))
  instructions+=m.steps
 # A repeated mark in state9 returns before brace RNG/counter handling.
 # State8 accepts35 only while parent+118 is0; marked8 is not this fixture.
 m=TouchArm(rom);m.event=35;m.write(CTRL+0x1b0,36);m.write(PARENT+0x4fc,1);m.write(PARENT+0x118,1)
 assert m.invoke(0x21149d8)==6 and m.read(PARENT+0x118)==1 and m.read(CTRL+0x54)==8
 m.invoke(0x2114044);brace=[]
 for tick in range(1,8):
  m.shake();m.event=19;result=m.invoke(0x2113f44)
  assert m.read(CTRL+0x1b0)==36 and m.read(PARENT+0x4fc)==1 and m.random_count==0
  brace.append(dict(tick=tick,counter=36,bracing=True,randomDraws=m.random_count,nextState=result))
 m.invoke(0x2114874)
 assert m.read(CTRL+0x1b0)==0 and m.read(PARENT+0x4fc)==0 and m.random_count==0
 reset_brace=dict(counter=m.read(CTRL+0x1b0),bracing=bool(m.read(PARENT+0x4fc)),randomDraws=m.random_count)
 instructions+=m.steps
 # The rope controller invokes this HP subtraction directly, outside actor FSM.
 m=TouchArm(rom);m.r[5]=PARENT;m.r[1]=3*4096;m.write(PARENT+0x4e8,1000);m.write(PARENT+0x4ec,1000)
 m.invoke(0x2118654,0x2118660)
 assert m.read(PARENT+0x4e8)==997 and m.random_count==0
 instructions+=m.steps
 vectors=[];rng=random.Random(71026)
 points=[(x*4096+f,y*4096) for x,y in ((0,0),(1,0),(-1,0),(39,0),(40,0),(79,0),(80,0),(255,0),(256,0),(16,16),(-30,12),(128,-30)) for f in (-1,0,1)]
 points += [(rng.randrange(-300*4096,300*4096),rng.randrange(-300*4096,300*4096)) for _ in range(150)]
 for strength,drowsy,(x,y),px,py in itertools.product((0,1,2),(False,True),points,(0,19),(0,)):
  m=TouchArm(rom);m.pointer=(px,py,strength);m.write(PARENT+0x10c,int(drowsy));m.write(VIS+0x24,x&MASK);m.write(VIS+0x28,y&MASK)
  m.write(CTRL+0x48,x&MASK);m.write(CTRL+0x4c,y&MASK)
  result=m.invoke(0x2111ad4)
  vectors.append(dict(input=[x,y,px,py,strength,int(drowsy)],state=result,destination=[signed(m.read(CTRL+0x48)),signed(m.read(CTRL+0x4c))]))
  instructions+=m.steps
 movement=[]
 for x,y,speed,resisting in itertools.product((-4096,-1001,0,1001,4096),(-4096,0,4096),(2048,4096,8192),(False,True)):
  m=TouchArm(rom);m.r[4]=CTRL;m.r[5]=1;m.write(CTRL+0x60,x&MASK);m.write(CTRL+0x64,y&MASK);m.write(CTRL+0x44,speed);m.write(CTRL+0x58,int(resisting))
  m.invoke(0x211149c,0x21115d0)
  movement.append(dict(input=[x,y,speed,int(resisting)],delta=[signed(m.read(STACK+0x48)),signed(m.read(STACK+0x4c))]));instructions+=m.steps
 goals=[]
 for x,y,tx,ty in itertools.product((-4097,-1,0,4095),(0,1,4095),(-5*4096,-4*4096,0,3*4096,4*4096,5*4096),(0,3*4096,4*4096)):
  m=TouchArm(rom);m.write(VIS+0x24,x&MASK);m.write(VIS+0x28,y&MASK);m.write(CTRL+0x48,tx&MASK);m.write(CTRL+0x4c,ty&MASK)
  goals.append(dict(input=[x,y,tx,ty],reached=bool(m.invoke(0x2111efc))));instructions+=m.steps
 update=[]
 for fatigue in (0,1,99):
  m=TouchArm(rom);m.write(STAT+12,fatigue);m.invoke(0x21141f4)
  assert m.modes==[1] and m.read(STAT+12)==max(0,fatigue-1)
  update.append(dict(fatigue=fatigue,after=m.read(STAT+12),movementMode=m.modes[0]));instructions+=m.steps
 queries=[]
 for state in range(20):
  start=rom.u32(0x212cf48+state*32);end=rom.u32(0x212cf48+state*32+8);events=[]
  for pc in range(start,end,4):
   w=rom.u32(pc)
   if w&0xf000000==0xb000000 and branch(pc,w)==0x2043594:
    immediate=[rom.u32(p)&255 for p in range(max(start,pc-16),pc,4) if rom.u32(p)&0x0fffff00==0x03a01000]
    assert immediate;events.append(immediate[-1])
  queries.append(dict(state=state,events=events))
 out=dict(passed=True,romSha256=rom.sha256,armInstructions=instructions,shake=shake,preservedBraceDuringShake=brace,braceAfterState8Entry=reset_brace,directControllerHpAfter=997,transitions=transitions,vectors=vectors,movement=movement,goals=goals,update=update,stateEventQueries=queries,
  scope='Original state6 entry/common shake/transition, state7 transition/update, disturbance helper and movement mode1 integer branch. Actual SDK distance/normalize/add/sub instructions execute; DIV/SQRT MMIO and exact float primitive calls are modeled. Event/range predicates and field outcome callback are controlled fixtures; visual notification and map navigation excluded. Event table scan is static. Not full game hardware or Unity integration.')
 Path(a.output).write_text(json.dumps(out,separators=(',',':'))+'\n',encoding='utf-8')
 print('PASS',len(vectors),'disturbance vectors;',len(transitions),'state6/7 transitions;',len(movement),'mode1 steps;',len(goals),'goal cases;',instructions,'original instructions')
if __name__=='__main__':main()
