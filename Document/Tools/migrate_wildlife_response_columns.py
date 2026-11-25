"""Add explicit per-equipment response columns to the authored wildlife workbook.
Uses only stdlib OOXML editing; existing values and unrelated ZIP entries are preserved.
Run JSONConverter.exe afterwards; this script never fabricates converter output.
"""
from pathlib import Path
import hashlib
import json
import os
import uuid
import zipfile
import xml.etree.ElementTree as E

ROOT=Path(__file__).resolve().parents[2]
COLUMNS=['GunResistanceClass','BombResistanceClass','NativeResistance74','FoodResistanceClass','LightResistanceClass','DecoyResistanceClass','MineResistanceClass','SleepResistanceClass','PoisonResistanceClass','StunResistanceClass','BlindResistanceClass','MagnetResistanceClass']
NS='http://schemas.openxmlformats.org/spreadsheetml/2006/main'
E.register_namespace('x',NS)
E.register_namespace('r','http://schemas.openxmlformats.org/officeDocument/2006/relationships')
def tag(x): return '{'+NS+'}'+x
def column(n):
    result=''
    while n:
        n,rem=divmod(n-1,26); result=chr(65+rem)+result
    return result

def migrate():
    workbook=ROOT/'DataTable/Excel/Wildlife.xlsx'
    original=workbook.read_bytes()
    with zipfile.ZipFile(workbook) as archive:
        contents={i.filename:archive.read(i.filename) for i in archive.infolist()}
        infos=archive.infolist()
    sheet=E.fromstring(contents['xl/worksheets/sheet2.xml'])
    rows=sheet.find(tag('sheetData'))
    def value(cell):
        node=cell.find(tag('v'))
        return node.text if node is not None else ''
    headers=[value(c) for c in rows[0]]
    assert headers[0]=='AnimalId' and len(rows)==16, 'Unexpected authored Animal sheet layout'
    if all(c in headers for c in COLUMNS):
        print('Response columns already present; existing assignments preserved.'); return
    assert not any(c in headers for c in COLUMNS), 'Partial migration needs manual review'
    first=len(headers)+1
    for i,name in enumerate(COLUMNS,first):
        cell=E.SubElement(rows[0],tag('c'),{'r':column(i)+'1','s':'5','t':'str'})
        E.SubElement(cell,tag('v')).text=name
        for row in list(rows)[1:]:
            rn=int(row.get('r'))
            cell=E.SubElement(row,tag('c'),{'r':column(i)+str(rn),'s':'9' if rn%2==0 else '10','t':'n'})
            E.SubElement(cell,tag('v')).text='1'
    last=column(len(headers)+len(COLUMNS))
    cols=sheet.find(tag('cols'))
    E.SubElement(cols,tag('col'),{'min':str(first),'max':str(first+len(COLUMNS)-1),'width':'24','customWidth':'1'})
    validations=sheet.find(tag('dataValidations'))
    v=E.SubElement(validations,tag('dataValidation'),{'type':'whole','errorStyle':'stop','operator':'between','allowBlank':'0','showInputMessage':'1','showErrorMessage':'1','sqref':column(first)+'2:'+last+str(len(rows)),'promptTitle':'Equipment response class','prompt':'0..3. Default 1 is an authored ProjectZ assignment, not an NDS species mapping.','errorTitle':'Invalid class','error':'Enter an integer from 0 through 3.'})
    E.SubElement(v,tag('formula1')).text='0'
    E.SubElement(v,tag('formula2')).text='3'
    validations.set('count',str(len(validations)))
    contents['xl/worksheets/sheet2.xml']=E.tostring(sheet,encoding='utf-8',xml_declaration=True)
    matched=0
    for name,data in list(contents.items()):
        if not (name.startswith('xl/tables/') and name.endswith('.xml')): continue
        table=E.fromstring(data)
        table_cols=table.find(tag('tableColumns'))
        if table_cols is None or table_cols[0].get('name')!='AnimalId': continue
        matched+=1
        assert len(table_cols)==len(headers)
        table.set('ref','A1:'+last+str(len(rows)))
        auto_filter=table.find(tag('autoFilter'))
        if auto_filter is not None: auto_filter.set('ref',table.get('ref'))
        for i,col in enumerate(COLUMNS,first): E.SubElement(table_cols,tag('tableColumn'),{'id':str(i),'name':col})
        table_cols.set('count',str(len(table_cols)))
        contents[name]=E.tostring(table,encoding='utf-8',xml_declaration=True)
    assert matched==1, 'Expected one Animal table'
    backup=ROOT/'DataTable/Backups'/('Wildlife_before_response_columns_'+hashlib.sha256(original).hexdigest()[:12]+'.xlsx')
    if not backup.exists(): backup.write_bytes(original)
    temporary=workbook.with_name('Wildlife_migration_'+uuid.uuid4().hex+'.xlsx')
    try:
        with zipfile.ZipFile(temporary,'w',compression=zipfile.ZIP_DEFLATED) as archive:
            for info in infos: archive.writestr(info,contents[info.filename])
        with zipfile.ZipFile(temporary) as archive: assert archive.testzip() is None
        os.replace(temporary,workbook)
    finally:
        if temporary.exists(): temporary.unlink()
    print('Added12 response classes to15 authored animals; all initial assignments=1.')
    print('Other Animal values and SpawnGroup/SpawnEntry are preserved.')

if __name__=='__main__': migrate()
