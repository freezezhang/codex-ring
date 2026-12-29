# Build the native Program Files installer from the exact executable used for portable updates.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackageDirectory,
    [string]$OutputDirectory = $PackageDirectory,
    [string]$Compiler,
    [switch]$TestFixture
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = (Get-Content "$root\VERSION" -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
$package = (Resolve-Path -LiteralPath $PackageDirectory).Path
$name = "CodexRing-$version-Windows-x64"
$exe = Get-Item -LiteralPath "$package\$name.exe"
if ($exe.VersionInfo.FileVersion -ne "$version.0") { throw 'Executable version mismatch' }
foreach ($file in 'LICENSE','THIRD_PARTY_NOTICES.md') {
    if (!(Test-Path -LiteralPath "$package\$file" -PathType Leaf)) { throw "Missing $file" }
}
if (!$Compiler) {
    $Compiler = @(
        "$root\build\installer-tools\nsis-3.13\makensis.exe"
        "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
        "$env:ProgramFiles\NSIS\makensis.exe"
        (Get-Command makensis.exe -ErrorAction SilentlyContinue).Source
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (!$Compiler) { throw 'Install NSIS 3 or pass -Compiler with the path to makensis.exe.' }
$dir = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$work = Join-Path $root ('build\installer-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$icon = Join-Path $work 'CodexRing.ico'

# Include several PNG sizes so Explorer and the Start menu can use native pixels.
Add-Type -AssemblyName System.Drawing
$image = [Drawing.Image]::FromFile("$root\assets\AppIcon-source.png")
$writer = [IO.BinaryWriter]::new([IO.File]::Create($icon))
try {
    $sizes = 16,24,32,48,64,128,256
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    $frames = foreach ($size in $sizes) {
        $bitmap = [Drawing.Bitmap]::new($size,$size)
        $g = [Drawing.Graphics]::FromImage($bitmap)
        $stream = [IO.MemoryStream]::new()
        try {
            $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
            $pad = [int]($image.Width / 10)
            $crop = [Drawing.Rectangle]::new($pad,$pad,($image.Width-2*$pad),($image.Height-2*$pad))
            $g.DrawImage($image,[Drawing.Rectangle]::new(0,0,$size,$size),$crop,[Drawing.GraphicsUnit]::Pixel)
            $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
            $writer.Write([byte]($size % 256))
            $writer.Write([byte]($size % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([uint32]$stream.Length)
            $writer.Write([uint32]$offset)
            $offset += $stream.Length
            ,$stream.ToArray()
        } finally {
            $stream.Dispose()
            $g.Dispose()
            $bitmap.Dispose()
        }
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally {
    $image.Dispose()
    $writer.Dispose()
}

$setup = Join-Path $dir "$name-Setup.exe"
$options = @('/V2','/WX','/INPUTCHARSET','UTF8',"/DVERSION=$version","/DPAYLOAD=$package","/DICONFILE=$icon")
if ($TestFixture) {
    $setup = Join-Path $dir 'FixtureSetup.exe'
    $options += "/DTEST_ROOT=$dir",("/DTEST_ID=" + (Split-Path $dir -Leaf))
}
& $Compiler @options "/DOUTPUT=$setup" "$PSScriptRoot\installer.nsi"
if ($LASTEXITCODE -or !(Test-Path -LiteralPath $setup)) { throw 'Installer compilation failed' }
"Built $setup"
