//
//  DevelopmentRetainedSession.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import Foundation

// One atomic publication from Unity. Generation prevents a previous visit's
// readiness acknowledgment from unlocking a newer interruption.
public struct DevelopmentRetainedSession: Codable, Equatable {
    public let session: Int32
    public let generation: Int32
    public let ready: Bool
    public let suspended: Bool
    public static let key = "DYNO.Development.retainedSession"

    public init(session: Int32, generation: Int32, ready: Bool, suspended: Bool) {
        self.session = session; self.generation = generation; self.ready = ready; self.suspended = suspended
    }
    public static func read(defaults: UserDefaults = .standard) -> Self? {
        guard let data = defaults.data(forKey: key) else { return nil }
        return try? JSONDecoder().decode(Self.self, from: data)
    }
    public func matches(session: Int32, generation: Int32) -> Bool {
        session != 0 && self.session == session && self.generation == generation
    }
    public func acknowledges(session: Int32, generation: Int32) -> Bool {
        matches(session: session, generation: generation) && suspended && ready
    }
}
