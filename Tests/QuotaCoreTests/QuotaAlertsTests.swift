import XCTest
@testable import QuotaCore

final class QuotaAlertsTests:XCTestCase {
    let now=Date(timeIntervalSince1970:1_800_000_000)
    func snapshot(_ remaining:Double,at date:Date,reset:Date?=nil,source:QuotaSource = .official,failure:QuotaFailure?=nil,cards:ResetCards?=nil)->QuotaSnapshot {
        QuotaSnapshot(source:source,fetchedAt:date,quotas:[WeeklyQuota(id:"codex/primary",label:"Codex",remaining:remaining,resetsAt:reset,period:.fiveHours)],failure:failure,resetCards:cards)
    }
    var preferences:RingPreferences {
        var p=RingPreferences();p.alerts.enabled=true;p.resetConfetti=true;return p
    }
    func testWarningReceiptsSurviveRestartAndRearmAtNewBoundary() throws {
        var engine=QuotaAlertEngine()
        let reset=now.addingTimeInterval(7200)
        let first=engine.evaluate(snapshot(10,at:now,reset:reset),preferences:preferences,notificationsAllowed:true,now:now)
        XCTAssertEqual(first.alerts.filter{$0.kind == .low}.count,1)
        XCTAssertFalse(first.celebrate)
        let saved=try JSONEncoder().encode(engine.receipts)
        engine=QuotaAlertEngine(receipts:try JSONDecoder().decode([String:Date].self,from:saved))
        XCTAssertTrue(engine.evaluate(snapshot(9,at:now,reset:reset),preferences:preferences,notificationsAllowed:true,now:now).alerts.isEmpty)
        let next=now.addingTimeInterval(7201)
        let result=engine.evaluate(snapshot(10,at:next,reset:next.addingTimeInterval(7200)),preferences:preferences,notificationsAllowed:true,now:next)
        XCTAssertEqual(result.alerts.filter{$0.kind == .low}.count,1)
        XCTAssertFalse(result.celebrate)
    }
    func testLowQuotaWarnsAtEachInclusiveThresholdOnce() {
        var engine=QuotaAlertEngine()
        let samples:[(Double,Int?)]=[(10.1,nil),(10,10),(9,nil),(5,5),(4,nil),(1,1),(0,nil)]
        for (index,sample) in samples.enumerated() {
            let (remaining,threshold)=sample
            let time=now.addingTimeInterval(Double(index*60))
            let result=engine.evaluate(snapshot(remaining,at:time),preferences:preferences,notificationsAllowed:true,now:time)
            XCTAssertEqual(result.alerts.map(\.key),threshold.map { ["low/codex/fiveHours/unknown/\($0)"] } ?? [])
        }
    }
    func testSkippedThresholdsDoNotSendMultipleAlertsOrReplayAfterRestart() {
        let legacyKey="low/codex/fiveHours/unknown"
        var engine=QuotaAlertEngine(receipts:[legacyKey:now])
        let first=engine.evaluate(snapshot(0,at:now),preferences:preferences,notificationsAllowed:true,now:now)
        XCTAssertEqual(first.alerts.map(\.key),["\(legacyKey)/1"])
        engine=QuotaAlertEngine(receipts:engine.receipts)
        let next=now.addingTimeInterval(60)
        let result=engine.evaluate(snapshot(6,at:next),preferences:preferences,notificationsAllowed:true,now:next)
        XCTAssertTrue(result.alerts.isEmpty)
    }
    func testLegacyThresholdIsIgnoredWithoutLosingOtherAlertPreferences() throws {
        let saved=Data(#"{"enabled":true,"lowQuota":false,"remainingThreshold":30,"predictedExhaustion":false,"predictionMinutes":30,"restored":false,"resetCards":false,"cardDays":7}"#.utf8)
        let decoded=try JSONDecoder().decode(QuotaAlertPreferences.self,from:saved)
        XCTAssertTrue(decoded.enabled)
        XCTAssertFalse(decoded.lowQuota)
        XCTAssertFalse(decoded.predictedExhaustion)
        XCTAssertEqual(decoded.predictionMinutes,30)
        XCTAssertFalse(decoded.restored)
        XCTAssertFalse(decoded.resetCards)
        XCTAssertEqual(decoded.cardDays,7)
    }
    func testRecoveryAndConfettiFireOnceAndIgnoreJitter() {
        var engine=QuotaAlertEngine();let reset=now.addingTimeInterval(7200)
        _=engine.evaluate(snapshot(0,at:now,reset:reset),preferences:preferences,notificationsAllowed:true,now:now)
        let later=now.addingTimeInterval(60)
        let result=engine.evaluate(snapshot(100,at:later,reset:reset.addingTimeInterval(3600)),preferences:preferences,notificationsAllowed:true,now:later)
        XCTAssertEqual(result.alerts.map(\.kind),[.restored]);XCTAssertTrue(result.celebrate)
        XCTAssertFalse(engine.evaluate(snapshot(100,at:later.addingTimeInterval(60),reset:reset.addingTimeInterval(3600)),preferences:preferences,notificationsAllowed:true,now:later.addingTimeInterval(60)).celebrate)
        XCTAssertFalse(engine.evaluate(snapshot(99,at:later.addingTimeInterval(120),reset:reset.addingTimeInterval(3600)),preferences:preferences,notificationsAllowed:true,now:later.addingTimeInterval(120)).celebrate)
    }
    func testInvalidAndDebugSamplesCannotCreateRecovery() {
        for bad in [snapshot(0,at:now,source:.debug),snapshot(0,at:now,failure:.connection),snapshot(0,at:now.addingTimeInterval(-301)),snapshot(0,at:now,reset:now.addingTimeInterval(-1))] {
            var engine=QuotaAlertEngine()
            XCTAssertTrue(engine.evaluate(bad,preferences:preferences,notificationsAllowed:true,now:now).alerts.isEmpty)
            XCTAssertFalse(engine.evaluate(snapshot(100,at:now.addingTimeInterval(60)),preferences:preferences,notificationsAllowed:true,now:now.addingTimeInterval(60)).celebrate)
        }
    }
    func testIndependentPermissionAndAnimationSwitches() {
        var engine=QuotaAlertEngine(),p=preferences
        p.alerts.enabled=false
        _=engine.evaluate(snapshot(0,at:now),preferences:p,notificationsAllowed:false,now:now)
        let result=engine.evaluate(snapshot(100,at:now.addingTimeInterval(60)),preferences:p,notificationsAllowed:false,now:now.addingTimeInterval(60))
        XCTAssertTrue(result.alerts.isEmpty);XCTAssertTrue(result.celebrate)
        engine=QuotaAlertEngine();p.resetConfetti=false;p.alerts.enabled=true
        _=engine.evaluate(snapshot(0,at:now),preferences:p,notificationsAllowed:true,now:now)
        let notified=engine.evaluate(snapshot(100,at:now.addingTimeInterval(60)),preferences:p,notificationsAllowed:true,now:now.addingTimeInterval(60))
        XCTAssertEqual(notified.alerts.map(\.kind),[.restored]);XCTAssertFalse(notified.celebrate)
    }
    func testDeadlineChangingWithoutUsageRecoveryIsNotReset() {
        var engine=QuotaAlertEngine()
        _=engine.evaluate(snapshot(40,at:now,reset:now.addingTimeInterval(100)),preferences:preferences,notificationsAllowed:true,now:now)
        let later=now.addingTimeInterval(60)
        XCTAssertFalse(engine.evaluate(snapshot(39,at:later,reset:now.addingTimeInterval(1000)),preferences:preferences,notificationsAllowed:true,now:later).celebrate)
    }
    func testCardExpiryBoundariesAndDuplicateDates() {
        let expiry=now.addingTimeInterval(3*86400)
        let cards=ResetCards(availableCount:5,details:[
            ResetCard(title:"reset",expiresAt:expiry,status:"available"),
            ResetCard(title:"reset",expiresAt:expiry,status:"available"),
            ResetCard(title:"reset",expiresAt:now,status:"available"),
            ResetCard(title:"reset",expiresAt:expiry.addingTimeInterval(1),status:"available"),
            ResetCard(title:"reset",expiresAt:now.addingTimeInterval(60),status:"used")])
        var engine=QuotaAlertEngine()
        let result=engine.evaluate(snapshot(100,at:now,cards:cards),preferences:preferences,notificationsAllowed:true,now:now)
        XCTAssertEqual(result.alerts.map(\.kind),[.card])
        XCTAssertTrue(engine.evaluate(snapshot(100,at:now,cards:cards),preferences:preferences,notificationsAllowed:true,now:now).alerts.isEmpty)
    }
    func testPredictionUsesPaceAboveLowQuotaThresholds() {
        var engine=QuotaAlertEngine()
        // 1 hour elapsed, 80% used: 15 minutes until exhaustion.
        let result=engine.evaluate(snapshot(20,at:now,reset:now.addingTimeInterval(4*3600)),preferences:preferences,notificationsAllowed:true,now:now)
        XCTAssertEqual(result.alerts.map(\.kind),[.prediction])
    }
    func testBaselineResetAndLongGapSuppressCelebration() {
        var engine=QuotaAlertEngine()
        _=engine.evaluate(snapshot(0,at:now),preferences:preferences,notificationsAllowed:true,now:now)
        engine.clearBaseline()
        XCTAssertFalse(engine.evaluate(snapshot(100,at:now.addingTimeInterval(60)),preferences:preferences,notificationsAllowed:true,now:now.addingTimeInterval(60)).celebrate)
        _=engine.evaluate(snapshot(0,at:now.addingTimeInterval(120)),preferences:preferences,notificationsAllowed:true,now:now.addingTimeInterval(120))
        XCTAssertFalse(engine.evaluate(snapshot(100,at:now.addingTimeInterval(1000)),preferences:preferences,notificationsAllowed:true,now:now.addingTimeInterval(1000)).celebrate)
    }
}
