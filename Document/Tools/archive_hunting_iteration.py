"""Archive one frozen Unity integration run without overwriting earlier evidence."""
import argparse, datetime, hashlib, json, shutil, zipfile
from pathlib import Path

root = Path(__file__).resolve().parents[2]
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('iteration', type=int)
a = p.parse_args()
folder = root / 'Document/Validation'
manifest_path = folder / f'Hunting_Iteration{a.iteration}_Source_Manifest.json'
manifest = json.loads(manifest_path.read_text(encoding='utf-8-sig'))
report_path = folder / 'Hunting_Unity_Integration.json'
report = json.loads(report_path.read_text(encoding='utf-8-sig'))
symbol_path = folder / f'Hunting_Iteration{a.iteration}_Unity_Symbols.json'
symbols = json.loads(symbol_path.read_text(encoding='utf-8-sig'))
assert symbols['passed']
assert report['loadedAssemblyId'] == symbols['assemblies'][0]['mvid']
assert report['loadedEditorAssemblyId'] == symbols['assemblies'][1]['mvid']
for name, expected in manifest['sourceHashes'].items():
    assert hashlib.sha256((root/name).read_bytes()).hexdigest() == expected, name
frozen = folder / f'Hunting_Unity_Integration_Iteration{a.iteration}_2026-11-26.json'
archive = folder / f'Hunting_Iteration{a.iteration}_Source_Snapshot.zip'
reports = folder / f'QA_{a.iteration:02d}_Execution_Reports'
assert not frozen.exists() and not archive.exists() and not reports.exists(), 'Evidence is immutable'
shutil.copy2(report_path, frozen)
with zipfile.ZipFile(archive, 'x', zipfile.ZIP_DEFLATED) as z:
    z.write(manifest_path, manifest_path.relative_to(root).as_posix())
    for name in manifest['sourceHashes']:
        z.write(root/name, name)
reports.mkdir()
started = datetime.datetime.fromisoformat(report['executedUtc'].replace('Z','+00:00')).timestamp()
count = 0
for source in folder.iterdir():
    if source.is_file() and source.suffix in ('.json','.txt') and source.stat().st_mtime >= started:
        shutil.copy2(source, reports/source.name)
        count += 1
print(json.dumps({'iteration':a.iteration,'passed':report['passed'],'failed':report['failed'], 'sourceHashes':len(manifest['sourceHashes']),'checkedSymbols':symbols['checkedDocuments'],'recentReports':count,'archive':str(archive)},indent=2))
