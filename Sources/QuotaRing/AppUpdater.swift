import SwiftUI
import QuotaCore
#if canImport(Sparkle)
import Sparkle

final class AppUpdater: ObservableObject {
    private let controller: SPUStandardUpdaterController
    private let updateDelegate: LocalBuildUpdateDelegate?
    private var observers: [NSKeyValueObservation] = []

    init?() {
        guard Bundle.main.object(forInfoDictionaryKey: "SUFeedURL") != nil,
              Bundle.main.object(forInfoDictionaryKey: "SUPublicEDKey") != nil else { return nil }

        if Bundle.main.object(forInfoDictionaryKey: "CodexRingUpdateRequiresNewerDisplayVersion") as? Bool == true,
           let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String {
            updateDelegate = LocalBuildUpdateDelegate(version: version)
        } else {
            updateDelegate = nil
        }
        controller = SPUStandardUpdaterController(
            startingUpdater: true, updaterDelegate: updateDelegate, userDriverDelegate: nil
        )
        let updater = controller.updater
        observers = [
            updater.observe(\.canCheckForUpdates, options: [.new]) { [weak self] _, _ in
                self?.objectWillChange.send()
            },
            updater.observe(\.automaticallyChecksForUpdates, options: [.new]) { [weak self] _, _ in
                self?.objectWillChange.send()
            },
            updater.observe(\.automaticallyDownloadsUpdates, options: [.new]) { [weak self] _, _ in
                self?.objectWillChange.send()
            }
        ]
    }

    var canCheck: Bool { controller.updater.canCheckForUpdates }
    var automaticallyChecks: Bool {
        get { controller.updater.automaticallyChecksForUpdates }
        set { controller.updater.automaticallyChecksForUpdates = newValue }
    }
    var automaticallyInstalls: Bool {
        get { controller.updater.automaticallyDownloadsUpdates }
        set { controller.updater.automaticallyDownloadsUpdates = newValue }
    }

    func check() {
        controller.checkForUpdates(nil)
    }
}

/// Unnumbered local builds use a placeholder build number. Keep the local
/// build when the production feed offers the same release version.
private final class LocalBuildUpdateDelegate: NSObject, SPUUpdaterDelegate {
    private let version: String

    init(version: String) {
        self.version = version
    }

    func bestValidUpdate(in appcast: SUAppcast, for updater: SPUUpdater) -> SUAppcastItem? {
        let comparator = SUStandardVersionComparator.default
        let newerUpdates = appcast.items.filter {
            comparator.compareVersion(version, toVersion: $0.displayVersionString) == .orderedAscending
        }
        return newerUpdates.max {
            comparator.compareVersion($0.versionString, toVersion: $1.versionString) == .orderedAscending
        } ?? .empty()
    }
}

struct AppUpdateSettings: View {
    @ObservedObject var updater: AppUpdater

    var body: some View {
        Section {
            LabeledContent(L10n.string("updates.section")) {
                Button(L10n.string("updates.check")) { updater.check() }
                    .disabled(!updater.canCheck)
            }
            Toggle(L10n.string("updates.automaticCheck"), isOn: $updater.automaticallyChecks)
            Toggle(L10n.string("updates.automaticInstall"), isOn: $updater.automaticallyInstalls)
                .disabled(!updater.automaticallyChecks)
        }
    }
}
#endif
