# Use an ephemeral, in-memory test key. This script never contacts a release service.
$ErrorActionPreference = 'Stop'
$work = Join-Path (Split-Path $PSScriptRoot) ('build\upgrade-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$oldKey = $env:WindowsUpdatePublicKey
$signer = [Security.Cryptography.ECDsa]::Create()
$signer.KeySize = 256
try {
    $env:WindowsUpdatePublicKey = Join-Path $work 'test-public.pem'
    Set-Content -LiteralPath $env:WindowsUpdatePublicKey -Value $signer.ExportSubjectPublicKeyInfoPem() -Encoding ascii
    $current = Join-Path $work 'CodexRing.exe'
    $next = Join-Path $work 'candidate'
    & "$PSScriptRoot\build.ps1" -OutputDirectory $work -UpdateFixture -FixtureVersion 1.2.3
    & "$PSScriptRoot\build.ps1" -OutputDirectory $next -UpdateFixture -FixtureVersion 1.2.4
    $file = 'CodexRing-1.2.4-Windows-x64.exe'
    $candidate = Join-Path $work $file
    Copy-Item -LiteralPath (Join-Path $next 'CodexRing.exe') -Destination $candidate
    Set-Content -LiteralPath (Join-Path $work 'preferences.json') -Value '{"Size":56,"Language":"zh-Hant","X":-500}' -Encoding utf8
    $before = (Get-FileHash -LiteralPath $current).Hash
    $after = (Get-FileHash -LiteralPath $candidate).Hash
    function Test-FixtureLaunch([string]$Arguments,[int]$Expected) {
        $child = Start-Process -FilePath $current -ArgumentList $Arguments -WorkingDirectory $work -PassThru -WindowStyle Hidden
        if (!$child.WaitForExit(55000)) { throw 'Test timed out' }
        if ($child.ExitCode -ne $Expected) {
            $log = Join-Path $work 'upgrade-error.log'
            if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log }
            throw "Unexpected exit code $($child.ExitCode) for $Arguments"
        }
    }
    function Write-FixtureSignature([string]$Name, [string]$Hash) {
        $manifest = [Text.Encoding]::ASCII.GetBytes($Name + [char]10 + $Hash + [char]10)
        [IO.File]::WriteAllBytes((Join-Path $work ($Name+'.sig')), $signer.SignData($manifest,[Security.Cryptography.HashAlgorithmName]::SHA256))
    }
    Test-FixtureLaunch '--verify-upgrade 1.2.3' 0
    Test-FixtureLaunch '--stage-machine-update 1.2.4' 2
    Write-FixtureSignature $file $before
    Test-FixtureLaunch '--exercise-upgrade 1.2.4' 12
    if ((Get-FileHash -LiteralPath $current).Hash -ne $before) { throw 'Rejected update modified the executable' }
    $wrong = 'CodexRing-1.2.5-Windows-x64.exe'
    New-Item -ItemType HardLink -Path (Join-Path $work $wrong) -Target $candidate | Out-Null
    Write-FixtureSignature $wrong $after
    Test-FixtureLaunch '--exercise-upgrade 1.2.5' 13
    Test-FixtureLaunch '--verify-upgrade 1.2.3' 0
    Write-FixtureSignature $file $after
    Test-FixtureLaunch '--exercise-rollback 1.2.4' 13
    Test-FixtureLaunch '--verify-upgrade 1.2.3' 0
    if ((Get-FileHash -LiteralPath $current).Hash -ne $before) { throw 'Failed rollback' }
    Test-FixtureLaunch '--check-package 1.2.3 mismatched-key' 2
    Test-FixtureLaunch '--exercise-auto 1.2.4' 0
    Test-FixtureLaunch '--verify-upgrade 1.2.4' 0
    if ((Get-FileHash -LiteralPath $current).Hash -ne $after -or
        (Get-FileHash -LiteralPath "$current.previous").Hash -ne $before) { throw 'Unexpected executable or backup' }
    "Automatic check, download, upgrade, restart, preference retention and rejection tests passed in $work"
}
finally {
    if ($signer) { $signer.Dispose() }
    $env:WindowsUpdatePublicKey = $oldKey
}
