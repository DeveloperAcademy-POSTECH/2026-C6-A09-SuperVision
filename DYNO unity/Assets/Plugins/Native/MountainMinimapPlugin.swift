//
//  MountainMinimapPlugin.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/01/26.
//
import Foundation

// Latest in-memory state only; no UserDefaults writes for moving progress.
public enum MountainMinimapTransport {
    private static let lock = NSLock()
    private static var geometry = Data()
    private static var height: Float = 0
    private static var goal: Float = 0
    private static var active = false
    public static func snapshot() -> (geometry: Data, height: Float, goal: Float, active: Bool) {
        lock.lock(); defer { lock.unlock() }
        return (geometry, height, goal, active)
    }
    fileprivate static func setGeometry(_ json: String) {
        lock.lock(); defer { lock.unlock() }
        geometry = Data(json.utf8); height = 0; goal = 0; active = false
    }
    fileprivate static func publish(_ current: Float, _ target: Float, _ enabled: Bool) {
        lock.lock(); defer { lock.unlock() }
        active = enabled && current.isFinite && target.isFinite && target > 0
        height = active ? min(target, max(0, current)) : 0
        goal = active ? target : 0
    }
}
@_cdecl("RC_MinimapGeometry")
public func minimapGeometry(_ json: UnsafePointer<CChar>?) {
    MountainMinimapTransport.setGeometry(json.map { String(cString: $0) } ?? "")
}
@_cdecl("RC_MinimapProgress")
public func minimapProgress(_ height: Float, _ goal: Float, _ active: Int32) {
    MountainMinimapTransport.publish(height, goal, active == 1)
}
