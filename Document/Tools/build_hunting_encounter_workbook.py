"""Rebuild native encounter Excel and run JSONConverter, with exact row verification."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
from xml.etree import ElementTree as E
import hashlib, json, subprocess, uuid
ROOT=Path(__file__).resolve().parents[2]
NS='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
REL='http://schemas.openxmlformats.org/package/2006/relationships'
OREL='http://schemas.openxmlformats.org/officeDocument/2006/relationships'
def col(n):
 s=''
 while n:
  n,d=divmod(n-1,26); s=chr(65+d)+s
 return s
def sheet(rows):
 s=E.Element('worksheet',xmlns=NS)
 v=E.SubElement(E.SubElement(s,'sheetViews'),'sheetView',workbookViewId='0')
 E.SubElement(v,'pane',ySplit='1',topLeftCell='A2',activePane='bottomLeft',state='frozen')
 columns=E.SubElement(s,'cols')
 for x in range(1,len(rows[0])+1): E.SubElement(columns,'col',min=str(x),max=str(x),width='24',customWidth='1')
 data=E.SubElement(s,'sheetData')
 for y,values in enumerate(rows,1):
  r=E.SubElement(data,'row',r=str(y))
  for x,value in enumerate(values,1):
   c=E.SubElement(r,'c',r=col(x)+str(y),t='inlineStr')
   E.SubElement(E.SubElement(c,'is'),'t').text=str(value)
 E.SubElement(s,'autoFilter',ref='A1:'+col(len(rows[0]))+str(len(rows)))
 return E.tostring(s,encoding='utf-8',xml_declaration=True)
def write_workbook(path,sheets):
 t=E.Element('Types',xmlns='http://schemas.openxmlformats.org/package/2006/content-types')
 E.SubElement(t,'Default',Extension='rels',ContentType='application/vnd.openxmlformats-package.relationships+xml')
 E.SubElement(t,'Default',Extension='xml',ContentType='application/xml')
 E.SubElement(t,'Override',PartName='/xl/workbook.xml',ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml')
 b=E.Element('workbook',xmlns=NS); bs=E.SubElement(b,'sheets'); rel=E.Element('Relationships',xmlns=REL)
 with ZipFile(path,'w',ZIP_DEFLATED) as z:
  for i,(name,rows) in enumerate(sheets,1):
   E.SubElement(bs,'sheet',name=name,sheetId=str(i),attrib={'{'+OREL+'}id':'rId'+str(i)})
   E.SubElement(rel,'Relationship',Id='rId'+str(i),Type=OREL+'/worksheet',Target='worksheets/sheet'+str(i)+'.xml')
   E.SubElement(t,'Override',PartName='/xl/worksheets/sheet'+str(i)+'.xml',ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml')
   z.writestr('xl/worksheets/sheet'+str(i)+'.xml',sheet(rows))
  for name,node in [('xl/workbook.xml',b),('xl/_rels/workbook.xml.rels',rel),('[Content_Types].xml',t)]:
   z.writestr(name,E.tostring(node,encoding='utf-8',xml_declaration=True))
  z.writestr('_rels/.rels','<Relationships xmlns="'+REL+'"><Relationship Id="rId1" Type="'+OREL+'/officeDocument" Target="xl/workbook.xml"/></Relationships>')
def meta(path,folder=False):
 p=Path(str(path)+'.meta')
 if not p.exists(): p.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n'+('folderAsset: yes\n' if folder else ''),encoding='utf-8')
def run():
 native=json.loads((ROOT/'Document/Research/NdsHunting_EncounterTables.json').read_text(encoding='utf-8-sig'))
 tables=native['encounters']['rows']; clock=native['clock']
 mh=['RomSha256','SeasonsPerYear','DaysPerSeason','HoursPerDay','MinutesPerHour','PointerTable']
 md=[native['romSha256'],clock['seasonsPerYear'],clock['daysPerSeason'],clock['hoursPerDay'],clock['minutesPerHour'],native['encounters']['pointerTable']]
 th=['TableIndex','MapVariantId','RegionPairIndex','SeasonIndex','BasePopulation','MapResource','RecordAddress']
 tr=[[r[h[0].lower()+h[1:]] for h in th] for r in tables]
 eh=['TableIndex','SpeciesId','BaseWeight','RawPacked']; er=[[r['tableIndex'],e['speciesId'],e['baseWeight'],e['rawPacked']] for r in tables for e in r['entries']]
 overview=[['항목','설명'],['용도','32개 맵 변형 x 4계절 원본 출현 데이터'],['실제 동물','원본 종과 ProjectZ 동물의 대응은 없음. 실제 종 확률은 Wildlife.xlsx 사용'],['계절','0=봄 / 1=여름 / 2=가을 / 3=겨울, 8일마다 변경'],['현재 사냥터','MapVariantId=0 기본 수 12/10/8/6 + 같은 종 추가 생성'],['반영 방법','Excel 수정 후 JSONConverter.exe 변환. JSON 직접 수정 금지']]
 sheets=[('overview',overview),('Metadata',[mh,md]),('EncounterTable',[th]+tr),('EncounterEntry',[eh]+er)]
 excel=ROOT/'DataTable/Excel/NOAH_HuntingEncounter.xlsx'; write_workbook(excel,sheets)
 exe=ROOT/'DataTable/xlcsToJson/Build/JSONConverter.exe'; log=ROOT/'Document/Validation/HuntingEncounter_Converter.txt'
 subprocess.run([str(exe),'--input',str(excel),'--output',str(ROOT/'DataTable/Json'),'--log',str(log)],check=True)
 output=ROOT/'DataTable/Json/NOAH_HuntingEncounter.xlsx.json'; result=json.loads(output.read_text(encoding='utf-8-sig'))
 for name,rows in sheets[1:]:
  if result.get(name)!=[dict(zip(rows[0],map(str,r))) for r in rows[1:]]: raise AssertionError('Converter mismatch: '+name)
 asset=ROOT/'Client/Assets/ProjectZ/Resources/Tables/NOAH_HuntingEncounter.json'; asset.parent.mkdir(parents=True,exist_ok=True); asset.write_bytes(output.read_bytes())
 meta(asset.parent.parent,True); meta(asset.parent,True); meta(asset); meta(ROOT/'Client/Assets/ProjectZ/MapEdit/Runtime/HuntingEncounterTable.cs')
 report={'passed':True,'converter_executed':str(exe),'native_tables':len(tr),'native_entries':len(er),'excel_sha256':hashlib.sha256(excel.read_bytes()).hexdigest(),'json_sha256':hashlib.sha256(output.read_bytes()).hexdigest(),'runtime_bytes_equal':output.read_bytes()==asset.read_bytes(),'scope':'Exact source evidence through Excel and real converter. Native IDs do not map to ProjectZ prefabs. No Unity Play Mode assertion.'}
 (ROOT/'Document/Validation/HuntingEncounter_Table_Validation.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8'); print(json.dumps(report))
if __name__=='__main__': run()
