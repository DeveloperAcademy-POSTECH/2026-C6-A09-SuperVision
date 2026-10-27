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
    @State private var mode = 2
    @State private var message = "코스를 선택한 뒤 시작하세요"
    @State private var isOpening = false

    var body: some View {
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
