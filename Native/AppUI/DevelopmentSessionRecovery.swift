//
//  DevelopmentSessionRecovery.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import SwiftUI
import Combine
import UIKit
import QuartzCore
import UnityFramework

@MainActor final class DevelopmentSessionRecovery: NSObject, ObservableObject {
    static let shared = DevelopmentSessionRecovery()
    @Published private(set) var suspended = false
    @Published private(set) var resuming = false
    @Published private(set) var resumeError: String?
    private(set) var suspendedPhase = 0
    private(set) var retainedSeconds = 0
    private var retainedID: Int32 = 0
    private var resumeRight = true
    private var generation: Int32 = 0
    private var suspensionPresented = false
    private var policy = DevelopmentSessionPolicy()
    private var transition = false
    private var restoring = false
    private var loop: Task<Void, Never>?
    private var windows: [String: ScenePhase] = [:]
    private var windowOwners: [String: UUID] = [:]
    private var controls = DevelopmentControlsPolicy()
    private var open: ((String) -> Void)?
    private var close: ((String) -> Void)?
    private var dismissSpace: (() async -> Void)?
    private struct SensorReadiness: Decodable {
        struct Hand: Decodable {
            let tracked: Bool
            let skeletonAvailable: Bool
            let wristValid: Bool
            let knuckleValid: Bool
            var usable: Bool { tracked && skeletonAvailable && wristValid && knuckleValid }
        }
        let immersiveReady: Bool
        let providerRunning: Bool
        let gameplayHandsReady: Bool?
        let headValid: Bool
        let left: Hand
        let right: Hand
        var hasUsableHand: Bool { providerRunning && gameplayHandsReady == true && (left.usable || right.usable) }
    }

    func start(open: @escaping (String) -> Void, close: @escaping (String) -> Void,
               dismissSpace: @escaping () async -> Void) {
        self.open = open; self.close = close; self.dismissSpace = dismissSpace
        guard loop == nil else { return }
        NotificationCenter.default.addObserver(self, selector: #selector(applicationInterrupted),
            name: UIApplication.willResignActiveNotification, object: nil)
        NotificationCenter.default.addObserver(self, selector: #selector(didEnterBackground),
            name: UIApplication.didEnterBackgroundNotification, object: nil)
        // App-owned, deliberately independent of any individual window's .task lifetime.
        loop = Task {
            while !Task.isCancelled {
                await tick()
                try? await Task.sleep(for: .milliseconds(100))
            }
        }
    }
    @objc func applicationInterrupted() {
        guard policy.watching || suspended, !restoring else { return }
        // Explicitly replacing the space may temporarily remove foreground
        // focus. A real Home during that transition is handled by background.
        if transition && UIApplication.shared.applicationState != .background { return }
        // Window focus loss can also cause this notification. Pause, but only
        // abandon the run once the space is gone or the whole app backgrounds.
        let abandon = !hasForegroundSpace || UIApplication.shared.applicationState == .background
        guard abandon else { return }
        print("[DevelopmentRecovery] interruption: phase=\(UserDefaults.standard.integer(forKey: "DYNO.Development.phase")) space=\(hasForegroundSpace) appState=\(UIApplication.shared.applicationState.rawValue) transition=\(transition)")
        if suspendRetainedSession() { return }
        abandonUnretainedGame()
    }
    @objc private func didEnterBackground() {
        if !restoring { _ = suspendRetainedSession() }
    }
    // Nothing to keep before play (preparing, countdown): close the game's controls
    // now, and recover to the title once the app is active again.
    private func abandonUnretainedGame() {
        policy.applicationInterrupted()
        let d = UserDefaults.standard
        if d.integer(forKey: "DYNO.Development.phase") == 3 { d.set(4, forKey: "DYNO.Development.command") }
        ReachUnityTransport.configure(right: true, running: false)
        // After the scene callback that may have reported the interruption.
        Task { self.closeShownGameControls() }
    }
    private static let gameControls = ["development-cue", "development-pause", "development-game-menu", "development-checkpoint-tutorial"]
    // Controls of a game that can no longer be played. Only windows still shown are
    // closed, so this can run on every tick without repeating requests.
    private func closeShownGameControls() {
        for id in Self.gameControls where windows[id] == .active || windows[id] == .inactive { close?(id) }
    }
    @discardableResult private func suspendRetainedSession() -> Bool {
        let d = UserDefaults.standard
        let phase = d.integer(forKey: "DYNO.Development.phase")
        let id = suspended ? retainedID : DevelopmentRetainedSession.read()?.session ?? 0
        guard id != 0, suspended || [3, 6, 7, 8].contains(phase) else { return false }
        if !suspended {
            retainedID = id; suspendedPhase = [7, 8].contains(phase) ? 8 : 6
            retainedSeconds = max(0, Int(ceil(d.double(forKey: "DYNO.Development.remaining"))))
        }
        policy.stop()
        nextGeneration()
        suspended = true; suspensionPresented = false
        d.removeObject(forKey: "DYNO.Development.command")
        ReachUnityTransport.configure(right: true, running: false)
        return true
    }
    private func nextGeneration() {
        generation = generation == Int32.max ? 1 : generation + 1
        let d = UserDefaults.standard
        d.set(Int(generation), forKey: "DYNO.Development.interruptionGeneration")
        d.set(true, forKey: "DYNO.Development.systemSuspended")
    }
    func resumeRetained(openSpace: () async -> OpenImmersiveSpaceAction.Result) async {
        guard suspended, !resuming, beginTransition() else { return }
        resuming = true; resumeError = nil
        nextGeneration()
        let attempt = generation
        var resumeRequested = false
        var completed = false
        defer {
            if !completed && generation == attempt {
                if resumeRequested { _ = suspendRetainedSession() }
                else { ReachUnityTransport.configure(right: resumeRight, running: false) }
            }
        }
        defer { resuming = false; endTransition() }
        await dismissSpace?()
        guard generation == attempt else { return }
        switch await openSpace() {
        case .opened: break
        case .userCancelled: resumeError = dynoText("게임 공간 열기를 취소했어요. 다시 이어할 수 있어요.", "Opening was canceled. You can still resume."); return
        case .error: resumeError = dynoText("게임 공간을 열지 못했어요. 다시 시도해 주세요.", "The game space couldn’t open. Try again."); return
        @unknown default: resumeError = dynoText("게임 공간 상태를 확인하지 못했어요.", "The game space couldn’t be checked."); return
        }
        guard generation == attempt else { return }
        let openedAt = CACurrentMediaTime()
        let d = UserDefaults.standard
        // The bridge stops XR Hands while a retained course is suspended. Start it
        // before asking Unity to prepare the saved scene; otherwise command 3 can
        // resume play one frame before the provider has produced a usable hand.
        ReachUnityTransport.configure(right: resumeRight, running: true)
        d.set(11, forKey: "DYNO.Development.command")
        var handReadySince: CFTimeInterval?
        var lastReadiness = ""
        while CACurrentMediaTime() - openedAt < 10 {
            guard !Task.isCancelled, generation == attempt,
                  UIApplication.shared.applicationState != .background else { return }
            let (data, received) = ReachUnityTransport.readSensors()
            let sensor = try? JSONDecoder().decode(SensorReadiness.self, from: data)
            let fresh = Date().timeIntervalSince1970 - d.double(forKey: "DYNO.Development.updatedAt")
            let now = CACurrentMediaTime()
            let sensorIsFresh = received > openedAt && now - received >= 0 && now - received < 0.25
            let handReady = sensorIsFresh && sensor?.immersiveReady == true && sensor?.headValid == true &&
                sensor?.hasUsableHand == true && fresh >= 0 && fresh < 1
            let retained = DevelopmentRetainedSession.read()
            let readiness = "fresh=\(sensorIsFresh) immersive=\(sensor?.immersiveReady == true) head=\(sensor?.headValid == true) provider=\(sensor?.providerRunning == true) gameHands=\(sensor?.gameplayHandsReady == true) hand=\(sensor?.hasUsableHand == true) poseReady=\(retained?.ready == true) generationMatches=\(retained?.matches(session: retainedID, generation: attempt) == true) heartbeat=\(fresh >= 0 && fresh < 1)"
            if readiness != lastReadiness {
                lastReadiness = readiness
                print("[DevelopmentRecovery] resume waiting generation=\(attempt) \(readiness)")
            }
            if handReady {
                if handReadySince == nil { handReadySince = now }
            } else {
                handReadySince = nil
            }
            if handReady, now - (handReadySince ?? now) >= 0.5,
               let state = DevelopmentRetainedSession.read(), state.matches(session: retainedID, generation: attempt) {
                if state.acknowledges(session: retainedID, generation: attempt), !resumeRequested {
                    resumeRequested = true
                    d.set(3, forKey: "DYNO.Development.command")
                } else if resumeRequested, !state.suspended {
                    completed = true
                    d.set(false, forKey: "DYNO.Development.systemSuspended")
                    suspended = false; suspensionPresented = false
                    policy.begin(now: CACurrentMediaTime())
                    if suspendedPhase == 8 { open?("development-game-menu") }
                    return
                }
            }
            try? await Task.sleep(for: .milliseconds(50))
        }
        if d.integer(forKey: "DYNO.Development.command") == 11 { d.removeObject(forKey: "DYNO.Development.command") }
        ReachUnityTransport.configure(right: resumeRight, running: false)
        print("[DevelopmentRecovery] resume timed out generation=\(attempt) last=\(lastReadiness)")
        resumeError = dynoText("손과 공간 추적 준비가 늦어지고 있어요. 손을 시야에 둔 뒤 다시 이어해 주세요.", "Tracking is taking a little longer. Show one hand, then try to resume.")
    }
    func beginTransition() -> Bool {
        guard !transition, !restoring else { return false }
        transition = true
        return true
    }
    func endTransition() { transition = false }
    func gameRequested() {
        resumeRight = rcReachReadControl() & 2 != 0
        suspended = false; retainedID = 0; resumeError = nil
        UserDefaults.standard.set(false, forKey: "DYNO.Development.systemSuspended")
        policy.begin(now: CACurrentMediaTime())
        if UIApplication.shared.applicationState == .background || !hasForegroundSpace { policy.applicationInterrupted() }
        DevelopmentTitleReturn.shared.clearError()
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.nativeRecovery")
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.recoveryMessage")
    }
    func gameEnded() {
        policy.stop(); suspended = false; retainedID = 0; resumeError = nil
        UserDefaults.standard.set(false, forKey: "DYNO.Development.systemSuspended")
    }
    func window(_ id: String, owner: UUID, phase: ScenePhase, registering: Bool = false) {
        if registering { windowOwners[id] = owner }
        // A closed scene can disappear after its replacement has appeared.
        // Its late callbacks must not mark the replacement as closed.
        guard windowOwners[id] == owner else { return }
        let previous = windows[id]
        windows[id] = phase
        if id != "rehab-settings" && phase == .active && !policy.watching && !suspended && !transition && !restoring &&
            !UserDefaults.standard.bool(forKey: "DYNO.Development.nativeRecovery") {
            policy.begin(now: CACurrentMediaTime())
        }
        UserDefaults.standard.set(phase != .background, forKey: "DYNO.Development.windowPresent." + id)
        if id == "development-game-menu" {
            UserDefaults.standard.set(phase != .background, forKey: "DYNO.Development.menuPresent")
        }
        // visionOS backgrounds its last closed window without onDisappear.
        if previous != .background && phase == .background { restoreControls(afterClosing: id) }
    }
    private var hasInactiveForegroundSpace: Bool {
        UIApplication.shared.connectedScenes.contains {
            $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" &&
            $0.activationState == .foregroundInactive
        }
    }
    private var hasForegroundSpace: Bool {
        UIApplication.shared.connectedScenes.contains {
            $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" &&
            ($0.activationState == .foregroundActive || $0.activationState == .foregroundInactive)
        }
    }
    private func restoreControls(afterClosing id: String) {
        // Closing retired timer/empty cue windows is intentional, not an interruption.
        guard id == "development-game-menu" else { return }
        guard policy.watching, !suspended, !transition, !restoring,
              UIApplication.shared.applicationState != .background, hasForegroundSpace else { return }
        let d = UserDefaults.standard
        // Phase 1 is rendered in the retained title window. Closing an old cue
        // window there must not create a replacement gameplay control window.
        guard d.integer(forKey: "DYNO.Development.phase") != 1 else { return }
        guard DevelopmentSessionPolicy.isGame(d.integer(forKey: "DYNO.Development.phase")),
              !d.bool(forKey: "DYNO.Development.nativeRecovery") else { return }
        guard [6, 8].contains(d.integer(forKey: "DYNO.Development.phase")) else { return }
        print("[DevelopmentRecovery] Control closed \(id); preserving immersive game")
        open?("development-game-menu")
    }
    func recoverToTitle() async {
        guard !restoring else { return }
        restoring = true; gameEnded()
        defer { restoring = false }
        let d = UserDefaults.standard
        // Durable cleanup fence: consumed before any later Start command, even if Unity
        // resumes only after this native recovery has already returned the user to Title.
        d.set(UUID().uuidString, forKey: "DYNO.Development.recoveryCleanup")
        d.set(true, forKey: "DYNO.Development.nativeRecovery")
        d.set(dynoText("게임 공간이 종료되어 시작 화면으로 돌아왔어요. 다시 시작할 수 있어요.", "The game space closed. You can start again from the title screen."),
              forKey: "DYNO.Development.recoveryMessage")
        d.removeObject(forKey: "DYNO.Development.command")
        d.set(0, forKey: "DYNO.Development.phase")
        ReachUnityTransport.configure(right: true, running: false)
        DevelopmentTitleReturn.shared.clearError()
        // Keep the hidden Title scene at its original placement throughout play.
        for id in Self.gameControls { close?(id) }
        await dismissSpace?()
        open?("rehab-settings")
        print("[DevelopmentRecovery] Native title restored; Unity cleanup queued")
    }
    // Unity performs the cleanup queued above on its next frames and turns hand
    // tracking off as part of it. A measurement starts tracking only after the
    // acknowledgment clears the key. False when Unity has not done so in time.
    func waitForUnityCleanup(timeout: Double = 5) async -> Bool {
        let d = UserDefaults.standard
        let deadline = CACurrentMediaTime() + timeout
        while d.object(forKey: "DYNO.Development.recoveryCleanup") != nil {
            guard !Task.isCancelled, CACurrentMediaTime() < deadline else { return false }
            try? await Task.sleep(for: .milliseconds(50))
        }
        return true
    }
    private func tick() async {
        let d = UserDefaults.standard
        let now = CACurrentMediaTime()
        let phase = d.integer(forKey: "DYNO.Development.phase")
        let age = Date().timeIntervalSince1970 - d.double(forKey: "DYNO.Development.updatedAt")
        let fresh = age >= 0 && age < 1
        let active = UIApplication.shared.applicationState != .background &&
            (hasForegroundSpace || UIApplication.shared.connectedScenes.contains { $0.activationState == .foregroundActive })
        // Unity may observe space loss between UIKit notifications. Adopt that
        // pause even if the renderer has already become ready again on return.
        if !suspended, !transition, !restoring,
           DevelopmentRetainedSession.read()?.suspended == true {
            _ = suspendRetainedSession()
        }
        if suspended {
            // A retained game can't be played, so its controls close now, even over
            // Home. Only reopening the title waits until the app is active.
            closeShownGameControls()
            if active, !resuming, !suspensionPresented {
                suspensionPresented = true
                for id in Self.gameControls { close?(id) }
                open?("rehab-settings")
            }
            return
        }
        // The inactivity notification may have found the space still attached, and
        // a later close while the app stays inactive sends no other notification.
        if !restoring, policy.spaceLost(now: now, spaceAttached: hasForegroundSpace, transitioning: transition) {
            print("[DevelopmentRecovery] recovery reason=space-lost phase=\(phase) active=\(active) transition=\(transition)")
            if !suspendRetainedSession() { abandonUnretainedGame() }
            return
        }
        // An attached, inactive immersive scene may be covered by Control Center.
        // A delayed heartbeat during that focus loss is not evidence of failure.
        if hasInactiveForegroundSpace {
            policy.renderingTemporarilyPaused(now: now)
            return
        }
        let (sensorData, received) = ReachUnityTransport.readSensors()
        let rendererReady = now - received < 1 &&
            (try? JSONDecoder().decode(SensorReadiness.self, from: sensorData))?.immersiveReady == true
        let spaceActive = rendererReady && hasForegroundSpace
        if !policy.watching && !transition && !restoring &&
            !d.bool(forKey: "DYNO.Development.nativeRecovery") && DevelopmentSessionPolicy.isGame(phase) {
            policy.begin(now: now)
        }
        if policy.needsRecovery(now: now, phase: phase, heartbeatFresh: fresh,
                                appActive: active, spaceActive: spaceActive, transitioning: transition) {
            print("[DevelopmentRecovery] recovery reason=watchdog phase=\(phase) active=\(active) foregroundSpace=\(hasForegroundSpace) rendererReady=\(rendererReady) heartbeatAge=\(String(format: "%.2f", age)) transition=\(transition)")
            if !suspendRetainedSession() { await recoverToTitle() }
            return
        }
        let hasControls = ["development-game-menu"].contains {
            windows[$0] == .active || windows[$0] == .inactive
        }
        if let id = controls.surfaceToRestore(now: now, phase: phase,
            canRestore: policy.watching && active && spaceActive && fresh && !transition && !restoring,
            hasControls: hasControls) {
            // Stable WindowGroup values also cover final-window X without onDisappear.
            open?(id)
        }
    }
}

struct DevelopmentGameControlScene<Content: View>: Scene {
    let id: String
    @ViewBuilder var content: () -> Content
    var body: some Scene {
        // A stable value reuses the existing control scene, including on visionOS 2.
        WindowGroup(id: id, for: String.self) { _ in content() } defaultValue: { id }
            .restorationBehavior(DevelopmentWindowRestoration.behavior)
    }
}

enum DevelopmentWindowRestoration {
    static var behavior: SceneRestorationBehavior {
        if #available(visionOS 26.0, *) { return .disabled }
        return .automatic
    }
}
