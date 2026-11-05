//
//  SimulatorSystemResumeUITests.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import XCTest

@MainActor final class RecoveryUIProbe: XCTestCase {
    override func tearDown() {
        print("SYSTEM_RESUME_RECORDING_FINISHED")
        super.tearDown()
    }
    func waitEnabled(_ element: XCUIElement, timeout: Double = 25) -> Bool {
        let condition = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == true AND enabled == true"), object: element)
        return XCTWaiter.wait(for: [condition], timeout: timeout) == .completed
    }
    func waitGone(_ element: XCUIElement) {
        let condition = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == false"), object: element)
        let result = XCTWaiter.wait(for: [condition], timeout: 15)
        XCTAssertEqual(result, .completed)
    }
    func scene(containing button: String, app: XCUIApplication) -> XCUIElement {
        app.otherElements.matching(NSPredicate(format: "identifier BEGINSWITH 'com.SuperVision.DYNO:SFBSystemService-'"))
            .containing(.button, identifier: button).firstMatch
    }
    func seconds(_ value: String) throws -> Int {
        let clock = try XCTUnwrap(value.split(separator: " ").last)
        let parts = clock.split(separator: ":")
        XCTAssertEqual(parts.count, 2)
        return try XCTUnwrap(Int(parts[0])) * 60 + XCTUnwrap(Int(parts[1]))
    }
    func assertClockAdvances(_ app: XCUIApplication) throws {
        let clock = app.staticTexts.matching(NSPredicate(format: "label MATCHES '^[0-9]+:[0-9]{2}$'")).firstMatch
        let before = try seconds(clock.label)
        Thread.sleep(forTimeInterval: 3)
        let after = try seconds(clock.label)
        XCTAssertLessThan(after, before, "Continue must restart gameplay time after closing a system window")
        print("SYSTEM_RESUME_CLOCK_RUNNING before=\(before) after=\(after)")
    }
    func closeScene(_ sceneID: String, chrome: XCUIApplication) {
        let root = chrome.otherElements.matching(identifier: "ChromeWindowRootView com.SuperVision.DYNO " + sceneID)
            .containing(.button, identifier: "CloseButton").firstMatch
        let close = root.buttons["CloseButton"]
        XCTAssertTrue(waitEnabled(close, timeout: 10))
        print("SYSTEM_CHROME_CLOSE scene=\(sceneID) frame=\(close.frame) hittable=\(close.isHittable)")
        close.tap()
    }
    func testSystemHomeRetainsGame() throws {
        continueAfterFailure = false
        let app = XCUIApplication(bundleIdentifier: "com.SuperVision.DYNO")
        let chrome = XCUIApplication(bundleIdentifier: "com.apple.RealityChrome")
        let start = app.buttons["바로 게임하러 가기"]
        let pause = app.buttons["일시정지"]
        let resume = app.buttons["이어하기"]
        let retainedResume = app.buttons["이어서 플레이"]
        app.activate()
        XCTAssertTrue(start.waitForExistence(timeout: 20))
        XCTAssertTrue(app.staticTexts["긴 코스 · 약 10.6m"].exists,
                      "The ordinary title must expose the long course without personalized opt-in")
        let titleID = scene(containing: "바로 게임하러 가기", app: app).identifier
        start.tap()
        XCTAssertTrue(waitEnabled(pause, timeout: 65))
        for attempt in 1...3 {
            Thread.sleep(forTimeInterval: 2)
            let clock = app.staticTexts.matching(NSPredicate(format: "label MATCHES '^[0-9]+:[0-9]{2}$'")).firstMatch
            XCTAssertTrue(clock.exists)
            let captureAt = Date()
            let before = try seconds(clock.label)
            print("SYSTEM_RESUME_HOME_BEGIN \(attempt)")
            XCUIDevice.shared.press(.home)
            // AX snapshots can lag the rendered clock by two seconds while
            // spatial input waits for idle. Exclude the explicit Home wait.
            let foregroundBudget = Int(ceil(Date().timeIntervalSince(captureAt))) + 3
            Thread.sleep(forTimeInterval: 5)
            app.activate()
            XCTAssertTrue(waitEnabled(retainedResume, timeout: 20))
            XCTAssertFalse(start.exists)
            XCTAssertEqual(titleID, scene(containing: "이어서 플레이", app: app).identifier,
                           "Home return must reuse the original centered Title window")
            let frozen = app.staticTexts.matching(NSPredicate(format: "label BEGINSWITH '남은 시간 '")).firstMatch
            XCTAssertTrue(frozen.exists)
            let value = frozen.label
            let retained = try seconds(value)
            XCTAssertLessThanOrEqual(before - retained, foregroundBudget, "Home must not spend the five background seconds")
            XCTAssertLessThanOrEqual(retained, before + 1, "Home must not reset the clock")
            Thread.sleep(forTimeInterval: 2)
            XCTAssertEqual(frozen.label, value, "Retained time must stay frozen before explicit continue")
            let resumeAt = Date()
            retainedResume.tap()
            XCTAssertTrue(waitEnabled(pause, timeout: 25))
            waitGone(retainedResume)
            XCTAssertFalse(start.exists)
            let after = try seconds(clock.label)
            let resumedBudget = Int(ceil(Date().timeIntervalSince(resumeAt))) + 1
            XCTAssertLessThanOrEqual(retained - after, resumedBudget, "Continue must keep the retained timer")
            XCTAssertLessThanOrEqual(after, retained, "Continue must not reset the clock")
            XCTAssertLessThan(after, retained, "Continue must actually restart gameplay time")
            print("SYSTEM_RESUME_CLOCK before=\(before) retained=\(retained) after=\(after) foregroundBudget=\(foregroundBudget)")
            print("SYSTEM_RESUME_HOME_COMPLETED \(attempt)")
        }
        // Real system window chrome, without controlling the Mac pointer.
        let hudID = scene(containing: "일시정지", app: app).identifier
        closeScene(hudID, chrome: chrome)
        XCTAssertTrue(waitEnabled(resume, timeout: 15))
        XCTAssertFalse(retainedResume.exists, "Closing a HUD must not become a system-space suspension")
        XCTAssertFalse(start.exists)
        resume.tap()
        waitGone(resume)
        XCTAssertTrue(waitEnabled(pause))
        try assertClockAdvances(app)
        pause.tap()
        XCTAssertTrue(waitEnabled(resume))
        let menu = scene(containing: "이어하기", app: app)
        menu.staticTexts["일시정지"].firstMatch.tap()
        closeScene(menu.identifier, chrome: chrome)
        waitGone(resume)
        XCTAssertTrue(waitEnabled(pause))
        XCTAssertFalse(retainedResume.exists)
        pause.tap()
        XCTAssertTrue(waitEnabled(resume))
        resume.tap()
        waitGone(resume)
        XCTAssertTrue(waitEnabled(pause))
        try assertClockAdvances(app)
        print("SYSTEM_RESUME_CHROME_X_COMPLETED")
        Thread.sleep(forTimeInterval: 2)
    }
}
