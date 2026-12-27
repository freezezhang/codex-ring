#Requires -Version 7.0
# Current-user CNG key. Only the public verification key belongs in source control.
using namespace System.Security.Cryptography
param([switch]$Initialize)
$ErrorActionPreference = 'Stop'
$name = 'CodexRing.Windows.Updates.v1'
$provider = [CngProvider]::MicrosoftSoftwareKeyStorageProvider
$pin = Join-Path $PSScriptRoot 'update-signing.pub'
if ([CngKey]::Exists($name, $provider)) {
    $key = [CngKey]::Open($name, $provider)
} elseif ($Initialize -and !(Test-Path -LiteralPath $pin)) {
    $options = [CngKeyCreationParameters]::new()
    $options.Provider = $provider
    $options.ExportPolicy = [CngExportPolicies]::None
    $options.KeyUsage = [CngKeyUsages]::Signing
    $key = [CngKey]::Create([CngAlgorithm]::ECDsaP256, $name, $options)
} else {
    throw 'The local signing key is missing. Do not replace the published verification key.'
}
try {
    $signer = [ECDsaCng]::new($key)
    $pem = $signer.ExportSubjectPublicKeyInfoPem()
    if ($Initialize -and !(Test-Path -LiteralPath $pin)) {
        New-Item -ItemType File -Path $pin -Value ($pem + [char]10) | Out-Null
    }
    $expected = (Get-Content -Raw -LiteralPath $pin).Replace("`r","").Trim()
    if ($expected -cne $pem.Replace("`r","").Trim()) { throw 'Local signer does not match update-signing.pub' }
    if ($Initialize) {
        $signer.Dispose()
        'Verified current-user signing key and public key.'
    } else {
        return $signer
    }
} catch {
    if ($signer) { $signer.Dispose() }
    throw
} finally { $key.Dispose() }
