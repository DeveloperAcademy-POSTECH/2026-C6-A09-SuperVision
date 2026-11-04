//
//  SimulatorSessionRecoveryUITests.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import XCTest

@MainActor final class RecoveryUIProbe: XCTestCase {
    func waitEnabled(_ element: XCUIElement, timeout: Double = 25) -> Bool {
        let expectation = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == true AND enabled == true"), object: element)
        return XCTWaiter.wait(for: [expectation], timeout: timeout) == .completed
    }
    func waitGone(_ element: XCUIElement) {
        let expectation = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == false"), object: element)
        XCTAssertEqual(XCTWaiter.wait(for: [expectation], timeout: 15), .completed)
    }
    func scene(containing button: String, app: XCUIApplication) -> XCUIElement {
        app.otherElements.matching(NSPredicate(format: "identifier BEGINSWITH 'com.SuperVision.DYNO:SFBSystemService-'"))
            .containing(.button, identifier: button).firstMatch
    }
    func closeScene(_ sceneID: String, chrome: XCUIApplication) {
        let root = chrome.otherElements.matching(identifier: "ChromeWindowRootView com.SuperVision.DYNO " + sceneID)
            .containing(.button, identifier: "CloseButton").firstMatch
        let close = root.buttons["CloseButton"]
        XCTAssertTrue(waitEnabled(close, timeout: 10))
        print("RECOVERY97_SYSTEM_X=" + root.debugDescription)
        close.tap()
    }
    func testHUDSystemXAndHomeReturn() throws {
        continueAfterFailure = false
        let app = XCUIApplication(bundleIdentifier: "com.SuperVision.DYNO")
        let chrome = XCUIApplication(bundleIdentifier: "com.apple.RealityChrome")
        let start = app.buttons["바로 게임하러 가기"]
        let pause = app.buttons["일시정지"]
        let resume = app.buttons["이어하기"]
        app.activate()
        XCTAssertTrue(start.waitForExistence(timeout: 20))
        let oldTitleID = scene(containing: "바로 게임하러 가기", app: app).identifier
        start.tap()
        XCTAssertTrue(waitEnabled(pause))
        Thread.sleep(forTimeInterval: 2)
        print("RECOVERY97_PLAYING=" + app.debugDescription)
        let spaceID = app.otherElements.matching(NSPredicate(format: "identifier BEGINSWITH 'com.SuperVision.DYNO:SFBSystemService-'"))
            .allElementsBoundByIndex.first { $0.frame.width > 1000 }?.identifier
        XCTAssertNotNil(spaceID, "An immersive Unity scene must be present before closing the HUD")
        let hudID = scene(containing: "일시정지", app: app).identifier
        closeScene(hudID, chrome: chrome)
        XCTAssertTrue(resume.waitForExistence(timeout: 15))
        XCTAssertFalse(start.exists, "HUD X must not return to Title")
        XCTAssertTrue(app.otherElements[spaceID!].exists, "HUD X must preserve the same immersive scene")
        print("RECOVERY97_HUD_X_PAUSED=" + app.debugDescription)
        Thread.sleep(forTimeInterval: 2)
        resume.tap()
        waitGone(resume)
        XCTAssertTrue(waitEnabled(pause))
        XCTAssertTrue(app.otherElements[spaceID!].exists)
        print("RECOVERY97_HUD_X_RESUMED=" + app.debugDescription)
        print("RECOVERY97_BEFORE_HOME=" + app.debugDescription)
        XCUIDevice.shared.press(.home)
        print("RECOVERY97_HOME_ENTERED")
        Thread.sleep(forTimeInterval: 5)
        app.activate()
        XCTAssertTrue(start.waitForExistence(timeout: 20))
        XCTAssertTrue(app.staticTexts["게임 공간이 종료되어 시작 화면으로 돌아왔어요. 다시 시작할 수 있어요."].exists)
        let newTitleID = scene(containing: "바로 게임하러 가기", app: app).identifier
        XCTAssertEqual(oldTitleID, newTitleID, "Return must reveal the original centered Title window")
        print("RECOVERY97_HOME_TITLE=" + app.debugDescription)
        Thread.sleep(forTimeInterval: 3)
        start.tap()
        XCTAssertTrue(waitEnabled(pause))
        pause.tap()
        XCTAssertTrue(resume.waitForExistence(timeout: 15))
        let menuID = scene(containing: "이어하기", app: app).identifier
        let secondSpaceID = app.otherElements.matching(NSPredicate(format: "identifier BEGINSWITH 'com.SuperVision.DYNO:SFBSystemService-'"))
            .allElementsBoundByIndex.first { $0.frame.width > 1000 }!.identifier
        // Focus the menu before targeting its chrome; Simulator chrome controls
        // share 2D coordinates across windows even when scene IDs differ.
        scene(containing: "이어하기", app: app).staticTexts["일시정지"].firstMatch.tap()
        closeScene(menuID, chrome: chrome)
        print("RECOVERY97_AFTER_MENU_X=" + app.debugDescription)
        waitGone(resume)
        XCTAssertTrue(waitEnabled(pause))
        XCTAssertTrue(app.otherElements[secondSpaceID].exists)
        pause.tap()
        XCTAssertTrue(resume.waitForExistence(timeout: 15))
        resume.tap()
        waitGone(resume)
        XCTAssertTrue(waitEnabled(pause))
        print("RECOVERY97_REENTERED=" + app.debugDescription)
        Thread.sleep(forTimeInterval: 2)
        print("RECOVERY97_END")
    }
}
