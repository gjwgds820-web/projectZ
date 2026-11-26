"""Check field event dispatch and execute the native radius function's ARM code.
No native SDK callbacks, Unity runtime, renderer or full-game emulation is involved.
"""
import argparse, json, random, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from nds_static import NdsRom
from native_enclosure_oracle import Arm, MASK, STOP

FLASH = [0x21128b8,0x2113280,0x2113674,0x2113a44,0x2113e70,0x2113ff4,
         0x2114154,0x2114524,0x2114b08,0x2114c68,0x2114f08,0x21157c0,
         0x21159f0,0x2116348,0x21165c4,0x21167f0]
class RadiusArm(Arm):
    def __init__(self, rom, actor_x, actor_y, event_x, event_y, radius):
        super().__init__(rom, [], 0)
        self.actor=0x03000000; self.visual=0x03002000
        self.r[0:4]=[self.actor,event_x&MASK,event_y&MASK,1]
        self.r[15]=0x021121A0
        self.write(self.actor+0x40,self.visual)
        self.write(self.visual+0x24,actor_x*4096)
        self.write(self.visual+0x28,actor_y*4096)
        self.write(self.r[13],radius)
    def execute(self, start=0x021121A0, end=0x021121F0, stop=STOP):
        self.r[15]=start; steps=0
        while self.r[15]!=stop:
            pc=self.r[15]; assert start<=pc<end
            w=self.rom.u32(pc); self.r[15]=pc+4; steps+=1
            assert steps<1000
            if not self.cond(w>>28):continue
            if w&0x0ffffff0==0x012fff10:
                self.r[15]=self.r[w&15]
            elif w&0x0e000000==0x0a000000:
                assert not w&(1<<24), 'No native calls expected'
                offset=w&0xffffff
                if offset&0x800000:offset-=1<<24
                self.r[15]=pc+8+offset*4
            elif w&0x0FC000F0==0x00000090:
                value=self.r[w&15]*self.r[(w>>8)&15]
                if w&(1<<21):value+=self.r[(w>>12)&15]
                self.r[(w>>16)&15]=value&MASK
            elif w&0x0e000000==0x08000000:
                rn=(w>>16)&15;regs=[i for i in range(16) if w&(1<<i)];base=self.r[rn]
                up=bool(w&(1<<23));pre=bool(w&(1<<24));load=bool(w&(1<<20))
                address=base+(4 if pre else 0) if up else base-4*len(regs)+(0 if pre else 4)
                for i in regs:
                    if load:self.r[i]=self.read(address)
                    else:self.write(address,self.r[i])
                    address+=4
                if w&(1<<21):self.r[rn]=(base+(4*len(regs) if up else -4*len(regs)))&MASK
            elif w&0x0c000000==0x04000000:
                assert not w&(1<<25) and w&(1<<24)
                rn,rd=(w>>16)&15,(w>>12)&15;off=w&4095
                address=(self.reg(rn,pc)+(off if w&(1<<23) else -off))&MASK
                if w&(1<<22):
                    aligned=address&~3;shift=(address&3)*8
                    if w&(1<<20):self.r[rd]=(self.read(aligned)>>shift)&255
                    else:self.write(aligned,(self.read(aligned)&~(255<<shift))|((self.r[rd]&255)<<shift))
                elif w&(1<<20):self.r[rd]=self.read(address)
                else:self.write(address,self.r[rd])
            elif w&0x0c000000==0:
                op=(w>>21)&15;a=self.reg((w>>16)&15,pc);b=self.operand(w,pc)
                if op==13:value=b
                elif op in(2,10):value=(a-b)&MASK
                elif op==4:value=(a+b)&MASK
                else:raise AssertionError('Unsupported ALU at '+hex(pc))
                if op==10:self.flags(a,b,value,True)
                else:self.r[(w>>12)&15]=value
            else:raise AssertionError('Unsupported opcode at '+hex(pc))
        return bool(self.r[0])
def native_event_checks(rom):
    for third in range(256):
        arm=RadiusArm(rom,0,0,0,0,1);payload=0x03006000
        arm.write(payload,1|(2<<8)|(third<<16))
        def dispatch(code):
            arm.r[0:4]=[arm.actor,code,payload,0];arm.r[14]=STOP;arm.write(arm.r[13],0)
            return arm.execute(0x02043424,0x020434D4)
        assert dispatch(46)
        assert arm.read(arm.actor+0x20)==1|(2<<8)|(third<<16)
        arm.write(payload,0x12345678)
        assert not dispatch(46), 'Repeated same-frame event46 must be rejected'
        assert arm.read(arm.actor+0x20)==1|(2<<8)|(third<<16), 'Rejected event cannot overwrite payload'
        assert dispatch(53), 'A higher-priority event may replace the pending event'
        assert arm.read(arm.actor+0x20)==0x12345678
    return 256*3

def native_nearest(rom, foods):
    arm=RadiusArm(rom,0,0,0,0,1)
    controller,pool=0x03003000,0x03004000
    arm.r[4]=arm.actor;arm.r[1]=controller
    arm.write(controller+0x30,pool)
    for index,(x,y,remaining,active,radius) in enumerate(foods):
        address=pool+index*232
        for offset,value in ((0x24,x*4096),(0x28,y*4096),(0xd4,remaining),(0xd8,active),(0xe4,radius*radius)):
            arm.write(address+offset,value)
    arm.execute(0x02112B40,0x02112C0C,0x02112C0C)
    selected=arm.read(arm.actor+0xa4)
    return (selected-pool)//232 if selected else None

def calls(rom,start,size):
    result=[]
    for p in range(start,start+size,4):
        w=rom.u32(p)
        if w&0x0f000000==0x0b000000:
            imm=w&0xffffff
            if imm&0x800000:imm-=0x1000000
            result.append(p+8+imm*4)
    return result
def run(path,output):
    rom=NdsRom(path)
    for address in FLASH:
        words=[rom.u32(p) for p in range(address,address+116,4)]
        assert 0xe3a00c01 in words, 'Flash radius must be256'
        targets=calls(rom,address,116)
        assert 0x21121a0 in targets and 0x21121f0 in targets
    assert rom.u32(0x2115978)==0xe3a00060, 'Normal explosion radius96'
    assert rom.u32(0x211599c)==0x13a0000f, 'Normal explosion enters damage state15 on hit'
    for address,stream in [(0x2111e18,178),(0x2111eb8,179),(0x2112284,178),(0x21122f4,179)]:
        assert rom.u32(address)==0xe3a00000|stream
        assert calls(rom,address+4,4)==[0x2042668]
    assert rom.u32(0x21123a8)==32767
    assert calls(rom,0x2112344,4)==[0x210eb84]
    rng=random.Random(20261126);count=0
    for radius in (96,256):
        cases=[(0,0,radius-1,0),(0,0,radius,0),(0,0,radius+1,0),
               (0,0,-radius,0),(0,0,0,radius),(0,0,0,-radius)]
        cases += [tuple(rng.randrange(-512,513) for _ in range(4)) for _ in range(1000)]
        for ax,ay,ex,ey in cases:
            actual=RadiusArm(rom,ax,ay,ex,ey,radius).execute()
            expected=(ax-ex)**2+(ay-ey)**2<radius**2
            assert actual==expected,(radius,ax,ay,ex,ey,actual,expected)
            count+=1
    event_count=native_event_checks(rom)
    food_count=0
    for _ in range(1000):
        foods=[]
        for i in range(10):
            x,y=rng.randrange(-256,257),rng.randrange(-256,257)
            if x==0 and y==0:x=1 # Native zero-distance sentinel is outside this comparison.
            foods.append((x,y,rng.randrange(0,33),rng.randrange(0,2),rng.choice((128,256))))
        eligible=[i for i,(x,y,left,active,radius) in enumerate(foods) if active and left>0 and x*x+y*y<radius*radius]
        expected=min(eligible,key=lambda i:foods[i][0]**2+foods[i][1]**2) if eligible else None
        assert native_nearest(rom,foods)==expected
        food_count+=1
    assert rom.u32(0x21129b8)==0xe350003c and rom.u32(0x21129bc)>>28==9
    assert rom.u32(0x2112a24)==0xe3a000b2 and calls(rom,0x2112a2c,4)==[0x2042668]
    assert rom.u32(0x2116e88)==0x03a00020 and rom.u32(0x2116e8c)==0x13a00010
    assert rom.u32(0x2116b64)==0xe350000a
    bite_table=rom.u32(0x2113ed8)
    assert [rom.u32(bite_table+i*4) for i in range(7)]==[0,1,1,1,2,3,4]
    assert rom.u32(0x2113cd4)==0xe0440002 and rom.u32(0x2113cd8)==0xe58100d4
    report=dict(rom_sha256=rom.sha256,passed=True,radius_arm_cases=count,
        event_dispatch_arm_cases=event_count,duplicate_event46_rejected=True,scatter_payload_byte2_copied_without_normalization=True,food_nearest_arm_cases=food_count,food_capacity=10,food_portions=[16,32],food_decision_ticks=61,food_bites=[0,1,1,1,2,3,4],radius_function='0x021121A0..0x021121EC',ordinary_radius=96,flash_radius=256,edge_exclusive=True,
        flash_event_handlers=len(FLASH),flash_path='event55 -> range -> status helper; no damage-state15 entry',
        status_raw_streams={'sleep':178,'stun':179},percentile='NextScaled(32767) % 100',
        scope='Actual radius ARM instructions plus static event/RNG call checks; not native full-game execution',
        unresolved=['multi-bomb shared-counter timing and flash fade','visual-slot saturation','scatter payload byte2','non-food stock and lifetime','native animation bite cadence and zero-distance food sentinel'])
    output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print('PASS:',count,'native ARM radius cases;',food_count,'native ARM nearest-food cases;',event_count,'native event dispatch cases;16 flash paths;food constants and RNG calls.')
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('rom');p.add_argument('--output',type=Path,default=Path(__file__).resolve().parents[1]/'Validation/Nds_Field_Events_2026-11-26.json')
    a=p.parse_args();run(a.rom,a.output)

