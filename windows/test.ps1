param([switch]$Live, [switch]$Smoke, [switch]$NativeChecks)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path (Split-Path $PSScriptRoot) 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
else { $env:DOTNET_ROOT = Split-Path $dotnet }
& $dotnet build "$PSScriptRoot\app" -c Release
if ($LASTEXITCODE) { throw 'Build failed' }
$options = @()
if ($Live) { $options += '--live' }
& $dotnet run --project "$PSScriptRoot\tests" -- @options
if ($LASTEXITCODE) { throw 'Quota checks failed' }
if ($Smoke -or $NativeChecks) {
    $app = Join-Path $PSScriptRoot 'app\bin\Release\net10.0-windows\CodexRing.exe'
    $flags = if ($NativeChecks) { '--smoke --native-checks' } else { '--smoke' }
    $check = Start-Process -FilePath $app -ArgumentList $flags -WindowStyle Hidden -PassThru
    if (!$check.WaitForExit(30000)) { throw 'Window checks timed out' }
    if ($check.ExitCode) { throw "Window checks failed $($check.ExitCode). See smoke-error.log." }
    'Window checks passed'
}
