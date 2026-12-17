"""Check the compiled production encounter parser with real converter JSON offline.

Run only after compile_projectz.py has successfully compiled current source.
No Unity native calls, installations, network calls, or project settings changes.
"""
from datetime import datetime, timezone
from pathlib import Path
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from validate_hunting_managed import managed


def main():
    root = Path(__file__).resolve().parents[2]
    summary = json.loads((root / "Document/Validation/NdsParity_Compile.json").read_text(encoding="utf-8-sig"))
    if not summary.get("passed"):
        raise RuntimeError("Compile current production source with compile_projectz.py first.")
    compiled = Path(summary["output"]) / "Assembly-CSharp.dll"
    sources = [root / "Client/Assets/ProjectZ/Scripts/Hunting/HuntingEncounterTable.cs",
               root / "Client/Assets/ProjectZ/Scripts/Hunting/Simulation/NdsEncounterRules.cs"]
    for source in sources:
        if source.stat().st_mtime_ns > compiled.stat().st_mtime_ns:
            raise RuntimeError("Production DLL predates " + source.name + "; recompile first.")
    converted = root / "DataTable/Json/NOAH_HuntingEncounter.xlsx.json"
    evidence = root / "Document/Research/NdsHunting_EncounterTables.json"
    runner = root / "Document/Tools/HuntingEncounterTableStandaloneValidation.cs"
    version = (root / "Client/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(":", 1)[1].strip()
    unity = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor" / version / "Editor/Data"
    runtime = max((unity / "NetCoreRuntime/shared/Microsoft.NETCore.App").iterdir(), key=lambda p: tuple(map(int, p.name.split("."))))
    build = Path(tempfile.mkdtemp(prefix="ProjectZ_EncounterTableValidation_"))
    assembly = build / "EncounterTableValidation.dll"
    shutil.copy2(compiled, build / compiled.name)
    for name in ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll"):
        shutil.copy2(unity / "Managed/UnityEngine" / name, build / name)
    production_response = Path(summary["results"][0]["response"]).read_text(encoding="utf-8-sig")
    dependency = re.search(r'-r:"([^"]*Newtonsoft.Json.dll)"', production_response)
    if not dependency:
        raise RuntimeError("Compiled project Newtonsoft reference not found.")
    json_library = root / "Client" / dependency.group(1)
    shutil.copy2(json_library, build / "Newtonsoft.Json.dll")
    (build / "EncounterTableValidation.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net6.0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime.name}}}), encoding="utf-8")
    arguments = ["/nostdlib+", "/target:exe", "/langversion:latest", "/nologo", "/utf8output", "/preferreduilang:en-US", '/out:"' + str(assembly) + '"']
    arguments += ['/reference:"' + str(path) + '"' for path in runtime.glob("*.dll") if managed(path)]
    arguments += ['/reference:"' + str(path) + '"' for path in (compiled, json_library, unity / "Managed/UnityEngine/UnityEngine.CoreModule.dll")]
    arguments += ['"' + str(runner) + '"']
    response = build / "compile.rsp"
    response.write_text("\n".join(arguments), encoding="utf-8")
    dotnet = unity / "NetCoreRuntime/dotnet.exe"
    result = subprocess.run([str(dotnet), str(unity / "DotNetSdkRoslyn/csc.dll"), "/noconfig", "@" + str(response)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    report = "UTC: " + datetime.now(timezone.utc).isoformat() + "\nAssembly: " + str(compiled) + "\n"
    for path in [compiled, *sources, converted, evidence, runner]:
        report += str(path) + " SHA-256: " + hashlib.sha256(path.read_bytes()).hexdigest() + "\n"
    report += "Build directory: " + str(build) + "\n" + result.stdout + result.stderr
    code = result.returncode
    if not code:
        result = subprocess.run([str(dotnet), str(assembly), str(converted), str(evidence)], capture_output=True, text=True, encoding="utf-8", errors="replace")
        report += result.stdout + result.stderr
        code = result.returncode
    (root / "Document/Validation/HuntingEncounterTable_Standalone_Validation.txt").write_text(report, encoding="utf-8")
    print(report)
    return code


if __name__ == "__main__":
    raise SystemExit(main())
