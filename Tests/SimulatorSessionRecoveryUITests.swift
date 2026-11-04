//
//  SimulatorSessionRecoveryUITests.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//

import XCTest
@MainActor final class RecoveryUIProbe: XCTestCase {
 func waitEnabled(_ e: XCUIElement, timeout: Double = 25) -> Bool {
  let wait = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == true AND enabled == true"), object: e)
  return XCTWaiter.wait(for: [wait], timeout: timeout) == .completed
 }
 func testHomeDwellAndMenuXResume() throws {
  continueAfterFailure = false
  let app = XCUIApplication(bundleIdentifier: "com.SuperVision.DYNO")
  let chrome = XCUIApplication(bundleIdentifier: "com.apple.RealityChrome")
  let start = app.buttons["바로 게임하러 가기"]
  let pause = app.buttons["일시정지"]
  let resume = app.buttons["이어하기"]
  app.activate()
  XCTAssertTrue(start.waitForExistence(timeout: 20)); start.tap()
  XCTAssertTrue(waitEnabled(pause))
  print("RECOVERY97_FINAL_PLAYING=" + app.debugDescription)
  XCUIDevice.shared.press(.home)
  print("RECOVERY97_FINAL_HOME_ENTERED")
  Thread.sleep(forTimeInterval: 5)
  print("RECOVERY97_FINAL_HOME_DWELL_COMPLETE=" + app.debugDescription)
  app.activate()
  XCTAssertTrue(start.waitForExistence(timeout: 20))
  XCTAssertTrue(app.staticTexts["게임 공간이 종료되어 시작 화면으로 돌아왔어요. 다시 시작할 수 있어요."].exists)
  print("RECOVERY97_FINAL_RESTORED=" + app.debugDescription)
  start.tap(); XCTAssertTrue(waitEnabled(pause))
  print("RECOVERY97_FINAL_REENTERED=" + app.debugDescription)
  pause.tap(); XCTAssertTrue(resume.waitForExistence(timeout: 15))
  let menuScene = app.otherElements.matching(NSPredicate(format: "identifier BEGINSWITH 'com.SuperVision.DYNO:SFBSystemService-'")).containing(.button, identifier: "이어하기").firstMatch.identifier
  XCTAssertFalse(menuScene.isEmpty)
  let root = chrome.otherElements.matching(identifier: "ChromeWindowRootView com.SuperVision.DYNO " + menuScene).containing(.button, identifier: "CloseButton").firstMatch
  let x = root.buttons["CloseButton"]
  XCTAssertTrue(x.isEnabled)
  print("RECOVERY97_FINAL_SYSTEM_X=" + root.debugDescription)
  x.tap()
  let gone = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == false"), object: resume)
  XCTAssertEqual(XCTWaiter.wait(for: [gone], timeout: 10), .completed)
  XCTAssertTrue(waitEnabled(pause))
  print("RECOVERY97_FINAL_AFTER_X=" + app.debugDescription)
  pause.tap(); XCTAssertTrue(resume.waitForExistence(timeout: 10)); resume.tap()
  XCTAssertTrue(waitEnabled(pause))
  let goneAgain = XCTNSPredicateExpectation(predicate: NSPredicate(format: "exists == false"), object: resume)
  XCTAssertEqual(XCTWaiter.wait(for: [goneAgain], timeout: 10), .completed)
  print("RECOVERY97_FINAL_RESUMED=" + app.debugDescription)
  Thread.sleep(forTimeInterval: 2)
  print("RECOVERY97_FINAL_END")
 }
}
