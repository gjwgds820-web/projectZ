"""Bounded original parent/inner FSM execution for native17/19 expiry order."""
import sys,json,datetime
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from verify_nds_common_order import CommonArm,INNER,PARENT
from nds_static import NdsRom
class StatusArm(CommonArm):
 def __init__(self,rom,state,inside):
  super().__init__(rom,state,100);self.inside=inside;self.queries=[];self.outcomes=0
 def call(self,a):
  if a==0x2043594:self.queries.append(self.r[1])
  if a==0x2046e9c:pass # state17's actor+B4 stun visual animation; no gameplay state read in this audit
  elif a==0x21121a0:self.r[0]=int(self.inside)
  elif a==0x21121f0:self.outcomes+=1;self.r[0]=1
  else:super().call(a)
def main():
 rom=NdsRom(Path(sys.argv[1]));assert rom.sha256=="2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234"
 rows=[];checks=[]
 for state in (17,19):
  for counter in (1,2):
   for event,inside in ((-1,False),(46,False),(54,True),(56,True),(55,False),(55,True),(58,False),(58,True)):
    m=StatusArm(rom,state,inside);m.write(INNER+0x10,counter)
    if event>=0:m.write(PARENT+0x18,event)
    frame=m.tick();after=frame['after'];expected=9 if event==46 else 1 if counter==1 or (event in(55,58) and inside) else state
    expected_fatigue=101 if expected==1 else 100
    label=f"state{state}_counter{counter}_event{event}_inside{inside}"
    checks.extend([dict(name=label+"/state",actual=after['state'],expected=expected,passed=after['state']==expected),dict(name=label+"/fatigue",actual=after['fatigue'],expected=expected_fatigue,passed=after['fatigue']==expected_fatigue)])
    if event in(54,56):checks.append(dict(name=label+"/unsupported_query",actual=event in m.queries,expected=False,passed=event not in m.queries))
    rows.append(dict(name=label,state=state,counter=counter,event=event,inRange=inside,queries=m.queries,outcomeCalls=m.outcomes,steps=m.steps,frame=frame))
 report=dict(generatedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),romSha256=rom.sha256,passed=all(c['passed'] for c in checks),caseCount=len(rows),checkCount=len(checks),checks=checks,cases=rows,scope="Actual original parent210EDFC + inner211097C + FSM20435A8 + state17/19 transition and selected-state update + poison/HP/hunger + parent timers. Physical movement/rendering (including stun visual animation2046E9C)/RNG and gun effect helper are bounded dependencies inherited from CommonArm. Final field outcome is controlled idle1, so this proves event/expiry/update order, not subtype resistance.")
 out=Path(__file__).resolve().parents[1]/'Validation'/'NdsStatusExpiryOrder_2026-11-26.json';out.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
 print(json.dumps({k:report[k] for k in ('passed','caseCount','checkCount')}));assert report['passed']
if __name__=='__main__':main()
