"""Original parent/inner scheduler and same-tick common ordering audit.
No ROM bytes exported. Pure interpreter peripherals and rendering/navigation are fixtures.
"""
import sys,json,datetime,struct,hashlib
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import verify_nds_support_lure as support
from verify_nds_support_lure import SupportArm
from nds_static import NdsRom
from native_enclosure_oracle import MASK,STOP,signed
PARENT=0x030a0000
INNER=PARENT+0x73c
VIS,STAT,SPEC,VTABLE,DUMMY=0x030b0000,0x030c0000,0x030d0000,0x030e0000,0x0ff00010
class CommonArm(SupportArm):
 def __init__(self,rom,state=8,hp=1):
  super().__init__(rom)
  self.frame=0;self.trace=[];self.steps=0;self.log_enabled=False
  self.write(PARENT+4,0x212ce70);self.write(PARENT+8,1);self.write(PARENT+12,6)
  self.write(PARENT+0x18,MASK);self.write(PARENT+0x34,VIS);self.write(PARENT+0x4f0,1)
  self.write(PARENT+0x4e8,hp);self.write(PARENT+0x4ec,1000);self.write(PARENT+0x51c,10000);self.write(PARENT+0x118,1)
  self.write(INNER,VTABLE);self.write(VTABLE+12,0x211097c)
  self.write(INNER+4,0x212cf48);self.write(INNER+8,state);self.write(INNER+12,20);self.write(INNER+0x18,MASK)
  self.write(INNER+0x30,PARENT);self.write(INNER+0x34,STAT);self.write(INNER+0x38,SPEC);self.write(INNER+0x40,VIS)
  self.write(INNER+0x44,4096);self.write(INNER+0x48,100*4096);self.write(INNER+0x54,8);self.write(INNER+0x1d8,1000000)
  self.write(STAT+0x58,1000);self.write(STAT+8,10);self.write(STAT+12,100)
  self.write(SPEC+0x1c,100);self.write(VTABLE+0x100+12,DUMMY)
  for offset in (0x520,0x630):self.write(PARENT+offset,VTABLE+0x100)
  self.write(rom.u32(0x210eec0),0)
  self.log_enabled=True
 def snapshot(self):
  return dict(state=self.read(INNER+8)&255,parentState=self.read(PARENT+8)&255,hp=signed(self.read(PARENT+0x4e8)),ready=self.read(PARENT+0x4f8),parentTimer=self.read(PARENT+0x11c),shake=self.read(PARENT+0x130),shakeCounter=self.read(PARENT+0x134),marked=self.read(PARENT+0x118),poison=self.read(PARENT+0x334),poisonCounter=self.read(INNER+0x1c4),poisonPending=self.read(INNER+0x1bc),recoveryCounter=self.read(INNER+0x1d4),hunger=self.read(STAT+8),fatigue=self.read(STAT+12))
 def read(self,a):
  return super().read(a)
 def write(self,a,v):
  if getattr(self,'log_enabled',False) and a in (PARENT+0x4e8,PARENT+0x4f8,PARENT+0x11c,PARENT+0x130,INNER+8,INNER+0x1d4,INNER+0x1c4):
   self.trace.append(dict(frame=self.frame,kind='write',pc=hex(self.r[15]-4),field={PARENT+0x4e8:'hp',PARENT+0x4f8:'ready',PARENT+0x11c:'parentTimer',PARENT+0x130:'shake',INNER+8:'innerState',INNER+0x1d4:'recoveryCounter',INNER+0x1c4:'poisonCounter'}[a],value=(v&255 if a==INNER+8 else signed(v))))
  return super().write(a,v)
 def call(self,a):
  if a in (0x204330c,0x2043388,0x20433d8,0x20435a8,0x2043594,0x20434d4,0x2043530,
           0x211097c,0x210f288,0x210f968,0x210f8cc,0x210f8ec,0x210f90c,0x210f5bc,0x210f5d4,
           0x210f6d8,0x210f704,0x210f718,0x2111efc,0x2002b8c,0x2002a14):
   if a in (0x211097c,0x210f288,0x20435a8):self.trace.append(dict(frame=self.frame,kind='call',address=hex(a),this=hex(self.r[0]),hp=signed(self.read(PARENT+0x4e8))))
   self.r[15]=a
  elif 0x211274c<=a<0x2116a00 or 0x210fb9c<=a<0x21107f0:
   self.trace.append(dict(frame=self.frame,kind='stateCallback',address=hex(a),this=hex(self.r[0]),hp=signed(self.read(PARENT+0x4e8)),poison=self.read(PARENT+0x334)))
   self.r[15]=a
  elif a==0x2110e54:self.trace.append(dict(frame=self.frame,kind='movement',mode=self.r[1],hp=signed(self.read(PARENT+0x4e8)),poison=self.read(PARENT+0x334)))
  elif a==0x2111cbc:self.trace.append(dict(frame=self.frame,kind='gunReactionFixture',address=hex(a),timer=self.read(PARENT+0x11c)))
  elif a==0x204722c:self.r[0]=0
  elif a in (0x202a320,0x202a2d8):self.r[0]=struct.unpack('<I',struct.pack('<f',signed(self.r[0])))[0]
  elif a in (0x202968c,0x202a554):
   x,y=(struct.unpack('<f',struct.pack('<I',v))[0] for v in self.r[:2])
   self.r[0]=struct.unpack('<I',struct.pack('<f',x+y if a==0x202968c else x-y))[0]
  elif a==0x202a264:self.r[0]=int(struct.unpack('<f',struct.pack('<I',self.r[0]))[0])&MASK
  elif a==0x2112618:self.r[0]=1
  elif a==0x210eb84:self.r[0]=1
  elif a in (0x210f5e8,0x210f200,0x2119cc8,0x203dec4,0x2046d98,0x21211cc,DUMMY):pass
  elif a in (0x21121a0,0x2111f64):self.r[0]=0
  elif a==0x21121f0:self.r[0]=1
  else:super().call(a)
 def invoke(self,a,r0=PARENT):
  old=support.CTRL;support.CTRL=r0
  try:self.steps+=self.execute(a)
  finally:support.CTRL=old
  return signed(self.r[0])
 def tick(self):
  self.frame+=1;before=self.snapshot();start=len(self.trace)
  self.invoke(0x210edfc)
  return dict(frame=self.frame,before=before,after=self.snapshot(),trace=self.trace[start:])
EXPECTED_SHA256='2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'

def run_suite(rom):
 cases=[]
 checks=[]
 def check(name,actual,expected):
  checks.append(dict(name=name,actual=actual,expected=expected,pass_=actual==expected))
 def case(name,m,frames,expected):
  rows=[m.tick() for _ in range(frames)]
  cases.append(dict(name=name,steps=m.steps,frames=rows))
  for frame,fields in expected.items():
   for field,value in fields.items():check(f'{name}/frame{frame}/{field}',rows[frame-1]['after'][field],value)
  for row in rows:
   calls=[(t.get('address'),t.get('this')) for t in row['trace'] if t['kind']=='call']
   check(f'{name}/frame{row["frame"]}/wrapper_call_order',calls,[('0x211097c',hex(INNER)),('0x20435a8',hex(INNER)),('0x210f288',hex(PARENT)),('0x20435a8',hex(PARENT))])
   trace=row['trace'];child_update=max((i for i,t in enumerate(trace) if t['kind'] in ('stateCallback','movement') and (t.get('this')==hex(INNER) or t['kind']=='movement')),default=-1)
   recovery=min(i for i,t in enumerate(trace) if t['kind']=='write' and t['field']=='recoveryCounter')
   common=min(i for i,t in enumerate(trace) if t['kind']=='call' and t['address']=='0x210f288')
   check(f'{name}/frame{row["frame"]}/child_then_recovery_then_parent_common',child_update<recovery<common,True)
  return rows

 m=CommonArm(rom,8,0);m.write(INNER+0x1d4,360)
 case('hp_zero_transition_precedes_same_tick_recovery',m,16,{1:dict(state=10,hp=50,ready=0,parentTimer=14),15:dict(state=10,parentTimer=0,ready=0),16:dict(state=11,hp=50,ready=1)})
 m=CommonArm(rom,8,1);m.write(PARENT+0x334,1);m.write(INNER+0x1c4,179);m.write(INNER+0x1c8,600);m.write(INNER+0x1d4,360)
 rows=case('poison_damage_observed_by_next_transition',m,2,{1:dict(state=8,hp=0,ready=0,poisonCounter=180,fatigue=99),2:dict(state=10,parentTimer=14)})
 check('poison_damage/current_movement_sees_pre_damage_hp',[t['hp'] for t in rows[0]['trace'] if t['kind']=='movement'],[1])
 m=CommonArm(rom,8,1);m.write(PARENT+0x334,1);m.write(INNER+0x1c4,600);m.write(INNER+0x1c8,600);m.write(INNER+0x1d4,360)
 rows=case('poison_expiry_then_recovery',m,1,{1:dict(state=8,hp=51,poison=0,poisonCounter=0,recoveryCounter=0)})
 check('poison_expiry/update_observes_old_poison',[t['poison'] for t in rows[0]['trace'] if t['kind']=='movement'],[1])
 m=CommonArm(rom,8,1);m.write(INNER+0x1bc,1);m.write(INNER+0x1d4,360)
 rows=case('poison_onset_blocks_same_tick_recovery',m,1,{1:dict(state=8,hp=1,poison=1,poisonPending=0,poisonCounter=1,recoveryCounter=0)})
 check('poison_onset/update_observes_old_poison',[t['poison'] for t in rows[0]['trace'] if t['kind']=='movement'],[0])
 m=CommonArm(rom,11,499);m.write(PARENT+0x4f8,1);m.write(INNER+0x1d4,360)
 case('ready_recovery_exit_on_next_fsm',m,2,{1:dict(state=11,hp=549,ready=1),2:dict(state=1,hp=549,ready=0,fatigue=101)})
 for hp in (494,495):
  m=CommonArm(rom,11,hp);m.write(PARENT+0x4ec,999);m.write(STAT+0x58,999);m.write(PARENT+0x4f8,1)
  case(f'ready_exact_truncated_threshold_hp_{hp}',m,1,{1:dict(state=11 if hp==494 else 1,ready=1 if hp==494 else 0)})
 m=CommonArm(rom,10,500);m.write(INNER+0x54,11)
 case('ready_entry_does_not_recheck_transition',m,2,{1:dict(state=11,hp=500,ready=1),2:dict(state=1,ready=0)})
 m=CommonArm(rom,8,100);m.write(PARENT+0x118,0);m.write(PARENT+0x18,35)
 rows=case('mark_event_enters_shake_before_parent_decrement',m,8,{1:dict(state=6,marked=1,shake=4,shakeCounter=3,fatigue=100),7:dict(state=6,shake=0),8:dict(state=8,shake=0,fatigue=99)})
 check('mark_finished/new_state_update_same_tick',[t['address'] for t in rows[7]['trace'] if t['kind']=='stateCallback' and t['this']==hex(INNER)],['0x2113f44','0x2114070','0x2114874','0x2114994'])
 for recovery in (0,360):
  m=CommonArm(rom,6,0);m.write(INNER+0x1d4,recovery)
  expected={1:dict(state=8,hp=0 if recovery==0 else 50,ready=0,fatigue=99),2:dict(state=10 if recovery==0 else 8,parentTimer=14 if recovery==0 else 0)}
  rows=case(f'mark_finish_hp_zero_recovery_{recovery}',m,2,expected)
  check(f'mark_finish_{recovery}/no_chained_state8_transition',any(t.get('address')=='0x2114220' for t in rows[0]['trace']),False)
 m=CommonArm(rom,15,0);m.write(INNER+12,20|(4<<16));m.write(INNER+0x1d4,360)
 case('bomb_phase4_completion_then_common_recovery',m,2,{1:dict(state=1,hp=50,ready=0,fatigue=101),2:dict(state=1,ready=0,fatigue=102)})
 m=CommonArm(rom,15,0);m.write(INNER+12,20|(4<<16))
 case('bomb_phase4_hp_zero_without_recovery',m,2,{1:dict(state=1,hp=0,ready=0),2:dict(state=1,hp=0,ready=0)})
 m=CommonArm(rom,9,100);m.write(PARENT+0x11c,1)
 case('gun_timer1_finishes_after_transition',m,2,{1:dict(state=9,parentTimer=0,fatigue=100),2:dict(state=8,parentTimer=0,fatigue=99)})
 for timer in (0,1):
  m=CommonArm(rom,9,100);m.write(PARENT+0x11c,timer);m.write(PARENT+0x18,46)
  rows=case(f'gun_event46_timer_{timer}',m,1,{1:dict(state=8 if timer==0 else 9,parentTimer=0)})
  check(f'gun_event46_timer_{timer}/reaction_helper_calls',len([t for t in rows[0]['trace'] if t['kind']=='gunReactionFixture']),timer)
 m=CommonArm(rom,9,100);m.write(INNER+0x1b4,60);m.invoke(0x2114b60,INNER)
 case('gun_entry_timer60_decrements_in_first_tick',m,1,{1:dict(state=9,parentTimer=59)})
 for hp in (0,1,100):
  m=CommonArm(rom,1,hp)
  case(f'normal_idle_hp_{hp}_does_not_set_ready',m,1,{1:dict(state=1,hp=hp,ready=0,fatigue=101)})
 return cases,checks

def main():
 rom_path=Path(sys.argv[1]);sha=hashlib.sha256(rom_path.read_bytes()).hexdigest()
 if sha!=EXPECTED_SHA256:raise SystemExit('Unexpected ROM SHA256')
 cases,checks=run_suite(NdsRom(str(rom_path)))
 failures=[c for c in checks if not c['pass_']]
 report=dict(schemaVersion=1,generatedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),romSha256=sha,caseCount=len(cases),frameCount=sum(len(c['frames']) for c in cases),checkCount=len(checks),failedCount=len(failures),passed=not failures,
  scope=dict(executedOriginal=['parent wrapper 0x0210EDFC','inner wrapper 0x0211097C','generic FSM 0x020435A8, transition/entry/exit/update dispatcher','actual inner state 1/6/8/9/10/11/15 callbacks','inner poison/HP/hunger common','parent timer and shake common 0x0210F288','parent FSM state1'],
   controlledDependencies=['physical navigation 0x02110E54 is a traced no-op; map-outside query is false','visual/audio/effect callbacks and rendering math; no display/hardware claims','RNG-dependent outcome inputs: idle/RNG helper returns1; bomb outcome helper 0x021121F0 returns idle1','event46 damage helper 0x02111CBC is a traced no-op: proves acceptance order, not damage math','capture/other priority-event branches outside these cases are not covered'],
   contract='parent forwards event; child transition/exit/entry then one update of selected state; poison/HP/hunger common; parent timer/shake common; parent FSM; effects'),
  failures=failures,checks=checks,cases=cases)
 output=Path(sys.argv[2]) if len(sys.argv)>2 else Path(__file__).resolve().parents[1]/'Validation'/'NdsCommonOrder_2026-11-26.json'
 output.parent.mkdir(parents=True,exist_ok=True);output.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 print(json.dumps(dict(path=str(output),caseCount=report['caseCount'],frameCount=report['frameCount'],checkCount=len(checks),failedCount=len(failures),passed=not failures),ensure_ascii=False))
 if failures:print(json.dumps(failures,ensure_ascii=False));raise SystemExit(1)
if __name__=='__main__':main()
