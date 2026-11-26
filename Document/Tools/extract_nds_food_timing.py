"""Extract numeric eating animation timing from user-supplied YDIK image.
Exports durations only, never NANR files, frames, images, or other asset payloads.
"""
from pathlib import Path
import argparse,json,struct,sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom
ROOT=Path(__file__).resolve().parents[2]
def extract(rompath):
 r=NdsRom(rompath)
 def string(address):
  value=bytearray()
  while r.u8(address):value.append(r.u8(address));address+=1
  return value.decode('ascii')
 def animation(data,index):
  bank=0x18
  nseq,nframes,seqoff,frameoff,contentoff=struct.unpack_from('<HHIII',data,bank)
  if index>=nseq:raise ValueError('Eating sequence missing')
  count,start,kind,mode,offset=struct.unpack_from('<HHIII',data,bank+seqoff+index*16)
  if not 0<=start<count:raise ValueError('Invalid animation loop index')
  durations=[struct.unpack_from('<H',data,bank+frameoff+offset+i*8+4)[0] for i in range(count)]
  if any(t<=0 for t in durations):raise ValueError('Non-positive animation duration')
  return dict(SequenceIndex=index,FrameDurationsTicks=durations,LoopStartFrame=start,PlayMode=mode,
   FirstFrame1AfterAnimationTicks=durations[0] if count>=2 else None,CycleTicks=sum(durations[start:]),HasFrame1=count>=2)
 rows=[]
 for species in range(8,224):
  address=0x020c0894+species*132;resource=string(r.u32(address+4));filename='digimon/'+resource+'_main.nanr'
  data=r.file(filename)
  if data[:4]!=b'RNAN' or data[16:20]!=b'KNBA':raise ValueError('Unexpected NANR signature')
  rows.append(dict(SpeciesId=species,Name=string(r.u32(address)),ResourceKey=resource,Stage=r.u32(address+12),
   NormalEating=animation(data,14),MarkedEating=animation(data,24)))
 evidence=dict(RomSha256=r.sha256,SpeciesTable='0x020c0894',RecordStride=132,SpeciesCount=len(rows),Species=rows,
  Scope='Numeric NANR timing metadata only. SDK animation update increments one tick and advances when counter >= frame duration. Game eating FSM versus renderer update order requires separate verification.',
  Anchors=dict(EatingHandler='0x02113b94..0x02113d4c',AnimationIncrement='0x0202d61c',AnimationDurationBoundary='0x0202d7b0'),
  MarkedSelection='Actor parent +0x118 is the persistent rope mark (event35 set at 0x0210f6d8, event20 clear at 0x021143d4..0x021143f4). Nonzero selects sequence24; Target.IsBound is the matching state, independent of grip/HP0/capture attempt.')
 output=ROOT/'Document/Research/NdsHunting_FoodTiming.json';output.write_text(json.dumps(evidence,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 exceptions={label:[{'SpeciesId':p['SpeciesId'],**p[label]} for p in rows if p[label]['FrameDurationsTicks']!=[25,31]] for label in ('NormalEating','MarkedEating')}
 report=dict(Passed=True,SpeciesCount=len(rows),NormalExceptions=exceptions['NormalEating'],MarkedExceptions=exceptions['MarkedEating'],
  LoopStarts=sorted({p[label]['LoopStartFrame'] for p in rows for label in exceptions}),PlayModes=sorted({p[label]['PlayMode'] for p in rows for label in exceptions}))
 (ROOT/'Document/Validation/Nds_FoodTiming_Extraction.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8');print(json.dumps(report))
if __name__=='__main__':
 parser=argparse.ArgumentParser();parser.add_argument('rom');extract(parser.parse_args().rom)
