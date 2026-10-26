//
//  DebugPanel.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

#if DEBUG
import SwiftUI

struct DebugPanel: View {
    @Bindable var store: ClinicalStore
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    @State private var seconds: Double = 18.4
    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack {
                Label(L("디버그 패널"), systemImage: "slider.horizontal.3").font(.headline)
                Spacer()
                Text("DEV").font(.caption2.bold()).padding(6).background(.orange.opacity(0.2), in: Capsule()).foregroundStyle(.orange)
            }.padding(20)
            ScrollView {
                VStack(alignment: .leading, spacing: 22) {
                    Toggle(L("3D 더미 ON"), isOn: Binding(get: { store.showDummyPatient && store.dummyEnabled }, set: { enabled in
                        if enabled && !store.dummyEnabled { store.setDummyEnabled(true) }
                        if enabled { store.setSimulationMode(true) }
                        store.setPatientVisible(enabled)
                    })).accessibilityIdentifier("showDummyPatient")
                    Text(L("환자 목록부터 표시됩니다. 더미를 핀치해 옮기고 옆의 톱니바퀴로 설정하세요."))
                        .font(AppStyle.caption).foregroundStyle(.secondary)
                    VStack(alignment: .leading, spacing: 8) {
                        Text(L("앱 언어 / App Language")).font(AppStyle.label)
                        Picker(L("앱 언어 / App Language"), selection: Binding(
                            get: { AppLanguageSettings.shared.language },
                            set: { AppLanguageSettings.shared.select($0) }
                        )) {
                            Text("한국어").tag(AppLanguage.korean)
                            Text("English").tag(AppLanguage.english)
                        }.pickerStyle(.segmented).accessibilityIdentifier("appLanguagePicker")
                        Text(L("언어 변경은 측정과 저장 데이터를 유지합니다.")).font(AppStyle.caption)
                    }
                    VStack(alignment: .leading, spacing: 8) {
                        Button(L("메인 화면 다시 열기")) { if !store.mainWindowVisible { openWindow(id: "main", value: "main") } }
                            .accessibilityIdentifier("debugRestoreMain")
                        Button(L("환자 명단으로 돌아가기")) { store.openPatients(); if !store.mainWindowVisible { openWindow(id: "main", value: "main") } }
                            .accessibilityIdentifier("debugReturnToPatients")
                        if store.mainWindowVisible {
                            Button(L("메인 창 닫기")) { dismissWindow(id: "main") }
                                .accessibilityIdentifier("debugCloseMain")
                        }
                        Text(L("가상 환자·합성 측정 데이터를 사용합니다.")).font(.caption2).foregroundStyle(.secondary)
                    }
                    VStack(alignment: .leading, spacing: 8) {
                        Button(L("현재 시야 중앙으로 프레임 재정렬"), systemImage: "scope") {
                            store.debugRecenterPatientFrame()
                        }.disabled(!store.canDebugRecenterFrame).accessibilityIdentifier("debugRecenterPatientFrame")
                        Button(L("환자 기준 프레임으로 복원")) { store.debugRestorePatientFrame() }
                            .disabled(store.guideDisplayAdjustment == nil).accessibilityIdentifier("debugRestorePatientFrame")
                        Text(T(store.debugGuideStatus)).font(.caption).accessibilityIdentifier("debugGuidePlacementStatus")
                        Text(L("현재 보는 정면에 표시 프레임을 맞춥니다. 관절과 측정 기록은 유지됩니다."))
                            .font(.caption2).foregroundStyle(.secondary)
                    }
                    Toggle(L("더미 데이터 사용"), isOn: Binding(get: { store.dummyEnabled }, set: { store.setDummyEnabled($0) }))
                        .tint(.orange).accessibilityIdentifier("dummyDataToggle")
                    Text(store.dummyEnabled ? (store.automaticSimulation ? L("3D 환자의 동작으로 합성 신호를 만듭니다.") : L("카메라 대신 아래 조작으로 신호를 보냅니다.")) : (store.availabilityMessage.map(T) ?? L("실제 데이터·분석 기능 연결됨")))
                        .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                    if store.automaticSimulation {
                        Text(store.patientSpaceOpen ? L("3D 공간 열림") : L("3D 공간 대기")).font(.caption).accessibilityIdentifier("patientSpaceStatus")
                        Text(T(store.simulation.trackingStatus)).font(.caption2).accessibilityIdentifier("patientTrackingStatus")
                        if !store.patientSpaceOpen {
                            Button(L("3D 공간 다시 열기")) { store.showDummyPatient = true; store.patientSpaceSuppressed = false }.accessibilityIdentifier("restorePatientSpace")
                        }
                    }
                    DisclosureGroup(L("3D 더미 환자")) {
                        VStack(alignment: .leading, spacing: 12) {
                            Toggle(L("자동 3D 시뮬레이션"), isOn: Binding(get: { store.automaticSimulation }, set: { store.setSimulationMode($0) })).accessibilityIdentifier("automaticSimulation")
                            Text(T(store.simulation.trackingStatus)).font(.caption)
                            ProgressView(value: store.simulation.dwell / 0.8) { Text(store.simulation.inRange ? L("인식 범위 안") : L("더미 상체를 화면 중앙에 맞추세요")) }.font(.caption)
                            Text(L("\(T(store.simulation.poseLabel)) · \(store.repetitions)회")).font(.caption)
                            Slider(value: Binding(get: { store.simulation.speed }, set: { store.simulation.speed = $0 }), in: 0.25...2) { Text(L("동작 속도")) }
                            Text(String(format: L("동작 속도 %.2f배"), store.simulation.speed)).font(.caption)
                            Button(L("앉은 자세로 초기화")) { store.debugReset() }
                            Button(L("더미 환자 선택으로 인식")) { store.simulation.recognize() }.disabled(!store.automaticSimulation || !store.canChangeRecognition).accessibilityIdentifier("recognizeDummyPatient")
                        }.padding(.top, 8)
                    }.disabled(!store.dummyEnabled).accessibilityIdentifier("simulationControls")
                    Divider()
                    LabeledContent(L("현재 상태"), value: T(store.phase.rawValue)).font(.callout)
                    debugSection(L("환자 인식"), hint: store.canChangeRecognition ? L("인식 결과를 직접 선택하세요") : L("환자 상세에서 측정 시작을 눌러주세요")) {
                        HStack(spacing: 5) {
                            Button(L("인식 중")) { store.debugSend(.recognizing) }.disabled(store.automaticSimulation)
                            Button(L("완료")) { if store.automaticSimulation { store.simulation.recognize() } else { store.debugSend(.recognized) } }.accessibilityIdentifier("debugRecognized")
                            Button(L("실패")) { store.debugSend(.recognitionFailed("수동 테스트")) }.disabled(store.automaticSimulation)
                        }.disabled(!store.canChangeRecognition)
                    }
                    debugSection(L("반복 횟수"), hint: store.canEditMeasurement ? L("3D 검사는 5회에서 자동 완료됩니다") : L("인식 완료 후 측정 화면을 열어주세요")) {
                        Stepper(value: Binding(get: { store.repetitions }, set: { store.debugSend(.repetitionCount($0)) }), in: 0...100) {
                            Text(L("\(store.repetitions)회")).monospacedDigit()
                        }.disabled(!store.canEditMeasurement || store.automaticSimulation).accessibilityIdentifier("debugRepetitions")
                        HStack {
                            TextField(L("횟수"), value: Binding(get: { store.repetitions }, set: { store.debugSend(.repetitionCount($0)) }), format: .number)
                                .textFieldStyle(.roundedBorder).frame(width: 70)
                            Button("+1") { store.debugSend(.repetitionCount(store.repetitions + 1)) }
                                .disabled(store.repetitions >= 100).accessibilityIdentifier("debugAddRepetition")
                        }.disabled(!store.canEditMeasurement || store.automaticSimulation)
                    }
                    debugSection(L("경과 시간"), hint: L("초 단위 · 적용 후에도 타이머는 별도 종료")) {
                        HStack {
                            TextField(L("초"), value: $seconds, format: .number.precision(.fractionLength(0...1)))
                                .textFieldStyle(.roundedBorder).frame(width: 100).accessibilityIdentifier("debugSeconds")
                            Text(L("초")).foregroundStyle(.secondary)
                            Spacer()
                            Button(L("적용")) { store.debugSend(.elapsedTime(seconds)) }
                                .disabled(!seconds.isFinite || !(0...86_400).contains(seconds)).accessibilityIdentifier("debugApplyTime")
                        }.disabled(!store.canEditMeasurement || store.automaticSimulation)
                        Slider(value: $seconds, in: 0...180, step: 0.1).disabled(!store.canEditMeasurement || store.automaticSimulation)
                    }
                    debugSection(L("수행 중 피드백"), hint: L("같은 측정 화면 위에 표시됩니다")) {
                        ForEach(MeasurementFeedback.allCases) { feedback in
                            Button {
                                store.debugSend(.feedback(feedback))
                            } label: {
                                HStack { Text(T(feedback.rawValue)); Spacer(); if store.feedback == feedback { Image(systemName: "checkmark") } }
                            }.disabled(!store.canEditMeasurement || store.automaticSimulation).accessibilityIdentifier("debugFeedback-\(feedback.id)")
                        }
                    }
                    debugSection(L("결과·초기화"), hint: L("샘플 결과는 타이머 종료 후 생성할 수 있습니다")) {
                        Button(L("샘플 측정 결과 생성")) { store.debugGenerateResult() }
                            .disabled(!store.canGenerateResult).accessibilityIdentifier("debugGenerateResult")
                        if !store.resultMetrics.isEmpty { Text(L("\(store.resultMetrics.count)회차 결과 준비됨")).font(.caption).foregroundStyle(.green) }
                        Button(L("현재 측정 초기화"), role: .destructive) { store.debugReset() }
                            .accessibilityIdentifier("debugReset")
                    }
                    Divider()
                    Text(L("최근 이벤트")).font(.headline)
                    ForEach(store.events.prefix(12)) { event in
                        VStack(alignment: .leading, spacing: 4) {
                            Text(event.date.formatted(date: .omitted, time: .standard)).font(.caption2.monospaced()).foregroundStyle(.secondary)
                            Text(T(event.message)).font(.caption).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }.padding(.horizontal, 20).padding(.bottom, 24)
            }.accessibilityIdentifier("debugScroll")
        }
        .buttonStyle(.bordered).controlSize(.large).font(AppStyle.regular(18))
        .background(.white, in: RoundedRectangle(cornerRadius: 20)).foregroundStyle(.black).environment(\.colorScheme, .light)
    }
    private func debugSection<C: View>(_ title: String, hint: String, @ViewBuilder content: () -> C) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(T(title)).font(.subheadline.bold())
            content().disabled(!store.dummyEnabled)
            Text(T(hint)).font(.caption2).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        }
    }
}
#endif
