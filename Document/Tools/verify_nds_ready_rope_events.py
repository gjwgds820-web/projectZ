"""Bounded original READY/state10 rope17/20 event audit, full parent and movement.
No ROM bytes exported. Source-helper execution, not a claim of hardware gameplay.
"""
import datetime, json, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from verify_nds_recoil_origin_watch import WatchArm
from verify_nds_common_order import NdsRom, INNER, PARENT, VIS, EXPECTED_SHA256

class ReadyArm(WatchArm):
    def __init__(self, rom, state, hp):
        super().__init__(rom, state, hp)
        self.queries=[]
        self.pull_damage_calls=[]
    def call(self, address):
        if address==0x0210F888:
            self.pull_damage_calls.append(dict(frame=self.frame, hp=self.read(PARENT+0x4E8), mode=self.r[1]))
            self.called.add(address)
            self.r[15]=address
        else:
            if address==0x02043594 and self.r[0]==INNER:
                self.queries.append(dict(frame=self.frame, event=self.r[1]))
            super().call(address)

def main():
    rom=NdsRom(sys.argv[1]);assert rom.sha256==EXPECTED_SHA256
    checks=[];cases=[]
    def check(name, actual, expected):
        checks.append(dict(name=name,actual=actual,expected=expected,passed=actual==expected))
    definitions=[(10,1,0,17),(10,1,0,20),(10,0,0,17),(10,0,0,20)]
    definitions += [(11,0,hp,event) for hp in (0,499,500,501) for event in (17,20)]
    for state,timer,hp,event in definitions:
        m=ReadyArm(rom,state,hp)
        m.write(PARENT+0x11C,timer);m.write(PARENT+0x4F8,int(state==11));m.write(INNER+0x54,11)
        m.write(VIS+0x24,100*4096);m.write(VIS+0x28,100*4096)
        m.write(INNER+0x48,120*4096);m.write(INNER+0x4C,100*4096)
        m.write(PARENT+0x18,event);m.write(PARENT+0x20,120*4096);m.write(PARENT+0x24,100*4096)
        name=f'state{state}_timer{timer}_hp{hp}_event{event}'
        rows=[m.tick()]
        after=rows[-1]['after'];position=m.position()
        expected_hp=max(0,hp-1) if state==11 and event==17 else hp
        expected_state=10 if state==10 and timer>0 else (1 if state==11 and expected_hp>=500 else 11)
        move=state==11 and event==17 and expected_state==11
        check(name+'/state',after['state'],expected_state)
        check(name+'/HP',after['hp'],expected_hp)
        check(name+'/READY',after['ready'],int(expected_state==11))
        check(name+'/mark',after['marked'],1)
        check(name+'/position',position,[100*4096+(3*4096 if move else 0),100*4096,0])
        check(name+'/17flag',m.read(INNER+0x84),int(state==11 and event==17))
        check(name+'/HPhelperCalls',len(m.pull_damage_calls),int(state==11 and event==17))
        check(name+'/mode2MovementExecuted',0x02110E54 in m.called,move)
        check(name+'/event20NeverQueried',any(q['event']==20 for q in m.queries),False)
        # A single20 is consumed; another no-input parent tick remains ready/marked.
        if state==11 and event==20 and hp<500:
            rows.append(m.tick())
            check(name+'/nextTickStillREADY',rows[-1]['after']['ready'],1)
            check(name+'/nextTickStillMarked',rows[-1]['after']['marked'],1)
        cases.append(dict(name=name,initialState=state,initialTimer=timer,initialHp=hp,event=event,
                          frames=rows,positionAfterFirst=position,queries=m.queries,
                          pullDamageCalls=m.pull_damage_calls,called=sorted(hex(a) for a in m.called)))
    failures=[c for c in checks if not c['passed']]
    result=dict(schemaVersion=1,generatedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        romSha256=rom.sha256,passed=not failures,caseCount=len(cases),frameCount=sum(len(c['frames']) for c in cases),
        checkCount=len(checks),failedCount=len(failures),failures=failures,checks=checks,cases=cases,
        executedOriginal=['parent0x0210EDFC -> child0x0211097C -> generic FSM transition/exit/entry/update',
                          'state10 transition0x02114BB8 and state11 transition0x02114E38/update0x02115474',
                          'event17 HP helper0x0210F888(mode0): subtract1, clamp0 BEFORE HP-half transition',
                          'actual movement0x02110E54 plus SDK Q12 vector helpers; native common/counters'],
        controlled=['Initial FSM states, HP/max1000, marker1, state10 saved11 and zero inertia',
                    'Pending parent17/20, position(100,100) and destination(120,100)',
                    'Inherited WatchArm ordinary terrain0 and map256; sprite/audio/outcome fixtures',
                    'Ropecontroller delivery and durability are outside this actor-receipt audit'],
        contract='State10 ignores17/20; expiry returns saved11 without redispatch. State11 accepts17, subtracts1HP then compares truncated50% threshold, and moves3px if it remains11. State11 never queries20: mark and READY persist below recovery threshold.')
    output=Path('Document/Validation/NdsReadyRopeEvents_2026-11-26.json')
    output.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(f"{'PASS' if not failures else 'FAIL'} {len(cases)} cases / {result['frameCount']} frames / {len(checks)} checks; {output}")
    if failures:raise SystemExit(1)

if __name__=='__main__':main()
