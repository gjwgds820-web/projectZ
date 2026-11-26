"""Freeze or verify ProjectZ hunting code/data inputs for an explicit QA iteration."""
import argparse
import datetime
import hashlib
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]
DEFINITION_HASH = '1bec98bf5ba6f1a6ec95411a6b23b70150138c07f1d5e43113bf825a8676f287'

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('iteration', type=int)
    parser.add_argument('--verify', action='store_true')
    args = parser.parse_args()
    output = ROOT / f'Document/Validation/Hunting_Iteration{args.iteration}_Source_Manifest.json'
    if args.verify:
        report = json.loads(output.read_text(encoding='utf-8-sig'))
        changed = [name for name, expected in report['sourceHashes'].items()
                   if not (ROOT / name).is_file() or digest(ROOT / name) != expected]
        known = set(report['sourceHashes'])
        added = [p.relative_to(ROOT).as_posix() for p in (ROOT / 'Client/Assets/ProjectZ').rglob('*.cs')
                 if p.relative_to(ROOT).as_posix() not in known]
        print(json.dumps({'passed': not changed and not added, 'checked': len(known),
                          'changed': changed, 'addedCode': added}, indent=2))
        return int(bool(changed or added))
    if output.exists():
        raise SystemExit(f'Refusing to overwrite an immutable iteration manifest: {output}')
    baseline = ROOT / 'Document/Validation/Hunting_Iteration3_Source_Manifest.json'
    paths = {ROOT / p for p in json.loads(baseline.read_text())['sourceHashes']}
    for pattern in ('*.cs', '*.json'):
        paths.update((ROOT / 'Client/Assets/ProjectZ').rglob(pattern))
    for folder, pattern in (('DataTable/Excel','*.xlsx'), ('DataTable/Json','*.json')):
        paths.update((ROOT / folder).glob(pattern))
    paths.update(ROOT / p for p in ('Client/Packages/manifest.json','Client/ProjectSettings/ProjectVersion.txt'))
    paths = sorted(p for p in paths if p.is_file())
    report = {'iteration': args.iteration, 'createdUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
              'definitionHash': DEFINITION_HASH,
              'baseCommit': subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,text=True).strip(),
              'sourceHashes': {p.relative_to(ROOT).as_posix(): digest(p) for p in paths}}
    output.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8')
    print(f'Iteration {args.iteration}: frozen {len(paths)} inputs in {output}')
    return 0

if __name__ == '__main__':
    raise SystemExit(main())
