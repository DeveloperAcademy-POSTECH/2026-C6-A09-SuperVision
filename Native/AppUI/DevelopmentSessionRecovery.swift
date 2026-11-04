//
//  DevelopmentSessionRecovery.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import SwiftUI
import UIKit
import QuartzCore
import UnityFramework

@MainActor final class DevelopmentSessionRecovery: NSObject {
    static let shared = DevelopmentSessionRecovery()
    private var policy = DevelopmentSessionPolicy()
    private var transition = false
    private var restoring = false
    private var loop: Task<Void, Never>?
    private var windows: [String: ScenePhase] = [:]
    private var controls = DevelopmentControlsPolicy()
    private var open: ((String) -> Void)?
    private var close: ((String) -> Void)?
    private var dismissSpace: (() async -> Void)?
    private struct SensorReadiness: Decodable { let immersiveReady: Bool }

    func start(open: @escaping (String) -> Void, close: @escaping (String) -> Void,
               dismissSpace: @escaping () async -> Void) {
        self.open = open; self.close = close; self.dismissSpace = dismissSpace
        guard loop == nil else { return }
        NotificationCenter.default.addObserver(self, selector: #selector(applicationInterrupted),
            name: UIApplication.willResignActiveNotification, object: nil)
        // App-owned, deliberately independent of any individual window's .task lifetime.
        loop = Task {
            while !Task.isCancelled {
                await tick()
                try? await Task.sleep(for: .milliseconds(100))
            }
        }
    }
    @objc func applicationInterrupted() {
        guard policy.watching, !restoring else { return }
        // Window focus loss can also cause this notification. Pause, but only
        // abandon the run once the space is gone or the whole app backgrounds.
        let abandon = !hasForegroundSpace || UIApplication.shared.applicationState == .background
        if abandon { policy.applicationInterrupted() }
        print("[DevelopmentRecovery] Interruption abandon=\(abandon) space=\(hasForegroundSpace)")
        let d = UserDefaults.standard
        if d.integer(forKey: "DYNO.Development.phase") == 3 { d.set(4, forKey: "DYNO.Development.command") }
        ReachUnityTransport.configure(right: true, running: false)
    }
    func beginTransition() -> Bool {
        guard !transition, !restoring else { return false }
        transition = true
        return true
    }
    func endTransition() { transition = false }
    func gameRequested() {
        policy.begin(now: CACurrentMediaTime())
        if UIApplication.shared.applicationState == .background || !hasForegroundSpace { policy.applicationInterrupted() }
        DevelopmentTitleReturn.shared.clearError()
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.nativeRecovery")
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.recoveryMessage")
    }
    func gameEnded() { policy.stop() }
    func window(_ id: String, phase: ScenePhase) {
        let previous = windows[id]
        windows[id] = phase
        if id != "rehab-settings" && phase == .active && !policy.watching && !transition && !restoring &&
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
    func windowClosed(_ id: String) {
        window(id, phase: .background)
    }
    private var hasForegroundSpace: Bool {
        UIApplication.shared.connectedScenes.contains {
            $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" &&
            ($0.activationState == .foregroundActive || $0.activationState == .foregroundInactive)
        }
    }
    private func restoreControls(afterClosing id: String) {
        guard id != "rehab-settings", policy.watching, !transition, !restoring,
              UIApplication.shared.applicationState != .background, hasForegroundSpace else { return }
        let d = UserDefaults.standard
        guard DevelopmentSessionPolicy.isGame(d.integer(forKey: "DYNO.Development.phase")),
              !d.bool(forKey: "DYNO.Development.nativeRecovery") else { return }
        if d.integer(forKey: "DYNO.Development.phase") == 3 {
            d.set(4, forKey: "DYNO.Development.command")
        }
        print("[DevelopmentRecovery] Control closed \(id); preserving immersive game")
        if id == "development-pause" { open?("development-game-menu") }
        else { open?("development-pause") }
    }
    func recoverToTitle() async {
        guard !restoring else { return }
        restoring = true; policy.stop()
        defer { restoring = false }
        let d = UserDefaults.standard
        // Durable cleanup fence: consumed before any later Start command, even if Unity
        // resumes only after this native recovery has already returned the user to Title.
        d.set(UUID().uuidString, forKey: "DYNO.Development.recoveryCleanup")
        d.set(true, forKey: "DYNO.Development.nativeRecovery")
        d.set("게임 공간이 종료되어 시작 화면으로 돌아왔어요. 다시 시작할 수 있어요.",
              forKey: "DYNO.Development.recoveryMessage")
        d.removeObject(forKey: "DYNO.Development.command")
        d.set(0, forKey: "DYNO.Development.phase")
        ReachUnityTransport.configure(right: true, running: false)
        DevelopmentTitleReturn.shared.clearError()
        // Keep the hidden Title scene at its original placement throughout play.
        for id in ["development-cue", "development-pause", "development-game-menu"] { close?(id) }
        await dismissSpace?()
        open?("rehab-settings")
        print("[DevelopmentRecovery] Native title restored; Unity cleanup queued")
    }
    private func tick() async {
        let d = UserDefaults.standard
        let now = CACurrentMediaTime()
        let phase = d.integer(forKey: "DYNO.Development.phase")
        let age = Date().timeIntervalSince1970 - d.double(forKey: "DYNO.Development.updatedAt")
        let fresh = age >= 0 && age < 1
        let active = UIApplication.shared.applicationState != .background &&
            (hasForegroundSpace || UIApplication.shared.connectedScenes.contains { $0.activationState == .foregroundActive })
        let (sensorData, received) = ReachUnityTransport.readSensors()
        let rendererReady = now - received < 1 &&
            (try? JSONDecoder().decode(SensorReadiness.self, from: sensorData))?.immersiveReady == true
        let spaceActive = rendererReady && UIApplication.shared.connectedScenes.contains {
            $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" &&
            ($0.activationState == .foregroundActive || $0.activationState == .foregroundInactive)
        }
        if !policy.watching && !transition && !restoring &&
            !d.bool(forKey: "DYNO.Development.nativeRecovery") && DevelopmentSessionPolicy.isGame(phase) {
            policy.begin(now: now)
        }
        if policy.needsRecovery(now: now, phase: phase, heartbeatFresh: fresh,
                                appActive: active, spaceActive: spaceActive, transitioning: transition) {
            await recoverToTitle(); return
        }
        let hasControls = ["development-pause", "development-game-menu"].contains { windows[$0] == .active }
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
