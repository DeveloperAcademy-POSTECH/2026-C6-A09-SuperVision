// Copy to the GENERATED Xcode project's Unity-VisionOS APP target.
// Canonical source is Native/AppUI in Git, not the generated Xcode folder.
import SwiftUI
import Foundation
import Combine

private enum ProbeKeys {
    static let pendingMode = "RC.Probe.pendingMode"
    static let lastMode = "RC.Probe.lastMode"
    static let resultCount = "RC.Probe.resultCount"
    static let resultSource = "RC.Probe.resultSource"
    static let resultSequence = "RC.Probe.resultSequence"
    static let debugHold = "RC.Probe.debugHold"
}

struct RehabSettingsBridgePOCView: View {
    @Environment(\.openImmersiveSpace) private var openImmersiveSpace
    @AppStorage("RC.Measurement.active") private var measurementActive = false
    @State private var mode = 2
    @State private var message = "코스를 선택한 뒤 시작하세요"
    @State private var isOpening = false

    var body: some View {
        if measurementActive {
            PalmTrajectoryControlsView()
        } else {
            climbingBody
        }
    }

    private var climbingBody: some View {
        VStack(spacing: 18) {
            Text("Rehab Climbing - Collaboration Baseline")
                .font(.title2.bold())

            Picker("코스 (기존 기술 검증용)", selection: $mode) {
                Text("Fade").tag(1)
                Text("Scroll").tag(2)
                Text("Sphere").tag(3)
            }
            .pickerStyle(.segmented)

            Button("선택한 코스 시작") {
                UserDefaults.standard.removeObject(forKey: ProbeKeys.debugHold)
                UserDefaults.standard.set(mode, forKey: ProbeKeys.pendingMode)
                UserDefaults.standard.set(mode, forKey: ProbeKeys.lastMode)
                message = "Unity에 코스 \(mode) 전달"
                print("[ProbeUI] SwiftUI sent mode=\(mode)")
            }
            .buttonStyle(.borderedProminent)

            Button(isOpening ? "Opening..." : "Unity 공간 열기/복귀") {
                Task { await reopenImmersive() }
            }
            .disabled(isOpening)

#if DEBUG && targetEnvironment(simulator)
            Button("DEBUG · 다음 홀드 1개 성공") {
                UserDefaults.standard.set(true, forKey: ProbeKeys.debugHold)
                print("[ProbeUI] Debug hold requested (simulator only)")
            }
            .buttonStyle(.bordered)

            Text("수동 디버그: Unity의 홀드 완료 이벤트를 발생시킵니다. Swift 거리 계산 검증은 아닙니다.")
                .font(.footnote)
                .foregroundStyle(.secondary)
#endif

            Text(message).foregroundStyle(.secondary)
            Text("실제 가동범위 측정·난이도·결과 보고서는 후속 개발 범위입니다.")
                .font(.footnote)
                .foregroundStyle(.secondary)
        }
        .padding(28)
        .frame(width: 600)
        .onAppear { print("[ProbeUI] Settings Window appeared") }
    }

    @MainActor
    private func reopenImmersive() async {
        guard !isOpening else { return }
        isOpening = true
        let result = await openImmersiveSpace(id: "CompositorSpace")
        switch result {
        case .opened: message = "Unity 공간 열기 성공"
        case .userCancelled: message = "Unity 공간 열기 취소"
        case .error: message = "Unity 공간 열기 오류"
        @unknown default: message = "Unity 공간 열기 미확인 결과"
        }
        print("[ProbeUI] openImmersiveSpace result=\(result)")
        isOpening = false
    }
}

struct RehabResultsBridgePOCView: View {
    @Environment(\.dismissImmersiveSpace) private var dismissImmersiveSpace
    @Environment(\.openImmersiveSpace) private var openImmersiveSpace
    @Environment(\.dismissWindow) private var dismissWindow
    @State private var count = 0
    @State private var source = "unknown"
    @State private var status = "Unity 결과 수신 대기 중"
    @State private var isOpening = false
    @State private var handledSequence = 0

    var body: some View {
        VStack(spacing: 18) {
            Text("운동 결과 - SwiftUI")
                .font(.title.bold())
            Text("완료 횟수: \(count)")
                .font(.largeTitle)
            Text(source == "simulated" ? "SIMULATED DATA · 테스트 결과" : "실제 홀드 이벤트")
                .font(.headline)
                .foregroundStyle(source == "simulated" ? Color.orange : Color.secondary)
            Text(status).foregroundStyle(.secondary)

            Button(isOpening ? "Opening..." : "같은 코스 다시 시작") {
                Task { await restartExercise() }
            }
            .disabled(isOpening)
            .buttonStyle(.borderedProminent)
        }
        .padding(30)
        .frame(width: 520)
        .onAppear {
            print("[ProbeUI] Results Window appeared")
            readCompletion()
        }
        .onReceive(NotificationCenter.default.publisher(for: Notification.Name("RC.Probe.completed"))) { _ in
            readCompletion()
        }
    }

    @MainActor
    private func readCompletion() {
        let defaults = UserDefaults.standard
        let seq = defaults.integer(forKey: ProbeKeys.resultSequence)
        let reported = defaults.integer(forKey: ProbeKeys.resultCount)
        guard seq > 0, reported > 0, seq != handledSequence else { return }

        handledSequence = seq
        count = reported
        source = defaults.string(forKey: ProbeKeys.resultSource) ?? "unknown"
        status = "Unity → SwiftUI 결과 수신 성공"
        print("[ProbeUI] Results received count=\(reported), seq=\(seq), source=\(source)")

        Task {
            await dismissImmersiveSpace()
            print("[ProbeUI] Dismissed Unity Immersive Space")
        }
    }

    @MainActor
    private func restartExercise() async {
        guard !isOpening else { return }
        isOpening = true
        let mode = max(1, min(3, UserDefaults.standard.integer(forKey: ProbeKeys.lastMode)))
        let result = await openImmersiveSpace(id: "CompositorSpace")
        switch result {
        case .opened:
            // Reopen compositor BEFORE requesting Unity Scene reload.
            let defaults = UserDefaults.standard
            defaults.removeObject(forKey: ProbeKeys.resultCount)
            defaults.removeObject(forKey: ProbeKeys.resultSource)
            defaults.removeObject(forKey: ProbeKeys.debugHold)
            defaults.set(mode, forKey: ProbeKeys.pendingMode)
            status = "재시작 요청 전송 (코스 \(mode))"
            count = 0
            print("[ProbeUI] Restart requested mode=\(mode)")
            // Close ALL existing rehab-results windows before the next result.
            dismissWindow(id: "rehab-results")
        case .userCancelled:
            status = "다시 시작 취소됨"
        case .error:
            status = "몰입형 공간 열기 오류"
        @unknown default:
            status = "알 수 없는 결과"
        }
        isOpening = false
    }
}


private struct PalmTrajectoryControlsView: View {
    @State private var state = 0
    @State private var count = 0
    @State private var tracked = false
    @State private var right = true
    @State private var simulated = false
    @State private var message = "Unity 준비 중"
    @State private var pending = false
    private let timer = Timer.publish(every: 0.2, on: .main, in: .common).autoconnect()
    var body: some View {
        VStack(spacing: 16) {
            Text("손바닥 점 · 궤적 확인").font(.title2.bold())
            Text(simulated ? "모의 입력" : "실기기 입력")
            Text("선택: \(right ? "오른손" : "왼손") · \(tracked ? "손 인식됨" : "손 위치 확인 중")")
            HStack {
                Button("왼손 선택") { send(1) }.disabled(state != 0 || pending)
                Button("오른손 선택") { send(2) }.disabled(state != 0 || pending)
            }
            Button("여기서 기록 시작") { send(3) }
                .disabled(state != 0 || !tracked || pending)
                .buttonStyle(.borderedProminent)
            HStack {
                Button("기록 종료") { send(4) }.disabled(state != 1 || pending)
                Button("JSON 저장") { send(6) }.disabled(state != 2 || pending)
            }
            Button("기록 지우고 다시 준비") { send(5) }.disabled(pending)
            Text("\(state == 1 ? "기록 중" : "대기 / 종료") · \(count)개 관찰점")
            Text(message).font(.footnote).foregroundStyle(.secondary)
            Text("파랑: 손목 · 노랑: 가운데손가락 시작 · 초록: 중간점\n주변 장애물 검사는 아직 없습니다. 공간을 정리하고 편한 범위에서 확인해주세요. 버튼은 반대 손으로 눌러주세요.")
                .font(.footnote)
        }
        .padding(24).frame(width: 600)
        .onReceive(timer) { _ in refresh() }
        .onAppear { refresh() }
    }
    private func send(_ command: Int) {
        UserDefaults.standard.set(command, forKey: "RC.Measurement.command")
        pending = true
    }
    private func refresh() {
        let d = UserDefaults.standard
        state = d.integer(forKey: "RC.Measurement.state")
        count = d.integer(forKey: "RC.Measurement.count")
        tracked = d.bool(forKey: "RC.Measurement.tracked")
        right = d.bool(forKey: "RC.Measurement.right")
        simulated = d.bool(forKey: "RC.Measurement.simulated")
        message = d.string(forKey: "RC.Measurement.message") ?? "Unity 준비 중"
        pending = d.object(forKey: "RC.Measurement.command") != nil
    }
}
