"""Verify Unity assembly/PDB checksums against the frozen ProjectZ source manifest."""
import argparse
import json
from pathlib import Path
import subprocess

SCRIPT = r"""
$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::LoadFrom('C:\Program Files\Unity\Hub\Editor\6000.3.11f1\Editor\Data\Managed\Unity.Cecil.dll')
$root = '__ROOT__'
$manifest = Get-Content -LiteralPath ($root + '/Document/Validation/Hunting_Iteration__ITER___Source_Manifest.json') -Raw | ConvertFrom-Json
$reports = @()
function FileHash([string]$file, [string]$algorithm) {
    $hash = [Security.Cryptography.HashAlgorithm]::Create($algorithm)
    try { [BitConverter]::ToString($hash.ComputeHash([IO.File]::ReadAllBytes($file))).Replace('-', '').ToLowerInvariant() } finally { $hash.Dispose() }
}
function Collect-Documents($t, $documents) {
    foreach ($m in $t.Methods) {
        foreach ($point in $m.DebugInformation.SequencePoints) {
            if ($null -ne $point.Document) { $documents[$point.Document.Url] = $point.Document }
        }
    }
    foreach ($nested in $t.NestedTypes) { Collect-Documents $nested $documents }
}
foreach ($name in @('Assembly-CSharp', 'Assembly-CSharp-Editor')) {
    $path = $root + '/Client/Library/ScriptAssemblies/' + $name + '.dll'
    $rp = New-Object Mono.Cecil.ReaderParameters
    $rp.ReadSymbols = $true
    $rp.InMemory = $true
    $a = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($path, $rp)
    try {
        $documents = @{}
        foreach ($t in $a.MainModule.Types) { Collect-Documents $t $documents }
        $checks = @()
        foreach ($doc in $documents.Values) {
            $file = $doc.Url.Replace('\', '/')
            if (-not [IO.Path]::IsPathRooted($file)) { $file = $root + '/Client/' + $file }
            if (-not $file.StartsWith($root + '/Client/Assets/ProjectZ/', [StringComparison]::OrdinalIgnoreCase)) { continue }
            $relative = $file.Substring($root.Length + 1)
            $algorithm = $doc.HashAlgorithm.ToString().ToUpperInvariant()
            if ($algorithm -notin @('SHA1','SHA256')) { throw ('Unsupported source checksum: ' + $algorithm) }
            $expected = [BitConverter]::ToString($doc.Hash).Replace('-', '').ToLowerInvariant()
            $actual = (FileHash $file $algorithm)
            $current = (FileHash $file 'SHA256')
            $frozen = $manifest.sourceHashes.PSObject.Properties[$relative].Value
            $checks += [pscustomobject]@{path=$relative; algorithm=$algorithm; symbolHash=$expected; actualHash=$actual; matches=($expected -eq $actual -and $current -eq $frozen)}
        }
        $reports += [pscustomobject]@{name=$name; mvid=$a.MainModule.Mvid.ToString(); dllHash=(FileHash $path 'SHA256'); checks=$checks}
    } finally { $a.Dispose() }
}
$allChecks = @($reports | ForEach-Object { $_.checks })
$failed = @($allChecks | Where-Object { -not $_.matches })
$result = [pscustomobject]@{iteration=__ITER__; executedUtc=[DateTime]::UtcNow.ToString('O'); passed=($failed.Count -eq 0 -and $allChecks.Count -gt 0); checkedDocuments=$allChecks.Count; assemblies=$reports; mismatches=$failed}
$output = $root + '/Document/Validation/Hunting_Iteration__ITER___Unity_Symbols.json'
[IO.File]::WriteAllText($output, ($result | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding($false)))
[pscustomobject]@{passed=$result.passed; checkedDocuments=$allChecks.Count; mvids=@($reports | ForEach-Object { $_.mvid }); mismatches=$failed} | ConvertTo-Json -Depth 5
if (-not $result.passed) { exit 1 }
"""

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('iteration',type=int)
    args = p.parse_args()
    root = Path(__file__).resolve().parents[2]
    script = SCRIPT.replace('__ROOT__',root.as_posix().replace("'","''")).replace('__ITER__',str(args.iteration))
    return subprocess.run(['powershell','-NoProfile','-Command',script],cwd=root).returncode

if __name__ == '__main__':
    raise SystemExit(main())
