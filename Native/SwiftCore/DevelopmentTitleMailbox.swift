//
//  DevelopmentTitleMailbox.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/1/26.
//
import Foundation

// Unity-thread consumer. The app writes one UUID value; it never pairs two mutable keys.
final class DevelopmentTitleMailbox {
    private let defaults: UserDefaults
    private var consumed: String?
    private var pending: String?
    private(set) var ownsWindows = false

    init(defaults: UserDefaults = .standard) { self.defaults = defaults }

    func consume() -> Bool {
        guard let request = defaults.string(forKey: "DYNO.Development.titleReturnRequest"),
              request != consumed else { return false }
        consumed = request
        pending = request
        ownsWindows = true
        return true
    }

    // Must run before consuming the next request, on the frame after cleanup.
    func acknowledge() -> Bool {
        guard let request = pending else { return false }
        defaults.set(request, forKey: "DYNO.Development.titleReturnAcknowledged")
        pending = nil
        return true
    }

    func beganGame() { ownsWindows = false }
}
