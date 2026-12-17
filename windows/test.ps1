param([switch]$Live)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path (Split-Path $PSScriptRoot) 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
& $dotnet build "$PSScriptRoot\app" -c Release
if ($LASTEXITCODE) { throw 'Build failed' }
$options = @()
if ($Live) { $options += '--live' }
& $dotnet run --project "$PSScriptRoot\tests" -- @options
if ($LASTEXITCODE) { throw 'Quota checks failed' }
