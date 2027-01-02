#!/bin/zsh
# Sign the portable update only. Setup is covered by SHA256SUMS, not Authenticode.
set -euo pipefail
dist=${1:?Pass the dist directory from windows/build-macos.sh}
dist=${dist:A}
cd "${0:A:h:h}"
version=$(<VERSION)
name="CodexRing-$version-Windows-x64"
signer="$HOME/Library/Application Support/CodexRingRelease/windows-signer"
test -x "$signer" || { echo "Install windows-signer on the signing Mac first." >&2; exit 1; }
test -s "$dist/$name-Setup.exe"
cmp LICENSE "$dist/LICENSE"
cmp THIRD_PARTY_NOTICES.md "$dist/THIRD_PARTY_NOTICES.md"
(cd "$dist" && shasum -a 256 -c SHA256SUMS)
"$signer" sign windows/update-signing.pub "$dist/$name.exe"
cd "$dist"
shasum -a 256 "$name.exe" "$name.exe.sig" "$name-Setup.exe" LICENSE THIRD_PARTY_NOTICES.md > SHA256SUMS
shasum -a 256 -c SHA256SUMS
