//
//  SuperVisionApp.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI
import CoreText

@main struct SuperVisionApp: App {
    @State private var store: ClinicalStore
    init() {
        for name in ["Pretendard-Regular", "Pretendard-Medium", "Pretendard-SemiBold"] {
            if let url = Bundle.main.url(forResource: name, withExtension: "otf", subdirectory: "Fonts") {
                CTFontManagerRegisterFontsForURL(url as CFURL, .process, nil)
            }
        }
        var directory = ProcessInfo.processInfo.environment["SV_UI_TESTS"] == "1"
            ? FileManager.default.temporaryDirectory.appendingPathComponent("UI-Tests-\(UUID())") : nil
        #if DEBUG
        var previewSession: UUID?
        if ProcessInfo.processInfo.arguments.contains("--demo-replay") {
            directory = FileManager.default.temporaryDirectory.appendingPathComponent("Replay-Preview-\(UUID())")
            previewSession = try? DemoFixtures.installReplayPreview(directory: directory!)
        }
        #endif
        if ProcessInfo.processInfo.environment["SV_UI_TESTS"] == "1",
           ProcessInfo.processInfo.environment["SV_PRESERVE_LANGUAGE"] != "1" {
            AppLanguageSettings.shared.select(.korean)
        }
        let environment = ProcessInfo.processInfo.environment
        let testDirectory = directory
        var liveSource: any AnalysisSource = LiveServiceFactory.makeSource()
        let liveRepository = LocalClinicalRepository(directory: testDirectory?.appendingPathComponent("live"))
        #if DEBUG
        let calibrationTest = environment["SV_UI_TESTS"] == "1" && environment["SV_CALIBRATION_TEST"] == "1"
        if calibrationTest {
            liveSource = CalibrationPreviewSource()
            if environment["SV_CALIBRATION_ENGLISH"] == "1" { AppLanguageSettings.shared.select(.english) }
            try? liveRepository.save(ClinicalSnapshot(patients: [DemoFixtures.patients()[0]], sessions: []))
        }
        #endif
        let initialStore = ClinicalStore(liveSource: liveSource, liveRepository: liveRepository, demoDirectory: testDirectory)
        #if DEBUG
        if let id = previewSession, let session = initialStore.sessions.first(where: { $0.id == id }),
           let patient = initialStore.patients.first(where: { $0.id == session.patientID }) {
            initialStore.selectPatient(patient); initialStore.openSession(session)
        }
        if calibrationTest {
            initialStore.setDummyEnabled(false); initialStore.debugVisible = false
            initialStore.selectPatient(initialStore.patients[0]); initialStore.beginMeasurement()
        }
        if ProcessInfo.processInfo.arguments.contains("--demo-patient"), initialStore.dummyEnabled,
           let patient = initialStore.filteredPatients.first {
            initialStore.selectPatient(patient); initialStore.beginMeasurement()
            if ProcessInfo.processInfo.arguments.contains("--demo-settings") { initialStore.simulation.settingsExpanded = true }
        }
        #endif
        _store = State(initialValue: initialStore)
    }
    var body: some Scene {
        WindowGroup("Super Vision", id: "main", for: String.self) { windowKey in
            SuperVisionRootView(store: store).appLanguage()
                .onAppear {
                    // The launch-created scene must have the same key as explicit recovery.
                    if windowKey.wrappedValue != "main" { windowKey.wrappedValue = "main" }
                }
        } defaultValue: { "main" }
        .windowStyle(.plain)
        .defaultSize(width: 840, height: 660)
        .windowResizability(.contentSize)
        .defaultWindowPlacement { _, context in
            if let debug = context.windows.first(where: { $0.id == "debug" }) { return WindowPlacement(.leading(debug)) }
            return WindowPlacement()
        }
        WindowGroup(L("측정 기록"), id: "record", for: String.self) { _ in SessionRecordView(store: store).appLanguage() } defaultValue: { "record" }
            .windowStyle(.plain).windowResizability(.contentSize)
            .defaultWindowPlacement { _, context in
                if let main = context.windows.first(where: { $0.id == "main" }) {
                    return WindowPlacement(.trailing(main), size: CGSize(width: 480, height: 800))
                }
                return WindowPlacement()
            }
        WindowGroup(L("측정 피드백"), id: "feedback", for: String.self) { _ in MeasurementFeedbackView(store: store).appLanguage() } defaultValue: { "feedback" }
            .windowStyle(.plain).windowResizability(.contentSize)
            .defaultWindowPlacement { _, context in
                if let main = context.windows.first(where: { $0.id == "main" }) { return WindowPlacement(.above(main)) }
                return WindowPlacement()
            }
        ImmersiveSpace(id: "patient-tracking") { ZStack { LivePatientTrackingView(store:store); LifeSizeReplayView(store:store) }.appLanguage() }
            .immersionStyle(selection:.constant(.mixed),in:.mixed)
        #if DEBUG
        ImmersiveSpace(id: "dummy-patient") { ZStack { PatientSpaceView(store:store); LifeSizeReplayView(store:store) }.appLanguage() }
            .immersionStyle(selection: .constant(.mixed), in: .mixed)
        WindowGroup(L("Super Vision · 디버그"), id: "debug", for: String.self) { _ in
            DebugPanel(store: store).appLanguage().frame(width: 340, height: 820)
                .patientWindowProtection(id: "debug", store: store)
                .onDisappear { store.debugVisible = false }

        } defaultValue: { "debug" }
        .windowStyle(.plain)
        .windowResizability(.contentSize)
        .defaultWindowPlacement { _, context in
            if let main = context.windows.first(where: { $0.id == "main" }) {
                return WindowPlacement(.trailing(main), size: CGSize(width: 340, height: 820))
            }
            return WindowPlacement(.utilityPanel)
        }
        #endif
    }
}
