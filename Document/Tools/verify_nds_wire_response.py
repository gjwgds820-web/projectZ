"""Original Normal-wire response and movement branch oracle.
SDK ARM executes; DS divide/square-root peripheral results are modeled integers.
"""
import argparse,json,math,random,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_wire_contact import WireArm,STOP
from native_enclosure_oracle import MASK,signed

class ResponseArm(WireArm):
 def load(self,a,size=4):
  if a in (0x040002a0,0x040002a4):
   n=super().load(0x04000290)|(super().load(0x04000294)<<32)
   d=super().load(0x04000298)|(super().load(0x0400029c)<<32)
   if n&(1<<63):n-=1<<64
   if d&(1<<63):d-=1<<64
   q=abs(n)//abs(d) if d else -1
   if d and (n<0)!=(d<0):q=-q
   return (q>>(32 if a==0x040002a4 else 0))&MASK
  if a==0x040002b4:
   n=super().load(0x040002b8)|(super().load(0x040002bc)<<32)
   return math.isqrt(n)&MASK
  return super().load(a,size)

def response(rom,c):
 m=ResponseArm(rom);controller,slots,sprite,point,result=range(0x03010000,0x03015000,0x1000)
 m.store(controller+0x30,slots);m.store(slots,sprite)
 for offset,value in zip((0x24,0x28,0x1cc,0x1d0),c[:4]):m.store(sprite+offset,value)
 m.store(point,c[4]);m.store(point+4,c[5])
 m.invoke(0x02126d48,[controller,0,point,result])
 return [signed(m.load(result)),signed(m.load(result+4))],m.steps

def movement(rom,current,direction,state,hp):
 m=ResponseArm(rom);actor,sprite,parent=0x03010000,0x03011000,0x03012000;stack=0x030f0000
 m.store(actor+0x40,sprite);m.store(actor+0x30,parent);m.store(actor+8,state,1);m.store(parent+0x4e8,hp)
 m.store(sprite+0x24,current[0]);m.store(sprite+0x28,current[1])
 m.store(stack+12,direction[0]);m.store(stack+16,direction[1]);m.store(stack+20,0)
 m.store(stack+116,STOP);m.r[4]=actor;m.r[13]=stack;m.r[15]=0x021118ac
 m.execute({STOP,0x02043388})
 enters=m.r[15]==0x02043388
 if enters:assert m.r[0]==actor and m.r[1]==3
 dest=[signed(m.load(actor+0x48)),signed(m.load(actor+0x4c))]
 assert [signed(m.load(sprite+0x24)),signed(m.load(sprite+0x28))]==current
 return dest,enters,m.steps

def main():
 ap=argparse.ArgumentParser();ap.add_argument('--rom',default=r'C:\Users\PC1\Desktop\3150 Digimon Championship (KS).nds');args=ap.parse_args();rom=NdsRom(args.rom);rng=random.Random(2026112610)
 Q=4096;inputs=[]
 for length in (0,1,8,32,64,128):
  for x,y in ((0,0),(1,0),(-1,0),(0,1),(0,-1),(1,1),(-1,1)):
   for d in (-32,-16,-1,0,1,16,32):
    inputs.append([0,0,x*length*Q,y*length*Q,d*Q,d*Q//2])
 for n in range(3000):
  x,y=rng.randint(-500*Q,500*Q),rng.randint(-500*Q,500*Q)
  inputs.append([x,y,x+rng.randint(-128*Q,128*Q),y+rng.randint(-128*Q,128*Q),x+rng.randint(-64*Q,64*Q),y+rng.randint(-64*Q,64*Q)])
 vectors=[];steps=0
 for c in inputs:
  result,n=response(rom,c);steps+=n;vectors.append({'Input':c,'Direction':result})
 branches=[]
 for direction in ([0,0],[4096,0],[-4096,0],[2896,2896],[1,-1],[0x7fffffff,-0x80000000]):
  for current in ([0,0],[12*Q,-2*Q],[0x7fffffff,-0x80000000]):
   for state in (1,2,3,5,8,11,13,19):
    for hp in (-1,0,1,240):
     dest,enters,n=movement(rom,current,direction,state,hp);steps+=n
     assert enters==(state!=8 and hp>0)
     expected=[signed((current[i]+(direction[i]<<5))&MASK) for i in range(2)]
     assert dest==expected,(current,direction,dest,expected)
     branches.append({'Current':current,'Direction':direction,'State':state,'Hp':hp,'Destination':dest,'EnterFast':enters})
 report={'Status':'PASS','RomSha256':rom.sha256,'Scope':'Original wire response, Q12 vector cross/normalize SDK, and movement response branch. Divide/sqrt peripheral output is modeled with signed64 integer division and uint64 integer square root; no helper return stubs. State3 dispatcher call is observed, not executed. No full movement pathfinding/input or Unity claim.','OriginalArmInstructions':steps,'Vectors':vectors,'MovementBranches':branches}
 path=Path('Document/Validation/Nds_Wire_Response_2026-11-26.json');path.write_text(json.dumps(report,separators=(',',':'))+'\n',encoding='utf-8')
 print(json.dumps({'Status':'PASS','Vectors':len(vectors),'MovementBranches':len(branches),'Instructions':steps,'Output':str(path)}))

if __name__=='__main__':main()