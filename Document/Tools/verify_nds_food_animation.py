"""Bounded execution of original NANR SDK timing and native food bite instructions.
Uses fixture RAM pointers/durations; no ROM/assets are written. Not a full emulator.
"""
import argparse,json,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm,MASK,signed
STOP=0x0fff0000
class AnimationMachine(Arm):
 def __init__(self,rom):
  self.rom=rom;self.mem={};self.r=[0]*16;self.n=self.z=self.c=self.v=False;self.steps=0
 def load(self,a,size=4):
  if all(a+i in self.mem for i in range(size)):return sum(self.mem[a+i]<<(8*i) for i in range(size))
  if 0x02000000<=a<0x02400000:return int.from_bytes(self.rom.read(a,size),'little')
  return sum(self.mem.get(a+i,0)<<(8*i) for i in range(size))
 def store(self,a,v,size=4):
  for i in range(size):self.mem[a+i]=(v>>(8*i))&255
 def read(self,a):return self.load(a)
 def write(self,a,v):self.store(a,v)
 def call(self,entry,r0=0,r1=0):
  self.r=[0]*16;self.r[0]=r0;self.r[1]=r1;self.r[13]=0x030f0000;self.r[14]=STOP;self.r[15]=entry
  self.n=self.z=self.c=self.v=False;self.execute({STOP});return signed(self.r[0])
 def execute(self,stops):
  count=0
  while self.r[15] not in stops:
   pc=self.r[15];w=self.rom.u32(pc);self.r[15]=pc+4;count+=1
   if count>10000:raise ValueError('ARM instruction budget '+hex(pc))
   if not self.cond(w>>28):continue
   if w&0x0ffffff0==0x012fff10:self.r[15]=self.r[w&15];continue
   if w&0x0e000000==0x0a000000:
    off=w&0xffffff
    if off&0x800000:off-=1<<24
    if w&(1<<24):self.r[14]=pc+4
    self.r[15]=pc+8+off*4
   elif w&0x0f8000f0==0x00800090:
    lo,hi=(w>>12)&15,(w>>16)&15;a,b=self.r[w&15],self.r[(w>>8)&15]
    if w&(1<<22):a,b=signed(a),signed(b)
    value=a*b
    if w&(1<<21):value+=(self.r[hi]<<32)|self.r[lo]
    self.r[lo],self.r[hi]=value&MASK,(value>>32)&MASK
   elif w&0x0fc000f0==0x00000090:
    value=self.r[w&15]*self.r[(w>>8)&15]
    if w&(1<<21):value+=self.r[(w>>12)&15]
    self.r[(w>>16)&15]=value&MASK
   elif w&0x0e000090==0x00000090:
    rn,rd=(w>>16)&15,(w>>12)&15;kind=(w>>5)&3
    off=((w>>4)&0xf0)|(w&15) if w&(1<<22) else self.r[w&15]
    base=self.reg(rn,pc);a=(base+(off if w&(1<<23) else -off))&MASK
    if not(w&(1<<24)):a=base
    size=1 if kind==2 else 2
    if w&(1<<20):
     value=self.load(a,size)
     if kind in (2,3) and value&(1<<(size*8-1)):value-=1<<(size*8)
     self.r[rd]=value&MASK
    else:
     if kind!=1:raise ValueError('unsupported halfword opcode '+hex(pc))
     self.store(a,self.r[rd],2)
    if w&(1<<21) or not(w&(1<<24)):self.r[rn]=(base+(off if w&(1<<23) else -off))&MASK
   elif w&0x0e000000==0x08000000:
    rn=(w>>16)&15;regs=[i for i in range(16) if w&(1<<i)];base=self.r[rn]
    up,pre,load=bool(w&(1<<23)),bool(w&(1<<24)),bool(w&(1<<20));a=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
    for n in regs:
     if load:self.r[n]=self.load(a)
     else:self.store(a,self.r[n])
     a+=4
    if w&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
   elif w&0x0c000000==0x04000000:
    rn,rd=(w>>16)&15,(w>>12)&15
    off=self.operand(w&~(1<<25),pc) if w&(1<<25) else w&4095
    base=self.reg(rn,pc);a=(base+(off if w&(1<<23) else -off))&MASK
    if not(w&(1<<24)):a=base
    size=1 if w&(1<<22) else 4
    if w&(1<<20):self.r[rd]=self.load(a,size)
    else:self.store(a,self.r[rd],size)
    if w&(1<<21) or not(w&(1<<24)):self.r[rn]=(base+(off if w&(1<<23) else -off))&MASK
   elif w&0x0c000000==0:
    op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc);rd=(w>>12)&15
    if op==13:value=b
    elif op==15:value=(~b)&MASK
    elif op in (2,10):value=(a-b)&MASK
    elif op==3:a,b=b,a;value=(a-b)&MASK
    elif op==4:value=(a+b)&MASK
    elif op==5:value=(a+b+int(self.c))&MASK
    elif op==0:value=a&b
    elif op in (1,9):value=a^b
    elif op==12:value=a|b
    else:raise ValueError('ALU '+hex(pc)+' '+hex(w))
    if op in (9,10) or w&(1<<20):
     if op in (2,3,4,10):self.flags(a,b,value,op!=4)
     else:self.n=bool(value&0x80000000);self.z=value==0
    if op not in (9,10):self.r[rd]=value
   else:raise ValueError('instruction '+hex(pc)+' '+hex(w))
  self.steps+=count

def animation_trace(rom,durations,ticks=300):
 m=AnimationMachine(rom);ctl,seq,frames=0x03010000,0x03011000,0x03012000
 m.store(ctl,frames);m.store(ctl+4,frames);m.store(ctl+0xc,1);m.store(ctl+0x14,4096);m.store(ctl+0x1c,seq)
 m.store(seq,len(durations),2);m.store(seq+2,0,2);m.store(seq+8,2);m.store(seq+12,frames)
 for i,duration in enumerate(durations):m.store(frames+i*8+4,duration,2)
 trace=[]
 for tick in range(1,ticks+1):
  m.call(0x0202d61c,ctl,4096);frame=(m.load(ctl)-frames)//8
  trace.append(frame)
 return trace,m.steps

def bite(rom,frame,latch,stage,remaining,fullness,maximum,active=1):
 m=AnimationMachine(rom);actor,species,food,stats,stack=0x03010000,0x03011000,0x03012000,0x03013000,0x03020000
 m.r[0]=frame;m.r[5]=actor;m.r[13]=stack;m.r[15]=0x02113bc4
 m.store(stack+44,STOP);m.store(actor+0xe,latch,1);m.store(actor+0x38,species);m.store(actor+0xa4,food);m.store(actor+0x34,stats)
 m.store(species+0xc,stage);m.store(species+0x1c,maximum,1);m.store(food+0xd4,remaining);m.store(food+0xd8,active);m.store(stats+8,fullness);m.store(stats+12,99)
 for i in range(7):m.store(stack+4+i*4,rom.u32(rom.u32(0x02113ed8)+i*4))
 m.execute({STOP,0x02113d50})
 return dict(latch=m.load(actor+0xe,1),remaining=m.load(food+0xd4),fullness=m.load(stats+8),fatigue=m.load(stats+12),active=m.load(food+0xd8),returnedIdle=m.r[15]==STOP and m.r[0]==1)

def main(rompath,output):
 rom=NdsRom(rompath);traces=[];steps=0
 for durations in ([25,31],[31,31],[31,37],[31]):
  trace,count=animation_trace(rom,durations);steps+=count
  expected=[0 if len(durations)==1 or tick%sum(durations)<durations[0] else 1 for tick in range(1,301)]
  assert trace==expected,(durations,next((i for i in range(300) if trace[i]!=expected[i]),None))
  latch=0;entries=[]
  for i,frame in enumerate(trace):
   result=bite(rom,frame,latch,3,100,0,255);latch=result['latch']
   if result['remaining']!=100:entries.append(i+1)
  expectedentries=[] if len(durations)==1 else list(range(durations[0],301,sum(durations)))
  assert entries==expectedentries
  traces.append(dict(durations=durations,frames=trace,biteEntries=entries))
 cases=[]
 for stage in range(7):
  for remaining in range(33):
   for fullness in (0,4,7,8):
    for frame,latch,active in ((0,0,1),(1,0,1),(1,1,1),(2,0,1),(1,0,0)):
     result=bite(rom,frame,latch,stage,remaining,fullness,8,active)
     n=[0,1,1,1,2,3,4][stage];consumes=frame==1 and latch==0 and active!=0
     amount=min(n,remaining) if consumes else 0;final=consumes and remaining<=n
     assert result['remaining']==remaining-amount
     assert result['fullness']==fullness+amount
     assert result['fatigue']==99+(1 if consumes and not final else 0)
     assert result['active']==(0 if final else active)
     assert result['latch']==(0 if frame==0 else 1 if frame==1 and latch==0 else latch)
     if consumes:assert result['returnedIdle']==(final or fullness+amount>=8)
     cases.append([stage,remaining,fullness,frame,latch,active,result])
 out=dict(romSha256=rom.sha256,passed=True,scope='Actual SDK0x0202D61C and helpers, original bite latch/portion instructions. RAM NANR sequence fixtures use extracted numeric durations. No renderer/AI scheduling, poison/paralysis, hardware or Unity execution.',animationInstructions=steps,animationTraces=traces,portionCases=cases)
 Path(output).write_text(json.dumps(out,separators=(',',':'))+'\n',encoding='utf-8')
 print('PASS original SDK animation ticks:',sum(len(t['frames']) for t in traces),'original bite cases:',len(cases),'SDK instructions:',steps)
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('rom');ap.add_argument('output');a=ap.parse_args();main(a.rom,a.output)