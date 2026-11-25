"""Run production gun cartridge/cadence or archive checks without a Unity Editor.
Requires compile_projectz.py to have successfully compiled the current source first.
Tests no Unity native APIs, targeting, physics, status effects or rendering.
"""
from pathlib import Path
import hashlib
import json
import os
import shutil
import struct
import subprocess
import tempfile


def managed(path):
    try:
        with path.open("rb") as stream:
            stream.seek(0x3c)
            pe = struct.unpack("<I", stream.read(4))[0]
            stream.seek(pe)
            if stream.read(4) != b"PE\0\0":
                return False
            optional = pe + 24
            stream.seek(optional)
            magic = struct.unpack("<H", stream.read(2))[0]
            if magic not in (0x10b, 0x20b):
                return False
            stream.seek(optional + (112 if magic == 0x20b else 96) + 14 * 8)
            rva, size = struct.unpack("<II", stream.read(8))
            return rva != 0 and size != 0
    except (OSError, struct.error):
        return False


def run(suite="guns"):
    root = Path(__file__).resolve().parents[2]
    summary = json.loads((root / "Document/Validation/NdsParity_Compile.json").read_text())
    if not summary.get("passed"):
        raise RuntimeError("Compile current production source with compile_projectz.py first.")
    compiled = Path(summary["output"]) / "Assembly-CSharp.dll"
    version = (root / "Client/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(":", 1)[1].strip()
    data = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor" / version / "Editor/Data"
    runtime = max((data / "NetCoreRuntime/shared/Microsoft.NETCore.App").iterdir(),
                  key=lambda p: tuple(map(int, p.name.split("."))))
    build = Path(tempfile.mkdtemp(prefix="ProjectZ_GunValidation_"))
    assembly = build / "ManagedValidation.dll"
    shutil.copy2(compiled, build / compiled.name)
    for name in ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll"):
        shutil.copy2(data / "Managed/UnityEngine" / name, build / name)
    (build / "ManagedValidation.runtimeconfig.json").write_text(json.dumps({
        "runtimeOptions": {"tfm": "net6.0", "framework": {
            "name": "Microsoft.NETCore.App", "version": runtime.name}}}))
    arguments = ["/noconfig", "/nostdlib+", "/target:exe", "/langversion:latest", "/nologo", "/utf8output",
                 "/preferreduilang:en-US", '/out:"' + str(assembly) + '"']
    arguments += ['/reference:"' + str(path) + '"' for path in runtime.glob("*.dll") if managed(path)]
    arguments += ['/reference:"' + str(compiled) + '"',
                  '/reference:"' + str(data / "Managed/UnityEngine/UnityEngine.CoreModule.dll") + '"',
                  '"' + str(root / ("Document/Tools/HuntingGunStandaloneValidation.cs" if suite == "guns" else "Document/Tools/HuntingArchiveStandaloneValidation.cs")) + '"']
    import re
    production_response = Path(summary["results"][0]["response"]).read_text(encoding="utf-8-sig")
    dependency = re.search(r'-r:"([^"]*Newtonsoft.Json.dll)"', production_response)
    if dependency:
        json_library = root / "Client" / dependency.group(1)
        shutil.copy2(json_library, build / "Newtonsoft.Json.dll")
        arguments.append('/reference:"' + str(json_library) + '"')
    response = build / "compile.rsp"
    response.write_text("\n".join(arguments), encoding="utf-8")
    dotnet = data / "NetCoreRuntime/dotnet.exe"
    compiler = subprocess.run([str(dotnet), str(data / "DotNetSdkRoslyn/csc.dll"), "@" + str(response)],
                              capture_output=True, text=True, encoding="utf-8", errors="replace")
    if compiler.returncode:
        raise RuntimeError(compiler.stdout + compiler.stderr)
    result = subprocess.run([str(dotnet), str(assembly)], capture_output=True, text=True,
                            encoding="utf-8", errors="replace")
    report = ("Assembly: " + str(compiled) + "\nSHA-256: " +
              hashlib.sha256(compiled.read_bytes()).hexdigest() + "\n" + result.stdout + result.stderr)
    (root / ("Document/Validation/HuntingGun_Standalone_Validation.txt" if suite == "guns" else "Document/Validation/HuntingArchive_Standalone_Validation.txt")).write_text(report, encoding="utf-8")
    print(report)
    return result.returncode


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--suite", choices=["guns", "archive"], default="guns")
    raise SystemExit(run(parser.parse_args().suite))
