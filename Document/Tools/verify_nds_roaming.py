"""Original YDIK RNG/roaming branches with a bounded ARM instruction interpreter.
No copied ROM payload; outputs input/result vectors and provenance only.
"""
import argparse, json, sys, struct, math
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm, MASK, signed
STOP=0x0fff0000
class Machine(Arm):
 def __init__(self,rom):
  super().__init__(rom,[],0)
  self.calls=0
 def read(self,a):
  if a in self.mem:return self.mem[a]
  if 0x02000000<=a<0x02400000:return self.rom.u32(a)
  return 0
 def call(self,entry,r0=0,r1=0,stop=None):
  self.r=[0]*16;self.r[0]=r0;self.r[1]=r1;self.r[13]=0x03020000;self.r[14]=STOP;self.r[15]=entry
  self.n=self.z=self.c=self.v=False
  self.execute(stop or {STOP})
  return signed(self.r[0])
 def execute(self,stops):
  steps=0
  while self.r[15] not in stops:
   pc=self.r[15];w=self.rom.u32(pc);self.r[15]=pc+4;steps+=1
   if steps>200000:raise ValueError('instruction budget '+hex(pc))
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
    v=a*b
    if w&(1<<21):v+=(self.r[hi]<<32)|self.r[lo]
    self.r[lo],self.r[hi]=v&MASK,(v>>32)&MASK
   elif w&0x0fc000f0==0x00000090:
    v=self.r[w&15]*self.r[(w>>8)&15]
    if w&(1<<21):v+=self.r[(w>>12)&15]
    self.r[(w>>16)&15]=v&MASK
   elif w&0x0e000000==0x08000000:
    rn=(w>>16)&15;regs=[i for i in range(16) if w&(1<<i)];base=self.r[rn]
    up,pre,load=bool(w&(1<<23)),bool(w&(1<<24)),bool(w&(1<<20))
    a=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
    for n in regs:
     if load:self.r[n]=self.read(a)
     else:self.write(a,self.r[n])
     a+=4
    if w&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
   elif w&0x0c000000==0x04000000:
    rn,rd=(w>>16)&15,(w>>12)&15
    offset=self.operand(w&~(1<<25),pc) if w&(1<<25) else w&4095
    a=(self.reg(rn,pc)+(offset if w&(1<<23) else -offset))&MASK
    assert w&(1<<24) and not w&(1<<21)
    if w&(1<<20):self.r[rd]=self.read(a)&(255 if w&(1<<22) else MASK)
    else:
     assert not w&(1<<22);self.write(a,self.r[rd])
   elif w&0x0c000000==0:
    op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc);rd=(w>>12)&15
    if op==13:v=b
    elif op==15:v=(~b)&MASK
    elif op in (2,10):v=(a-b)&MASK
    elif op==3:a,b=b,a;v=(a-b)&MASK
    elif op==4:v=(a+b)&MASK
    elif op==0:v=a&b
    elif op==12:v=a|b
    else:raise ValueError('ALU '+hex(pc)+' '+hex(w))
    if op==10 or w&(1<<20):
     if op in (2,3,4,10):self.flags(a,b,v,op!=4)
     else:self.n=bool(v&0x80000000);self.z=v==0
    if op!=10:self.r[rd]=v
   else:raise ValueError('instruction '+hex(pc)+' '+hex(w))
  self.calls+=steps

def main():
 ap=argparse.ArgumentParser();ap.add_argument('rom');ap.add_argument('output');args=ap.parse_args();r=NdsRom(args.rom)
 sequences=[]
 for seed in (1,111,173,20261126,123456789):
  m=Machine(r);m.call(0x020426d4,seed)
  steps=[]
  for i in range(1500):
   if i%3:
    stream=(0,178,179,183,177,166,216)[i%7];value=m.call(0x02042668,stream);steps.append([stream,0,value])
   else:
    limit=(10,20,100,300,32767)[i%5];value=m.call(0x0210eb84,0,limit);steps.append([-1,limit,value])
  sequences.append(dict(seed=seed,draws=steps))
 # Original raw-to-scaled wrapper for every possible source value. Set the selected
 # stream's offset so the next original table operation returns the controlled raw.
 scaled=[]
 for raw in range(103):
  for limit in (1,5,10,20,50,100,300,32767):
   m=Machine(r);cursors=r.u32(0x020bc8d0);offsets=r.u32(0x020bc8d4);first=r.u32(0x020bc8d8)
   for stream in (0,178,179):m.write(cursors+stream*4,0);m.write(offsets+stream*4,(103-first+(0 if stream==0 else raw))%103)
   result=m.call(0x0210eb84,0,limit)
   assert result==raw*(limit-1)//102
   scaled.append([raw,limit,result])
 # Mode selection's final ARM instructions (0x021130A0..BC); destinations/social
 # selection are external to this slice and are explicitly supplied as slowFlag.
 modes=[]
 for slow in (0,1,2):
  for drowsy in (0,1,2):
   m=Machine(r);actor=0x03000000;parent=0x03001000;stack=0x03020000
   m.r[4]=actor;m.r[13]=stack;m.r[15]=0x021130a0
   m.write(stack+4,slow);m.write(actor+0x30,parent);m.write(parent+0x10c,drowsy)
   m.execute({0x021130c0});result=m.r[0]
   assert result==(3 if slow==0 and drowsy==0 else 2);modes.append([slow,drowsy,result])
 food=[]
 for maximum in (1,6,8,10,14,18,255):
  for fullness in range(maximum+2):
   m=Machine(r);actor=0x03000000;species=0x03001000;data=0x03002000
   m.r[4]=actor;m.r[15]=0x02112c30
   m.write(actor+0x38,species);m.write(actor+0x34,data);m.write(species+0x1c,maximum);m.write(data+8,fullness)
   m.execute({0x02112c4c});value=m.r[0]
   assert value==(3 if fullness<=maximum//4 else 2);food.append([fullness,maximum,value])
 decisions=[]
 for raw in range(103):
  roll=raw*32766//102
  m=Machine(r);m.r[0]=roll;m.r[15]=0x2112cbc;m.execute({0x2112cdc,0x21130c4});gate=m.r[15]==0x2112cdc
  m=Machine(r);m.r[0]=roll;m.r[13]=0x03020000;m.r[15]=0x2112cf0;m.execute({0x2112d14});slow=m.read(0x03020004)!=0
  m=Machine(r);m.r[0]=roll;m.r[15]=0x2112de4;m.execute({0x2112e10,0x2112e9c,0x2113010});kind={0x2112e10:0,0x2112e9c:1,0x2113010:2}[m.r[15]]
  assert gate==(roll%50==0) and slow==(roll%5!=0) and kind==roll%3
  decisions.append([roll,gate,slow,kind])
 fatigue=[]
 for maximum in (360,2520,3960,6120,7920):
  for value in (0,maximum//2,9*(maximum//10)-1,9*(maximum//10),maximum):
   m=Machine(r);actor=0x03000000;parent=0x03001000;data=0x03002000;m.r[4]=actor;m.r[15]=0x2113738
   m.write(actor+0x30,parent);m.write(actor+0x34,data);m.write(parent+0x51c,maximum);m.write(data+0xc,value)
   m.execute({0x2113764,0x2113774});leave=m.r[15]==0x2113764
   assert leave==(value>=9*(maximum//10));fatigue.append([maximum,value,leave])
 trig=[];base=r.u32(0x21130f0)
 for degree in range(360):
  index=(degree*65535//360)>>4
  sin,cos=struct.unpack('<hh',r.read(base+4*index,4))
  assert (sin,cos)==(round(math.sin(index*math.tau/4096)*4096),round(math.cos(index*math.tau/4096)*4096))
  trig.append([degree,cos,sin])
 out=dict(romSha256=r.sha256,scope='Actual RNG, idle gate/slow flag/destination kind, food threshold and fast-fatigue branch instructions; original trig entries. No whole AI or hardware execution.',sequences=sequences,scaled=scaled,modes=modes,food=food,decisions=decisions,fastFatigue=fatigue,trig=trig)
 Path(args.output).write_text(json.dumps(out,separators=(',',':')),encoding='utf-8')
 print('PASS',sum(len(x['draws']) for x in sequences)+len(scaled)+len(modes)+len(food)+len(decisions)*3+len(fatigue)+len(trig),'original RNG/mode/destination cases; '+args.output)
if __name__=='__main__':main()
