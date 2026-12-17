"""Compile and check actual production calendar and seasonal population rules without Unity native APIs.
Uses existing Unity Roslyn/.NET runtime; no installation, network, ROM copying or emulator.
"""
from datetime import datetime, timezone
from pathlib import Path
import hashlib
import json
import os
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


def main():
    root = Path(__file__).resolve().parents[2]
    production = root / "Client/Assets/ProjectZ/Scripts/Hunting/Simulation/NdsEncounterRules.cs"
    runner = root / "Document/Tools/HuntingCalendarSpawnStandaloneValidation.cs"
    calendar = root / "Client/Assets/ProjectZ/Scripts/Hunting/HuntingCalendar.cs"
    timeline = root / "Client/Assets/ProjectZ/Scripts/Hunting/Simulation/HuntingSessionTimeline.cs"
    native_clock = root / "Client/Assets/ProjectZ/Scripts/Hunting/Simulation/NdsHuntingClock.cs"
    evidence = root / "Document/Research/NdsHunting_EncounterTables.json"
    version = (root / "Client/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(":", 1)[1].strip()
    unity = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor" / version / "Editor/Data"
    runtime = max((unity / "NetCoreRuntime/shared/Microsoft.NETCore.App").iterdir(),
                  key=lambda path: tuple(map(int, path.name.split("."))))
    build = Path(tempfile.mkdtemp(prefix="ProjectZ_EncounterValidation_"))
    assembly = build / "EncounterValidation.dll"
    (build / "EncounterValidation.runtimeconfig.json").write_text(json.dumps({
        "runtimeOptions": {"tfm": "net6.0", "framework": {
            "name": "Microsoft.NETCore.App", "version": runtime.name}}}), encoding="utf-8")
    arguments = ["/nostdlib+", "/target:exe", "/langversion:latest", "/nologo", "/utf8output",
                 "/preferreduilang:en-US", '/out:"' + str(assembly) + '"']
    arguments += ['/reference:"' + str(path) + '"' for path in runtime.glob("*.dll") if managed(path)]
    arguments += ['"' + str(path) + '"' for path in (production, calendar, timeline, native_clock, runner)]
    response = build / "compile.rsp"
    response.write_text("\n".join(arguments), encoding="utf-8")
    dotnet = unity / "NetCoreRuntime/dotnet.exe"
    compiler = subprocess.run([str(dotnet), str(unity / "DotNetSdkRoslyn/csc.dll"), "/noconfig", "@" + str(response)],
                              capture_output=True, text=True, encoding="utf-8", errors="replace")
    report = "UTC: " + datetime.now(timezone.utc).isoformat() + "\n"
    for path in (production, calendar, timeline, native_clock, runner, evidence):
        report += str(path.relative_to(root)) + " SHA-256: " + hashlib.sha256(path.read_bytes()).hexdigest() + "\n"
    report += "Build directory: " + str(build) + "\n"
    report += compiler.stdout + compiler.stderr
    exit_code = compiler.returncode
    if not exit_code:
        result = subprocess.run([str(dotnet), str(assembly), str(evidence)], capture_output=True, text=True,
                                encoding="utf-8", errors="replace")
        report += result.stdout + result.stderr
        exit_code = result.returncode
    destination = root / "Document/Validation/HuntingCalendarSpawn_Standalone_Validation.txt"
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_text(report, encoding="utf-8")
    print(report)
    return exit_code


if __name__ == "__main__":
    raise SystemExit(main())