# Run from an authorized Windows terminal. No force push, reset or credential changes.
[CmdletBinding()]
param([string]$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path)
$ErrorActionPreference = 'Stop'
function Invoke-ProjectGit {
    param([string[]]$GitArguments)
    $result = @(& git -C $ProjectRoot @GitArguments)
    if ($LASTEXITCODE -ne 0) { throw ('Git failed: ' + ($GitArguments -join ' ')) }
    return $result
}
try {
    $snapshot = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Hunting_Merge_Snapshot.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $allowed = @($snapshot.files | ForEach-Object { $_.path }) + @('Document/Tools/Complete_Hunting_Merge.ps1', 'Document/Tools/Hunting_Merge_Snapshot.json')
    $remote = (Invoke-ProjectGit -GitArguments @('remote','get-url','origin') | Out-String).Trim()
    if ($remote -ne $snapshot.origin) { throw 'Unexpected origin URL; stopped.' }
    $branch = (Invoke-ProjectGit -GitArguments @('branch','--show-current') | Out-String).Trim()
    if ($branch -ne 'main') { throw 'Expected main branch; stopped.' }
    foreach ($item in $snapshot.files) {
        $fullPath = Join-Path $ProjectRoot $item.path
        if (!(Test-Path -LiteralPath $fullPath -PathType Leaf)) { throw ('Missing file: ' + $item.path) }
        if ((Get-FileHash -LiteralPath $fullPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $item.sha256) {
            throw ('File changed since review; stopped: ' + $item.path)
        }
    }
    $changed = @(Invoke-ProjectGit -GitArguments @('diff','--name-only','HEAD','--'))
    $staged = @(Invoke-ProjectGit -GitArguments @('diff','--cached','--name-only','--'))
    $unexpected = @($changed + $staged | Where-Object { $_ -and $_ -notin $allowed } | Select-Object -Unique)
    if ($unexpected.Count) { throw ('Unreviewed changes; stopped: ' + ($unexpected -join ', ')) }
    $head = (Invoke-ProjectGit -GitArguments @('rev-parse','HEAD') | Out-String).Trim()
    $mergeHead = @(& git -C $ProjectRoot rev-parse -q --verify MERGE_HEAD)
    $hasMerge = $LASTEXITCODE -eq 0
    if ($hasMerge) {
        if ($head -ne $snapshot.head -or ($mergeHead -join '').Trim() -ne $snapshot.incoming) { throw 'Merge parents changed; stopped.' }
    } else {
        $parents = (Invoke-ProjectGit -GitArguments @('show','-s','--format=%P','HEAD') | Out-String).Trim()
        if ($parents -ne ($snapshot.head + ' ' + $snapshot.incoming)) { throw 'Expected reviewed merge commit; stopped.' }
        if ($changed.Count -or $staged.Count) { throw 'Completed merge has additional changes; review before pushing.' }
    }
    # Check authentication before modifying Git state.
    $remoteRow = (Invoke-ProjectGit -GitArguments @('ls-remote','origin','refs/heads/main') | Out-String).Trim()
    $remoteHead = ($remoteRow -split '\s+')[0]
    if ($remoteHead -ne $snapshot.incoming -and ($hasMerge -or $remoteHead -ne $head)) { throw 'Remote main changed; review before pushing.' }
    if ($hasMerge) {
        Invoke-ProjectGit -GitArguments (@('add','--') + $allowed) | Out-Host
        $unmerged = @(Invoke-ProjectGit -GitArguments @('diff','--name-only','--diff-filter=U'))
        if ($unmerged.Count) { throw 'Unresolved index entries remain; stopped.' }
        Invoke-ProjectGit -GitArguments @('diff','--cached','--check') | Out-Host
        Invoke-ProjectGit -GitArguments @('commit','-m','Merge hunting changes and preserve verified NDS capture rules') | Out-Host
        $head = (Invoke-ProjectGit -GitArguments @('rev-parse','HEAD') | Out-String).Trim()
    }
    Invoke-ProjectGit -GitArguments @('push','origin','main') | Out-Host
    $verifiedRow = (Invoke-ProjectGit -GitArguments @('ls-remote','origin','refs/heads/main') | Out-String).Trim()
    if (($verifiedRow -split '\s+')[0] -ne $head) { throw 'Remote SHA does not match local HEAD; verify push.' }
    Write-Host ('SUCCESS: merge commit and remote main verified at ' + $head)
    Invoke-ProjectGit -GitArguments @('status','--short','--branch') | Out-Host
} catch {
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
    Write-Host 'Stopped without force/reset. Keep the current files and report the error.'
    exit 1
}
