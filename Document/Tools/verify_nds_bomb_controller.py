"""Execute original bomb FSM ARM instructions; model renderer animation from NANR metadata.
No ROM payload is exported. Graphics positioning/audio are observed or pure-math modeled.
This is function-level evidence, not original-game/hardware emulation.
"""
import argparse,json,sys,struct,random
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm,MASK,STOP,signed

CTRL,POOL,STACK=0x03020000,0x03030000,0x030F0000
class BombArm(Arm):
 def __init__(self,rom):
  super().__init__(rom,[],0);self.events=[];self.fx={};self.current=self.target=0;self.fade_step=200;self.frame=0
  self.write(CTRL+0x30,POOL);self.write(CTRL+0x34,0);self.write(CTRL+16,0)
  for i in range(10):
   slot=POOL+i*252;self.write(slot+0xf4,1)
   for offset,count,stride,g in ((0xd8,5,216,0),(0xdc,3,216,1),(0xe0,20,228,2)):
    base=0x03100000+i*0x10000+g*0x2000;self.write(slot+offset,base)
    for j in range(count):self.fx[base+j*stride]=[0,1];self.write(base+j*stride+0x7c,1)
 def read(self,a):
  if a in self.mem:return self.mem[a]
  if 0x02000000<=a<0x02400000:
   try:return self.rom.u32(a)
   except ValueError:return 0
  return 0
 def call(self,a):
  if a in (0x0202d4c4,0x0202d86c):self.r[15]=a
  elif a==0x0201c7b4:self.r[0]=abs(signed(self.r[0]))
  elif a==0x02046d98:
   self.write(self.r[0]+0x7c,1)
  elif a==0x02046de4:
   self.fx[self.r[0]]=[0,1];self.write(self.r[0]+0x7c,1)
  elif a==0x02065938:
   self.events.append([self.frame,(self.r[4]-POOL)//252,self.r[1]])
  elif a==0x02042d44:
   self.target=signed(self.rom.u32(0x020bca84+self.r[0]*4));self.fade_step=self.rom.u32(0x020bca9c+self.r[1]*4)
  elif a==0x02042cf4:self.r[0]=int(self.current!=self.target)
  elif a==0x02042fe0:self.current=self.target=signed(self.r[0])*100
  elif a==0x02042668:self.r[0]=50 # visual particle angle/velocity only; does not choose bomb effects
  elif a in (0x0203dec4,0x021214d8):pass # audio / render effect callbacks
  elif a==0x0202a2d8:self.r[0]=self.bits(signed(self.r[0]))
  elif a==0x0202968c:self.r[0]=self.bits(self.f(self.r[0])+self.f(self.r[1]))
  elif a==0x0202a554:self.r[0]=self.bits(self.f(self.r[0])-self.f(self.r[1]))
  elif a==0x0202a264:self.r[0]=int(self.f(self.r[0]))&MASK
  elif a==0x020028ec:
   for off in (0,4,8):self.write(self.r[2]+off,self.read(self.r[0]+off)+self.read(self.r[1]+off))
  else:raise AssertionError('Unmodeled call '+hex(a))
 @staticmethod
 def f(word):return struct.unpack('<f',struct.pack('<I',word&MASK))[0]
 @staticmethod
 def bits(value):return struct.unpack('<I',struct.pack('<f',value))[0]
 def execute(self,start=0x021249f8,stop=STOP):
  self.r[0]=CTRL;self.r[13]=STACK;self.r[14]=stop;self.r[15]=start;steps=0
  while self.r[15]!=stop:
   pc=self.r[15];w=self.rom.u32(pc);self.r[15]=pc+4;steps+=1
   assert steps<25000,(hex(pc),steps)
   if not self.cond(w>>28):continue
   if w&0x0ffffff0 in (0x012fff10,0x012fff30):
    target=self.reg(w&15,pc)
    if w&0x20:self.r[14]=pc+4;self.call(target)
    else:self.r[15]=target
   elif w&0x0e000000==0x0a000000:
    off=w&0xffffff
    if off&0x800000:off-=1<<24
    target=pc+8+off*4
    if w&(1<<24):self.r[14]=pc+4;self.call(target)
    else:self.r[15]=target
   elif w&0x0f8000f0==0x00800090:
    lo,hi=(w>>12)&15,(w>>16)&15;a,b=self.r[w&15],self.r[(w>>8)&15]
    if w&(1<<22):a,b=signed(a),signed(b)
    value=a*b
    if w&(1<<21):value+=(self.r[hi]<<32)|self.r[lo]
    self.r[lo],self.r[hi]=value&MASK,(value>>32)&MASK
    assert not w&(1<<20)
   elif w&0x0fc000f0==0x00000090:
    value=self.r[w&15]*self.r[(w>>8)&15]
    if w&(1<<21):value+=self.r[(w>>12)&15]
    self.r[(w>>16)&15]=value&MASK;assert not w&(1<<20)
   elif w&0x0e000000==0x08000000:
    rn=(w>>16)&15;regs=[i for i in range(16) if w&(1<<i)];base=self.r[rn]
    up,pre,ld=bool(w&(1<<23)),bool(w&(1<<24)),bool(w&(1<<20))
    a=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
    for i in regs:
     if ld:self.r[i]=self.read(a)
     else:self.write(a,self.r[i])
     a+=4
    if w&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
   elif w&0x0e000090==0x00000090:
    rn,rd=(w>>16)&15,(w>>12)&15;kind=(w>>5)&3
    off=(((w>>4)&0xf0)|(w&15)) if w&(1<<22) else self.r[w&15]
    assert w&(1<<24) and kind in (1,3)
    a=self.reg(rn,pc)+(off if w&(1<<23) else -off);shift=(a&3)*8
    if w&(1<<20):
     v=(self.read(a&~3)>>shift)&65535
     self.r[rd]=(v if kind==1 or v<32768 else v-65536)&MASK
    else:
     assert kind==1
     self.write(a&~3,(self.read(a&~3)&~(65535<<shift))|((self.r[rd]&65535)<<shift))
   elif w&0x0c000000==0x04000000:
    rn,rd=(w>>16)&15,(w>>12)&15
    off=self.operand(w&~(1<<25),pc) if w&(1<<25) else w&4095
    assert w&(1<<24)
    a=(self.reg(rn,pc)+(off if w&(1<<23) else -off))&MASK
    if w&(1<<22):
     shift=(a&3)*8
     if w&(1<<20):self.r[rd]=(self.read(a&~3)>>shift)&255
     else:self.write(a&~3,(self.read(a&~3)&~(255<<shift))|((self.r[rd]&255)<<shift))
    elif w&(1<<20):self.r[rd]=self.read(a)
    else:self.write(a,self.r[rd])
    assert not w&(1<<21)
   elif w&0x0c000000==0:
    op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc);rd=(w>>12)&15
    if op in(0,8):value=a&b
    elif op in(1,9):value=a^b
    elif op in(2,10):value=(a-b)&MASK
    elif op==3:a,b=b,a;value=(a-b)&MASK
    elif op==4:value=(a+b)&MASK
    elif op==5:value=(a+b+int(self.c))&MASK
    elif op==12:value=a|b
    elif op==13:value=b
    elif op==15:value=(~b)&MASK
    else:raise AssertionError('Unknown ALU '+hex(pc)+' '+hex(w))
    if op in(8,9,10) or w&(1<<20):
     if op in(2,3,4,10):self.flags(a,b,value,op!=4)
     else:self.n=bool(value&0x80000000);self.z=value==0
    if op not in(8,9,10):self.r[rd]=value
   else:raise AssertionError('Unknown instruction '+hex(pc)+' '+hex(w))
  return steps
 def place(self,kind):
  for i in range(10):
   s=POOL+i*252
   if self.read(s+0xf4)!=1:continue
   self.write(s+0xf4,2);self.write(s+0xf8,kind);self.write(CTRL+16,0);self.write(CTRL+0x34,self.read(CTRL+0x34)+1)
   for offset,count,stride in ((0xd8,5,216),(0xdc,3,216),(0xe0,20,228)):
    for j in range(count):
     a=self.read(s+offset)+j*stride;self.fx[a]=[0,1];self.write(a+0x7c,1);self.write(a+0xd4,0)
   self.write(s+0xf0,1)
   return i
  return -1
 def tick(self):
  self.frame+=1
  if self.read(CTRL+0x34)>0:self.execute()
  # Actual wrapper 0x0212485c calls FSM first, then active sprites' animation update.
  for i in range(10):
   s=POOL+i*252
   for offset,count,stride,flag in ((0xd8,5,216,0xe8),(0xdc,3,216,0xe8),(0xe0,20,228,0xec)):
    if not self.read(s+flag):continue
    for j in range(count):
     a=self.read(s+offset)+j*stride
     if not self.read(a+0xd4):continue
     if self.fx[a][1]:
      self.fx[a][0]+=1
      if self.fx[a][0]>=36:self.fx[a][1]=0;self.write(a+0x7c,0)
  # Original main frame calls the global fader after gameplay callbacks.
  if abs(self.target-self.current)<self.fade_step:self.current=self.target
  elif self.current<self.target:self.current+=self.fade_step
  elif self.current>self.target:self.current-=self.fade_step
 def snapshot(self):return dict(counter=self.read(CTRL+16)&65535,states=[self.read(POOL+i*252+0xf4) for i in range(10)],activeCount=self.read(CTRL+0x34),fade=self.current,target=self.target)

def animation_metadata(rom):
 result={}
 for name in ('nomal','sleep','stun','flash'):
  d=rom.file('common/e002_hunt_bom_'+name+'.nanr');b=24
  n,nf,so,fo,co=struct.unpack_from('<HHIII',d,b);seq=[]
  for i in range(n):
   k,loop,typ,mode,o=struct.unpack_from('<HHIII',d,b+so+i*16)
   durations=[struct.unpack_from('<H',d,b+fo+o+j*8+4)[0] for j in range(k)]
   seq.append(dict(index=i,loop=loop,mode=mode,durations=durations))
  assert all(s['mode']==1 and s['durations']==[5,5,6,6,7,7] for s in seq[2:])
  result[name]=seq
 return result

def run(rompath,out):
 rom=NdsRom(rompath);metadata=animation_metadata(rom)
 # Execute the SDK animation tick/end handlers, not just sum frame metadata.
 animation_checks=0
 for name,seqs in metadata.items():
  for seq in seqs[2:]:
   arm=BombArm(rom);sequence,frames=0x03300000,0x03301000
   for off,val in ((0,frames),(4,frames),(8,0),(12,1),(16,0),(20,4096),(24,0),(28,sequence),(32,0)):arm.write(CTRL+off,val)
   arm.write(sequence,len(seq['durations']));arm.write(sequence+8,1);arm.write(sequence+12,frames)
   for j,duration in enumerate(seq['durations']):arm.write(frames+j*8+4,duration)
   for tick in range(1,80):
    arm.r[1]=4096;arm.execute(0x0202d61c)
    assert bool(arm.read(CTRL+12))==(tick<36),(name,seq['index'],tick,arm.read(CTRL+12))
    animation_checks+=1
 fade_cases=[]
 for current in range(-1600,1601,50):
  for target in (-1600,0,1600):
   for step in (20,200,35,8):
    arm=BombArm(rom);fade=0x02108a10
    arm.write(fade+0x28,current);arm.write(fade+0x24,target);arm.write(fade+0x20,step)
    arm.execute(0x02042f0c,0x02042f5c);actual=signed(arm.read(fade+0x28))
    expected=target if abs(target-current)<step else current+(step if target>current else -step)
    assert actual==expected
    fade_cases.append([current,target,step,actual])
 scenarios=[]
 schedules=[[[0,kind]] for kind in range(4)]
 schedules += [[[0,0],[0,0]], [[0,0],[100,0]], [[0,3],[0,3]], [[0,0],[120,3]], [[0,i%4] for i in range(10)]]
 rng=random.Random(261126)
 for _ in range(20): schedules.append(sorted([[rng.randrange(0,400),rng.randrange(4)] for _ in range(rng.randrange(2,16))]))
 for index,schedule in enumerate(schedules):
  m=BombArm(rom);placements=[];frames=[]
  for frame in range(900):
   for when,kind in schedule:
    if when==frame:placements.append([frame,kind,m.place(kind)])
   m.tick();frames.append(m.snapshot())
  scenarios.append(dict(schedule=schedule,placements=placements,events=m.events,frames=frames))
  if index<4:print('Single',index,'events',m.events,'firstFree',next(i+1 for i,v in enumerate(frames) if v['activeCount']==0))
 report=dict(passed=True,romSha256=rom.sha256,controller='0x021249F8..0x0212519C',scope='Actual full bomb FSM ARM instructions; SDK particle motion/audio callbacks modeled or observed. Native NANR once-animation duration36 models sprite completion. Not hardware/full game execution.',animationMetadata=metadata,animationTickArmAssertions=animation_checks,fadeArmCases=fade_cases,scenarios=scenarios,frameCases=sum(len(s['frames']) for s in scenarios))
 out.write_text(json.dumps(report,separators=(',',':')),encoding='utf-8');print('PASS',report['frameCases'],'ARM controller frame cases')
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('--output',type=Path,default=Path('Document/Validation/Nds_Bomb_Controller_2026-11-26.json'));a=p.parse_args();run(a.rom,a.output)
