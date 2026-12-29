# Use isolated paths, shortcuts, mutex and HKCU keys, even when a portable copy is running.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory, [string]$Compiler)
$ErrorActionPreference='Stop'
$id = [Guid]::NewGuid().ToString('N')
$root = Split-Path $PSScriptRoot
$work = "$root\build\installer tests\$id"
$app = "$work\app"
$version = (Get-Content "$root\VERSION" -Raw).Trim()
$key = "HKCU:\Software\CodexRingInstallerTests\$id"
$setup = "$work\FixtureSetup.exe"
$source = Join-Path $PackageDirectory "CodexRing-$version-Windows-x64.exe"
$expected = (Get-FileHash -LiteralPath $source).Hash
function Invoke-SetupTest([string]$Exe,[switch]$ExpectFailure) {
    $process = Start-Process -FilePath $Exe -ArgumentList '/S' -PassThru -WindowStyle Hidden
    if (!$process.WaitForExit(90000)) { throw "Installer timeout $Exe" }
    if (($process.ExitCode -ne 0) -ne [bool]$ExpectFailure) {
        throw "$Exe returned $($process.ExitCode)"
    }
}
function Assert-SetupTest([bool]$Condition,[string]$Message) {
    if (!$Condition) { throw $Message }
}
function Remove-TestInstallation {
    Invoke-SetupTest "$app\Uninstall.exe"
    for ($i=0; $i -lt 150 -and (Test-Path -LiteralPath "$app\Uninstall.exe"); $i++) {
        Start-Sleep -Milliseconds 100
    }
    foreach ($file in 'CodexRing.exe','CodexRing.exe.previous','Uninstall.exe','LICENSE','THIRD_PARTY_NOTICES.md','CodexRing.ico') {
        Assert-SetupTest (!(Test-Path -LiteralPath "$app\$file")) "Leftover $file"
    }
    foreach ($item in "$work\menu.lnk","$work\desktop.lnk","$key\Uninstall") {
        Assert-SetupTest (!(Test-Path -LiteralPath $item)) "Leftover $item"
    }
}
& "$PSScriptRoot\build-installer.ps1" -PackageDirectory $PackageDirectory -OutputDirectory $work -Compiler $Compiler -TestFixture
try {
    $mutex = [Threading.Mutex]::new($false,"Local\CodexRing.Test.$id")
    try {
        Invoke-SetupTest $setup -ExpectFailure
        Assert-SetupTest (!(Test-Path "$app\CodexRing.exe")) 'Installed while app was running'
    } finally { $mutex.Dispose() }
    Invoke-SetupTest $setup
    Assert-SetupTest ((Get-FileHash "$app\CodexRing.exe").Hash -eq $expected) 'Payload changed'
    Assert-SetupTest (!(Test-Path "$key\Run")) 'Unexpected login item'
    $uninstall = Get-ItemProperty -LiteralPath "$key\Uninstall"
    Assert-SetupTest ($uninstall.DisplayVersion -eq $version -and $uninstall.UninstallString -eq ('"'+$app+'\Uninstall.exe"')) 'Uninstall registration'
    $shell = New-Object -ComObject WScript.Shell
    foreach ($link in "$work\menu.lnk","$work\desktop.lnk") {
        $shortcut = $shell.CreateShortcut($link)
        Assert-SetupTest ($shortcut.TargetPath -eq "$app\CodexRing.exe" -and $shortcut.IconLocation.StartsWith("$app\CodexRing.ico")) "Shortcut $link"
    }
    $probe = Start-Process "$app\CodexRing.exe" -ArgumentList "--check-package $version" -PassThru -WindowStyle Hidden
    Assert-SetupTest ($probe.WaitForExit(30000) -and $probe.ExitCode -eq 0) 'Installed app self-test'
    Set-Content "$app\user-data.txt" 'keep'
    New-Item -Path "$key\Run" -Force | Out-Null
    Set-ItemProperty "$key\Run" CodexRing '"C:\Portable\CodexRing.exe"'
    Remove-Item -LiteralPath "$work\desktop.lnk"
    Invoke-SetupTest $setup
    Assert-SetupTest (!(Test-Path "$work\desktop.lnk")) 'Desktop shortcut restored against user choice'
    Assert-SetupTest ((Get-ItemPropertyValue "$key\Run" CodexRing) -eq ('"'+$app+'\CodexRing.exe"')) 'Login path migration'
    $legacy = "$work\legacy"
    Move-Item -LiteralPath $app -Destination $legacy
    Set-ItemProperty "$key\Uninstall" InstallLocation $legacy
    Set-ItemProperty "$key\Run" CodexRing ('"'+$legacy+'\CodexRing.exe"')
    Invoke-SetupTest $setup
    Assert-SetupTest ((Get-FileHash "$app\CodexRing.exe").Hash -eq $expected) 'Migration payload'
    Assert-SetupTest ((Get-ItemPropertyValue "$key\Uninstall" InstallLocation) -eq $app) 'Migrated uninstall registration'
    Assert-SetupTest ((Get-ItemPropertyValue "$key\Run" CodexRing) -eq ('"'+$app+'\CodexRing.exe"')) 'Migrated startup'
    Assert-SetupTest (!(Test-Path "$work\desktop.lnk")) 'Unexpected desktop shortcut after migration'
    Assert-SetupTest ((Get-ChildItem $legacy -Force).Count -eq 1 -and (Get-Content "$legacy\user-data.txt") -eq 'keep') 'Legacy cleanup'
    Set-Content "$app\user-data.txt" 'keep'
    Set-Content "$app\CodexRing.exe.previous" 'old'
    Remove-TestInstallation
    Assert-SetupTest (!(Get-ItemProperty "$key\Run").CodexRing) 'Leftover startup entry'
    Assert-SetupTest ((Get-Content "$app\user-data.txt") -eq 'keep') 'Unexpected deletion of user files'
    Invoke-SetupTest $setup
    Set-ItemProperty "$key\Run" CodexRing '"C:\Portable\CodexRing.exe"'
    Remove-TestInstallation
    Assert-SetupTest ((Get-ItemPropertyValue "$key\Run" CodexRing) -eq '"C:\Portable\CodexRing.exe"') 'Removed another copy from startup'
    'Installer, repair, launch, shortcuts, startup migration and uninstall passed'
} finally {
    if (Test-Path "$key\Run") { Remove-Item -LiteralPath "$key\Run" }
    if ((Test-Path $key) -and !(Get-ChildItem $key)) { Remove-Item -LiteralPath $key }
}
