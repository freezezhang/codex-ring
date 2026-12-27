# CodexRing developer guide

[简体中文](development.md) · [User guide](../README.md)

## Build

Install the Xcode Command Line Tools and Swift 5.9 or later on macOS.

```sh
zsh macos/build.sh
```

This creates a locally ad hoc signed app in `macos/build/CodexRing.app`. To choose an output path or target architecture, pass them to the script. Supported architectures are `x86_64` and `arm64`. The default architecture is the host's, and the default version comes from `VERSION`.

```sh
CODEXRING_VERSION=0.8.0 zsh macos/build.sh "$PWD/build/arm64/CodexRing.app" arm64
```

`macos/scripts/make-icon.swift` generates the PNG sizes and ICNS from `assets/AppIcon-source.png`. Xcode 26 or later also builds the native icon asset for macOS 26. The ICNS remains in the bundle for earlier versions.

Local builds include the official Sparkle feed and public key by default. When no `CODEXRING_BUILD_NUMBER` is specified, they offer updates from the official feed only for a newer release version. Set `CODEXRING_SPARKLE_PUBLIC_KEY` and `CODEXRING_UPDATE_FEED_URL` to use a separate feed, or set `CODEXRING_SPARKLE_PUBLIC_KEY` to an empty value to omit the updater.

To check the updater, open the packaged app and go to **Settings → About**. Check that the GitHub icon and repository name open the project homepage, that **Check for Updates…** is present, and that enabling automatic checks enables the installation switch. If the updater controls are missing from a default build, inspect its bundle:

```sh
plutil -extract SUFeedURL raw macos/build/CodexRing.app/Contents/Info.plist
plutil -extract SUScheduledCheckInterval raw macos/build/CodexRing.app/Contents/Info.plist
```

The default feed ends in `/releases/latest/download/appcast.xml` and the interval is `3600` seconds. The homepage icon is packaged from `assets/GitHubMark.pdf`.

## Localization

CodexRing ships English, Simplified Chinese, Traditional Chinese, Japanese, and Korean. The app follows the system language by default and falls back to English. The selected language applies immediately to the menu, settings, quota panel, tooltips, accessibility labels, and subsequent notifications. System permission prompts follow macOS. Dates use Beijing time and the `yyyy.MM.dd HH:mm` format.

1. Copy `macos/Sources/QuotaCore/Resources/en.lproj` to the new language's `.lproj` directory. Translate the values, preserving the keys and placeholders. Use numbered placeholders such as `%1$@` when the word order changes, and `%%` for a literal percent in a format string.
2. Add the language to `AppLanguage.supported` in `macos/Sources/QuotaCore/Localization.swift`. Use the language's own name and add system language aliases if needed.

Call `L10n.string` or `L10n.format` for new strings. The registry's first language must match `defaultLocalization` in `macos/Package.swift`. `LocalizationTests` check keys, placeholders, source references, and the registry.

### Settings conventions

Use hover help or accessibility help for explanations. Show necessary permissions, errors, and runtime status in concise, regular-sized rows. Permission settings use a switch followed by a status row and settings button indented by 16 points. When CodexRing detects that an update may have invalidated Accessibility authorization, keep the localized reauthorization reminder visible between the status row and the button. See [AGENTS.md](../AGENTS.md).

## Testing

```sh
zsh macos/test.sh
python3 -m unittest discover -s shared/tests/privacy
python3 scripts/check-privacy.py
```

The Swift suite covers quota parsing and presentation, reset cards, settings and localization, window-follow geometry and visibility, rendering, protocol timeouts, and lifecycle regressions. It uses a local App Server fixture and temporary preferences. GitHub runs the Swift suite on native Intel and Apple silicon macOS 26 runners for pull requests and `main`, alongside the repository privacy check.

GitHub-hosted Intel runners skip one settings-window lifecycle test because reopening that SwiftUI window stalls in their graphical session. Apple silicon CI and local Intel test runs exercise the full suite.

Optional native tests after the Swift suite:

- `zsh macos/scripts/check-codex-follow.sh` creates a test window and checks follow behavior as it moves, resizes, maximizes, enters full screen, minimizes, restores, and closes. Use `--basic-follow` to exercise the path without Accessibility. The script uses isolated preferences and does not query live quotas.
- `zsh macos/scripts/check-usage-overlay.sh` checks positioning, hover and click forwarding, disappearance and recovery, permission changes, and restoration after the overlay is disabled. It uses a test window and the permissions that the test process already has.
- Run `swift macos/scripts/check-fullscreen.swift` with CodexRing open and Follow Codex disabled. It creates a temporary window and checks ring placement across full-screen transitions. Add `--space-diagnostics` to a CodexRing launch to log window and Space detection to standard error.

For manual UI validation, check dragging and edge docking, theme changes, switching Spaces, maximized and full-screen windows, and crossing displays. Inspect the UI before and after a refresh and after switching back to the Space where the ring is pinned.

### Quota and overlay regression checks

| Change under test | Coverage |
| --- | --- |
| Rollover of a weekly or 5-hour window | [QuotaResetRefreshTests](../macos/Tests/QuotaCoreTests/QuotaResetRefreshTests.swift) exercise refresh at the deadline, one retry at 15 seconds, and cancellation of that retry when a new window arrives. |
| Low-quota alerts | [QuotaAlertsTests](../macos/Tests/QuotaCoreTests/QuotaAlertsTests.swift) exercise the inclusive 10%, 5%, and 1% levels, a refresh that skips levels, and deduplication after restarting. |
| Sidebar layout changes | [UsageOverlayTests](../macos/Tests/QuotaCoreTests/UsageOverlayTests.swift) check the search area and centering of the 26 pt overlay. With Codex open, also verify that clicking the overlay opens the native usage menu and that collapsing and reopening the sidebar restores alignment. |

### Minimum macOS smoke test

The package checks verify the macOS 13.0 target in both the application plist and all executable slices. Runtime validation requires a Mac or VM running macOS 13 with a graphical session. Native GitHub-hosted tests currently run on macOS 26.

1. Download the native or universal ZIP from the candidate's Actions run. Compare its SHA-256 with `SHA256SUMS.txt`.
2. On a test device with no other CodexRing instance running, unzip the app and copy it to Applications. For a Developer ID build, verify `spctl --assess --type execute --verbose=2 /Applications/CodexRing.app` and open it in Finder.
3. Confirm the menu bar item and floating ring appear. Open and close the quota panel and settings, switch a setting, quit, and relaunch to confirm the setting persisted.
4. If a compatible official Codex build is available for that OS, check Refresh and follow behavior. Record the tested macOS build, architecture, CodexRing version, archive SHA-256, and any skipped cases in the release verification record.

## Releases

Push an unused stable tag such as `v0.8.0` pointing to a tested commit on `main`. The tag sets the bundle version and ZIP names. `VERSION` supplies the default for local builds and manual workflow runs.

```sh
git tag -a v0.8.0 -m "CodexRing v0.8.0"
git push origin v0.8.0
```

The release workflow tests and builds on both architectures, assembles Intel, Apple silicon, and universal packages, and verifies their contents. With notarization enabled, the signing job applies Developer ID and hardened runtime, submits each ZIP to Apple's notary service, staples the ticket to the app, and verifies the final ZIP and Gatekeeper assessment. Until notarization is enabled, tagged builds use ad hoc signing. The release notes report the signing method. The publish job uploads the three ZIPs and checksums to a draft, downloads and verifies them, then publishes. GitHub locks assets and their tag for releases published with release immutability enabled. Correct a published package with a new version and tag.

Run **Build and release** from Actions to produce ad hoc `test-packages` without publishing. Run the workflow on `main` with **Sign and notarize a test build from main** selected to validate signing and download the signed `release-packages` without creating a GitHub Release.

### In-app updates

Run `bin/generate_keys --account codexring` from the [official Sparkle 2.10.1 tools](https://github.com/sparkle-project/Sparkle/releases/tag/2.10.1). Set the printed public key as the GitHub Actions repository variable `CODEXRING_SPARKLE_PUBLIC_KEY`. Export the matching private key with the tool's `-x` option and upload it with `gh secret set CODEXRING_SPARKLE_PRIVATE_KEY < private-key-file`. Keep a secure backup and reuse the same key for subsequent releases.

Once the public key is configured, the release workflow signs both the final universal ZIP and `appcast.xml`. Sparkle reads the feed from GitHub Releases and verifies the download before installation. Users install the first updater-enabled version manually. They can then check for updates or enable automatic installation in **Settings → About**. The build sets a one-hour default automatic check interval through `SUScheduledCheckInterval`. For a local rehearsal, build two versions with `CODEXRING_SPARKLE_PUBLIC_KEY`, `CODEXRING_UPDATE_FEED_URL` and increasing `CODEXRING_BUILD_NUMBER` values, then use `scripts/make-appcast.sh` to generate a fixture feed.

### Apple credentials

Use the GitHub Actions `apple-signing` environment. Restrict it to the `main` branch and release tags matching `v*`. Store these as environment secrets:

| Secret | Value |
| --- | --- |
| `APPLE_CERTIFICATE_BASE64` | Base64 of an exported Developer ID Application `.p12` containing its private key |
| `APPLE_CERTIFICATE_PASSWORD` | Password used to export the `.p12` |
| `APPLE_NOTARY_KEY_BASE64` | Base64 of the App Store Connect team API key's `.p8` file |
| `APPLE_NOTARY_KEY_ID` | ID of that API key |
| `APPLE_NOTARY_ISSUER_ID` | Issuer ID from App Store Connect |

Only the signing step receives these secrets. After a successful manual signing run, set the repository Actions variable `APPLE_NOTARIZE_RELEASES` to `true`. With that variable enabled, missing or rejected signing credentials stop a tagged build before publication. See [Apple's notarization workflow](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow).
