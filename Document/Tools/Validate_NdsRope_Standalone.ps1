param(
    [string]$RepositoryRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [string]$UnityEditorData = 'C:\Program Files\Unity\Hub\Editor\6000.3.11f1\Editor\Data',
    [string]$OutputPath = ''
)
$ErrorActionPreference = 'Stop'
function Invoke-ValidationProcess {
    param([string]$Executable, [string[]]$ProcessArguments)
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    # Arguments is available in Windows PowerShell 5.1 as well as PowerShell 7.
    # These arguments are file paths (or @response-file paths), never shell code.
    $quoted = foreach ($argument in $ProcessArguments) {
        if ($argument.Contains('"') -or $argument.EndsWith('\')) {
            throw 'Validation process arguments must be file paths without quotes or trailing directory separators.'
        }
        '"' + $argument + '"'
    }
    $start.Arguments = $quoted -join ' '
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    if (-not $process.Start()) { throw 'Could not start validation process.' }
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $result = [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $stdout.Result + $stderr.Result }
    $process.Dispose()
    return $result
}
$repository = [IO.Path]::GetFullPath($RepositoryRoot)
$dotnet = Join-Path $UnityEditorData 'NetCoreRuntime\dotnet.exe'
$compiler = Join-Path $UnityEditorData 'DotNetSdkRoslyn\csc.dll'
$runtimeRoot = Join-Path $UnityEditorData 'NetCoreRuntime\shared\Microsoft.NETCore.App'
$runtime = Get-ChildItem -LiteralPath $runtimeRoot -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if ($null -eq $runtime) { throw 'Unity bundled .NET runtime not found.' }
$source = Join-Path $repository 'Client\Assets\ProjectZ\MapEdit\Runtime\NdsRopeRules.cs'
$timeline = Join-Path $repository 'Client\Assets\ProjectZ\MapEdit\Runtime\HuntingSessionTimeline.cs'
$runner = Join-Path $PSScriptRoot 'NdsRopeStandaloneValidation.cs'
$oracle = Join-Path $repository 'Document\Research\HuntingRope_NdsOracle.json'
foreach ($path in @($dotnet, $compiler, $source, $timeline, $runner, $oracle)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required file not found: $path" }
}
if ([string]::IsNullOrEmpty($OutputPath)) {
    $OutputPath = Join-Path $repository 'Document\Validation\HuntingRope_NdsStandalone_Validation.txt'
}
$buildRoot = Join-Path ([IO.Path]::GetTempPath()) ('projectz-nds-rope-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($buildRoot) | Out-Null
$assembly = Join-Path $buildRoot 'NdsRopeStandalone.dll'
$runtimeConfig = Join-Path $buildRoot 'NdsRopeStandalone.runtimeconfig.json'
@{ runtimeOptions = @{ tfm = 'net6.0'; framework = @{ name = 'Microsoft.NETCore.App'; version = $runtime.Name } } } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $runtimeConfig -Encoding utf8
$references = @(Get-ChildItem -LiteralPath $runtime.FullName -Filter '*.dll' -File |
    ForEach-Object {
        # The runtime directory also contains native Windows libraries, which are
        # not C# references. Inspect assembly metadata without loading its code.
        try {
            [Reflection.AssemblyName]::GetAssemblyName($_.FullName) | Out-Null
            '/reference:"' + $_.FullName + '"'
        }
        catch [BadImageFormatException] { }
    })
# Avoid Windows' process command-line limit when referencing the runtime assemblies.
$responsePath = Join-Path $buildRoot 'compile.rsp'
$compilerArguments = @('/nostdlib+', '/target:exe', '/langversion:latest', '/warn:4',
    ('/out:"' + $assembly + '"')) + $references + @('"' + $source + '"', '"' + $timeline + '"', '"' + $runner + '"')
$compilerArguments | Set-Content -LiteralPath $responsePath -Encoding utf8
$sourceHashBefore = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$timelineHashBefore = (Get-FileHash -LiteralPath $timeline -Algorithm SHA256).Hash
$compilation = Invoke-ValidationProcess -Executable $dotnet -ProcessArguments @($compiler, '/noconfig', ('@' + $responsePath))
if ($compilation.ExitCode -ne 0) {
    Write-Output $compilation.Output
    throw 'Standalone validation runner compilation failed.'
}
$execution = Invoke-ValidationProcess -Executable $dotnet -ProcessArguments @($assembly, $oracle, $source, $timeline)
$output = $execution.Output
$validationExitCode = $execution.ExitCode
$sourceHashAfter = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$timelineHashAfter = (Get-FileHash -LiteralPath $timeline -Algorithm SHA256).Hash
[IO.Directory]::CreateDirectory((Split-Path -Parent ([IO.Path]::GetFullPath($OutputPath)))) | Out-Null
@('Compiled unmodified production rope rules and session timeline with Unity bundled Roslyn/.NET; Unity Editor was not launched.',
  ('Runner build: ' + $buildRoot), $output) |
    Set-Content -LiteralPath $OutputPath -Encoding utf8
$output | ForEach-Object { Write-Output $_ }
if ($sourceHashBefore -ne $sourceHashAfter) { throw 'Production source changed during validation; rerun after edits finish.' }
if ($timelineHashBefore -ne $timelineHashAfter) { throw 'Production timeline changed during validation; rerun after edits finish.' }
if ($validationExitCode -ne 0) { throw "Standalone rope validation failed with exit code $validationExitCode. See $OutputPath" }
Write-Output ('Saved validation: ' + $OutputPath)
