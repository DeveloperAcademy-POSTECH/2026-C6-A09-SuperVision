//
//  MeasurementViews.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI

/// Measurement controls stay in the main system window, independent of the patient.
struct MeasurementView: View {
    @Bindable var store: ClinicalStore
    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            HStack {
                Button { store.backToPatient() } label: { Image(systemName: "chevron.left").frame(width: 32, height: 32) }
                    .buttonBorderShape(.circle).frame(minWidth: 60, minHeight: 60)
                    .accessibilityLabel(L("환자 상세로 돌아가기"))
                    .accessibilityIdentifier(store.canEditMeasurement || store.phase == .recording ? "panelBack" : "measurementBack")
                Text(store.selectedPatient?.displayTitle ?? L("환자 측정")).font(AppStyle.semibold(22))
            }
            if store.hasPoseSource {
                Label(T(store.patientGuideStatus), systemImage:store.guideAttention == .aligned ? "person.crop.rectangle":"exclamationmark.triangle")
                    .font(AppStyle.caption)
                    .foregroundStyle(store.guideAttention == .aligned ? Color.secondary : (store.guideAttention == .caution ? Color.orange:Color.red))
                    .accessibilityIdentifier("recognitionGuideStatus")
                if store.patientOverlayVisible {
                    Text(T(store.poseStatus)).font(AppStyle.caption).accessibilityIdentifier("poseTrackingStatus")
                }
            }
            if [.ready, .running, .stopped, .recording].contains(store.phase) {
                if store.requiresPostureCalibration {
                    Text(T(store.calibrationStatus)).font(AppStyle.caption).accessibilityIdentifier("postureCalibrationStatus")
                    if store.phase == .ready && store.repetitions == 0 {
                        HStack {
                            Button(L("앉은 자세 등록")) { store.calibratePosture(standing: false) }.accessibilityIdentifier("calibrateSeated")
                            Button(L("선 자세 등록")) { store.calibratePosture(standing: true) }.accessibilityIdentifier("calibrateStanding")
                        }.disabled(!store.poseTrackingReady)
                        Text(L("각 자세에서 잠시 멈춘 뒤, 다시 앉아 검사를 시작하세요. 보정 동작은 횟수에 포함되지 않습니다.")).font(AppStyle.caption)
                    }
                }
                Toggle(L("5회에서 자동 종료"), isOn:$store.automaticallyFinishesAtFive)
                    .disabled(store.phase != .ready || store.repetitions > 0)
                    .accessibilityIdentifier("automaticMeasurementFinish")
                HStack(alignment: .firstTextBaseline, spacing: 20) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(L("반복 횟수 · 목표 5회")).font(AppStyle.caption).foregroundStyle(.secondary)
                        Text("Rep\(store.repetitions)").font(AppStyle.semibold(36)).monospacedDigit().accessibilityIdentifier("repetitionCount")
                    }
                    Spacer()
                    VStack(alignment: .trailing, spacing: 4) {
                        Text(L("경과 시간")).font(AppStyle.caption).foregroundStyle(.secondary)
                        Text(store.elapsed.timerText).font(AppStyle.semibold(32)).monospacedDigit().accessibilityIdentifier("measurementTimer")
                    }
                }
                HStack(spacing: 20) {
                    Button(store.phase == .stopped ? L("계속 측정") : L("측정 시작"), systemImage: "play.fill") { store.startTimer() }
                        .primaryAction().disabled(!store.canStartTimer).accessibilityIdentifier("startTimer")
                    Button(L("일시정지"), systemImage: "pause.fill") { store.stopTimer() }
                        .disabled(store.phase != .running).accessibilityIdentifier("stopTimer")
                }
                Button(L("측정 완료"), systemImage: "checkmark") { store.finishMeasurement() }
                    .disabled(!store.canFinish).accessibilityIdentifier("finishMeasurement")
                Button(L("수동 종료 · 결과 보기"), systemImage:"stop.fill") { store.endMeasurementManually() }
                    .disabled(!store.canEndManually).accessibilityIdentifier("manualFinishMeasurement")
                if store.feedback != .normal {
                    Label(T(store.feedback.message), systemImage: "exclamationmark.triangle.fill")
                        .font(AppStyle.caption).foregroundStyle(.orange).accessibilityIdentifier("measurementFeedback")
                }
            } else if store.phase == .detecting {
                Label(L("환자를 바라봐주세요"), systemImage: "person.crop.rectangle").font(AppStyle.semibold(22))
                ProgressView(L("환자 인식 중"))
            } else if store.phase == .detected {
                Label(L("환자 인식 완료"), systemImage: "checkmark.circle.fill").foregroundStyle(.green)
                Button(L("측정 준비"), systemImage: "arrow.right") { store.prepareMeasurement() }
                    .primaryAction().accessibilityIdentifier("prepareMeasurement")
            } else if store.phase == .failed {
                Label(L("환자 인식 실패"), systemImage: "exclamationmark.triangle")
                Button(L("다시 인식")) { store.beginMeasurement() }.accessibilityIdentifier("retryRecognition")
            } else {
                Text(L("실제 카메라·분석 기능 사용 불가")).font(AppStyle.semibold(20))
                Text(store.availabilityMessage.map(T) ?? L("실제 기능이 아직 연결되지 않았습니다.")).font(AppStyle.caption)
                Button(L("다시 인식")) { store.beginMeasurement() }.accessibilityIdentifier("retryRecognition")
            }
            if store.requiresPostureCalibration && store.phase != .running && store.phase != .recording {
                Button(L("대상 다시 선택 · 검사 초기화")) { store.beginMeasurement() }.accessibilityIdentifier("reselectLiveTarget")
            }
        }.frame(width: 400).whitePanel()
    }
}

struct MeasurementFeedbackView: View {
    var store: ClinicalStore
    var body: some View {
        Label(T(store.feedback.message), systemImage: "exclamationmark.triangle.fill")
            .font(AppStyle.semibold(20)).padding(20).foregroundStyle(.black).background(.white, in: RoundedRectangle(cornerRadius: 20))
            .accessibilityIdentifier("measurementFeedback")
            .patientWindowProtection(id: "feedback", store: store)
    }
}

struct SessionRecordView: View {
    var store: ClinicalStore
    var embedded = false
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    @State private var conditions = SessionConditions(arm: .one, therapist: .minimal)
    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            HStack {
                Text(L("측정 기록")).font(AppStyle.title)
                Spacer()
                Button {
                    store.cancelRecording()
                    if !embedded {
                        if !store.mainWindowVisible { openWindow(id: "main", value: "main") }
                        dismissWindow(id: "record")
                    }
                } label: { Image(systemName: "xmark").frame(width: 32, height: 32) }
                    .buttonBorderShape(.circle).frame(minWidth: 60, minHeight: 60)
                    .accessibilityLabel(L("기록 입력 닫기")).accessibilityIdentifier("cancelRecording")
            }
            HStack {
                Text(AppStyle.date(Date()))
                Spacer()
                Text(L("\(store.repetitions)회 · \(store.elapsed.secondsText)")).accessibilityIdentifier("completedAssessment")
            }.font(AppStyle.caption).foregroundStyle(.secondary)
            ScrollView {
                VStack(alignment: .leading, spacing: 24) {
                    OptionPicker(title: "상지 지지", selection: $conditions.arm)
                    OptionPicker(title: "치료사 지지", selection: $conditions.therapist)
                    OptionPicker(title: "보조기구", selection: $conditions.device)
                    FormField(title: L("코멘트")) {
                        TextEditor(text: $conditions.note).scrollContentBackground(.hidden)
                            .padding(12).frame(height: 100).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12))
                            .accessibilityLabel(L("측정 코멘트")).accessibilityIdentifier("sessionComment")
                    }
                }
            }
            Button(L("기록 저장"), systemImage: "checkmark") {
                if store.saveMeasurement(conditions: conditions), !embedded {
                    if !store.mainWindowVisible { openWindow(id: "main", value: "main") }
                    dismissWindow(id: "record")
                }
            }.primaryAction().accessibilityIdentifier("saveMeasurement")
        }.frame(width: 420, height: 740).whitePanel()
            .patientWindowProtection(id: "record", store: store)
            .onAppear {
                if store.phase != .recording, !embedded {
                    if !store.mainWindowVisible { openWindow(id: "main", value: "main") }
                    dismissWindow(id: "record")
                }
            }
            .onDisappear { store.cancelRecording() }
    }
}
