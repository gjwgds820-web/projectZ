"""Audit original YDIK hidden-state entry, timer and common-update gating.
Runs only the listed ARM ranges. External animation/event calls are observed,
not emulated. No ROM bytes are exported; this is not a full hardware emulator.
"""
import argparse, json, sys, struct, random
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm, MASK, signed, STOP
ACTOR,DATA,STACK=0x03020000,0x03022000,0x03030000

class RefugeArm(Arm):
    def __init__(self,rom):
        super().__init__(rom,[],0)
        self.calls=[]
        self.r[13],self.r[14]=STACK,STOP
    def read(self,address):
        if address in self.mem:return self.mem[address]
        if 0x02000000<=address<0x02400000:return self.rom.u32(address)
        return 0
    def observe_call(self,address):
        if address not in (0x0211097c,0x0210f6d8,0x02043530):
            raise AssertionError('Unexpected external call '+hex(address))
        self.calls.append(address)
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
                assert not(w&(1<<25)) and not(w&(1<<22)) and w&(1<<24)
                rn,rd,off=(w>>16)&15,(w>>12)&15,w&4095
                address=(self.reg(rn,pc)+(off if w&(1<<23) else -off))&MASK
                if w&(1<<20):self.r[rd]=self.read(address)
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


class RelocationArm(RefugeArm):
    def __init__(self,rom,width,height,flags,source,rolls):
        super().__init__(rom)
        self.width,self.height,self.tile_flags=width,height,flags
        self.rolls=iter(rolls)
        self.reads=[]
        self.write(STACK+4,ACTOR)
        self.write(ACTOR+0x40,DATA);self.write(ACTOR+0x30,ACTOR+0x1000)
        self.write(DATA+0x24,source[0]*4096);self.write(DATA+0x28,source[1]*4096)
        self.write(rom.u32(0x02114870),DATA+0x1000);self.write(DATA+0x1008,DATA+0x2000)
    @staticmethod
    def f(word):return struct.unpack('<f',struct.pack('<I',word&MASK))[0]
    @staticmethod
    def bits(value):return struct.unpack('<I',struct.pack('<f',value))[0]
    def observe_call(self,address):
        self.calls.append(address)
        if address==0x02087458:self.r[0]=self.width
        elif address==0x02087460:self.r[0]=self.height
        elif address==0x02042668:self.r[0]=next(self.rolls)
        elif address==0x0202a9f4:
            q,r=divmod(self.r[0],self.r[1]);self.r[0],self.r[1]=q,r
        elif address==0x02087468:
            x,y=self.r[1],self.r[2];self.reads.append((x,y));self.r[0]=self.tile_flags.get((x,y),0)
        elif address==0x0202a2d8:self.r[0]=self.bits(signed(self.r[0]))
        elif address==0x0202968c:self.r[0]=self.bits(self.f(self.r[0])+self.f(self.r[1]))
        elif address==0x0202a554:self.r[0]=self.bits(self.f(self.r[0])-self.f(self.r[1]))
        elif address==0x0202a264:self.r[0]=int(self.f(self.r[0]))&MASK
        else:raise AssertionError('Unmodeled relocation call '+hex(address))

def relocation_cases(rom):
    rng=random.Random(261126);cases=0;vectors=[]
    for width,height in ((3,3),(5,7),(8,4)):
        for source in ((0,0),(8,8),(16,16),(-8,8),(width*8,8)):
            cx,cy=(int(source[0]/8),int(source[1]/8))
            inside=0<cx<width and 0<cy<height
            for seed in range(24):
                flags={(x,y):rng.choice((0,0x80,0x81,0x40)) for x in range(width) for y in range(height)}
                if seed==0:flags={}
                rx,ry=rng.randrange(1000),rng.randrange(1000)
                wanted=source;found=False
                for dy in range(height):
                    y=(ry%height+dy)%height
                    chosen=False
                    for dx in range(width):
                        x=(rx%width+dx)%width
                        if not(flags.get((x,y),0)&0x80):continue
                        if inside and (x in(0,width-1,cx) or y in(0,height-1,cy)):continue
                        wanted=(x*8,y*8);chosen=True;found=True;break
                    if chosen:break
                arm=RelocationArm(rom,width,height,flags,source,(rx,ry))
                arm.run_range(0x02114578,0x02114858)
                result=(signed(arm.read(DATA+0x24))//4096,signed(arm.read(DATA+0x28))//4096)
                assert result==wanted,(width,height,source,rx,ry,wanted,result)
                assert arm.read(ACTOR+0x1000+0x518)==1
                assert bool(arm.read(STACK+0xc))==found
                assert len(arm.reads)<=width*height
                vectors.append({'width':width,'height':height,'sourceX':source[0],'sourceY':source[1],
                    'rawX':rx,'rawY':ry,'flaggedCells':[{'x':x,'y':y,'flags':value} for (x,y),value in sorted(flags.items()) if value&0x80],
                    'expectedX':result[0],'expectedY':result[1],'found':bool(arm.read(STACK+0xc))})
                cases+=1
    return cases,vectors

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('rom');p.add_argument('--output',type=Path,default=Path('Document/Validation/RefugeNative_2026-11-26.json'));a=p.parse_args()
    rom=NdsRom(a.rom);count=0;details=[]
    assert rom.u32(0x0212cf44)==0x0211097c
    assert rom.u32(0x020c7f7c)==400
    pause_address=rom.u32(0x0210eec0)
    for visible in (0,1,2):
        for paused in (0,1,2):
            arm=RefugeArm(rom);arm.r[4]=ACTOR
            arm.write(ACTOR+0x4f0,visible);arm.write(pause_address,paused)
            arm.write(ACTOR+0x73c,0x0212cf38)
            arm.run_range(0x0210ee48,0x0210ee78)
            assert arm.calls==([0x0211097c] if visible and not paused else [])
            count+=1
    # Entry keeps parent poison/HP-associated state unchanged while hiding render/AI.
    arm=RefugeArm(rom);arm.r[0]=ACTOR;arm.write(ACTOR+0x34,DATA);arm.write(rom.u32(0x0210ffb0),0)
    preserved={ACTOR+0x334:1,ACTOR+0x73c+0x1bc:120,ACTOR+0x73c+0x1c4:179,ACTOR+0x73c+0x1c8:1200}
    for key,val in preserved.items():arm.write(key,val)
    arm.run_range(0x0210ff5c)
    assert arm.read(ACTOR+0x4f0)==0 and arm.read(ACTOR+0x518)==0
    assert all(arm.read(key)==val for key,val in preserved.items())
    assert arm.calls==[0x0210f6d8,0x02043530]
    count+=3
    for stage,expected in enumerate((0,200,400,800,1600,2400,3200)):
        threshold_arm=RefugeArm(rom);threshold_arm.r[0]=ACTOR
        threshold_arm.write(ACTOR+0x38,DATA);threshold_arm.write(DATA+0xc,stage);threshold_arm.write(ACTOR+0x30,ACTOR+0x1000)
        threshold_arm.run_range(0x021148c8)
        threshold=threshold_arm.read(ACTOR+0x1000+0x504)
        assert threshold==expected;count+=1
        arm=RefugeArm(rom);arm.write(ACTOR+0x34,DATA);arm.write(ACTOR+0x504,threshold)
        for tick in range(1,threshold+2):
            arm.r[0]=ACTOR;arm.r[14]=STOP;arm.run_range(0x0210ff24)
            assert arm.read(ACTOR+0x10)==tick
            assert arm.read(ACTOR+0x4f0)==int(tick>threshold)
            count+=2
        details.append({'stage':stage,'threshold':threshold,'visible_at_tick':threshold+1})
    relocations,relocation_vectors=relocation_cases(rom)
    report={'relocation_cases':relocations,'relocation_vectors':relocation_vectors,'rom_sha256':rom.sha256,'assertions':count,'passed':True,'thresholds':details,
      'verified_ranges':['0x0210EE48..0x0210EE78 parent common-update gate','0x0210FF24..0x0210FF58 hidden timer','0x0210FF5C..0x0210FFAC hide entry','0x021148C8..0x02114988 stage threshold','0x02114578..0x02114858 relocation search'],
      'result':'Hidden visibility=0 prevents common HP/status/hunger update; hidden entry preserves poison fields; timer reveals at threshold+1.',
      'limitations':'Animation/event helper calls are observed only. Full frame dispatch, all status transitions, Original 2D relocation grid/SDK math calls are modeled. ProjectZ 3D mapping and hardware timing are not emulated.'}
    a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print('PASS:',count,'timer/gate assertions and',relocations,'original relocation cases;',a.output)
if __name__=='__main__':main()
