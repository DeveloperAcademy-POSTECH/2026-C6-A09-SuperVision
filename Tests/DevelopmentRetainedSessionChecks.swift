//
//  DevelopmentRetainedSessionChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import Foundation

@main struct DevelopmentRetainedSessionChecks {
    static func main() throws {
        let suite = "DYNO.RetainedSession.\(UUID())"
        let defaults = UserDefaults(suiteName: suite)!
        defer { defaults.removePersistentDomain(forName: suite) }
        precondition(DevelopmentRetainedSession.read(defaults: defaults) == nil)
        let ready = DevelopmentRetainedSession(session: -123, generation: 2, ready: true, suspended: true)
        defaults.set(try JSONEncoder().encode(ready), forKey: DevelopmentRetainedSession.key)
        precondition(DevelopmentRetainedSession.read(defaults: defaults) == ready)
        precondition(ready.acknowledges(session: -123, generation: 2))
        precondition(!ready.acknowledges(session: -123, generation: 3), "An older visit cannot unlock a new interruption")
        precondition(!ready.acknowledges(session: 456, generation: 2), "A new course cannot substitute for the retained game")
        precondition(!ready.acknowledges(session: 0, generation: 2))
        let waiting = DevelopmentRetainedSession(session: -123, generation: 2, ready: false, suspended: true)
        precondition(!waiting.acknowledges(session: -123, generation: 2))
        let resumed = DevelopmentRetainedSession(session: -123, generation: 2, ready: false, suspended: false)
        precondition(resumed.matches(session: -123, generation: 2) && !resumed.suspended)
        precondition(!resumed.acknowledges(session: -123, generation: 2), "Resume completion is distinct from prepared evidence")
        defaults.set(Data("corrupt".utf8), forKey: DevelopmentRetainedSession.key)
        precondition(DevelopmentRetainedSession.read(defaults: defaults) == nil)
        let launch = DevelopmentLaunchRecoveryState()
        defaults.set(true, forKey: "DYNO.Development.systemSuspended")
        defaults.set(5, forKey: "DYNO.Development.interruptionGeneration")
        precondition(launch.recover(defaults: defaults))
        precondition(DevelopmentRetainedSession.read(defaults: defaults) == nil)
        precondition(!defaults.bool(forKey: "DYNO.Development.systemSuspended"))
        precondition(defaults.integer(forKey: "DYNO.Development.interruptionGeneration") == 0)
        print("DEVELOPMENT_RETAINED_SESSION_CHECKS_PASSED")
    }
}
