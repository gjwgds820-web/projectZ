"""Validate translated rope arithmetic against the user's unmodified YDIK ARM code.
Requires ndspy==4.2.0 and unicorn==2.1.4. No ROM data is written to the repo.
Only graphics, object lookup and vector-normalization dependencies are stubbed;
durability branches, integer operations, HP subtraction and state entries execute
as native ARM instructions. This is a function-level oracle, not a full DS emulator.
"""
import sys,pathlib,struct,json,math,random,argparse,hashlib,zipfile
parser=argparse.ArgumentParser()
parser.add_argument("rom_zip",type=pathlib.Path)
parser.add_argument("--dependencies",type=pathlib.Path)
parser.add_argument("--output",type=pathlib.Path,default=pathlib.Path(__file__).parent.parent/"Research"/"HuntingRope_NdsOracle.json")
args=parser.parse_args()
if args.dependencies: sys.path.insert(0,str(args.dependencies))
import ndspy.rom
with zipfile.ZipFile(args.rom_zip) as archive:
    raw=archive.read(next(n for n in archive.namelist() if n.lower().endswith(".nds")))
rom_hash=hashlib.sha256(raw).hexdigest()
if rom_hash!="2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234":
    raise SystemExit("Unsupported ROM version/hash; these addresses are for YDIK only.")
rom=ndspy.rom.NintendoDSRom(raw)
arm9=rom.loadArm9().sections[0].data
overlay=rom.loadArm9Overlays()[0].data
print("ROM SHA-256:",rom_hash)
print("Native function: overlay 0, 0x021184C8..0x021187F0")
from unicorn import Uc,UC_ARCH_ARM,UC_MODE_ARM,UC_HOOK_CODE
from unicorn.arm_const import *
BASE=0x02000000; OBJ=0x02300000; MON=0x02301000; DEF=0x02302000; POS=0x02303000; STOP=0x023f1000
class NativeRope:
    def __init__(self):
        self.u=Uc(UC_ARCH_ARM,UC_MODE_ARM)
        self.u.mem_map(BASE,0x400000)
        self.u.mem_map(0x04000000,0x1000)
        self.u.mem_write(BASE,bytes(arm9))
        self.u.mem_write(0x0210e8a0,bytes(overlay))
        self.u.hook_add(UC_HOOK_CODE,self.hook)
        self.write(OBJ+0x44,DEF); self.write(0x0212e240,1)
        self.write(MON+0x34,POS-0x24)
        self.events=[]
    def write(self,a,v):self.u.mem_write(a,struct.pack('<I',v&0xffffffff))
    def get(self,a):return struct.unpack('<i',self.u.mem_read(a,4))[0]
    def reg(self,n):return self.u.reg_read(n)
    def hook(self,u,a,size,user):
        if a==STOP:u.emu_stop();return
        if a==0x02065c98:u.reg_write(UC_ARM_REG_R0,MON)
        elif a in (0x0210f72c,0x0206569c):u.mem_write(self.reg(UC_ARM_REG_R0),bytes(12))
        elif a in (0x02046d98,0x02065910,0x0212148c,0x02065938,0x02043530):pass
        elif a==0x02043594:u.reg_write(UC_ARM_REG_R0,1 if self.reg(UC_ARM_REG_R1)==0x69 else 0)
        elif a==0x02065994:u.reg_write(UC_ARM_REG_R0,0)
        elif a==0x0200284c:
            numerator=self.reg(UC_ARM_REG_R0);denominator=self.reg(UC_ARM_REG_R1)
            quotient=(numerator<<32)//denominator if denominator else -1
            u.mem_write(0x040002a0,struct.pack('<q',quotient))
        elif a==0x02002920:
            a1=self.reg(UC_ARM_REG_R0);a2=self.reg(UC_ARM_REG_R1);out=self.reg(UC_ARM_REG_R2)
            u.mem_write(out,struct.pack('<iii',*[self.get(a1+i)-self.get(a2+i) for i in (0,4,8)]))
        elif a==0x02002a74:
            a1=self.reg(UC_ARM_REG_R0);out=self.reg(UC_ARM_REG_R1)
            v=[self.get(a1+i) for i in (0,4,8)];mag=math.sqrt(sum(x*x for x in v))
            u.mem_write(out,struct.pack('<iii',*[round(x*4096/mag) if mag else 0 for x in v]))
        else:return
        u.reg_write(UC_ARM_REG_PC,self.reg(UC_ARM_REG_LR))
    def call(self,a,r1=0):
        self.u.reg_write(UC_ARM_REG_SP,0x023ff000)
        self.u.reg_write(UC_ARM_REG_LR,STOP)
        self.u.reg_write(UC_ARM_REG_R0,OBJ);self.u.reg_write(UC_ARM_REG_R1,r1)
        self.u.emu_start(a,STOP,count=10000)
        if self.reg(UC_ARM_REG_PC)!=STOP:raise RuntimeError('Instruction budget exhausted '+hex(self.reg(UC_ARM_REG_PC)))
        x=self.reg(UC_ARM_REG_R0);return x if x<2**31 else x-2**32
    def case(self,c):
        for off,key in [(0x30,'remaining'),(0x34,'capacity'),(0x38,'maximum'),(0x3c,'damageRate'),(0x40,'damageCarry')]:self.write(OBJ+off,c[key])
        self.u.mem_write(DEF+0x71,bytes([c['resistanceType']]))
        self.write(MON+0x4fc,c['bracing']); self.write(MON+0x4e8,1000000);self.write(MON+0x4ec,1000000)
        self.write(0x0212e314,c['dx']);self.write(0x0212e318,c['dy']);self.write(0x0212e31c,0)
        nxt=self.call(0x021184c8,c['state'])
        state=c['state'] if nxt<0 else nxt
        if nxt in (3,4,5):self.call({3:0x021191f8,4:0x02119454,5:0x021195bc}[nxt])
        return dict(remaining=self.get(OBJ+0x30),capacity=self.get(OBJ+0x34),damageCarry=self.get(OBJ+0x40),damage=1000000-self.get(MON+0x4e8),state=state)

def model(c):
    rem=c['remaining'];cap=c['capacity'];carry=c['damageCarry'];damage=0
    dist=((c['dx']*c['dx']+2048)>>12)+((c['dy']*c['dy']+2048)>>12)
    if rem>cap:rem-=(rem-cap)>>4
    if dist<1600*4096:rem=min(rem+10,cap);s=3
    else:
        high=dist>=6400*4096;s=5 if high else 4
        rem-=1+(2 if high else 1)*(c['resistanceType']==2)+(high and c['bracing']!=0)
        carry+=c['damageRate']*(2 if high else 1)
        if carry>=4096:damage=carry>>12;carry-=4096
    if dist>25600*4096:rem=0
    if rem<=0:rem=0;s=6
    if s!=c['state'] and s in (3,4,5):cap={3:c['maximum'],4:(c['maximum']//10)*7,5:(c['maximum']//5)*2}[s]
    return dict(remaining=rem,capacity=cap,damageCarry=carry,damage=damage,state=s)

if __name__=='__main__':
    n=NativeRope();rng=random.Random(1162026);cases=[]
    for grade in range(12):
        n.write(OBJ+0x48,grade);n.call(0x02119038)
        print('grade',grade,'native maximum',n.get(OBJ+0x38))
        assert n.get(OBJ+0x38)==(360,720,1020)[grade%3]
    for i in range(1800):
        maximum=(360,720,1020)[i%3];state=(3,4,5)[i//3%3]
        distance=rng.choice([0,39.999,40,40.001,79.999,80,80.001,159.999,160,160.001,200]) if i<800 else rng.uniform(0,190)
        angle=rng.uniform(-math.pi,math.pi) if i%2 else 0
        c=dict(maximum=maximum,capacity={3:maximum,4:maximum//10*7,5:maximum//5*2}[state],remaining=rng.randint(1,maximum),
            state=state,dx=round(math.cos(angle)*distance*4096),dy=round(math.sin(angle)*distance*4096),
            resistanceType=i%3,bracing=i%2,damageRate=rng.randrange(0,9000),damageCarry=rng.randrange(0,14000))
        native=n.case(c);translated=model(c)
        assert native==translated,(c,native,translated)
        cases.append(dict(**c,expectedRemaining=native['remaining'],expectedCapacity=native['capacity'],expectedCarry=native['damageCarry'],expectedDamage=native['damage'],expectedState=native['state']))
    damage_cases=[]
    for grade in range(12):
        for stage in range(1,6):
            for rank in range(1,4):
                for hp in (100,1000):
                    n.write(0x0212e240,0);n.write(0x0212e274,0)
                    n.write(OBJ+0x48,grade);n.write(MON+0x118,1);n.write(MON+0x110,0x02304000);n.write(0x02304058,hp)
                    n.write(0x020c08a0,stage);n.u.mem_write(0x020c0904,bytes([rank]))
                    n.call(0x02118c8c)
                    rate=n.get(OBJ+0x3c)
                    table=struct.unpack_from('<12H',arm9,0xc8ddc+grade*40)
                    divisor=table[max(0,stage-2)*3+rank-1]*(3 if stage==1 else 6)
                    expected=(hp*4096+divisor//2)//divisor if divisor else 0
                    assert rate==expected,(grade,stage,rank,hp,rate,expected)
                    damage_cases.append(dict(grade=grade,stage=stage,rank=rank,hp=hp,expectedRate=rate))
    n.write(0x0212e240,1);n.write(OBJ+0x44,DEF)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps({'cases':cases,'damageCases':damage_cases},separators=(',',':')))
    print('PASS:',len(damage_cases),'native damage-rate initializations, including zero denominators (DS hardware division emulated).')
    print('PASS: 12 native initializations +',len(cases),'native ARM single-step cases equal the translated formula.')
    for d in (39,40,80,160,161):
        c=dict(maximum=360,capacity=360,remaining=360,state=3,dx=d*4096,dy=0,resistanceType=1,bracing=0,damageRate=0,damageCarry=0)
        ticks=0
        while c['state']!=6 and ticks<1200:
            out=n.case(c);c.update(out);c['damageCarry']=out['damageCarry'];ticks+=1
        print('distance',d,'break ticks',ticks if c['state']==6 else 'never in 1200','remaining',c['remaining'])
