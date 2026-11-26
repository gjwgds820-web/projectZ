"""Run supplied YDIK clock update ARM instructions with modeled OS ticks/division.
The scheduler, physical interrupts, display and full game are not emulated.
No ROM bytes are exported. The reference simulation is explicitly nominal 60Hz.
"""
import argparse, datetime, hashlib, json, random, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm, MASK

STATE, STACK, STOP = 0x0210e034, 0x03010000, 0x0fff0000
BUS_CLOCK = 33513982
START, END = 0x0207ae48, 0x0207afb0

class ClockArm(Arm):
    def __init__(self, rom, previous, now, carry=0, minutes=0, running=1, paused=0, extra=0, days=0):
        super().__init__(rom, [], 0)
        self.mem.clear(); self.now=now; self.stopped=False
        self.r=[0]*16; self.r[13]=STACK; self.r[14]=STOP; self.r[15]=START
        for offset,value in ((0,days),(4,minutes),(8,carry),(12,extra),(20,0),(24,400),
            (32,running),(40,paused),(44,46080),(60,previous&MASK),(64,previous>>32)):
            self.write(STATE+offset,value)
    def read(self,a):
        if a in self.mem: return self.mem[a]
        if 0x02000000<=a<0x02400000: return self.rom.u32(a)
        return 0
    def helper(self,target):
        if target==0x02008988:
            self.r[0],self.r[1]=self.now&MASK,self.now>>32
        elif target==0x0202a98c:
            quotient=((self.r[1]<<32)|self.r[0])//((self.r[3]<<32)|self.r[2])
            self.r[0],self.r[1]=quotient&MASK,quotient>>32
        elif target==0x0202ac00:
            self.r[0],self.r[1]=divmod(self.r[0],self.r[1])
        elif target==0x0207b12c:
            self.r[0]=(self.read(STATE+4)//60)%24
        elif target==0x0207b004:
            self.stopped=True
            for offset in (8,20,28,32,60,64): self.write(STATE+offset,0)
        else: raise AssertionError('Unmodeled call '+hex(target))
    def execute(self):
        steps=0
        while self.r[15]!=STOP:
            pc=self.r[15]; assert START<=pc<END, hex(pc)
            word=self.rom.u32(pc); self.r[15]=pc+4; steps+=1
            assert steps<200
            if not self.cond(word>>28): continue
            if word&0x0e000000==0x0a000000:
                offset=word&0xffffff
                if offset&0x800000: offset-=1<<24
                target=pc+8+offset*4
                if word&(1<<24): self.r[14]=pc+4; self.helper(target)
                else: self.r[15]=target
            elif word&0x0e000000==0x08000000:
                rn=(word>>16)&15; regs=[i for i in range(16) if word&(1<<i)]; base=self.r[rn]
                up=bool(word&(1<<23));pre=bool(word&(1<<24));load=bool(word&(1<<20))
                address=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
                for i in regs:
                    if load:self.r[i]=self.read(address)
                    else:self.write(address,self.r[i])
                    address+=4
                if word&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
            elif word&0x0fc000f0==0x00000090:
                assert not word&(1<<20)
                value=self.r[word&15]*self.r[(word>>8)&15]
                if word&(1<<21):value+=self.r[(word>>12)&15]
                self.r[(word>>16)&15]=value&MASK
            elif word&0x0c000000==0x04000000:
                assert not word&(1<<25) and word&(1<<24) and not word&(1<<21)
                rn,rd,offset=(word>>16)&15,(word>>12)&15,word&4095
                address=(self.reg(rn,pc)+(offset if word&(1<<23) else -offset))&MASK
                if word&(1<<20):self.r[rd]=self.read(address)&(255 if word&(1<<22) else MASK)
                else:self.write(address,self.r[rd]&(255 if word&(1<<22) else MASK))
            elif word&0x0c000000==0:
                operation=(word>>21)&15;a=self.reg((word>>16)&15,pc);b=self.operand(word,pc)
                if operation in (2,10):value=(a-b)&MASK
                elif operation==4:value=(a+b)&MASK
                elif operation==5:value=(a+b+int(self.c))&MASK
                elif operation==6:value=(a-b-int(not self.c))&MASK
                elif operation==12:value=a|b
                elif operation==13:value=b
                else:raise AssertionError('Unmodeled ALU '+hex(pc))
                if operation==10 or word&(1<<20):
                    assert operation in (2,4,10)
                    self.flags(a,b,value,operation!=4)
                if operation!=10:self.r[(word>>12)&15]=value
            else:raise AssertionError('Unmodeled opcode '+hex(pc))
        return {'minutes':self.read(STATE+4),'carry':self.read(STATE+8),'added':self.read(STATE+20),
          'previous':(self.read(STATE+64)<<32)|self.read(STATE+60),'running':self.read(STATE+32),
          'days':self.read(STATE),'stopped':self.stopped}

def expected(previous,now,carry=0,minutes=0,running=1,paused=0,extra=0,days=0):
    if paused or not running:return dict(minutes=minutes,carry=carry,added=0,previous=previous,running=running,days=days,stopped=False)
    if previous==0:return dict(minutes=minutes,carry=carry,added=0,previous=now,running=running,days=days,stopped=False)
    # The observed backwards/wrap path omits +1, exactly as its instruction sequence.
    delta=now-previous if now>=previous else ((1<<64)-1-previous+now)
    ms=((delta<<6)&((1<<64)-1))//33514
    added,remainder=divmod((carry+ms)&MASK,400)
    minutes=(minutes+added)&MASK
    if minutes>=46080: minutes-=46080;days=min(99,days+1)
    minutes=(minutes+extra)&MASK;added=(added+extra)&MASK
    stopped=(minutes//60)%24>=22
    return dict(minutes=minutes,carry=0 if stopped else remainder,added=0 if stopped else added,
       previous=now,running=0 if stopped else running,days=days,stopped=stopped)

def main():
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('rom');ap.add_argument('--output',default='Document/Validation/Nds_Clock_2026-11-26.json');args=ap.parse_args()
    rom=NdsRom(args.rom)
    # Constants and call-chain guard against accepting a different binary or wrong range.
    checks={0x0207afb4:33514,0x020c7f7c:400,0x020088dc:0xe3a020c1,
      0x02008908:0x04000102,0x02008994:0xe59fe080,0x02008a1c:0x04000100,
      0x0207ae68:0xebfe36c6,0x0207a448:0xeb00027e,0x020c7f54:0x0207a428,
      0x02042c80:0xebff18c1,0x02008f98:0xe3a00001,0x02008f9c:0xe1a01000,
      0x02097eb0:0xe5920010,0x02097eb4:0xe5810018}
    for address,value in checks.items():assert rom.u32(address)==value,(hex(address),hex(rom.u32(address)),hex(value))
    cases=[];rng=random.Random(20261126)
    for previous in (0,100000,(1<<32)-100,(1<<48)-9000):
      for delta in (0,1,523,524,8378,8379,8727,8728,8753,8754,17456,209462,209463,524288):
       for carry in (0,1,384,399):
        kw=dict(previous=previous,now=previous+delta,carry=carry,minutes=rng.randrange(0,1300))
        got=ClockArm(rom,**kw).execute();want=expected(**kw);assert got==want,(kw,got,want);cases.append({'input':kw,'output':got})
    for _ in range(1000):
      previous=rng.randrange(1,1<<48);delta=rng.randrange(0,1047312)
      kw=dict(previous=previous,now=previous+delta,carry=rng.randrange(400),minutes=rng.choice([0,1319,1320,1439,46079]),running=rng.randrange(2),paused=rng.randrange(2),extra=rng.choice([0,0,5]),days=rng.choice([0,98,99]))
      got=ClockArm(rom,**kw).execute();want=expected(**kw);assert got==want,(kw,got,want);cases.append({'input':kw,'output':got})
    for previous,now in ((0,0),(0,1000000),(100,99),((1<<64)-10,20),((1<<32)-1,1<<32),(1000000,1000000+209463)):
      kw=dict(previous=previous,now=now,carry=399,minutes=1319)
      got=ClockArm(rom,**kw).execute();want=expected(**kw);assert got==want,(kw,got,want);cases.append({'input':kw,'output':got})
    # Reference 8-hour hunt, exact nominal 60 calls/s. Priming read is excluded.
    initial=1000000;previous=initial;carry=0;minute=720;count=0;nominal_trace=[]
    while minute<1200:
      count+=1;now=initial+(count*BUS_CLOCK)//(64*60)
      got=ClockArm(rom,previous,now,carry,minute).execute()
      previous,carry,minute=got['previous'],got['carry'],got['minutes']
      nominal_trace.append([count,now,minute,carry,got['added']])
    assert count==12000 and minute==1200 and carry==0
    # Hardware-reference scan period, not a measurement of this game's delivery.
    frame_cycles=6*355*263
    display_previous=initial;display_carry=0;display_minute=720
    for frame in range(1,12001):
      display_now=initial+(frame*frame_cycles)//64
      display=ClockArm(rom,display_previous,display_now,display_carry,display_minute).execute()
      display_previous,display_carry,display_minute=display['previous'],display['carry'],display['minutes']
    assert display_minute==1200 and display_carry==0
    result={'executedUtc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'romSha256':rom.sha256,
      'scope':'Actual clock ARM interpreted with limited ISA; OS_GetTick, unsigned divides, hour getter and stop helper modeled. Not hardware/full-game emulation.',
      'sourceRange':'0x0207AE48..0x0207AFAC','guardedInstructions':len(checks),'caseCount':len(cases),
      'nominal60HzTrace':nominal_trace,
      'nominal60HzHunt':{'calls':count,'realSeconds':count/60,'gameMinutes':480,'dayEquivalentSeconds':count*3/60,'primingReadExcluded':True},
      'standardDisplayPeriodModel':{'busCyclesPerFrame':frame_cycles,'framesPerSecond':BUS_CLOCK/frame_cycles,'calls':12000,'realSeconds':12000*frame_cycles/BUS_CLOCK,'gameMinutes':480,'dayEquivalentSeconds':36000*frame_cycles/BUS_CLOCK,'measuredOnDevice':False,'source':'https://mgba-emu.github.io/gbatek/#ds-display-dimensions--timings'},
      'conversion':{'timerControl':193,'timerPrescaler':64,'millisecondDivisor':33514,'clockInterval':400,'formula':'carry += floor((deltaTicks << 6) / 33514); gameMinutes += floor(carry / 400); carry %= 400','quantization':'Fractional milliseconds are discarded independently on each update.'},
      'primaryHardwareSource':'https://github.com/devkitPro/libnds/blob/master/include/nds/timers.h',
      'limitations':['60Hz is the explicit reference scheduler, not a measured physical-device frame rate.','Exact elapsed time depends on call timing, hardware and stalls; constant600 is the nominal mapping, not bit-identical hardware timing.','Whole-game scheduling and physical interrupt delivery were not executed.'],
      'cases':cases}
    out=Path(args.output);out.write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
    print('PASS',len(cases),'clock instruction cases;',count,'60Hz updates =',count/60,'seconds for480game minutes. Day equivalent600seconds.')
    print('Saved',out.resolve())
if __name__=='__main__':main()
