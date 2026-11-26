"""Run the original YDIK escape-handler branch to the hide-map gate.
External event queries return false. Animation/event notifications are observed,
not executed. The map predicate is recorded and returns false to avoid relocation.
This proves HP/marked-flag branching, not the entire bound-rope callback lifecycle.
"""
import argparse,datetime,json,sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from RefugeNativeAudit import RefugeArm,ACTOR,DATA
from nds_static import NdsRom
class GateArm(RefugeArm):
    def observe_call(self,address):
        self.calls.append(address)
        if address in (0x02043594,0x02111f64):self.r[0]=0
        elif address in (0x0210f5e8,0x02119cc8):pass
        else:raise AssertionError('Unexpected external call '+hex(address))
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('rom')
    p.add_argument('--output',type=Path,default=Path('Document/Validation/RefugeNative_HideGate_2026-11-26.json'))
    a=p.parse_args();rom=NdsRom(a.rom);cases=[]
    for marked in (0,1):
        for hp in (0,100):
            arm=GateArm(rom);arm.r[0]=DATA;arm.write(DATA+0x30,ACTOR)
            arm.write(ACTOR+0x118,marked);arm.write(ACTOR+0x4e8,hp)
            arm.write(rom.u32(0x0211486c),0)
            instructions=arm.run_range(0x02114220)
            reached=0x02111f64 in arm.calls
            assert reached==(hp>0)
            assert arm.r[0]==(0xffffffff if hp>0 else 10)
            cases.append({'marked118':marked,'hp4E8':hp,'reachedHideMapGate':reached,
                          'returnedState':-1 if arm.r[0]==0xffffffff else arm.r[0],
                          'executedInstructions':instructions,'externalCalls':[hex(x) for x in arm.calls]})
    report={'utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'status':'PASS','assertions':8,
            'nativeEntry':'0x02114220','hpBranch':'0x02114424..0x02114460','hideMapGate':'0x02114568 -> 0x02111F64',
            'scope':__doc__.strip(),'cases':cases}
    a.output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print('PASS 4 native HP/marked-flag cases; 8 assertions. '+str(a.output))
if __name__=='__main__':main()
