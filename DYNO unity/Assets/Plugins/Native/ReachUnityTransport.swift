import Foundation
import QuartzCore

// Shared by the app and UnityFramework. Sensor frames and render packets live in memory,
// never UserDefaults. A lock makes Unity's thread and SwiftUI's main actor independent.
public enum ReachUnityTransport {
    private static let lock = NSLock()
    nonisolated(unsafe) private static var sensor = Data()
    nonisolated(unsafe) private static var received = 0.0
    nonisolated(unsafe) private static var display = Data()
    nonisolated(unsafe) private static var displayVersion: UInt64 = 0
    nonisolated(unsafe) private static var controls: Int32 = 0
    nonisolated(unsafe) private static var instructionImage = Data()
    nonisolated(unsafe) private static var instructionRevision: Int64 = 0

    nonisolated(unsafe) private static var presentationID: Int64 = 0
    nonisolated(unsafe) private static var readyPresentationID: Int64 = 0

    public static func beginPresentation() -> Int64 {
        lock.withLock {
            presentationID += 1
            readyPresentationID = 0
            return presentationID
        }
    }
    public static func presentationIsReady(_ id: Int64) -> Bool {
        lock.withLock { id > 0 && id == presentationID && id == readyPresentationID }
    }
    static func acknowledgePresentation(_ id: Int64) {
        lock.withLock { if id > 0 && id == presentationID { readyPresentationID = id } }
    }

    public static func publishInstructionImage(_ image: Data) -> Int64 {
        lock.withLock {
            instructionImage = image
            instructionRevision += 1
            return instructionRevision
        }
    }

    fileprivate static func copyInstructionImage(_ revision: Int64, _ output: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
        lock.lock(); defer { lock.unlock() }
        guard revision == instructionRevision else { return 0 }
        guard let output, capacity >= instructionImage.count else { return -Int32(instructionImage.count) }
        instructionImage.copyBytes(to: output, count: instructionImage.count)
        return Int32(instructionImage.count)
    }

    public static func readSensors() -> (Data, Double) {
        lock.lock(); defer { lock.unlock() }; return (sensor, received)
    }
    public static func configure(right: Bool, running: Bool) {
        lock.lock(); defer { lock.unlock() }; controls = running ? (1 | (right ? 2 : 0)) : 0
    }
    public static func render(_ data: Data) {
        lock.lock(); defer { lock.unlock() }; display = data; displayVersion &+= 1
    }
    static func publish(_ pointer: UnsafePointer<CChar>?) {
        guard let pointer else { return }
        let data = Data(bytes: pointer, count: strlen(pointer))
        lock.lock(); defer { lock.unlock() }; sensor = data; received = CACurrentMediaTime()
    }
    static func renderVersion() -> UInt64 { lock.withLock { displayVersion } }
    static func control() -> Int32 { lock.lock(); defer { lock.unlock() }; return controls }
    static func copyRender(_ output: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
        lock.lock(); defer { lock.unlock() }
        guard let output, capacity >= display.count else { return -Int32(display.count) }
        display.copyBytes(to: output, count: display.count); return Int32(display.count)
    }
}
@_cdecl("RC_ReachPublishSensors") public func rcReachPublishSensors(_ json: UnsafePointer<CChar>?) { ReachUnityTransport.publish(json) }
@_cdecl("RC_ReachReadControl") public func rcReachReadControl() -> Int32 { ReachUnityTransport.control() }
@_cdecl("RC_ReachRenderVersion") public func rcReachRenderVersion() -> UInt64 { ReachUnityTransport.renderVersion() }
@_cdecl("RC_ReachCopyRender") public func rcReachCopyRender(_ output: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
    ReachUnityTransport.copyRender(output, capacity)
}

@_cdecl("RC_ReachCopyInstructionImage")
public func rcReachCopyInstructionImage(_ revision: Int64, _ output: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
    ReachUnityTransport.copyInstructionImage(revision, output, capacity)
}

@_cdecl("RC_ReachPresentationReady")
public func rcReachPresentationReady(_ id: Int64) { ReachUnityTransport.acknowledgePresentation(id) }
