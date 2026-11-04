//
//  MinimapHoverTransport.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/4/26.
//
import Foundation
import QuartzCore

/// One-way presentation data. No gaze information is read or returned to Unity.
public enum MinimapHoverTransport {
    private static let lock = NSLock()
    nonisolated(unsafe) private static var packet = Data()
    nonisolated(unsafe) private static var received = 0.0
    public static func read() -> (Data, Double) {
        lock.lock(); defer { lock.unlock() }
        return (packet, received)
    }
    static func publish(_ json: UnsafePointer<CChar>?) {
        guard let json else { return }
        let data = Data(bytes: json, count: strlen(json))
        lock.lock(); defer { lock.unlock() }
        packet = data; received = CACurrentMediaTime()
    }
}
@_cdecl("RC_MinimapHoverPublish")
public func rcMinimapHoverPublish(_ json: UnsafePointer<CChar>?) { MinimapHoverTransport.publish(json) }
@_cdecl("RC_MinimapHoverIsEnabled")
public func rcMinimapHoverIsEnabled() -> Int32 {
    UserDefaults.standard.bool(forKey: "DYNO.Minimap.nativeHover") ? 1 : 0
}
