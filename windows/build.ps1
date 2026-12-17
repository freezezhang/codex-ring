param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($env:WindowsUpdatePublicKey -and
    (Get-Content -LiteralPath $env:WindowsUpdatePublicKey -Raw).Trim() -notmatch '^-----BEGIN PUBLIC KEY-----[a-zA-Z0-9+/=\s]+-----END PUBLIC KEY----- $PSScriptRoot
$dotnet = Join-Path $root 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
$output = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $root 'build\windows' }
& $dotnet publish "$PSScriptRoot\app" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $output
if ($LASTEXITCODE) { throw 'Publish failed' }
Copy-Item "$root\LICENSE","$root\THIRD_PARTY_NOTICES.md" $output
) {
    throw 'WindowsUpdatePublicKey must contain only the public PEM.'
}
$root = Split-Path $PSScriptRoot
$dotnet = Join-Path $root 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
$output = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $root 'build\windows' }
& $dotnet publish "$PSScriptRoot\app" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $output
if ($LASTEXITCODE) { throw 'Publish failed' }
Copy-Item "$root\LICENSE","$root\THIRD_PARTY_NOTICES.md" $output
