"""Add explicit habitat-selection weights; preserve all existing wildlife balance columns."""
from pathlib import Path
from zipfile import ZipFile
from xml.etree import ElementTree as E
import json, hashlib, subprocess, io
ROOT=Path(__file__).resolve().parents[2]
NS='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
E.register_namespace('x',NS)
E.register_namespace('r','http://schemas.openxmlformats.org/officeDocument/2006/relationships')
def tag(n): return '{'+NS+'}'+n
def set_cell(row,ref,value):
 cell=next((c for c in row if c.get('r')==ref),None)
 if cell is None: cell=E.SubElement(row,tag('c'),r=ref)
 for child in list(cell): cell.remove(child)
 cell.set('t','inlineStr'); E.SubElement(E.SubElement(cell,tag('is')),tag('t')).text=str(value)
def run():
 excel=ROOT/'DataTable/Excel/Wildlife.xlsx'; before=excel.read_bytes()
 previous=json.loads((ROOT/'DataTable/Json/Wildlife.xlsx.json').read_text(encoding='utf-8-sig'))
 with ZipFile(io.BytesIO(before)) as zin:
  shared=[''.join(s.itertext()) for s in E.fromstring(zin.read('xl/sharedStrings.xml'))] if 'xl/sharedStrings.xml' in zin.namelist() else []
  def text(c):
   v=c.find(tag('v')); val=v.text if v is not None else ''.join(c.itertext())
   return shared[int(val)] if c.get('t')=='s' else val
  source=E.fromstring(zin.read('xl/worksheets/sheet3.xml')); rows=source.find(tag('sheetData'))
  header=list(rows)[0]; headers={text(c):c.get('r')[:-1] for c in header}
  if 'HabitatWeight' not in headers and len(headers)!=10: raise ValueError('SpawnGroup schema changed; review manually.')
  column=headers.get('HabitatWeight','K'); set_cell(header,column+'1','HabitatWeight')
  weights={'hunting_land':7,'hunting_sea':3}
  for row in list(rows)[1:]:
   identifier=text(next(c for c in row if c.get('r')==headers['GroupId']+row.get('r')))
   if identifier not in weights: raise ValueError('Unknown habitat group '+identifier)
   set_cell(row,column+row.get('r'),weights[identifier])
  dim=source.find(tag('dimension'))
  if dim is not None: dim.set('ref','A1:'+column+str(len(rows)))
  filt=source.find(tag('autoFilter'))
  if filt is not None: filt.set('ref','A1:'+column+str(len(rows)))
  overview=E.fromstring(zin.read('xl/worksheets/sheet1.xml')); overview_rows=overview.find(tag('sheetData'))
  for row in overview_rows:
   if row.get('r')=='4':
    for ref,value in [('A4','계절별 기본 수 + 같은 종 추가 생성'),('D4','육지 가중치'),('F4','바다 가중치')]: set_cell(row,ref,value)
   if row.get('r')=='6': set_cell(row,'A6','HabitatWeight 7:3은 서식지 선택 비중입니다. 출현 수는 NOAH_HuntingEncounter 계절표를 따르며 종 확률은 ProjectZ 설정입니다.')
  out=io.BytesIO()
  with ZipFile(out,'w') as zout:
   for item in zin.infolist():
    data=zin.read(item.filename)
    if item.filename=='xl/worksheets/sheet3.xml': data=E.tostring(source,encoding='utf-8',xml_declaration=True)
    elif item.filename=='xl/worksheets/sheet1.xml': data=E.tostring(overview,encoding='utf-8',xml_declaration=True)
    zout.writestr(item,data)
 excel.write_bytes(out.getvalue())
 exe=ROOT/'DataTable/xlcsToJson/Build/JSONConverter.exe'
 subprocess.run([str(exe),'--input',str(excel),'--output',str(ROOT/'DataTable/Json'),'--log',str(ROOT/'Document/Validation/Wildlife_HabitatWeight_Converter.txt')],check=True)
 result_path=ROOT/'DataTable/Json/Wildlife.xlsx.json'; result=json.loads(result_path.read_text(encoding='utf-8-sig'))
 if result['Animal']!=previous['Animal'] or result['SpawnEntry']!=previous['SpawnEntry']: raise AssertionError('Existing animal/entry values changed.')
 for old,new in zip(previous['SpawnGroup'],result['SpawnGroup']):
  if {k:v for k,v in old.items() if k!='HabitatWeight'}!={k:v for k,v in new.items() if k!='HabitatWeight'}: raise AssertionError('Existing group values changed.')
  if new['HabitatWeight']!=str(weights[new['GroupId']]): raise AssertionError('HabitatWeight mismatch')
 runtime=ROOT/'Client/Assets/ProjectZ/Data/Tables/Wildlife.json'; runtime.write_bytes(result_path.read_bytes())
 report={'passed':True,'animal_rows_preserved':len(result['Animal']),'spawn_entries_preserved':len(result['SpawnEntry']),'existing_group_values_preserved':True,'habitat_weights':weights,'json_sha256':hashlib.sha256(runtime.read_bytes()).hexdigest(),'runtime_bytes_equal':runtime.read_bytes()==result_path.read_bytes()}
 (ROOT/'Document/Validation/Wildlife_HabitatWeight_Validation.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8'); print(json.dumps(report))
if __name__=='__main__': run()
