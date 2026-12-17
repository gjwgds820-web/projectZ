"""Build production enclosure rules and compare against the stored ARM oracle offline."""
from datetime import datetime, timezone
from pathlib import Path
import hashlib
import json
import os
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from validate_nds_encounters import managed


def main():
    root = Path(__file__).resolve().parents[2]
    production = root / "Client/Assets/ProjectZ/Scripts/Hunting/Simulation/NdsEnclosureRules.cs"
    runner = root / "Document/Tools/NdsEnclosureStandaloneValidation.cs"
    evidence = root / "Document/Research/HuntingRope_EnclosureOracle.json"
    version = (root / "Client/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(":", 1)[1].strip()
    unity = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor" / version / "Editor/Data"
    runtime = max((unity / "NetCoreRuntime/shared/Microsoft.NETCore.App").iterdir(), key=lambda p: tuple(map(int, p.name.split("."))))
    build = Path(tempfile.mkdtemp(prefix="ProjectZ_EnclosureValidation_"))
    assembly = build / "EnclosureValidation.dll"
    (build / "EnclosureValidation.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net6.0", "framework": {"name": "Microsoft.NETCore.App", "version": runtime.name}}}), encoding="utf-8")
    arguments = ["/nostdlib+", "/target:exe", "/langversion:latest", "/nologo", "/utf8output", "/preferreduilang:en-US", '/out:"' + str(assembly) + '"']
    arguments += ['/reference:"' + str(path) + '"' for path in runtime.glob("*.dll") if managed(path)]
    arguments += ['"' + str(production) + '"', '"' + str(runner) + '"']
    response = build / "compile.rsp"
    response.write_text("\n".join(arguments), encoding="utf-8")
    dotnet = unity / "NetCoreRuntime/dotnet.exe"
    compiler = subprocess.run([str(dotnet), str(unity / "DotNetSdkRoslyn/csc.dll"), "/noconfig", "@" + str(response)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    report = "UTC: " + datetime.now(timezone.utc).isoformat() + "\n"
    for path in (production, runner, evidence):
        report += str(path.relative_to(root)) + " SHA-256: " + hashlib.sha256(path.read_bytes()).hexdigest() + "\n"
    report += "Build directory: " + str(build) + "\n" + compiler.stdout + compiler.stderr
    code = compiler.returncode
    if not code:
        result = subprocess.run([str(dotnet), str(assembly), str(evidence)], capture_output=True, text=True, encoding="utf-8", errors="replace")
        report += result.stdout + result.stderr
        code = result.returncode
    (root / "Document/Validation/NdsEnclosure_Standalone_Validation.txt").write_text(report, encoding="utf-8")
    print(report)
    return code


if __name__ == "__main__":
    raise SystemExit(main())
