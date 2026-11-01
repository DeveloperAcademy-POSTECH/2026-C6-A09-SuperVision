//
//  DevelopmentTitleReturnChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/1/26.
//
import Foundation

@main
struct DevelopmentTitleReturnChecks {
    @MainActor static func main() async {
        let suite = "DevelopmentTitleReturnChecks.\(UUID())"
        let defaults = UserDefaults(suiteName: suite)!
        defer { defaults.removePersistentDomain(forName: suite) }
        let client = DevelopmentTitleReturn(defaults: defaults)
        let unity = DevelopmentTitleMailbox(defaults: defaults)
        var dismissals = 0
        let requestKey = "DYNO.Development.titleReturnRequest"
        let ackKey = "DYNO.Development.titleReturnAcknowledged"
        func tick() async { try! await Task.sleep(for: .milliseconds(20)) }

        defaults.set(0, forKey: "DYNO.Development.phase")
        defaults.set("old", forKey: ackKey)
        let first = Task { await client.perform(timeout: .seconds(1)) { dismissals += 1 } }
        await tick()
        let firstID = defaults.string(forKey: requestKey)!
        precondition(client.isPending && dismissals == 0, "Stale phase/ack must not dismiss")
        await client.perform { dismissals += 100 }
        precondition(defaults.string(forKey: requestKey) == firstID, "Duplicate click cannot replace request")
        precondition(unity.consume() && !unity.consume(), "Consume a request exactly once")
        await tick()
        precondition(dismissals == 0, "Consuming a request is not completion")
        precondition(unity.acknowledge() && !unity.acknowledge())
        await first.value
        precondition(dismissals == 1 && !client.isPending && client.errorMessage == nil)
        precondition(defaults.string(forKey: requestKey) == nil)

        let delayed = Task { await client.perform(timeout: .milliseconds(80)) { dismissals += 1 } }
        await tick()
        let delayedID = defaults.string(forKey: requestKey)!
        precondition(unity.consume())
        await delayed.value
        precondition(dismissals == 1 && !client.isPending && client.errorMessage != nil, "Timeout keeps space open and enables retry")
        precondition(unity.ownsWindows, "Late cleanup must retain retry window")

        let retry = Task { await client.perform(timeout: .seconds(1)) { dismissals += 1 } }
        await tick()
        let retryID = defaults.string(forKey: requestKey)!
        precondition(retryID != delayedID && client.errorMessage == nil)
        precondition(unity.acknowledge()) // old Unity completion arrives after the retry was posted
        precondition(defaults.string(forKey: ackKey) == delayedID, "Ack identifies consumed request, never latest posted request")
        await tick()
        precondition(dismissals == 1 && client.isPending, "Late acknowledgment cannot finish retry")
        precondition(unity.consume() && unity.acknowledge())
        await retry.value
        precondition(dismissals == 2 && !client.isPending)
        unity.beganGame()
        precondition(!unity.ownsWindows)

        let cancelled = Task { await client.perform { dismissals += 1 } }
        await tick()
        cancelled.cancel()
        await cancelled.value
        precondition(!client.isPending && dismissals == 2 && defaults.string(forKey: requestKey) == nil)

        await client.perform(timeout: .milliseconds(60)) { dismissals += 1 }
        precondition(dismissals == 2 && client.errorMessage != nil && !unity.consume(), "Unconsumed timed-out request is removed")
        print("DEVELOPMENT_TITLE_RETURN_CHECKS_PASSED")
    }
}
