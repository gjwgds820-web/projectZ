"""Original light/decoy transition functions and SDK normalize/animation boundary oracle.
Environment stock/input/map/mine callbacks are supplied fixtures, not a full game run.
Only numeric results are exported; ROM remains in place.
"""
import sys,json,struct,math,argparse,random
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm,MASK,STOP,signed
from verify_nds_food_animation import AnimationMachine
CTRL,STACK=0x03020000,0x030f0000
class SupportArm(Arm):
 def __init__(self,rom,raw=0):
  self.rom=rom;self.mem={};self.r=[0]*16;self.n=self.z=self.c=self.v=False
  self.events=[];self.frame=0;self.raw=raw;self.random_count=0;self.enabled=True
  self.mine=False;self.blocked=False;self.mine_calls=0;self.map_calls=0
  self.sequence=0;self.anim_age=0;self.anim=None
  # Saved inventory fixture. The actual movement entry decrements this ushort.
  self.write(rom.u32(0x212b66c),0x03080000);self.write(0x03080004,0x03081000)
  self.write(0x03081000+0xa6c,999);self.write(0x03081000+0xa70,999)
  self.write(CTRL+0x1f4,0)
 def read(self,a):
  if a==0x040002a0 or a==0x040002a4:
   numerator=self.mem.get(0x04000290,0)|(self.mem.get(0x04000294,0)<<32)
   divisor=self.mem.get(0x04000298,0)|(self.mem.get(0x0400029c,0)<<32)
   q=numerator//divisor if divisor else (1<<64)-1
   return (q>>(32 if a==0x040002a4 else 0))&MASK
  if a==0x040002b4:
   return math.isqrt(self.mem.get(0x040002b8,0)|(self.mem.get(0x040002bc,0)<<32))
  if a in self.mem:return self.mem[a]
  if 0x02000000<=a<0x02400000:
   try:return self.rom.u32(a)
   except ValueError:return 0
  return 0
 def raw_value(self):
  value=(self.raw+self.random_count*17)%103;self.random_count+=1;return value
 def setup_animation(self,seq):
  self.sequence=seq;self.anim_age=0;self.write(CTRL+0xac,1)
  if seq!=1:self.anim=None;return
  a=AnimationMachine(self.rom);c,q,f=0x03010000,0x03011000,0x03012000
  for off,v in ((0,f),(4,f),(12,1),(20,4096),(28,q)):a.store(c+off,v)
  a.store(q,2,2);a.store(q+2,0,2);a.store(q+8,1);a.store(q+12,f)
  a.store(f+4,15,2);a.store(f+12,15,2);self.anim=a
 def call(self,a):
  if a in (0x02002a74,0x02002920,0x020028ec):self.r[15]=a
  elif a==0x02042668:self.r[0]=self.raw_value()
  elif a==0x0211f10c:self.r[0]=int(self.enabled)
  elif a==0x02046d98:self.setup_animation(self.r[1])
  elif a==0x02046760:pass # sprite animation speed flag; timing already nativeQ12=4096
  elif a==0x02065938:self.events.append([self.frame,self.r[1],signed(self.read(self.r[2])),signed(self.read(self.r[3]))])
  elif a in (0x0202a9f4,0x0202ac00):
   x,y=signed(self.r[0]),signed(self.r[1]);q=abs(x)//abs(y)
   if (x<0)!=(y<0):q=-q
   self.r[0]=q&MASK;self.r[1]=(x-q*y)&MASK
  elif a==0x0212b0d4:self.mine_calls+=1;self.r[0]=int(self.mine)
  elif a==0x0207bd60:self.map_calls+=1;self.r[0]=int(self.blocked)
  else:raise AssertionError('Unmodeled call '+hex(a))
 def execute(self,start=0x0212b688,stop=STOP):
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
    assert w&(1<<24) and kind in (1,2,3)
    a=self.reg(rn,pc)+(off if w&(1<<23) else -off);shift=(a&3)*8
    if w&(1<<20):
     width=8 if kind==2 else 16
     v=(self.read(a&~3)>>shift)&((1<<width)-1)
     self.r[rd]=(v if kind==1 or v<(1<<(width-1)) else v-(1<<width))&MASK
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
 def invoke(self,addr):
  self.execute(addr);return signed(self.r[0])
 def place_light(self):
  self.state=1;self.invoke(0x021278d8)
 def place_decoy(self,x=0,y=0):
  self.state=1;self.write(CTRL+0x54,x);self.write(CTRL+0x58,y);self.invoke(0x0212b394)
 def tick_light(self):
  self.frame+=1
  if self.state and self.invoke(0x0212780c)==0:self.state=0;self.invoke(0x021277e8)
 def tick_decoy(self,aim=None,viewport=(0,0)):
  self.frame+=1
  self.write(0x0210dc98,0x10000 if aim else 0)
  self.write(self.rom.u32(0x212b384),viewport[0]);self.write(self.rom.u32(0x212b388),viewport[1])
  if aim:self.write(self.rom.u32(0x212b390),(aim[0]&65535)|((aim[1]&65535)<<16))
  if self.state==1:
   if self.invoke(0x0212b208)==2:
    self.invoke(0x0212b3c8);self.invoke(0x0212b58c);self.state=2
  elif self.state==2:
   if self.invoke(0x0212b43c)==3:self.invoke(0x0212b754);self.state=3
  elif self.state==3:
   if self.invoke(0x0212b688)==0:self.invoke(0x0212b1e0);self.state=0
  if self.read(CTRL+0x1d8) and self.anim is not None:
   self.anim.call(0x0202d61c,0x03010000,4096)
   if self.anim_age<30:self.anim_age+=1
   self.write(CTRL+0xac,self.anim.load(0x0301000c))
 def snapshot(self):
  return dict(state=self.state,counter=self.read(CTRL+16)&65535,threshold=(self.read(CTRL+12)>>16)&255,
   x=signed(self.read(CTRL+0x54)),y=signed(self.read(CTRL+0x58)),dx=signed(self.read(CTRL+0x1e0)),dy=signed(self.read(CTRL+0x1e4)),
   visible=bool(self.read(CTRL+0x1d8)),phase=(self.read(CTRL+12)>>16)&255,period=self.read(CTRL+0x1f0)&65535,
   animationAge=self.anim_age,lifetime=signed(self.read(CTRL+0x108)),randomCount=self.random_count,
   stock=self.read(0x03081000+0xa6c)&65535)

def main(rompath,out):
 rom=NdsRom(rompath);metadata={}
 for name in ('decoy','decoy2'):
  d=rom.file('common/e002_hunt_'+name+'.nanr');b=24
  n,nf,so,fo,co=struct.unpack_from('<HHIII',d,b);k,loop,typ,mode,o=struct.unpack_from('<HHIII',d,b+so+16)
  durations=[struct.unpack_from('<H',d,b+fo+o+j*8+4)[0] for j in range(k)]
  assert durations==[15,15] and mode==1;metadata[name]=dict(durations=durations,mode=mode)
 scenarios=[]
 for raw in (0,1,50,99,102):
  for enabled in ('none','all','alternating'):
   m=SupportArm(rom,raw);m.place_light();frames=[]
   for t in range(4865):
    m.enabled=enabled=='all' or enabled=='alternating' and t%2==0;m.tick_light();frames.append(m.snapshot())
   scenarios.append(dict(kind='light',raw=raw,enabled=enabled,frames=frames,events=m.events))
 for raw in (0,1,50,99,102):
  for commit in (1,180,181,0):
   for collide in (2,62,500):
    m=SupportArm(rom,raw);m.place_decoy();frames=[]
    for t in range(1,700):
     m.blocked=t==collide;m.tick_decoy((100,50) if t==commit else None);frames.append(m.snapshot())
    scenarios.append(dict(kind='decoy',raw=raw,commit=commit,collide=collide,frames=frames,events=m.events))
 vectors=[];rng=random.Random(526)
 for x,y in [(0,0),(4096,0),(-4096,0),(0,4096),(0,-4096),(1,1),(-1,-1)]+[(rng.randrange(-512*4096,512*4096),rng.randrange(-384*4096,384*4096)) for _ in range(1000)]:
  m=SupportArm(rom)
  # Execute original preview normalization from user-input path, with exactQ12 delta fixture.
  if x or y:
   m.write(CTRL,x);m.write(CTRL+4,y);m.write(CTRL+8,0);m.r[1]=CTRL;m.execute(0x02002a74)
   nx,ny=signed(m.read(CTRL)),signed(m.read(CTRL+4))
  else:nx=ny=0
  m.write(CTRL+0x1e0,nx);m.write(CTRL+0x1e4,ny);m.invoke(0x0212b3c8)
  vectors.append([x,y,signed(m.read(CTRL+0x1e0)),signed(m.read(CTRL+0x1e4))])
 report=dict(passed=True,romSha256=rom.sha256,scope='Original light/decoy transition and entry ARM plus actual SDK once-animation/normalize; input, map, mine, stock and divide/sqrt hardware are fixture/modeled dependencies, not full game execution.',metadata=metadata,scenarios=scenarios,normalization=vectors,frameCases=sum(len(s['frames']) for s in scenarios))
 out.write_text(json.dumps(report,separators=(',',':')),encoding='utf-8');print('PASS',report['frameCases'],'ARM supportframes;',len(vectors),'normalize vectors')
 first=scenarios[15];print('decoy first case firstfree',next((i+1 for i,f in enumerate(first['frames']) if f['state']==0),None))
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('--output',type=Path,default=Path('Document/Validation/Nds_Support_Lure_Controller_2026-11-26.json'));a=p.parse_args();main(a.rom,a.output)
