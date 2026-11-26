"""Bounded original hunting tick dispatcher; controller callbacks are traced boundaries."""
import sys,json,datetime
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
import verify_nds_support_lure as support
from verify_nds_support_lure import SupportArm
G=0x212e1a4; INPUT=0x03100000; LIST=0x03110000
MAP={1:(0x74,0x2117364,0x212d260,0x21174b4),2:(0x5c,0x212565c,0x212dd08,0x2125824),3:(0x70,0x2126014,0x212dda0,0x2126244),4:(0x28,0x2116900,0x212d1d0,0x2116a5c),5:(0x1c,0x212af2c,0x212e100,0x212b030),6:(0xc0,0x212758c,0x212de38,0x2127658),7:(0x24,0x21245a4,0x212dcd0,0x212485c),8:(0xcc,0x2127b94,0x212dea0,0x2127e40),9:(0xfc,0x2128b14,0x212ded8,0x2128cb8)}
class ScheduleArm(SupportArm):
 def __init__(self,rom,order,selected,blocked=False,enabled=True):
  super().__init__(rom);self.trace=[];self.order=order
  self.write(G+0x38,INPUT);self.write(INPUT,0x212d448);self.write(INPUT+0x34,selected)
  self.write(G+0x118,int(enabled));self.write(G+0xd0,int(blocked));self.write(G+0x94,0)
  self.write(G,len(order));self.write(G+0x2c,LIST)
  for i,t in enumerate(order):self.write(LIST+i*12+4,t)
  for t,(off,ctor,vt,update) in MAP.items():
   obj=0x03120000+t*0x100;self.write(G+off,obj);self.write(obj,vt)
   assert rom.u32(vt+12)==update
  for off,vt in ((0xe0,0x212d350),(0xa8,0x212d2f8)):
   obj=0x03140000+off*0x100;self.write(G+off,obj);self.write(obj,vt)
  self.write(G+0x54,0x03130000);self.write(0x03130000,0x212d208);assert rom.u32(0x212d208+12)==0x2116f68
  # Execute original selector. Its IDs are NOT loadout-family IDs.
  self.r[1]=selected;old=support.CTRL;support.CTRL=INPUT
  try:self.selectorSteps=self.execute(0x2119b58)
  finally:support.CTRL=old
  self.selectedPointer=self.read(INPUT+0x30)
  self.selectedUpdate=self.read(self.read(self.selectedPointer)+12)
  self.trace=[]
 def call(self,a):
  if a==0x21198d4:self.trace.append('input_manager');self.r[15]=a
  elif a==0x2064fc8:self.trace.append('actor32_manager')
  elif a==0x2118418:self.trace.append('rope_grip_controller')
  elif a==0x211811c:self.trace.append('pointer_controller')
  elif a==0x2065c98:self.r[0]=0x03160000
  elif a in [v[3] for v in MAP.values()]:self.trace.append('tool'+str(next(k for k,v in MAP.items() if v[3]==a)))
  elif a==0x2116f68:self.trace.append('hand_controller')
  elif a in (0x207e5f4,0x20435a8,0x205fde8):pass
  else:raise AssertionError('Unmodeled '+hex(a))
def main():
 r=NdsRom(r'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds');cases=[]
 for order in ([1,2,3,4,5,6,7,8,9],[9,6,1,3,7,2,4,8,5]):
  for selected in (1,3,4,5,6,7,8,9,10,11,12):
   for blocked in (False,True):
    for enabled in (False,True):
     m=ScheduleArm(r,order,selected,blocked,enabled);steps=m.execute(0x2120c38,0x2120e44)
     expected=['input_manager']+(['rope_grip_controller'] if selected==4 else ['pointer_controller'] if selected==7 else [])
     if enabled:expected+=['actor32_manager']+['tool'+str(t) for t in order if not blocked or t==4]+([] if blocked else ['hand_controller'])
     assert m.trace==expected,(order,selected,blocked,enabled,m.trace,expected)
     cases.append(dict(loadout=order,selected=selected,blocked=blocked,enabled=enabled,selectedPointer=hex(m.selectedPointer),selectedUpdate=hex(m.selectedUpdate),trace=m.trace,armInstructions=steps+m.selectorSteps))
 d=dict(status='PASS',romSha256=r.sha256,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),mapping={str(k):dict(family={1:'RopeDraw',2:'Gun',3:'Wire',4:'Food',5:'Decoy',6:'Light',7:'Bomb',8:'Mine',9:'Trap'}[k],offset=hex(v[0]),constructor=hex(v[1]),vtable=hex(v[2]),update=hex(v[3])) for k,v in MAP.items()},cases=cases,armInstructions=sum(c['armInstructions'] for c in cases),correction='Supersedes the old24-case trace: selectorIDs differ from loadoutfamilyIDs. Actual selector2119B58 now supplies the pointer; no fabricated selector-to-family mapping. Grip+E0 is preactor; draw+74 is postactor; Hand+54 is postactor.',scope='Actual 2120C38..2120E44 scheduler branches/loadout array, actual selected-tool dispatcher21198D4 and original vtable pointers. Manager32 and individual controller callbacks are traced boundaries, not executed here. UI FSM and graphics callbacks are controlled no-ops; actual selector2119B58 executes and initializes selected-tool pointer from original pointer table; selector character lookup is a controlled no-op. Does not prove whole-game input ownership or individual controller internals.')
 Path('Document/Validation/Nds_Tool_Actor_Schedule_2026-11-26.json').write_text(json.dumps(d,indent=2)+'\n');print('PASS',len(cases),'cases',d['armInstructions'],'ARM instructions')
if __name__=='__main__':main()
