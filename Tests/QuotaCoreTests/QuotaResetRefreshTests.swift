import XCTest
@testable import QuotaCore

final class QuotaResetRefreshTests:XCTestCase {
    private let reset=Date(timeIntervalSince1970:1793700000)

    func testResetTriggersRefreshAndRetriesOnceWhenNewWindowIsMissing() {
        var schedule=QuotaResetRefresh()
        let lastPoll=reset.addingTimeInterval(-30)
        schedule.observe(snapshot(fetchedAt:lastPoll,deadline:reset),selectedID:nil)

        XCTAssertFalse(schedule.isDue(after:lastPoll,now:reset.addingTimeInterval(-1)))
        XCTAssertTrue(schedule.isDue(after:lastPoll,now:reset))

        schedule.observe(QuotaSnapshot(source:.official,fetchedAt:reset.addingTimeInterval(1)),selectedID:nil)
        XCTAssertFalse(schedule.isDue(after:reset,now:reset.addingTimeInterval(14)))
        let retry=reset.addingTimeInterval(15)
        XCTAssertTrue(schedule.isDue(after:reset,now:retry))
        XCTAssertFalse(schedule.isDue(after:retry,now:reset.addingTimeInterval(60)))
    }

    func testNewWindowCancelsRetryAndOtherPoolsDoNotTriggerRefresh() {
        var schedule=QuotaResetRefresh()
        schedule.observe(snapshot(fetchedAt:reset.addingTimeInterval(-30),deadline:reset),selectedID:nil)
        let renewedAt=reset.addingTimeInterval(2)
        let nextReset=reset.addingTimeInterval(7*86400)
        let other=WeeklyQuota(id:"other/primary",label:"Other",remaining:30,resetsAt:reset,period:.fiveHours)
        schedule.observe(snapshot(fetchedAt:renewedAt,deadline:nextReset,other:[other]),selectedID:nil)

        XCTAssertFalse(schedule.isDue(after:renewedAt,now:reset.addingTimeInterval(15)))
        XCTAssertTrue(schedule.isDue(after:nextReset.addingTimeInterval(-30),now:nextReset))
    }

    private func snapshot(fetchedAt:Date,deadline:Date,other:[WeeklyQuota]=[])->QuotaSnapshot {
        let week=WeeklyQuota(id:"codex/secondary",label:"Codex",remaining:75,resetsAt:deadline)
        return QuotaSnapshot(source:.official,fetchedAt:fetchedAt,quotas:[week]+other)
    }
}
