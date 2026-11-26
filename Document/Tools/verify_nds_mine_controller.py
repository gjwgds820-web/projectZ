"""Run the original full ten-slot mine FSM with native shared counter.
NANR animation duration is read from both mine resources and checked through original SDK ARM.
Graphics movement/audio/RNG callbacks are modeled; this is not a full game/hardware run.
"""
import sys,json,argparse,random,struct
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm
from verify_nds_bomb_controller import BombArm,CTRL,POOL
class MineArm(BombArm):
 def __init__(self,rom):
  Arm.__init__(self,rom,[],0);self.events=[];self.fx={};self.frame=0;self.types=[0]*10
  self.write(CTRL+0x30,POOL);self.write(CTRL+0x34,0);self.write(CTRL+16,0)
  for i in range(10):
   slot=POOL+i*248;self.write(slot+0xf4,1)
   for offset,count,stride,g in ((0xd8,5,216,0),(0xdc,3,216,1),(0xe0,20,228,2)):
    base=0x03100000+i*0x10000+g*0x2000;self.write(slot+offset,base)
    for j in range(count):self.fx[base+j*stride]=[0,1];self.write(base+j*stride+0x7c,1)
 def call(self,a):
  if a==0x02065938:self.events.append([self.frame,(self.r[4]-POOL)//248,self.r[1]])
  else:super().call(a)
 def place(self,kind):
  for i in range(10):
   s=POOL+i*248
   if self.read(s+0xf4)!=1:continue
   self.types[i]=kind;self.write(s+0xf4,2);self.write(CTRL+16,0);self.write(CTRL+0x34,self.read(CTRL+0x34)+1)
   for offset,count,stride in ((0xd8,5,216),(0xdc,3,216),(0xe0,20,228)):
    for j in range(count):
     a=self.read(s+offset)+j*stride;self.fx[a]=[0,1];self.write(a+0x7c,1);self.write(a+0xd4,0)
   self.write(s+0xf0,1);return i
  return -1
 def trigger(self,i):
  if not 0<=i<10 or self.read(POOL+i*248+0xf4)!=3:return False
  self.write(POOL+i*248+0xf4,4);return True
 def tick(self):
  self.frame+=1;before=[self.read(POOL+i*248+0xf4) for i in range(10)]
  if self.read(CTRL+0x34)>0:self.execute(0x02127fdc)
  for i in range(10):
   s=POOL+i*248
   if before[i]>1 and self.read(s+0xf4)==1:self.events.append([self.frame,i,0])
   for offset,count,stride,flag in ((0xd8,5,216,0xe8),(0xdc,3,216,0xe8),(0xe0,20,228,0xec)):
    if not self.read(s+flag):continue
    for j in range(count):
     a=self.read(s+offset)+j*stride
     if not self.read(a+0xd4):continue
     if self.fx[a][1]:
      self.fx[a][0]+=1
      if self.fx[a][0]>=36:self.fx[a][1]=0;self.write(a+0x7c,0)
 def snapshot(self):return dict(counter=self.read(CTRL+16)&65535,states=[self.read(POOL+i*248+0xf4) for i in range(10)],activeCount=self.read(CTRL+0x34))
def main(rompath,out):
 rom=NdsRom(rompath);metadata={};checks=0
 for name in ('smallmine','hugemine'):
  d=rom.file('common/e002_hunt_'+name+'.nanr');b=24;n,nf,so,fo,co=struct.unpack_from('<HHIII',d,b);seq=[]
  for i in range(n):
   k,loop,typ,mode,o=struct.unpack_from('<HHIII',d,b+so+i*16)
   durations=[struct.unpack_from('<H',d,b+fo+o+j*8+4)[0] for j in range(k)]
   seq.append(dict(index=i,loop=loop,mode=mode,durations=durations))
  assert all(s['mode']==1 and s['durations']==[5,5,6,6,7,7] for s in seq[2:]);metadata[name]=seq
  for s in seq[2:]:
   m=BombArm(rom);sequence,frames=0x03300000,0x03301000
   for off,val in ((0,frames),(4,frames),(8,0),(12,1),(16,0),(20,4096),(24,0),(28,sequence),(32,0)):m.write(CTRL+off,val)
   m.write(sequence,len(s['durations']));m.write(sequence+8,1);m.write(sequence+12,frames)
   for j,duration in enumerate(s['durations']):m.write(frames+j*8+4,duration)
   for tick in range(1,80):
    m.r[1]=4096;m.execute(0x0202d61c);assert bool(m.read(CTRL+12))==(tick<36);checks+=1
 schedules=[([[0,0]],[[1,0]]),([[0,1]],[[1,0]]),([[0,0],[0,0]],[[1,0],[1,1]]),([[0,0],[0,1]],[[1,0],[11,1]]),([[0,i%2] for i in range(10)],[[1,i] for i in range(10)]),([[0,0],[25,1]],[[1,0],[26,1]])]
 rng=random.Random(261127)
 for _ in range(30):
  p=sorted([[rng.randrange(0,400),rng.randrange(2)] for i in range(16)])
  t=sorted([[rng.randrange(0,500),rng.randrange(10)] for i in range(80)]);schedules.append((p,t))
 scenarios=[]
 for i,(places,triggers) in enumerate(schedules):
  m=MineArm(rom);pr=[];tr=[];frames=[]
  for frame in range(700):
   for when,kind in places:
    if when==frame:pr.append([frame,kind,m.place(kind)])
   for when,slot in triggers:
    if when==frame:tr.append([frame,slot,int(m.trigger(slot))])
   m.tick();frames.append(m.snapshot())
  scenarios.append(dict(schedule=places,triggerSchedule=triggers,placements=pr,triggers=tr,frames=frames,events=m.events))
  if i<6:print('Scenario',i,'events',m.events)
 report=dict(passed=True,romSha256=rom.sha256,controller='0x02127FDC..0x021285CC',scope='Actual full ten-slot mine FSM ARM; placement/trigger flags supplied per independently inspected routines. Graphics callbacks modeled; SDK once-animation boundaries executed. Released event0 is observed pool transition, not an original broadcast. Not hardware/full game execution.',metadata=metadata,animationTickArmAssertions=checks,scenarios=scenarios,frameCases=sum(len(s['frames']) for s in scenarios))
 out.write_text(json.dumps(report,separators=(',',':')),encoding='utf-8');print('PASS',report['frameCases'],'mine controller ARM frames;',checks,'SDK animation assertions')
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('--output',type=Path,default=Path('Document/Validation/Nds_Mine_Controller_2026-11-26.json'));a=p.parse_args();main(a.rom,a.output)
