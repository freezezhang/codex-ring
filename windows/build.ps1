$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = Join-Path $root 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
$output = Join-Path $root 'build\windows'
& $dotnet publish "$PSScriptRoot\app" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $output
if ($LASTEXITCODE) { throw 'Publish failed' }
Copy-Item "$root\LICENSE","$root\THIRD_PARTY_NOTICES.md" $output
