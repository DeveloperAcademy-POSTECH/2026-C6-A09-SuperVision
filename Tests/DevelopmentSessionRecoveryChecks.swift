//
//  DevelopmentSessionRecoveryChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import Foundation

@main struct DevelopmentSessionRecoveryChecks {
    static func main() {
        var assertions = 0
        func check(_ value: Bool, _ reason: String) { precondition(value, reason); assertions += 1 }
        for phase in [1, 2, 3, 5, 6, 7, 8, 9] {
            var policy = DevelopmentSessionPolicy()
            policy.begin(now: 0)
            check(!policy.needsRecovery(now: 0.1, phase: phase, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Healthy gameplay")
            check(!policy.needsRecovery(now: 100, phase: phase, heartbeatFresh: false, appActive: false, spaceActive: false, transitioning: false), "Home must not spawn windows")
            check(policy.needsRecovery(now: 100.5, phase: phase, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "System return recovers even if Unity's old ready flag remains true")
            policy.begin(now: 101)
            check(!policy.needsRecovery(now: 101.1, phase: phase, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Next game becomes healthy")
            let recoveredAt = 101.2 + ([1, 2, 5, 9].contains(phase) ? 8.0 : 2.0)
            check(policy.needsRecovery(now: recoveredAt, phase: phase, heartbeatFresh: false, appActive: true, spaceActive: false, transitioning: false), "Recover without Unity updates")
            check(!policy.needsRecovery(now: recoveredAt + 1, phase: phase, heartbeatFresh: false, appActive: true, spaceActive: false, transitioning: false), "One recovery per visit")
            policy.begin(now: 200)
            check(!policy.needsRecovery(now: 201, phase: phase, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Same-process next visit")
            check(!policy.needsRecovery(now: 210, phase: phase, heartbeatFresh: false, appActive: true, spaceActive: false, transitioning: true), "Explicit transitions own their timeout")
            check(policy.needsRecovery(now: 211, phase: 0, heartbeatFresh: true, appActive: true, spaceActive: false, transitioning: false), "Unity cleanup restores native title")
        }
        var startup = DevelopmentSessionPolicy(); startup.begin(now: 0)
        check(!startup.needsRecovery(now: 1, phase: 0, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Allow Start consumption")
        check(startup.needsRecovery(now: 2.1, phase: 0, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Unconsumed Start escapes")
        var suspended = DevelopmentSessionPolicy(); suspended.begin(now: 0)
        suspended.applicationInterrupted()
        check(suspended.needsRecovery(now: 100, phase: 6, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Notification survives suspension without any background timer tick")

        var hudActivity = DevelopmentSceneActivityPolicy()
        check(hudActivity.update([.active, .inactive]) == [.foreground, .active], "HUD and foreground unfocused compositor")
        let immersive = DevelopmentSceneActivityPolicy.preservingImmersion(.inactive, immersive: true)
        check(hudActivity.update([.background, immersive]).isEmpty, "HUD X cannot suspend a foreground unfocused compositor")
        check(hudActivity.update([.background, .background]) == [.inactive, .background], "Real space loss still backgrounds Unity")
        check(DevelopmentSceneActivityPolicy.preservingImmersion(.inactive, immersive: false) == .inactive, "Ordinary window inactivity is not promoted")
        check(DevelopmentSceneActivityPolicy.preservingImmersion(.background, immersive: true) == .background, "Background space is not promoted")

        for windows in 1...5 {
            var activity = DevelopmentSceneActivityPolicy()
            check(activity.update(Array(repeating: .active, count: windows + 1)) == [.foreground, .active], "Initial application activity")
            for closed in 1...windows {
                let states = Array(repeating: DevelopmentSceneActivityPolicy.Activity.background, count: closed) + Array(repeating: .active, count: windows + 1 - closed)
                check(activity.update(states).isEmpty, "Closing one window cannot background active compositor")
            }
            check(activity.update([.inactive]) == [.inactive], "System inactive")
            check(activity.update([.background]) == [.background], "Whole application background")
            check(activity.update([.inactive]) == [.foreground], "Foreground before active")
            check(activity.update([.active]) == [.active], "Unity resumes once")
        }
        for phase in [3, 6, 8] {
            var controls = DevelopmentControlsPolicy()
            check(controls.surfaceToRestore(now: 0, phase: phase, canRestore: true, hasControls: false) == nil, "Allow window connection")
            let expected = phase == 3 ? "development-pause" : "development-game-menu"
            check(controls.surfaceToRestore(now: 1.1, phase: phase, canRestore: true, hasControls: false) == expected, "Final-window X restores controls even without disappearance")
            check(controls.surfaceToRestore(now: 1.5, phase: phase, canRestore: true, hasControls: false) == nil, "No repeated window requests")
            check(controls.surfaceToRestore(now: 2, phase: phase, canRestore: true, hasControls: true) == nil, "Visible window preserved")
            check(controls.surfaceToRestore(now: 20, phase: phase, canRestore: false, hasControls: false) == nil, "Home/lost space doesn't reopen controls")
        }
        let suite = "DYNO.RecoveryFence.\(UUID())"
        let d = UserDefaults(suiteName: suite)!
        defer { d.removePersistentDomain(forName: suite) }
        let mailbox = DevelopmentTitleMailbox(defaults: d)
        d.set("recover-1", forKey: "DYNO.Development.recoveryCleanup")
        d.set(1, forKey: "DYNO.Development.command")
        var stops = 0
        check(mailbox.popCommand { stops += 1 } == 2, "Late Unity cleans old game before queued Start")
        check(d.string(forKey: "DYNO.Development.recoveryCleanup") == "recover-1", "Consumption is not deferred destruction acknowledgment")
        check(mailbox.acknowledge(), "Deferred destruction finished")
        check(d.object(forKey: "DYNO.Development.recoveryCleanup") == nil && stops == 1, "Fence clears only after acknowledgment")
        check(mailbox.popCommand {} == 1, "Start preserved behind cleanup")
        d.set("normal-exit", forKey: "DYNO.Development.titleReturnRequest")
        check(mailbox.consume(), "Normal UUID exit")
        d.set("recover-2", forKey: "DYNO.Development.recoveryCleanup")
        check(mailbox.acknowledge(), "Old acknowledgment")
        check(d.string(forKey: "DYNO.Development.recoveryCleanup") == "recover-2", "Late normal acknowledgment cannot clear new recovery")
        check(mailbox.consume() && mailbox.acknowledge(), "New recovery consumed separately")
        d.set("recover-3", forKey: "DYNO.Development.recoveryCleanup")
        check(mailbox.consume(), "Recovery begins")
        d.set("recover-4", forKey: "DYNO.Development.recoveryCleanup")
        check(mailbox.acknowledge() && d.string(forKey: "DYNO.Development.recoveryCleanup") == "recover-4", "Older recovery acknowledgment cannot clear replacement")
        check(mailbox.consume() && mailbox.acknowledge(), "Replacement completes")
        print("DEVELOPMENT_SESSION_RECOVERY_CHECKS_PASSED assertions=\(assertions)")
    }
}
