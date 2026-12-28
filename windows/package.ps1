# Offline packaging only. The optional signer belongs to the caller.
param([System.Security.Cryptography.ECDsa]$Signer, [switch]$Rehearsal, [switch]$LocalSigner,
      [switch]$Installer, [string]$Compiler)
$ErrorActionPreference = 'Stop'
if (($Rehearsal -and ($Signer -or $LocalSigner)) -or ($Signer -and $LocalSigner)) {
    throw 'Select only one signing mode.'
}
$root = Split-Path $PSScriptRoot
$version = (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part version' }
$mode = if ($Rehearsal) { 'rehearsal' } elseif ($Signer -or $LocalSigner) { 'signed' } else { 'preview' }
$work = Join-Path $root ('build\packages\' + $mode + '-' + [Guid]::NewGuid().ToString('N'))
$dist = Join-Path $work 'dist'
New-Item -ItemType Directory -Path $dist | Out-Null
$priorKey = $env:WindowsUpdatePublicKey
try {
    if ($LocalSigner) { $Signer = & "$PSScriptRoot\local-signer.ps1" }
    if ($Rehearsal) {
        $Signer = [Security.Cryptography.ECDsa]::Create()
        $Signer.KeySize = 256
    }
    if ($Signer) {
        $env:WindowsUpdatePublicKey = Join-Path $work 'public.pem'
        Set-Content -LiteralPath $env:WindowsUpdatePublicKey -Value $Signer.ExportSubjectPublicKeyInfoPem() -Encoding ascii
    } else { $env:WindowsUpdatePublicKey = $null }
    & "$PSScriptRoot\build.ps1" -OutputDirectory $work
    $name = "CodexRing-$version-Windows-x64.exe"
    $file = Join-Path $dist $name
    Copy-Item -LiteralPath (Join-Path $work 'CodexRing.exe') -Destination $file
    Copy-Item -LiteralPath "$work\LICENSE","$work\THIRD_PARTY_NOTICES.md" -Destination $dist
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    if ($Signer) {
        $bytes = [Text.Encoding]::ASCII.GetBytes($name + [char]10 + $hash + [char]10)
        $algo = [Security.Cryptography.HashAlgorithmName]::SHA256
        $sig = $Signer.SignData($bytes,$algo)
        if (!$Signer.VerifyData($bytes,$sig,$algo)) { throw 'Signature self-check failed' }
        [IO.File]::WriteAllBytes("$file.sig",$sig)
    }
    if ($Installer -or $LocalSigner) {
        & "$PSScriptRoot\build-installer.ps1" -PackageDirectory $dist -Compiler $Compiler
    }
    $sums = foreach ($asset in Get-ChildItem -LiteralPath $dist -File | Sort-Object Name) {
        (Get-FileHash -LiteralPath $asset.FullName -Algorithm SHA256).Hash + '  ' + $asset.Name
    }
    Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS') -Value $sums -Encoding ascii
    if ($hash -ne (Get-FileHash -LiteralPath $file).Hash) { throw 'Unexpected package hash' }
    "Local $mode package $dist"
}
finally {
    $env:WindowsUpdatePublicKey = $priorKey
    if (($Rehearsal -or $LocalSigner) -and $Signer) { $Signer.Dispose() }
}
