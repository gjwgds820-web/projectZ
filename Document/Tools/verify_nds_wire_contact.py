"""Execute native wire AABB, segment predicate, bounds and signed software division.
Only numeric fixtures/results are written; no art or ROM payload is exported.
"""
import argparse, json, random, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_food_animation import AnimationMachine
from native_enclosure_oracle import MASK, signed, ror
STOP=0x0fff0000

class WireArm(AnimationMachine):
 def operand(self,w,pc):
  if w&(1<<25):return ror(w&255,((w>>8)&15)*2)
  v=self.reg(w&15,pc);s=self.r[(w>>8)&15]&255 if w&16 else (w>>7)&31;t=(w>>5)&3
  if w&16 and s==0:return v
  if t==0:return (v<<s)&MASK
  if t==1:return v>>(s or 32)
  if t==2:return (signed(v)>>(s or 32))&MASK
  if not s:return ((int(self.c)<<31)|(v>>1))&MASK
  return ror(v,s%32)
 def execute(self,stops):
  count=0
  while self.r[15] not in stops:
   pc=self.r[15];w=self.rom.u32(pc);self.r[15]=pc+4;count+=1
   assert count<10000,hex(pc)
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
     assert kind==1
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
    rn,rd=(w>>16)&15,(w>>12)&15;off=self.operand(w&~(1<<25),pc) if w&(1<<25) else w&4095
    base=self.reg(rn,pc);a=(base+(off if w&(1<<23) else -off))&MASK
    if not(w&(1<<24)):a=base
    size=1 if w&(1<<22) else 4
    if w&(1<<20):self.r[rd]=self.load(a,size)
    else:self.store(a,self.r[rd],size)
    if w&(1<<21) or not(w&(1<<24)):self.r[rn]=(base+(off if w&(1<<23) else -off))&MASK
   elif w&0x0c000000==0:
    op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc);rd=(w>>12)&15;carry=int(self.c)
    if op==13:value=b
    elif op==15:value=(~b)&MASK
    elif op in (2,10):value=(a-b)&MASK
    elif op==3:a,b=b,a;value=(a-b)&MASK
    elif op==4:value=(a+b)&MASK
    elif op==5:value=(a+b+carry)&MASK
    elif op==6:value=(a-b-(1-carry))&MASK
    elif op==8:value=a&b
    elif op==0:value=a&b
    elif op==1:value=a^b
    elif op==12:value=a|b
    else:raise ValueError('ALU '+hex(pc)+' '+hex(w))
    if op in (8,10) or w&(1<<20):
     if op in (2,3,4,10):self.flags(a,b,value,op!=4)
     elif op==6:
      self.n=bool(value&0x80000000);self.z=value==0;self.c=a>=b+1-carry
      self.v=not(-0x80000000<=signed(a)-signed(b)-(1-carry)<=0x7fffffff)
     elif op==5:
      self.n=bool(value&0x80000000);self.z=value==0;self.c=a+b+carry>MASK
      self.v=not(-0x80000000<=signed(a)+signed(b)+carry<=0x7fffffff)
     else:self.n=bool(value&0x80000000);self.z=value==0
    if op not in (8,10):self.r[rd]=value
   else:raise ValueError('instruction '+hex(pc)+' '+hex(w))
  self.steps+=count
 def invoke(self,entry,args):
  self.r=[0]*16;self.r[13]=0x030f0000;self.r[14]=STOP;self.r[15]=entry
  for i,value in enumerate(args):
   if i<4:self.r[i]=value&MASK
   else:self.store(self.r[13]+(i-4)*4,value)
  self.n=self.z=self.c=self.v=False;self.execute({STOP});return signed(self.r[0])

def segment(rom,coords):
 m=WireArm(rom);result=m.invoke(0x02065F50,coords)
 return result,m.steps

def contact(rom,actor,subtype,slots):
 m=WireArm(rom);ctrl,pool,pos=0x03010000,0x03011000,0x03012000
 m.store(ctrl+0x30,pool);m.store(ctrl+0x3c,subtype)
 for index,s in enumerate(slots):
  slot=pool+index*36;sprite=0x03014000+index*0x1000
  ax,ay,bx,by,active=s;m.store(slot,sprite);m.store(slot+0x20,5 if active else 1)
  for offset,value in ((0x24,ax),(0x28,ay),(0x1cc,bx),(0x1d0,by)):m.store(sprite+offset,value)
  # Execute original bounds setup as well; no substitute AABB builder.
  m.invoke(0x021268c4,[ctrl,slot])
 x,y,width,height=actor;m.store(pos,x);m.store(pos+4,y)
 result=m.invoke(0x02126c4c,[ctrl,pos,width,height])
 return result,m.steps

def main():
 ap=argparse.ArgumentParser();ap.add_argument('--rom',default=r'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds');ap.add_argument('--out',default='Document/Validation/Nds_Wire_Contact_2026-11-26.json');args=ap.parse_args()
 rom=NdsRom(args.rom);rng=random.Random(2026112607);segment_cases=[];contact_cases=[];steps=0
 # Verify actual native signed division first, including Int32 boundary behavior.
 divisions=[]
 for x,y in [(a,b) for a in (-2147483648,-100,-1,0,1,100,2147483647) for b in (-2147483648,-100,-1,1,100,2147483647)]+[(rng.randint(-2147483648,2147483647),rng.choice((-1,1))*rng.randint(1,2147483647)) for _ in range(1000)]:
  m=WireArm(rom);actual=m.invoke(0x0202a9f4,[x,y]);expected=abs(x)//abs(y)
  if (x<0)!=(y<0):expected=-expected
  expected=signed(expected&MASK);assert actual==expected,(x,y,actual,expected)
  steps+=m.steps;divisions.append([x,y,actual])
 inputs=[[-10,0,10,0,0,-10,0,10],[-10,0,10,0,10,0,20,0],[-10,0,10,0,11,0,20,0],[0,0,0,0,0,0,0,0],[0,0,3,1,2,0,4,0]]
 values=(-1,0,1,2)
 for ax in values:
  for ay in values:
   for bx in values:
    for by in values:inputs.append([ax,ay,bx,by,-1,0,1,0])
 for n in range(4500):
  limit=100 if n<3500 else 100000
  c=[rng.randint(-limit,limit) for _ in range(8)]
  if n%7==0:c[5]=c[7]
  if n%11==0:c[2:4]=c[:2]
  inputs.append(c)
 for c in inputs:
  result,n=segment(rom,c);steps+=n;segment_cases.append({'Coordinates':c,'Result':bool(result)})
 inputs=[]
 Q=4096
 for subtype in range(6):
  for active0,active1 in ((False,False),(False,True),(True,False),(True,True)):
   for x in (-17,-16,-15,-8,0,8,15,16,17):
    for y in (-1,0,1,7,8,15,16,17):
     for frac in (-1,0,1):
      inputs.append(([x*Q+frac,y*Q+frac,32*Q,32*Q],subtype,[[-8*Q,-8*Q,8*Q,8*Q,active0],[-2*Q,0,2*Q,16*Q,active1]]))
 for n in range(3000):
  subtype=rng.randrange(6);actor=[rng.randrange(-30*Q,30*Q),rng.randrange(-30*Q,30*Q),rng.randrange(0,64*Q),rng.randrange(0,64*Q)]
  slots=[[rng.randrange(-30*Q,30*Q) for _ in range(4)]+[bool(rng.randrange(2))] for _ in range(2)]
  if n%3==0:slots[0][3]=slots[0][1]
  if n%5==0:slots[1][2:4]=slots[1][:2]
  inputs.append((actor,subtype,slots))
 for actor,subtype,slots in inputs:
  result,n=contact(rom,actor,subtype,slots);steps+=n
  contact_cases.append({'Actor':actor,'Subtype':subtype,'Slots':slots,'Result':result})
 data={'Status':'PASS','RomSha256':rom.sha256,'Scope':'Original contact, bounds setup, segment predicate and signed software division execute actual ARM; fixture actor sprite W/H and two slots. No Unity/world mapping, original animation-cell selection, placement validity, or movement-response claim.','OriginalArmInstructions':steps,'DivisionCases':divisions,'SegmentCases':segment_cases,'ContactCases':contact_cases}
 path=Path(args.out);path.write_text(json.dumps(data,separators=(',',':'))+'\n',encoding='utf-8')
 print(json.dumps({'Status':'PASS','DivisionCases':len(divisions),'SegmentCases':len(segment_cases),'ContactCases':len(contact_cases),'Instructions':steps,'Output':str(path)}))

if __name__=='__main__':main()