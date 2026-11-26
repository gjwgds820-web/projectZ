"""Original actor food/light/decoy ownership branches; controlled RNG/world inputs.
No runtime or scene changes. Full original selected transitions and exact movement
prefix execute; renderer, map traversal and the outer game scheduler are excluded.
"""
import sys,json,itertools
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_actor_event_matrix import MatrixArm,CTRL,PARENT,VIS,STAT,SHA,NdsRom
from native_enclosure_oracle import signed
SPEC=0x030e0000
FOOD_CTRL,FOODS,LIGHT,DECOY=0x03110000,0x03111000,0x03120000,0x03130000
class OwnershipArm(MatrixArm):
 def __init__(self,rom,light=0,decoy=0,food=False):
  super().__init__(rom,1,-1)
  self.scaled=[];self.raw_calls=[];self.draws=[]
  self.write(CTRL+16,0);self.write(CTRL+0xa0,1);self.write(CTRL+0xa4,0)
  self.write(CTRL+0x1a0,decoy);self.write(CTRL+0x1a4,light)
  self.write(CTRL+0x1a8,50);self.write(CTRL+0x1ac,60)
  self.write(CTRL+0x48,7*4096);self.write(CTRL+0x4c,9*4096)
  self.write(SPEC+12,1);self.write(SPEC+0x1c,255);self.write(STAT+8,0)
  for off in (0x70,0x74,0x78,0x7c):self.write(SPEC+off,0x03030303)
  self.write(rom.u32(0x21130d0),FOOD_CTRL);self.write(FOOD_CTRL+0x30,FOODS);self.write(FOOD_CTRL+0x34,int(food))
  self.write(FOODS+0x24,32*4096);self.write(FOODS+0x28,0)
  self.write(FOODS+0xd4,16);self.write(FOODS+0xd8,int(food));self.write(FOODS+0xe4,128*128)
  self.write(rom.u32(0x21130e4),LIGHT);self.write(LIGHT+0x108,4860);self.write(LIGHT+0x10c,0)
  self.write(rom.u32(0x2111a90),DECOY);self.write(DECOY+8,2);self.write(DECOY+0x1f4,0)
  self.write(DECOY+0x54,71*4096);self.write(DECOY+0x58,81*4096)
 def call(self,a):
  if a in (0x21123b0,0x211252c,0x2112618,0x2111efc,0x2112008):self.r[15]=a
  elif a==0x210eb84:
   value=self.scaled.pop(0) if self.scaled else 1
   self.draws.append(dict(kind='scaled',limit=self.r[1],value=value));self.r[0]=value
  elif a==0x2042668:
   self.draws.append(dict(kind='raw',stream=self.r[0],value=1));self.r[0]=1
  else:super().call(a)
 def snap(self):
  return dict(foodInterest=self.read(CTRL+0xa0),foodPointer=self.read(CTRL+0xa4),
   light=self.read(CTRL+0x1a4),decoy=self.read(CTRL+0x1a0),
   targetX=signed(self.read(CTRL+0x48)),targetY=signed(self.read(CTRL+0x4c)),
   anchorX=signed(self.read(CTRL+0x1a8)),anchorY=signed(self.read(CTRL+0x1ac)))
 def move_prefix(self,mode=0):
  self.r[1]=mode
  self.execute(0x2110e54,0x2110ef8)
  return self.snap()
def main():
 rom=NdsRom(sys.argv[1]);assert rom.sha256==SHA;cases=[]
 for light,decoy in itertools.product((0,1),repeat=2):
  m=OwnershipArm(rom,light,decoy,True);state=m.invoke(0x211274c);selected=m.snap()
  assert state==3 and selected['foodPointer']==FOODS and selected['targetX']==16*4096
  assert (selected['light'],selected['decoy'])==(light,decoy)
  moved=m.move_prefix(1)
  assert moved['targetX']==(71 if decoy else 16)*4096
  assert moved['targetY']==(81 if decoy else 0)*4096
  assert moved['foodPointer']==FOODS and moved['light']==light
  cases.append(dict(kind='food_selected_before_light_idle_then_decoy_movement_override',flags=[light,decoy],nextState=state,selected=selected,movement=moved,draws=m.draws))
 for ttl,within in itertools.product((0,4860),(False,True)):
  m=OwnershipArm(rom,1,1);m.write(LIGHT+0x108,ttl)
  if not within:m.write(CTRL+0x1a8,500)
  m.scaled=[0,1,100,100];state=m.invoke(0x211274c);snap=m.snap()
  valid=bool(ttl and within)
  assert state==2 and snap['light']==int(valid) and snap['decoy']==1
  assert (snap['targetX'],snap['targetY'])==((50*4096,60*4096) if valid else(7*4096,9*4096))
  assert len(m.draws)==(4 if valid else 2)
  cases.append(dict(kind='idle_light_ttl_and_range',ttl=ttl,withinRange=within,nextState=state,state=snap,draws=m.draws))
 for food,active,at_food,light,decoy in itertools.product((False,True),(False,True),(False,True),(0,1),(0,1)):
  m=OwnershipArm(rom,light,decoy,food);m.write(CTRL+0xa4,FOODS if food else 0);m.write(FOODS+0xd8,int(active))
  m.write(CTRL+0x48,0);m.write(CTRL+0x4c,0)
  m.write(CTRL+0xa8,0 if at_food else 64*4096);m.write(CTRL+0xac,0)
  result=m.invoke(0x2113158)
  expected=5 if food and active and at_food else 19 if not food and light else 1
  assert result==expected,(food,active,at_food,light,decoy,result)
  assert m.read(CTRL+0x1a4)==light and m.read(CTRL+0x1a0)==decoy
  cases.append(dict(kind='walk_arrival_ownership',food=food,foodActive=active,atFood=at_food,light=light,decoy=decoy,nextState=result,state=m.snap()))
 for light,decoy in itertools.product((0,1),repeat=2):
  m=OwnershipArm(rom,light,decoy,True);m.write(CTRL+0xa4,FOODS)
  m.invoke(0x2113f2c)
  assert m.read(CTRL+0xa4)==0 and m.read(CTRL+0x1a4)==light and m.read(CTRL+0x1a0)==decoy
  cases.append(dict(kind='eat_exit_only_clears_food_pointer',state=m.snap()))
 for active,mode in itertools.product((0,1,2,3),(0,1,2,3)):
  m=OwnershipArm(rom,1,1,True);m.write(CTRL+0xa4,FOODS);m.write(DECOY+8,active)
  snap=m.move_prefix(mode)
  if mode==2:expected=(1,7*4096,9*4096)
  elif active==2:expected=(1,71*4096,81*4096)
  else:expected=(0,0,0)
  assert(snap['decoy'],snap['targetX'],snap['targetY'])==expected
  assert snap['light']==1 and snap['foodPointer']==FOODS
  cases.append(dict(kind='decoy_movement_prefix',sourceState=active,mode=mode,state=snap))
 for light,decoy,family in itertools.product((0,1),(0,1),range(1,13)):
  m=OwnershipArm(rom,light,decoy,True);m.write(CTRL+0xa4,FOODS);m.r[1]=family
  result=m.invoke(0x2112618)
  assert result==(1 if light else 3)
  cases.append(dict(kind='persistent_light_vulnerability_with_food',light=light,decoy=decoy,family=family,resistance=result))
 # Actual attachment predicates and the original caller persist both flags. Controlled
 # successful scaled draws test coexistence; their distribution is not audited here.
 for order in ((54,56),(56,54)):
  m=OwnershipArm(rom,0,0);m.write(SPEC+0x74,0x01010101);m.write(SPEC+0x78,0x01010101)
  trace=[]
  for event in order:
   m.event=event;m.write(CTRL+0x20,0);m.write(CTRL+0x24,0);m.scaled=[0,100,100]
   result=m.invoke(0x211274c);assert result==2;trace.append(dict(event=event,state=m.snap()))
  assert m.read(CTRL+0x1a0)==1 and m.read(CTRL+0x1a4)==1
  cases.append(dict(kind='both_flags_attach_independently',order=order,trace=trace))
 out=dict(passed=True,romSha256=rom.sha256,cases=cases,scope=__doc__,
  limits=['Controlled scaled RNG values, not a distribution audit.','Movement executes only original10E54..10EF8 prefix, not terrain/physics tail.','Actor/render/global scheduler is excluded.','No Unity runtime result is claimed.'])
 path=Path('Document/Validation/NdsLureOwnership_2026-11-26.json');path.write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8')
 print('PASS',len(cases),'original ownership/priority cases;',path)
if __name__=='__main__':main()
