//
//  SuperVisionUITests.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import XCTest

final class SuperVisionUITests: XCTestCase {
    @MainActor func testEnglishCalibrationPreparation() throws {
        let app = XCUIApplication()
        app.launchEnvironment["SV_UI_TESTS"] = "1"
        app.launchEnvironment["SV_CALIBRATION_TEST"] = "1"
        app.launchEnvironment["SV_CALIBRATION_ENGLISH"] = "1"
        app.launch()
        XCTAssertTrue(app.buttons["prepareMeasurement"].waitForExistence(timeout: 20))
        activate(app.buttons["prepareMeasurement"], until: app.buttons["calibrateSeated"])
        XCTAssertEqual(app.buttons["calibrateSeated"].label, "Capture seated pose")
        XCTAssertEqual(app.buttons["calibrateStanding"].label, "Capture standing pose")
        XCTAssertEqual(app.buttons["reselectLiveTarget"].label, "Reselect target · Reset assessment")
        XCTAssertFalse(app.buttons["startTimer"].isEnabled)
        app.buttons["calibrateSeated"].tap()
        expectation(for: NSPredicate(format: "label == %@", "Please capture the standing pose"), evaluatedWith: app.staticTexts["postureCalibrationStatus"])
        waitForExpectations(timeout: 5)
        app.buttons["calibrateStanding"].tap()
        expectation(for: NSPredicate(format: "enabled == true"), evaluatedWith: app.buttons["startTimer"])
        waitForExpectations(timeout: 8)
        XCTAssertEqual(app.staticTexts["postureCalibrationStatus"].label, "Calibration ready · Assessment can start")
    }
    @MainActor func testCalibratedLiveContractFlow() throws {
        try checkCalibratedFlow(partial: false)
    }
    @MainActor func testPartialPoseCalibratedFlow() throws {
        try checkCalibratedFlow(partial: true)
    }
    @MainActor private func checkCalibratedFlow(partial: Bool) throws {
        let app = XCUIApplication()
        app.launchEnvironment["SV_UI_TESTS"] = "1"
        app.launchEnvironment["SV_CALIBRATION_TEST"] = "1"
        if partial { app.launchEnvironment["SV_PARTIAL_POSE_TEST"] = "1" }
        app.launch()
        XCTAssertTrue(app.buttons["prepareMeasurement"].waitForExistence(timeout: 20))
        activate(app.buttons["prepareMeasurement"], until: app.buttons["calibrateSeated"])
        XCTAssertFalse(app.buttons["startTimer"].isEnabled)
        expectation(for: NSPredicate(format: "enabled == true"), evaluatedWith: app.buttons["calibrateSeated"])
        waitForExpectations(timeout: 5)
        app.buttons["calibrateSeated"].tap()
        expectation(for: NSPredicate(format: "label CONTAINS %@", "선 자세를 등록"), evaluatedWith: app.staticTexts["postureCalibrationStatus"])
        waitForExpectations(timeout: 5)
        app.buttons["calibrateStanding"].tap()
        expectation(for: NSPredicate(format: "enabled == true"), evaluatedWith: app.buttons["startTimer"])
        waitForExpectations(timeout: 8)
        XCTAssertEqual(app.staticTexts["repetitionCount"].label, "Rep0")
        if partial { XCTAssertTrue(app.staticTexts["poseTrackingStatus"].label.contains("8/10")) }
        app.buttons["startTimer"].tap()
        XCTAssertTrue(app.buttons["saveMeasurement"].waitForExistence(timeout: 25))
        XCTAssertTrue(app.staticTexts["completedAssessment"].label.hasPrefix("5회"))
        app.buttons["saveMeasurement"].tap()
        XCTAssertTrue(app.buttons["playReplay"].waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons["playReplay"].isEnabled)
        capture("probpose-calibrated-contract-result")
    }
    @MainActor private func launch(automatic: Bool = false, measurement: Bool = false) -> XCUIApplication {
        let app = XCUIApplication()
        app.launchEnvironment["SV_UI_TESTS"] = "1"
        if automatic { app.launchEnvironment["SV_SIMULATION_TEST"] = "1" }
        if measurement { app.launchArguments = ["--demo-patient"] }
        app.launch()
        if measurement {
            XCTAssertTrue(app.buttons["measurementBack"].waitForExistence(timeout:20))
        } else {
            XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 20))
            XCTAssertTrue(app.buttons["patient-김민수"].exists)
        }
        XCTAssertTrue(app.buttons["debugRestoreMain"].waitForExistence(timeout: 10))
        return app
    }
    @MainActor private func prepare(_ app: XCUIApplication) {
        activate(app.buttons["patient-김민수"],until:app.buttons["beginMeasurement"])
        app.buttons["beginMeasurement"].tap()
        XCTAssertTrue(app.buttons["debugRecognized"].isEnabled)
        app.buttons["debugRecognized"].tap()
        XCTAssertTrue(app.buttons["prepareMeasurement"].waitForExistence(timeout: 5))
        app.buttons["prepareMeasurement"].tap()
    }
    @MainActor private func activate(_ button: XCUIElement, until next: XCUIElement) {
        // Device Hub may drop a tap during a native window size transition. Confirm delivery.
        for _ in 0..<3 {
            if next.exists { return }
            button.tap()
            if next.waitForExistence(timeout:3) { return }
        }
        XCTFail("No screen transition after activating \(button.identifier)")
    }
    @MainActor func testLanguageSwitchPreservesMeasurement() throws {
        let app = launch()
        prepare(app)
        app.buttons["debugAddRepetition"].tap()
        app.buttons["English"].tap()
        XCTAssertEqual(app.staticTexts["repetitionCount"].label, "Rep1")
        XCTAssertEqual(app.buttons["startTimer"].label, "Start assessment")
        XCTAssertTrue(app.staticTexts["Repetitions · target 5"].exists)
        app.buttons["startTimer"].tap()
        XCTAssertTrue(app.buttons["stopTimer"].isEnabled)
        app.buttons["한국어"].tap()
        XCTAssertTrue(app.buttons["stopTimer"].isEnabled, "Changing language cannot pause or reset an assessment")
        XCTAssertEqual(app.staticTexts["repetitionCount"].label, "Rep1")
        app.buttons["stopTimer"].tap()
    }
    @MainActor func testEnglishReplayAndLanguagePersistence() throws {
        let app = launch(automatic: true, measurement: true)
        app.buttons["debugRecognized"].tap()
        activate(app.buttons["prepareMeasurement"], until: app.buttons["startTimer"])
        app.buttons["startTimer"].tap()
        XCTAssertTrue(app.buttons["saveMeasurement"].waitForExistence(timeout: 30))
        app.buttons["saveMeasurement"].tap()
        XCTAssertTrue(app.buttons["remeasure"].waitForExistence(timeout: 10))
        app.buttons["English"].tap()
        XCTAssertEqual(app.staticTexts["replayScope"].label, "All reps")
        XCTAssertEqual(app.buttons["remeasure"].label, "Measure again")
        app.buttons["debugPanelToggle"].tap()
        XCTAssertTrue(app.buttons["English"].waitForNonExistence(timeout: 5))
        activate(app.buttons["replayViewMenu"], until: app.buttons["replayViewSide"])
        XCTAssertEqual(app.buttons["replayViewSide"].label, "Side")
        app.buttons["replayViewSide"].tap()
        capture("english-result-replay")
        app.terminate()
        app.launchArguments = []
        app.launchEnvironment["SV_PRESERVE_LANGUAGE"] = "1"
        app.launch()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 15))
        XCTAssertTrue(app.staticTexts["Patients"].exists)
        if !app.buttons["한국어"].exists { app.buttons["debugPanelToggle"].tap() }
        XCTAssertTrue(app.buttons["한국어"].waitForExistence(timeout: 5))
        app.buttons["한국어"].tap()
        XCTAssertTrue(app.staticTexts["환자 명단"].exists)
    }
    @MainActor func testLifeSizeReplayFloorLifecycle() throws {
        let app = XCUIApplication()
        app.launchEnvironment["SV_UI_TESTS"] = "1"
        app.launchEnvironment["SV_SIMULATION_TEST"] = "1"
        app.launchArguments = ["--demo-replay"]
        app.launch()
        let toggle = app.buttons["openLifeSizeReplay"]
        let volumePlay = app.buttons["lifeSizeReplayPlay"]
        XCTAssertTrue(toggle.waitForExistence(timeout: 15))
        app.buttons["debugPanelToggle"].tap()
        XCTAssertTrue(app.buttons["debugRestoreMain"].waitForNonExistence(timeout: 5))
        if volumePlay.exists {
            toggle.tap()
            XCTAssertTrue(volumePlay.waitForNonExistence(timeout: 5))
        }
        activate(toggle, until: volumePlay)
        XCTAssertEqual(app.staticTexts["lifeSizePlacementStatus"].label, "바닥 배치 완료 · 실제 크기 1:1")
        XCTAssertEqual(app.staticTexts["lifeSizeReplayScope"].label, "전체")
        XCTAssertTrue(app.staticTexts["lifeSizeReplayTime"].label.hasPrefix("0.0s"))
        capture("life-size-recorded-pose")
        Thread.sleep(forTimeInterval: 2) // External simctl capture of the complete spatial layout.
        volumePlay.tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","재생 중"),evaluatedWith:app.staticTexts["replayTransportStatus"])
        waitForExpectations(timeout:5)
        volumePlay.tap()
        XCTAssertTrue(app.staticTexts["replayTransportStatus"].label.contains("정지"))
        app.buttons["lifeSizeReplayRestart"].tap()
        XCTAssertTrue(app.staticTexts["lifeSizeReplayTime"].label.hasPrefix("0.0s"))
        toggle.tap()
        XCTAssertTrue(volumePlay.waitForNonExistence(timeout: 5))
        activate(toggle, until: volumePlay)
        XCTAssertTrue(app.staticTexts["lifeSizeReplayTime"].label.hasPrefix("0.0s"))
        toggle.tap()
        // Physical gestures and room sensing still require device verification.
    }
    @MainActor func testLifeSizeReplayWithoutPatient() throws {
        let app = XCUIApplication()
        app.launchEnvironment["SV_UI_TESTS"] = "1"
        app.launchEnvironment["SV_SIMULATION_TEST"] = "1"
        app.launchArguments = ["--demo-replay"]
        app.launch()
        XCTAssertTrue(app.switches["showDummyPatient"].waitForExistence(timeout:15))
        app.switches["showDummyPatient"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForNonExistence(timeout:10))
        activate(app.buttons["openLifeSizeReplay"],until:app.buttons["lifeSizeReplayPlay"])
        XCTAssertEqual(app.staticTexts["lifeSizePlacementStatus"].label,"바닥 배치 완료 · 실제 크기 1:1")
        capture("floor-replay-no-patient")
        app.buttons["playReplay"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","재생 중"),evaluatedWith:app.staticTexts["replayTransportStatus"])
        waitForExpectations(timeout:5)
        app.buttons["openLifeSizeReplay"].tap()
        XCTAssertTrue(app.buttons["lifeSizeReplayPlay"].waitForNonExistence(timeout:5))
        XCTAssertTrue(app.staticTexts["replayTransportStatus"].label.contains("정지"))
        app.switches["showDummyPatient"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForExistence(timeout:15))
    }
    @MainActor func testManualLiveMeasurementResult() throws {
        let app = XCUIApplication()
        app.launchEnvironment["SV_UI_TESTS"] = "1"
        app.launchEnvironment["SV_CALIBRATION_TEST"] = "1"
        app.launch()
        XCTAssertTrue(app.buttons["prepareMeasurement"].waitForExistence(timeout:20))
        activate(app.buttons["prepareMeasurement"],until:app.buttons["calibrateSeated"])
        app.switches["automaticMeasurementFinish"].tap()
        app.buttons["calibrateSeated"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","선 자세를 등록"),evaluatedWith:app.staticTexts["postureCalibrationStatus"])
        waitForExpectations(timeout:5)
        app.buttons["calibrateStanding"].tap()
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:app.buttons["startTimer"])
        waitForExpectations(timeout:8)
        app.buttons["startTimer"].tap()
        expectation(for:NSPredicate(format:"label != %@","Rep0"),evaluatedWith:app.staticTexts["repetitionCount"])
        waitForExpectations(timeout:8)
        app.buttons["manualFinishMeasurement"].tap()
        XCTAssertTrue(app.staticTexts["manualMeasurementResult"].waitForExistence(timeout:10))
        XCTAssertTrue(app.staticTexts["manualMeasurementResult"].label.contains("수동 종료"))
        XCTAssertTrue(app.staticTexts["측정 조건 미입력"].exists)
        XCTAssertTrue(app.buttons["playReplay"].isEnabled)
        XCTAssertFalse(app.buttons["saveMeasurement"].exists,"Manual finish opens the saved result directly")
    }
    @MainActor func testDebugRecenterPatientFrame() throws {
        let app = launch(automatic:true,measurement:true)
        XCTAssertTrue(app.buttons["debugRecenterPatientFrame"].waitForExistence(timeout:15))
        app.buttons["debugRecognized"].tap()
        activate(app.buttons["prepareMeasurement"],until:app.buttons["startTimer"])
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:app.buttons["debugRecenterPatientFrame"])
        waitForExpectations(timeout:10)
        app.buttons["debugRecenterPatientFrame"].tap()
        XCTAssertEqual(app.staticTexts["debugGuidePlacementStatus"].label,"현재 시야 중앙으로 재정렬 완료")
        XCTAssertEqual(app.staticTexts["repetitionCount"].label,"Rep0")
        XCTAssertTrue(app.buttons["startTimer"].isEnabled)
        XCTAssertTrue(app.buttons["debugRestorePatientFrame"].isEnabled)
        app.buttons["debugRestorePatientFrame"].tap()
        XCTAssertEqual(app.staticTexts["debugGuidePlacementStatus"].label,"환자 기준 자동 프레임")
        app.buttons["startTimer"].tap()
        app.buttons["debugRecenterPatientFrame"].tap()
        XCTAssertTrue(app.buttons["stopTimer"].isEnabled,"Frame placement must not pause or reset the assessment")
        app.buttons["stopTimer"].tap()
        app.buttons["debugReturnToPatients"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout:10))
        XCTAssertFalse(app.buttons["debugRecenterPatientFrame"].isEnabled)
    }
    @MainActor func testAutomaticPatientSimulation() throws {
        let app = launch(automatic: true,measurement:true)
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForExistence(timeout: 15))
        XCTAssertFalse(app.buttons["dummySit"].exists, "Settings start collapsed")
        // List selection is exercised by the manual flow; isolate recorded-pose playback here.
        app.buttons["debugRecognized"].tap()
        XCTAssertTrue(app.buttons["prepareMeasurement"].waitForExistence(timeout: 10))
        XCTAssertFalse(app.staticTexts["recognitionGuideStatus"].label.contains("시야 중앙 가이드"), "Recognition locks the guide to the patient")
        capture("auto-03-guide-and-joints")
        app.buttons["debugPanelToggle"].tap()
        activate(app.buttons["prepareMeasurement"],until:app.buttons["startTimer"])
        app.buttons["startTimer"].tap()
        XCTAssertTrue(app.buttons["saveMeasurement"].waitForExistence(timeout: 30), "Five stands open the record automatically")
        XCTAssertTrue(app.staticTexts["completedAssessment"].label.hasPrefix("5회"))
        XCTAssertEqual(app.staticTexts["recognitionGuideStatus"].label,"측정 종료 · 추적 표시 숨김")
        XCTAssertFalse(app.buttons["startTimer"].isEnabled, "Native measurement window remains behind the record, without allowing a sixth stand")
        app.buttons["cancelRecording"].tap()
        XCTAssertEqual(app.staticTexts["repetitionCount"].label, "Rep5")
        XCTAssertFalse(app.buttons["startTimer"].isEnabled, "A sixth repetition cannot start")
        app.buttons["finishMeasurement"].tap(); app.buttons["saveMeasurement"].tap()
        XCTAssertTrue(app.buttons["remeasure"].waitForExistence(timeout: 10))
        XCTAssertEqual(app.buttons.matching(identifier: "remeasure").count, 1)
        capture("auto-04-recorded-replay")
        XCTAssertTrue(app.buttons["playReplay"].isEnabled, "New assessments replay their saved joints")
        app.buttons["playReplay"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","재생 중"),evaluatedWith:app.staticTexts["replayTransportStatus"])
        waitForExpectations(timeout:5)
        capture("auto-04a-replay-playing")
        expectation(for:NSPredicate(format:"label BEGINSWITH %@","2."),evaluatedWith:app.staticTexts["replayTransportStatus"])
        waitForExpectations(timeout:4)
        app.buttons["playReplay"].tap()
        XCTAssertTrue(app.staticTexts["replayTransportStatus"].label.contains("정지"))
        app.buttons["restartReplay"].tap()
        XCTAssertTrue(app.staticTexts["replayTransportStatus"].label.hasPrefix("0.0s"))
        capture("auto-04b-replay-paused")
        XCTAssertFalse(app.buttons["stopReplay"].exists)
        XCTAssertFalse(app.buttons["replayZoomIn"].exists)
        XCTAssertFalse(app.switches["replayEnabled"].exists)
        XCTAssertFalse(app.switches["replayJoints"].exists)
        app.buttons["replayViewMenu"].tap()
        app.buttons["replayViewSide"].tap()
        let viewport = app.descendants(matching:.any).matching(identifier:"recordedPoseViewport").firstMatch
        XCTAssertTrue((viewport.value as? String ?? "").contains("90°"))
        capture("auto-05-replay-controls")
        app.buttons["replayViewMenu"].tap()
        app.buttons["resetReplayView"].tap()
        XCTAssertTrue((viewport.value as? String ?? "").contains("1.00×"))
        app.scrollViews["resultScroll"].swipeUp()
        app.buttons["resultRep-3"].tap()
        app.scrollViews["resultScroll"].swipeDown()
        XCTAssertEqual(app.staticTexts["replayScope"].label,"3회 동작")
        app.buttons["replayWholeSession"].tap()
        XCTAssertEqual(app.staticTexts["replayScope"].label,"전체")
        XCTAssertTrue(app.buttons["dummySettingsToggle"].exists, "Patient remains alongside the results")
        app.buttons["remeasure"].tap()
        app.buttons["debugPanelToggle"].tap()
        app.buttons["debugRecognized"].tap(); app.buttons["prepareMeasurement"].tap()
        XCTAssertEqual(app.staticTexts["repetitionCount"].label, "Rep0")
    }
    @MainActor func testAutomaticSpaceOffAndRestore() throws {
        let app = launch(automatic: true)
        let gear = app.buttons["dummySettingsToggle"]
        XCTAssertTrue(gear.waitForExistence(timeout: 15))
        app.switches["showDummyPatient"].tap()
        XCTAssertTrue(gear.waitForNonExistence(timeout: 10))
        XCTAssertTrue(app.textFields["patientSearch"].exists)
        app.switches["showDummyPatient"].tap()
        XCTAssertTrue(gear.waitForExistence(timeout: 15))
        XCTAssertTrue(app.textFields["patientSearch"].exists, "No patient selection is required to restore the dummy")
        app.switches["dummyDataToggle"].tap()
        XCTAssertTrue(app.staticTexts["실제 기능 미연결"].waitForExistence(timeout: 5))
        XCTAssertTrue(gear.waitForNonExistence(timeout: 10))
        app.buttons["enableDummyFromMain"].tap()
        XCTAssertTrue(app.buttons["patient-김민수"].waitForExistence(timeout: 5))
        XCTAssertTrue(gear.waitForExistence(timeout: 15))
    }
    @MainActor func testManualMeasurementFlow() throws {
        let app = launch()
        capture("02-patients")
        app.buttons["patient-김민수"].tap()
        capture("04-patient-detail")
        app.buttons["beginMeasurement"].tap()
        capture("05-recognizing")
        app.buttons["debugRecognized"].tap()
        XCTAssertTrue(app.buttons["prepareMeasurement"].waitForExistence(timeout: 5))
        capture("06-recognized")
        app.buttons["prepareMeasurement"].tap()
        XCTAssertFalse(app.buttons["finishMeasurement"].isEnabled)
        capture("07-timer")
        app.buttons["startTimer"].tap()
        for _ in 0..<5 { app.buttons["debugAddRepetition"].tap() }
        XCTAssertTrue(app.buttons["stopTimer"].isEnabled)
        XCTAssertFalse(app.buttons["finishMeasurement"].isEnabled)
        let debugScroll = app.scrollViews["debugScroll"]
        debugScroll.swipeUp()
        app.buttons["debugFeedback-체간 기울기 증가"].tap()
        XCTAssertTrue(app.staticTexts["오른쪽 체간 기울기 증가"].waitForExistence(timeout: 5))
        capture("08-trunk-feedback")
        app.buttons["debugFeedback-안정화 지연"].tap()
        XCTAssertTrue(app.staticTexts["기립 후 안정화 시간 30초 이상 경과"].waitForExistence(timeout: 5))
        capture("09-stabilization-feedback")
        app.buttons["stopTimer"].tap()
        app.buttons["debugApplyTime"].tap()
        app.buttons["finishMeasurement"].tap()
        XCTAssertTrue(app.buttons["saveMeasurement"].waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons["choice-상지 지지-한손"].exists)
        XCTAssertTrue(app.buttons["choice-치료사 지지-최소"].exists)
        app.buttons["choice-상지 지지-없음"].tap()
        app.buttons["choice-치료사 지지-최대"].tap()
        capture("10-record")
        Thread.sleep(forTimeInterval: 2) // Allow an external simulator capture before dismissal.
        app.buttons["cancelRecording"].tap()
        XCTAssertTrue(app.buttons["finishMeasurement"].isEnabled)
        XCTAssertFalse(app.buttons["saveMeasurement"].exists)
        app.buttons["finishMeasurement"].tap()
        XCTAssertTrue(app.buttons["saveMeasurement"].waitForExistence(timeout: 10))
        app.buttons["choice-상지 지지-없음"].tap()
        app.buttons["choice-치료사 지지-최대"].tap()
        app.buttons["saveMeasurement"].tap()
        XCTAssertTrue(app.buttons["remeasure"].waitForExistence(timeout: 10))
        XCTAssertTrue(app.staticTexts["없음 상지 지지"].exists)
        XCTAssertTrue(app.staticTexts["치료사 최대 지지"].exists)
        capture("11-result")
        XCTAssertFalse(app.buttons["playReplay"].isEnabled, "Manual legacy records cannot invent a 3D timeline")
        app.buttons["resultRep-3"].tap()
        app.buttons["remeasure"].tap()
        debugScroll.swipeDown()
        XCTAssertTrue(app.buttons["debugRecognized"].isEnabled)
        XCTAssertFalse(app.buttons["prepareMeasurement"].exists)
        app.buttons["measurementBack"].tap()
        XCTAssertTrue(app.buttons["beginMeasurement"].waitForExistence(timeout: 5))
        app.buttons["panelBack"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 5))
    }
    @MainActor func testSpatialDummyControlsAndClearZone() throws {
        let app = launch(automatic: true)
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForExistence(timeout: 15))
        prepare(app); app.buttons["startTimer"].tap()
        let count = app.staticTexts["repetitionCount"]
        expectation(for: NSPredicate(format: "label != %@", "Rep0"), evaluatedWith: count)
        waitForExpectations(timeout: 10)
        app.buttons["dummySettingsToggle"].tap()
        XCTAssertTrue(app.buttons["dummyStand"].waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["dummyMoveLeft"].exists)
        app.buttons["dummyStand"].tap()
        XCTAssertFalse(app.buttons["stopTimer"].isEnabled, "Pose changes pause the test")
        let preservedCount = count.label
        let scroll = app.scrollViews["dummySettingsScroll"]
        app.switches["dummyPreview"].tap()
        XCTAssertFalse(app.buttons["startTimer"].isEnabled)
        app.switches["dummyPreview"].tap()
        XCTAssertTrue(app.buttons["startTimer"].isEnabled)
        app.buttons["dummySit"].tap()
        scroll.swipeUp()
        app.switches["dummyTrackingInterrupted"].tap()
        XCTAssertFalse(app.buttons["startTimer"].isEnabled)
        app.switches["dummyTrackingInterrupted"].tap()
        XCTAssertTrue(app.buttons["startTimer"].isEnabled)
        XCTAssertEqual(count.label, preservedCount)
        // General screens are native windows again. Their overlap must be tested by
        // moving the actual system window, rather than relocating an attachment.
        scroll.swipeUp()
        let leftSupport = app.buttons["choice-팔 지지-왼팔"]
        XCTAssertTrue(leftSupport.waitForExistence(timeout: 5))
        leftSupport.tap()
        XCTAssertTrue(leftSupport.isSelected)
        expectation(for: NSPredicate(format: "label == %@", "왼팔 지지 · 벤치 접촉 1/1 · 발 바닥 고정"), evaluatedWith: app.staticTexts["dummyPostureStatus"])
        waitForExpectations(timeout: 5)
        XCTAssertFalse(app.buttons["stopTimer"].isEnabled, "Posture changes pause the test")
        XCTAssertEqual(count.label, preservedCount)
        scroll.swipeUp()
        XCTAssertTrue(app.sliders["dummyPelvisTilt"].exists)
        app.sliders["dummyPelvisTilt"].coordinate(withNormalizedOffset: CGVector(dx: 0.75, dy: 0.5)).tap()
        expectation(for: NSPredicate(format: "label != %@", "+0°"), evaluatedWith: app.staticTexts["dummyPelvisTiltValue"])
        waitForExpectations(timeout: 5)
        XCTAssertEqual(count.label, preservedCount, "Pelvis asymmetry cannot add a repetition")
        app.buttons["closeDummySettings"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].exists)
        XCTAssertFalse(app.buttons["dummyStand"].exists)
    }
    @MainActor func testBenchSupportSittingAndStanding() throws {
        let app = launch(automatic:true,measurement:true)
        app.buttons["debugPanelToggle"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForExistence(timeout:15))
        app.buttons["dummySettingsToggle"].tap()
        XCTAssertTrue(app.buttons["dummySit"].waitForExistence(timeout:5))
        app.buttons["dummySit"].tap()
        let scroll = app.scrollViews["dummySettingsScroll"]
        scroll.swipeUp(); scroll.swipeUp()
        func expectContact(_ text: String) {
            expectation(for:NSPredicate(format:"label == %@",text),evaluatedWith:app.staticTexts["dummyPostureStatus"])
            waitForExpectations(timeout:5)
        }
        for (label,count) in [("왼팔",1),("오른팔",1),("양팔",2)] {
            let choice = app.buttons["choice-팔 지지-"+label]
            XCTAssertTrue(choice.waitForExistence(timeout:5))
            choice.tap()
            XCTAssertTrue(choice.isSelected)
            expectContact("\(label) 지지 · 벤치 접촉 \(count)/\(count) · 발 바닥 고정")
            capture("bench-seated-"+label)
        }
        scroll.swipeDown(); scroll.swipeDown()
        app.buttons["dummyStand"].tap()
        expectContact("양팔 지지 · 벤치 접촉 0/2 · 발 바닥 고정")
        capture("bench-standing-released")
        app.buttons["dummySit"].tap()
        expectContact("양팔 지지 · 벤치 접촉 2/2 · 발 바닥 고정")
        capture("bench-reseated-contact")
        app.switches["dummyPreview"].tap()
        expectContact("양팔 지지 · 벤치 접촉 0/2 · 발 바닥 고정")
        capture("bench-preview-released")
        expectContact("양팔 지지 · 벤치 접촉 2/2 · 발 바닥 고정")
        capture("bench-preview-recontact")
        app.switches["dummyPreview"].tap()
        app.buttons["dummySit"].tap()
        app.buttons["closeDummySettings"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].exists)
    }
    @MainActor func testClosedMainWindowCanRecoverDuringMeasurement() throws {
        let app = launch()
        prepare(app)
        app.buttons["startTimer"].tap()
        app.buttons["debugAddRepetition"].tap()
        app.buttons["debugCloseMain"].tap()
        XCTAssertTrue(app.buttons["startTimer"].waitForNonExistence(timeout: 10))
        app.buttons["debugRestoreMain"].tap()
        XCTAssertTrue(app.buttons["startTimer"].waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons["startTimer"].isEnabled)
        XCTAssertFalse(app.buttons["stopTimer"].isEnabled)
        XCTAssertEqual(app.staticTexts["repetitionCount"].label, "Rep1")
        app.buttons["debugReturnToPatients"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 5))
        app.buttons["debugCloseMain"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForNonExistence(timeout: 10))
        app.buttons["debugRestoreMain"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 10))
    }
    @MainActor func testDummyOffCanRecoverFromMainWindow() throws {
        let app = launch()
        app.switches["dummyDataToggle"].tap()
        XCTAssertTrue(app.staticTexts["실제 기능 미연결"].waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["debugRecognized"].isEnabled)
        app.buttons["enableDummyFromMain"].tap()
        XCTAssertTrue(app.buttons["patient-김민수"].waitForExistence(timeout: 5))
    }
    @MainActor func testDummySettingsAreDiscoverableAndDismissible() throws {
        let app = launch()
        XCTAssertTrue(app.switches["showDummyPatient"].exists, "3D toggle is at the top of Debug")
        app.switches["showDummyPatient"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForExistence(timeout: 15))
        XCTAssertTrue(app.textFields["patientSearch"].exists)
        app.buttons["dummySettingsToggle"].tap()
        XCTAssertTrue(app.buttons["dummySit"].waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["dummyMoveLeft"].exists)
        app.buttons["closeDummySettings"].tap()
        XCTAssertTrue(app.buttons["dummySit"].waitForNonExistence(timeout: 5))
        XCTAssertTrue(app.buttons["dummySettingsToggle"].exists)
        app.switches["showDummyPatient"].tap()
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForNonExistence(timeout: 10))
        XCTAssertTrue(app.textFields["patientSearch"].isHittable)
    }
    @MainActor func testAddPatientAndSearch() throws {
        let app = launch()
        app.buttons["addPatient"].tap()
        XCTAssertTrue(app.textFields["newPatientName"].waitForExistence(timeout: 5))
        capture("03-add-patient")
        app.buttons["panelBack"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 5))
        app.buttons["addPatient"].tap()
        app.textFields["newPatientName"].tap(); app.textFields["newPatientName"].typeText("Test Patient")
        app.scrollViews["addPatientScroll"].swipeUp()
        app.textFields["newTherapistName"].tap(); app.textFields["newTherapistName"].typeText("Test Therapist")
        app.buttons["saveNewPatient"].tap()
        XCTAssertTrue(app.buttons["beginMeasurement"].waitForExistence(timeout: 5))
        app.buttons["panelBack"].tap()
        app.textFields["patientSearch"].tap(); app.textFields["patientSearch"].typeText("Test Patient")
        XCTAssertTrue(app.buttons["patient-Test Patient"].waitForExistence(timeout: 5))
        app.buttons["clearPatientSearch"].tap()
        XCTAssertTrue(app.buttons["patient-김민수"].exists)
    }
    @MainActor func testPinchMovesGroundedPatientAndAttachedControls() throws {
        let app = launch(automatic: true)
        let gear = app.buttons["dummySettingsToggle"]
        XCTAssertTrue(gear.waitForExistence(timeout: 15))
        gear.tap()
        XCTAssertTrue(app.staticTexts["dummyPlacementStatus"].waitForExistence(timeout: 5))
        let patient = app.descendants(matching: .any).matching(NSPredicate(format: "label == %@", "3D 더미 환자 몸체")).firstMatch
        XCTAssertTrue(patient.waitForExistence(timeout: 5))
        let oldGear = gear.frame
        let oldSettings = app.buttons["closeDummySettings"].frame
        // visionOS 27 returns a placeholder frame and nil activation transform for
        // bare RealityKit models. Avoid inventing a screen ray from this invalid frame.
        guard patient.frame.width > 50, patient.frame.height > 50 else {
            throw XCTSkip("Device Hub/XCTest exposes no usable activation transform for the RealityKit patient; verify pinch drag in Device Hub. Ground/radius constraints are covered by ClinicalFlowChecks.")
        }
        let body = patient.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5))
        body.press(forDuration: 0.15, thenDragTo: body.withOffset(CGVector(dx: 100, dy: -60)))
        let status = app.staticTexts["dummyPlacementStatus"]
        expectation(for: NSPredicate(format: "label BEGINSWITH %@", "바닥 고정"), evaluatedWith: status)
        waitForExpectations(timeout: 5)
        XCTAssertNotEqual(gear.frame, oldGear, "The gear follows the pinched patient")
        XCTAssertNotEqual(app.buttons["closeDummySettings"].frame, oldSettings, "Expanded settings follow too")
        XCTAssertTrue(status.label.contains("1.2~3.5m"))
        app.buttons["closeDummySettings"].tap()
        XCTAssertTrue(gear.exists)
    }
    @MainActor func testNativeWindowRecoveryAndCoordinateTracking() throws {
        let app = launch(automatic: true)
        XCTAssertTrue(app.buttons["dummySettingsToggle"].waitForExistence(timeout: 15))
        app.buttons["dummySettingsToggle"].tap()
        XCTAssertTrue(app.buttons["dummySit"].waitForExistence(timeout: 5))
        let scroll = app.scrollViews["dummySettingsScroll"]
        scroll.swipeUp(); scroll.swipeUp(); scroll.swipeUp()
        let status = app.staticTexts["patientClearZoneStatus"]
        expectation(for: NSPredicate(format: "label IN %@", ["환자 영역 비움", "겹친 창 반투명"]), evaluatedWith: status)
        waitForExpectations(timeout: 10)
        print("Native window coordinate tracking: \(status.label)")
        expectation(for: NSPredicate(format: "label == %@", "측정 창 불투명도 100%"), evaluatedWith: app.staticTexts["measurementPanelOpacity"])
        waitForExpectations(timeout: 5)
        app.buttons["debugCloseMain"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForNonExistence(timeout: 10))
        XCTAssertTrue(app.buttons["dummySettingsToggle"].exists, "The patient persists without its clinical window")
        app.buttons["spatialRestoreMain"].tap()
        XCTAssertTrue(app.textFields["patientSearch"].waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons["dummySettingsToggle"].exists)
    }
    @MainActor private func capture(_ name: String) {
        // XCUIScreen screenshot attachments are not supported reliably on visionOS.
        // Keep a marker for external simctl captures instead of blank attachments.
        print("Visual checkpoint: \(name)")
    }
}
