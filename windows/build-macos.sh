#!/bin/zsh
# Build the Windows x64 portable app and installer on macOS. No signing or upload.
set -euo pipefail
cd "${0:A:h:h}"
version=$(<VERSION)
[[ $version =~ '^[0-9]+\.[0-9]+\.[0-9]+$' ]] || { echo 'Invalid VERSION' >&2; exit 1; }
dotnet="$PWD/build/dotnet-mac/dotnet"
[[ -x $dotnet ]] || dotnet=dotnet
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
[[ $("$dotnet" --version) == 10.* ]] || { echo 'Install the .NET 10 SDK.' >&2; exit 1; }
export PATH="$PWD/build/nsis-mac/bin:$PATH"
command -v makensis >/dev/null || { echo "Install NSIS 3 (makensis)." >&2; exit 1; }
unset WindowsUpdatePublicKey
test -s windows/update-signing.pub
mkdir -p build/packages
work=$(mktemp -d "$PWD/build/packages/mac-win-$version.XXXXXXXX")
dist="$work/dist"
name="CodexRing-$version-Windows-x64"
"$dotnet" publish windows/app/CodexRing.csproj -c Release -r win-x64 --self-contained true \
    -p:EnableWindowsTargeting=true -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true -o "$work/publish"
mkdir "$dist"
cp "$work/publish/CodexRing.exe" "$dist/$name.exe"
cp LICENSE THIRD_PARTY_NOTICES.md "$dist/"
echo "Portable app: $dist/$name.exe"

# Match the centered crop and seven icon sizes from build-installer.ps1.
source_icon=assets/AppIcon-source.png
width=$(sips -g pixelWidth "$source_icon" | awk '/pixelWidth:/ { print $2 }')
side=$((width - 2 * ((width + 5) / 10)))
sips -c "$side" "$side" "$source_icon" --out "$work/crop.png" >/dev/null
sizes=(16 24 32 48 64 128 256)
frames=()
for size in $sizes; do
    frames+=("$work/$size.png")
    sips -z "$size" "$size" "$work/crop.png" --out "$work/$size.png" >/dev/null
done
# ICO directory followed by the PNG frames in the same order.
perl -e '
    use strict;
    use warnings;
    print pack("vvv", 0, 1, scalar @ARGV);
    my $offset = 6 + 16 * @ARGV;
    for my $file (@ARGV) {
        my ($size) = $file =~ m{/(\d+)\.png$} or die $file;
        my $bytes = -s $file or die $file;
        print pack("CCCCvvVV", $size % 256, $size % 256, 0, 0, 1, 32, $bytes, $offset);
        $offset += $bytes;
    }
    print while <>;
' "${frames[@]}" > "$work/CodexRing.ico"
makensis -V2 -WX -INPUTCHARSET UTF8 "-DVERSION=$version" "-DPAYLOAD=$dist" \
    "-DICONFILE=$work/CodexRing.ico" "-DOUTPUT=$dist/$name-Setup.exe" windows/installer.nsi
cd "$dist"
shasum -a 256 *.exe LICENSE THIRD_PARTY_NOTICES.md > SHA256SUMS
shasum -a 256 -c SHA256SUMS
echo "Unsigned Windows preview: $dist"
