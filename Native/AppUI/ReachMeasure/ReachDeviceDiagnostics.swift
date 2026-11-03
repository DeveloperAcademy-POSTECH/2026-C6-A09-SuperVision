import Foundation
import UnityFramework
import QuartzCore

// Opt-in device tracing. No patient JSON writes and no measurement-state changes.
enum ReachDeviceDiagnostics {
    static var enabled: Bool { ProcessInfo.processInfo.arguments.contains("--reach-device-diagnostics") }
    private final class Watchdog: @unchecked Sendable {
        let lock = NSLock()
        var lastBeat = CACurrentMediaTime()
        let timer = DispatchSource.makeTimerSource(queue: DispatchQueue(label: "ReachDevice.watchdog"))
        init() {
            timer.schedule(deadline: .now() + 5, repeating: 5)
            timer.setEventHandler { [weak self] in
                guard let self else { return }
                lock.lock(); let age = CACurrentMediaTime() - lastBeat; lock.unlock()
                if age > 3 { print("[ReachDevice][Watchdog] main-actor heartbeat missing seconds=\(age)") }
            }
            timer.resume()
        }
        func beat() { lock.lock(); lastBeat = CACurrentMediaTime(); lock.unlock() }
    }
    private static let watchdog = Watchdog()
    @MainActor private static var nextSnapshot = 0.0
    @MainActor private static var lastReceipt = 0.0
    static func event(_ message: String) {
        if enabled { print("[ReachDevice][UI] t=\(CACurrentMediaTime()) \(message)") }
    }
    @MainActor static func heartbeat(session: ReachSession) {
        guard enabled else { return }
        watchdog.beat()
        let now = CACurrentMediaTime()
        guard now >= nextSnapshot else { return }
        nextSnapshot = now + 1
        let (data, received) = ReachUnityTransport.readSensors()
        let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data)
        let transport = data.isEmpty ? "empty" : (now-received >= 0.25 ? "stale" : (received == lastReceipt ? "unchanged" : "updated"))
        lastReceipt = received
        print("[ReachDevice][Swift] transport=\(transport) receivedAt=\(received) phase=\(session.phase) hand=\(session.hand.rawValue) open=\(session.spaceIsOpen) bytes=\(data.count) packetAge=\(now-received) decoded=\(frame != nil) head=\(frame?.headValid == true) provider=\(frame?.providerRunning == true) seatEnabled=\(session.canConfirmSeat) status=\(session.trackingDetail)")
    }
}
