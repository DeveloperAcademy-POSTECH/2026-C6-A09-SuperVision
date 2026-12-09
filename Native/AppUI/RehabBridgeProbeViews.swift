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
    @State private var measurementRoute = ReachMeasurementWindowRoute.shared

    var body: some View {
        if let message = measurementRoute.gamePreparationMessage {
            GamePreparationPanel(
                message: message,
                detail: DynoLanguage.localized("한 손을 시야 앞에 보여 주세요. 손바닥과 손가락 관절을 확인한 뒤 시작합니다.")
            )
            .glassBackgroundEffect()
            .accessibilityIdentifier("reach.game-preparation")
        } else if measurementRoute.resumesMeasurement {
            ReachUnityRootView(onReturnToTitle: { measurementRoute.resumesMeasurement = false })
        } else {
#if DYNO_DEVELOPMENT_LAUNCHER
            DevelopmentTitleView()
#else
            ProductionTitleView()
#endif
        }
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
                AppAudio.shared.playButton()
                Task { await restartExercise() }
            }
            .disabled(isOpening)
            .buttonStyle(.borderedProminent)
        }
        .padding(30)
        .frame(width: 520)
        .glassBackgroundEffect()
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
