"""Bounded original rope release/break emission and actor state10 recovery audit.
Input level/event lookup, target lookup and presentation are controlled; native
release/break branches, actor8/10 branches and SDK Q12 inertia execute original ARM.
"""
import sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_actor_event_matrix import MatrixArm,CTRL,PARENT,VIS,STAT,SHA,NdsRom
from verify_nds_support_lure import SupportArm
from native_enclosure_oracle import signed
class RopeArm(SupportArm):
 def __init__(self,rom,held=False,event=-1):
  super().__init__(rom);self.event=event;self.sent=[];self.mathcalls=0
  for p in(0x212e240,0x212e274,0x212e244):self.write(p,0)
  self.write(0x210dcb4,int(held));self.write(CTRL+0x4c,3)
  self.write(CTRL+0x30,75);self.write(CTRL+0x34,144);self.write(CTRL+0x38,360);self.write(CTRL+0x40,1200)
  self.write(PARENT+0x118,1)
 def call(self,a):
  if a==0x2043594:self.r[0]=int(self.r[1]==self.event)
  elif a==0x2065910:self.sent.append(dict(event=self.r[2],target=self.r[1],pc=hex(self.r[14]-4)))
  elif a==0x21184c8:self.mathcalls+=1;self.r[0]=0xffffffff # explicit math boundary fixture, separately audited
  elif a==0x203dec4:pass # sound-only presentation boundary
  else:super().call(a)
class DamageArm(RopeArm):
 def call(self,a):
  if a in(0x21184c8,0x210f968,0x210f818,0x210f834,0x212148c):self.r[15]=a
  elif a==0x2065c98:self.r[0]=PARENT
  elif a==0x2065994:self.r[0]=0
  elif a==0x2065938:self.sent.append(dict(event=self.r[1],kind='broadcast'))
  elif a==0x2043530:self.sent.append(dict(event=self.r[1],kind='direct'))
  elif a==0x210f72c:
   for off in(0,4,8):self.write(self.r[0]+off,0)
  else:super().call(a)
class ActorArm(MatrixArm):
 def __init__(self,rom,event,hp,prior=8,dx=0,dy=0,blocked=False):
  super().__init__(rom,8,event);self.write(PARENT+0x118,1);self.write(PARENT+0x4e8,hp);self.write(CTRL+0x54,prior)
  self.write(CTRL+0x6c,-dx);self.write(CTRL+0x70,-dy);self.blocked=blocked
  self.write(rom.u32(0x2114e34),0x030d0000);self.write(0x030d0004,0x030d1000)
 def call(self,a):
  if a in(0x210f5bc,):self.r[15]=a
  elif a==0x203dec4:pass
  else:super().call(a)
 def snap(self):return dict(timer=self.read(PARENT+0x11c),x=signed(self.read(VIS+0x24)),y=signed(self.read(VIS+0x28)),vx=signed(self.read(CTRL+0x78)),vy=signed(self.read(CTRL+0x7c)),mark=self.read(PARENT+0x118),hp=self.read(PARENT+0x4e8))
def main():
 r=NdsRom(sys.argv[1]);assert r.sha256==SHA;release=[];actor=[];inertia=[]
 for state,address in((3,0x2119128),(4,0x2119310),(5,0x211949c)):
  for held,event in((False,-1),(True,18),(True,-1)):
   m=RopeArm(r,held,event);result=m.invoke(address);isrelease=not held or event==18
   assert (m.mathcalls==0)==isrelease
   if isrelease:assert result==1 and [e['event'] for e in m.sent]==[18]
   assert [m.read(CTRL+n) for n in(0x30,0x34,0x38,0x40)]==[75,144,360,1200] and m.read(PARENT+0x118)==1
   release.append(dict(ropeState=state,held=held,inputEvent=event,result=result,emitted=m.sent,mathCalls=m.mathcalls,remaining=75,capacity=144,damageCarry=1200,mark=1))
 m=RopeArm(r);m.write(CTRL+0x30,0);result=m.invoke(0x2119604)
 assert result==1 and [e['event'] for e in m.sent]==[20]
 broken=dict(state6Result=result,emitted=m.sent,scope='state6 transition emits20; selection of6 on depleted/overextended rope is separately audited in verify_nds_rope.py')
 for event in(18,20):
  for hp in(0,100):
   for prior in(1,8,11):
    m=ActorArm(r,event,hp,prior);result=m.invoke(0x2114220);saved=m.read(CTRL+0x54)
    assert result==10 and saved==((8 if hp>0 else 11) if event==18 else prior)
    assert m.read(PARENT+0x118)==(event==18)
    actor.append(dict(event=event,hp=hp,priorSaved=prior,nextState=10,savedState=saved,mark=m.read(PARENT+0x118)))
 brace=[]
 for event in(18,20):
  for counter in(0,1,5):
   m=ActorArm(r,event,100);m.write(CTRL+0x1b0,counter);m.write(PARENT+0x4fc,int(counter>0));m.write(CTRL+0x58,1)
   assert m.invoke(0x2114220)==10
   m.invoke(0x21148c8);m.invoke(0x2114cb8)
   assert m.read(CTRL+0x1b0)==max(0,counter-1) and m.read(PARENT+0x4fc)==int(counter>1) and m.read(CTRL+0x58)==0
   brace.append(dict(event=event,beforeCounter=counter,afterCounter=m.read(CTRL+0x1b0),afterFlag=m.read(PARENT+0x4fc),movementHalf=m.read(CTRL+0x58)))
 # Actual state10 rejects retouch/pull/release/break/gun while timer is positive.
 ignored=[]
 for event in(17,18,19,20,35,37,46):
  m=ActorArm(r,event,100);m.write(PARENT+0x11c,5);result=m.invoke(0x2114bb8)
  assert result==-1 and event not in m.queried and m.read(PARENT+0x118)==1
  ignored.append(dict(event=event,nextState=result,mark=1,queries=m.queried))
 for dx,dy in((0,0),(1,-1),(-1,1),(3,-7),(4095,4097),(4096,0),(3*4096,0),(10*4096-1,0),(10*4096,0),(10*4096+1,0),(11*4096,0),(-11*4096,0),(-4096,4096),(6*4096,8*4096),(6*4096+1,8*4096),(8*4096,6*4096+1),(-6*4096-1,-8*4096),(31*4096,-17*4096),(100*4096,100*4096)):
  for blocked in(False,True):
   m=ActorArm(r,18,100,8,dx,dy,blocked);assert m.invoke(0x2114220)==10
   m.invoke(0x2114cb8);trace=[m.snap()]
   assert m.read(PARENT+0x11c)==15
   for tick in range(1,17):
    if tick>1:
     m.event=-1;state=m.invoke(0x2114bb8)
     if tick==16:assert state==8;break
     assert state==-1
    # Newstate10 update in its entry frame; parent decrements afterwards.
    m.invoke(0x2114d74)
    m.r[5]=PARENT;m.execute(0x210f54c,0x210f558)
    trace.append(m.snap())
   assert trace[-1]['timer']==0 and len(trace)==16
   assert all(t['hp']==100 and t['mark']==1 for t in trace)
   inertia.append(dict(initialDeltaX=dx,initialDeltaY=dy,mapBlocked=blocked,trace=trace,nextStateOnFrame16=8))
 # Waiting1 entry resets the rope durability on every actual return to1.
 waiting=[]
 assert r.u32(0x212d380)==0x2118c8c and r.u32(0x212d388)==0x2119038
 for initial in(0,75,359):
  m=RopeArm(r);m.write(CTRL+0x30,initial);m.write(CTRL+0x48,0)
  maximum=(r.read(r.u32(0x2119070),1)[0])*60
  m.execute(0x2119038,0x2119054)
  assert r.u32(0x2119054)==0xe1610183 # SMULBB r1,r3,r1, explicit signed16 instruction model
  a,b=m.r[3]&65535,m.r[1]&65535
  if a&32768:a-=65536
  if b&32768:b-=65536
  m.r[1]=(a*b)&0xffffffff
  m.execute(0x2119058)
  values=[m.read(CTRL+off) for off in(0x30,0x34,0x38)]
  assert values==[maximum]*3 and m.read(CTRL+0x40)==1200
  waiting.append(dict(beforeRemaining=initial,afterRemaining=values[0],afterCapacity=values[1],afterMaximum=values[2],damageCarryAfterEntry=1200))
 arming=[]
 for held,event in((False,-1),(True,18),(True,-1)):
  m=RopeArm(r,held,event);m.invoke(0x21190f8);m.invoke(0x2119120);result=m.invoke(0x2119084)
  assert result==(3 if held and event!=18 else 1) and not m.sent and m.mathcalls==0
  arming.append(dict(held=held,event=event,nextState=result,emitted=m.sent,mathCalls=m.mathcalls))
 damage=[];retouch=[]
 for actorstate in(8,10,11):
  for distance in(50,100,161):
   m=DamageArm(r,True);m.write(0x212e240,1);m.write(0x212e314,distance*4096);m.write(0x212e318,0);m.write(0x212e31c,0)
   m.write(CTRL+0x44,STAT);m.write(CTRL+0x30,200);m.write(CTRL+0x34,360);m.write(CTRL+0x3c,4096);m.write(CTRL+0x40,0)
   m.write(PARENT+0x34,VIS-36);m.write(PARENT+0x4e8,100);m.write(PARENT+0x4ec,100);m.write(PARENT+0x11c,10);m.write(PARENT+0x744,actorstate)
   m.r[1]=5;result=m.invoke(0x21184c8)
   assert m.read(PARENT+0x4e8)==(99 if distance==50 else 98)
   assert m.read(CTRL+0x30)==(199 if distance<=160 else 0)
   damage.append(dict(actorState=actorstate,distance=distance,ropeNextState=result,hp=m.read(PARENT+0x4e8),durability=m.read(CTRL+0x30),emitted=m.sent))
  m=DamageArm(r,True,105);m.write(PARENT+0x744,actorstate);m.write(PARENT+0x11c,10)
  # Stage0 fixture takes the no-rate branch; damage-rate initialization is a
  # separate existing oracle. The retouch acceptance gate itself only tests mark.
  m.write(r.u32(0x2119024)+12,0)
  result=m.invoke(0x2118c8c)
  assert result==2 and any(e.get('kind')=='direct' and e['event']==35 for e in m.sent)
  assert m.read(CTRL+0x40)==0
  retouch.append(dict(actorState=actorstate,ropeNextState=result,emitted=m.sent,marker=m.read(PARENT+0x118),remaining=m.read(CTRL+0x30),damageCarry=m.read(CTRL+0x40)))
 out=dict(passed=True,romSha256=r.sha256,releaseCases=release,breakCase=broken,actorReleaseCases=actor,state10IgnoredInputs=ignored,inertiaCases=inertia,damageDuringActorStates=damage,retouchDuringActorStates=retouch,waitingEntryCases=waiting,braceReleaseCases=brace,armingState2Cases=arming,
  scope=__doc__,limits='Rope held-path arithmetic is a recorded stub in release-emission cases; release exits before it. State6 break emission is real, but preceding durability selection belongs to separate original arithmetic audit. State10 integration explicitly sequences original transition/update then original parent decrement following independently verified parent wrapper order. General 3D navigation and full actor scheduling are not emulated.')
 Path('Document/Validation/NdsRopeReleaseRecovery_2026-11-26.json').write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8')
 print('PASS',len(release),'release emission,',len(actor),'actor18/20,',len(ignored),'ignoredinput,',len(inertia),'Q12 inertia traces')
if __name__=='__main__':main()
