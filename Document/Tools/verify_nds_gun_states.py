"""Original YDIK gun helper/state audit; bounded ARM execution, not full game emulation."""
import argparse,json,sys,itertools
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from RefugeNativeAudit import RefugeArm,ACTOR,DATA,STACK
from native_enclosure_oracle import MASK,signed,STOP
SHA='2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'
STAT=DATA+0x3000;VISUAL=DATA+0x4000
TRANSITIONS=[0x2112718,0x211274c,0x2113158,0x2113564,0x2113864,0x2113b94,0x2113f44,0x2114080,0x2114220,0x21149d8,0x2114bb8,0x2114e38,0x21154d8,0x2115620,0x2115864,0x2115b18,0x2116058,0x21161fc,0x2116478,0x21166a4]
CALLS={1:0x211281c,2:0x21131e4,3:0x21135e4,4:0x2113920,5:0x2113dd4,8:0x2114488,9:0x2114a58,13:0x2115724,17:0x21162ac,18:0x2116528,19:0x2116754}
NAMES=['initial','idle','walk','fast_walk','natural_sleep','eat','reaction','reaction_followup','flee_marked_or_dragged','shot_stop','hp0_transition','hp0_ready','collected','magnet_hold','spark_shock','bomb_reaction','trap_approach_or_held','stun','light_approach','light_dwell']
def branch(pc,w):
    off=w&0xffffff
    if off&0x800000:off-=1<<24
    return pc+8+off*4
class GunArm(RefugeArm):
    def __init__(self,rom,resistance=1,raw=0,scaled=(10,250),remaining=60):
        super().__init__(rom);self.resistance=resistance;self.raw=raw;self.scaled=iter(scaled);self.events=[];self.remaining=remaining;self.dispatches=[]
        self.write(DATA+0x30,ACTOR);self.write(DATA+0x34,STAT);self.write(DATA+0x40,VISUAL)
        self.write(ACTOR+0x51c,1003);self.write(STAT+0xc,23)
        self.write(VISUAL+0x24,300*4096);self.write(VISUAL+0x28,200*4096)
        self.write(DATA+0x20,1|(2<<16));self.write(DATA+0x54,17)
    def observe_call(self,address):
        self.calls.append(address)
        if address==0x2112618:self.r[0]=self.resistance
        elif address==0x2042668:
            assert self.r[0] in(178,179);self.r[0]=self.raw
        elif address==0x210eb84:
            assert self.r[1]==32767;self.r[0]=next(self.scaled)
        elif address==0x2043594:
            self.events.append(self.r[1]);self.r[0]=int(self.r[1]==46)
        elif address==0x2111cbc:self.run_range(address,self.r[14])
        elif address==0x210f5d4:self.r[0]=int(self.remaining>0)
        elif address==0x210f5bc:self.run_range(address,self.r[14])
        elif address==0x204330c:self.dispatches.append((self.r[1],self.r[2]));self.r[0]=0
        else:raise AssertionError('Unmodeled call '+hex(address))
    def run_range(self,start,stop=STOP):
        self.r[15]=start
        steps=0
        while self.r[15]!=stop:
            pc=self.r[15]; w=self.rom.u32(pc); self.r[15]=pc+4; steps+=1
            assert steps<1000
            if not self.cond(w>>28):continue
            if w&0x0ffffff0 in (0x012fff10,0x012fff30):
                target=self.reg(w&15,pc)
                if w&0x20:self.r[14]=pc+4;self.observe_call(target)
                else:self.r[15]=target
            elif w&0x0e000000==0x0a000000:
                offset=w&0xffffff
                if offset&0x800000:offset-=1<<24
                target=pc+8+offset*4
                if w&(1<<24):self.r[14]=pc+4;self.observe_call(target)
                else:self.r[15]=target
            elif w&0x0f8000f0==0x00800090:
                lo,hi=(w>>12)&15,(w>>16)&15
                a,b=self.r[w&15],self.r[(w>>8)&15]
                if w&(1<<22):a,b=signed(a),signed(b)
                val=a*b
                if w&(1<<21):val+=(self.r[hi]<<32)|self.r[lo]
                self.r[lo],self.r[hi]=val&MASK,(val>>32)&MASK
                assert not w&(1<<20)
            elif w&0x0fc000f0==0x00000090:
                val=self.r[w&15]*self.r[(w>>8)&15]
                if w&(1<<21):val+=self.r[(w>>12)&15]
                self.r[(w>>16)&15]=val&MASK
                assert not w&(1<<20)
            elif w&0x0e000000==0x08000000:
                rn=(w>>16)&15; regs=[i for i in range(16) if w&(1<<i)];base=self.r[rn]
                up,pre,ld=bool(w&(1<<23)),bool(w&(1<<24)),bool(w&(1<<20))
                address=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
                for i in regs:
                    if ld:self.r[i]=self.read(address)
                    else:self.write(address,self.r[i])
                    address+=4
                if w&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
            elif w&0x0e000090==0x00000090:
                # Immediate unsigned halfword load/store used by hidden tick counter.
                assert w&(1<<22) and w&(1<<24) and ((w>>5)&3)==1
                rn,rd=(w>>16)&15,(w>>12)&15
                offset=((w>>4)&0xf0)|(w&15)
                address=self.reg(rn,pc)+(offset if w&(1<<23) else -offset)
                assert address%4==0
                if w&(1<<20):self.r[rd]=self.read(address)&0xffff
                else:self.write(address,(self.read(address)&0xffff0000)|(self.r[rd]&0xffff))
                assert not w&(1<<21)
            elif w&0x0c000000==0x04000000:
                assert not(w&(1<<25)) and w&(1<<24)
                rn,rd,off=(w>>16)&15,(w>>12)&15,w&4095
                address=(self.reg(rn,pc)+(off if w&(1<<23) else -off))&MASK
                if w&(1<<22):
                    aligned,shift=address&~3,(address&3)*8
                    if w&(1<<20): self.r[rd]=(self.read(aligned)>>shift)&255
                    else: self.write(aligned,(self.read(aligned)&~(255<<shift))|((self.r[rd]&255)<<shift))
                elif w&(1<<20):self.r[rd]=self.read(address)
                else:self.write(address,self.r[rd])
                assert not w&(1<<21)
            elif w&0x0c000000==0:
                op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc);rd=(w>>12)&15
                if op==0:val=a&b
                elif op==3:a,b=b,a;val=(a-b)&MASK
                elif op==13:val=b
                elif op==15:val=(~b)&MASK
                elif op in(2,10):val=(a-b)&MASK
                elif op==4:val=(a+b)&MASK
                else:raise AssertionError('Unexpected ALU '+hex(pc)+' '+hex(w))
                if op==10 or w&(1<<20):
                    assert op in(2,3,4,10);self.flags(a,b,val,op!=4)
                if op!=10:self.r[rd]=val
            else:raise AssertionError('Unexpected ARM instruction '+hex(pc)+' '+hex(w))
        return steps
def main():
    p=argparse.ArgumentParser();p.add_argument('rom');p.add_argument('--output',default='Document/Validation/NdsGunStates_2026-11-26.json');a=p.parse_args()
    rom=NdsRom(a.rom);assert rom.sha256==SHA
    cases=0;vectors=[]
    for power,mult,effect,cls,raw,prior,pending in itertools.product(range(3),(1,2,3),range(3),range(4),(0,1,2,101,102),(0,60,840,899,900),(1,3,17)):
        arm=GunArm(rom,cls,raw);arm.r[:4]=[DATA,power,effect,mult];arm.write(DATA+0x1b4,prior);arm.write(DATA+0x54,pending)
        arm.run_range(0x2111cbc)
        want_stop=min(900,prior+(120 if power==2 else 60)*mult)
        accepted=cls<2 or cls==2 and raw%2==0
        want_state=3 if effect==0 else 17 if effect==2 and accepted else 1
        want_fatigue=800 if effect==1 and accepted else 23
        assert (arm.read(DATA+0x1b4),arm.read(DATA+0x54),arm.read(STAT+0xc))==(want_stop,want_state,want_fatigue)
        if effect==0:assert (arm.read(DATA+0x48),arm.read(DATA+0x4c),arm.read(DATA+0x50))==((300+10-128)*4096,(200+250-128)*4096,0)
        cases+=1
        if power==1 and mult==1 and raw in(0,1) and prior==60 and pending==17:
            vectors.append(dict(power=power,multiplier=mult,effect=effect,resistanceClass=cls,raw=raw,prior=prior,priorOutcome=pending,stop=want_stop,outcome=want_state,fatigue=want_fatigue))
    matrix=[]
    for state,start in enumerate(TRANSITIONS):
        assert rom.u32(0x212cf48+state*32)==start
        end=rom.u32(0x212cf48+state*32+8)
        found=[pc for pc in range(start,end,4) if (rom.u32(pc)&0x0f000000)==0x0b000000 and branch(pc,rom.u32(pc))==0x2111cbc]
        assert found==([CALLS[state]] if state in CALLS else []),(state,found)
        row=dict(state=state,name=NAMES[state],transition=hex(start),entry=hex(end),gunDispatch=bool(found),execution='static bounded handler scan')
        if found:
            # Event46 payload branch; preceding higher-priority events are excluded here.
            arm=GunArm(rom);arm.r[4]=arm.r[5]=DATA;arm.write(STACK+4,DATA)
            arm.run_range(found[0]-16,found[0]+4)
            assert arm.read(DATA+0x1b4)==120 and arm.read(DATA+0x54)==3
            row['execution']='actual event46 payload branch and common helper; competing event precedence excluded'
        matrix.append(row)
    expiry=GunArm(rom,remaining=0);expiry.r[0]=DATA;expiry.write(DATA+0x1b4,120);expiry.write(DATA+0x54,17)
    expiry.run_range(0x21149d8)
    assert expiry.r[0]==17 and expiry.read(DATA+0x1b4)==0 and 46 not in expiry.events
    active=GunArm(rom,remaining=30);active.r[0]=DATA;active.write(DATA+0x1b4,60)
    active.run_range(0x21149d8)
    assert active.r[0]==9 and active.read(DATA+0x1b4)==180
    timer=GunArm(rom);timer.r[0]=DATA;timer.write(DATA+0x1b4,120)
    timer.run_range(0x2114b60,0x2114b7c)
    assert timer.read(ACTOR+0x11c)==120
    reenter=GunArm(rom);reenter.r[:2]=[DATA,9];reenter.write(DATA+8,9);reenter.write(DATA+12,20)
    reenter.run_range(0x2043388)
    assert reenter.dispatches==[(9,2),(9,1)]
    repeat=GunArm(rom);repeat.r[:4]=[DATA,1,1,1]
    repeat.run_range(0x2111cbc);repeat.r[0]=DATA;repeat.run_range(0x2114b60,0x2114b7c)
    for i in range(30):
        repeat.r[5]=ACTOR;repeat.run_range(0x210f54c,0x210f558)
    assert repeat.read(ACTOR+0x11c)==30 and repeat.read(DATA+0x1b4)==60
    repeat.r[:4]=[DATA,1,1,1];repeat.r[14]=STOP;repeat.run_range(0x2111cbc)
    repeat.r[0]=DATA;repeat.run_range(0x2114b60,0x2114b7c)
    assert repeat.read(ACTOR+0x11c)==120 and repeat.read(DATA+0x1b4)==120
    priority_cases=0
    for sequence in itertools.product((46,53,55,58),repeat=3):
        queue=GunArm(rom);queue.write(DATA+0x18,MASK);queue.write(DATA+12,0);queue.write(STACK,0)
        highest=-1;first=-1
        for index,code in enumerate(sequence):
            queue.write(STAT+32,index+1);queue.r[:4]=[DATA,code,STAT+32,0];queue.r[14]=STOP
            queue.run_range(0x2043424)
            replaces=code>highest
            assert bool(queue.r[0])==replaces
            if replaces: highest,first=code,index+1
            assert queue.read(DATA+0x18)==highest and queue.read(DATA+0x20)==first
        priority_cases+=1
    report=dict(passed=True,priorityQueueCases=priority_cases,romSha256=rom.sha256,commonHelperCases=cases,matrix=matrix,vectors=vectors,
        repeatedHitExample=dict(firstSetting=60,remainingBeforeSecond=30,secondAdded=60,settingAfterSecond=120,countdownAfterReentry=120),
        expiryCheckedBeforeEvent46=True,selfTransitionDispatches=reenter.dispatches,
        proofScope='Common helper instructions, event46 payload branches, state9 expiry/full transition, generic same-state exit/entry, timer setter and30 native decrement instructions executed; state handlers scanned over table-derived boundaries. RNG/resistance/event predicates are controlled arguments. No full original frame dispatch, Nintendo DS hardware, original map targeting or animation rendering is emulated.')
    Path(a.output).write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print('PASS',cases,'original common-helper cases,',len(matrix),'handler boundaries; state9 precedence/re-hit/timer setter;',a.output)
if __name__=='__main__':main()
