"""Execute actual enclosure ARM instructions with a small audited instruction subset.
The two SDK calls (VEC_Distance and FX_Div) are modeled math primitives. This is
not a hardware emulator, full game run, or a stubbed enclosure classifier.
No ROM bytes are saved; output contains inputs, results and provenance only.
"""
import argparse, hashlib, json, math, random, sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
MASK=0xffffffff
BASE=0x03000000
STOP=0x0fff0000
def signed(n): return n if n<0x80000000 else n-0x100000000
def ror(n,s): return ((n>>s)|(n<<(32-s)))&MASK if s else n
class Arm:
 def __init__(self,rom,slots,counter):
  self.rom=rom;self.mem={};self.r=[0]*16;self.n=self.z=self.c=self.v=False
  self.r[0]=BASE;self.r[13]=0x03010000;self.r[14]=STOP;self.r[15]=0x021178fc
  self.write(BASE+0x111c,counter)
  for i in range(4): self.write(BASE+0x1154+i*4,MASK)
  for i in range(20):
   p=slots[i] if i<len(slots) else None
   self.write(BASE+i*216+0x104,0 if p is not None else MASK)
   if p is not None:
    self.write(BASE+i*216+0x54,p[0]);self.write(BASE+i*216+0x58,p[1])
 def read(self,a): return self.mem.get(a,0)
 def write(self,a,v): self.mem[a]=v&MASK
 def cond(self,c):
  return [self.z,not self.z,self.c,not self.c,self.n,not self.n,self.v,not self.v,
          self.c and not self.z,not self.c or self.z,self.n==self.v,self.n!=self.v,
          not self.z and self.n==self.v,self.z or self.n!=self.v,True,False][c]
 def reg(self,n,pc): return pc+8 if n==15 else self.r[n]
 def operand(self,w,pc):
  if w&(1<<25): return ror(w&255,((w>>8)&15)*2)
  assert not(w&16),'register shift not supported'
  v=self.reg(w&15,pc);s=(w>>7)&31;t=(w>>5)&3
  if t==0:return(v<<s)&MASK
  if t==1:return v>>(s or 32)
  if t==2:return(signed(v)>>(s or 32))&MASK
  assert s,'RRX not supported'
  return ror(v,s)
 def flags(self,a,b,value,sub):
  self.n=bool(value&0x80000000);self.z=value==0
  if sub:self.c=a>=b;self.v=bool(((a^b)&(a^value))&0x80000000)
  else:self.c=a+b>MASK;self.v=bool((~(a^b)&(a^value))&0x80000000)
 def helper(self,target):
  if target==0x02002b8c:
   a,b=self.r[0],self.r[1]
   sq=sum((signed(self.read(a+i))-signed(self.read(b+i)))**2 for i in (0,4,8))
   self.r[0]=(math.isqrt(sq*4)+1)>>1
  elif target==0x02002740:
   a,b=signed(self.r[0]),signed(self.r[1]);q=abs(a<<32)//abs(b)
   if (a<0)!=(b<0):q=-q
   self.r[0]=((q+(1<<19))>>20)&MASK
  else:raise ValueError('Unmodeled call '+hex(target))
 def run(self):
  steps=0
  while self.r[15]!=STOP:
   pc=self.r[15];w=self.rom.u32(pc);self.r[15]=pc+4;steps+=1
   assert steps<5000,'step limit'
   if not self.cond(w>>28):continue
   if w&0x0e000000==0x0a000000:
    offset=w&0xffffff
    if offset&0x800000:offset-=1<<24
    target=pc+8+offset*4
    if w&(1<<24):self.r[14]=pc+4;self.helper(target)
    else:self.r[15]=target
   elif w&0x0e000000==0x08000000:
    rn=(w>>16)&15;regs=[i for i in range(16) if w&(1<<i)];base=self.r[rn]
    up=bool(w&(1<<23));pre=bool(w&(1<<24));load=bool(w&(1<<20))
    address=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
    for i in regs:
     if load:self.r[i]=self.read(address)
     else:self.write(address,self.r[i])
     address+=4
    if w&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
   elif w&0x0c000000==0x04000000:
    assert not(w&(1<<25)) and not(w&(1<<22)) and w&(1<<24)
    rn=(w>>16)&15;rd=(w>>12)&15;off=w&4095
    address=(self.reg(rn,pc)+(off if w&(1<<23) else -off))&MASK
    if w&(1<<20):self.r[rd]=self.read(address)
    else:self.write(address,self.r[rd])
    assert not(w&(1<<21))
   elif w&0x0c000000==0:
    op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc);rd=(w>>12)&15
    if op==13:value=b
    elif op==15:value=(~b)&MASK
    elif op in(2,10):value=(a-b)&MASK
    elif op==3:a,b=b,a;value=(a-b)&MASK
    elif op==4:value=(a+b)&MASK
    else:raise ValueError('Unknown ALU '+hex(pc)+' '+hex(w))
    if op==10 or w&(1<<20):
     assert op in(2,3,4,10);self.flags(a,b,value,op!=4)
    if op!=10:self.r[rd]=value
   else:raise ValueError('Unknown instruction '+hex(pc)+' '+hex(w))
  accepted=bool(self.r[0])
  return dict(accepted=accepted,centerX=signed(self.read(BASE+0x1188)) if accepted else 0,
              centerY=signed(self.read(BASE+0x118c)) if accepted else 0,steps=steps)
def main():
 ap=argparse.ArgumentParser();ap.add_argument('rom');ap.add_argument('output');args=ap.parse_args()
 rom=NdsRom(args.rom);rng=random.Random(20261125);cases=[]
 openarc=[[10*4096,50*4096],[20*4096,20*4096],[50*4096,10*4096],[80*4096,20*4096],[90*4096,50*4096],[50*4096,90*4096]]
 inputs=[(openarc,6),(openarc,5),(list(reversed(openarc)),6),(openarc[:4],6)]
 for n in range(1000):
  if n%2==0:
   count=rng.randrange(6,21);r=rng.randrange(1,90);cx,cy=120,100
   pts=[[round((cx+math.cos(i/count*math.tau)*r)*4096),round((cy+math.sin(i/count*math.tau)*r)*4096)] for i in range(count)]
   if n%4==0:pts.reverse()
   shift=rng.randrange(count);pts=pts[shift:]+pts[:shift]
  else:pts=[None if rng.random()<.2 else [rng.randrange(0,257)*4096,rng.randrange(0,193)*4096] for _ in range(20)]
  inputs.append((pts,rng.randrange(4,41)))
 for slots,counter in inputs:
  result=Arm(rom,slots,counter).run();cases.append(dict(slots=slots,counter=counter,**result))
 output=dict(romSha256=rom.sha256,function='0x021178FC..0x02117B44',
             verification='Actual ARM instructions interpreted with a limited ISA subset; VEC_Distance and FX_Div math modeled. Not full hardware or gameplay emulation.',
             cases=cases)
 Path(args.output).write_text(json.dumps(output,indent=2),encoding='utf-8')
 print(f'PASS: {len(cases)} instruction cases completed; {sum(c["accepted"] for c in cases)} accepted; saved inputs/results only.')
if __name__=='__main__':main()