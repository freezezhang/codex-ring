param([switch]$Live, [switch]$Smoke)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path (Split-Path $PSScriptRoot) 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
& $dotnet build "$PSScriptRoot\app" -c Release
if ($LASTEXITCODE) { throw 'Build failed' }
$options = @()
if ($Live) { $options += '--live' }
& $dotnet run --project "$PSScriptRoot\tests" -- @options
if ($LASTEXITCODE) { throw 'Quota checks failed' }
if ($Smoke) {
    $app = Join-Path $PSScriptRoot 'app\bin\Release\net10.0-windows\CodexRing.exe'
    $check = Start-Process -FilePath $app -ArgumentList '--smoke' -WindowStyle Hidden -PassThru
    if (!$check.WaitForExit(30000)) { throw 'Window checks timed out' }
    if ($check.ExitCode) { throw "Window checks failed $($check.ExitCode). See smoke-error.log." }
    'Window checks passed'
}
