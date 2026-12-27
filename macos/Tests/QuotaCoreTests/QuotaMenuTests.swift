import XCTest
@testable import QuotaCore

final class QuotaMenuTests:XCTestCase {
    override func setUp() { super.setUp();L10n.apply(languageCode:"zh-Hans") }
    func testResetCountdownUpdatesFromAbsoluteDeadlineAcrossDayAndSecondBoundaries() throws {
        let row=try XCTUnwrap(data(live()).rows.first(where:{$0.period == .week}))
        XCTAssertEqual(row.resetCountdown(at:now),"1天0时0分0秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(1)),"23时59分59秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(82800)),"1时0分0秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(82801)),"59分59秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(86338)),"1分2秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(86340)),"1分0秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(86341)),"59秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(86399.5)),"1秒 后重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(86400)),"等待重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(86401)),"等待重置")
        XCTAssertEqual(row.resetCountdown(at:now.addingTimeInterval(-93784)),"2天2时3分4秒 后重置")
    }
    func testUnknownResetDoesNotInventCountdown() throws {
        let snapshot=QuotaSnapshot(source:.official,fetchedAt:now,quotas:[WeeklyQuota(id:"codex/secondary",label:"Codex",remaining:50,resetsAt:nil)])
        let row=try XCTUnwrap(data(snapshot,support:false).rows.first)
        XCTAssertEqual(row.resetCountdown(at:now),"重置时间未提供")
        XCTAssertEqual(row.resetDescription(at:now),"重置时间未提供")
    }
    func testDebugCountdownKeepsFallbackDeadlineAcrossRedrawsAndPrefersRealReset() throws {
        let state=QuotaDebugState(isEnabled:true)
        let deadline=now.addingTimeInterval(3600)
        for elapsed:TimeInterval in [0,5,60] {
            let time=now.addingTimeInterval(elapsed)
            let debug=state.snapshot(live:live(five:false),now:time,fallbackFiveHourReset:deadline)
            XCTAssertEqual(debug.display(period:.fiveHours,now:time).quota?.resetsAt,deadline)
        }
        let debug=state.snapshot(live:live(),now:now,fallbackFiveHourReset:now.addingTimeInterval(7200))
        XCTAssertEqual(debug.display(period:.fiveHours,now:now).quota?.resetsAt,deadline)
    }
    let now=Date(timeIntervalSince1970:1793700000)
    func live(five:Bool=true)->QuotaSnapshot {
        var rows=[WeeklyQuota(id:"codex/secondary",label:"Codex",remaining:55,resetsAt:now.addingTimeInterval(86400))]
        if five { rows.append(WeeklyQuota(id:"codex/primary",label:"Codex",remaining:17.5,resetsAt:now.addingTimeInterval(3600),period:.fiveHours)) }
        return QuotaSnapshot(source:.official,fetchedAt:now,quotas:rows)
    }
    func data(_ snapshot:QuotaSnapshot,preferences:RingPreferences=RingPreferences(),support:Bool?=true)->QuotaMenuPresentation {
        QuotaMenuPresentation(snapshot:snapshot,metadata:snapshot,preferences:preferences,fiveHourSupport:support,lastRefreshedAt:now,now:now)
    }
    func testMenuNumbersFollowMetricAndVisiblePeriodsButIgnoreCenterChoice() {
        var p=RingPreferences();p.showFiveHours=true;p.metric = .used
        let week=data(live(),preferences:p)
        XCTAssertEqual(week.title,"45% | 82.5%");XCTAssertEqual(week.rows.map(\.used),[82.5,45])
        XCTAssertEqual(week.rows.map(\.period),[.fiveHours,.week])
        p.centerPeriod = .fiveHours;p.metric = .remaining
        let five=data(live(),preferences:p)
        XCTAssertEqual(five.title,"55% | 17.5%");XCTAssertEqual(five.selectionText,"本周剩余 55% · 5小时剩余 17.5%")
        XCTAssertEqual(five.rows.map(\.used),week.rows.map(\.used))
        XCTAssertTrue(five.rows.allSatisfy { $0.metric == .remaining })
        XCTAssertTrue(week.rows.allSatisfy { $0.metric == .used })
        XCTAssertEqual(five.rows[0].progressPercent,17.5)
        XCTAssertEqual(week.rows[0].progressPercent,82.5)
        XCTAssertEqual(five.rows[0].band,.orange)
        XCTAssertEqual(week.updatedText,"刷新于 18:00:00")
        XCTAssertFalse(five.title.contains("剩余"));XCTAssertFalse(five.title.contains("已用"))
    }
    func testUnavailableFiveHoursIsHiddenAndCannotControlBar() {
        var p=RingPreferences();p.showFiveHours=true;p.centerPeriod = .fiveHours
        let view=data(live(five:false),preferences:p,support:false)
        XCTAssertEqual(view.rows.map(\.period),[.week]);XCTAssertEqual(view.title,"55%")
    }
    func testPanelShowsSupportedPeriodsRegardlessOfVisibleRings() {
        var p=RingPreferences();p.showWeek=false;p.showFiveHours=true
        let view=data(live(),preferences:p)
        XCTAssertEqual(view.rows.count,2);XCTAssertEqual(view.title,"17.5%")
    }
    func testMissingUsageHasOneStatusAndNoProgressOrFakeNumber() {
        let scenarios:[(QuotaSnapshot,DisplayStatus)]=[
            (QuotaSnapshot(source:.official,fetchedAt:now,loading:true),.loading),
            (QuotaSnapshot(source:.official,fetchedAt:now),.noData),
            (QuotaSnapshot(source:.official,fetchedAt:now,failure:.connection),.connection),
            (QuotaSnapshot(source:.official,fetchedAt:now,quotas:live().quotas,failure:.offline),.offline),
            (QuotaSnapshot(source:.official,fetchedAt:now.addingTimeInterval(-301),quotas:live().quotas),.stale)
        ]
        for (snapshot,status) in scenarios {
            let view=data(snapshot)
            XCTAssertEqual(view.title,"—")
            XCTAssertTrue(view.rows.allSatisfy { $0.progressPercent == nil })
            XCTAssertEqual(view.unavailableRow?.status,status)
            XCTAssertEqual(view.lastRefreshedAt,now)
        }
        let partial=data(live(five:false))
        XCTAssertNil(partial.unavailableRow)
        XCTAssertEqual(partial.rows.first?.status,.noData)
        XCTAssertEqual(partial.rows.last?.progressPercent,55)
    }
    func testDebugLabelStaysOutOfBarAndMetadataRemainsReal() {
        let metadata=live()
        let debug=QuotaDebugState(isEnabled:true,weekUsed:90,fiveHoursUsed:20).snapshot(live:metadata)
        var p=RingPreferences();p.metric = .used
        let view=QuotaMenuPresentation(snapshot:debug,metadata:metadata,preferences:p,fiveHourSupport:true,lastRefreshedAt:now,now:now)
        XCTAssertEqual(view.title,"90%");XCTAssertTrue(view.help.contains("调试"))
        XCTAssertEqual(view.rows.map(\.used),[20,90]);XCTAssertEqual(view.cardsSummary,"未提供")
        XCTAssertEqual(view.rows[0].resetText,data(metadata).rows[0].resetText)
    }
    func testMenuIconAndQuotaVisibilityPersistIndependently() throws {
        let previous=try JSONDecoder().decode(RingPreferences.self,from:Data(#"{"showMenuBar":false}"#.utf8))
        XCTAssertFalse(previous.showMenuBar)
        XCTAssertTrue(previous.showMenuBarQuota)

        var iconOnly=RingPreferences()
        iconOnly.showMenuBarQuota=false
        XCTAssertEqual(try JSONDecoder().decode(RingPreferences.self,from:JSONEncoder().encode(iconOnly)),iconOnly)
    }
    func testCardColorsFollowRealExpiryAfterFilteringUsedCardsAndMissingDetails() {
        let cards=ResetCards(availableCount:5,details:[
            ResetCard(title:"Used",expiresAt:now,status:"used"),
            ResetCard(title:"Soon",expiresAt:now.addingTimeInterval(36*3600),status:"available"),
            ResetCard(title:"Unknown",expiresAt:nil,status:"available"),
            ResetCard(title:"Later",expiresAt:now.addingTimeInterval(96*3600),status:"available"),
            ResetCard(title:"Expired",expiresAt:now.addingTimeInterval(-1),status:"available")
        ])
        let real=QuotaSnapshot(source:.official,fetchedAt:now,quotas:live().quotas,resetCards:cards)
        let debug=QuotaDebugState(isEnabled:true).snapshot(live:live(),now:now)
        let view=QuotaMenuPresentation(snapshot:debug,metadata:real,preferences:RingPreferences(),fiveHourSupport:true,lastRefreshedAt:now,now:now)
        XCTAssertEqual(view.cardRows.map(\.expiryBand),[.orange,.normal,.yellow,.red,.normal])
        XCTAssertEqual(view.cardLines[0],"2026.11.05 06:00")
        XCTAssertEqual(view.cardLines[1],"时间未提供")
        XCTAssertTrue(view.cardLines[3].contains("已过期"))
        XCTAssertEqual(view.cardLines.last,"部分时间未提供")
        let later=QuotaMenuPresentation(snapshot:debug,metadata:real,preferences:RingPreferences(),fiveHourSupport:true,lastRefreshedAt:now,now:now.addingTimeInterval(12*3600))
        XCTAssertEqual(later.cardRows[0].expiryBand,.red)
    }
    func testCardCountdownTransitionsWithoutRefreshingSnapshot() throws {
        let expiry=now.addingTimeInterval(86401)
        let cards=ResetCards(availableCount:1,details:[ResetCard(title:"Reset",expiresAt:expiry,status:"available")])
        let snapshot=QuotaSnapshot(source:.official,fetchedAt:now,quotas:live().quotas,resetCards:cards)
        let row=try XCTUnwrap(data(snapshot).cardRows.first)
        XCTAssertEqual(row.displayText(at:now),row.text)
        XCTAssertEqual(row.expiryBand(at:now),.orange)
        XCTAssertEqual(row.displayText(at:now.addingTimeInterval(1)),"24时0分0秒")
        XCTAssertEqual(row.expiryBand(at:now.addingTimeInterval(1)),.red)
        XCTAssertEqual(row.displayText(at:expiry.addingTimeInterval(-3661)),"1时1分1秒")
        XCTAssertEqual(row.displayText(at:expiry.addingTimeInterval(-60)),"0时1分0秒")
        XCTAssertEqual(row.displayText(at:expiry.addingTimeInterval(-0.2)),"0时0分1秒")
        XCTAssertEqual(row.displayText(at:expiry),"已过期")
        XCTAssertEqual(row.displayText(at:expiry.addingTimeInterval(1)),"已过期")
        let unknown=QuotaMenuCardRow(text:"时间未提供",expiryBand:.normal,expiresAt:nil)
        XCTAssertEqual(unknown.displayText(at:now),"时间未提供")
    }
    func testCardsSectionOnlyAppearsWhenAvailableCardsAreReported() {
        let available=ResetCard(title:"Full reset",expiresAt:now.addingTimeInterval(3600),status:"available")
        let used=ResetCard(title:"Full reset",expiresAt:nil,status:"used")
        let cases:[(ResetCards?,Bool)]=[
            (nil,false),
            (ResetCards(availableCount:0,details:[]),false),
            (ResetCards(availableCount:nil,details:nil),false),
            (ResetCards(availableCount:nil,details:[used]),false),
            (ResetCards(availableCount:0,details:[available]),false),
            (ResetCards(availableCount:1,details:nil),true),
            (ResetCards(availableCount:nil,details:[available]),true)
        ]
        for (cards,visible) in cases {
            let snapshot=QuotaSnapshot(source:.official,fetchedAt:now,quotas:live().quotas,resetCards:cards)
            let view=data(snapshot)
            XCTAssertEqual(view.showsResetCards,visible)
            XCTAssertEqual(view.cardLines.isEmpty,!visible)
        }
    }
    func testDebugResetFallbackIsSharedByPanelAndTooltipAndKeepsProvidedDates() {
        let renderingTime=now.addingTimeInterval(120)
        var state=QuotaDebugState(isEnabled:true)
        for hasFive in [false,true] {
            let metadata=live(five:hasFive)
            let debug=state.snapshot(live:metadata,now:renderingTime)
            let view=QuotaMenuPresentation(snapshot:debug,metadata:metadata,preferences:RingPreferences(),fiveHourSupport:true,lastRefreshedAt:now,now:renderingTime)
            let details=QuotaDetailsPresentation(snapshot:debug,metadataSnapshot:metadata,preferences:RingPreferences(),fiveHourSupport:true,lastRefreshedAt:now,now:renderingTime)
            let expected=hasFive ? "19:00":"19:02"
            XCTAssertEqual(view.rows[0].resetText,"2026.11.03 "+expected)
            XCTAssertTrue(details.resetLines.contains("5小时系统自动重置：2026.11.03 "+expected))
            XCTAssertEqual(view.rows[1].resetText,"2026.11.04 18:00")
        }
        state.isEnabled=false
        XCTAssertNil(state.snapshot(live:live(five:false),now:renderingTime).display(period:.fiveHours,now:renderingTime).quota?.resetsAt)
    }
}
