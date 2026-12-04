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
    private(set) var waitingMessage = DynoLanguage.localized("게임 공간의 추적 신호를 기다리고 있어요.")

    private func hasUsableHand(_ hand: UnityHandFrame) -> Bool {
        hand.tracked && hand.skeletonAvailable && hand.wristValid && hand.knuckleValid
    }

    mutating func accepts(_ frame: UnitySensorFrame?, received: CFTimeInterval,
                          openedAt: CFTimeInterval, now: CFTimeInterval,
                          recoveryPending: Bool) -> Bool {
        if recoveryPending {
            waitingMessage = DynoLanguage.localized("이전 게임을 정리하고 있어요. 잠시 후 다시 시도해 주세요.")
            readySince = nil
            return false
        }
        guard received > openedAt else {
            waitingMessage = DynoLanguage.localized("게임 공간에서 추적 신호가 아직 도착하지 않았어요.")
            readySince = nil
            return false
        }
        guard now - received >= 0, now - received < 0.25 else {
            waitingMessage = DynoLanguage.localized("게임 공간의 추적 신호가 잠시 끊겼어요. 정면을 바라봐 주세요.")
            readySince = nil
            return false
        }
        guard let frame else {
            waitingMessage = DynoLanguage.localized("게임 공간의 추적 정보를 읽지 못했어요.")
            readySince = nil
            return false
        }
        guard frame.immersiveReady else {
            waitingMessage = DynoLanguage.localized("게임 공간이 아직 활성화되지 않았어요. 다른 몰입형 앱을 닫고 다시 시도해 주세요.")
            readySince = nil
            return false
        }
        guard frame.headValid else {
            waitingMessage = DynoLanguage.localized("머리 위치를 안정적으로 추적하지 못했어요. 편안히 앉아 정면을 바라봐 주세요.")
            readySince = nil
            return false
        }
#if DYNO_DEVELOPMENT_LAUNCHER
        // The Debug-only launcher is also used for simulator and course-flow
        // checks, where XR Hands may be unavailable. Release keeps the hand
        // readiness gate below before it enters the game.
        waitingMessage = DynoLanguage.localized("개발용 손 확인을 건너뛰고 게임을 시작해요.")
        return true
#else
        // Starting the course after only a head frame leaves XR Hands in a
        // provider-restart race if both hands were out of view at the button tap.
        // One complete hand is enough to prove that the game-space provider is
        // live; the other hand can be acquired normally during play.
        guard frame.providerRunning else {
            waitingMessage = DynoLanguage.localized("게임 공간의 손 추적을 시작하고 있어요.")
            readySince = nil
            return false
        }
        guard hasUsableHand(frame.left) || hasUsableHand(frame.right) else {
            waitingMessage = DynoLanguage.localized("손을 바라봐 주세요.")
            readySince = nil
            return false
        }
        if readySince == nil { readySince = now }
        waitingMessage = DynoLanguage.localized("추적 신호를 안정화하고 있어요.")
        return now - (readySince ?? now) >= 0.5
#endif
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
    @AppStorage("DYNO.Development.hideGrass") private var hideGrass = true
    @AppStorage("DYNO.Development.hideTrees") private var hideTrees = true
    @AppStorage("DYNO.Development.disableAmplification") private var disableAmplification = false
    @AppStorage("DYNO.Development.recoveryMessage") private var recoveryMessage = ""
    @AppStorage("DYNO.Personalized.status") private var preparationStatus = ""
    @ObservedObject private var authorization = StartupARAuthorization.shared
    @ObservedObject private var recovery = DevelopmentSessionRecovery.shared
    @State private var phase = 0
    @State private var gameSessionPresent = false
    @State private var pending = false
    @State private var opening = false
    @State private var showSplash: Bool
    @State private var authorizationTimedOut = false
    @State private var launchError: String?
    @State private var launchProgress = ""
    // Do not briefly hide this window between native start acceptance and Unity's
    // first published preparation phase.
    @State private var preparationWindowActive = false
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()

    init() {
        _showSplash = State(initialValue: DynoSplashPresentation.claim())
    }

    private var preparingGame: Bool { preparationWindowActive && !recovery.suspended }
    private var hiddenForGame: Bool { gameSessionPresent && !preparingGame && !recovery.suspended }
    private var authorizationBlocksLaunch: Bool {
        authorization.requesting || authorization.denied || authorizationTimedOut
    }

    var body: some View {
        Group {
            if hiddenForGame {
                Color.clear.frame(width: 540, height: 380)
            } else if recovery.suspended {
                retainedGamePanel
            } else if showSplash {
                DynoSplashView()
                    .transition(.opacity)
            } else if opening || preparingGame {
                GamePreparationPanel(
                    message: opening ? (launchProgress.isEmpty ? DynoLanguage.localized("게임 공간을 열고 있어요") : launchProgress) :
                        (preparationStatus.isEmpty ? DynoLanguage.localized("클라이밍 환경을 준비하고 있어요.") : DynoLanguage.status(preparationStatus)),
                    detail: DynoLanguage.localized("한 손을 시야 앞에 보여 주세요. 손바닥과 손가락 관절을 확인한 뒤 시작합니다.")
                )
                // Match the development title's default glass, rather than the
                // preparation panel's former always-on darker card.
                .glassBackgroundEffect()
            } else {
                ScrollView {
                VStack(spacing: 20) {
                    Text("DYNO").font(.largeTitle.bold())
                    switch phase {
                    case 0:
                        Text(DynoLanguage.localized("개인화 부유섬 코스")).foregroundStyle(.secondary)
                        Button(DynoLanguage.localized("측정하러 가기")) { AppAudio.shared.playButton(); ReachMeasurementWindowRoute.shared.resumesMeasurement = true }
                            .buttonStyle(.borderedProminent)
                            .disabled(opening || authorizationBlocksLaunch)
                        HStack(spacing: 28) {
                            VStack(spacing: 12) {
                                Text(DynoLanguage.localized("잔디 끄기"))
                                Toggle(DynoLanguage.localized("잔디 끄기"), isOn: $hideGrass).labelsHidden()
                            }
                            VStack(spacing: 12) {
                                Text(DynoLanguage.localized("나무 끄기"))
                                Toggle(DynoLanguage.localized("나무 끄기"), isOn: $hideTrees).labelsHidden()
                            }
                            VStack(spacing: 12) {
                                Text(DynoLanguage.localized("증폭 끄기"))
                                Toggle(DynoLanguage.localized("증폭 끄기"), isOn: $disableAmplification).labelsHidden()
                            }
                        }.disabled(pending || opening)
                        Button(opening ? DynoLanguage.localized("게임 공간 준비 중…") : DynoLanguage.localized("바로 게임하러 가기")) {
                            AppAudio.shared.playButton()
                            Task { await startGame() }
                        }
                        .disabled(pending || opening || authorizationBlocksLaunch)
                        if authorization.requesting {
                            ProgressView(DynoLanguage.localized("손 추적과 주변 환경 권한을 확인하고 있어요…"))
                                .font(.footnote)
                        }
                        if authorizationTimedOut {
                            VStack(spacing: 8) {
                                Text(DynoLanguage.localized("권한 요청이 오래 걸리고 있어요. 권한을 다시 확인해 주세요."))
                                    .font(.footnote).foregroundStyle(.orange)
                                Button(DynoLanguage.localized("권한 요청 다시 시도")) {
                                    AppAudio.shared.playButton()
                                    requestAuthorization(retry: true)
                                }
                                .buttonStyle(.bordered)
                            }
                        }
                        if authorization.denied {
                            VStack(spacing: 8) {
                                Text(DynoLanguage.localized("손 추적과 주변 환경 접근을 허용해야 측정과 게임을 이용할 수 있어요. 설정에서 DYNO의 권한을 확인해 주세요."))
                                    .font(.footnote).foregroundStyle(.orange)
                                Button(DynoLanguage.localized("권한 다시 확인")) {
                                    AppAudio.shared.playButton()
                                    requestAuthorization(retry: true)
                                }
                                .buttonStyle(.bordered)
                            }
                        }
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        if !recoveryMessage.isEmpty {
                            Text(recoveryMessage).font(.footnote).foregroundStyle(.secondary)
                        }
                    default:
                        Text(DynoLanguage.localized("코스 준비에 실패했어요")).foregroundStyle(.red)
                        Text(UserDefaults.standard.string(forKey: "DYNO.Personalized.status") ?? DynoLanguage.localized("편안히 앉아 정면을 바라본 뒤 다시 시작해 주세요.")).font(.footnote)
                        Button(DynoLanguage.localized("타이틀로")) { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                    }
                }
                .padding(30)
                }
                .frame(width: 540, height: 380)
                .glassBackgroundEffect()
            }
        }
        .allowsHitTesting(!hiddenForGame)
        .persistentSystemOverlays(hiddenForGame ? .hidden : .visible)
        .modifier(DevelopmentLaunchRecovery(isTitle: true))
        .task {
            guard showSplash else { return }
            // Let the splash appear before presenting system authorization sheets.
            try? await Task.sleep(for: .seconds(3))
            guard !Task.isCancelled else { return }
            requestAuthorization()
        }
        .onChange(of: scenePhase) { _, phase in
            // Initial activation must follow the splash task's ordering too.
            if phase == .active && !showSplash { requestAuthorization() }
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
            // The first Unity phase may arrive one clock tick after the native
            // command returns, so phase zero cannot end the loading surface.
            if phase >= 2 { preparationWindowActive = false }
            pending = defaults.object(forKey: "DYNO.Development.command") != nil
        }
    }

    // The development title intentionally waits for authorization after the
    // three-second splash.  A stalled system request must not keep the app on
    // the splash forever, so reveal the title after a bounded wait and leave
    // its measurement/game actions disabled until the request is resolved.
    private func requestAuthorization(retry: Bool = false) {
        authorizationTimedOut = false
        Task { @MainActor in
            let timeout = Task { @MainActor in
                try? await Task.sleep(for: .seconds(12))
                guard !Task.isCancelled, authorization.requesting else { return }
                authorizationTimedOut = true
                if showSplash {
                    withAnimation(.easeOut(duration: 0.35)) { showSplash = false }
                }
                print("[StartupAuthorization] Request timed out; title remains available for retry")
            }

            if retry {
                await authorization.retry()
            } else {
                await authorization.requestIfNeeded()
            }
            timeout.cancel()

            guard !Task.isCancelled else { return }
            authorizationTimedOut = false
            if showSplash {
                withAnimation(.easeOut(duration: 0.35)) { showSplash = false }
            }
        }
    }
    private var retainedGamePanel: some View {
        VStack(spacing: 20) {
            Text(recovery.suspendedPhase == 8 ? DynoLanguage.localized("게임 결과가 남아 있어요") : DynoLanguage.localized("게임이 일시정지되었어요")).font(.title.bold())
            Text(DynoLanguage.localized("진행한 코스와 남은 시간을 보관하고 있어요.")).foregroundStyle(.secondary)
            if recovery.suspendedPhase != 8 {
                Text(String(format: DynoLanguage.localized("남은 시간 %d:%02d"), recovery.retainedSeconds / 60, recovery.retainedSeconds % 60))
                    .monospacedDigit()
                Text(DynoLanguage.localized("이어서 플레이하기 전에 손바닥과 손가락이 보이도록 한 손을 시야 앞에 두세요."))
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
            }
            if recovery.resuming {
                VStack(spacing: 8) {
                    ProgressView(DynoLanguage.localized("게임 공간과 손 추적을 준비하고 있어요…"))
                    Text(DynoLanguage.localized("손바닥과 손가락 관절이 보이도록 한 손을 시야 앞에 두세요."))
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                        .multilineTextAlignment(.center)
                }
            }
            Button(recovery.suspendedPhase == 8 ? DynoLanguage.localized("결과로 돌아가기") : DynoLanguage.localized("이어서 플레이")) {
                AppAudio.shared.playButton()
                Task { await recovery.resumeRetained { await openSpace(id: "CompositorSpace") } }
            }.buttonStyle(.borderedProminent).disabled(recovery.resuming)
            Button(DynoLanguage.localized("타이틀로 돌아가기")) {
                AppAudio.shared.playButton()
                Task { await recovery.recoverToTitle() }
            }.disabled(recovery.resuming)
            if let error = recovery.resumeError { Text(error).font(.footnote).foregroundStyle(.secondary) }
        }.padding(30).frame(width: 540, height: 380).glassBackgroundEffect()
    }
    @MainActor private func startGame(command: Int = 1) async {
        guard !opening && !pending else { return }
        opening = true; launchError = nil
        preparationWindowActive = true
        defer { opening = false }
        launchError = await openClimbingGame(result: nil, directCommand: command,
            openSpace: openSpace, dismissSpace: dismissSpace,
            progress: { launchProgress = $0 })
        if launchError != nil { preparationWindowActive = false }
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
@MainActor func openClimbingGame(result: ReachWorkspaceResult?, directCommand: Int = 1, usesBundledMeasurement: Bool = false, openSpace: OpenImmersiveSpaceAction,
                                 dismissSpace: DismissImmersiveSpaceAction, didDismiss: (() -> Void)? = nil,
                                 beforeOpeningSpace: (() async -> Bool)? = nil,
                                 progress: (String) -> Void = { _ in }) async -> String? {
#if DYNO_APP_STORE
    guard result != nil, !usesBundledMeasurement else { return DynoLanguage.localized("새 게임에서 측정하거나 저장된 측정 데이터를 선택해주세요.") }
#endif
    let defaults = UserDefaults.standard
    let recovery = DevelopmentSessionRecovery.shared
    guard recovery.beginTransition() else { return DynoLanguage.localized("게임 공간 전환이 진행 중이에요. 잠시 후 다시 시도해 주세요.") }
    let entryStarted = CACurrentMediaTime()
    let entryID = UUID().uuidString.prefix(8)
    func markEntry(_ stage: String) {
        let elapsed = Int((CACurrentMediaTime() - entryStarted) * 1000)
        print("[GameEntryTiming] native entry=\(entryID) stage=\(stage) elapsedMs=\(elapsed) utc=\(Date().ISO8601Format())")
    }
    markEntry("entry-request")
    defer {
        markEntry("recovery-release-start")
        recovery.endTransition()
        markEntry("native-transition-end")
    }
    var lastProgress = ""
    func reportProgress(_ message: String) {
        guard lastProgress != message else { return }
        lastProgress = message
        progress(message)
    }
#if DYNO_DEVELOPMENT_LAUNCHER
    let bundledMeasurement = usesBundledMeasurement
#else
    let bundledMeasurement = false
#endif
    let selection = result?.gameSelection()
    let right = selection?.arm.hand != .left
    if var result {
        guard result.workflowStatus == "completed", result.isSynthetic == bundledMeasurement,
              result.measurementProtocol?.isMeasuredGameProtocol == true, let frame = result.frame,
              let selection, selection.arm.workflowStatus == "completed",
              selection.arm.workspace?.frameID == frame.id else { return DynoLanguage.localized("완료된 측정 결과를 확인할 수 없어요.") }
        // The game payload selects one arm for the existing climbing controls.
        // The saved record still contains both arms and its original metadata.
        result.affectedSide = right ? .right : .left
        do {
            try MeasuredClimbInput.select(hand: selection.arm.hand.rawValue, frameID: frame.id,
                                          boundary: selection.amplification, workspace: try JSONEncoder().encode(result))
        } catch { return DynoLanguage.localized("측정 결과를 게임으로 전달하지 못했어요.") }
    }

    GameResultMovement.initial = selection?.arm.workspace?.points.map {
        GameResultPoint(x: Double($0.position.x), y: Double($0.position.y), z: Double($0.position.z))
    } ?? []

    // A completed measurement is not an active climbing game.  In particular, do
    // not send command 2 here: it stops the hand provider while the next immersive
    // space is opening.  The normal Title route still performs its game teardown.
    if result == nil || bundledMeasurement {
        reportProgress(DynoLanguage.localized("이전 게임을 정리하고 있어요."))
        await prepareDevelopmentReturnToTitle()
        markEntry("previous-game-cleared")
    }
    if let beforeOpeningSpace, !(await beforeOpeningSpace()) {
        markEntry("space-open-cancelled")
        return DynoLanguage.localized("게임 공간 열기를 취소했어요. 다시 시작할 수 있어요.")
    }
    reportProgress(result == nil ? DynoLanguage.localized("게임 공간을 열고 있어요.") : DynoLanguage.localized("측정 공간을 정리하고 있어요."))
    await dismissSpace()
    markEntry("previous-space-dismissed")
    didDismiss?()
    ReachMeasurementImmersion.setMeasuring(false)
    markEntry("space-open-start")
    switch await openSpace(id: "CompositorSpace") {
    case .opened: break
    case .userCancelled: return DynoLanguage.localized("게임 공간 열기를 취소했어요. 다시 시작할 수 있어요.")
    default: return DynoLanguage.localized("게임 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시도해 주세요.")
    }
    let openedAt = CACurrentMediaTime()
    markEntry("space-opened-tracking-wait")
    // This control starts Unity's hand provider.  It must happen before waiting
    // for tracking; waiting for provider output first would be circular.
    ReachUnityTransport.configure(right: right, running: true)
    reportProgress(DynoLanguage.localized("손과 머리 추적을 준비하고 있어요."))
    print("[MeasuredGameTransition] Game space opened; waiting for stable tracking")
    var sentAt: Date?
    var readiness = GameSpaceReadiness()
    var preparationFailure: String?
    var deadline = openedAt + 20
    while !Task.isCancelled && CACurrentMediaTime() < deadline {
        if let sentAt {
            if defaults.double(forKey: "DYNO.Development.updatedAt") >= sentAt.timeIntervalSince1970 {
                let phase = defaults.integer(forKey: "DYNO.Development.phase")
                if [2, 3, 5, 6, 9].contains(phase) {
                    if let result, !result.isSynthetic {
                        defaults.set(result.attemptID, forKey: "DYNO.Measurements.lastUsedAttemptID")
                    }
                    markEntry("unity-phase-accepted-\(phase)")
                    return nil
                }
                if phase == 4 {
                    let status = defaults.string(forKey: "DYNO.Personalized.status")?
                        .trimmingCharacters(in: .whitespacesAndNewlines)
                    if let status, !status.isEmpty {
                        preparationFailure = DynoLanguage.formatted("클라이밍 환경 준비가 중단됐어요.\n%1$@", DynoLanguage.status(status))
                    } else {
                        preparationFailure = DynoLanguage.localized("클라이밍 환경 준비가 중단됐어요. 정면을 바라보고 주변을 천천히 둘러본 뒤 다시 시도해 주세요.")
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
                GameMovementCapture.shared.begin(result: result)
                recovery.gameRequested()
                defaults.set(result != nil, forKey: "DYNO.Development.measuredGame")
                defaults.set(bundledMeasurement, forKey: "DYNO.Development.bundledMeasurement")
                sentAt = Date()
                deadline = now + 45
                markEntry("tracking-ready-start-command")
                defaults.set("", forKey: "DYNO.Personalized.status")
                defaults.set(result == nil ? directCommand : (right ? 10 : 9), forKey: "DYNO.Development.command")
                reportProgress(DynoLanguage.localized("클라이밍 환경과 홀드를 준비하고 있어요."))
                print("[MeasuredGameTransition] Stable tracking confirmed; start command sent")
                // Keep the loading surface through Unity's first preparation
                // phase for every entry route. In particular, a headset just
                // put back on can have a usable raw head frame while its Unity
                // placement pose still awaits a fresh origin event. Waiting
                // here lets an eventual preparation failure return a specific
                // retry message instead of leaving recovery to the watchdog.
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
    return preparationFailure ?? DynoLanguage.formatted("게임 공간을 준비하는 데 시간이 걸리고 있어요.\n%1$@", "\(readiness.waitingMessage)")
}

// Authorization can be requested in the title window. Data-provider ownership stays
// with the existing measurement / Unity immersive sessions; this session never runs providers.
@MainActor final class StartupARAuthorization: ObservableObject {
    static let shared = StartupARAuthorization()
    @Published private(set) var requesting = false
    @Published private(set) var denied = false
    private var session = ARKitSession()
    private var inFlight: Task<Void, Never>?
    private var requestGeneration = 0

    func requestIfNeeded() async {
        if let inFlight { await inFlight.value; return }
        requestGeneration += 1
        let generation = requestGeneration
        requesting = true
        let authorizationSession = session
        let task = Task { @MainActor [weak self] in
            let types: [ARKitSession.AuthorizationType] = [.handTracking, .worldSensing]
            let current = await authorizationSession.queryAuthorization(for: types)
            let needed = types.filter { current[$0] == .notDetermined }
            if !needed.isEmpty { _ = await authorizationSession.requestAuthorization(for: needed) }
            let final = await authorizationSession.queryAuthorization(for: types)
            guard let self, self.requestGeneration == generation else { return }
            self.denied = types.contains { final[$0] == .denied }
            self.requesting = false
            self.inFlight = nil
            print("[StartupAuthorization] Request completed; denied=\(self.denied)")
        }
        inFlight = task
        await task.value
        if requestGeneration == generation { inFlight = nil }
    }

    // If visionOS leaves an authorization request pending, ignore that stale
    // attempt before asking again. The generation guard keeps its late result
    // from overwriting the newer attempt's state.
    func retry() async {
        if requesting {
            requestGeneration += 1
            inFlight?.cancel()
            inFlight = nil
            requesting = false
            denied = false
            session = ARKitSession()
            print("[StartupAuthorization] Retrying after a stalled request")
        }
        await requestIfNeeded()
    }
}
