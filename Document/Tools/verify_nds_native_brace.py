"""Original brace handler with actual original seeded RNG calls. No ROM bytes exported."""
import sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from RefugeNativeAudit import RefugeArm,ACTOR,DATA,STACK
from verify_nds_roaming import Machine
class Brace(RefugeArm):
 def __init__(self,rom,seed):
  super().__init__(rom);self.random=Machine(rom);self.random.call(0x020426d4,seed);self.resisting=False;self.draws=[]
  self.write(STACK+4,DATA);self.write(DATA+0x30,ACTOR)
 def observe_call(self,address):
  if address==0x02043594:self.r[0]=int(self.resisting)
  elif address==0x0210eb84:
   limit=self.r[1];value=self.random.call(address,0,limit);self.draws.append([limit,value]);self.r[0]=value
  else:raise ValueError(hex(address))
 def tick(self,distance):
  before=bool(self.read(ACTOR+0x4fc));self.resisting=40<=distance<80 or distance>=80 and before;self.draws=[]
  self.run_range(0x02114274,0x02114330)
  counter=self.read(DATA+0x1b0);after=bool(self.read(ACTOR+0x4fc));half=bool(self.read(DATA+0x58))
  assert after==(counter>0) and half==self.resisting
  return dict(distance=distance,before=before,after=after,counter=counter,resisting=self.resisting,half=half,
              draws=[dict(limit=a,value=b) for a,b in self.draws])
def main():
 r=NdsRom(sys.argv[1]);sequences=[]
 for seed in (1,3,7,111,173,20261126):
  b=Brace(r,seed);frames=[]
  for i in range(600):
   distance=60 if i%200<100 else 100 if i%200<180 else 20
   frames.append(b.tick(distance))
  sequences.append(dict(seed=seed,frames=frames))
 # Compact actual-grip sequence: ordinary tension until a real RNG brace, strong
 # tension until its timer expires, then one more strong tick starts displacement.
 for seed in range(1,100):
  b=Brace(r,seed);frames=[]
  for i in range(100):
   frame=b.tick(60);frames.append(frame)
   if frame['after']:break
  if not frames[-1]['after'] or len(frames)>25:continue
  while frames[-1]['after']:frames.append(b.tick(100))
  frames.append(b.tick(100));coupled=dict(seed=seed,frames=frames);break
 out=dict(romSha256=r.sha256,scope='Original0x2114274..4330 plus original seed/raw/scaled RNG; event0x13 supplied by tension branch. Rope wear separately uses previously ARM-verified NdsRopeState.',sequences=sequences,coupled=coupled)
 Path(sys.argv[2]).write_text(json.dumps(out,separators=(',',':')),encoding='utf-8')
 print('PASS',sum(len(s['frames']) for s in sequences)+len(coupled['frames']),'native brace frames; coupled seed',coupled['seed'],'frames',len(coupled['frames']))
if __name__=='__main__':main()
