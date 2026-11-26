"""Read-only original YDIK poison timer/RNG audit (no ROM bytes exported).
Executes common-update poison range, actual scaled RNG helper, poison flag setter
and HP subtractor. RNG stream values are supplied; visual event calls are observed.
"""
import argparse,datetime,json,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from RefugeNativeAudit import RefugeArm,ACTOR,DATA
from nds_static import NdsRom
class PoisonArm(RefugeArm):
    def __init__(self,rom,selector,raw,delay=1):
        super().__init__(rom);self.selector=selector;self.raw=raw;self.draws=[];self.damage=[];self.frame=0;self.checkpoints=[];self.history=[];self.duration=(10+raw*49//102)*60
        self.r[4]=DATA;self.write(DATA+0x30,ACTOR);self.write(DATA+0x34,DATA+0x1000)
        self.write(DATA+0x1058,10000);self.write(ACTOR+0x4e8,10000);self.write(ACTOR+0x4ec,10000)
        self.write(DATA+0x1bc,delay)
    def observe_call(self,address):
        self.calls.append(address)
        if address==0x02042668:
            stream=self.r[0];self.draws.append((self.frame,stream));self.r[0]=self.selector if stream==0 else self.raw
        elif address in (0x0210eb84,0x0210f8ec,0x0210f968):
            if address==0x0210f968:self.damage.append((self.frame,self.r[1]))
            self.run_range(address,self.r[14])
        elif address in (0x02046d98,0x0210f200):pass
        else:raise AssertionError('Unexpected call '+hex(address))
    def tick(self):
        self.frame+=1;self.r[4]=DATA;self.run_range(0x02110988,0x02110aa0)
        self.history.append([self.frame,self.read(DATA+0x1bc),self.read(DATA+0x1c4),self.read(DATA+0x1c8),
                             int(bool(self.read(ACTOR+0x334))),self.read(ACTOR+0x4e8)])
        if self.frame in (239,240,418,419,420,239+self.duration,240+self.duration):
            self.checkpoints.append({'frame':self.frame,'pendingDelay':self.read(DATA+0x1bc),
                'activeCounter':self.read(DATA+0x1c4),'durationCounter':self.read(DATA+0x1c8),
                'poisonActive':bool(self.read(ACTOR+0x334)),'hp':self.read(ACTOR+0x4e8)})
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('rom')
    p.add_argument('--output',type=Path,default=Path('Document/Validation/RefugeNative_Poison_2026-11-26.json'))
    a=p.parse_args();rom=NdsRom(a.rom);vectors=[];checks=0
    for selector in (0,1):
        for raw in range(103):
            arm=PoisonArm(rom,selector,raw);arm.tick();duration=(10+raw*49//102)*60
            assert arm.read(DATA+0x1bc)==0 and arm.read(DATA+0x1c4)==1 and arm.read(DATA+0x1c8)==duration
            assert arm.read(ACTOR+0x334)==1 and arm.draws==[(1,0),(1,178 if selector==0 else 179)]
            checks+=2;vectors.append({'selector0':selector,'durationRaw':raw,'durationTicks':duration,
                                     'firstActiveCounter':arm.read(DATA+0x1c4),'streams':[x[1] for x in arm.draws]})
    timelines=[]
    for raw in (0,5,50,102):
        arm=PoisonArm(rom,0,raw,240);duration=(10+raw*49//102)*60
        for frame in range(1,240):
            arm.tick();assert arm.read(DATA+0x1bc)==240-frame and not arm.draws and arm.read(ACTOR+0x334)==0;checks+=1
        arm.tick();assert arm.read(DATA+0x1c4)==1 and arm.draws==[(240,0),(240,178)];checks+=1
        for counter in range(2,duration+1):
            arm.tick();assert arm.read(DATA+0x1c4)==counter and arm.read(ACTOR+0x334)==1;checks+=1
        assert arm.damage==[(239+t,300) for t in range(180,duration+1,180)];checks+=1
        arm.tick();assert arm.read(ACTOR+0x334)==0 and arm.read(DATA+0x1c4)==0 and arm.read(DATA+0x1c8)==0;checks+=1
        timelines.append({'durationRaw':raw,'durationTicks':duration,'onsetFrame':240,'expiryFrame':arm.frame,
                          'damageFrames':[x[0] for x in arm.damage],'damageEach':300,'checkpoints':arm.checkpoints,'nativeStates':arm.history})
    # Existing poison stays active while another meat application is pending.
    arm=PoisonArm(rom,0,102,240);arm.write(ACTOR+0x334,1);arm.write(DATA+0x1c4,179);arm.write(DATA+0x1c8,600)
    for frame in range(1,240):
        arm.tick();assert arm.read(ACTOR+0x334)==1 and arm.read(DATA+0x1c4)==179+frame and not arm.draws;checks+=1
    arm.tick();assert arm.read(DATA+0x1c4)==1 and arm.read(DATA+0x1c8)==3540 and arm.draws==[(240,0),(240,178)];checks+=1
    for frame in range(241,421):arm.tick()
    assert arm.damage==[(1,300),(181,300),(419,300)] and arm.read(ACTOR+0x4e8)==9100;checks+=1
    overlap={'initialActiveCounter':179,'initialDuration':600,'pendingDelay':240,'newDurationRaw':102,
             'damageFrames':[x[0] for x in arm.damage],'checkpoints':arm.checkpoints,'nativeStates':arm.history}
    report={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'status':'PASS','assertions':checks,
            'scope':__doc__.strip(),'addresses':{'delaySetup':'0x02113C84..88','delayAndDuration':'0x02110988..D4',
            'durationRng':'0x0210EB84..F0','activeCounterDamageExpiry':'0x02110A08..9C'},'durationVectors':vectors,'timelines':timelines,'overlap':overlap,
            'conclusions':['Delay is 240 common-update ticks. Duration RNG is consumed when delay reaches zero, not when eating.',
                           'Duration is 60*(10+floor(rawChosenStream*49/102)); stream0 parity chooses178/179.',
                           'Onset frame also increments active counter to1. Damage occurs every180 counts. Expiry requires counter>duration.',
                           'Food handler pending gate0x02113C24..2C checks only child+0x1BC; active poison flag is not checked there.']}
    a.output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8');print('PASS '+str(checks)+' native poison assertions. '+str(a.output))
if __name__=='__main__':main()
