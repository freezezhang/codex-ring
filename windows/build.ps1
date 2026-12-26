param([string]$OutputDirectory, [switch]$UpdateFixture, [version]$FixtureVersion)
$ErrorActionPreference = 'Stop'
if ($env:WindowsUpdatePublicKey -and
    (Get-Content -LiteralPath $env:WindowsUpdatePublicKey -Raw).Trim() -notmatch '^-----BEGIN PUBLIC KEY-----[a-zA-Z0-9+/=\s]+-----END PUBLIC KEY-----$') {
    throw 'WindowsUpdatePublicKey must contain only the public PEM.'
}
$root = Split-Path $PSScriptRoot
$dotnet = Join-Path $root 'build\dotnet\dotnet.exe'
if (!(Test-Path $dotnet)) { $dotnet = 'dotnet' }
$output = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $root 'build\windows' }
$options = @()
if ($UpdateFixture) {
    if (!$OutputDirectory -or !$FixtureVersion -or !$env:WindowsUpdatePublicKey) { throw 'Incomplete fixture parameters' }
    $options += "-p:DefineConstants=UPDATE_FIXTURE"
    $options += "-p:Version=$FixtureVersion"
}
& $dotnet publish "$PSScriptRoot\app" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $output @options
if ($LASTEXITCODE) { throw 'Publish failed' }
Copy-Item "$root\LICENSE","$root\THIRD_PARTY_NOTICES.md" $output
