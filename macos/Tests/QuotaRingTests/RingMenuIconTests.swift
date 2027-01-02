import AppKit
import XCTest
import QuotaCore
@testable import QuotaRing

final class RingMenuIconTests:XCTestCase {
    @MainActor
    func testEveryRingActionHasAnImage() {
        let entries=RingMenuSpec.entries(for:RingPreferences()) + [.positionLock(locked:true)]
        for entry in entries {
            let item=RingApplication.ringMenuItem(for:entry,canRefresh:true,canToggleLock:true)
            XCTAssertNotNil(item.image,"Missing icon for \(entry)")
            if #available(macOS 27.0, *) {
                XCTAssertEqual(item.value(forKey:"preferredImageVisibility") as? Int,1,"Hidden icon for \(entry)")
            }
            XCTAssertNotNil(item.action)
            XCTAssertNil(item.toolTip)
        }
        let pinned=RingApplication.ringMenuItem(for:.positionLock(locked:true),canRefresh:true,canToggleLock:false)
        XCTAssertFalse(pinned.isEnabled)
        XCTAssertNil(pinned.toolTip)
    }
}
