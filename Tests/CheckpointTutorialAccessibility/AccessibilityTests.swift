import XCTest

final class AccessibilityTests: XCTestCase {
    private func launch(_ arguments: [String] = []) -> XCUIApplication {
        let app = XCUIApplication()
        app.launchArguments = arguments
        app.launch()
        XCTAssertTrue(app.buttons["tutorial.continue"].waitForExistence(timeout: 15))
        return app
    }

    private func capture(_ name: String, app: XCUIApplication) {
        let attachment = XCTAttachment(screenshot: app.screenshot())
        attachment.name = name
        attachment.lifetime = .keepAlways
        add(attachment)
        let tree = XCTAttachment(string: app.debugDescription)
        tree.name = name + "-accessibility-tree"
        tree.lifetime = .keepAlways
        add(tree)
    }

    func testDefaultPagesAndCompletion() {
        let app = launch()
        XCTAssertTrue(app.staticTexts["tutorial.heading.0"].exists)
        capture("default-page-1", app: app)
        app.images["tutorial.artwork.0"].swipeLeft()
        XCTAssertTrue(app.staticTexts["tutorial.heading.1"].waitForExistence(timeout: 5))
        capture("default-page-2", app: app)
        app.buttons["tutorial.continue"].tap()
        XCTAssertEqual(app.buttons["tutorial.continue"].label, "등반 시작하기")
        XCTAssertTrue(app.images["tutorial.artwork.2"].label.contains("10초"))
        capture("default-page-3", app: app)
        app.buttons["tutorial.continue"].tap()
        XCTAssertTrue(app.staticTexts["qa.completed"].waitForExistence(timeout: 5))
    }

    func testPageIndicatorAndNavigation() {
        let app = launch(["--accessible"])
        XCTAssertFalse(app.buttons["이전 안내"].exists)
        XCTAssertFalse(app.buttons["다음 안내"].exists)
        let indicator = app.otherElements["tutorial.pageIndicator"]
        XCTAssertEqual(indicator.value as? String, "1 / 3")
        XCTAssertGreaterThanOrEqual(indicator.frame.height, 60)
        XCTAssertGreaterThanOrEqual(indicator.frame.width, 60)
        app.images["tutorial.artwork.0"].swipeLeft()
        XCTAssertTrue(app.staticTexts["tutorial.heading.1"].waitForExistence(timeout: 5))
        XCTAssertEqual(indicator.value as? String, "2 / 3")
        app.images["tutorial.artwork.1"].swipeRight()
        XCTAssertTrue(app.staticTexts["tutorial.heading.0"].waitForExistence(timeout: 5))
        app.buttons["tutorial.continue"].tap()
        XCTAssertEqual(indicator.value as? String, "3 / 3")
        capture("accessible-navigation", app: app)
    }

    func testLargestTextRemainsReachable() {
        let app = launch(["--large"])
        XCTAssertTrue(app.scrollViews["tutorial.scroll.0"].exists)
        XCTAssertTrue(app.buttons["tutorial.continue"].isHittable)
        capture("largest-text-page-1", app: app)
        app.scrollViews["tutorial.scroll.0"].swipeUp()
        XCTAssertTrue(app.images["tutorial.artwork.0"].isHittable)
        app.images["tutorial.artwork.0"].swipeLeft()
        XCTAssertTrue(app.staticTexts["tutorial.heading.1"].waitForExistence(timeout: 5))
        app.buttons["tutorial.continue"].tap()
        XCTAssertTrue(app.buttons["tutorial.continue"].isHittable)
        capture("largest-text-page-3", app: app)
        app.buttons["tutorial.continue"].tap()
        XCTAssertTrue(app.staticTexts["qa.completed"].waitForExistence(timeout: 5))
    }

    func testSystemAccessibilityAudit() throws {
        let app = launch(["--accessible"])
        for page in 0..<3 {
            XCTAssertTrue(app.staticTexts["tutorial.heading.\(page)"].waitForExistence(timeout: 5))
            try app.performAccessibilityAudit()
            if page < 2 { app.images["tutorial.artwork.\(page)"].swipeLeft() }
        }
    }

    func testLargestTextAccessibilityAudit() throws {
        let app = launch(["--large", "--accessible"])
        for page in 0..<3 {
            XCTAssertTrue(app.staticTexts["tutorial.heading.\(page)"].waitForExistence(timeout: 5))
            try app.performAccessibilityAudit()
            if page < 2 { app.images["tutorial.artwork.\(page)"].swipeLeft() }
        }
    }
}
