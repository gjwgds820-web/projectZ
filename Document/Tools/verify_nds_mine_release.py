"""Actual mine cleanup/allocation ARM branches; no visual approximations or runtime edits."""
import argparse,json,struct,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from verify_nds_food_animation import AnimationMachine,STOP

def release(rom,live,animationsFinished,count=10):
 m=AnimationMachine(rom);controller,slot=0x03010000,0x03011000
 m.r[4]=slot;m.r[9]=controller;m.r[15]=0x02128494
 m.store(controller+0x34,count);m.store(slot+0xf4,8)
 base=0x03020000;index=0
 for off,total,stride in ((0xd8,5,216),(0xdc,3,216),(0xe0,20,228)):
  m.store(slot+off,base)
  for j in range(total):
   m.store(base+j*stride+0xd4,1 if index in live else 0)
   m.store(base+j*stride+0x7c,0 if index in animationsFinished else 1)
   index+=1
  base+=0x10000
 m.execute({0x021285b0})
 return [m.load(slot+0xf4),m.load(controller+0x34)]

def allocation(rom,states,count,stock=1):
 m=AnimationMachine(rom);controller,pool,inventory=0x03010000,0x03011000,0x03014000
 m.store(controller+0x30,pool);m.store(controller+0x34,count);m.store(controller+0x44,inventory);m.store(inventory,stock,2)
 for i,state in enumerate(states):m.store(pool+i*248+0xf4,state)
 m.r[0]=controller;m.r[1]=0;m.r[2]=0;m.r[13]=0x030f0000;m.r[14]=STOP;m.r[15]=0x021285f4
 m.execute({STOP,0x0212864c})
 return m.r[2] if m.r[15]==0x0212864c else -1

def main(path,output):
 rom=NdsRom(path);releasecases=[]
 for count in (1,9,10):
  for live in ([],list(range(28)))+tuple([i] for i in range(28)):
   for finished in ([],live):
    result=release(rom,live,finished,count)
    freed=all(i in finished for i in live)
    assert result==[1 if freed else 8,count-1 if freed else count]
    releasecases.append(dict(activeCount=count,live=live,finished=finished,state=result[0],remainingCount=result[1]))
 alloccases=[]
 for free in range(10):
  states=[3]*10;states[free]=1
  for count in (9,10):
   for stock in (0,1):
    value=allocation(rom,states,count,stock)
    assert value==(free if count<10 and stock else -1)
    alloccases.append([free,count,stock,value])
 states=[3]*10;states[0]=8
 assert allocation(rom,states,9)==-1
 metadata=[]
 for stem in ('smallmine','hugemine'):
  d=rom.file('common/e002_hunt_'+stem+'.nanr');bank=0x18
  nseq,nframes,so,fo,co=struct.unpack_from('<HHIII',d,bank)
  entries=[]
  for seq in range(nseq):
   n,start,kind,mode,offset=struct.unpack_from('<HHIII',d,bank+so+seq*16)
   duration=[struct.unpack_from('<H',d,bank+fo+offset+i*8+4)[0] for i in range(n)]
   entries.append(dict(sequence=seq,durations=duration,loopStart=start,playMode=mode))
  metadata.append(dict(resource=stem,sequences=entries))
 out=dict(romSha256=rom.sha256,passed=True,releaseCases=releasecases,allocationCases=alloccases,cleanupStateRejected=True,numericAnimationMetadata=metadata,
 scope='Actual mine state8 all28-particle reclamation and stock/capacity/free-state allocation branches. Particle completion flags are fixture inputs. Full FSM/SDK time-to-release and concurrent shared-counter order belong to the independent MineController oracle.',
 anchors=dict(release='0x02128494..0x021285AC',allocation='0x021285F4..0x02128648',state7Counter='0x02128468..0x02128490'))
 Path(output).write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8');print('PASS mine cleanup',len(releasecases),'allocation',len(alloccases)+1,'actual ARM branch cases')
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('output');a=p.parse_args();main(a.rom,a.output)