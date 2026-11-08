//
//  DevelopmentTitleView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/30/26.
//

import SwiftUI
import Combine
import QuartzCore
import UnityFramework
import UIKit
import ARKit

// A new immersive space can publish one usable frame while its providers are still
// restarting.  Starting a course on that frame made the result-to-game transition
// depend on an accidental narration delay.  Require a short continuous window of
// fresh head-tracking frames instead of a fixed delay.
private struct GameSpaceReadiness {
    private var readySince: CFTimeInterval?
    private(set) var waitingMessage = "게임 공간의 추적 신호를 기다리고 있어요."

    mutating func accepts(_ frame: UnitySensorFrame?, received: CFTimeInterval,
                          openedAt: CFTimeInterval, now: CFTimeInterval,
                          recoveryPending: Bool) -> Bool {
        if recoveryPending {
            waitingMessage = "이전 게임을 정리하고 있어요. 잠시 후 다시 시도해 주세요."
            readySince = nil
            return false
        }
        guard received > openedAt else {
            waitingMessage = "게임 공간에서 추적 신호가 아직 도착하지 않았어요."
            readySince = nil
            return false
        }
        guard now - received >= 0, now - received < 0.25 else {
            waitingMessage = "게임 공간의 추적 신호가 잠시 끊겼어요. 정면을 바라봐 주세요."
            readySince = nil
            return false
        }
        guard let frame else {
            waitingMessage = "게임 공간의 추적 정보를 읽지 못했어요."
            readySince = nil
            return false
        }
        guard frame.immersiveReady else {
            waitingMessage = "게임 공간이 아직 활성화되지 않았어요. 다른 몰입형 앱을 닫고 다시 시도해 주세요."
            readySince = nil
            return false
        }
        guard frame.headValid else {
            waitingMessage = "머리 위치를 안정적으로 추적하지 못했어요. 편안히 앉아 정면을 바라봐 주세요."
            readySince = nil
            return false
        }
        if readySince == nil { readySince = now }
        waitingMessage = "추적 신호를 안정화하고 있어요."
        return now - (readySince ?? now) >= 0.5
    }
}

// A single development entry point. It is deliberately excluded from every
// Release configuration; the measured result-to-game transition below remains
// available in all builds.
#if DYNO_DEVELOPMENT_LAUNCHER
@MainActor struct DevelopmentTitleView: View {
    @Environment(\.scenePhase) private var scenePhase
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.openImmersiveSpace) private var openSpace
    @AppStorage("DYNO.Development.gripMode") private var gripMode = 0
    @AppStorage("DYNO.Development.recoveryMessage") private var recoveryMessage = ""
    @ObservedObject private var authorization = StartupARAuthorization.shared
    @ObservedObject private var recovery = DevelopmentSessionRecovery.shared
    @State private var phase = 0
    @State private var gameSessionPresent = false
    @State private var pending = false
    @State private var opening = false
    @State private var showSplash: Bool
    @State private var launchError: String?
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()

    init() {
        _showSplash = State(initialValue: DynoSplashPresentation.claim())
    }

    private var hiddenForGame: Bool { gameSessionPresent && !recovery.suspended }

    var body: some View {
        Group {
            if hiddenForGame {
                Color.clear.frame(width: 540, height: 380)
            } else if recovery.suspended {
                retainedGamePanel
            } else if showSplash {
                DynoSplashView()
                    .transition(.opacity)
            } else {
                VStack(spacing: 20) {
                    Text("DYNO").font(.largeTitle.bold())
                    switch phase {
                    case 0:
                        Text("긴 코스 · 약 10.6m").foregroundStyle(.secondary)
                        Button("측정하러 가기") { AppAudio.shared.playButton(); ReachMeasurementWindowRoute.shared.resumesMeasurement = true }.buttonStyle(.borderedProminent).disabled(opening)
                        Picker("개발용 잡기 방식", selection: $gripMode) {
                            Text("터치로 잡기").tag(0)
                            Text("주먹으로 잡기").tag(1)
                        }.pickerStyle(.segmented).disabled(pending || opening)
                        Button(opening ? "게임 공간 준비 중…" : "바로 게임하러 가기") { AppAudio.shared.playButton(); Task { await startGame() } }.disabled(pending || opening)
                        if authorization.denied {
                            Text("손 추적과 주변 환경 접근을 허용해야 측정과 게임을 이용할 수 있어요. 설정에서 DYNO의 권한을 확인해 주세요.")
                                .font(.footnote).foregroundStyle(.orange)
                        }
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        if !recoveryMessage.isEmpty {
                            Text(recoveryMessage).font(.footnote).foregroundStyle(.secondary)
                        }
                        Text("측정 없이 내장 더미로 플레이합니다. 긴 코스 5개 중 하나를 무작위로 선택합니다.")
                            .font(.footnote).foregroundStyle(.orange)
                    default:
                        Text("코스 준비에 실패했어요").foregroundStyle(.red)
                        Text(UserDefaults.standard.string(forKey: "DYNO.Personalized.status") ?? "편안히 앉아 정면을 바라본 뒤 다시 시작해 주세요.").font(.footnote)
                        Button("타이틀로") { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                    }
                }
                .padding(30)
                .frame(width: 540, height: 380)
                .glassBackgroundEffect()
            }
        }
        .allowsHitTesting(!hiddenForGame && !authorization.requesting)
        .persistentSystemOverlays(hiddenForGame ? .hidden : .visible)
        .modifier(DevelopmentLaunchRecovery(isTitle: true))
        .task {
            guard showSplash else { return }
            // Let the splash appear before presenting system authorization sheets.
            try? await Task.sleep(for: .seconds(3))
            guard !Task.isCancelled else { return }
            await authorization.requestIfNeeded()
            guard !Task.isCancelled else { return }
            withAnimation(.easeOut(duration: 0.35)) { showSplash = false }
        }
        .onChange(of: scenePhase) { _, phase in
            // Initial activation must follow the splash task's ordering too.
            if phase == .active && !showSplash { Task { await authorization.requestIfNeeded() } }
        }
        .onReceive(clock) { _ in
            guard !opening else { return }
            let defaults = UserDefaults.standard
            let published = defaults.double(forKey: "DYNO.Development.updatedAt")
            let current = defaults.integer(forKey: "DYNO.Development.phase")
            gameSessionPresent = !defaults.bool(forKey: "DYNO.Development.nativeRecovery") && DevelopmentSessionPolicy.isGame(current)
            let spaceConnected = UIApplication.shared.connectedScenes.contains {
                $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" &&
                ($0.activationState == .foregroundActive || $0.activationState == .foregroundInactive)
            }
            phase = !defaults.bool(forKey: "DYNO.Development.nativeRecovery") && Date().timeIntervalSince1970 - published < 1 && (current == 0 || current == 4 || spaceConnected) ? current : 0
            pending = defaults.object(forKey: "DYNO.Development.command") != nil
        }
    }
    private var retainedGamePanel: some View {
        VStack(spacing: 20) {
            Text(recovery.suspendedPhase == 8 ? "게임 결과가 남아 있어요" : "게임이 일시정지되었어요").font(.title.bold())
            Text("진행한 코스와 남은 시간을 보관하고 있어요.").foregroundStyle(.secondary)
            if recovery.suspendedPhase != 8 {
                Text(String(format: "남은 시간 %d:%02d", recovery.retainedSeconds / 60, recovery.retainedSeconds % 60))
                    .monospacedDigit()
            }
            if recovery.resuming {
                ProgressView("게임 공간과 추적을 준비하고 있어요…")
            }
            Button(recovery.suspendedPhase == 8 ? "결과로 돌아가기" : "이어서 플레이") {
                AppAudio.shared.playButton()
                Task { await recovery.resumeRetained { await openSpace(id: "CompositorSpace") } }
            }.buttonStyle(.borderedProminent).disabled(recovery.resuming)
            Button("타이틀로 돌아가기") {
                AppAudio.shared.playButton()
                Task { await recovery.recoverToTitle() }
            }.disabled(recovery.resuming)
            if let error = recovery.resumeError { Text(error).font(.footnote).foregroundStyle(.secondary) }
        }.padding(30).frame(width: 540, height: 380).glassBackgroundEffect()
    }
    @MainActor private func startGame() async {
        guard !opening && !pending else { return }
        opening = true; launchError = nil
        defer { opening = false }
        launchError = await openClimbingGame(result: nil, openSpace: openSpace, dismissSpace: dismissSpace)
    }
    @MainActor private func returnToTitle() async {
        guard !opening else { return }
        let recovery = DevelopmentSessionRecovery.shared
        guard recovery.beginTransition() else { return }
        defer { recovery.endTransition() }
        opening = true
        await prepareDevelopmentReturnToTitle()
        await dismissSpace()
        ReachMeasurementImmersion.setMeasuring(false)
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.command")
        phase = 0; pending = false; opening = false
        recovery.gameEnded()
    }

}
#endif

// Both title and measurement results enter the same mixed Unity game space.
@MainActor func openClimbingGame(result: ReachWorkspaceResult?, openSpace: OpenImmersiveSpaceAction,
                                 dismissSpace: DismissImmersiveSpaceAction, didDismiss: (() -> Void)? = nil,
                                 progress: (String) -> Void = { _ in }) async -> String? {
    let defaults = UserDefaults.standard
    let recovery = DevelopmentSessionRecovery.shared
    guard recovery.beginTransition() else { return "게임 공간 전환이 진행 중이에요. 잠시 후 다시 시도해 주세요." }
    defer { recovery.endTransition() }
    var lastProgress = ""
    func reportProgress(_ message: String) {
        guard lastProgress != message else { return }
        lastProgress = message
        progress(message)
    }
    let right = result?.affectedSide != .left
    if let result {
        guard result.workflowStatus == "completed", !result.isSynthetic,
              result.measurementProtocol == .affectedThreePlaneV1, let frame = result.frame,
              let arm = result.arm(right ? .right : .left), arm.workflowStatus == "completed",
              arm.workspace?.frameID == frame.id else { return "완료된 마비측 측정 결과를 확인할 수 없어요." }
        do {
            try MeasuredClimbInput.select(hand: right ? "right" : "left", frameID: frame.id, boundary: arm.boundaryModel)
        } catch { return "측정 결과를 게임으로 전달하지 못했어요." }
    }

    // A completed measurement is not an active climbing game.  In particular, do
    // not send command 2 here: it stops the hand provider while the next immersive
    // space is opening.  The normal Title route still performs its game teardown.
    if result == nil {
        reportProgress("이전 게임을 정리하고 있어요.")
        await prepareDevelopmentReturnToTitle()
    }
    reportProgress(result == nil ? "게임 공간을 열고 있어요." : "측정 공간을 정리하고 있어요.")
    await dismissSpace()
    didDismiss?()
    ReachMeasurementImmersion.setMeasuring(false)
    switch await openSpace(id: "CompositorSpace") {
    case .opened: break
    case .userCancelled: return "게임 공간 열기를 취소했어요. 다시 시작할 수 있어요."
    default: return "게임 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시도해 주세요."
    }
    let openedAt = CACurrentMediaTime()
    // This control starts Unity's hand provider.  It must happen before waiting
    // for tracking; waiting for provider output first would be circular.
    ReachUnityTransport.configure(right: right, running: true)
    reportProgress("손과 머리 추적을 준비하고 있어요.")
    print("[MeasuredGameTransition] Game space opened; waiting for stable tracking")
    var sentAt: Date?
    var readiness = GameSpaceReadiness()
    var preparationFailure: String?
    while !Task.isCancelled && CACurrentMediaTime() < openedAt + (sentAt == nil ? 20 : 45) {
        if let sentAt {
            if defaults.double(forKey: "DYNO.Development.updatedAt") >= sentAt.timeIntervalSince1970 {
                let phase = defaults.integer(forKey: "DYNO.Development.phase")
                if [2, 3, 5, 9].contains(phase) { return nil }
                if phase == 4 {
                    let status = defaults.string(forKey: "DYNO.Personalized.status")?
                        .trimmingCharacters(in: .whitespacesAndNewlines)
                    if let status, !status.isEmpty {
                        preparationFailure = "클라이밍 환경 준비가 중단됐어요.\n\(status)"
                    } else {
                        preparationFailure = "클라이밍 환경 준비가 중단됐어요. 정면을 바라보고 주변을 천천히 둘러본 뒤 다시 시도해 주세요."
                    }
                    break
                }
                if let status = defaults.string(forKey: "DYNO.Personalized.status")?
                    .trimmingCharacters(in: .whitespacesAndNewlines), !status.isEmpty {
                    reportProgress(status)
                }
            }
        } else {
            let (data, received) = ReachUnityTransport.readSensors()
            let now = CACurrentMediaTime()
            let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data)
            if readiness.accepts(frame, received: received, openedAt: openedAt, now: now,
                                 recoveryPending: defaults.object(forKey: "DYNO.Development.recoveryCleanup") != nil) {
                recovery.gameRequested()
                defaults.set(result != nil, forKey: "DYNO.Development.measuredGame")
                sentAt = Date()
                defaults.set("", forKey: "DYNO.Personalized.status")
                defaults.set(result == nil ? 1 : (right ? 10 : 9), forKey: "DYNO.Development.command")
                reportProgress("클라이밍 환경과 홀드를 준비하고 있어요.")
                print("[MeasuredGameTransition] Stable tracking confirmed; start command sent")
                // The title follows Unity phases directly. Keep measured results open until Unity accepts them.
                if result == nil { return nil }
            } else {
                reportProgress(readiness.waitingMessage)
            }
        }
        try? await Task.sleep(for: .milliseconds(50))
    }
    if sentAt != nil {
        await prepareDevelopmentReturnToTitle()
    } else {
        cancelPendingDevelopmentGameStart()
    }
    defaults.removeObject(forKey: "DYNO.Development.measuredGame")
    await dismissSpace()
    recovery.gameEnded()
    print("[MeasuredGameTransition] Timed out before Unity accepted the game start")
    return preparationFailure ?? "게임 공간을 준비하는 데 시간이 걸리고 있어요.\n\(readiness.waitingMessage)"
}

// Authorization can be requested in the title window. Data-provider ownership stays
// with the existing measurement / Unity immersive sessions; this session never runs providers.
@MainActor private final class StartupARAuthorization: ObservableObject {
    static let shared = StartupARAuthorization()
    @Published private(set) var requesting = false
    @Published private(set) var denied = false
    private let session = ARKitSession()
    private var inFlight: Task<Void, Never>?

    func requestIfNeeded() async {
        if let inFlight { await inFlight.value; return }
        requesting = true
        let task = Task { @MainActor in
            let types: [ARKitSession.AuthorizationType] = [.handTracking, .worldSensing]
            let current = await session.queryAuthorization(for: types)
            let needed = types.filter { current[$0] == .notDetermined }
            if !needed.isEmpty { _ = await session.requestAuthorization(for: needed) }
            let final = await session.queryAuthorization(for: types)
            denied = types.contains { final[$0] == .denied }
            requesting = false
        }
        inFlight = task
        await task.value
        inFlight = nil
    }
}
