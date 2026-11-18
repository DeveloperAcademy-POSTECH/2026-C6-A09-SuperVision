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
        var titleHidden = DevelopmentSessionPolicy.titleGameIsPresent(previous: false, phase: 5,
            heartbeatFresh: true, nativeRecovery: false)
        check(titleHidden, "Measurement-to-game handoff hides a newly created title on its first frame")
        titleHidden = DevelopmentSessionPolicy.titleGameIsPresent(previous: titleHidden, phase: 5,
            heartbeatFresh: false, nativeRecovery: false)
        check(titleHidden, "Forest activation heartbeat gap does not flash the title")
        check(!DevelopmentSessionPolicy.titleGameIsPresent(previous: titleHidden, phase: 0,
            heartbeatFresh: false, nativeRecovery: false), "Explicit title return is visible without waiting for another heartbeat")
        check(!DevelopmentSessionPolicy.titleGameIsPresent(previous: titleHidden, phase: 5,
            heartbeatFresh: false, nativeRecovery: true), "Native recovery reveals the title even with an old game phase")
        check(!DevelopmentSessionPolicy.titleGameIsPresent(previous: false, phase: 5,
            heartbeatFresh: false, nativeRecovery: false), "A stale phase from an earlier launch cannot hide the initial menu")
        check(!DevelopmentSessionPolicy.titleGameIsPresent(previous: titleHidden, phase: 4,
            heartbeatFresh: true, nativeRecovery: false), "A reported launch failure reveals the title")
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
        // System UI can cover the still-attached space much longer than the
        // watchdog timeout. Returning must allow frames to resume, not reset play.
        var covered = DevelopmentSessionPolicy(); covered.begin(now: 0)
        check(!covered.needsRecovery(now: 0.1, phase: 3, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Healthy before Control Center")
        covered.renderingTemporarilyPaused(now: 30)
        check(!covered.needsRecovery(now: 30.1, phase: 3, heartbeatFresh: false, appActive: true, spaceActive: false, transitioning: false), "Control Center return gets fresh-frame grace")
        check(!covered.needsRecovery(now: 30.5, phase: 3, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Same run continues after Control Center")
        check(covered.needsRecovery(now: 33, phase: 3, heartbeatFresh: false, appActive: true, spaceActive: false, transitioning: false), "A real stall after return still recovers")
        var startup = DevelopmentSessionPolicy(); startup.begin(now: 0)
        check(!startup.needsRecovery(now: 1, phase: 0, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Allow Start consumption")
        check(startup.needsRecovery(now: 2.1, phase: 0, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Unconsumed Start escapes")
        var suspended = DevelopmentSessionPolicy(); suspended.begin(now: 0)
        suspended.applicationInterrupted()
        check(suspended.needsRecovery(now: 100, phase: 6, heartbeatFresh: true, appActive: true, spaceActive: true, transitioning: false), "Notification survives suspension without any background timer tick")

        var lost = DevelopmentSessionPolicy()
        check(!lost.spaceLost(now: 0, spaceAttached: false, transitioning: false), "No game, no space loss")
        lost.begin(now: 0)
        check(!lost.spaceLost(now: 1, spaceAttached: true, transitioning: false), "Attached space during play")
        check(!lost.spaceLost(now: 2, spaceAttached: false, transitioning: false), "Loss starts")
        check(!lost.spaceLost(now: 2.9, spaceAttached: false, transitioning: false), "Short scene gap ignored")
        check(!lost.spaceLost(now: 3, spaceAttached: true, transitioning: false), "Reattached before the limit")
        check(!lost.spaceLost(now: 3.5, spaceAttached: false, transitioning: false), "A new loss restarts the wait")
        check(!lost.spaceLost(now: 10, spaceAttached: false, transitioning: true), "Explicit transitions own the space")
        check(!lost.spaceLost(now: 10.5, spaceAttached: false, transitioning: false), "The wait restarts after a transition")
        check(lost.spaceLost(now: 11.5, spaceAttached: false, transitioning: false), "Sustained loss ends the game even while the app is inactive")
        check(!lost.spaceLost(now: 12, spaceAttached: false, transitioning: false), "Reported once per game")
        check(!lost.needsRecovery(now: 12, phase: 1, heartbeatFresh: false, appActive: false, spaceActive: false, transitioning: false), "Home still opens no title")
        lost.applicationInterrupted()
        check(lost.needsRecovery(now: 30, phase: 1, heartbeatFresh: false, appActive: true, spaceActive: false, transitioning: false), "A game that can't be kept recovers on return")
        lost.begin(now: 40)
        check(!lost.spaceLost(now: 40, spaceAttached: false, transitioning: false) && lost.spaceLost(now: 41, spaceAttached: false, transitioning: false), "The next game reports again")
        lost.stop()
        check(!lost.spaceLost(now: 50, spaceAttached: false, transitioning: false), "A kept game is no longer watched")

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
        for phase in [6, 8] {
            var controls = DevelopmentControlsPolicy()
            check(controls.surfaceToRestore(now: 0, phase: phase, canRestore: true, hasControls: false) == nil, "Allow window connection")
            let expected = "development-game-menu"
            check(controls.surfaceToRestore(now: 1.1, phase: phase, canRestore: true, hasControls: false) == expected, "Final-window X restores controls even without disappearance")
            check(controls.surfaceToRestore(now: 1.5, phase: phase, canRestore: true, hasControls: false) == nil, "No repeated window requests")
            check(controls.surfaceToRestore(now: 2, phase: phase, canRestore: true, hasControls: true) == nil, "Visible window preserved")
            check(controls.surfaceToRestore(now: 20, phase: phase, canRestore: false, hasControls: false) == nil, "Home/lost space doesn't reopen controls")
        }
        for phase in [1, 2, 3, 5, 7, 9, 10] {
            var controls = DevelopmentControlsPolicy()
            for time in [0.0, 2.0, 10.0] {
                check(controls.surfaceToRestore(now: time, phase: phase,
                    canRestore: true, hasControls: false) == nil, "Retired timer never resurrects during game or entry")
            }
        }
        var loadingControls = DevelopmentControlsPolicy()
        for time in [0.0, 4.0, 20.0] {
            check(loadingControls.surfaceToRestore(now: time, phase: 5,
                canRestore: true, hasControls: false) == nil, "Recovery must not open a HUD over the entry veil")
        }
        check(loadingControls.surfaceToRestore(now: 21, phase: 5,
            canRestore: true, hasControls: false) == nil, "Dissolving never starts a native timer restore grace period")
        check(loadingControls.surfaceToRestore(now: 22.1, phase: 5,
            canRestore: true, hasControls: false) == nil, "Ready forest does not resurrect retired timer")
        check(loadingControls.surfaceToRestore(now: 25, phase: 5,
            canRestore: true, hasControls: false) == nil, "Prolonged entry never resurrects retired timer")
        let suite = "DYNO.RecoveryFence.\(UUID())"
        let d = UserDefaults(suiteName: suite)!
        defer { d.removePersistentDomain(forName: suite) }
        let mailbox = DevelopmentTitleMailbox(defaults: d)
        d.set("recover-1", forKey: "DYNO.Development.recoveryCleanup")
        d.set(1, forKey: "DYNO.Development.command")
        var stops = 0
        check(mailbox.popCommand { stops += 1 } == 2, "Late Unity cleans old game before queued Start")
        check(mailbox.isRecoveryCleanup, "Recovery cleanup returns without the exit sequence")
        check(d.string(forKey: "DYNO.Development.recoveryCleanup") == "recover-1", "Consumption is not deferred destruction acknowledgment")
        check(mailbox.acknowledge(), "Deferred destruction finished")
        check(!mailbox.isRecoveryCleanup, "Acknowledgment ends the cleanup")
        check(d.object(forKey: "DYNO.Development.recoveryCleanup") == nil && stops == 1, "Fence clears only after acknowledgment")
        check(mailbox.popCommand {} == 1, "Start preserved behind cleanup")
        d.set("normal-exit", forKey: "DYNO.Development.titleReturnRequest")
        check(mailbox.consume(), "Normal UUID exit")
        check(!mailbox.isRecoveryCleanup, "Normal title return keeps its exit sequence")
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
