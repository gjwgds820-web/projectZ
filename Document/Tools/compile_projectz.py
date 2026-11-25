"""Compile current ProjectZ C# with the installed Unity compiler, without launching Editor.
This checks managed compilation only. It does not validate Play Mode, assets or licensing.
Uses Unity-generated response files and writes assemblies into the temporary directory.
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile


def run(root, editor):
    client = root / "Client"
    output = Path(tempfile.mkdtemp(prefix="ProjectZ_Compile_"))
    reports = root / "Document" / "Validation"
    reports.mkdir(parents=True, exist_ok=True)
    results = []
    for assembly in ("Assembly-CSharp", "Assembly-CSharp-Editor"):
        candidates = list((client / "Library/Bee/artifacts").glob("*/" + assembly + ".rsp"))
        if not candidates:
            raise RuntimeError("Unity-generated response file missing for " + assembly)
        source = max(candidates, key=lambda path: path.stat().st_mtime)
        lines, included = [], set()
        for line in source.read_text(encoding="utf-8-sig").splitlines():
            if line.startswith("-out:"):
                line = '-out:"' + (output / (assembly + ".dll")).as_posix() + '"'
            elif line.startswith("-refout:"):
                line = '-refout:"' + (output / (assembly + ".ref.dll")).as_posix() + '"'
            elif assembly.endswith("-Editor") and line.startswith("-r:") and (
                line.endswith('/Assembly-CSharp.dll"') or line.endswith('/Assembly-CSharp.ref.dll"')):
                line = '-r:"' + (output / "Assembly-CSharp.dll").as_posix() + '"'
            if line.startswith('"Assets/') and line.endswith('.cs"'):
                if not (client / line[1:-1]).is_file():
                    continue
                included.add(line[1:-1])
            lines.append(line)
        for path in sorted((client / "Assets/ProjectZ").rglob("*.cs")):
            relative = path.relative_to(client).as_posix()
            # ProjectZ currently uses the predefined assemblies. Respect any future asmdefs.
            custom_assembly = any(list(parent.glob("*.asmdef")) for parent in path.parents
                                  if parent.is_relative_to(client / "Assets"))
            if not custom_assembly and ("Editor" in path.relative_to(client).parts) == assembly.endswith("-Editor") and relative not in included:
                lines.append('"' + relative + '"')
                included.add(relative)
        response = output / (assembly + ".rsp")
        response.write_text("\n".join(lines), encoding="utf-8")
        process = subprocess.run([str(editor / "NetCoreRuntime/dotnet.exe"),
                                  str(editor / "DotNetSdkRoslyn/csc.dll"), "@" + str(response)],
                                 cwd=client, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                 text=True, encoding="utf-8", errors="replace")
        log = reports / ("NdsParity_" + assembly + "_Compile.log")
        log.write_text(process.stdout, encoding="utf-8")
        results.append({"assembly": assembly, "exit_code": process.returncode,
                        "sources": len(included), "log": str(log), "response": str(response)})
        print(assembly + ": " + ("PASS" if process.returncode == 0 else "FAIL"))
        if process.stdout:
            print(process.stdout)
        if process.returncode != 0:
            break
    summary = {"kind": "managed_compilation_only", "output": str(output), "results": results,
               "passed": len(results) == 2 and all(result["exit_code"] == 0 for result in results)}
    (reports / "NdsParity_Compile.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    return 0 if summary["passed"] else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--unity-data", type=Path)
    args = parser.parse_args()
    if args.unity_data is None:
        version = (args.root / "Client/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(":", 1)[1].strip()
        args.unity_data = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor" / version / "Editor/Data"
    raise SystemExit(run(args.root.resolve(), args.unity_data.resolve()))
